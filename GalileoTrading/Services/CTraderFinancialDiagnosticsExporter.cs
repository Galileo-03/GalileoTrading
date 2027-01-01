using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class CTraderFinancialDiagnosticsExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly CTraderDealHistoryExporter _dealHistoryExporter;

    public CTraderFinancialDiagnosticsExporter(string? outputRoot = null)
    {
        _dealHistoryExporter = new CTraderDealHistoryExporter(outputRoot);
    }

    public string CreateRunDirectory(string instrumentCode) =>
        _dealHistoryExporter.CreateRunDirectory(instrumentCode, "financial-diagnostics");

    public void Write(string directory, CTraderFinancialDiagnosticsRunSnapshot snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(snapshot);
        Directory.CreateDirectory(directory);

        if (snapshot.DealHistory is not null)
            _dealHistoryExporter.Write(directory, snapshot.DealHistory);
        File.WriteAllText(Path.Combine(directory, "financial-diagnostics.json"),
            JsonSerializer.Serialize(snapshot, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "diagnostic-run-status.csv"), WriteRunStatusCsv(snapshot),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "instrument-metadata.json"),
            JsonSerializer.Serialize(snapshot.InstrumentMetadata, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "instrument-metadata.csv"), WriteMetadataCsv(snapshot),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "positions.csv"), WriteGroupsCsv(snapshot, snapshot.PositionGroups),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "orders.csv"), WriteGroupsCsv(snapshot, snapshot.OrderGroups),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string WriteMetadataCsv(CTraderFinancialDiagnosticsRunSnapshot run)
    {
        ArgumentNullException.ThrowIfNull(run);
        CTraderInstrumentFinancialMetadataSnapshot? metadata = run.InstrumentMetadata;
        var csv = new StringBuilder();
        AppendRow(csv,
        [
            "RunId", "RunStatus", "RunError", "AccountId", "SymbolId", "InstrumentCode", "InstrumentName",
            "RunStartedAtUtc", "RunCompletedAtUtc", "FromUtc", "ToUtcExclusive", "MetadataCapturedAtUtc",
            "AccountCurrency", "BaseAssetId", "BaseAssetName", "BaseAssetCurrency", "QuoteAssetId", "QuoteAssetName",
            "QuoteAssetCurrency",
            "LotSizeRawProtocol", "LotSizeRawUnits", "LotSizeApiUnitsDerived", "LotSizeDecodeRule", "CommissionBaseRaw",
            "CommissionBaseAvailability", "VolumeDecodeRule",
            "MeasurementUnitsRaw", "MeasurementUnitsDecoded", "MeasurementUnitsDecodeSource", "MinVolumeRawProtocol",
            "MinVolumeApiUnits", "MaxVolumeRawProtocol", "MaxVolumeApiUnits", "StepVolumeRawProtocol", "StepVolumeApiUnits",
            "CommissionTypeRaw", "CommissionType", "PreciseTradingCommissionRateRaw", "PreciseTradingCommissionRateDecoded",
            "TradingCommissionRateUnit", "TradingCommissionRateDecodeRule", "TradingCommissionRateLegacyRaw",
            "TradingCommissionRateLegacyDecoded", "TradingCommissionRateLegacyAvailability", "MinCommissionTypeRaw",
            "MinCommissionType", "MinCommissionAssetRaw", "MinCommissionAssetCurrency", "PreciseMinCommissionRaw",
            "PreciseMinCommissionDecoded", "PreciseMinCommissionUnit", "MinCommissionLegacyRaw", "MinCommissionLegacyAvailability",
            "PnlConversionFeeRateRaw", "PnlConversionFeeRateFraction", "PnlConversionFeeRatePercent",
            "PnlConversionFeeDecodeRule", "DealHistoryStatus", "DealHistoryError", "DealHasMore", "DuplicateDealIdCount"
        ]);
        if (metadata is null)
            return csv.ToString();

        AppendRow(csv,
        [
            run.RunId, run.Status, run.Error, run.AccountId, run.SymbolId, run.InstrumentCode, metadata.InstrumentName,
            run.StartedAtUtc, run.CompletedAtUtc, run.FromUtc, run.ToUtcExclusive, metadata.CapturedAtUtc,
            metadata.AccountCurrency, metadata.BaseAsset.AssetId, metadata.BaseAsset.AssetName, metadata.BaseAsset.CurrencyCode,
            metadata.QuoteAsset.AssetId, metadata.QuoteAsset.AssetName, metadata.QuoteAsset.CurrencyCode,
            metadata.LotSizeRawProtocol, metadata.LotSizeRawUnits, metadata.LotSizeApiUnitsDerived, metadata.LotSizeDecodeRule,
            metadata.CommissionBaseRaw, metadata.CommissionBaseAvailability, metadata.VolumeDecodeRule,
            metadata.MeasurementUnitsRaw, metadata.MeasurementUnitsDecoded, metadata.MeasurementUnitsDecodeSource,
            metadata.MinVolumeRawProtocol, metadata.MinVolumeApiUnits, metadata.MaxVolumeRawProtocol, metadata.MaxVolumeApiUnits,
            metadata.StepVolumeRawProtocol, metadata.StepVolumeApiUnits, metadata.CommissionTypeRaw, metadata.CommissionType,
            metadata.PreciseTradingCommissionRateRaw, metadata.PreciseTradingCommissionRateDecoded,
            metadata.TradingCommissionRateUnit, metadata.TradingCommissionRateDecodeRule,
            metadata.TradingCommissionRateLegacyRaw, metadata.TradingCommissionRateLegacyDecoded,
            metadata.TradingCommissionRateLegacyAvailability, metadata.MinCommissionTypeRaw, metadata.MinCommissionType,
            metadata.MinCommissionAssetRaw, metadata.MinCommissionAssetCurrency, metadata.PreciseMinCommissionRaw,
            metadata.PreciseMinCommissionDecoded, metadata.PreciseMinCommissionUnit, metadata.MinCommissionLegacyRaw,
            metadata.MinCommissionLegacyAvailability, metadata.PnlConversionFeeRateRaw, metadata.PnlConversionFeeRateFraction,
            metadata.PnlConversionFeeRatePercent, metadata.PnlConversionFeeDecodeRule,
            run.DealHistory?.Status, run.DealHistory?.Error, run.DealHistory?.HasMore, run.DealHistory?.DuplicateDealIdCount
        ]);
        return csv.ToString();
    }

    public static string WriteRunStatusCsv(CTraderFinancialDiagnosticsRunSnapshot run)
    {
        ArgumentNullException.ThrowIfNull(run);
        CTraderDealHistorySnapshot? history = run.DealHistory;
        var csv = new StringBuilder();
        AppendRow(csv,
        [
            "RunId", "Status", "Error", "AccountId", "SymbolId", "InstrumentCode", "InstrumentName", "StartedAtUtc", "CompletedAtUtc",
            "FromUtc", "ToUtcExclusive", "MetadataCapturedAtUtc", "DealHistoryStatus", "DealHistoryError",
            "ApiResponseDealCount", "IncludedDealCount", "MatchingDealCount", "DuplicateDealIdCount",
            "MissingDealIdCount", "MissingOrderIdCount", "MissingPositionIdCount", "MissingSymbolIdCount",
            "UnverifiedSymbolAssociationCount", "UnverifiedExecutionTimestampCount", "ExcludedDealCount",
            "UniqueDealIdCount", "DuplicateDealIdValueCount", "DuplicateDealRecordCount", "InvalidDealIdCount",
            "InvalidSymbolIdCount", "MissingExecutionTimestampCount", "InvalidExecutionTimestampCount",
            "UnclassifiedDealCount", "FinancialMappingIssueCount", "ApiMaximumRows", "ApiResponseReachedMaximumRows", "ApiResponseMayBeTruncated",
            "ExcludedDealCountByPrimaryReason", "ExcludedDealCountByReason", "HasMore",
            "FinancialConditionSnapshotSaved", "FinancialConditionSnapshotError",
            "FinancialConditionSnapshotNewVersionCount", "FinancialConditionSnapshotReobservedCount",
            "FinancialConditionSnapshotHistoryCount", "FinancialConditionSnapshotLatestCapturedAtUtc",
            "FinancialConditionSnapshotLastObservedAtUtc"
        ]);
        CTraderDealClassificationSummary? classification = history?.ClassificationSummary;
        AppendRow(csv,
        [
            run.RunId, run.Status, run.Error, run.AccountId, run.SymbolId, run.InstrumentCode, run.InstrumentName,
            run.StartedAtUtc, run.CompletedAtUtc, run.FromUtc, run.ToUtcExclusive, run.InstrumentMetadata?.CapturedAtUtc,
            history?.Status, history?.Error, history?.ApiResponseDealCount, history?.IncludedDealCount,
            history?.MatchingDealCount, history?.DuplicateDealIdCount, history?.MissingDealIdCount,
            history?.MissingOrderIdCount, history?.MissingPositionIdCount, history?.MissingSymbolIdCount,
            history?.UnverifiedSymbolAssociationCount, history?.UnverifiedExecutionTimestampCount,
            classification?.ExcludedDealCount, classification?.UniqueDealIdCount,
            classification?.DuplicateDealIdValueCount, classification?.DuplicateDealRecordCount,
            classification?.InvalidDealIdCount, classification?.InvalidSymbolIdCount,
            classification?.MissingExecutionTimestampCount, classification?.InvalidExecutionTimestampCount,
            classification?.UnclassifiedDealCount, classification?.FinancialMappingIssueCount,
            classification?.ApiMaximumRows, classification?.ApiResponseReachedMaximumRows,
            classification?.ApiResponseMayBeTruncated,
            classification is null ? null : FormatReasonCounts(classification.ExcludedDealCountByPrimaryReason),
            classification is null ? null : FormatReasonCounts(classification.ExcludedDealCountByReason), history?.HasMore,
            run.FinancialConditionSnapshotPersistence?.Succeeded,
            run.FinancialConditionSnapshotPersistence?.Error,
            run.FinancialConditionSnapshotPersistence?.NewSnapshotCount,
            run.FinancialConditionSnapshotPersistence?.ReobservedSnapshotCount,
            run.FinancialConditionSnapshotPersistence?.HistorySnapshotCount,
            run.FinancialConditionSnapshotPersistence?.LatestCapturedAtUtc,
            run.FinancialConditionSnapshotPersistence?.LastObservedAtUtc
        ]);
        return csv.ToString();
    }

    public static string WriteGroupsCsv(CTraderFinancialDiagnosticsRunSnapshot run,
        IReadOnlyList<CTraderDealGroupDiagnostic> groups)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(groups);
        var csv = new StringBuilder();
        AppendRow(csv,
        [
            "RunId", "RunStatus", "DealHistoryStatus", "DealHistoryError", "FromUtc", "ToUtcExclusive", "Grouping",
            "GroupId", "DealCount", "DistinctPositionIds", "DistinctOrderIds", "DealCommissionAmountCount",
            "DealCommissionSumAccountCurrency", "ClosePositionDetailCount", "ClosePositionDetailCommissionSumAccountCurrency",
            "DealMinusCloseDetailCommissionDifference", "CommissionComparisonStatus", "ObservedNonCloseFilledVolumeRawApiUnits",
            "ObservedClosedVolumeRawApiUnits", "ClosureAssessment", "DealId", "OrderId", "PositionId",
            "ExecutionTimestampUtc", "VolumeRawApiUnits", "VolumeApiUnits", "FilledVolumeRawApiUnits", "FilledVolumeApiUnits",
            "ExecutionPrice", "TradeSide", "DealStatus", "CommissionRaw", "CommissionMoneyDigits",
            "CommissionAccountCurrency", "CloseCommissionRaw", "CloseMoneyDigits", "CloseCommissionAccountCurrency",
            "ClosedVolumeRawApiUnits"
        ]);
        foreach (CTraderDealGroupDiagnostic group in groups)
        {
            foreach (CTraderDealGroupItemSnapshot deal in group.Deals)
            {
                AppendRow(csv,
                [
                    run.RunId, run.Status, run.DealHistory?.Status, run.DealHistory?.Error, run.FromUtc, run.ToUtcExclusive,
                    group.Grouping, group.GroupId, group.DealCount, string.Join(";", group.DistinctPositionIds),
                    string.Join(";", group.DistinctOrderIds), group.DealCommissionAmountCount,
                    group.DealCommissionSumAccountCurrency, group.ClosePositionDetailCount,
                    group.ClosePositionDetailCommissionSumAccountCurrency, group.DealMinusCloseDetailCommissionDifference,
                    group.CommissionComparisonStatus, group.ObservedNonCloseFilledVolumeRawApiUnits,
                    group.ObservedClosedVolumeRawApiUnits, group.ClosureAssessment, deal.DealId, deal.OrderId, deal.PositionId,
                    deal.ExecutionTimestampUtc, deal.VolumeRawApiUnits, deal.VolumeApiUnits, deal.FilledVolumeRawApiUnits,
                    deal.FilledVolumeApiUnits, deal.ExecutionPrice, deal.TradeSide, deal.DealStatus, deal.CommissionRaw,
                    deal.CommissionMoneyDigits, deal.CommissionAccountCurrency, deal.CloseCommissionRaw, deal.CloseMoneyDigits,
                    deal.CloseCommissionAccountCurrency, deal.ClosedVolumeRawApiUnits
                ]);
            }
        }
        return csv.ToString();
    }

    private static void AppendRow(StringBuilder csv, IEnumerable<object?> values) =>
        csv.AppendLine(string.Join(",", values.Select(value => EscapeCsv(FormatValue(value)))));

    private static string FormatReasonCounts(IReadOnlyDictionary<string, int> reasonCounts) =>
        string.Join(";", reasonCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}"));

    private static string FormatValue(object? value) => value switch
    {
        null => "",
        DateTimeOffset timestamp => timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
        _ => value.ToString() ?? ""
    };

    private static string EscapeCsv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
}
