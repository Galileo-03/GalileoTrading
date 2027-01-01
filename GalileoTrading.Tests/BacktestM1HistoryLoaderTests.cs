using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class BacktestM1HistoryLoaderTests
{
    [Fact]
    public async Task LoadFromSqliteAsync_LoadsOnlySelectedUtcRangeOnceAndDoesNotPromoteUnverifiableHistory()
    {
        await using var directory = new TestDataDirectory();
        HistoryDatabase database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime fromUtc = new(2027, 1, 5, 12, 0, 0, DateTimeKind.Utc);
        DateTime toUtcExclusive = fromUtc.AddMinutes(3);
        CandleRow[] storedCandles =
        [
            Candle(fromUtc.AddMinutes(-1)),
            Candle(fromUtc),
            Candle(fromUtc.AddMinutes(1)),
            Candle(fromUtc.AddMinutes(2)),
            Candle(toUtcExclusive)
        ];
        await database.SaveCandlesAsync(9, 8, "TEST", storedCandles);

        BacktestM1HistoryLoadResult result = await new BacktestM1HistoryLoader().LoadFromSqliteAsync(
            database, 9, 8, fromUtc, toUtcExclusive, calendar: null, CancellationToken.None);

        Assert.Equal(1, result.SqliteCandleReadCount);
        Assert.Equal(0, result.HistoricalApiRequestCount);
        Assert.Equal(
            [fromUtc, fromUtc.AddMinutes(1), fromUtc.AddMinutes(2)],
            result.Candles.Select(candle => candle.TimeUtc));
        Assert.Equal(M1HistoryCompletenessStatus.Unverifiable, result.Verification.Status);
        Assert.Equal(fromUtc, result.Verification.FromUtc);
        Assert.Equal(toUtcExclusive, result.Verification.ToUtcExclusive);
        Assert.Equal(3, result.Verification.LoadedCandleCount);
        Assert.Empty(await database.LoadCandleCoverageAsync(9, 8, "M1", fromUtc, toUtcExclusive));
    }

    private static CandleRow Candle(DateTime timeUtc) => new()
    {
        TimeUtc = timeUtc,
        Open = 100m,
        High = 101m,
        Low = 99m,
        Close = 100m,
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
