using System.Globalization;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class OpenPositionsLiveRefreshTests
{
    [Fact]
    public void QuoteUpdates_UseBidForBuyAskForSellAndOnlyMatchingSymbol()
    {
        var receivedAt = DateTimeOffset.Parse("2027-01-01T10:00:00Z");
        OpenPosition[] positions =
        [
            CreatePosition(1, 10, "BUY"),
            CreatePosition(2, 10, "SELL"),
            CreatePosition(3, 11, "BUY")
        ];

        IReadOnlyList<OpenPositionQuoteUpdate> updates = OpenPositionQuoteFormatter.CreateUpdates(
            10, positions, new SpotQuote(123.456m, 123.789m, receivedAt), 2, CultureInfo.InvariantCulture);

        Assert.Collection(updates,
            buy =>
            {
                Assert.Equal(1, buy.PositionId);
                Assert.Equal("123.46", buy.PriceText);
                Assert.Equal(receivedAt, buy.ReceivedAtUtc);
            },
            sell =>
            {
                Assert.Equal(2, sell.PositionId);
                Assert.Equal("123.79", sell.PriceText);
            });
    }

    [Fact]
    public void QuoteUpdates_UseInstrumentPrecisionAndShowMissingClosingSideAsUnavailable()
    {
        OpenPosition[] positions =
        [
            CreatePosition(1, 10, "BUY"),
            CreatePosition(2, 10, "SELL"),
            CreatePosition(3, 11, "BUY")
        ];
        var quote = new SpotQuote(null, 1.23456m, DateTimeOffset.UtcNow);

        IReadOnlyList<OpenPositionQuoteUpdate> updates = OpenPositionQuoteFormatter.CreateUpdates(
            10, positions, quote, 3, CultureInfo.InvariantCulture);
        IReadOnlyList<OpenPositionQuoteUpdate> missingAsk = OpenPositionQuoteFormatter.CreateUpdates(
            10, positions, new SpotQuote(1.2m, null, quote.ReceivedAtUtc), 3, CultureInfo.InvariantCulture);
        IReadOnlyList<OpenPositionQuoteUpdate> otherInstrument = OpenPositionQuoteFormatter.CreateUpdates(
            11, positions, quote, 5, CultureInfo.InvariantCulture);

        Assert.Equal(OpenPositionQuoteFormatter.MissingPriceText, updates[0].PriceText);
        Assert.Equal("1.235", updates[1].PriceText);
        Assert.Equal(OpenPositionQuoteFormatter.MissingPriceText, missingAsk[1].PriceText);
        Assert.Single(otherInstrument);
        Assert.Equal(OpenPositionQuoteFormatter.MissingPriceText, otherInstrument[0].PriceText);
    }

    [Fact]
    public void QuoteUpdates_PreservePrecisionAboveEightDigits()
    {
        OpenPosition[] positions = [CreatePosition(1, 10, "BUY")];
        var quote = new SpotQuote(1.234567891m, 1.234567892m, DateTimeOffset.UtcNow);

        IReadOnlyList<OpenPositionQuoteUpdate> updates = OpenPositionQuoteFormatter.CreateUpdates(
            10, positions, quote, 9, CultureInfo.InvariantCulture);

        Assert.Equal("1.234567891", updates[0].PriceText);
    }

    [Fact]
    public void UsedMarginMapper_PreservesRawDigitsAndDistinguishesZeroFromMissing()
    {
        OpenPositionUsedMarginMapping zero = OpenPositionUsedMarginMapper.Map(true, 0, true, 2);
        OpenPositionUsedMarginMapping positive = OpenPositionUsedMarginMapper.Map(true, 12345, true, 2);
        OpenPositionUsedMarginMapping missingValue = OpenPositionUsedMarginMapper.Map(false, 0, true, 2);
        OpenPositionUsedMarginMapping missingDigits = OpenPositionUsedMarginMapper.Map(true, 12345, false, 0);

        Assert.True(zero.IsAvailable);
        Assert.Equal(0m, zero.Amount);
        Assert.Equal(0UL, zero.Raw);
        Assert.Equal(2u, zero.MoneyDigits);
        Assert.True(positive.IsAvailable);
        Assert.Equal(123.45m, positive.Amount);
        Assert.Equal(12_345UL, positive.Raw);
        Assert.False(missingValue.IsAvailable);
        Assert.Null(missingValue.Amount);
        Assert.Equal(2u, missingValue.MoneyDigits);
        Assert.False(missingDigits.IsAvailable);
        Assert.Null(missingDigits.Amount);
        Assert.Equal(12_345UL, missingDigits.Raw);
        Assert.Contains("MoneyDigits", missingDigits.UnavailableReason);
    }

    [Fact]
    public void UsedMarginMapper_RequiresEveryPositionForVerifiedTotal()
    {
        OpenPosition[] available = [CreatePosition(1, 10, "BUY"), CreatePosition(2, 10, "SELL")];
        OpenPosition[] incomplete = [available[0], available[1] with { UsedMargin = null, UsedMarginIsAvailable = false }];

        Assert.True(OpenPositionUsedMarginMapper.TrySumVerified(available, out decimal total));
        Assert.Equal(50m, total);
        Assert.False(OpenPositionUsedMarginMapper.TrySumVerified(incomplete, out _));
        Assert.True(OpenPositionUsedMarginMapper.TrySumVerified([], out decimal emptyTotal));
        Assert.Equal(0m, emptyTotal);
    }

    [Fact]
    public void RefreshGate_DoesNotAllowOverlappingOperations()
    {
        var gate = new NonOverlappingRefreshGate();

        Assert.True(gate.TryEnter());
        Assert.False(gate.TryEnter());
        gate.Exit();
        Assert.True(gate.TryEnter());
        gate.Exit();
    }

    [Fact]
    public void PnlScheduler_UsesMinimumIntervalAndCoalescesDeferredTicks()
    {
        var scheduler = new PositionPnlRefreshScheduler(TimeSpan.FromMilliseconds(2500));
        DateTimeOffset start = DateTimeOffset.Parse("2027-01-01T10:00:00Z");

        Assert.False(scheduler.Request());
        Assert.True(scheduler.TryStart(start));
        Assert.False(scheduler.Request());
        Assert.True(scheduler.Request());
        Assert.True(scheduler.Request());
        Assert.False(scheduler.TryStart(start.AddMilliseconds(2499)));
        Assert.Equal(TimeSpan.FromMilliseconds(1), scheduler.GetDelayUntilNextRequest(start.AddMilliseconds(2499)));
        Assert.Equal(2, scheduler.CoalescedRequestCount);
        Assert.True(scheduler.TryStart(start.AddMilliseconds(2500)));
        Assert.False(scheduler.HasPending);
    }

    [Fact]
    public void PnlScheduler_RunsOneCoalescedFollowUpAfterInFlightRequestReleases()
    {
        var scheduler = new PositionPnlRefreshScheduler(TimeSpan.FromMilliseconds(2500));
        var gate = new NonOverlappingRefreshGate();
        DateTimeOffset start = DateTimeOffset.UtcNow;
        scheduler.Request();
        Assert.True(gate.TryEnter());
        Assert.True(scheduler.TryStart(start));

        Assert.False(scheduler.Request());
        Assert.True(scheduler.Request());
        Assert.False(gate.TryEnter());
        gate.Exit();

        Assert.True(gate.TryEnter());
        Assert.True(scheduler.TryStart(start.AddMilliseconds(2500)));
        gate.Exit();
        Assert.Equal(1, scheduler.CoalescedRequestCount);
    }

    [Fact]
    public void PnlDiagnostics_ReportTimerCadenceGateWaitAndRequestDurationAsMinuteSummary()
    {
        var diagnostics = new PositionPnlRefreshDiagnostics();
        DateTimeOffset start = DateTimeOffset.UtcNow;
        diagnostics.RecordTimerTick(start);
        diagnostics.RecordTimerTick(start.AddMilliseconds(2500));
        diagnostics.RecordDeferred(PositionPnlRefreshBlockReason.AccountRefresh);
        diagnostics.RecordDeferred(PositionPnlRefreshBlockReason.PositionsRefresh);
        diagnostics.RecordDeferred(PositionPnlRefreshBlockReason.RequestInProgress);
        diagnostics.RecordCoalescedTick();
        diagnostics.RecordApiRequest(new PositionPnlApiTiming(
            "periodic", start.AddMilliseconds(900), TimeSpan.FromMilliseconds(30),
            start.AddSeconds(1), start.AddSeconds(1.12),
            TimeSpan.FromMilliseconds(120), true, false, ""));

        Assert.False(diagnostics.TryCreateSummary(start.AddSeconds(59), out _));
        Assert.True(diagnostics.TryCreateSummary(start.AddMinutes(1), out string summary));
        Assert.Contains("avg interval 2500 ms", summary);
        Assert.Contains("API=1 (1.0/min; periodic=1; fail=0 [none])", summary);
        Assert.Contains("account gate wait avg/max=30/30 ms", summary);
        Assert.Contains("request avg/max=120/120 ms", summary);
        Assert.Contains("deferred account/positions/in-flight/min-interval=1/1/1/0, coalesced=1", summary);
        string expectedLastTimes = string.Join("/", start.AddMilliseconds(900).ToString("HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            start.AddSeconds(1).ToString("HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            start.AddSeconds(1.12).ToString("HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture));
        Assert.Contains($"last request start/send/response UTC={expectedLastTimes}", summary);
    }

    [Fact]
    public void PnlDiagnostics_DistinguishTimeoutAndApiError()
    {
        var diagnostics = new PositionPnlRefreshDiagnostics();
        DateTimeOffset start = DateTimeOffset.UtcNow;
        diagnostics.RecordApiRequest(new PositionPnlApiTiming(
            "periodic", start, TimeSpan.Zero, start, null, TimeSpan.FromSeconds(20), false, false, "timeout"));
        diagnostics.RecordApiRequest(new PositionPnlApiTiming(
            "account", start, TimeSpan.Zero, start, start.AddMilliseconds(5),
            TimeSpan.FromMilliseconds(5), false, false, "api-error"));

        Assert.True(diagnostics.TryCreateSummary(start.AddMinutes(1), out string summary));
        Assert.Contains("fail=2 [api-error=1, timeout=1]", summary);
    }

    [Fact]
    public void RefreshSession_CancelsOnStopAndRejectsLateGenerationAfterRestart()
    {
        using var session = new PositionRefreshSession();
        CancellationTokenSource first = session.Start();
        int firstGeneration = session.Generation;
        Assert.True(session.IsCurrent(firstGeneration, first));

        session.Stop();

        Assert.True(first.IsCancellationRequested);
        Assert.False(session.IsCurrent(firstGeneration, first));
        CancellationTokenSource second = session.Start();
        Assert.True(session.IsCurrent(session.Generation, second));
        Assert.NotEqual(firstGeneration, session.Generation);
    }

    private static OpenPosition CreatePosition(long positionId, long symbolId, string side) => new(
        positionId, symbolId, "TEST", side, 100, 1_900m, null, null, 25m,
        DateTimeOffset.Parse("2027-01-01T10:00:00Z"));
}
