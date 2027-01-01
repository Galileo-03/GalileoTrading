using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class TradeEconomicsTests
{
    [Fact]
    public void CalculatePriceProfitEur_LongUsdPositionConvertsToEur()
    {
        decimal profit = TradeEconomicsCalculator.CalculatePriceProfitEur(
            "BUY", volume: 100, lotSize: 100, contractSizePerLot: 100m,
            entryPrice: 2000m, exitPrice: 2010m,
            quoteCurrency: "USD", accountCurrency: "EUR", quoteToAccountCurrencyRate: 0.90m);

        Assert.Equal(900m, profit);
    }

    [Fact]
    public void CalculatePriceProfitEur_ShortUsdPositionConvertsToEur()
    {
        decimal profit = TradeEconomicsCalculator.CalculatePriceProfitEur(
            "SELL", volume: 100, lotSize: 100, contractSizePerLot: 100m,
            entryPrice: 2000m, exitPrice: 1990m,
            quoteCurrency: "USD", accountCurrency: "EUR", quoteToAccountCurrencyRate: 0.90m);

        Assert.Equal(900m, profit);
    }

    [Theory]
    [InlineData("BUY", 100.0, 101.0, 1.0)]
    [InlineData("BUY", 100.0, 99.0, -1.0)]
    [InlineData("SELL", 100.0, 99.0, 1.0)]
    [InlineData("SELL", 100.0, 101.0, -1.0)]
    public void CalculatePriceProfitEur_EurInstrumentHasNoImplicitFx(string side,
        double entry, double exit, double expected)
    {
        decimal profit = TradeEconomicsCalculator.CalculatePriceProfitEur(
            side, volume: 100, lotSize: 100, contractSizePerLot: 1m,
            entryPrice: (decimal)entry, exitPrice: (decimal)exit,
            quoteCurrency: "EUR", accountCurrency: "EUR", quoteToAccountCurrencyRate: null);

        Assert.Equal((decimal)expected, profit);
    }

    [Fact]
    public void CalculatePriceProfitEur_MissingUsdToEurRateThrows()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.CalculatePriceProfitEur(
                "BUY", volume: 100, lotSize: 100, contractSizePerLot: 100m,
                entryPrice: 2000m, exitPrice: 2010m,
                quoteCurrency: "USD", accountCurrency: "EUR", quoteToAccountCurrencyRate: null));

        Assert.Contains("USD/EUR", exception.Message);
    }

    [Fact]
    public void CalculatePriceProfitEur_MissingQuoteCurrencyThrows()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.CalculatePriceProfitEur(
                "BUY", volume: 100, lotSize: 100, contractSizePerLot: 100m,
                entryPrice: 2000m, exitPrice: 2010m,
                quoteCurrency: "", accountCurrency: "EUR", quoteToAccountCurrencyRate: null));

        Assert.Contains("Měna kotace", exception.Message);
    }

    [Fact]
    public void CTraderLotSizeCents_ConvertsToApiUnitsAndContractSize()
    {
        Assert.Equal(10000000, TradeEconomicsCalculator.GetApiUnitsPerLot(10000000));
        Assert.Equal(100000m, TradeEconomicsCalculator.GetContractSizePerLot(10000000));
        Assert.Equal(10000, TradeEconomicsCalculator.GetApiUnitsPerLot(10000));
        Assert.Equal(100m, TradeEconomicsCalculator.GetContractSizePerLot(10000));
        Assert.Equal(0, TradeEconomicsCalculator.GetApiUnitsPerLot(0));
        Assert.Equal(101, TradeEconomicsCalculator.GetApiUnitsPerLot(101));
        Assert.Equal(0m, TradeEconomicsCalculator.GetContractSizePerLot(0));
    }

    [Fact]
    public void CTraderVolumeAndLotSizeUseSameCentiUnitScaleForExposureAndPnl()
    {
        const long protocolLotSize = 10_000_000;
        const long protocolVolume = 100_000;
        decimal lots = TradeEconomicsCalculator.CalculateLots(protocolVolume, protocolLotSize);
        decimal contractUnits = lots * TradeEconomicsCalculator.GetContractSizePerLot(protocolLotSize);
        decimal profit = TradeEconomicsCalculator.CalculatePriceProfitEur(
            "BUY", protocolVolume, protocolLotSize, 100_000m,
            entryPrice: 1.1000m, exitPrice: 1.1001m,
            quoteCurrency: "EUR", accountCurrency: "EUR", quoteToAccountCurrencyRate: null);

        Assert.Equal(0.01m, lots);
        Assert.Equal(1_000m, contractUnits);
        Assert.Equal(10_000_000, TradeEconomicsCalculator.GetApiUnitsPerLot(protocolLotSize));
        Assert.Equal(100_000m, TradeEconomicsCalculator.GetContractSizePerLot(protocolLotSize));
        Assert.Equal(0.1m, profit);
    }

    [Fact]
    public void CalculateLots_ConvertsApiUnitsToLots()
    {
        Assert.Equal(2.5m, TradeEconomicsCalculator.CalculateLots(250, 100));
    }

    [Fact]
    public void TryGetAlignedVolume_AcceptsMinimumMaximumAndStep()
    {
        Assert.True(TradeEconomicsCalculator.TryGetAlignedVolume(100, 100, 1000, 100, 5m, out long volume));
        Assert.Equal(500, volume);
    }

    [Fact]
    public void TryGetAlignedVolume_RejectsVolumeOutsideMaximum()
    {
        Assert.False(TradeEconomicsCalculator.TryGetAlignedVolume(100, 100, 1000, 100, 10.5m, out _));
    }

    [Fact]
    public void TryGetAlignedVolume_RejectsVolumeOffStep()
    {
        Assert.False(TradeEconomicsCalculator.TryGetAlignedVolume(100, 100, 1000, 100, 1.5m, out _));
    }

    [Fact]
    public void AlignVolumeDown_RoundsToPreviousStepWithinMaximum()
    {
        long volume = TradeEconomicsCalculator.AlignVolumeDown(100, 100, 1000, 100, 3.75m);
        Assert.Equal(300, volume);
    }

    [Fact]
    public void AlignVolumeDown_ClampsToMaximum()
    {
        long volume = TradeEconomicsCalculator.AlignVolumeDown(100, 100, 1000, 100, 25m);
        Assert.Equal(1000, volume);
    }

    [Theory]
    [InlineData(0, 100, 100, 100)]
    [InlineData(100, 0, 100, 100)]
    [InlineData(100, 100, 0, 100)]
    [InlineData(100, 100, 100, 0)]
    public void TryGetAlignedVolume_InvalidMetadataReturnsFalse(long lotSize, long minVolume,
        long maxVolume, long stepVolume)
    {
        Assert.False(TradeEconomicsCalculator.TryGetAlignedVolume(lotSize, minVolume, maxVolume, stepVolume, 1m, out _));
    }

    [Fact]
    public void CalculateRequiredMarginEur_AppliesLeverage()
    {
        Assert.Equal(100m, TradeEconomicsCalculator.CalculateRequiredMarginEur(1000m, 10m));
        Assert.Equal(50m, TradeEconomicsCalculator.CalculateRequiredMarginEur(1000m, 20m));
    }

    [Fact]
    public void CalculateRequiredMarginEur_InvalidLeverageThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TradeEconomicsCalculator.CalculateRequiredMarginEur(1000m, 0m));
    }

    [Fact]
    public void SelectLargestVolumeWithinMargin_UsesTargetAndAvailableMargin()
    {
        var margins = new Dictionary<long, decimal>
        {
            [100] = 25m,
            [200] = 50m,
            [300] = 75m,
            [400] = 100m
        };

        Assert.Equal(300, TradeEconomicsCalculator.SelectLargestVolumeWithinMargin(margins, 100m, 75m));
    }

    [Fact]
    public void SelectLargestVolumeWithinMargin_ReturnsNullWhenNoVolumeIsAffordable()
    {
        var margins = new Dictionary<long, decimal>
        {
            [100] = 25m,
            [200] = 50m
        };

        Assert.Null(TradeEconomicsCalculator.SelectLargestVolumeWithinMargin(margins, 20m, 20m));
    }

    [Fact]
    public void CalculateSpreadCostEur_UsesLotsContractSizeAndCurrencyRate()
    {
        decimal spread = TradeEconomicsCalculator.CalculateSpreadCostEur(
            volume: 100, lotSize: 100, contractSizePerLot: 100m, spreadPrice: 2m,
            quoteCurrency: "USD", accountCurrency: "EUR", quoteToAccountCurrencyRate: 0.90m);

        Assert.Equal(180m, spread);
    }

    [Fact]
    public void CalculatePriceProfitEur_InvalidSideThrows()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TradeEconomicsCalculator.CalculatePriceProfitEur(
                "HOLD", volume: 100, lotSize: 100, contractSizePerLot: 1m,
                entryPrice: 100m, exitPrice: 101m,
                quoteCurrency: "EUR", accountCurrency: "EUR", quoteToAccountCurrencyRate: null));
    }

    [Fact]
    public void HistoricalFxRate_UsesDirectPairAndTimeSpecificClose()
    {
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
        [
            new HistoricalFxRate(Utc(10, 0), 1.25m),
            new HistoricalFxRate(Utc(10, 1), 1.5m)
        ]);

        Assert.Equal(1.5m, TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            rates, "EUR", "USD", Utc(10, 2), TimeSpan.FromMinutes(5)));
        Assert.Equal(1.25m, TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            rates, "EUR", "USD", Utc(10, 1), TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void HistoricalFxRate_DoesNotUseCloseFromTheSameUnfinishedMinute()
    {
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
        [
            new HistoricalFxRate(Utc(10, 0), 1.25m),
            new HistoricalFxRate(Utc(10, 1), 1.5m)
        ]);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
                rates, "EUR", "USD", Utc(10, 0), TimeSpan.FromMinutes(5)));
        var conversion = TradeEconomicsCalculator.GetHistoricalCurrencyConversion(
            rates, "EUR", "USD", Utc(10, 1), TimeSpan.FromMinutes(5));

        Assert.Contains("dokončený historický M1 kurz", exception.Message);
        Assert.Equal(1.25m, conversion.Rate);
        Assert.Equal(Utc(10, 0), conversion.SourceRate?.TimeUtc);
        Assert.Equal(Utc(10, 1), conversion.SourceRate?.AvailableAtUtc);
    }

    [Fact]
    public void HistoricalFxRate_InvertsEurUsdForUsdToEur()
    {
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(Utc(10, 0), 1.25m)]);

        decimal usdToEur = TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            rates, "USD", "EUR", Utc(10, 1), TimeSpan.FromMinutes(5));
        decimal profitEur = TradeEconomicsCalculator.CalculatePriceProfitEur(
            "BUY", volume: 100, lotSize: 100, contractSizePerLot: 100m,
            entryPrice: 2000m, exitPrice: 2001m, quoteCurrency: "USD", accountCurrency: "EUR",
            quoteToAccountCurrencyRate: usdToEur);

        Assert.Equal(0.8m, usdToEur);
        Assert.Equal(80m, profitEur);
    }

    [Fact]
    public void HistoricalFxRate_EurJpyInverseAndJpyEurDirectBothConvertJpyToEurCorrectly()
    {
        DateTime minute = Utc(10, 0);
        var eurJpy = new HistoricalCurrencyRateSeries("EUR", "JPY",
            [new HistoricalFxRate(minute, 160m)], sourceSymbolCode: "EURJPY", sourceIsInverse: true);
        var jpyEur = new HistoricalCurrencyRateSeries("JPY", "EUR",
            [new HistoricalFxRate(minute, 1m / 160m)], sourceSymbolCode: "JPYEUR");

        decimal inversePair = TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            eurJpy, "JPY", "EUR", minute.AddMinutes(1), TimeSpan.FromMinutes(5));
        decimal directPair = TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            jpyEur, "JPY", "EUR", minute.AddMinutes(1), TimeSpan.FromMinutes(5));

        Assert.Equal(1m / 160m, inversePair);
        Assert.Equal(inversePair, directPair);
    }

    [Fact]
    public void HistoricalFxRate_CarriesLastRateForwardAcrossHolidayGap()
    {
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(Utc(10, 0), 1.25m)]);

        Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
                rates, "USD", "EUR", Utc(10, 7), TimeSpan.FromMinutes(5)));
        Assert.Equal(0.8m, TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            rates, "USD", "EUR", Utc(10, 0).AddDays(7), TimeSpan.FromDays(7)));
        Assert.Contains("chybí dokončený historický M1 kurz", Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
                rates, "USD", "EUR", Utc(9, 58), TimeSpan.Zero)).Message);
    }

    [Fact]
    public void HistoricalFxRate_RejectsWrongPairAndNonpositiveClose()
    {
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(Utc(10, 0), 1.25m)]);

        Assert.Throws<InvalidOperationException>(() =>
            TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
                rates, "GBP", "EUR", Utc(10, 0), TimeSpan.FromMinutes(5)));
        Assert.Throws<ArgumentException>(() => new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(Utc(10, 0), 0m)]));
    }

    [Fact]
    public void HistoricalFxRateSeries_DeduplicatesMatchingOverlappingCandles()
    {
        var timestamp = Utc(10, 0);
        var rates = new HistoricalCurrencyRateSeries("EUR", "USD",
        [
            new HistoricalFxRate(timestamp, 1.25m),
            new HistoricalFxRate(timestamp, 1.25m),
            new HistoricalFxRate(Utc(10, 1), 1.26m)
        ]);

        Assert.Equal(2, rates.Rates.Count);
        Assert.Equal(1.25m, TradeEconomicsCalculator.GetHistoricalCurrencyConversionRate(
            rates, "EUR", "USD", timestamp.AddMinutes(1), TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void HistoricalFxRateSeries_RejectsConflictingOverlappingCandles()
    {
        var timestamp = Utc(10, 0);

        var exception = Assert.Throws<ArgumentException>(() => new HistoricalCurrencyRateSeries("EUR", "USD",
        [
            new HistoricalFxRate(timestamp, 1.25m),
            new HistoricalFxRate(timestamp, 1.26m)
        ]));

        Assert.Contains("rozdílné kurzy", exception.Message);
    }

    [Fact]
    public void CurrencyConversionResolver_UsesAssetCodesAndIdentifiesInversePair()
    {
        var eurUsd = new InstrumentCatalogItem
        {
            Id = 10, Code = "EURUSD", BaseAssetCode = "EUR", QuoteAssetCode = "USD"
        };
        var selected = CurrencyConversionResolver.ResolveQuoteToAccount("USD", "EUR", [eurUsd]);

        Assert.NotNull(selected);
        Assert.Same(eurUsd, selected.Instrument);
        Assert.True(selected.Inverse);
        Assert.Null(CurrencyConversionResolver.ResolveQuoteToAccount("GBP", "EUR", [eurUsd]));
    }

    [Theory]
    [InlineData(0, 100, 100, 1000, 100)]
    [InlineData(100, 0, 100, 1000, 100)]
    [InlineData(100, 100, 200, 1000, 100)]
    [InlineData(1100, 100, 100, 1000, 100)]
    [InlineData(150, 100, 100, 1000, 100)]
    public void IsValidVolume_RejectsZeroOrMisalignedVolume(
        long volume, long lotSize, long minVolume, long maxVolume, long stepVolume)
    {
        Assert.False(TradeEconomicsCalculator.IsValidVolume(volume, lotSize, minVolume, maxVolume, stepVolume));
    }

    [Fact]
    public void IsValidVolume_AcceptsMinAndMaxAllowedSteps()
    {
        Assert.True(TradeEconomicsCalculator.IsValidVolume(100, 100, 100, 1000, 100));
        Assert.True(TradeEconomicsCalculator.IsValidVolume(1000, 100, 100, 1000, 100));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    public void Backtest_RejectsInvalidVolumeOrLotSize(long volume, long lotSize)
    {
        var parameters = ValidBacktestParameters();
        parameters.Volume = volume;
        parameters.LotSize = lotSize;

        Assert.Contains("objem", Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run([], 1000m, parameters)).Message);
    }

    [Fact]
    public void Backtest_RejectsMissingQuoteCurrencyAndContractSizeWithInstrumentName()
    {
        var parameters = ValidBacktestParameters();
        parameters.QuoteCurrency = "";
        Assert.Contains("GOLD", Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run([], 1000m, parameters)).Message);

        parameters = ValidBacktestParameters();
        parameters.ContractSizePerLot = 0m;
        Assert.Contains("GOLD", Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run([], 1000m, parameters)).Message);
    }

    [Fact]
    public void Backtest_RejectsMissingHistoricalFxSeriesBeforeRunning()
    {
        var parameters = ValidBacktestParameters();
        parameters.QuoteCurrency = "USD";

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run([], 1000m, parameters));

        Assert.Contains("GOLD", exception.Message);
        Assert.Contains("historická M1", exception.Message);
    }

    [Fact]
    public void Backtest_RejectsScalarFxForHistoricalSimulation()
    {
        var parameters = ValidBacktestParameters();
        parameters.QuoteCurrency = "USD";
        parameters.AccountCurrency = "EUR";
        parameters.HistoricalCurrencyRates = null;
        parameters.QuoteToAccountCurrencyRate = 0.90m;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run([], 1000m, parameters));

        Assert.Contains("skalární ani aktuální kurz není pro historický backtest povolen", exception.Message);
    }

    [Fact]
    public void Backtest_RejectsMissingLiveAndHistoricalFx()
    {
        var parameters = ValidBacktestParameters();
        parameters.QuoteCurrency = "USD";
        parameters.AccountCurrency = "EUR";
        parameters.HistoricalCurrencyRates = null;
        parameters.QuoteToAccountCurrencyRate = null;

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Run([], 1000m, parameters));

        Assert.Contains("GOLD", exception.Message);
        Assert.Contains("historická M1 řada", exception.Message);
    }

    [Fact]
    public void Optimize_RejectsInvalidSizingCandidateBeforeRunning()
    {
        var parameters = ValidBacktestParameters();

        Assert.Contains("kandidát", Assert.Throws<InvalidOperationException>(() =>
            new ReversalBacktester().Optimize([], 1000m, parameters, 1,
                [new BacktestSizingOption(100m, 0)], 100m)).Message);
    }

    [Fact]
    public void Optimize_CarriesValidVolumeAndContractMetadataIntoCandidates()
    {
        var parameters = ValidBacktestParameters();
        parameters.QuoteCurrency = "USD";
        parameters.InstrumentMetadataFromCTrader = true;
        var historicalRates = new HistoricalCurrencyRateSeries("EUR", "USD",
        [
            new HistoricalFxRate(Utc(9, 59), 1.25m),
            new HistoricalFxRate(Utc(10, 0), 1.25m)
        ]);
        parameters.HistoricalCurrencyRates = historicalRates;
        var candles = new[]
        {
            new CandleRow { TimeUtc = Utc(10, 0), Open = 100m, High = 101m, Low = 99m, Close = 100m },
            new CandleRow { TimeUtc = Utc(10, 1), Open = 100m, High = 101m, Low = 99m, Close = 100m }
        };

        var results = new ReversalBacktester().Optimize(candles, 1000m, parameters, 1,
            [new BacktestSizingOption(100m, 200)], 100m);

        Assert.Single(results);
        Assert.Equal(200, results[0].Parameters.Volume);
        Assert.Equal(100, results[0].Parameters.LotSize);
        Assert.Equal(2m, results[0].Parameters.ContractSizePerLot);
        Assert.Equal("USD", results[0].Parameters.QuoteCurrency);
        Assert.True(results[0].Parameters.InstrumentMetadataFromCTrader);
        Assert.Same(historicalRates, results[0].Parameters.HistoricalCurrencyRates);
    }

    private static DateTime Utc(int hour, int minute) =>
        new(2025, 1, 2, hour, minute, 0, DateTimeKind.Utc);

    private static ReversalStrategyParameters ValidBacktestParameters() => new()
    {
        InstrumentCode = "GOLD",
        MarginPerTradeEur = 100m,
        EffectiveLeverage = 10m,
        Volume = 100,
        LotSize = 100,
        MinVolume = 100,
        MaxVolume = 1000,
        StepVolume = 100,
        ContractSizePerLot = 2m,
        QuoteCurrency = "EUR",
        AccountCurrency = "EUR"
    };
}
