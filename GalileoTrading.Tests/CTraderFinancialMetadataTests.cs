using System.Text.Json;
using GalileoTrading.Models;
using GalileoTrading.Services;
using Google.Protobuf;
using OpenAPI.Net;

namespace GalileoTrading.Tests;

public sealed class CTraderFinancialMetadataTests
{
    [Fact]
    public void MapSymbol_PreservesProtocolUnitsAndDerivesContractSizeSeparately()
    {
        var symbol = new ProtoOASymbol
        {
            SymbolId = 1,
            Digits = 2,
            PipPosition = 1,
            LotSize = 10_000_000,
            MinVolume = 100,
            MaxVolume = 10_000_000,
            StepVolume = 100
        };
        byte[] fieldTagAndValue = [0xC2, 0x02, 0x05, (byte)'u', (byte)'n', (byte)'i', (byte)'t', (byte)'s'];
        ProtoOASymbol withMeasurementUnits = ProtoOASymbol.Parser.ParseFrom(
            MessageExtensions.ToByteArray(symbol).Concat(fieldTagAndValue).ToArray());
        var mapped = CTraderFinancialMetadataMapper.MapSymbol(withMeasurementUnits);

        Assert.Equal("units", mapped.MeasurementUnits);
        Assert.Contains("field 40", mapped.MeasurementUnitsSource);
        Assert.Equal(10_000_000, mapped.RawLotSizeProtocol);
        Assert.Equal(100_000m, mapped.ContractSizePerLotDerived);
        Assert.Equal(100, mapped.RawMinVolumeProtocol);
        Assert.Equal(10_000_000, mapped.RawMaxVolumeProtocol);
        Assert.Equal(100, mapped.RawStepVolumeProtocol);
        Assert.Equal(2, mapped.Digits);
        Assert.Equal(1, mapped.PipPosition);
        Assert.Null(mapped.MinimumPriceStep);
        Assert.Contains("does not expose", mapped.MinimumPriceStepAvailability);
    }

    [Fact]
    public void MapSymbol_RetainsPerSymbolScheduleTimezoneAndHolidayWithoutInventingHistoricalValidity()
    {
        DateTime capturedAtUtc = DateTime.SpecifyKind(new DateTime(2026, 12, 31, 12, 0, 0), DateTimeKind.Utc);
        var symbol = new ProtoOASymbol
        {
            SymbolId = 41,
            ScheduleTimeZone = "Europe/London"
        };
        symbol.Schedule.Add(new ProtoOAInterval { StartSecond = 86_400, EndSecond = 172_800 });
        symbol.Holiday.Add(new ProtoOAHoliday
        {
            HolidayId = 9,
            Name = "Test holiday",
            ScheduleTimeZone = "Europe/London",
            HolidayDate = 20_000,
            IsRecurring = false,
            StartSecond = 0,
            EndSecond = 86_400
        });

        InstrumentFinancialMetadata mapped = CTraderFinancialMetadataMapper.MapSymbol(symbol, capturedAtUtc);
        TradingCalendarSnapshot calendar = Assert.IsType<TradingCalendarSnapshot>(mapped.TradingCalendar);
        TradingCalendarPeriodSnapshot period = Assert.Single(calendar.Periods);
        TradingSessionIntervalSnapshot interval = Assert.Single(period.WeeklyIntervals);
        TradingHolidaySnapshot holiday = Assert.Single(period.Holidays);

        Assert.Equal(capturedAtUtc, calendar.CapturedAtUtc);
        Assert.Equal(41, calendar.SymbolId);
        Assert.Null(period.EffectiveFromUtc);
        Assert.Null(period.EffectiveToUtcExclusive);
        Assert.Equal("Europe/London", period.ScheduleTimeZone);
        Assert.Equal(86_400u, interval.StartSecond);
        Assert.Equal(172_800u, interval.EndSecond);
        Assert.Equal(20_000L, holiday.HolidayDateEpochDays);
        Assert.False(holiday.IsRecurring);
        Assert.Equal("Europe/London", holiday.ScheduleTimeZone);
        Assert.Equal(0, holiday.StartSecond);
        Assert.Equal(86_400, holiday.EndSecond);
    }

    [Fact]
    public void MapSymbol_DistinguishesMissingOptionalMetadataFromZero()
    {
        var mapped = CTraderFinancialMetadataMapper.MapSymbol(new ProtoOASymbol
        {
            SymbolId = 1,
            Digits = 2,
            PipPosition = 1
        });

        Assert.Null(mapped.MeasurementUnits);
        Assert.Null(mapped.RawLotSizeProtocol);
        Assert.Null(mapped.RawMinVolumeProtocol);
        Assert.Null(mapped.PreciseTradingCommissionRateRaw);
        Assert.Null(mapped.PnlConversionFeeRateRaw);
        Assert.Null(mapped.LeverageId);
    }

    [Fact]
    public void MapSymbol_PreservesSwapAndRolloverMetadataSeparately()
    {
        var mapped = CTraderFinancialMetadataMapper.MapSymbol(new ProtoOASymbol
        {
            SymbolId = 1,
            Digits = 2,
            PipPosition = 1,
            SwapLong = 1.25,
            SwapShort = -2.5,
            SwapCalculationType = ProtoOASwapCalculationType.Percentage,
            SwapRollover3Days = ProtoOADayOfWeek.Wednesday,
            SwapPeriod = 24,
            SwapTime = 120,
            SkipSWAPPeriods = 1,
            ChargeSwapAtWeekends = true,
            RolloverCommission = 3_000_000_000,
            SkipRolloverDays = 2,
            RolloverCommission3Days = ProtoOADayOfWeek.Friday
        });

        Assert.Equal(1.25m, mapped.SwapLong);
        Assert.Equal(-2.5m, mapped.SwapShort);
        Assert.Equal("Percentage", mapped.SwapCalculationType);
        Assert.Equal((int)ProtoOADayOfWeek.Wednesday, mapped.SwapRollover3Days);
        Assert.Equal(24, mapped.SwapPeriodHours);
        Assert.Equal(120, mapped.SwapTimeMinutesUtc);
        Assert.Equal(1, mapped.SkipSwapPeriods);
        Assert.True(mapped.ChargeSwapAtWeekends);
        Assert.Equal(3_000_000_000, mapped.RolloverCommissionRaw);
        Assert.Equal(2, mapped.SkipRolloverDays);
        Assert.Equal((int)ProtoOADayOfWeek.Friday, mapped.RolloverCommission3Days);
    }

    [Theory]
    [InlineData(1, 5_000_000_000L, 50.0, "USD per 1,000,000 USD traded")]
    [InlineData(2, 1_500_000_000L, 15.0, "USD per lot")]
    [InlineData(3, 500L, 0.005, "percent of traded value")]
    [InlineData(4, 1_500_000_000L, 15.0, "quote currency per lot")]
    public void DecodeTradingCommissionRate_UsesDocumentedPerTypeScale(
        int type, long raw, double expected, string unit)
    {
        var decoded = CTraderFinancialMetadataMapper.DecodeTradingCommissionRate(type, raw);

        Assert.Equal((decimal)expected, decoded.Value);
        Assert.Equal(unit, decoded.Unit);
    }

    [Fact]
    public void MapSymbol_ReportsCommissionAndConversionFeeWithoutPretendingTheyAreIncludedInPnl()
    {
        var mapped = CTraderFinancialMetadataMapper.MapSymbol(new ProtoOASymbol
        {
            SymbolId = 1,
            Digits = 2,
            PipPosition = 1,
            CommissionType = (ProtoOACommissionType)3,
            PreciseTradingCommissionRate = 500,
            MinCommissionType = ProtoOAMinCommissionType.QuoteCurrency,
            PreciseMinCommission = 250_000_000,
            MinCommissionAsset = "USD",
            PnlConversionFeeRate = 1
        });

        Assert.Equal(500, mapped.PreciseTradingCommissionRateRaw);
        Assert.Equal(0.005m, mapped.TradingCommissionRate);
        Assert.Equal("percent of traded value", mapped.TradingCommissionRateUnit);
        Assert.Equal((int)ProtoOAMinCommissionType.QuoteCurrency, mapped.MinCommissionTypeValue);
        Assert.Equal("QuoteCurrency", mapped.MinCommissionType);
        Assert.Equal("USD", mapped.MinCommissionAsset);
        Assert.Equal(250_000_000, mapped.PreciseMinCommissionRaw);
        Assert.Equal(2.5m, mapped.PreciseMinCommissionAmount);
        Assert.Equal(1, mapped.PnlConversionFeeRateRaw);
        Assert.Equal(0.01m, mapped.PnlConversionFeePercent);
        Assert.Equal(0.0001m, mapped.PnlConversionFeeFraction);
        Assert.Equal(0.0001m, CTraderFinancialMetadataMapper.DecodePnlConversionFeeFraction(1));
    }

    [Fact]
    public void DecodePnlConversionFeeFraction_RejectsNegativeProtocolValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CTraderFinancialMetadataMapper.DecodePnlConversionFeeFraction(-1));
    }

    [Fact]
    public void DecodeTradingCommissionRate_RejectsNegativeProtocolValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CTraderFinancialMetadataMapper.DecodeTradingCommissionRate(1, -1));
    }

    [Fact]
    public void ExpectedMargin_FromProtocolRetainsBothDirectionsRawValuesAndMoneyDigits()
    {
        var margin = ExpectedMargin.FromProtocol(25_000, 12_345, 6_789, 2);

        Assert.Equal(25_000, margin.Volume);
        Assert.Equal(123.45m, margin.BuyMargin);
        Assert.Equal(67.89m, margin.SellMargin);
        Assert.Equal(12_345, margin.RawBuyMargin);
        Assert.Equal(6_789, margin.RawSellMargin);
        Assert.Equal(2u, margin.MoneyDigits);
    }

    [Fact]
    public void ExpectedMargin_FromProtocolRetainsZeroMoneyDigitsAndRejectsUnsupportedScale()
    {
        Assert.Equal(123m, ExpectedMargin.FromProtocol(100, 123, 456, 0).BuyMargin);
        Assert.Throws<ArgumentOutOfRangeException>(() => ExpectedMargin.FromProtocol(100, 1, 1, 29));
        Assert.Throws<ArgumentOutOfRangeException>(() => ExpectedMargin.FromProtocol(100, -1, 1, 0));
    }

    [Fact]
    public void HistoricalCurrencyRateSeries_RetainsSourceSymbolAndInverseDirection()
    {
        var series = new HistoricalCurrencyRateSeries("EUR", "USD",
            [new HistoricalFxRate(DateTime.SpecifyKind(new DateTime(2026, 1, 1), DateTimeKind.Utc), 1.1m)],
            sourceSymbolId: 99, sourceSymbolCode: "USDEUR", sourceIsInverse: true);

        Assert.Equal(99, series.SourceSymbolId);
        Assert.Equal("USDEUR", series.SourceSymbolCode);
        Assert.True(series.SourceIsInverse);
    }

    [Fact]
    public void DynamicLeverageTierSnapshot_ConvertsProtocolCentsAndRetainsUsdCentBoundary()
    {
        var mappedTiers = CTraderFinancialMetadataMapper.MapLeverageTiers([
            new ProtoOADynamicLeverageTier { Volume = 5_000_000_000, Leverage = 30_000 }
        ]);
        var tier = Assert.Single(mappedTiers);

        Assert.Equal(5_000_000_000, tier.MaxUsdVolumeCents);
        Assert.Equal(300m, tier.Leverage);
    }

    [Fact]
    public void FinancialSnapshot_RoundTripsAsMachineReadableJsonWithoutCredentials()
    {
        var snapshot = new BacktestFinancialSnapshot
        {
            CapturedAtUtc = DateTimeOffset.Parse("2026-01-02T03:04:05Z"),
            AccountName = "Pepperstone DEMO account",
            AccountNameSource = "Broker/environment label",
            AccountId = 42,
            AccountCurrency = "EUR",
            SimulationCapital = 725m,
            SimulationCapitalCurrency = "EUR",
            SimulationCapitalSource = "Odhadovaná FreeMargin = Balance − UsedMargin",
            SimulationCapitalIsEstimatedFreeMargin = true,
            AccountBalance = 1_200m,
            AccountBalanceIsAvailable = true,
            AccountUsedMargin = 475m,
            AccountUsedMarginIsAvailable = true,
            AccountUsedMarginSource = "Sum of position margins",
            AccountEquity = null,
            AccountFreeMargin = null,
            AccountEquitySource = "Not available",
            AccountGrossUnrealizedPnl = 0m,
            AccountNetUnrealizedPnl = 0m,
            AccountUnrealizedPnlIsAvailable = true,
            AccountUnrealizedPnlStatus = "Confirmed empty positions",
            SymbolId = 7,
            SymbolCode = "XAUUSD",
            InstrumentMetadata = new InstrumentFinancialMetadata
            {
                MeasurementUnits = "troy ounce",
                RawLotSizeProtocol = 100_000,
                TradingCalendar = new TradingCalendarSnapshot
                {
                    CapturedAtUtc = DateTime.SpecifyKind(new DateTime(2026, 1, 1), DateTimeKind.Utc),
                    Source = "cTrader current snapshot",
                    Periods = [new TradingCalendarPeriodSnapshot
                    {
                        ScheduleTimeZone = "UTC",
                        WeeklyIntervals = [new TradingSessionIntervalSnapshot(0, 60)]
                    }]
                }
            },
            HistoricalM1Verification = new HistoricalM1VerificationSnapshot
            {
                Status = M1HistoryCompletenessStatus.Unverifiable,
                Diagnostic = "Missing historical schedule validity",
                FromUtc = DateTime.SpecifyKind(new DateTime(2026, 1, 1), DateTimeKind.Utc),
                ToUtcExclusive = DateTime.SpecifyKind(new DateTime(2026, 1, 2), DateTimeKind.Utc)
            },
            StrategyType = "TrendContinuation",
            TradeCount = 3,
            BuyTradeCount = 2,
            SellTradeCount = 1,
            GrossPriceProfitEur = -1m,
            GrossProfitEur = -1.5m,
            SpreadCostEur = 0.5m,
            SwapEur = -0.1m,
            NetProfitEur = -1.6m,
            ApiVolume = 100,
            Lots = 0.001m,
            ContractSizePerLot = 1_000m,
            ContractUnits = 1m,
            BuyMarginEur = 50m,
            SellMarginEur = 55m,
            AppliedSizingMarginEur = 55m,
            MarginResponseVolume = 100,
            MarginRawBuy = 5_000,
            MarginRawSell = 5_500,
            MarginMoneyDigits = 2,
            HistoricalFxSourceSymbolId = 99,
            HistoricalFxSourceSymbolCode = "USDEUR",
            HistoricalFxSourceWasInverse = true,
            DynamicLeverageTiers = [new DynamicLeverageTierSnapshot(1_000_000, 30_000)],
            Costs = new BacktestCostInclusionSnapshot
            {
                SpreadIncluded = true,
                TradingCommissionIncluded = false,
                PnlConversionFeeIncluded = false,
                ExclusionReason = "Not modeled"
            }
        };

        string json = JsonSerializer.Serialize(snapshot);
        var roundTrip = JsonSerializer.Deserialize<BacktestFinancialSnapshot>(json);

        Assert.NotNull(roundTrip);
        Assert.Equal(snapshot.AccountId, roundTrip.AccountId);
        Assert.Equal(snapshot.SymbolCode, roundTrip.SymbolCode);
        Assert.Equal(snapshot.SimulationCapital, roundTrip.SimulationCapital);
        Assert.Equal(snapshot.SimulationCapitalSource, roundTrip.SimulationCapitalSource);
        Assert.True(roundTrip.SimulationCapitalIsEstimatedFreeMargin);
        Assert.Equal(snapshot.AccountBalance, roundTrip.AccountBalance);
        Assert.Equal(snapshot.AccountUsedMargin, roundTrip.AccountUsedMargin);
        Assert.True(roundTrip.AccountUsedMarginIsAvailable);
        Assert.Null(roundTrip.AccountEquity);
        Assert.Null(roundTrip.AccountFreeMargin);
        Assert.Equal(snapshot.AccountEquitySource, roundTrip.AccountEquitySource);
        Assert.Equal(0m, roundTrip.AccountGrossUnrealizedPnl);
        Assert.Equal(0m, roundTrip.AccountNetUnrealizedPnl);
        Assert.True(roundTrip.AccountUnrealizedPnlIsAvailable);
        Assert.Equal(snapshot.AccountUnrealizedPnlStatus, roundTrip.AccountUnrealizedPnlStatus);
        Assert.Equal(snapshot.InstrumentMetadata?.MeasurementUnits, roundTrip.InstrumentMetadata?.MeasurementUnits);
        Assert.Equal(snapshot.InstrumentMetadata?.TradingCalendar?.Source,
            roundTrip.InstrumentMetadata?.TradingCalendar?.Source);
        Assert.Equal(snapshot.HistoricalM1Verification?.Status,
            roundTrip.HistoricalM1Verification?.Status);
        Assert.Equal(snapshot.StrategyType, roundTrip.StrategyType);
        Assert.Equal(snapshot.BuyTradeCount, roundTrip.BuyTradeCount);
        Assert.Equal(snapshot.SellTradeCount, roundTrip.SellTradeCount);
        Assert.Equal(snapshot.GrossPriceProfitEur, roundTrip.GrossPriceProfitEur);
        Assert.Equal(snapshot.NetProfitEur, roundTrip.NetProfitEur);
        Assert.Equal(snapshot.BuyMarginEur, roundTrip.BuyMarginEur);
        Assert.Equal(snapshot.SellMarginEur, roundTrip.SellMarginEur);
        Assert.Equal(snapshot.HistoricalFxSourceSymbolCode, roundTrip.HistoricalFxSourceSymbolCode);
        Assert.True(roundTrip.HistoricalFxSourceWasInverse);
        Assert.Equal(snapshot.DynamicLeverageTiers[0], roundTrip.DynamicLeverageTiers[0]);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);
    }
}
