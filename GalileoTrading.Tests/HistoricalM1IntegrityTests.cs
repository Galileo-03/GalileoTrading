using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class HistoricalM1IntegrityTests
{
    [Fact]
    public void Check_AllExpectedTradingMinutesWithBarsIsComplete()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        var candles = Enumerable.Range(0, 3).Select(offset => CreateCandle(from.AddMinutes(offset))).ToArray();

        var result = Check(from, from.AddMinutes(3), candles, [], Calendar(from, from.AddMinutes(3),
            "UTC", (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3))));

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(3, result.ExpectedTradingMinuteCount);
        Assert.Equal(3, result.LoadedCandleCount);
    }

    [Fact]
    public void Check_MissingMinuteInsideOpenSessionReturnsExactUncoveredInterval()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        var candles = new[] { CreateCandle(from), CreateCandle(from.AddMinutes(2)) };

        var result = Check(from, from.AddMinutes(3), candles, [], Calendar(from, from.AddMinutes(3),
            "UTC", (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3))));

        Assert.Equal(M1HistoryCompletenessStatus.Incomplete, result.Status);
        Assert.Equal(1, result.MissingUncoveredMinuteCount);
        Assert.Equal(new HistoricalM1IntervalSnapshot(from.AddMinutes(1), from.AddMinutes(2)),
            Assert.Single(result.MissingIntervals));
    }

    [Fact]
    public void Check_RegularBreakDoesNotCountAsMissingTradingData()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddHours(3);
        var candles = Enumerable.Range(0, 120)
            .Select(index => CreateCandle(index < 60 ? from.AddMinutes(index) : from.AddHours(2).AddMinutes(index - 60)))
            .ToArray();
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10)),
            (Second(DayOfWeek.Monday, 11), Second(DayOfWeek.Monday, 12)));

        var result = Check(from, to, candles, [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(120, result.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_WeekendIsClosedAndNotReportedAsMissing()
    {
        DateTime from = Utc(2026, 1, 9, 23, 59);
        DateTime to = from.AddMinutes(3);
        var calendar = Calendar(from, to, "UTC", (SecondsPerDay, 6 * SecondsPerDay));

        var result = Check(from, to, [CreateCandle(from)], [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(1, result.ExpectedTradingMinuteCount);
        Assert.Empty(result.MissingIntervals);
    }

    [Fact]
    public void Check_MarketOpeningFiveSecondsAfterMinuteStartCountsOverlappingMinute()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(1);
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9) + 5, Second(DayOfWeek.Monday, 9, 1)));

        var result = Check(from, to, [CreateCandle(from)], [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(1, result.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_MarketClosingFiveSecondsBeforeMinuteEndCountsOverlappingMinute()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(1);
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 1) - 5));

        var result = Check(from, to, [CreateCandle(from)], [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(1, result.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_OverlappingMinutesAcrossMidnightAndEndOfWeekAreExpected()
    {
        DateTime from = Utc(2026, 1, 10, 23, 59);
        DateTime to = from.AddMinutes(2);
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Saturday, 23, 59) + 55, SecondsPerWeek), (0, 5));
        var candles = new[] { CreateCandle(from), CreateCandle(from.AddMinutes(1)) };

        var result = Check(from, to, candles, [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(2, result.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_DstForwardAndBackwardTransitionsRespectActualUtcOverlap()
    {
        DateTime springFrom = Utc(2026, 3, 8, 6, 59);
        DateTime springTo = springFrom.AddMinutes(2);
        var springCalendar = Calendar(springFrom, springTo, "Eastern Standard Time",
            (Second(DayOfWeek.Sunday, 1, 59) + 55, Second(DayOfWeek.Sunday, 2) + 5));
        var spring = Check(springFrom, springTo, [CreateCandle(springFrom)], [], springCalendar);

        DateTime fallFrom = Utc(2026, 11, 1, 5, 59);
        DateTime fallTo = fallFrom.AddMinutes(2);
        var fallCalendar = Calendar(fallFrom, fallTo, "Eastern Standard Time",
            (Second(DayOfWeek.Sunday, 1) + 5, Second(DayOfWeek.Sunday, 1) + 10));
        var fall = Check(fallFrom, fallTo, [CreateCandle(fallFrom.AddMinutes(1))], [], fallCalendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, spring.Status);
        Assert.Equal(1, spring.ExpectedTradingMinuteCount);
        Assert.Equal(M1HistoryCompletenessStatus.Complete, fall.Status);
        Assert.Equal(1, fall.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_InstrumentsInDifferentTimezonesUseTheirOwnLocalSession()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(1);
        var utcCalendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10)));
        var easternCalendar = Calendar(from, to, "Eastern Standard Time",
            (Second(DayOfWeek.Monday, 4), Second(DayOfWeek.Monday, 5)));

        var utcResult = Check(from, to, [CreateCandle(from)], [], utcCalendar);
        var easternResult = Check(from, to, [CreateCandle(from)], [], easternCalendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, utcResult.Status);
        Assert.Equal(M1HistoryCompletenessStatus.Complete, easternResult.Status);
        Assert.Equal(1, utcResult.ExpectedTradingMinuteCount);
        Assert.Equal(1, easternResult.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_HolidayClosureIsExcludedFromExpectedMinutes()
    {
        DateTime from = Utc(2026, 12, 25, 9, 0);
        DateTime to = from.AddMinutes(2);
        var calendar = Calendar(from, to, "UTC", (0, 7 * SecondsPerDay)) with
        {
            Periods =
            [
                CalendarPeriod(from, to, "UTC", [(0, 7 * SecondsPerDay)],
                [new TradingHolidaySnapshot(EpochDays(2026, 12, 25), false, "UTC", 0, (int)SecondsPerDay)])
            ]
        };

        var result = Check(from, to, [], [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(0, result.ExpectedTradingMinuteCount);
        Assert.Empty(result.MissingIntervals);
    }

    [Fact]
    public void Check_UsesCalendarPeriodValidAtEachUtcMinuteWhenHoursChange()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime change = from.AddMinutes(2);
        DateTime to = from.AddMinutes(5);
        var calendar = new TradingCalendarSnapshot
        {
            Source = "fixed schedule fixture",
            Periods =
            [
                CalendarPeriod(from, change, "UTC",
                    [(Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 2))]),
                CalendarPeriod(change, to, "UTC",
                    [(Second(DayOfWeek.Monday, 9, 2), Second(DayOfWeek.Monday, 9, 4))])
            ]
        };
        var candles = Enumerable.Range(0, 4).Select(offset => CreateCandle(from.AddMinutes(offset))).ToArray();

        var result = Check(from, to, candles, [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(4, result.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_DifferentInstrumentCalendarsDoNotShareTradingHours()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddHours(3);
        var morning = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10)));
        var afternoon = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 11), Second(DayOfWeek.Monday, 12)));
        var morningCandles = Enumerable.Range(0, 60).Select(offset => CreateCandle(from.AddMinutes(offset))).ToArray();
        var afternoonCandles = Enumerable.Range(0, 60)
            .Select(offset => CreateCandle(from.AddHours(2).AddMinutes(offset))).ToArray();

        var morningResult = Check(from, to, morningCandles, [], morning);
        var afternoonResult = Check(from, to, afternoonCandles, [], afternoon);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, morningResult.Status);
        Assert.Equal(M1HistoryCompletenessStatus.Complete, afternoonResult.Status);
        Assert.Equal(60, morningResult.ExpectedTradingMinuteCount);
        Assert.Equal(60, afternoonResult.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_ConvertsUtcMinutesThroughTimezoneAcrossDstBoundary()
    {
        DateTime from = Utc(2026, 3, 8, 6, 0);
        DateTime to = from.AddHours(2);
        var candles = Enumerable.Range(0, 120).Select(offset => CreateCandle(from.AddMinutes(offset))).ToArray();
        var calendar = Calendar(from, to, "Eastern Standard Time",
            (Second(DayOfWeek.Sunday, 0), Second(DayOfWeek.Sunday, 4)));

        var result = Check(from, to, candles, [], calendar);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Status);
        Assert.Equal(120, result.ExpectedTradingMinuteCount);
    }

    [Fact]
    public void Check_UnknownOrHistoricallyUnboundedCalendarIsUnverifiable()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(3);
        var currentSnapshotOnly = new TradingCalendarSnapshot
        {
            CapturedAtUtc = to.AddDays(1),
            Source = "cTrader current symbol snapshot",
            Periods = [new TradingCalendarPeriodSnapshot
            {
                ScheduleTimeZone = "UTC",
                WeeklyIntervals = [new TradingSessionIntervalSnapshot(
                    Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3))]
            }]
        };

        var withoutCalendar = Check(from, to, [], [], null);
        var withoutHistoricalValidity = Check(from, to, [], [], currentSnapshotOnly);

        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, withoutCalendar.Status);
        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, withoutHistoricalValidity.Status);
        Assert.Empty(withoutHistoricalValidity.MissingIntervals);
        Assert.Contains("historické datum účinnosti", withoutHistoricalValidity.Diagnostic);
    }

    [Fact]
    public void Check_RejectsCalendarFromAnotherSymbol()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(1);
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10))) with { SymbolId = 99 };

        var result = Check(from, to, [CreateCandle(from)], [], calendar, expectedSymbolId: 41);

        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, result.Status);
        Assert.Contains("nikoli požadovanému symbolu 41", result.Diagnostic);
    }

    [Fact]
    public void Check_CalendarGapOrUnknownTimezoneIsUnverifiable()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(3);
        var partial = Calendar(from, from.AddMinutes(2), "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3)));
        var unknownZone = Calendar(from, to, "Not/A_Time_Zone",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3)));

        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, Check(from, to, [], [], partial).Status);
        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, Check(from, to, [], [], unknownZone).Status);
    }

    [Fact]
    public void Check_SuccessfulCoverageWithoutBarIsNotTreatedAsCompleteOrMissing()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(1);
        var coverage = new[] { new CandleCoverageRange(from, to) };

        var result = Check(from, to, [], coverage,
            Calendar(from, to, "UTC", (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10))));

        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, result.Status);
        Assert.Equal(1, result.CoveredMinuteWithoutCandleCount);
        Assert.Empty(result.MissingIntervals);
    }

    [Fact]
    public async Task CheckAndRepairAsync_FetchesOnlyExactMissingMinuteAndPreservesStoredCandles()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(3);
        CandleRow[] existing = [CreateCandle(from), CreateCandle(from.AddMinutes(2))];
        await database.SaveCandlesAsync(7, 42, "TEST", existing);
        CandleRow[] persistedBefore = (await database.LoadCandlesAsync(7, 42, "M1", from, to.AddTicks(-1))).ToArray();
        var requested = new List<(DateTimeOffset From, DateTimeOffset To)>();
        var service = new HistoricalM1IntegrityService();

        var result = await service.CheckAndRepairAsync(database, 7, 42, "TEST", from, to,
            Calendar(from, to, "UTC", (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3))) with { SymbolId = 42 },
            (requestFrom, requestTo, _) =>
            {
                requested.Add((requestFrom, requestTo));
                return Task.FromResult<IReadOnlyList<CandleRow>>([CreateCandle(from.AddMinutes(1))]);
            }, CancellationToken.None);

        Assert.Equal(M1HistoryCompletenessStatus.Complete, result.Verification.Status);
        var requestedInterval = Assert.Single(requested);
        Assert.Equal(new DateTimeOffset(from.AddMinutes(1)), requestedInterval.From);
        Assert.Equal(new DateTimeOffset(from.AddMinutes(2)), requestedInterval.To);
        Assert.Equal(3, result.Candles.Count);
        Assert.Contains(result.Candles, candle => candle.TimeUtc == existing[0].TimeUtc);
        Assert.Contains(result.Candles, candle => candle.TimeUtc == existing[1].TimeUtc);
        CandleRow[] persistedAfter = (await database.LoadCandlesAsync(7, 42, "M1", from, to.AddTicks(-1))).ToArray();
        foreach (CandleRow before in persistedBefore)
        {
            CandleRow after = Assert.Single(persistedAfter, candle => candle.TimeUtc == before.TimeUtc);
            Assert.Equal(before.Open, after.Open);
            Assert.Equal(before.High, after.High);
            Assert.Equal(before.Low, after.Low);
            Assert.Equal(before.Close, after.Close);
            Assert.Equal(before.TickVolume, after.TickVolume);
        }

        var secondRun = await service.CheckAndRepairAsync(database, 7, 42, "TEST", from, to,
            Calendar(from, to, "UTC", (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 3))) with { SymbolId = 42 },
            (_, _, _) => throw new InvalidOperationException("Complete history must not be fetched again."),
            CancellationToken.None);
        Assert.Equal(M1HistoryCompletenessStatus.Complete, secondRun.Verification.Status);
    }

    [Fact]
    public async Task CheckAndRepairAsync_EmptySuccessfulResponseIsUnverifiableAndIsNotRepeated()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(2);
        int fetchCount = 0;
        var service = new HistoricalM1IntegrityService();
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 9, 2))) with { SymbolId = 43 };

        var firstRun = await service.CheckAndRepairAsync(database, 7, 43, "TEST", from, to, calendar,
            (requestFrom, requestTo, _) =>
            {
                fetchCount++;
                Assert.Equal(new DateTimeOffset(from), requestFrom);
                Assert.Equal(new DateTimeOffset(to), requestTo);
                return Task.FromResult<IReadOnlyList<CandleRow>>([]);
            }, CancellationToken.None);
        var secondRun = await service.CheckAndRepairAsync(database, 7, 43, "TEST", from, to, calendar,
            (_, _, _) => throw new InvalidOperationException("Successful empty coverage must not be requested repeatedly."),
            CancellationToken.None);

        Assert.Equal(1, fetchCount);
        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, firstRun.Verification.Status);
        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, secondRun.Verification.Status);
        Assert.Equal(2, secondRun.Verification.CoveredMinuteWithoutCandleCount);
        Assert.Empty(secondRun.Verification.MissingIntervals);
    }

    [Fact]
    public async Task CheckAndRepairAsync_EmptyDatabaseWithUnverifiedCalendarDoesNotFetchFullRange()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddDays(1);
        var calendar = new TradingCalendarSnapshot
        {
            SymbolId = 45,
            CapturedAtUtc = to.AddDays(1),
            Source = "cTrader current symbol snapshot",
            Periods = [new TradingCalendarPeriodSnapshot
            {
                ScheduleTimeZone = "UTC",
                WeeklyIntervals = [new TradingSessionIntervalSnapshot(
                    Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10))]
            }]
        };

        var result = await new HistoricalM1IntegrityService().CheckAndRepairAsync(database, 7, 45, "EMPTY",
            from, to, calendar,
            (_, _, _) => throw new InvalidOperationException("An unverifiable calendar must not trigger a broad fetch."),
            CancellationToken.None);

        Assert.Empty(result.Candles);
        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, result.Verification.Status);
        Assert.Contains("historické datum účinnosti", result.Verification.Diagnostic);
    }

    [Fact]
    public async Task CheckAndRepairAsync_FailedApiRequestDoesNotPersistCoverage()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 1, 5, 9, 0);
        DateTime to = from.AddMinutes(1);
        var calendar = Calendar(from, to, "UTC",
            (Second(DayOfWeek.Monday, 9), Second(DayOfWeek.Monday, 10))) with { SymbolId = 44 };
        var service = new HistoricalM1IntegrityService();

        await Assert.ThrowsAsync<IOException>(() => service.CheckAndRepairAsync(database, 7, 44, "TEST", from, to,
            calendar,
            (_, _, _) => throw new IOException("offline"), CancellationToken.None));

        Assert.Empty(await database.LoadCandleCoverageAsync(7, 44, "M1", from, to));
    }

    [Fact]
    public async Task CheckAndRepairAsync_PreservesSuccessfulUtcDayWhenFollowingDayRequestFails()
    {
        await using var directory = new TestDataDirectory();
        HistoryDatabase database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 1, 5, 23, 59);
        DateTime midnight = Utc(2026, 1, 6, 0, 0);
        DateTime to = midnight.AddMinutes(1);
        uint mondayStart = Second(DayOfWeek.Monday, 23, 59);
        var calendar = Calendar(from, to, "UTC", (mondayStart, mondayStart + 120)) with { SymbolId = 46 };
        int requestCount = 0;

        await Assert.ThrowsAsync<IOException>(() => new HistoricalM1IntegrityService().CheckAndRepairAsync(
            database, 7, 46, "TEST", from, to, calendar,
            (requestFrom, requestTo, _) =>
            {
                requestCount++;
                if (requestCount == 1)
                {
                    Assert.Equal(new DateTimeOffset(from), requestFrom);
                    Assert.Equal(new DateTimeOffset(midnight), requestTo);
                    return Task.FromResult<IReadOnlyList<CandleRow>>([CreateCandle(from)]);
                }
                Assert.Equal(new DateTimeOffset(midnight), requestFrom);
                Assert.Equal(new DateTimeOffset(to), requestTo);
                throw new IOException("second UTC day unavailable");
            }, CancellationToken.None));

        Assert.Equal(2, requestCount);
        Assert.Equal(new CandleCoverageRange(from, midnight),
            Assert.Single(await database.LoadCandleCoverageAsync(7, 46, "M1", from, to)));
        Assert.Equal(from, Assert.Single(await database.LoadCandlesAsync(7, 46, "M1", from, to.AddTicks(-1))).TimeUtc);
    }

    [Fact]
    public void Check_RequiresMinuteAlignedUtcBoundaries()
    {
        DateTime from = Utc(2026, 1, 5, 9, 0).AddSeconds(1);

        Assert.Throws<ArgumentOutOfRangeException>(() => Check(from, from.AddMinutes(1), [], [], null));
    }

    private static HistoricalM1VerificationSnapshot Check(
        DateTime from,
        DateTime to,
        IEnumerable<CandleRow> candles,
        IEnumerable<CandleCoverageRange> coverage,
        TradingCalendarSnapshot? calendar,
        long? expectedSymbolId = null) =>
        HistoricalM1IntegrityService.Check(from, to, candles, coverage, calendar,
            expectedSymbolId: expectedSymbolId);

    private static TradingCalendarSnapshot Calendar(
        DateTime from,
        DateTime to,
        string timeZone,
        params (uint Start, uint End)[] intervals) =>
        new()
        {
            Source = "fixed test calendar",
            Periods = [CalendarPeriod(from, to, timeZone, intervals)]
        };

    private static TradingCalendarPeriodSnapshot CalendarPeriod(
        DateTime from,
        DateTime to,
        string timeZone,
        IReadOnlyList<(uint Start, uint End)> intervals,
        IReadOnlyList<TradingHolidaySnapshot>? holidays = null) =>
        new()
        {
            EffectiveFromUtc = from,
            EffectiveToUtcExclusive = to,
            ScheduleTimeZone = timeZone,
            WeeklyIntervals = intervals.Select(interval =>
                new TradingSessionIntervalSnapshot(interval.Start, interval.End)).ToArray(),
            Holidays = holidays ?? []
        };

    private static uint Second(DayOfWeek day, int hour, int minute = 0) =>
        (uint)day * SecondsPerDay + (uint)(hour * 60 + minute) * 60;

    private static long EpochDays(int year, int month, int day) =>
        (long)(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalDays;

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static CandleRow CreateCandle(DateTime timeUtc) => new()
    {
        TimeUtc = timeUtc,
        Open = 1.1m,
        High = 1.2m,
        Low = 1.0m,
        Close = 1.15m,
        TickVolume = 10
    };

    private sealed class TestDataDirectory : IAsyncDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "GalileoTrading.Tests", Guid.NewGuid().ToString("N"));

        public HistoryDatabase CreateDatabase() => new(new AppDataPathResolver(
            Path.Combine(_root, "application"), Path.Combine(_root, "local")));

        public ValueTask DisposeAsync()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
            return ValueTask.CompletedTask;
        }
    }

    private const uint SecondsPerDay = 24 * 60 * 60;
    private const uint SecondsPerWeek = 7 * SecondsPerDay;
}
