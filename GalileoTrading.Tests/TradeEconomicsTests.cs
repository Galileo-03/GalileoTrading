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
}
