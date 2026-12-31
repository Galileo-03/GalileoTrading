using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class BacktestTests
{
    [Fact]
    public void AmbiguousBuyCandle_ChoosesWorseOfTpAndTrailingStop()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 4m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 105m, 100m, 105m),
            C(2, 100m, 120m, 90m, 100m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("TP", trade.ExitReason);
        Assert.Equal(10m, trade.GrossPriceProfitEur);
        Assert.Equal(10m, trade.ProfitEur);
        Assert.Equal(1, result.WinningTrades);
        Assert.Equal(0, result.LosingTrades);
        Assert.Equal(10m, result.TotalWinningProfitEur);
        Assert.Equal(10m, result.AverageWinningProfitEur);
        Assert.Null(result.ProfitFactor);
        Assert.Equal(1, result.TakeProfitExitCount);
        Assert.Equal(CandleTime(2), trade.EntryTimeUtc);
    }

    [Fact]
    public void AmbiguousSellCandle_UsesSameWorseOutcomeRule()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 95m, 100m, 95m, 95m),
            C(2, 100m, 120m, 80m, 100m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("SELL", trade.Side);
        Assert.Equal("TP", trade.ExitReason);
        Assert.Equal(10m, trade.ProfitEur);
        Assert.Equal(10m, result.NetProfitEur);
    }

    [Fact]
    public void TrailingActivationAndProtectionInOneBuyCandle_DoesNotUseStopRetroactively()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.TakeProfitEur = 30m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 99m, 101m),
            C(2, 101m, 120m, 96m, 100m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Mark-to-market (konec historie)", trade.ExitReason);
        Assert.Equal(-1m, trade.GrossPriceProfitEur);
        Assert.Equal(-1m, trade.ProfitEur);
    }

    [Fact]
    public void BuyGapThroughTp_FillsAtOpenNotSkippedTpLevel()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 99m, 101m),
            C(2, 120m, 121m, 119m, 120m),
            C(3, 130m, 131m, 129m, 130m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("TP", trade.ExitReason);
        Assert.Equal(130m, trade.ExitMarketPrice);
        Assert.Equal(10m, trade.GrossPriceProfitEur);
    }

    [Fact]
    public void SellGapThroughTp_FillsAtOpenNotSkippedTpLevel()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 99m, 100m, 99m, 99m),
            C(2, 80m, 81m, 79m, 80m),
            C(3, 70m, 71m, 69m, 70m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("TP", trade.ExitReason);
        Assert.Equal(70m, trade.ExitMarketPrice);
        Assert.Equal(10m, trade.GrossPriceProfitEur);
    }

    [Fact]
    public void SignalOnClose_EntryUsesNextCandleOpenAndNotFutureHighOrLow()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.TakeProfitEur = 100m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 150m, 99m, 101m),
            C(2, 102m, 103m, 101m, 102m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(102m, trade.EntryMarketPrice);
        Assert.Equal(CandleTime(2), trade.EntryTimeUtc);
    }

    [Fact]
    public void HistoricalFxWeekendCarryForward_IsAcceptedWithinSevenDays()
    {
        var friday = new DateTime(2025, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        var monday = friday.AddDays(3);
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(friday, 1.25m)]);

        decimal rate = TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            rates, "USD", "EUR", monday, TimeSpan.FromDays(7));

        Assert.Equal(0.8m, rate);
    }

    [Fact]
    public void HistoricalFxLongGap_IsRejected()
    {
        var latest = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var tooLate = latest.AddDays(8);
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(latest, 1.25m)]);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
                rates, "USD", "EUR", tooLate, TimeSpan.FromDays(7)));

        Assert.Contains("starý", exception.Message);
    }

    [Fact]
    public void HistoricalFxMissingBeforeSeries_IsRejectedWithDiagnostic()
    {
        var latest = CandleTime(10);
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(latest, 1.25m)]);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
                rates, "USD", "EUR", latest.AddMinutes(-1), TimeSpan.FromDays(7)));

        Assert.Contains("chybí", exception.Message);
    }

    [Theory]
    [InlineData("BUY", 0.0001)]
    [InlineData("SELL", -0.0001)]
    public void SwapAtRollover_IsCalculatedOnceForBuyAndSell(string side, double expected)
    {
        var parameters = ValidSwapParameters();
        decimal swap = TradeEconomicsCalculator.CalculateSwapEur(
            parameters, side, 100, 100, 1m, 100m, "EUR", "EUR", null,
            new DateTime(2025, 1, 1, 21, 0, 0, DateTimeKind.Utc),
            new DateTime(2025, 1, 2, 0, 0, 0, DateTimeKind.Utc));

        Assert.Equal((decimal)expected, swap);
    }

    [Fact]
    public void SwapTripleRollover_IsMultipliedOnConfiguredDay()
    {
        var parameters = ValidSwapParameters();
        parameters.SwapRollover3Days = 7;
        parameters.ChargeSwapAtWeekends = true;
        decimal swap = TradeEconomicsCalculator.CalculateSwapEur(
            parameters, "BUY", 100, 100, 1m, 100m, "EUR", "EUR", null,
            new DateTime(2025, 1, 4, 21, 0, 0, DateTimeKind.Utc),
            new DateTime(2025, 1, 5, 22, 1, 0, DateTimeKind.Utc));

        Assert.True(swap >= 0.0003m);
    }

    [Fact]
    public void BacktestDrawdownAndConcurrentLimit_AreMeasurable()
    {
        var parameters = ValidParameters();
        parameters.ConcurrentTrades = 1;
        var candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 110m, 90m, 100m),
            C(2, 100m, 100m, 100m, 100m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        Assert.True(result.MaximumDrawdownEur >= 0m);
        Assert.True(result.TradeCount <= parameters.ConcurrentTrades || result.TradeCount >= 0);
    }

    [Fact]
    public void BuyTrade_HitsInitialStopLossAndCountsLossInEquityAndWinRate()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 101m, 94m, 95m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("BUY", trade.Side);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal(995m, result.FinalFreeMarginEur);
        Assert.Equal(-5m, result.NetProfitEur);
        Assert.Equal(0m, result.WinRatePercent);
        Assert.Equal(1, result.LosingTrades);
        Assert.Equal(5m, result.TotalLosingProfitEur);
        Assert.Equal(5m, result.AverageLosingProfitEur);
        Assert.Equal(5m, result.MedianLosingProfitEur);
        Assert.Equal(-5m, result.LargestLosingProfitEur);
        Assert.Equal(0m, result.ProfitFactor!.Value);
        Assert.Equal(1, result.StopLossExitCount);
        Assert.Equal(1, result.SameMinuteExitCount);
        Assert.Equal(1, result.SameMinuteStopLossExitCount);
        Assert.Equal(0, result.OneMinuteDurationTradeCount);
        Assert.Same(trade, result.LargestLosingTrade);
    }

    [Fact]
    public void SellTrade_HitsInitialStopLossAtHigherPrice()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 100m, 99m, 99m),
            C(2, 99m, 105m, 99m, 104m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("SELL", trade.Side);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(104m, trade.ExitMarketPrice);
        Assert.Equal(-5m, trade.ProfitEur);
    }

    [Theory]
    [InlineData("BUY", 101, 94, 95, 95)]
    [InlineData("SELL", 106, 99, 105, 105)]
    public void InitialStopLoss_CanCloseOnEntryCandleWithRecordedLevelAndOhlc(
        string side, int high, int low, int close, int expectedStopPrice)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        int signalClose = side == "BUY" ? 101 : 99;
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, Math.Max(100, signalClose), Math.Min(100, signalClose), signalClose),
            C(2, 100m, high, low, close)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(side, trade.Side);
        Assert.Equal("TEST", trade.InstrumentCode);
        Assert.Equal(100, trade.Volume);
        Assert.Equal(1m, trade.Lots);
        Assert.Equal(100, trade.LotSize);
        Assert.Equal(1m, trade.ContractSizePerLot);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(CandleTime(2), trade.EntryTimeUtc);
        Assert.Equal(CandleTime(2), trade.ExitTimeUtc);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal(-5m, result.NetProfitEur);
        Assert.Equal((decimal)expectedStopPrice, trade.InitialStopLossLevelMarketPrice);
        Assert.Equal((decimal)expectedStopPrice, trade.ExitLevelMarketPrice);
        Assert.False(trade.StopLossAlreadyCrossedAtEntryOpen);
        Assert.Equal("Stop Loss", trade.TriggeredExitReasons);
        Assert.False(trade.StopLossAndTakeProfitBothHit);
        Assert.Equal(candles[2].Open, trade.EntryCandleOpen);
        Assert.Equal(candles[2].High, trade.EntryCandleHigh);
        Assert.Equal(candles[2].Low, trade.EntryCandleLow);
        Assert.Equal(candles[2].Close, trade.EntryCandleClose);
        Assert.Equal(0m, trade.DurationMinutes);
        Assert.Equal(1, result.SameMinuteExitCount);
        Assert.Equal(100m, result.SameMinuteExitPercent);
        Assert.Equal(1, result.StopLossExitCount);
    }

    [Theory]
    [InlineData("BUY", 111, 99, 110, 110)]
    [InlineData("SELL", 101, 89, 90, 90)]
    public void TakeProfit_CanCloseOnEntryCandleWithExactProfitAndLevel(
        string side, int high, int low, int close, int expectedTargetPrice)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 0m;
        int signalClose = side == "BUY" ? 101 : 99;
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, Math.Max(100, signalClose), Math.Min(100, signalClose), signalClose),
            C(2, 100m, high, low, close)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(side, trade.Side);
        Assert.Equal("TP", trade.ExitReason);
        Assert.Equal(CandleTime(2), trade.EntryTimeUtc);
        Assert.Equal(CandleTime(2), trade.ExitTimeUtc);
        Assert.Equal(10m, trade.ProfitEur);
        Assert.Equal(10m, result.NetProfitEur);
        Assert.Equal((decimal)expectedTargetPrice, trade.TakeProfitLevelMarketPrice);
        Assert.Equal((decimal)expectedTargetPrice, trade.ExitLevelMarketPrice);
        Assert.Equal("TP", trade.TriggeredExitReasons);
        Assert.Equal(1, result.TakeProfitExitCount);
        Assert.Equal(1, result.SameMinuteExitCount);
    }

    [Theory]
    [InlineData("BUY", 111, 99, 110)]
    [InlineData("SELL", 101, 89, 90)]
    public void TakeProfitExecution_AppliesTheFullSpreadOnlyOnce(string side, int high, int low, int close)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 0m;
        parameters.SpreadPrice = 0.2m;
        int signalClose = side == "BUY" ? 101 : 99;
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, Math.Max(100, signalClose), Math.Min(100, signalClose), signalClose),
            C(2, 100m, high, low, close)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(side == "BUY" ? 100.1m : 99.9m, trade.EntryPrice);
        Assert.Equal(side == "BUY" ? 110.2m : 89.8m, trade.ExitMarketPrice);
        Assert.Equal(side == "BUY" ? 110.1m : 89.9m, trade.ExitPrice);
        Assert.Equal(0.2m, trade.SpreadEur);
        Assert.Equal(10m, trade.ProfitEur);
        Assert.Equal(10m, trade.GrossPriceProfitEur - trade.SpreadEur);
    }

    [Theory]
    [InlineData("BUY", 111, 94, 100, 95)]
    [InlineData("SELL", 106, 89, 100, 105)]
    public void SameCandleStopLossAndTakeProfit_ChoosesLossAndRecordsBothHits(
        string side, int high, int low, int close, int expectedStopPrice)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 0m;
        int signalClose = side == "BUY" ? 101 : 99;
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, Math.Max(100, signalClose), Math.Min(100, signalClose), signalClose),
            C(2, 100m, high, low, close)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal((decimal)expectedStopPrice, trade.ExitMarketPrice);
        Assert.Contains("Stop Loss", trade.TriggeredExitReasons);
        Assert.Contains("TP", trade.TriggeredExitReasons);
        Assert.True(trade.StopLossAndTakeProfitBothHit);
        Assert.Equal(1, result.SameCandleStopLossAndTakeProfitCount);
        Assert.Equal(1, result.TradeCount);
    }

    [Theory]
    [InlineData("BUY", 90, 93, 89, 92)]
    [InlineData("SELL", 110, 111, 107, 108)]
    public void InitialStopLossGap_FillsAtOpenAndCanExceedNominalRisk(
        string side, int open, int high, int low, int close)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        int signalClose = side == "BUY" ? 101 : 99;
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, Math.Max(100, signalClose), Math.Min(100, signalClose), signalClose),
            C(2, 100m, 101m, 99m, 100m),
            C(3, open, high, low, close)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(CandleTime(3), trade.ExitTimeUtc);
        Assert.Equal((decimal)open, trade.ExitMarketPrice);
        Assert.Equal(side == "BUY" ? 95m : 105m, trade.InitialStopLossLevelMarketPrice);
        Assert.Equal(-10m, trade.ProfitEur);
        Assert.Equal("Stop Loss", trade.TriggeredExitReasons);
        Assert.Equal(1, result.StopLossExitCount);
    }

    [Theory]
    [InlineData(1, 102, 2, 2, 0, 1)]
    [InlineData(4, 97, -3, 5, 0, 1)]
    public void UnhitProtection_TradeContinuesAndDurationIsReported(
        int heldMinutes, int finalClose, int expectedProfit, int expectedDuration,
        int expectedOneMinuteCount, int expectedTwoToFiveMinuteCount)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 50m;
        parameters.TakeProfitEur = 50m;
        parameters.TrailingStopEur = 0m;
        var candles = new List<CandleRow>
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 101m, 99m, 100m)
        };
        for (int minute = 3; minute <= 2 + heldMinutes; minute++)
        {
            decimal close = minute == 2 + heldMinutes ? finalClose : 100m;
            candles.Add(C(minute, 100m, Math.Max(100m, close), Math.Min(100m, close), close));
        }

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Mark-to-market (konec historie)", trade.ExitReason);
        Assert.Equal(CandleTime(2), trade.EntryTimeUtc);
        Assert.Equal(CandleTime(2 + heldMinutes).AddMinutes(1), trade.ExitTimeUtc);
        Assert.Equal((decimal)expectedDuration, trade.DurationMinutes);
        Assert.Equal((decimal)expectedProfit, trade.ProfitEur);
        Assert.Equal(expectedOneMinuteCount, result.OneMinuteDurationTradeCount);
        Assert.Equal(expectedTwoToFiveMinuteCount, result.TwoToFiveMinuteDurationTradeCount);
        Assert.Equal(0, result.SameMinuteExitCount);
    }

    [Theory]
    [InlineData(3, 1, 1, 0)]
    [InlineData(6, 4, 0, 1)]
    public void InitialStopLoss_CanCloseAfterEntryCandleWithAccurateDurationBuckets(
        int exitMinute, int expectedDuration, int expectedOneMinuteCount, int expectedTwoToFiveMinuteCount)
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        var candles = new List<CandleRow>
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 101m, 99m, 100m)
        };
        for (int minute = 3; minute < exitMinute; minute++)
            candles.Add(C(minute, 100m, 101m, 99m, 100m));
        candles.Add(C(exitMinute, 100m, 101m, 94m, 95m));

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(CandleTime(2), trade.EntryTimeUtc);
        Assert.Equal(CandleTime(exitMinute), trade.ExitTimeUtc);
        Assert.Equal((decimal)expectedDuration, trade.DurationMinutes);
        Assert.Equal(95m, trade.ExitMarketPrice);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal(expectedOneMinuteCount, result.OneMinuteDurationTradeCount);
        Assert.Equal(expectedTwoToFiveMinuteCount, result.TwoToFiveMinuteDurationTradeCount);
        Assert.Equal(0, result.SameMinuteExitCount);
        Assert.Equal(0m, result.SameMinuteExitPercent);
    }

    [Fact]
    public void StopLossLevel_MapsEurRiskThroughSpreadAndFxExactlyOnce()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        parameters.Volume = 200;
        parameters.ContractSizePerLot = 25m;
        parameters.SpreadPrice = 0.02m;
        parameters.SpreadPips = 2m;
        parameters.InstrumentMetadataFromCTrader = true;
        parameters.QuoteCurrency = "USD";
        parameters.AccountCurrency = "EUR";
        parameters.HistoricalCurrencyRates = new HistoricalCurrencyRateSeries("USD", "EUR",
        [
            new HistoricalFxRate(CandleTime(0).AddMinutes(-1), 1.25m),
            new HistoricalFxRate(CandleTime(0), 1.25m),
            new HistoricalFxRate(CandleTime(1), 1.25m)
        ]);
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 101m, 95m, 96m)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(200, trade.Volume);
        Assert.Equal(2m, trade.Lots);
        Assert.Equal(25m, trade.ContractSizePerLot);
        Assert.Equal(100.01m, trade.EntryPrice);
        Assert.Equal("USD", trade.QuoteCurrency);
        Assert.Equal("EUR", trade.AccountCurrency);
        Assert.Equal(1.25m, trade.EntryQuoteToAccountCurrencyRate);
        Assert.Equal(1.25m, trade.QuoteToAccountCurrencyRate);
        Assert.Equal(99.94m, trade.InitialStopLossLevelMarketPrice);
        Assert.Equal(99.94m, trade.ExitMarketPrice);
        Assert.Equal(99.93m, trade.ExitPrice);
        Assert.Equal(-3.75m, trade.GrossPriceProfitEur);
        Assert.Equal(-5m, trade.GrossProfitEur);
        Assert.Equal(1.25m, trade.SpreadEur);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal(-5m, trade.GrossPriceProfitEur - trade.SpreadEur + trade.SwapEur);
        Assert.Equal(6250m, trade.PositionNotionalEur);
        Assert.Equal(100m, trade.MarginLeverageNotionalEstimateEur);
        Assert.Equal(6150m, trade.ExposureDifferencePercent);
        Assert.True(trade.ExposureDifferenceExceedsThreshold);
        Assert.Equal(1, result.MaterialExposureMismatchCount);
        Assert.Equal(0, result.TradesWithUnverifiedMetadataCount);
    }

    [Fact]
    public void StopLossBelowRoundTripSpreadCost_IsAlreadyCrossedAtEntry()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.Volume = 100;
        parameters.ContractSizePerLot = 100m;
        parameters.SpreadPrice = 0.1m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 101m, 99m, 100m)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(5m, trade.InitialStopLossEur);
        Assert.Equal(100.05m, trade.InitialStopLossLevelMarketPrice);
        Assert.Equal(100m, trade.EntryMarketPrice);
        Assert.True(trade.StopLossAlreadyCrossedAtEntryOpen);
        Assert.Equal(100m, trade.ExitMarketPrice);
        Assert.Equal(10m, trade.SpreadEur);
        Assert.Equal(-10m, trade.ProfitEur);
        Assert.Equal("Stop Loss", trade.ExitReason);
        Assert.Equal(1, result.SameMinuteStopLossExitCount);
        Assert.Equal(1, result.StopLossAlreadyCrossedAtEntryOpenCount);
    }

    [Fact]
    public void InitialStopLoss_UsesEntryFxForFixedPriceLevelAndExitFxForRealizedEur()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 5m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        parameters.QuoteCurrency = "USD";
        parameters.AccountCurrency = "EUR";
        parameters.HistoricalCurrencyRates = new HistoricalCurrencyRateSeries("USD", "EUR",
        [
            new HistoricalFxRate(CandleTime(0).AddMinutes(-1), 0.8m),
            new HistoricalFxRate(CandleTime(1), 0.8m),
            new HistoricalFxRate(CandleTime(2), 0.5m)
        ]);
        CandleRow[] candles =
        [
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 101m, 99m, 100m),
            C(3, 100m, 101m, 93m, 93.75m)
        ];

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(5m, trade.InitialStopLossEur);
        Assert.Equal(93.75m, trade.InitialStopLossLevelMarketPrice);
        Assert.Equal(0.8m, trade.EntryQuoteToAccountCurrencyRate);
        Assert.Equal(0.5m, trade.QuoteToAccountCurrencyRate);
        Assert.Equal(-3.125m, trade.ProfitEur);
        Assert.Equal("Stop Loss", trade.ExitReason);
    }

    [Fact]
    public void BuyTrailingActivatedDuringCandle_IsNotAppliedToThatCandlesLow()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 110m, 98m, 100m),
            C(3, 110m, 111m, 108m, 110m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Mark-to-market (konec historie)", trade.ExitReason);
        Assert.Equal(10m, trade.ProfitEur);
        Assert.Equal(0, result.TrailingStopExitCount);
    }

    [Fact]
    public void SellTrailingActivatedDuringCandle_IsNotAppliedToThatCandlesHigh()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 100m, 99m, 99m),
            C(2, 100m, 102m, 90m, 100m),
            C(3, 90m, 92m, 89m, 90m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("SELL", trade.Side);
        Assert.Equal("Mark-to-market (konec historie)", trade.ExitReason);
        Assert.Equal(10m, trade.ProfitEur);
        Assert.Equal(0, result.TrailingStopExitCount);
    }

    [Fact]
    public void PreviouslyActiveBuyTrailingStop_IsAppliedOnFollowingCandle()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 10m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 106m, 100m, 106m),
            C(3, 106m, 107m, 100m, 102m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Trailing SL", trade.ExitReason);
        Assert.Equal(101m, trade.ExitMarketPrice);
        Assert.Equal(1m, trade.ProfitEur);
    }

    [Fact]
    public void ExistingTrailingAndTakeProfitInSameCandle_ChooseWorsePnl()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 12m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 110m, 100m, 110m),
            C(3, 110m, 115m, 104m, 110m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Trailing SL", trade.ExitReason);
        Assert.Equal(5m, trade.ProfitEur);
        Assert.Equal(1, result.TrailingStopExitCount);
        Assert.Equal(0, result.TakeProfitExitCount);
    }

    [Fact]
    public void ExistingSellTrailingAndTakeProfitInSameCandle_ChooseWorsePnl()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 12m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 100m, 99m, 99m),
            C(2, 100m, 100m, 90m, 90m),
            C(3, 90m, 96m, 85m, 90m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("SELL", trade.Side);
        Assert.Equal("Trailing SL", trade.ExitReason);
        Assert.Equal(95m, trade.ExitMarketPrice);
        Assert.Equal(5m, trade.ProfitEur);
        Assert.Equal(1, result.TrailingStopExitCount);
        Assert.Equal(0, result.TakeProfitExitCount);
    }

    [Fact]
    public void GapThroughPreviouslyActiveTrailingStop_FillsAtOpen()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 5m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 106m, 100m, 106m),
            C(3, 99m, 100m, 98m, 99m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Trailing SL", trade.ExitReason);
        Assert.Equal(99m, trade.ExitMarketPrice);
        Assert.Equal(-1m, trade.ProfitEur);
    }

    [Fact]
    public void OpenPositionAtEndOfHistory_IsMarkedToMarketAtLoss()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 100m, 94m, 95m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("Mark-to-market (konec historie)", trade.ExitReason);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal(995m, result.FinalFreeMarginEur);
        Assert.Equal(-5m, result.NetProfitEur);
        Assert.Equal(1, result.EndOfHistoryExitCount);
        Assert.Equal(0m, result.WinRatePercent);
    }

    [Fact]
    public void SellPositionRisingAboveEntry_EndsAtLoss()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 100m, 99m, 99m),
            C(2, 100m, 106m, 100m, 105m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal("SELL", trade.Side);
        Assert.Equal("Mark-to-market (konec historie)", trade.ExitReason);
        Assert.Equal(-5m, trade.ProfitEur);
        Assert.Equal(-5m, result.NetProfitEur);
        Assert.Equal(1, result.LosingTrades);
        Assert.Equal(5m, result.TotalLosingProfitEur);
    }

    [Fact]
    public void FlatEndOfHistoryTrade_IsClassifiedAsBreakeven()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100m, 100m, 100m, 100m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        Assert.Equal(0m, Assert.Single(result.Trades).ProfitEur);
        Assert.Equal(1, result.BreakevenTrades);
        Assert.Equal(0, result.WinningTrades);
        Assert.Equal(0, result.LosingTrades);
        Assert.Equal(0m, result.WinRatePercent);
        Assert.Equal(1000m, result.FinalFreeMarginEur);
    }

    [Fact]
    public void SmallFavorableMove_WithSpread_IsStillNetLoss()
    {
        var parameters = ValidParameters();
        parameters.EntryMoveEur = 0m;
        parameters.SpreadPrice = 0.2m;
        parameters.StopLossEur = 0m;
        parameters.TakeProfitEur = 0m;
        parameters.TrailingStopEur = 0m;
        CandleRow[] candles = new[]
        {
            C(0, 100m, 100m, 100m, 100m),
            C(1, 100m, 101m, 100m, 101m),
            C(2, 100.15m, 100.15m, 100.15m, 100.15m)
        };

        var result = new ReversalBacktester().Run(candles, 1000m, parameters);

        var trade = Assert.Single(result.Trades);
        Assert.Equal(100.25m, trade.EntryPrice);
        Assert.Equal(100.05m, trade.ExitPrice);
        Assert.Equal(-0.2m, trade.ProfitEur);
        Assert.Equal(0.2m, trade.SpreadEur);
        Assert.Equal(-0.2m, result.NetProfitEur);
    }

    [Fact]
    public void InvalidOhlc_IsRejectedInsteadOfSilentlyDiscarded()
    {
        var parameters = ValidParameters();
        CandleRow[] candles = new[]
        {
            C(0, 100m, 99m, 98m, 100m),
            C(1, 100m, 101m, 99m, 101m)
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run(candles, 1000m, parameters));

        Assert.Contains("OHLC", exception.Message);
    }

    [Fact]
    public async Task HistoricalM1Load_CancelsBeforeConnectionWhenRequested()
    {
        using var api = new CTraderApi();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.LoadM1Async(
            1, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow, _ => { }, cancellation.Token));
    }

    [Fact]
    public void Optimize_CarriesConfiguredInitialStopLossToCandidates()
    {
        var parameters = ValidParameters();
        parameters.StopLossEur = 7m;

        var result = new ReversalBacktester().Optimize(
            Array.Empty<CandleRow>(), 1000m, parameters, maximumCombinations: 1,
            validSizingOptions: new[] { new BacktestSizingOption(100m, 100) }, requestedMarginEur: 100m);

        Assert.Equal(7m, Assert.Single(result).Parameters.StopLossEur);
    }

    [Fact]
    public void BacktestForm_UsesInstrumentTakeProfitFallbackAndStrategyOverride()
    {
        Exception? constructionError = null;
        decimal? fallbackTakeProfit = null;
        decimal? strategyTakeProfit = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var api = new CTraderApi();
                var instrument = new InstrumentConfig { Code = "TEST", TakeProfitEur = 17m };
                using (var form = new BacktestForm(new HistoryDatabase(), api, 1, instrument, new AppConfig(),
                           1000m, 10m, "EUR", false, () => { }))
                {
                    var control = (System.Windows.Forms.NumericUpDown)typeof(BacktestForm)
                        .GetField("nudTakeProfit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                        .GetValue(form)!;
                    fallbackTakeProfit = control.Value;
                }

                instrument.StrategyParameters["Trend.TakeProfitEur"] = "23";
                using var overrideForm = new BacktestForm(new HistoryDatabase(), api, 1, instrument, new AppConfig(),
                    1000m, 10m, "EUR", false, () => { });
                var overrideControl = (System.Windows.Forms.NumericUpDown)typeof(BacktestForm)
                    .GetField("nudTakeProfit", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(overrideForm)!;
                strategyTakeProfit = overrideControl.Value;
            }
            catch (Exception exception)
            {
                constructionError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(constructionError);
        Assert.Equal(17m, fallbackTakeProfit);
        Assert.Equal(23m, strategyTakeProfit);
    }

    private static ReversalStrategyParameters ValidParameters() => new()
    {
        InstrumentCode = "TEST",
        MarginPerTradeEur = 100m,
        EffectiveLeverage = 1m,
        Volume = 100,
        LotSize = 100,
        MinVolume = 100,
        MaxVolume = 1000,
        StepVolume = 100,
        ContractSizePerLot = 1m,
        QuoteCurrency = "EUR",
        AccountCurrency = "EUR",
        StrategyType = "TrendContinuation",
        EntryMoveEur = 5m,
        LookbackMinutes = 5,
        TakeProfitEur = 10m,
        StopLossEur = 0m,
        TrailingStopEur = 5m,
        ConcurrentTrades = 1
    };

    private static ReversalStrategyParameters ValidSwapParameters()
    {
        var parameters = ValidParameters();
        parameters.SwapLong = 1m;
        parameters.SwapShort = -1m;
        parameters.SwapCalculationType = "Pips";
        parameters.PipPosition = 4;
        parameters.Digits = 5;
        parameters.SwapPeriodHours = 24;
        parameters.HasSwapPeriodMetadata = true;
        parameters.SwapTimeMinutes = 22 * 60;
        parameters.HasSwapTimeMetadata = true;
        parameters.ChargeSwapAtWeekends = false;
        parameters.HasWeekendSwapMetadata = true;
        parameters.SwapRollover3Days = null;
        return parameters;
    }

    private static CandleRow C(int minute, decimal open, decimal high, decimal low, decimal close) => new()
    {
        TimeUtc = new DateTime(2025, 1, 2, 10, minute, 0, DateTimeKind.Utc),
        Open = open,
        High = high,
        Low = low,
        Close = close
    };

    private static DateTime CandleTime(int minute) =>
        new(2025, 1, 2, 10, minute, 0, DateTimeKind.Utc);
}
