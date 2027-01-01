namespace GalileoTrading.Models;

public sealed record BacktestFinancialSnapshot
{
    public DateTimeOffset CapturedAtUtc { get; init; }
    public string AccountName { get; init; } = "";
    public string AccountNameSource { get; init; } = "";
    public long AccountId { get; init; }
    public string AccountCurrency { get; init; } = "";
    public decimal SimulationCapital { get; init; }
    public string SimulationCapitalCurrency { get; init; } = "";
    public string SimulationCapitalSource { get; init; } = "";
    public bool SimulationCapitalIsEstimatedFreeMargin { get; init; }
    public decimal? AccountBalance { get; init; }
    public bool AccountBalanceIsAvailable { get; init; }
    public decimal? AccountUsedMargin { get; init; }
    public bool AccountUsedMarginIsAvailable { get; init; }
    public string AccountUsedMarginSource { get; init; } = "";
    public decimal? AccountEquity { get; init; }
    public decimal? AccountFreeMargin { get; init; }
    public string AccountEquitySource { get; init; } = "";
    public decimal? AccountGrossUnrealizedPnl { get; init; }
    public decimal? AccountNetUnrealizedPnl { get; init; }
    public bool AccountUnrealizedPnlIsAvailable { get; init; }
    public string AccountUnrealizedPnlStatus { get; init; } = "";
    public string MarginCurrency { get; init; } = "";
    public string MarginCurrencySource { get; init; } = "";
    public long SymbolId { get; init; }
    public string SymbolCode { get; init; } = "";
    public string SymbolName { get; init; } = "";
    public string BaseAssetCode { get; init; } = "";
    public string QuoteAssetCode { get; init; } = "";
    public InstrumentFinancialMetadata? InstrumentMetadata { get; init; }
    public HistoricalM1VerificationSnapshot? HistoricalM1Verification { get; init; }
    public DateTime? SimulationFromUtc { get; init; }
    public DateTime? SimulationToUtcExclusive { get; init; }
    public int M1CandleCount { get; init; }
    public DateTime? FirstM1CandleUtc { get; init; }
    public DateTime? LastM1CandleUtc { get; init; }
    public string StrategyType { get; init; } = "";
    public decimal EntryMoveEur { get; init; }
    public decimal ReversalMoveEur { get; init; }
    public int LookbackMinutes { get; init; }
    public bool IncludePreviousTradePeriod { get; init; }
    public int ConcurrentTrades { get; init; }
    public int TradeCount { get; init; }
    public int BuyTradeCount { get; init; }
    public int SellTradeCount { get; init; }
    public IReadOnlyDictionary<string, int> ExitReasonCounts { get; init; } = new Dictionary<string, int>();
    public decimal GrossPriceProfitEur { get; init; }
    public decimal GrossProfitEur { get; init; }
    public decimal SpreadCostEur { get; init; }
    public decimal SwapEur { get; init; }
    public decimal? CommissionOpenEur { get; init; }
    public decimal? CommissionCloseEur { get; init; }
    public decimal? CommissionTotalEur { get; init; }
    public decimal? PnlConversionFeeEur { get; init; }
    public decimal? OtherFeesEur { get; init; }
    public string CommissionOpenStatus { get; init; } = "Not included or verified.";
    public string CommissionCloseStatus { get; init; } = "Not included or verified.";
    public string OtherFeesStatus { get; init; } = "Not included or verified.";
    public decimal NetProfitEur { get; init; }
    public decimal MaximumDrawdownEur { get; init; }
    public int HistoricalFxRateCount { get; init; }
    public DateTime? FirstHistoricalFxRateUtc { get; init; }
    public DateTime? LastHistoricalFxRateUtc { get; init; }
    public string HistoricalFxStatus { get; init; } = "";
    public long ApiVolume { get; init; }
    public long? RawLotSizeProtocol { get; init; }
    public decimal Lots { get; init; }
    public decimal? ContractSizePerLot { get; init; }
    public decimal ContractUnits { get; init; }
    public string VolumeConversionFormula { get; init; } = "lots = API volume / API lotSize; contract units = lots * (raw lotSize / 100).";
    public decimal BuyMarginEur { get; init; }
    public decimal SellMarginEur { get; init; }
    public decimal AppliedSizingMarginEur { get; init; }
    public long MarginResponseVolume { get; init; }
    public long? MarginRawBuy { get; init; }
    public long? MarginRawSell { get; init; }
    public uint? MarginMoneyDigits { get; init; }
    public decimal AccountLeverage { get; init; }
    public decimal EffectiveConservativeLeverage { get; init; }
    public string EffectiveLeverageDerivation { get; init; } = "";
    public long? LeverageId { get; init; }
    public IReadOnlyList<DynamicLeverageTierSnapshot> DynamicLeverageTiers { get; init; } = [];
    public long? HistoricalFxSourceSymbolId { get; init; }
    public string? HistoricalFxSourceSymbolCode { get; init; }
    public bool HistoricalFxSourceWasInverse { get; init; }
    public IReadOnlyList<BacktestTradeExposureSnapshot> TradeExposures { get; init; } = [];
    public decimal SpreadPips { get; init; }
    public decimal SpreadPrice { get; init; }
    public decimal StopLossEur { get; init; }
    public decimal TakeProfitEur { get; init; }
    public decimal TrailingStopEur { get; init; }
    public string SpreadModel { get; init; } = "";
    public string CommissionStatus { get; init; } = "";
    public string PnlConversionFeeStatus { get; init; } = "";
    public BacktestCostInclusionSnapshot Costs { get; init; } = new();
}

public sealed record BacktestTradeExposureSnapshot
{
    public int TradeNumber { get; init; }
    public DateTime EntryTimeUtc { get; init; }
    public string Side { get; init; } = "";
    public decimal EntryMarketPrice { get; init; }
    public decimal EntryPrice { get; init; }
    public decimal QuoteToAccountCurrencyRate { get; init; }
    public DateTime? FxSourceCandleStartUtc { get; init; }
    public DateTime? FxAvailableAtUtc { get; init; }
    public decimal? FxSourceClose { get; init; }
    public long? FxSourceSymbolId { get; init; }
    public string? FxSourceSymbolCode { get; init; }
    public bool FxSourceWasInverse { get; init; }
    public decimal PositionNotionalEur { get; init; }
    public decimal MarginLeverageNotionalEstimateEur { get; init; }
    public decimal ExposureDifferencePercent { get; init; }
}

public sealed record BacktestCostInclusionSnapshot
{
    public bool SpreadIncluded { get; init; }
    public bool SwapIncluded { get; init; }
    public bool TradingCommissionIncluded { get; init; }
    public bool PnlConversionFeeIncluded { get; init; }
    public bool OtherBrokerFeesIncluded { get; init; }
    public string ExclusionReason { get; init; } = "";
}
