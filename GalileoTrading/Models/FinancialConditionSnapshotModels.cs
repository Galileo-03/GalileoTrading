using System.Text.Json;

namespace GalileoTrading.Models;

public sealed record FinancialConditionSnapshotBatch
{
    public DateTimeOffset CapturedAtUtc { get; init; }
    public int ExpectedInstrumentCount { get; init; }
    public IReadOnlyList<CTraderInstrumentFinancialMetadataSnapshot> Snapshots { get; init; } = [];
    public IReadOnlyList<string> Errors { get; init; } = [];
}

public sealed record FinancialConditionSnapshotSaveResult
{
    public int NewSnapshotCount { get; init; }
    public int ReobservedSnapshotCount { get; init; }
}

public sealed record InstrumentFinancialConditionSnapshotRecord
{
    public long SnapshotId { get; init; }
    public long AccountId { get; init; }
    public long SymbolId { get; init; }
    public string Fingerprint { get; init; } = "";
    public DateTimeOffset CapturedAtUtc { get; init; }
    public DateTimeOffset LastObservedAtUtc { get; init; }
    public long ObservationCount { get; init; }
    public CTraderInstrumentFinancialMetadataSnapshot Snapshot { get; init; } = new();
}

public sealed record InstrumentFinancialConditionSnapshotHistorySummary
{
    public long AccountId { get; init; }
    public long SymbolId { get; init; }
    public int SnapshotCount { get; init; }
    public long TotalObservationCount { get; init; }
    public DateTimeOffset? LatestCapturedAtUtc { get; init; }
    public DateTimeOffset? LastObservedAtUtc { get; init; }
}

public sealed record FinancialConditionSnapshotPersistenceStatus
{
    public bool Succeeded { get; init; }
    public int NewSnapshotCount { get; init; }
    public int ReobservedSnapshotCount { get; init; }
    public int? HistorySnapshotCount { get; init; }
    public DateTimeOffset? LatestCapturedAtUtc { get; init; }
    public DateTimeOffset? LastObservedAtUtc { get; init; }
    public string? Error { get; init; }
}

public sealed record FinancialConditionSnapshotAuditDatabaseData
{
    public int DatabaseSchemaVersion { get; init; }
    public long DatabaseRowCount { get; init; }
    public IReadOnlyList<FinancialConditionSnapshotAuditStoredRow> Rows { get; init; } = [];
}

public sealed record FinancialConditionSnapshotAuditStoredRow
{
    public string? SnapshotIdRaw { get; init; }
    public long? SnapshotId { get; init; }
    public string? AccountIdRaw { get; init; }
    public long? AccountId { get; init; }
    public string? SymbolIdRaw { get; init; }
    public long? SymbolId { get; init; }
    public string? SnapshotSchemaVersionRaw { get; init; }
    public int? SnapshotSchemaVersion { get; init; }
    public string? Fingerprint { get; init; }
    public string? CapturedAtUtcRaw { get; init; }
    public string? LastObservedAtUtcRaw { get; init; }
    public string? ObservationCountRaw { get; init; }
    public long? ObservationCount { get; init; }
    public string SnapshotJson { get; init; } = "";
}

public sealed record FinancialConditionSnapshotAuditIssue
{
    public string Category { get; init; } = "";
    public long? SnapshotId { get; init; }
    public long? AccountId { get; init; }
    public long? SymbolId { get; init; }
    public string Field { get; init; } = "";
    public string Message { get; init; } = "";
}

public sealed record FinancialConditionSnapshotAuditVersion
{
    public long? SnapshotId { get; init; }
    public long? SnapshotSchemaVersion { get; init; }
    public string? StoredFingerprint { get; init; }
    public string? FinancialConditionsFingerprint { get; init; }
    public string FinancialConditionsAdjacencyStatus { get; init; } = "NotEvaluated";
    public long? AdjacentPreviousSnapshotId { get; init; }
    public string? SnapshotJsonErrorKind { get; init; }
    public string? HistoricalDataValidationErrorKind { get; init; }
    public string? HistoricalDataValidationError { get; init; }
    public string? CapturedAtUtcRaw { get; init; }
    public string? LastObservedAtUtcRaw { get; init; }
    public long? ObservationCount { get; init; }
    public JsonElement? Snapshot { get; init; }
    public string? UnparsedSnapshotJson { get; init; }
    public string? SnapshotJsonError { get; init; }
}

public sealed record FinancialConditionSnapshotAuditInstrument
{
    public long? AccountId { get; init; }
    public long? SymbolId { get; init; }
    public string? AccountIdRaw { get; init; }
    public string? SymbolIdRaw { get; init; }
    public string? InstrumentCode { get; init; }
    public string? InstrumentName { get; init; }
    public int SnapshotCount { get; init; }
    public long ObservationCount { get; init; }
    public DateTimeOffset? FirstCapturedAtUtc { get; init; }
    public DateTimeOffset? LastCapturedAtUtc { get; init; }
    public DateTimeOffset? LastObservedAtUtc { get; init; }
    public bool FinancialConditionsChanged { get; init; }
    public string FinancialConditionsChangeAssessment { get; init; } = "NoChangeObserved";
    public int AdjacentFinancialConditionDuplicatePairCount { get; init; }
    public int UncertainFinancialConditionAdjacencyCount { get; init; }
    public IReadOnlyList<string?> StoredFingerprints { get; init; } = [];
    public IReadOnlyList<string?> FinancialConditionsFingerprints { get; init; } = [];
    public IReadOnlyList<FinancialConditionSnapshotAuditVersion> Versions { get; init; } = [];
}

public sealed record FinancialConditionSnapshotAuditFieldPresence
{
    public long PresentCount { get; init; }
    public long NullCount { get; init; }
    public long ExplicitZeroCount { get; init; }
}

public sealed record FinancialConditionSnapshotAuditReport
{
    public int AuditSchemaVersion { get; init; } = 1;
    public DateTimeOffset ExportedAtUtc { get; init; }
    public int DatabaseSchemaVersion { get; init; }
    public long DatabaseRowCount { get; init; }
    public long SnapshotCount { get; init; }
    public bool SnapshotCountMatchesDatabaseRowCount { get; init; }
    public long TotalObservationCount { get; init; }
    public bool ObservationCountsAreValid { get; init; }
    public int AccountCount { get; init; }
    public int InstrumentCount { get; init; }
    public int SingleSnapshotInstrumentCount { get; init; }
    public int MultiSnapshotInstrumentCount { get; init; }
    public int UnidentifiedSnapshotGroupCount { get; init; }
    public int? InstrumentCountWithoutHistory { get; init; }
    public string InstrumentCoverageAvailability { get; init; } = "";
    public int DuplicateStoredFingerprintGroupCount { get; init; }
    public int DuplicateFinancialConditionsGroupCount { get; init; }
    public int AdjacentFinancialConditionDuplicatePairCount { get; init; }
    public int UncertainFinancialConditionAdjacencyCount { get; init; }
    public string DuplicateStoredFingerprintMeaning { get; init; } = "Repeated stored hash groups across the full history; non-adjacent repeats can be legitimate.";
    public string DuplicateFinancialConditionsMeaning { get; init; } = "Instrument histories with at least one adjacent repeated valid financial fingerprint.";
    public int MissingOptionalValueCount { get; init; }
    public int MissingRequiredValueCount { get; init; }
    public int InvalidValueCount { get; init; }
    public int InconsistentRawAndDecodedValueCount { get; init; }
    public IReadOnlyDictionary<string, FinancialConditionSnapshotAuditFieldPresence> FieldPresence { get; init; } =
        new Dictionary<string, FinancialConditionSnapshotAuditFieldPresence>();
    public IReadOnlyList<FinancialConditionSnapshotAuditInstrument> Instruments { get; init; } = [];
    public IReadOnlyList<FinancialConditionSnapshotAuditIssue> Issues { get; init; } = [];
}
