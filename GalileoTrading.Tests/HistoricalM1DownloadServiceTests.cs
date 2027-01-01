using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class HistoricalM1DownloadServiceTests
{
    [Fact]
    public void SplitAtUtcDayBoundaries_ProducesContiguousHalfOpenUtcRequestsIncludingFinalDay()
    {
        DateTime from = Utc(2026, 12, 31, 23, 59);
        DateTime to = Utc(2027, 1, 2, 0, 1);

        IReadOnlyList<CandleCoverageRange> intervals = HistoricalM1DownloadService.SplitAtUtcDayBoundaries(from, to);

        Assert.Collection(intervals,
            interval => Assert.Equal(new CandleCoverageRange(from, Utc(2027, 1, 1, 0, 0)), interval),
            interval => Assert.Equal(new CandleCoverageRange(Utc(2027, 1, 1, 0, 0), Utc(2027, 1, 2, 0, 0)), interval),
            interval => Assert.Equal(new CandleCoverageRange(Utc(2027, 1, 2, 0, 0), to), interval));
        Assert.Equal(from, intervals[0].StartUtc);
        Assert.Equal(to, intervals[^1].EndUtcExclusive);
        Assert.All(intervals, interval => Assert.Equal(DateTimeKind.Utc, interval.StartUtc.Kind));
        Assert.All(intervals, interval => Assert.Equal(DateTimeKind.Utc, interval.EndUtcExclusive.Kind));
        for (int index = 1; index < intervals.Count; index++)
            Assert.Equal(intervals[index - 1].EndUtcExclusive, intervals[index].StartUtc);
    }

    [Fact]
    public async Task DownloadAndSaveAsync_PersistsSuccessfulEmptyDayBeforeLaterFailure()
    {
        await using var directory = new TestDataDirectory();
        HistoryDatabase database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 12, 31, 0, 0);
        DateTime to = from.AddDays(2);
        int requests = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() => HistoricalM1DownloadService.DownloadAndSaveAsync(
            database, 42, 7, "TEST", from, to,
            (requestFrom, requestTo, _) =>
            {
                requests++;
                if (requests == 1)
                {
                    Assert.Equal(from, requestFrom.UtcDateTime);
                    Assert.Equal(from.AddDays(1), requestTo.UtcDateTime);
                    return Task.FromResult<IReadOnlyList<CandleRow>>([]);
                }
                throw new InvalidOperationException("synthetic API failure");
            }, null, CancellationToken.None));

        Assert.Equal(2, requests);
        Assert.Equal(new CandleCoverageRange(from, from.AddDays(1)),
            Assert.Single(await database.LoadCandleCoverageAsync(42, 7, "M1", from, to)));
        Assert.Empty(await database.LoadCandlesAsync(42, 7, "M1", from, to.AddTicks(-1)));
    }

    [Fact]
    public async Task DownloadAndSaveAsync_CanceledRequestDoesNotPersistCoverage()
    {
        await using var directory = new TestDataDirectory();
        HistoryDatabase database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 12, 31, 0, 0);
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HistoricalM1DownloadService.DownloadAndSaveAsync(
            database, 42, 7, "TEST", from, from.AddDays(1),
            (_, _, _) =>
            {
                cancellation.Cancel();
                return Task.FromCanceled<IReadOnlyList<CandleRow>>(cancellation.Token);
            }, null, cancellation.Token));

        Assert.Empty(await database.LoadCandleCoverageAsync(42, 7, "M1", from, from.AddDays(1)));
        Assert.Empty(await database.LoadCandlesAsync(42, 7, "M1", from, from.AddDays(1).AddTicks(-1)));
    }

    [Fact]
    public async Task DownloadAndSaveAsync_CancellationAfterCompletedDayPreservesThatDaysDataAndCoverage()
    {
        await using var directory = new TestDataDirectory();
        HistoryDatabase database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = Utc(2026, 12, 31, 0, 0);
        using var cancellation = new CancellationTokenSource();
        int requests = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HistoricalM1DownloadService.DownloadAndSaveAsync(
            database, 42, 7, "TEST", from, from.AddDays(2),
            (_, _, token) =>
            {
                requests++;
                if (requests == 1)
                    return Task.FromResult<IReadOnlyList<CandleRow>>([CreateCandle(from)]);
                cancellation.Cancel();
                return Task.FromCanceled<IReadOnlyList<CandleRow>>(token);
            }, null, cancellation.Token));

        Assert.Equal(2, requests);
        Assert.Equal(new CandleCoverageRange(from, from.AddDays(1)),
            Assert.Single(await database.LoadCandleCoverageAsync(42, 7, "M1", from, from.AddDays(2))));
        Assert.Equal(from, Assert.Single(await database.LoadCandlesAsync(42, 7, "M1", from,
            from.AddDays(2).AddTicks(-1))).TimeUtc);
    }

    [Fact]
    public void DeduplicateAndCheck_IdenticalApiBarsDeduplicateButConflictingBarsFail()
    {
        DateTime time = Utc(2026, 12, 31, 12, 0);
        CandleRow candle = CreateCandle(time);

        Assert.Single(HistoricalM1DownloadService.DeduplicateAndCheck([candle, candle]));
        CandleRow conflict = new()
        {
            TimeUtc = time,
            Open = candle.Open,
            High = candle.High,
            Low = candle.Low,
            Close = 1.16m,
            TickVolume = candle.TickVolume
        };
        Assert.Throws<InvalidOperationException>(() =>
            HistoricalM1DownloadService.DeduplicateAndCheck([candle, conflict]));
    }

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static CandleRow CreateCandle(DateTime timeUtc) => new()
    {
        TimeUtc = timeUtc,
        Open = 1.1m,
        High = 1.2m,
        Low = 1m,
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
}
