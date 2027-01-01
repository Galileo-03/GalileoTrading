using System.Text.Json;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class BacktestRegressionScenarioTests
{
    [Fact]
    public void Japan225_SyntheticM1_TrendContinuation_Regression() => RunScenario(Japan225);

    [Fact]
    public void XauUsd_SyntheticM1_TrendContinuation_Regression() => RunScenario(XauUsd);

    [Fact]
    public void XbrUsd_SyntheticM1_TrendContinuation_Regression() => RunScenario(XbrUsd);

    private static void RunScenario(Scenario scenario)
    {
        CandleRow[] candles = BuildSyntheticCandles(scenario);
        ReversalStrategyParameters parameters = CreateParameters(scenario);
        BacktestResult result = new ReversalBacktester().Run(candles, 1_105.46m, parameters);
        Assert.Equal("TrendContinuation", parameters.StrategyType);
        Assert.Equal(scenario.Volume, parameters.Volume);
        Assert.Equal(scenario.LotSize, parameters.LotSize);
        Assert.Equal(scenario.ContractSizePerLot, parameters.ContractSizePerLot);
        Assert.Equal(scenario.MarginEur, parameters.MarginPerTradeEur);
        Assert.Equal(scenario.EffectiveLeverage, parameters.EffectiveLeverage);
        Assert.Equal(scenario.SpreadPrice, parameters.SpreadPrice);
        Assert.Equal(1_105.46m, result.StartingFreeMarginEur);
        Assert.Equal(scenario.QuoteCurrency, parameters.HistoricalCurrencyRates?.QuoteCurrency);
        HistoricalCurrencyRateSeries fxRates = Assert.IsType<HistoricalCurrencyRateSeries>(parameters.HistoricalCurrencyRates);
        Assert.Equal("EUR", fxRates.BaseCurrency);
        Assert.Equal(scenario.QuoteCurrency, fxRates.QuoteCurrency);
        Assert.Equal(scenario.FxSymbolCode, fxRates.SourceSymbolCode);
        Assert.True(fxRates.SourceIsInverse);
        Assert.Equal(scenario.EurToQuoteRate, Assert.Single(fxRates.Rates).Close);
        decimal lots = TradeEconomicsCalculator.CalculateLots(scenario.Volume, scenario.LotSize);
        Assert.Equal(scenario.ExpectedLots, lots);
        decimal contractUnits = lots * scenario.ContractSizePerLot;
        Assert.Equal(scenario.ExpectedContractUnits, contractUnits);
        decimal nominalQuoteExposure = contractUnits * scenario.StartPrice;
        Assert.Equal(scenario.ExpectedQuoteExposure, nominalQuoteExposure);
        decimal quoteToEur = 1m / scenario.EurToQuoteRate;
        AssertNear(scenario.ExpectedEurExposure, nominalQuoteExposure * quoteToEur);
        Assert.True(candles.All(candle => candle.TimeUtc.Kind == DateTimeKind.Utc &&
            candle.TimeUtc.Ticks % TimeSpan.TicksPerMinute == 0));
        DateTime expectedFxAvailableAt = fxRates.Rates[0].AvailableAtUtc;
        foreach (BacktestTrade trade in result.Trades)
        {
            AssertNear(quoteToEur, trade.EntryQuoteToAccountCurrencyRate ??
                throw new Xunit.Sdk.XunitException("Entry FX conversion rate was not recorded."));
            AssertNear(quoteToEur, trade.QuoteToAccountCurrencyRate ??
                throw new Xunit.Sdk.XunitException("Exit FX conversion rate was not recorded."));
            Assert.Equal(fxRates.Rates[0].TimeUtc, trade.EntryFxSourceTimeUtc);
            Assert.Equal(expectedFxAvailableAt, trade.EntryFxAvailableAtUtc);
            Assert.Equal(fxRates.Rates[0].TimeUtc, trade.ExitFxSourceTimeUtc);
            Assert.Equal(expectedFxAvailableAt, trade.ExitFxAvailableAtUtc);
            Assert.True(trade.EntryFxSourceIsInverse);
            Assert.True(trade.ExitFxSourceIsInverse);
        }
        var actual = new ExpectedResult(
            result.TradeCount,
            result.Trades.Count(trade => trade.Side == "BUY"),
            result.Trades.Count(trade => trade.Side == "SELL"),
            result.TakeProfitExitCount,
            result.StopLossExitCount,
            result.TrailingStopExitCount,
            result.EndOfHistoryExitCount,
            result.Trades.Sum(trade => trade.GrossPriceProfitEur),
            result.Trades.Sum(trade => trade.GrossProfitEur),
            result.Trades.Sum(trade => trade.SpreadEur),
            result.Trades.Sum(trade => trade.SwapEur),
            result.NetProfitEur,
            result.MaximumDrawdownEur);

        if (scenario.Expected is null)
            throw new InvalidOperationException($"Missing fixed regression baseline for {scenario.InstrumentCode}: " +
                $"{JsonSerializer.Serialize(actual)}; trades={string.Join(";", result.Trades.Select(trade =>
                    $"{trade.EntryTimeUtc:O}:{trade.Side}/{trade.ExitReason}"))}");

        Assert.Equal(scenario.Expected.TradeCount, actual.TradeCount);
        Assert.Equal(scenario.Expected.BuyCount, actual.BuyCount);
        Assert.Equal(scenario.Expected.SellCount, actual.SellCount);
        Assert.Equal(scenario.Expected.TakeProfitCount, actual.TakeProfitCount);
        Assert.Equal(scenario.Expected.StopLossCount, actual.StopLossCount);
        Assert.Equal(scenario.Expected.TrailingStopCount, actual.TrailingStopCount);
        Assert.Equal(scenario.Expected.EndOfHistoryCount, actual.EndOfHistoryCount);
        AssertNear(scenario.Expected.GrossPriceProfitEur, actual.GrossPriceProfitEur);
        AssertNear(scenario.Expected.GrossProfitEur, actual.GrossProfitEur);
        AssertNear(scenario.Expected.SpreadCostEur, actual.SpreadCostEur);
        AssertNear(scenario.Expected.SwapEur, actual.SwapEur);
        AssertNear(scenario.Expected.NetProfitEur, actual.NetProfitEur);
        AssertNear(scenario.Expected.MaximumDrawdownEur, actual.MaximumDrawdownEur);
        Assert.Contains("nebyla získána úplná metadata", result.SwapStatus);
        Assert.Equal(scenario.RequestedSwapLong, parameters.SwapLong);
        Assert.Equal(scenario.RequestedSwapShort, parameters.SwapShort);
        Assert.Equal(0m, actual.SwapEur);
    }

    private static CandleRow[] BuildSyntheticCandles(Scenario scenario)
    {
        // These deterministic synthetic bars are regression fixtures, not real market quotes.
        var candles = new List<CandleRow>();
        DateTime time = new(2026, 12, 15, 17, 0, 0, DateTimeKind.Utc);
        decimal currentPrice = scenario.StartPrice;
        decimal eurPerPriceUnit = scenario.Volume / (decimal)scenario.LotSize * scenario.ContractSizePerLot *
            scenario.QuoteToEurRate;

        foreach (SyntheticEvent tradeEvent in scenario.Events)
        {
            if (candles.Count > 0)
                time = time.AddMinutes(scenario.LookbackMinutes + 1);
            AddCandle(candles, ref time, currentPrice, currentPrice, currentPrice, currentPrice);

            decimal signalMove = (scenario.EntryMoveEur + 1m) / eurPerPriceUnit + scenario.SpreadPrice;
            decimal signalClose = tradeEvent.Side == "BUY"
                ? currentPrice + signalMove
                : currentPrice - signalMove;
            AddCandle(candles, ref time, currentPrice,
                Math.Max(currentPrice, signalClose), Math.Min(currentPrice, signalClose), signalClose);

            decimal entryPrice = signalClose;
            if (tradeEvent.ExitReason == "Trailing SL")
            {
                AddCandle(candles, ref time, entryPrice, entryPrice, entryPrice, entryPrice);
                decimal peakMove = (scenario.TrailingStopEur + 1m) / eurPerPriceUnit + scenario.SpreadPrice;
                decimal peakPrice = tradeEvent.Side == "BUY" ? entryPrice + peakMove : entryPrice - peakMove;
                AddCandle(candles, ref time, entryPrice,
                    Math.Max(entryPrice, peakPrice), Math.Min(entryPrice, peakPrice), peakPrice);
                decimal retraceMove = 0.5m / eurPerPriceUnit + scenario.SpreadPrice;
                decimal retracePrice = tradeEvent.Side == "BUY"
                    ? entryPrice + retraceMove
                    : entryPrice - retraceMove;
                AddCandle(candles, ref time, peakPrice,
                    Math.Max(peakPrice, retracePrice), Math.Min(peakPrice, retracePrice), retracePrice);
                currentPrice = retracePrice;
                continue;
            }

            decimal exitMove = (tradeEvent.ExitReason == "TP"
                ? scenario.TakeProfitEur
                : scenario.StopLossEur) / eurPerPriceUnit + scenario.SpreadPrice + 1m / eurPerPriceUnit;
            decimal exitPrice = tradeEvent.Side switch
            {
                "BUY" when tradeEvent.ExitReason == "TP" => entryPrice + exitMove,
                "BUY" => entryPrice - exitMove,
                "SELL" when tradeEvent.ExitReason == "TP" => entryPrice - exitMove,
                _ => entryPrice + exitMove
            };
            AddCandle(candles, ref time, entryPrice,
                Math.Max(entryPrice, exitPrice), Math.Min(entryPrice, exitPrice), exitPrice);
            currentPrice = exitPrice;
        }

        return candles.ToArray();
    }

    private static void AddCandle(List<CandleRow> candles, ref DateTime timeUtc,
        decimal open, decimal high, decimal low, decimal close)
    {
        candles.Add(new CandleRow
        {
            TimeUtc = timeUtc,
            Open = open,
            High = high,
            Low = low,
            Close = close,
            TickVolume = 100
        });
        timeUtc = timeUtc.AddMinutes(1);
    }

    private static ReversalStrategyParameters CreateParameters(Scenario scenario)
    {
        DateTime fxStart = new(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);
        // The triple-rollover weekday/time is not supplied, so keep swap accounting explicitly unverified and excluded.
        return new ReversalStrategyParameters
        {
            StrategyType = "TrendContinuation",
            MarginPerTradeEur = scenario.MarginEur,
            EntryMoveEur = scenario.EntryMoveEur,
            ReversalMoveEur = scenario.ReversalMoveEur,
            LookbackMinutes = scenario.LookbackMinutes,
            SpreadPips = scenario.SpreadPips,
            SpreadPrice = scenario.SpreadPrice,
            EffectiveLeverage = scenario.EffectiveLeverage,
            SwapLong = scenario.RequestedSwapLong,
            SwapShort = scenario.RequestedSwapShort,
            SwapCalculationType = "",
            SwapRollover3Days = null,
            SwapPeriodHours = 24,
            HasSwapPeriodMetadata = false,
            SwapTimeMinutes = 22 * 60,
            HasSwapTimeMetadata = false,
            ChargeSwapAtWeekends = false,
            HasWeekendSwapMetadata = false,
            Volume = scenario.Volume,
            LotSize = scenario.LotSize,
            MinVolume = scenario.Volume,
            MaxVolume = scenario.Volume,
            StepVolume = 1,
            ContractSizePerLot = scenario.ContractSizePerLot,
            ExpectedBuyMarginEur = scenario.MarginEur,
            ExpectedSellMarginEur = scenario.MarginEur,
            ExpectedMarginVolume = scenario.Volume,
            RawLotSizeProtocol = scenario.LotSize,
            MeasurementUnits = "synthetic regression fixture",
            InstrumentCode = scenario.InstrumentCode,
            QuoteCurrency = scenario.QuoteCurrency,
            AccountCurrency = "EUR",
            HistoricalCurrencyRates = new HistoricalCurrencyRateSeries("EUR", scenario.QuoteCurrency,
                [new HistoricalFxRate(fxStart, scenario.EurToQuoteRate)],
                scenario.FxSymbolId, scenario.FxSymbolCode, sourceIsInverse: true),
            HistoricalCurrencyRateMaximumAge = TimeSpan.FromDays(7),
            InstrumentMetadataFromCTrader = false,
            SwapFree = false,
            IncludePreviousTradePeriod = scenario.IncludePreviousTradePeriod,
            StopLossEur = scenario.StopLossEur,
            TakeProfitEur = scenario.TakeProfitEur,
            TrailingStopEur = scenario.TrailingStopEur,
            ConcurrentTrades = scenario.ConcurrentTrades
        };
    }

    private static void AssertNear(decimal expected, decimal actual) =>
        Assert.InRange(Math.Abs(expected - actual), 0m, 0.000001m);

    private static readonly Scenario Japan225 = new(
        "JAPAN 225", "JAPAN 225", "JPY", 1_000, 100, 1m, 34.95m, 100m, 0.1m,
        2m, 6m, 3m, 5m, 1m, 15, false, 1, 160m, 10m, 10m, 30_010m, 187.5625m,
        3001m, 3001, "EURJPY", 0m, 0m,
        [new("BUY", "TP"), new("SELL", "Stop Loss"), new("BUY", "Trailing SL"), new("SELL", "TP")],
        new ExpectedResult(4, 2, 2, 2, 1, 1, 0, 11.025m, 11m, 0.025m, 0m, 11m, 3m));

    private static readonly Scenario XauUsd = new(
        "XAUUSD", "XAUUSD", "USD", 400, 10_000, 100m, 135.79m, 100m, 0.21m,
        5m, 10m, 10m, 5m, 3m, 15, true, 3, 1.1m, 0.04m, 4m, 8_000m,
        7_272.727272727272727272727273m, 2_000m, 3002, "EURUSD", -2.0895m, -1.92m,
        [new("BUY", "TP"), new("SELL", "Stop Loss"), new("BUY", "TP"), new("SELL", "TP")],
        new ExpectedResult(4, 2, 2, 3, 1, 0, 0,
            28.0545454545m, 25m, 3.0545454545m, 0m, 25m, 5m));

    private static readonly Scenario XbrUsd = new(
        "XBRUSD", "XBRUSD", "USD", 1_000, 10_000, 100m, 62.40m, 14m, 0.05m,
        5m, 20m, 10m, 5m, 4m, 60, false, 2, 1.1m, 0.1m, 10m, 800m,
        727.2727272727272727272727273m, 80m, 3002, "EURUSD", -1.584m, -1.497m,
        [new("BUY", "TP"), new("SELL", "Stop Loss"), new("BUY", "Trailing SL"), new("SELL", "TP")],
        new ExpectedResult(4, 2, 2, 2, 1, 1, 0,
            37.8181818182m, 36m, 1.8181818182m, 0m, 36m, 10m));

    private sealed record Scenario(
        string InstrumentCode,
        string InstrumentName,
        string QuoteCurrency,
        long Volume,
        long LotSize,
        decimal ContractSizePerLot,
        decimal MarginEur,
        decimal EffectiveLeverage,
        decimal SpreadPrice,
        decimal StopLossEur,
        decimal TakeProfitEur,
        decimal TrailingStopEur,
        decimal EntryMoveEur,
        decimal ReversalMoveEur,
        int LookbackMinutes,
        bool IncludePreviousTradePeriod,
        int ConcurrentTrades,
        decimal EurToQuoteRate,
        decimal ExpectedLots,
        decimal ExpectedContractUnits,
        decimal ExpectedQuoteExposure,
        decimal ExpectedEurExposure,
        decimal StartPrice,
        long FxSymbolId,
        string FxSymbolCode,
        decimal RequestedSwapLong,
        decimal RequestedSwapShort,
        IReadOnlyList<SyntheticEvent> Events,
        ExpectedResult? Expected)
    {
        public decimal SpreadPips => InstrumentCode == "JAPAN 225" ? 0.1m : InstrumentCode == "XAUUSD" ? 21m : 5m;
        public decimal QuoteToEurRate => 1m / EurToQuoteRate;
    }

    private sealed record SyntheticEvent(string Side, string ExitReason);

    private sealed record ExpectedResult(
        int TradeCount,
        int BuyCount,
        int SellCount,
        int TakeProfitCount,
        int StopLossCount,
        int TrailingStopCount,
        int EndOfHistoryCount,
        decimal GrossPriceProfitEur,
        decimal GrossProfitEur,
        decimal SpreadCostEur,
        decimal SwapEur,
        decimal NetProfitEur,
        decimal MaximumDrawdownEur);
}
