using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public static class FinancialConditionSnapshotAuditor
{
    private static readonly JsonSerializerOptions FingerprintJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly JsonSerializerOptions SnapshotJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private static readonly (string Path, bool Numeric)[] OptionalFields =
    [
        ("preciseTradingCommissionRateRaw", true),
        ("minCommissionTypeRaw", true),
        ("minCommissionAssetRaw", false),
        ("preciseMinCommissionRaw", true),
        ("pnlConversionFeeRateRaw", true),
        ("lotSizeRawProtocol", true),
        ("baseAsset.assetId", true),
        ("quoteAsset.assetId", true),
        ("minVolumeRawProtocol", true),
        ("maxVolumeRawProtocol", true),
        ("stepVolumeRawProtocol", true)
    ];

    public static string CreateFinancialConditionsFingerprint(CTraderInstrumentFinancialMetadataSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var payload = new FinancialConditionFingerprintPayload(
            "FC2",
            snapshot.AccountCurrency,
            new AssetIdentity(snapshot.BaseAsset?.AssetId, snapshot.BaseAsset?.CurrencyCode),
            new AssetIdentity(snapshot.QuoteAsset?.AssetId, snapshot.QuoteAsset?.CurrencyCode),
            snapshot.LotSizeRawProtocol,
            snapshot.LotSizeRawUnits,
            snapshot.LotSizeApiUnitsDerived,
            snapshot.CommissionBaseRaw,
            snapshot.MeasurementUnitsRaw,
            snapshot.MeasurementUnitsDecoded,
            snapshot.MinVolumeRawProtocol,
            snapshot.MinVolumeApiUnits,
            snapshot.MaxVolumeRawProtocol,
            snapshot.MaxVolumeApiUnits,
            snapshot.StepVolumeRawProtocol,
            snapshot.StepVolumeApiUnits,
            snapshot.CommissionTypeRaw,
            snapshot.PreciseTradingCommissionRateRaw,
            snapshot.PreciseTradingCommissionRateDecoded,
            snapshot.TradingCommissionRateUnit,
            snapshot.TradingCommissionRateLegacyRaw,
            snapshot.TradingCommissionRateLegacyDecoded,
            snapshot.MinCommissionTypeRaw,
            snapshot.MinCommissionAssetRaw,
            snapshot.PreciseMinCommissionRaw,
            snapshot.PreciseMinCommissionDecoded,
            snapshot.MinCommissionLegacyRaw,
            snapshot.PnlConversionFeeRateRaw,
            snapshot.PnlConversionFeeRateFraction,
            snapshot.PnlConversionFeeRatePercent,
            snapshot.OtherInstrumentMetadata is { } metadata
                ? new OtherFinancialConditions(
                    metadata.RawLotSizeProtocol,
                    metadata.ContractSizePerLotDerived,
                    metadata.RawMinVolumeProtocol,
                    metadata.RawMaxVolumeProtocol,
                    metadata.RawStepVolumeProtocol,
                    metadata.SwapLong,
                    metadata.SwapShort,
                    metadata.SwapCalculationTypeValue,
                    metadata.SwapRollover3Days,
                    metadata.SwapPeriodHours,
                    metadata.SwapTimeMinutesUtc,
                    metadata.SkipSwapPeriods,
                    metadata.ChargeSwapAtWeekends,
                    metadata.RolloverCommissionRaw,
                    metadata.SkipRolloverDays,
                    metadata.RolloverCommission3Days,
                    metadata.CommissionTypeValue,
                    metadata.PreciseTradingCommissionRateRaw,
                    metadata.TradingCommissionRate,
                    metadata.TradingCommissionRateUnit,
                    metadata.MinCommissionTypeValue,
                    metadata.MinCommissionAsset,
                    metadata.PreciseMinCommissionRaw,
                    metadata.PreciseMinCommissionAmount,
                    metadata.PnlConversionFeeRateRaw,
                    metadata.PnlConversionFeeFraction,
                    metadata.PnlConversionFeePercent,
                    metadata.LeverageId)
                : null);
        return "FC2:" + Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(payload, FingerprintJsonOptions)));
    }

    public static FinancialConditionSnapshotAuditReport CreateReport(
        FinancialConditionSnapshotAuditDatabaseData databaseData,
        DateTimeOffset exportedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(databaseData);
        if (exportedAtUtc.Offset != TimeSpan.Zero)
            exportedAtUtc = exportedAtUtc.ToUniversalTime();

        var issues = new List<FinancialConditionSnapshotAuditIssue>();
        var presence = OptionalFields.ToDictionary(
            field => field.Path,
            _ => new MutableFieldPresence(),
            StringComparer.Ordinal);
        var auditedRows = new List<AuditedRow>(databaseData.Rows.Count);
        foreach (FinancialConditionSnapshotAuditStoredRow row in databaseData.Rows)
        {
            auditedRows.Add(AuditRow(row, presence, issues));
        }

        var groups = auditedRows.GroupBy(row => row.GroupKey, StringComparer.Ordinal)
            .Select(group => CreateInstrumentGroup(group.ToArray()))
            .ToArray();
        var identifiableGroups = groups.Where(group => group.AccountId.HasValue && group.SymbolId.HasValue).ToArray();
        int duplicateStoredFingerprintGroups = CountDuplicateFingerprintGroups(identifiableGroups, version => version.StoredFingerprint);
        int duplicateFinancialConditionsGroups = identifiableGroups.Count(
            instrument => instrument.AdjacentFinancialConditionDuplicatePairCount > 0);
        int adjacentFinancialConditionDuplicatePairs = identifiableGroups.Sum(
            instrument => instrument.AdjacentFinancialConditionDuplicatePairCount);
        int uncertainFinancialConditionAdjacencies = identifiableGroups.Sum(
            instrument => instrument.UncertainFinancialConditionAdjacencyCount);

        long totalObservationCount = 0;
        bool observationCountsAreValid = true;
        foreach (AuditedRow auditedRow in auditedRows)
        {
            if (auditedRow.Row.ObservationCount is not > 0)
            {
                observationCountsAreValid = false;
                continue;
            }
            try
            {
                totalObservationCount = checked(totalObservationCount + auditedRow.Row.ObservationCount.Value);
            }
            catch (OverflowException)
            {
                observationCountsAreValid = false;
                AddIssue(issues, "InvalidValue", auditedRow.Row, "ObservationCount",
                    "Součet ObservationCount přesahuje rozsah Int64.");
            }
        }
        if (totalObservationCount < auditedRows.Count)
            observationCountsAreValid = false;
        bool snapshotCountMatchesDatabaseCount = databaseData.DatabaseRowCount == auditedRows.Count;
        if (!snapshotCountMatchesDatabaseCount)
            issues.Add(new FinancialConditionSnapshotAuditIssue
            {
                Category = "InvalidValue",
                Field = "SnapshotCount",
                Message = $"SQLite COUNT(*)={databaseData.DatabaseRowCount}, ale načteno bylo {auditedRows.Count} řádků."
            });
        if (!observationCountsAreValid && !issues.Any(issue =>
                issue.Category == "InvalidValue" && issue.Field == "ObservationCount"))
            issues.Add(new FinancialConditionSnapshotAuditIssue
            {
                Category = "InvalidValue",
                Field = "ObservationCount",
                Message = "Součet ObservationCount je neplatný nebo menší než počet snapshotů."
            });

        var orderedInstruments = groups
            .OrderBy(group => group.AccountId)
            .ThenBy(group => group.SymbolId)
            .ThenBy(group => group.AccountIdRaw, StringComparer.Ordinal)
            .ThenBy(group => group.SymbolIdRaw, StringComparer.Ordinal)
            .ToArray();
        return new FinancialConditionSnapshotAuditReport
        {
            ExportedAtUtc = exportedAtUtc,
            DatabaseSchemaVersion = databaseData.DatabaseSchemaVersion,
            DatabaseRowCount = databaseData.DatabaseRowCount,
            SnapshotCount = auditedRows.Count,
            SnapshotCountMatchesDatabaseRowCount = snapshotCountMatchesDatabaseCount,
            TotalObservationCount = totalObservationCount,
            ObservationCountsAreValid = observationCountsAreValid,
            AccountCount = identifiableGroups.Select(group => group.AccountId!.Value).Distinct().Count(),
            InstrumentCount = identifiableGroups.Length,
            SingleSnapshotInstrumentCount = identifiableGroups.Count(group => group.SnapshotCount == 1),
            MultiSnapshotInstrumentCount = identifiableGroups.Count(group => group.SnapshotCount > 1),
            UnidentifiedSnapshotGroupCount = groups.Length - identifiableGroups.Length,
            InstrumentCountWithoutHistory = null,
            InstrumentCoverageAvailability = "Unavailable: SQLite does not persist the complete cTrader symbol catalog.",
            DuplicateStoredFingerprintGroupCount = duplicateStoredFingerprintGroups,
            DuplicateFinancialConditionsGroupCount = duplicateFinancialConditionsGroups,
            AdjacentFinancialConditionDuplicatePairCount = adjacentFinancialConditionDuplicatePairs,
            UncertainFinancialConditionAdjacencyCount = uncertainFinancialConditionAdjacencies,
            MissingOptionalValueCount = issues.Count(issue => issue.Category == "MissingOptionalValue"),
            MissingRequiredValueCount = issues.Count(issue => issue.Category == "MissingRequiredValue"),
            InvalidValueCount = issues.Count(issue => issue.Category == "InvalidValue"),
            InconsistentRawAndDecodedValueCount = issues.Count(issue => issue.Category == "InconsistentRawAndDecodedValue"),
            FieldPresence = presence.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.ToModel(),
                StringComparer.Ordinal),
            Instruments = orderedInstruments,
            Issues = issues
        };
    }

    private static AuditedRow AuditRow(
        FinancialConditionSnapshotAuditStoredRow row,
        IDictionary<string, MutableFieldPresence> presence,
        ICollection<FinancialConditionSnapshotAuditIssue> issues)
    {
        int issueStart = issues.Count;
        JsonElement? payload = null;
        CTraderInstrumentFinancialMetadataSnapshot? snapshot = null;
        string? jsonError = null;
        string? jsonErrorKind = null;
        if (string.IsNullOrWhiteSpace(row.SnapshotJson))
        {
            jsonError = "SnapshotJson is empty.";
            jsonErrorKind = "JsonDeserializationError";
            AddIssue(issues, "InvalidValue", row, "SnapshotJson", jsonError);
        }
        else
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(row.SnapshotJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    jsonError = "SnapshotJson root is not an object.";
                    jsonErrorKind = "JsonDeserializationError";
                    AddIssue(issues, "InvalidValue", row, "SnapshotJson", jsonError);
                }
                else
                {
                    payload = document.RootElement.Clone();
                    snapshot = JsonSerializer.Deserialize<CTraderInstrumentFinancialMetadataSnapshot>(
                        row.SnapshotJson, SnapshotJsonOptions);
                }
            }
            catch (JsonException exception)
            {
                jsonError = exception.Message;
                jsonErrorKind = "JsonDeserializationError";
                AddIssue(issues, "InvalidValue", row, "SnapshotJson", "SnapshotJson není platný JSON objekt: " + exception.Message);
            }
        }

        if (row.SnapshotId is null or <= 0)
            AddIssue(issues, "InvalidValue", row, "SnapshotId", "SnapshotId chybí nebo není kladné celé číslo.");
        if (row.AccountId is null or <= 0)
            AddIssue(issues, "InvalidValue", row, "AccountId", "AccountId chybí nebo není kladné celé číslo.");
        if (row.SymbolId is null or <= 0)
            AddIssue(issues, "InvalidValue", row, "SymbolId", "SymbolId chybí nebo není kladné celé číslo.");
        if (row.SnapshotSchemaVersion is null or <= 0)
            AddIssue(issues, "InvalidValue", row, "SnapshotSchemaVersion", "SnapshotSchemaVersion chybí nebo není kladné celé číslo.");
        if (string.IsNullOrWhiteSpace(row.Fingerprint))
            AddIssue(issues, "MissingRequiredValue", row, "Fingerprint", "Uložený fingerprint chybí.");
        if (row.ObservationCount is null or <= 0)
            AddIssue(issues, "InvalidValue", row, "ObservationCount", "ObservationCount chybí nebo není kladné celé číslo.");

        DateTimeOffset? capturedAtUtc = ParseTimestamp(row.CapturedAtUtcRaw);
        DateTimeOffset? lastObservedAtUtc = ParseTimestamp(row.LastObservedAtUtcRaw);
        ValidateStoredTimestamp(issues, row, "CapturedAtUtc", row.CapturedAtUtcRaw, capturedAtUtc);
        ValidateStoredTimestamp(issues, row, "LastObservedAtUtc", row.LastObservedAtUtcRaw, lastObservedAtUtc);
        if (capturedAtUtc.HasValue && lastObservedAtUtc.HasValue && lastObservedAtUtc < capturedAtUtc)
            AddIssue(issues, "InvalidValue", row, "LastObservedAtUtc", "LastObservedAtUtc je dřívější než CapturedAtUtc.");

        if (payload.HasValue)
        {
            ValidatePayloadIdentity(issues, row, payload.Value, "accountId", row.AccountId);
            ValidatePayloadIdentity(issues, row, payload.Value, "symbolId", row.SymbolId);
            ValidatePayloadSchemaVersion(issues, row, payload.Value);
            ValidatePayloadTimestamp(issues, row, payload.Value, "capturedAtUtc", capturedAtUtc);
            ValidateRequiredString(issues, row, payload.Value, "instrumentCode");
            ValidateRequiredString(issues, row, payload.Value, "accountCurrency");

            JsonElement? commissionType = GetProperty(payload.Value, "commissionTypeRaw");
            if (!commissionType.HasValue || commissionType.Value.ValueKind == JsonValueKind.Null)
                AddIssue(issues, "MissingRequiredValue", row, "commissionTypeRaw",
                    "CommissionType je nutný pro bezpečnou interpretaci sazby.");
            else if (!commissionType.Value.TryGetInt32(out int type) || type is < 1 or > 4)
                AddIssue(issues, "InvalidValue", row, "commissionTypeRaw",
                    "CommissionTypeRaw není podporovaný typ provize cTrader (1–4).");

            foreach ((string path, bool numeric) in OptionalFields)
            {
                JsonElement? value = GetProperty(payload.Value, path);
                MutableFieldPresence fieldPresence = presence[path];
                if (!value.HasValue || value.Value.ValueKind == JsonValueKind.Null)
                {
                    fieldPresence.NullCount++;
                    AddIssue(issues, "MissingOptionalValue", row, path,
                        "Volitelná hodnota v uloženém snapshotu chybí nebo je null.");
                }
                else
                {
                    fieldPresence.PresentCount++;
                    if (numeric && value.Value.TryGetDecimal(out decimal numericValue) && numericValue == 0m)
                        fieldPresence.ExplicitZeroCount++;
                    if (numeric && !value.Value.TryGetDecimal(out _))
                        AddIssue(issues, "InvalidValue", row, path, "Očekávána byla číselná hodnota nebo null.");
                }
            }

            ValidateNonNegative(issues, row, payload.Value,
                "preciseTradingCommissionRateRaw", "preciseMinCommissionRaw", "pnlConversionFeeRateRaw",
                "lotSizeRawProtocol", "minVolumeRawProtocol", "maxVolumeRawProtocol", "stepVolumeRawProtocol");
            ValidateRawDecodedPairs(issues, row, payload.Value);
        }

        string groupKey = row.AccountId.HasValue && row.SymbolId.HasValue
            ? $"{row.AccountId.Value.ToString(CultureInfo.InvariantCulture)}\u001f{row.SymbolId.Value.ToString(CultureInfo.InvariantCulture)}"
            : $"unidentified\u001f{row.SnapshotIdRaw ?? "null"}";
        string? financialFingerprint = snapshot is null
            ? null
            : CreateFinancialConditionsFingerprint(snapshot);
        if (row.Fingerprint is { } storedFingerprint && storedFingerprint.StartsWith("FC2:", StringComparison.Ordinal))
        {
            string hash = storedFingerprint[4..];
            if (hash.Length != 64 || hash.Any(character => !Uri.IsHexDigit(character)))
            {
                AddIssue(issues, "InvalidValue", row, "Fingerprint", "Uložený FC2 fingerprint nemá platný SHA-256 formát.");
            }
            else if (financialFingerprint is not null &&
                     !string.Equals(storedFingerprint, financialFingerprint, StringComparison.Ordinal))
            {
                AddIssue(issues, "InvalidValue", row, "Fingerprint", "Uložený FC2 fingerprint neodpovídá hodnotám snapshotu.");
            }
        }
        FinancialConditionSnapshotAuditIssue[] rowIssues = issues.Skip(issueStart).ToArray();
        FinancialConditionSnapshotAuditIssue? invalidIssue = rowIssues.FirstOrDefault(issue =>
            issue.Category is "InvalidValue" or "MissingRequiredValue" or "InconsistentRawAndDecodedValue");
        FinancialConditionSnapshotAuditIssue? snapshotIssue = rowIssues.FirstOrDefault(issue =>
            (issue.Category is "InvalidValue" or "MissingRequiredValue" or "InconsistentRawAndDecodedValue") &&
            IsSnapshotPayloadField(issue.Field));
        if (jsonErrorKind is null && snapshotIssue is not null)
        {
            jsonErrorKind = "SnapshotValidationError";
            jsonError = snapshotIssue.Message;
        }
        string? historicalDataValidationErrorKind = invalidIssue is not null && jsonErrorKind is null
            ? "HistoricalDataValidationError"
            : null;
        return new AuditedRow(row, payload, snapshot, jsonError, jsonErrorKind, capturedAtUtc,
            lastObservedAtUtc, historicalDataValidationErrorKind is null ? null : invalidIssue?.Message,
            historicalDataValidationErrorKind, financialFingerprint, groupKey,
            jsonErrorKind is null && invalidIssue is null && snapshot is not null);
    }

    private static bool IsSnapshotPayloadField(string field) => field is
        "accountId" or "symbolId" or "schemaVersion" or "capturedAtUtc" or "instrumentCode" or
        "accountCurrency" or "commissionTypeRaw" or "preciseTradingCommissionRateRaw" or
        "minCommissionTypeRaw" or "minCommissionAssetRaw" or "preciseMinCommissionRaw" or
        "pnlConversionFeeRateRaw" or "lotSizeRawProtocol" or "baseAsset.assetId" or "quoteAsset.assetId" or
        "minVolumeRawProtocol" or "maxVolumeRawProtocol" or "stepVolumeRawProtocol" or
        "preciseTradingCommissionRateDecoded" or "preciseMinCommissionDecoded" or
        "pnlConversionFeeRateFraction" or "lotSizeRawUnits" or "lotSizeApiUnitsDerived" or
        "minVolumeApiUnits" or "maxVolumeApiUnits" or "stepVolumeApiUnits" or
        "pnlConversionFeeRatePercent" or "rawLotSizeProtocol" or "contractSizePerLotDerived";

    private static void ValidateRawDecodedPairs(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement payload)
    {
        JsonElement? commissionType = GetProperty(payload, "commissionTypeRaw");
        JsonElement? commissionRaw = GetProperty(payload, "preciseTradingCommissionRateRaw");
        if (commissionRaw is { ValueKind: not JsonValueKind.Null } && commissionType is { ValueKind: not JsonValueKind.Null } &&
            commissionType.Value.TryGetInt32(out int type) && type is >= 1 and <= 4)
        {
            decimal scale = type == 3 ? 100_000m : 100_000_000m;
            CheckScaledPair(issues, row, payload, "preciseTradingCommissionRateRaw",
                "preciseTradingCommissionRateDecoded", scale);
        }
        CheckScaledPair(issues, row, payload, "preciseMinCommissionRaw", "preciseMinCommissionDecoded", 100_000_000m);
        CheckScaledPair(issues, row, payload, "pnlConversionFeeRateRaw", "pnlConversionFeeRateFraction", 10_000m);
        CheckScaledPair(issues, row, payload, "lotSizeRawProtocol", "lotSizeRawUnits", 100m);
        CheckScaledPair(issues, row, payload, "minVolumeRawProtocol", "minVolumeApiUnits", 100m);
        CheckScaledPair(issues, row, payload, "maxVolumeRawProtocol", "maxVolumeApiUnits", 100m);
        CheckScaledPair(issues, row, payload, "stepVolumeRawProtocol", "stepVolumeApiUnits", 100m);
        CheckScaledPair(issues, row, payload, "pnlConversionFeeRateFraction", "pnlConversionFeeRatePercent", 0.01m);
        CheckScaledPair(issues, row, payload, "lotSizeRawProtocol", "lotSizeApiUnitsDerived", 1m);

        JsonElement? other = GetProperty(payload, "otherInstrumentMetadata");
        if (other.HasValue && other.Value.ValueKind == JsonValueKind.Object)
        {
            CheckScaledPair(issues, row, other.Value, "rawLotSizeProtocol", "contractSizePerLotDerived", 100m);
        }

        JsonElement? minimum = GetProperty(payload, "minVolumeRawProtocol");
        JsonElement? maximum = GetProperty(payload, "maxVolumeRawProtocol");
        if (TryGetDecimal(minimum, out decimal minValue) && TryGetDecimal(maximum, out decimal maxValue) &&
            minValue > 0m && maxValue > 0m && minValue > maxValue)
            AddIssue(issues, "InvalidValue", row, "minVolumeRawProtocol",
                "MinVolumeRawProtocol je vyšší než MaxVolumeRawProtocol.");
    }

    private static void CheckScaledPair(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement root,
        string rawPath,
        string decodedPath,
        decimal divisor)
    {
        JsonElement? raw = GetProperty(root, rawPath);
        JsonElement? decoded = GetProperty(root, decodedPath);
        bool hasRaw = raw.HasValue && raw.Value.ValueKind != JsonValueKind.Null;
        bool hasDecoded = decoded.HasValue && decoded.Value.ValueKind != JsonValueKind.Null;
        if (!hasRaw && !hasDecoded)
            return;
        if (!hasRaw || !hasDecoded || !TryGetDecimal(raw, out decimal rawValue) || !TryGetDecimal(decoded, out decimal decodedValue))
        {
            AddIssue(issues, "InconsistentRawAndDecodedValue", row, rawPath,
                $"Raw hodnota a dekódovaná hodnota {decodedPath} nejsou obě dostupné jako čísla.");
            return;
        }
        if (rawValue / divisor != decodedValue)
            AddIssue(issues, "InconsistentRawAndDecodedValue", row, rawPath,
                $"Raw hodnota po převodu jednotek neodpovídá {decodedPath}.");
    }

    private static void ValidateNonNegative(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement payload,
        params string[] paths)
    {
        foreach (string path in paths)
        {
            JsonElement? value = GetProperty(payload, path);
            if (TryGetDecimal(value, out decimal number) && number < 0m)
                AddIssue(issues, "InvalidValue", row, path, "Finanční nebo objemová raw hodnota je záporná.");
        }
    }

    private static void ValidatePayloadIdentity(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement payload,
        string propertyName,
        long? databaseValue)
    {
        JsonElement? value = GetProperty(payload, propertyName);
        if (!value.HasValue || value.Value.ValueKind == JsonValueKind.Null)
        {
            AddIssue(issues, "MissingRequiredValue", row, propertyName, "Identifikátor chybí v JSON snapshotu.");
            return;
        }
        if (!value.Value.TryGetInt64(out long payloadValue))
        {
            AddIssue(issues, "InvalidValue", row, propertyName, "Identifikátor v JSON snapshotu není celé číslo.");
            return;
        }
        if (databaseValue != payloadValue)
            AddIssue(issues, "InvalidValue", row, propertyName, "Identifikátor v JSON snapshotu neodpovídá SQLite sloupci.");
    }

    private static void ValidatePayloadSchemaVersion(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement payload)
    {
        JsonElement? value = GetProperty(payload, "schemaVersion");
        if (!value.HasValue || value.Value.ValueKind == JsonValueKind.Null)
        {
            AddIssue(issues, "MissingRequiredValue", row, "schemaVersion", "Verze schématu chybí v JSON snapshotu.");
            return;
        }
        if (!value.Value.TryGetInt32(out int schemaVersion) || schemaVersion <= 0 ||
            row.SnapshotSchemaVersion != schemaVersion)
            AddIssue(issues, "InvalidValue", row, "schemaVersion",
                "JSON schemaVersion chybí, není kladná nebo neodpovídá SQLite sloupci.");
    }

    private static void ValidatePayloadTimestamp(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement payload,
        string propertyName,
        DateTimeOffset? databaseValue)
    {
        JsonElement? value = GetProperty(payload, propertyName);
        if (!value.HasValue || value.Value.ValueKind != JsonValueKind.String)
        {
            AddIssue(issues, "MissingRequiredValue", row, propertyName, "Čas zachycení chybí v JSON snapshotu.");
            return;
        }
        DateTimeOffset? payloadValue = ParseTimestamp(value.Value.GetString());
        if (!payloadValue.HasValue)
        {
            AddIssue(issues, "InvalidValue", row, propertyName, "Čas v JSON snapshotu není platné ISO datum/čas.");
            return;
        }
        if (databaseValue.HasValue && payloadValue.Value != databaseValue.Value)
            AddIssue(issues, "InvalidValue", row, propertyName, "Čas v JSON snapshotu neodpovídá SQLite sloupci.");
    }

    private static void ValidateRequiredString(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        JsonElement payload,
        string propertyName)
    {
        JsonElement? value = GetProperty(payload, propertyName);
        if (!value.HasValue || value.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ||
            value.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.Value.GetString()))
            AddIssue(issues, "MissingRequiredValue", row, propertyName, "Požadovaný identifikační údaj chybí.");
        else if (value.Value.ValueKind != JsonValueKind.String)
            AddIssue(issues, "InvalidValue", row, propertyName, "Požadovaný identifikační údaj není text.");
    }

    private static void ValidateStoredTimestamp(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        FinancialConditionSnapshotAuditStoredRow row,
        string field,
        string? raw,
        DateTimeOffset? parsed)
    {
        if (string.IsNullOrWhiteSpace(raw))
            AddIssue(issues, "MissingRequiredValue", row, field, "Časové pole v SQLite chybí.");
        else if (!parsed.HasValue)
            AddIssue(issues, "InvalidValue", row, field, "Časové pole v SQLite není platné ISO datum/čas.");
        else if (parsed.Value.Offset != TimeSpan.Zero)
            AddIssue(issues, "InvalidValue", row, field, "Časové pole není uloženo v UTC.");
    }

    private static FinancialConditionSnapshotAuditInstrument CreateInstrumentGroup(AuditedRow[] rows)
    {
        AuditedRow[] ordered = rows
            .OrderBy(row => row.CapturedAtUtc ?? DateTimeOffset.MinValue)
            .ThenBy(row => row.Row.SnapshotId ?? long.MaxValue)
            .ToArray();
        var analyzedVersions = new List<AnalyzedVersion>(ordered.Length);
        AuditedRow? previousValidVersion = null;
        bool invalidVersionBetweenValidSnapshots = false;
        int adjacentDuplicatePairCount = 0;
        int uncertainAdjacencyCount = 0;
        foreach (AuditedRow row in ordered)
        {
            if (!row.IsValidForFingerprint)
            {
                analyzedVersions.Add(new AnalyzedVersion(row, "UnreadableOrInvalid", null));
                if (previousValidVersion is not null)
                    invalidVersionBetweenValidSnapshots = true;
                continue;
            }

            if (previousValidVersion is null)
            {
                analyzedVersions.Add(new AnalyzedVersion(row, "FirstValidSnapshot", null));
            }
            else if (invalidVersionBetweenValidSnapshots)
            {
                analyzedVersions.Add(new AnalyzedVersion(row, "UncertainDueToInvalidIntermediateSnapshot",
                    previousValidVersion.Row.SnapshotId));
                uncertainAdjacencyCount++;
            }
            else if (string.Equals(row.FinancialConditionsFingerprint,
                         previousValidVersion.FinancialConditionsFingerprint, StringComparison.Ordinal))
            {
                analyzedVersions.Add(new AnalyzedVersion(row, "SuspectedAdjacentDuplicate",
                    previousValidVersion.Row.SnapshotId));
                adjacentDuplicatePairCount++;
            }
            else
            {
                analyzedVersions.Add(new AnalyzedVersion(row, "FinancialConditionsDiffer",
                    previousValidVersion.Row.SnapshotId));
            }

            previousValidVersion = row;
            invalidVersionBetweenValidSnapshots = false;
        }

        long observationCount = 0;
        foreach (AuditedRow row in ordered)
        {
            if (row.Row.ObservationCount is > 0)
                observationCount = long.MaxValue - observationCount < row.Row.ObservationCount.Value
                    ? long.MaxValue
                    : observationCount + row.Row.ObservationCount.Value;
        }
        string? instrumentCode = null;
        string? instrumentName = null;
        foreach (AuditedRow row in ordered.Reverse())
        {
            if (row.Snapshot is null)
                continue;
            instrumentCode ??= row.Snapshot.InstrumentCode;
            instrumentName ??= row.Snapshot.InstrumentName;
        }
        string?[] semanticFingerprints = ordered.Select(row => row.FinancialConditionsFingerprint).ToArray();
        string[] validFingerprints = ordered
            .Where(row => row.IsValidForFingerprint)
            .Select(row => row.FinancialConditionsFingerprint!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        bool financialConditionsChanged = validFingerprints.Length > 1;
        bool hasInvalidVersions = ordered.Any(row => !row.IsValidForFingerprint);
        DateTimeOffset? lastObservedAtUtc = ordered
            .Where(row => row.LastObservedAtUtc.HasValue)
            .Select(row => row.LastObservedAtUtc!.Value)
            .DefaultIfEmpty()
            .Max();
        return new FinancialConditionSnapshotAuditInstrument
        {
            AccountId = ordered[0].Row.AccountId,
            SymbolId = ordered[0].Row.SymbolId,
            AccountIdRaw = ordered[0].Row.AccountIdRaw,
            SymbolIdRaw = ordered[0].Row.SymbolIdRaw,
            InstrumentCode = instrumentCode,
            InstrumentName = instrumentName,
            SnapshotCount = ordered.Length,
            ObservationCount = observationCount,
            FirstCapturedAtUtc = ordered.Select(row => row.CapturedAtUtc).FirstOrDefault(value => value.HasValue),
            LastCapturedAtUtc = ordered.Select(row => row.CapturedAtUtc).LastOrDefault(value => value.HasValue),
            LastObservedAtUtc = lastObservedAtUtc == default ? null : lastObservedAtUtc,
            FinancialConditionsChanged = financialConditionsChanged,
            FinancialConditionsChangeAssessment = financialConditionsChanged
                ? "Changed"
                : hasInvalidVersions ? "IndeterminateDueToInvalidSnapshot" : "NoChangeObserved",
            AdjacentFinancialConditionDuplicatePairCount = adjacentDuplicatePairCount,
            UncertainFinancialConditionAdjacencyCount = uncertainAdjacencyCount,
            StoredFingerprints = ordered.Select(row => row.Row.Fingerprint).ToArray(),
            FinancialConditionsFingerprints = semanticFingerprints,
            Versions = analyzedVersions.Select(ToVersion).ToArray()
        };
    }

    private static FinancialConditionSnapshotAuditVersion ToVersion(AnalyzedVersion analyzed)
    {
        AuditedRow row = analyzed.Row;
        return new FinancialConditionSnapshotAuditVersion
        {
            SnapshotId = row.Row.SnapshotId,
            SnapshotSchemaVersion = row.Row.SnapshotSchemaVersion,
            StoredFingerprint = row.Row.Fingerprint,
            FinancialConditionsFingerprint = row.FinancialConditionsFingerprint,
            FinancialConditionsAdjacencyStatus = analyzed.AdjacencyStatus,
            AdjacentPreviousSnapshotId = analyzed.PreviousSnapshotId,
            SnapshotJsonErrorKind = row.JsonErrorKind,
            HistoricalDataValidationErrorKind = row.HistoricalDataValidationErrorKind,
            HistoricalDataValidationError = row.HistoricalDataValidationError,
            CapturedAtUtcRaw = row.Row.CapturedAtUtcRaw,
            LastObservedAtUtcRaw = row.Row.LastObservedAtUtcRaw,
            ObservationCount = row.Row.ObservationCount,
            Snapshot = row.Payload,
            UnparsedSnapshotJson = row.Payload.HasValue ? null : row.Row.SnapshotJson,
            SnapshotJsonError = row.JsonError
        };
    }

    private static int CountDuplicateFingerprintGroups(
        IEnumerable<FinancialConditionSnapshotAuditInstrument> instruments,
        Func<FinancialConditionSnapshotAuditVersion, string?> fingerprintSelector) =>
        instruments.Sum(instrument => instrument.Versions
            .Select(fingerprintSelector)
            .Where(fingerprint => !string.IsNullOrWhiteSpace(fingerprint))
            .GroupBy(fingerprint => fingerprint!, StringComparer.Ordinal)
            .Count(group => group.Count() > 1));

    private static JsonElement? GetProperty(JsonElement element, string propertyPath)
    {
        JsonElement current = element;
        foreach (string name in propertyPath.Split('.'))
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
                return null;
        }
        return current;
    }

    private static bool TryGetDecimal(JsonElement? element, out decimal value)
    {
        value = 0m;
        return element.HasValue && element.Value.ValueKind == JsonValueKind.Number && element.Value.TryGetDecimal(out value);
    }

    private static DateTimeOffset? ParseTimestamp(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset parsed)
            ? parsed : null;

    private static void AddIssue(
        ICollection<FinancialConditionSnapshotAuditIssue> issues,
        string category,
        FinancialConditionSnapshotAuditStoredRow row,
        string field,
        string message) =>
        issues.Add(new FinancialConditionSnapshotAuditIssue
        {
            Category = category,
            SnapshotId = row.SnapshotId,
            AccountId = row.AccountId,
            SymbolId = row.SymbolId,
            Field = field,
            Message = message
        });

    private sealed record AuditedRow(
        FinancialConditionSnapshotAuditStoredRow Row,
        JsonElement? Payload,
        CTraderInstrumentFinancialMetadataSnapshot? Snapshot,
        string? JsonError,
        string? JsonErrorKind,
        DateTimeOffset? CapturedAtUtc,
        DateTimeOffset? LastObservedAtUtc,
        string? HistoricalDataValidationError,
        string? HistoricalDataValidationErrorKind,
        string? FinancialConditionsFingerprint,
        string GroupKey,
        bool IsValidForFingerprint);

    private sealed record AnalyzedVersion(
        AuditedRow Row,
        string AdjacencyStatus,
        long? PreviousSnapshotId);

    private sealed class MutableFieldPresence
    {
        public long PresentCount { get; set; }
        public long NullCount { get; set; }
        public long ExplicitZeroCount { get; set; }

        public FinancialConditionSnapshotAuditFieldPresence ToModel() => new()
        {
            PresentCount = PresentCount,
            NullCount = NullCount,
            ExplicitZeroCount = ExplicitZeroCount
        };
    }

    private sealed record AssetIdentity(long? AssetId, string? CurrencyCode);

    private sealed record FinancialConditionFingerprintPayload(
        string Version,
        string? AccountCurrency,
        AssetIdentity BaseAsset,
        AssetIdentity QuoteAsset,
        long? LotSizeRawProtocol,
        decimal? LotSizeRawUnits,
        decimal? LotSizeApiUnitsDerived,
        long? CommissionBaseRaw,
        string? MeasurementUnitsRaw,
        string? MeasurementUnitsDecoded,
        long? MinVolumeRawProtocol,
        decimal? MinVolumeApiUnits,
        long? MaxVolumeRawProtocol,
        decimal? MaxVolumeApiUnits,
        long? StepVolumeRawProtocol,
        decimal? StepVolumeApiUnits,
        int? CommissionTypeRaw,
        long? PreciseTradingCommissionRateRaw,
        decimal? PreciseTradingCommissionRateDecoded,
        string? TradingCommissionRateUnit,
        decimal? TradingCommissionRateLegacyRaw,
        decimal? TradingCommissionRateLegacyDecoded,
        int? MinCommissionTypeRaw,
        string? MinCommissionAssetRaw,
        long? PreciseMinCommissionRaw,
        decimal? PreciseMinCommissionDecoded,
        decimal? MinCommissionLegacyRaw,
        int? PnlConversionFeeRateRaw,
        decimal? PnlConversionFeeRateFraction,
        decimal? PnlConversionFeeRatePercent,
        OtherFinancialConditions? OtherInstrumentMetadata);

    private sealed record OtherFinancialConditions(
        long? RawLotSizeProtocol,
        decimal? ContractSizePerLotDerived,
        long? RawMinVolumeProtocol,
        long? RawMaxVolumeProtocol,
        long? RawStepVolumeProtocol,
        decimal? SwapLong,
        decimal? SwapShort,
        int? SwapCalculationTypeValue,
        int? SwapRollover3Days,
        int? SwapPeriodHours,
        int? SwapTimeMinutesUtc,
        int? SkipSwapPeriods,
        bool? ChargeSwapAtWeekends,
        long? RolloverCommissionRaw,
        int? SkipRolloverDays,
        int? RolloverCommission3Days,
        int? CommissionTypeValue,
        long? PreciseTradingCommissionRateRaw,
        decimal? TradingCommissionRate,
        string? TradingCommissionRateUnit,
        int? MinCommissionTypeValue,
        string? MinCommissionAsset,
        long? PreciseMinCommissionRaw,
        decimal? PreciseMinCommissionAmount,
        int? PnlConversionFeeRateRaw,
        decimal? PnlConversionFeeFraction,
        decimal? PnlConversionFeePercent,
        long? LeverageId);
}
