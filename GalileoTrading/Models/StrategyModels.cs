using System.ComponentModel;

namespace GalileoTrading.Models;

public sealed record HistoricalFxRate(DateTime TimeUtc, decimal Close)
{
    public DateTime AvailableAtUtc => TimeUtc.AddMinutes(1);
}

public sealed record HistoricalCurrencyConversion(decimal Rate, HistoricalFxRate? SourceRate);

public sealed class HistoricalCurrencyRateSeries
{
    public HistoricalCurrencyRateSeries(string baseCurrency, string quoteCurrency, IEnumerable<HistoricalFxRate> rates,
        long? sourceSymbolId = null, string? sourceSymbolCode = null, bool sourceIsInverse = false)
    {
        ArgumentNullException.ThrowIfNull(rates);
        BaseCurrency = NormalizeCurrency(baseCurrency, nameof(baseCurrency));
        QuoteCurrency = NormalizeCurrency(quoteCurrency, nameof(quoteCurrency));
        SourceSymbolId = sourceSymbolId;
        SourceSymbolCode = sourceSymbolCode;
        SourceIsInverse = sourceIsInverse;
        if (BaseCurrency == QuoteCurrency)
            throw new ArgumentException("Základní a kotovací měna měnové řady se musí lišit.", nameof(quoteCurrency));

        var orderedRates = rates.OrderBy(rate => rate.TimeUtc).ToArray();
        if (orderedRates.Length == 0)
            throw new ArgumentException("Historická měnová řada neobsahuje žádné kurzy.", nameof(rates));
        var uniqueRates = new List<HistoricalFxRate>(orderedRates.Length);
        foreach (var rate in orderedRates)
        {
            if (rate.TimeUtc.Kind != DateTimeKind.Utc ||
                rate.TimeUtc.Ticks % TimeSpan.TicksPerMinute != 0 || rate.Close <= 0m)
                throw new ArgumentException("Historické M1 kurzy musí mít čas začátku v celé minutě UTC a kladnou zavírací cenu.", nameof(rates));
            if (uniqueRates.Count > 0 && uniqueRates[^1].TimeUtc == rate.TimeUtc)
            {
                if (uniqueRates[^1].Close != rate.Close)
                    throw new ArgumentException($"Historická měnová řada obsahuje rozdílné kurzy ve stejném čase {rate.TimeUtc:O}.", nameof(rates));
                continue;
            }
            uniqueRates.Add(rate);
        }
        Rates = Array.AsReadOnly(uniqueRates.ToArray());
    }

    public string BaseCurrency { get; }
    public string QuoteCurrency { get; }
    public long? SourceSymbolId { get; }
    public string? SourceSymbolCode { get; }
    public bool SourceIsInverse { get; }
    public IReadOnlyList<HistoricalFxRate> Rates { get; }

    private static string NormalizeCurrency(string currency, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(currency))
            throw new ArgumentException("Kód měny nesmí být prázdný.", parameterName);
        return currency.Trim().ToUpperInvariant();
    }
}

public sealed record BacktestSizingOption(decimal MarginEur, long Volume);

public sealed class ReversalStrategyParameters
{
    public string StrategyType { get; set; } = "TrendContinuation";
    public decimal MarginPerTradeEur { get; set; } = 100m;
    public decimal EntryMoveEur { get; set; } = 5m;
    public decimal ReversalMoveEur { get; set; } = 4m;
    public int LookbackMinutes { get; set; } = 15;
    public decimal SpreadPrice { get; set; }
    public decimal SpreadPips { get; set; }
    public decimal EffectiveLeverage { get; set; } = 1m;
    public decimal? SwapLong { get; set; }
    public decimal? SwapShort { get; set; }
    public string SwapCalculationType { get; set; } = "";
    public int? SwapRollover3Days { get; set; }
    public int SwapPeriodHours { get; set; } = 24;
    public bool HasSwapPeriodMetadata { get; set; }
    public int SwapTimeMinutes { get; set; }
    public bool HasSwapTimeMetadata { get; set; }
    public bool ChargeSwapAtWeekends { get; set; }
    public bool HasWeekendSwapMetadata { get; set; }
    public int PipPosition { get; set;}
    public int Digits { get; set; }
    public long Volume { get; set; }
    public long LotSize { get; set; }
    public long MinVolume { get; set; }
    public long MaxVolume { get; set; }
    public long StepVolume { get; set; }
    public decimal ContractSizePerLot { get; set; }
    public decimal? ExpectedBuyMarginEur { get; set; }
    public decimal? ExpectedSellMarginEur { get; set; }
    public long? ExpectedMarginVolume { get; set; }
    public long? ExpectedMarginRawBuy { get; set; }
    public long? ExpectedMarginRawSell { get; set; }
    public uint? ExpectedMarginMoneyDigits { get; set; }
    public string MeasurementUnits { get; set; } = "";
    public long? RawLotSizeProtocol { get; set; }
    public string InstrumentCode { get; set; } = "";
    public string QuoteCurrency { get; set; } = "";
    public string AccountCurrency { get; set; } = "";
    public decimal? QuoteToAccountCurrencyRate { get; set; }
    public HistoricalCurrencyRateSeries? HistoricalCurrencyRates { get; set; }
    public TimeSpan HistoricalCurrencyRateMaximumAge { get; set; } = TimeSpan.FromDays(7);
    public bool InstrumentMetadataFromCTrader { get; set; }
    public string CommissionStatus { get; set; } = "Komise nejsou započítány.";
    public string PnlConversionFeeStatus { get; set; } = "P/L conversion fee není započítán.";
    public bool SwapFree { get; set; }
    public bool IncludePreviousTradePeriod { get; set; } = true;
    public decimal StopLossEur { get; set; } = 5m;
    public decimal TakeProfitEur { get; set; } = 10m;
    public decimal TrailingStopEur { get; set; } = 5m;
    public int ConcurrentTrades { get; set; } = 1;
}

public sealed class BacktestTrade
{
    public int TradeNumber { get; set; }
    public string InstrumentCode { get; set; } = "";
    public DateTime EntryTimeUtc { get; set; }
    public DateTime ExitTimeUtc { get; set; }
    public string Side { get; set; } = "";
    public string QuoteCurrency { get; set; } = "";
    public string AccountCurrency { get; set; } = "";
    public decimal? EntryQuoteToAccountCurrencyRate { get; set; }
    public decimal? QuoteToAccountCurrencyRate { get; set; }
    public DateTime? EntryFxSourceTimeUtc { get; set; }
    public DateTime? EntryFxAvailableAtUtc { get; set; }
    public decimal? EntryFxSourceClose { get; set; }
    public long? EntryFxSourceSymbolId { get; set; }
    public string? EntryFxSourceSymbolCode { get; set; }
    public bool EntryFxSourceIsInverse { get; set; }
    public DateTime? ExitFxSourceTimeUtc { get; set; }
    public DateTime? ExitFxAvailableAtUtc { get; set; }
    public decimal? ExitFxSourceClose { get; set; }
    public long? ExitFxSourceSymbolId { get; set; }
    public string? ExitFxSourceSymbolCode { get; set; }
    public bool ExitFxSourceIsInverse { get; set; }
    public bool FxRateUsedFromCompletedPriorCandle { get; set; }
    public long Volume { get; set; }
    public decimal Lots { get; set; }
    public long LotSize { get; set; }
    public decimal ContractSizePerLot { get; set; }
    public decimal? ExpectedBuyMarginEur { get; set; }
    public decimal? ExpectedSellMarginEur { get; set; }
    public long? ExpectedMarginVolume { get; set; }
    public long? ExpectedMarginRawBuy { get; set; }
    public long? ExpectedMarginRawSell { get; set; }
    public uint? ExpectedMarginMoneyDigits { get; set; }
    public string MeasurementUnits { get; set; } = "";
    public long? RawLotSizeProtocol { get; set; }
    public decimal EntryPrice { get; set; }
    public decimal ExitPrice { get; set; }
    public decimal EntryMarketPrice { get; set; }
    public decimal ExitMarketPrice { get; set; }
    public decimal EntryCandleOpen { get; set; }
    public decimal EntryCandleHigh { get; set; }
    public decimal EntryCandleLow { get; set; }
    public decimal EntryCandleClose { get; set; }
    public decimal ExitCandleOpen { get; set; }
    public decimal ExitCandleHigh { get; set; }
    public decimal ExitCandleLow { get; set; }
    public decimal ExitCandleClose { get; set; }
    public decimal InitialStopLossEur { get; set; }
    public decimal? InitialStopLossLevelMarketPrice { get; set; }
    public bool StopLossAlreadyCrossedAtEntryOpen { get; set; }
    public decimal TakeProfitEur { get; set; }
    public decimal? TakeProfitLevelMarketPrice { get; set; }
    public decimal TrailingStopEur { get; set; }
    public decimal? TrailingStopLevelMarketPrice { get; set; }
    public decimal? ExitLevelMarketPrice { get; set; }
    public string TriggeredExitReasons { get; set; } = "";
    public bool StopLossAndTakeProfitBothHit { get; set; }
    public decimal EntryEur { get; set; }
    public decimal SpreadPrice { get; set; }
    public decimal SpreadPips { get; set; }
    public decimal SpreadEur { get; set; }
    public decimal MarginEur { get; set; }
    public decimal PositionNotionalEur { get; set; }
    public decimal MarginLeverageNotionalEstimateEur { get; set; }
    public decimal ExposureDifferencePercent { get; set; }
    public bool ExposureMetadataFromCTrader { get; set; }
    public bool ExposureDifferenceExceedsThreshold { get; set; }
    public bool IsGapExit { get; set; }
    public decimal GapPriceDifference { get; set; }
    public bool MultipleExitLevelsHit { get; set; }
    public decimal GrossProfitEur { get; set; }
    public decimal ProfitEur { get; set; }
    public decimal GrossPriceProfitEur { get; set; }
    [Browsable(false)]
    public decimal SpreadCostEur => SpreadEur;
    [Browsable(false)]
    public decimal NetProfitEur => ProfitEur;
    [Browsable(false)]
    public decimal? CommissionOpenEur { get; set; }
    [Browsable(false)]
    public decimal? CommissionCloseEur { get; set; }
    [Browsable(false)]
    public decimal? CommissionTotalEur { get; set; }
    [Browsable(false)]
    public decimal? PnlConversionFeeEur { get; set; }
    [Browsable(false)]
    public decimal? OtherFeesEur { get; set; }
    [Browsable(false)]
    public string CommissionStatus { get; set; } = "Commission amounts are not included or verified.";
    [Browsable(false)]
    public string PnlConversionFeeStatus { get; set; } = "P/L conversion fee is not included or verified.";
    [Browsable(false)]
    public string OtherFeesStatus { get; set; } = "Other broker fees are not included or verified.";
    public decimal CumulativeProfitEur { get; set; }
    public decimal SwapEur { get; set; }
    public decimal EffectiveLeverage { get; set; }
    public string ExitReason { get; set; } = "";
    public decimal EntryReferencePrice { get; set; }
    public DateTime EntryReferenceTimeUtc { get; set; }
    public decimal? ReversalReferencePrice { get; set; }
    public DateTime? ReversalReferenceTimeUtc { get; set; }
    public DateTime? TrailingPeakTimeUtc { get; set; }
    public decimal? TrailingPeakPrice { get; set; }
    public decimal EntryMovePercent { get; set; }
    public decimal EntryChangePercent { get; set; }
    public string EntryReason { get; set; } = "";
    public decimal ExitReferencePrice { get; set; }
    public decimal GivebackEur { get; set; }
    public decimal ExitChangePercent { get; set; }
    public decimal TrailingReferencePrice { get; set; }
    public decimal MaximumProfitEur { get; set; }
    public decimal MaximumLossEur { get; set; }
    public decimal DurationMinutes { get; set; }
    public decimal DurationHours { get; set; }
}

public sealed class BacktestResult
{
    public string StrategyName { get; set; } = "";
    public ReversalStrategyParameters Parameters { get; set; } = new();
    public decimal StartingFreeMarginEur { get; set; }
    public string SimulationCapitalSource { get; set; } = "";
    public bool SimulationCapitalIsEstimated { get; set; }
    public decimal? AccountBalance { get; set; }
    public bool AccountBalanceIsAvailable { get; set; }
    public decimal? AccountUsedMargin { get; set; }
    public bool AccountUsedMarginIsAvailable { get; set; }
    public string AccountUsedMarginSource { get; set; } = "";
    public decimal? AccountEquity { get; set; }
    public decimal? AccountFreeMargin { get; set; }
    public string AccountEquitySource { get; set; } = "";
    public decimal? AccountGrossUnrealizedPnl { get; set; }
    public decimal? AccountNetUnrealizedPnl { get; set; }
    public bool AccountUnrealizedPnlIsAvailable { get; set; }
    public string AccountUnrealizedPnlStatus { get; set; } = "";
    public decimal FinalFreeMarginEur { get; set; }
    public decimal NetProfitEur { get; set; }
    public decimal ReturnPercent { get; set; }
    public int TradeCount { get; set; }
    public int WinningTrades { get; set; }
    public int LosingTrades { get; set; }
    public int BreakevenTrades { get; set; }
    public decimal WinRatePercent { get; set; }
    public decimal TotalWinningProfitEur { get; set; }
    public decimal TotalLosingProfitEur { get; set; }
    public decimal AverageWinningProfitEur { get; set; }
    public decimal AverageLosingProfitEur { get; set; }
    public decimal MedianWinningProfitEur { get; set; }
    public decimal MedianLosingProfitEur { get; set; }
    public decimal LargestWinningProfitEur { get; set; }
    public decimal LargestLosingProfitEur { get; set; }
    public decimal? ProfitFactor { get; set; }
    public int TakeProfitExitCount { get; set; }
    public int TrailingStopExitCount { get; set; }
    public int StopLossExitCount { get; set; }
    public int EndOfHistoryExitCount { get; set; }
    public int SameMinuteExitCount { get; set; }
    public decimal SameMinuteExitPercent { get; set; }
    public int SameMinuteStopLossExitCount { get; set; }
    public int SameMinuteTakeProfitExitCount { get; set; }
    public int SameMinuteTrailingStopExitCount { get; set; }
    public int StopLossAlreadyCrossedAtEntryOpenCount { get; set; }
    public int OneMinuteDurationTradeCount { get; set; }
    public int TwoToFiveMinuteDurationTradeCount { get; set; }
    public int SixToFifteenMinuteDurationTradeCount { get; set; }
    public int OverFifteenMinuteDurationTradeCount { get; set; }
    public int SameCandleStopLossAndTakeProfitCount { get; set; }
    public int ProfitsOverTwoTimesTakeProfitCount { get; set; }
    public int ProfitsOverFiveTimesTakeProfitCount { get; set; }
    public int ProfitsOverTenTimesTakeProfitCount { get; set; }
    public int LossesOverTwoTimesStopLossCount { get; set; }
    public int LossesOverFiveTimesStopLossCount { get; set; }
    public int GapExitCount { get; set; }
    public int MultipleExitLevelsHitCount { get; set; }
    public int MaterialExposureMismatchCount { get; set; }
    public int TradesUsingCompletedHistoricalFxCount { get; set; }
    public int TradesWithUnverifiedMetadataCount { get; set; }
    public decimal MaximumDrawdownEur { get; set; }
    public decimal ExposureMismatchThresholdPercent { get; set; } = 5m;
    public int TimeframeMinutes { get; set; } = 1;
    public string SpreadModel { get; set; } = "Konstantní modelový spread z instrument metadata";
    public string SwapStatus { get; set; } = "Neověřeno";
    public bool CommissionsIncluded { get; set; }
    public string CommissionStatus { get; set; } = "Komise nejsou dostupná data; výsledky nejsou počítány s komisemi.";
    public bool PnlConversionFeeIncluded { get; set; }
    public string PnlConversionFeeStatus { get; set; } = "P/L conversion fee není započítán.";
    public bool HistoricalFxUsed { get; set; }
    public string FxStatus { get; set; } = "Nejsou použity historické měnové kurzy.";
    public string ExposureValidationStatus { get; set; } = "Expozice není ověřena.";
    public string PricePrecisionStatus { get; set; } = "Minimální cenový krok instrumentu není ověřen.";
    public HistoricalM1VerificationSnapshot? HistoricalM1Verification { get; set; }
    public BacktestTrade? LargestWinningTrade { get; set; }
    public BacktestTrade? LargestLosingTrade { get; set; }
    public string AmbiguousM1Rule { get; set; } = "Při nejednoznačném TP/SL je vybrán horší výsledek.";
    public IReadOnlyList<BacktestTrade> Trades { get; set; } = [];
    public BacktestFinancialSnapshot? FinancialSnapshot { get; set; }
}
