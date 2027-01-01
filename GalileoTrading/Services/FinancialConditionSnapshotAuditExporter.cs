using System.Globalization;
using System.Text;
using System.Text.Json;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class FinancialConditionSnapshotAuditExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public void Write(string directory, FinancialConditionSnapshotAuditReport report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(report);
        Directory.CreateDirectory(directory);

        File.WriteAllText(Path.Combine(directory, "snapshot-audit.json"),
            JsonSerializer.Serialize(report, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "snapshot-instruments.csv"), WriteInstrumentsCsv(report),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "snapshot-history.csv"), WriteHistoryCsv(report),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string WriteInstrumentsCsv(FinancialConditionSnapshotAuditReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var csv = new StringBuilder();
        AppendRow(csv,
        [
            "AccountId", "SymbolId", "InstrumentCode", "InstrumentName", "SnapshotCount", "ObservationCount",
            "FirstCapturedAtUtc", "LastCapturedAtUtc", "LastObservedAtUtc", "FinancialConditionsChanged",
            "FinancialConditionsChangeAssessment", "AdjacentFinancialConditionDuplicatePairCount",
            "UncertainFinancialConditionAdjacencyCount",
            "StoredFingerprints", "FinancialConditionsFingerprints"
        ]);
        foreach (FinancialConditionSnapshotAuditInstrument instrument in report.Instruments)
        {
            AppendRow(csv,
            [
                instrument.AccountId, instrument.SymbolId, instrument.InstrumentCode, instrument.InstrumentName,
                instrument.SnapshotCount, instrument.ObservationCount, instrument.FirstCapturedAtUtc,
                instrument.LastCapturedAtUtc, instrument.LastObservedAtUtc, instrument.FinancialConditionsChanged,
                instrument.FinancialConditionsChangeAssessment,
                instrument.AdjacentFinancialConditionDuplicatePairCount,
                instrument.UncertainFinancialConditionAdjacencyCount,
                JsonSerializer.Serialize(instrument.StoredFingerprints, JsonOptions),
                JsonSerializer.Serialize(instrument.FinancialConditionsFingerprints, JsonOptions)
            ]);
        }
        return csv.ToString();
    }

    public static string WriteHistoryCsv(FinancialConditionSnapshotAuditReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var csv = new StringBuilder();
        AppendRow(csv,
        [
            "AccountId", "SymbolId", "SnapshotId", "SnapshotSchemaVersion", "CapturedAtUtc", "LastObservedAtUtc",
            "ObservationCount", "StoredFingerprint", "FinancialConditionsFingerprint", "InstrumentCode", "InstrumentName",
            "FinancialConditionsAdjacencyStatus", "AdjacentPreviousSnapshotId", "SnapshotJsonErrorKind",
            "HistoricalDataValidationErrorKind", "HistoricalDataValidationError",
            "AccountCurrency", "BaseAssetId", "BaseAssetName", "BaseAssetCurrency", "QuoteAssetId", "QuoteAssetName",
            "QuoteAssetCurrency", "LotSizeRawProtocol", "LotSizeRawUnits", "LotSizeApiUnitsDerived", "LotSizeDecodeRule",
            "MeasurementUnitsRaw", "MeasurementUnitsDecoded", "MinVolumeRawProtocol", "MinVolumeApiUnits",
            "MaxVolumeRawProtocol", "MaxVolumeApiUnits", "StepVolumeRawProtocol", "StepVolumeApiUnits",
            "CommissionBaseRaw", "CommissionTypeRaw", "CommissionType", "PreciseTradingCommissionRateRaw",
            "PreciseTradingCommissionRateDecoded", "TradingCommissionRateUnit", "TradingCommissionRateLegacyRaw",
            "TradingCommissionRateLegacyDecoded", "MinCommissionTypeRaw", "MinCommissionType", "MinCommissionAssetRaw",
            "MinCommissionAssetCurrency", "PreciseMinCommissionRaw", "PreciseMinCommissionDecoded", "PreciseMinCommissionUnit",
            "MinCommissionLegacyRaw", "PnlConversionFeeRateRaw", "PnlConversionFeeRateFraction", "PnlConversionFeeRatePercent",
            "OtherInstrumentMetadataJson", "SnapshotJson", "SnapshotJsonError"
        ]);

        foreach (FinancialConditionSnapshotAuditInstrument instrument in report.Instruments)
        foreach (FinancialConditionSnapshotAuditVersion version in instrument.Versions)
        {
            JsonElement? snapshot = version.Snapshot;
            AppendRow(csv,
            [
                instrument.AccountId, instrument.SymbolId, version.SnapshotId, version.SnapshotSchemaVersion,
                version.CapturedAtUtcRaw, version.LastObservedAtUtcRaw, version.ObservationCount,
                version.StoredFingerprint, version.FinancialConditionsFingerprint,
                GetValue(snapshot, "instrumentCode"), GetValue(snapshot, "instrumentName"),
                version.FinancialConditionsAdjacencyStatus, version.AdjacentPreviousSnapshotId,
                version.SnapshotJsonErrorKind, version.HistoricalDataValidationErrorKind,
                version.HistoricalDataValidationError, GetValue(snapshot, "accountCurrency"),
                GetValue(snapshot, "baseAsset.assetId"), GetValue(snapshot, "baseAsset.assetName"),
                GetValue(snapshot, "baseAsset.currencyCode"), GetValue(snapshot, "quoteAsset.assetId"),
                GetValue(snapshot, "quoteAsset.assetName"), GetValue(snapshot, "quoteAsset.currencyCode"),
                GetValue(snapshot, "lotSizeRawProtocol"), GetValue(snapshot, "lotSizeRawUnits"),
                GetValue(snapshot, "lotSizeApiUnitsDerived"), GetValue(snapshot, "lotSizeDecodeRule"),
                GetValue(snapshot, "measurementUnitsRaw"), GetValue(snapshot, "measurementUnitsDecoded"),
                GetValue(snapshot, "minVolumeRawProtocol"), GetValue(snapshot, "minVolumeApiUnits"),
                GetValue(snapshot, "maxVolumeRawProtocol"), GetValue(snapshot, "maxVolumeApiUnits"),
                GetValue(snapshot, "stepVolumeRawProtocol"), GetValue(snapshot, "stepVolumeApiUnits"),
                GetValue(snapshot, "commissionBaseRaw"), GetValue(snapshot, "commissionTypeRaw"),
                GetValue(snapshot, "commissionType"), GetValue(snapshot, "preciseTradingCommissionRateRaw"),
                GetValue(snapshot, "preciseTradingCommissionRateDecoded"), GetValue(snapshot, "tradingCommissionRateUnit"),
                GetValue(snapshot, "tradingCommissionRateLegacyRaw"), GetValue(snapshot, "tradingCommissionRateLegacyDecoded"),
                GetValue(snapshot, "minCommissionTypeRaw"), GetValue(snapshot, "minCommissionType"),
                GetValue(snapshot, "minCommissionAssetRaw"), GetValue(snapshot, "minCommissionAssetCurrency"),
                GetValue(snapshot, "preciseMinCommissionRaw"), GetValue(snapshot, "preciseMinCommissionDecoded"),
                GetValue(snapshot, "preciseMinCommissionUnit"), GetValue(snapshot, "minCommissionLegacyRaw"),
                GetValue(snapshot, "pnlConversionFeeRateRaw"), GetValue(snapshot, "pnlConversionFeeRateFraction"),
                GetValue(snapshot, "pnlConversionFeeRatePercent"), GetValue(snapshot, "otherInstrumentMetadata"),
                snapshot?.GetRawText() ?? version.UnparsedSnapshotJson ?? "null",
                version.SnapshotJsonError
            ]);
        }
        return csv.ToString();
    }

    private static string? GetValue(JsonElement? snapshot, string path)
    {
        if (!snapshot.HasValue)
            return null;
        JsonElement current = snapshot.Value;
        foreach (string part in path.Split('.'))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(part, out current))
                return null;
        }
        return current.ValueKind == JsonValueKind.Null
            ? "null"
            : current.ValueKind == JsonValueKind.String
                ? current.GetString()
                : current.GetRawText();
    }

    private static void AppendRow(StringBuilder csv, IReadOnlyList<object?> values)
    {
        csv.AppendJoin(',', values.Select(FormatCsvValue));
        csv.AppendLine();
    }

    private static string FormatCsvValue(object? value)
    {
        string text = value switch
        {
            null => "null",
            DateTimeOffset dateTimeOffset => dateTimeOffset.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            DateTime dateTime => dateTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
            _ => value.ToString() ?? ""
        };
        return text.IndexOfAny([',', '"', '\r', '\n']) < 0
            ? text
            : "\"" + text.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
