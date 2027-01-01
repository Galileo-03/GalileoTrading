namespace GalileoTrading.Models;

public sealed record CTraderDealHistorySnapshot
{
    public string Status { get; init; } = "Unspecified";
    public long AccountId { get; init; }
    public long SymbolId { get; init; }
    public string InstrumentCode { get; init; } = "";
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
    public IReadOnlyList<CTraderDealSnapshot> Deals { get; init; } = [];
}

public sealed record CTraderDealSnapshot
{
    public long? DealId { get; init; }
    public long? OrderId { get; init; }
    public long? PositionId { get; init; }
    public long? SymbolId { get; init; }
    public DateTimeOffset? CreateTimestampUtc { get; init; }
    public DateTimeOffset? ExecutionTimestampUtc { get; init; }
    public long? VolumeRawApiUnits { get; init; }
    public decimal? VolumeApiUnits { get; init; }
    public long? FilledVolumeRawApiUnits { get; init; }
    public decimal? FilledVolumeApiUnits { get; init; }
    public decimal? ExecutionPrice { get; init; }
    public string? TradeSide { get; init; }
    public string? DealStatus { get; init; }
    public long? CommissionRaw { get; init; }
    public uint? CommissionMoneyDigits { get; init; }
    public decimal? CommissionAccountCurrency { get; init; }
    public decimal? BaseToUsdConversionRate { get; init; }
    public CTraderClosePositionDetailSnapshot? ClosePositionDetail { get; init; }
}

public sealed record CTraderClosePositionDetailSnapshot
{
    public decimal? EntryPrice { get; init; }
    public long? GrossProfitRaw { get; init; }
    public long? SwapRaw { get; init; }
    public long? CommissionRaw { get; init; }
    public long? BalanceRaw { get; init; }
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
