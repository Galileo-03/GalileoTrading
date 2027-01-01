namespace GalileoTrading.Models;

public sealed record FinancialConditionSnapshotBatch
{
    public DateTimeOffset CapturedAtUtc { get; init; }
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
