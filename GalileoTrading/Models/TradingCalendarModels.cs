namespace GalileoTrading.Models;

public sealed record TradingSessionIntervalSnapshot(uint StartSecond, uint EndSecond);

public sealed record TradingHolidaySnapshot(
    long? HolidayDateEpochDays,
    bool? IsRecurring,
    string? ScheduleTimeZone,
    int? StartSecond,
    int? EndSecond,
    string Name = "");

public sealed record TradingCalendarPeriodSnapshot
{
    public DateTime? EffectiveFromUtc { get; init; }
    public DateTime? EffectiveToUtcExclusive { get; init; }
    public string? ScheduleTimeZone { get; init; }
    public IReadOnlyList<TradingSessionIntervalSnapshot> WeeklyIntervals { get; init; } = [];
    public IReadOnlyList<TradingHolidaySnapshot> Holidays { get; init; } = [];
}

public sealed record TradingCalendarSnapshot
{
    public long? SymbolId { get; init; }
    public DateTime CapturedAtUtc { get; init; }
    public string Source { get; init; } = "";
    public IReadOnlyList<TradingCalendarPeriodSnapshot> Periods { get; init; } = [];
}

public enum M1HistoryCompletenessStatus
{
    Complete,
    Incomplete,
    Unverifiable
}

public sealed record HistoricalM1IntervalSnapshot(DateTime FromUtc, DateTime ToUtcExclusive);

public sealed record HistoricalM1VerificationSnapshot
{
    public M1HistoryCompletenessStatus Status { get; init; }
    public string Diagnostic { get; init; } = "";
    public DateTime FromUtc { get; init; }
    public DateTime ToUtcExclusive { get; init; }
    public int LoadedCandleCount { get; init; }
    public DateTime? FirstCandleUtc { get; init; }
    public DateTime? LastCandleUtc { get; init; }
    public int ExpectedTradingMinuteCount { get; init; }
    public int MissingUncoveredMinuteCount { get; init; }
    public int CoveredMinuteWithoutCandleCount { get; init; }
    public string CalendarSource { get; init; } = "";
    public IReadOnlyList<HistoricalM1IntervalSnapshot> MissingIntervals { get; init; } = [];

    public string StatusText => Status.ToString();
}
