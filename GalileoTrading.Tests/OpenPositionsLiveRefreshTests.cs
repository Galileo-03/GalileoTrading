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
