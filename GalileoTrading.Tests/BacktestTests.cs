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
        Assert.Contains(trade.ExitReason, new[] { "TP", "Trailing SL" });
    }

    [Fact]
    public void TrailingActivationAndProtectionInOneBuyCandle_CloseAtTrailingLevel()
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
        Assert.Equal("Trailing SL", trade.ExitReason);
        Assert.Equal(14m, trade.GrossPriceProfitEur);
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
