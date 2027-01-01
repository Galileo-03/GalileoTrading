namespace GalileoTrading.Models;

public sealed record CTraderDealHistorySnapshot
{
    public string Status { get; init; } = "Unspecified";
    public long AccountId { get; init; }
    public long SymbolId { get; init; }
    public string InstrumentCode { get; init; } = "";
    public string? InstrumentName { get; init; }
    public string AccountCurrency { get; init; } = "";
    public string MonetaryAmountCurrencyBasis { get; init; } =
        "Current account/deposit currency; the deal message has no separate currency-code field per amount.";
    public DateTimeOffset RequestedFromUtc { get; init; }
    public DateTimeOffset RequestedToUtcExclusive { get; init; }
    public DateTimeOffset StartedAtUtc { get; init; }
    public DateTimeOffset CompletedAtUtc { get; init; }
    public int? ApiResponseDealCount { get; init; }
    public int IncludedDealCount { get; init; }
    public int? MatchingDealCount { get; init; }
    public int? DuplicateDealIdCount { get; init; }
    public int? MissingDealIdCount { get; init; }
    public int? MissingOrderIdCount { get; init; }
    public int? MissingPositionIdCount { get; init; }
    public int? MissingSymbolIdCount { get; init; }
    public int? UnverifiedSymbolAssociationCount { get; init; }
    public int? UnverifiedExecutionTimestampCount { get; init; }
    public int? ExcludedOtherSymbolOrOutOfRangeCount { get; init; }
    public bool? HasMore { get; init; }
    public string? Error { get; init; }
    public string Source { get; init; } = "ProtoOADealListReq; read-only account history";
    public CTraderDealClassificationSummary ClassificationSummary { get; init; } = new();
    public IReadOnlyList<CTraderDealSnapshot> Deals { get; init; } = [];
    public IReadOnlyList<CTraderDealSnapshot> ExcludedDeals { get; init; } = [];
}

public sealed record CTraderDealClassificationSummary
{
    public string PrimaryReasonPrecedence { get; init; } =
        "DuplicateDealId > MissingSymbolId > InvalidSymbolId > OtherSymbolId > MissingExecutionTimestamp > InvalidExecutionTimestamp > OutsideRequestedInterval; otherwise Included. AdditionalExclusionReasons retains every other applicable exclusion.";
    public string ReasonCountSemantics { get; init; } =
        "ExcludedDealCountByPrimaryReason is exclusive and sums to ExcludedDealCount; ExcludedDealCountByReason includes primary and additional reasons and can overlap.";
    public int ApiResponseDealCount { get; init; }
    public int IncludedDealCount { get; init; }
    public int ExcludedDealCount { get; init; }
    public int UniqueDealIdCount { get; init; }
    public int DuplicateDealIdCount { get; init; }
    public int DuplicateDealIdValueCount { get; init; }
    public int DuplicateDealRecordCount { get; init; }
    public int MissingDealIdCount { get; init; }
    public int InvalidDealIdCount { get; init; }
    public int MissingSymbolIdCount { get; init; }
    public int InvalidSymbolIdCount { get; init; }
    public int MissingExecutionTimestampCount { get; init; }
    public int InvalidExecutionTimestampCount { get; init; }
    public int UnclassifiedDealCount { get; init; }
    public int FinancialMappingIssueCount { get; init; }
    public bool? HasMore { get; init; }
    public int ApiMaximumRows { get; init; }
    public bool ApiResponseReachedMaximumRows { get; init; }
    public bool ApiResponseMayBeTruncated { get; init; }
    public IReadOnlyDictionary<string, int> ExcludedDealCountByPrimaryReason { get; init; } =
        new Dictionary<string, int>();
    public IReadOnlyDictionary<string, int> ExcludedDealCountByReason { get; init; } =
        new Dictionary<string, int>();
}

public sealed record CTraderExcludedDealExportSnapshot
{
    public long AccountId { get; init; }
    public string RequestedInstrumentCode { get; init; } = "";
    public string? RequestedInstrumentName { get; init; }
    public long RequestedSymbolId { get; init; }
    public DateTimeOffset RequestedFromUtc { get; init; }
    public DateTimeOffset RequestedToUtcExclusive { get; init; }
    public int? ApiResponseDealCount { get; init; }
    public int IncludedDealCount { get; init; }
    public int ExcludedDealCount { get; init; }
    public bool? HasMore { get; init; }
    public int ApiMaximumRows { get; init; }
    public string PrimaryReasonPrecedence { get; init; } = "";
    public string ReasonCountSemantics { get; init; } = "";
    public IReadOnlyDictionary<string, int> ExcludedDealCountByPrimaryReason { get; init; } =
        new Dictionary<string, int>();
    public IReadOnlyDictionary<string, int> ExcludedDealCountByReason { get; init; } =
        new Dictionary<string, int>();
    public IReadOnlyList<CTraderDealSnapshot> Deals { get; init; } = [];
}

public sealed record CTraderDealSymbolIdentity
{
    public long SymbolId { get; init; }
    public string? SymbolCode { get; init; }
    public string? SymbolName { get; init; }
}

public sealed record CTraderDealSnapshot
{
    public long? DealId { get; init; }
    public long? OrderId { get; init; }
    public long? PositionId { get; init; }
    public long? SymbolId { get; init; }
    public string? SymbolCode { get; init; }
    public string? SymbolName { get; init; }
    public string ClassificationReason { get; init; } = "Unclassified";
    public IReadOnlyList<string> AdditionalExclusionReasons { get; init; } = [];
    public IReadOnlyList<string> DataQualityIssues { get; init; } = [];
    public string? ClassificationDetail { get; init; }
    public long? CreateTimestampRawMilliseconds { get; init; }
    public DateTimeOffset? CreateTimestampUtc { get; init; }
    public long? ExecutionTimestampRawMilliseconds { get; init; }
    public DateTimeOffset? ExecutionTimestampUtc { get; init; }
    public long? UtcLastUpdateTimestampRawMilliseconds { get; init; }
    public DateTimeOffset? UtcLastUpdateTimestampUtc { get; init; }
    public long? VolumeRawApiUnits { get; init; }
    public decimal? VolumeApiUnits { get; init; }
    public long? FilledVolumeRawApiUnits { get; init; }
    public decimal? FilledVolumeApiUnits { get; init; }
    public double? ExecutionPriceRaw { get; init; }
    public decimal? ExecutionPrice { get; init; }
    public string? TradeSide { get; init; }
    public string? DealStatus { get; init; }
    public double? MarginRate { get; init; }
    public long? CommissionRaw { get; init; }
    public uint? CommissionMoneyDigits { get; init; }
    public decimal? CommissionAccountCurrency { get; init; }
    public double? BaseToUsdConversionRateRaw { get; init; }
    public decimal? BaseToUsdConversionRate { get; init; }
    public CTraderClosePositionDetailSnapshot? ClosePositionDetail { get; init; }
}

public sealed record CTraderClosePositionDetailSnapshot
{
    public double? EntryPriceRaw { get; init; }
    public decimal? EntryPrice { get; init; }
    public long? BalanceVersionRaw { get; init; }
    public long? GrossProfitRaw { get; init; }
    public long? SwapRaw { get; init; }
    public long? CommissionRaw { get; init; }
    public long? BalanceRaw { get; init; }
    public double? QuoteToDepositConversionRateRaw { get; init; }
    public decimal? QuoteToDepositConversionRate { get; init; }
    public long? ClosedVolumeRawApiUnits { get; init; }
    public uint? MoneyDigits { get; init; }
    public long? PnlConversionFeeRaw { get; init; }
    public decimal? GrossProfitAccountCurrency { get; init; }
    public decimal? SwapAccountCurrency { get; init; }
    public decimal? CommissionAccountCurrency { get; init; }
    public decimal? BalanceAccountCurrency { get; init; }
    public decimal? PnlConversionFeeAccountCurrency { get; init; }
}
