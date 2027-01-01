namespace GalileoTrading.Models;

public sealed record CTraderAssetFinancialSnapshot
{
    public long? AssetId { get; init; }
    public string? AssetName { get; init; }
    public string? CurrencyCode { get; init; }
    public string Source { get; init; } = "ProtoOAAsset.Name; cTrader SDK exposes no separate currency-code field.";
}

public sealed record CTraderInstrumentFinancialMetadataSnapshot
{
    public int SchemaVersion { get; init; } = 1;
    public long AccountId { get; init; }
    public long SymbolId { get; init; }
    public string InstrumentCode { get; init; } = "";
    public string InstrumentName { get; init; } = "";
    public DateTimeOffset CapturedAtUtc { get; init; }
    public string AccountCurrency { get; init; } = "";
    public CTraderAssetFinancialSnapshot BaseAsset { get; init; } = new();
    public CTraderAssetFinancialSnapshot QuoteAsset { get; init; } = new();
    public long? LotSizeRawProtocol { get; init; }
    public decimal? LotSizeRawUnits { get; init; }
    public decimal? LotSizeApiUnitsDerived { get; init; }
    public string LotSizeDecodeRule { get; init; } = "LotSizeRawProtocol is cTrader hundredth-volume units; LotSizeRawUnits is protocol value / 100 (contract units per lot); LotSizeApiUnitsDerived retains the API hundredth-volume unit scale and equals the protocol value.";
    public long? CommissionBaseRaw { get; init; }
    public string CommissionBaseAvailability { get; init; } = "";
    public string VolumeDecodeRule { get; init; } = "ProtoOASymbol volume limits are in hundredths of a volume unit; decoded values divide by 100. ProtoOANewOrderReq retains the raw protocol scale.";
    public string? MeasurementUnitsRaw { get; init; }
    public string? MeasurementUnitsDecoded { get; init; }
    public string MeasurementUnitsDecodeSource { get; init; } = "";
    public long? MinVolumeRawProtocol { get; init; }
    public decimal? MinVolumeApiUnits { get; init; }
    public long? MaxVolumeRawProtocol { get; init; }
    public decimal? MaxVolumeApiUnits { get; init; }
    public long? StepVolumeRawProtocol { get; init; }
    public decimal? StepVolumeApiUnits { get; init; }
    public int? CommissionTypeRaw { get; init; }
    public string? CommissionType { get; init; }
    public long? PreciseTradingCommissionRateRaw { get; init; }
    public decimal? PreciseTradingCommissionRateDecoded { get; init; }
    public string? TradingCommissionRateUnit { get; init; }
    public decimal? TradingCommissionRateLegacyRaw { get; init; }
    public decimal? TradingCommissionRateLegacyDecoded { get; init; }
    public string TradingCommissionRateLegacyAvailability { get; init; } = "";
    public string? TradingCommissionRateDecodeRule { get; init; }
    public int? MinCommissionTypeRaw { get; init; }
    public string? MinCommissionType { get; init; }
    public string? MinCommissionAssetRaw { get; init; }
    public string? MinCommissionAssetCurrency { get; init; }
    public long? PreciseMinCommissionRaw { get; init; }
    public decimal? PreciseMinCommissionDecoded { get; init; }
    public string PreciseMinCommissionUnit { get; init; } = "";
    public decimal? MinCommissionLegacyRaw { get; init; }
    public string MinCommissionLegacyAvailability { get; init; } = "";
    public int? PnlConversionFeeRateRaw { get; init; }
    public decimal? PnlConversionFeeRateFraction { get; init; }
    public decimal? PnlConversionFeeRatePercent { get; init; }
    public string PnlConversionFeeDecodeRule { get; init; } = "";
    public InstrumentFinancialMetadata? OtherInstrumentMetadata { get; init; }
    public string MetadataValidityNote { get; init; } = "Current metadata captured at CapturedAtUtc; not a historical rate valid for the deal interval.";
}

public sealed record CTraderDealGroupItemSnapshot
{
    public long? DealId { get; init; }
    public long? OrderId { get; init; }
    public long? PositionId { get; init; }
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
    public long? CloseCommissionRaw { get; init; }
    public uint? CloseMoneyDigits { get; init; }
    public decimal? CloseCommissionAccountCurrency { get; init; }
    public long? ClosedVolumeRawApiUnits { get; init; }
}

public sealed record CTraderDealGroupDiagnostic
{
    public string Grouping { get; init; } = "";
    public long? GroupId { get; init; }
    public int DealCount { get; init; }
    public IReadOnlyList<long?> DistinctPositionIds { get; init; } = [];
    public IReadOnlyList<long?> DistinctOrderIds { get; init; } = [];
    public IReadOnlyList<CTraderDealGroupItemSnapshot> Deals { get; init; } = [];
    public int DealCommissionAmountCount { get; init; }
    public decimal? DealCommissionSumAccountCurrency { get; init; }
    public int ClosePositionDetailCount { get; init; }
    public IReadOnlyList<decimal?> ClosePositionDetailCommissionAmountsAccountCurrency { get; init; } = [];
    public decimal? ClosePositionDetailCommissionSumAccountCurrency { get; init; }
    public decimal? DealMinusCloseDetailCommissionDifference { get; init; }
    public string CommissionComparisonStatus { get; init; } = "";
    public long? ObservedNonCloseFilledVolumeRawApiUnits { get; init; }
    public long? ObservedClosedVolumeRawApiUnits { get; init; }
    public string ClosureAssessment { get; init; } = "Not assessed for this grouping.";
}

public sealed record CTraderFinancialDiagnosticsRunSnapshot
{
    public int SchemaVersion { get; init; } = 3;
    public Guid RunId { get; init; }
    public long AccountId { get; init; }
    public long SymbolId { get; init; }
    public string InstrumentCode { get; init; } = "";
    public string? InstrumentName { get; init; }
    public DateTimeOffset StartedAtUtc { get; init; }
    public DateTimeOffset? CompletedAtUtc { get; init; }
    public DateTimeOffset FromUtc { get; init; }
    public DateTimeOffset ToUtcExclusive { get; init; }
    public string Status { get; init; } = "Started";
    public string? Error { get; init; }
    public CTraderInstrumentFinancialMetadataSnapshot? InstrumentMetadata { get; init; }
    public FinancialConditionSnapshotPersistenceStatus? FinancialConditionSnapshotPersistence { get; init; }
    public CTraderDealHistorySnapshot? DealHistory { get; init; }
    public IReadOnlyList<CTraderDealGroupDiagnostic> PositionGroups { get; init; } = [];
    public IReadOnlyList<CTraderDealGroupDiagnostic> OrderGroups { get; init; } = [];
}
