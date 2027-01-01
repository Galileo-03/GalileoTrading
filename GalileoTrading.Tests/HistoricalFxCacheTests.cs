using System.Globalization;
using System.Text;
using System.Text.Json;
using GalileoTrading.Models;
using GalileoTrading.Services;

namespace GalileoTrading.Tests;

public sealed class HistoricalFxCacheTests
{
    [Fact]
    public void GetRequiredRange_ReservesSevenDaysAndUsesWholeMinuteAvailability()
    {
        var from = new DateTimeOffset(2026, 12, 15, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2026, 12, 30, 23, 59, 59, TimeSpan.Zero);

        var range = HistoricalFxHistoryCache.GetRequiredRange(from, to);

        Assert.Equal(new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc), range.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc), range.ToUtcExclusive);
    }

    [Fact]
    public async Task LoadAsync_ReusesPersistedFxBarsAndEmptyCoverageOnSecondRun()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var simulationFrom = new DateTimeOffset(2025, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var simulationTo = simulationFrom.AddDays(1).AddTicks(-1);
        int firstRunRequests = 0;
        Func<DateTimeOffset, DateTimeOffset, CancellationToken, HistoricalM1LoadMetrics, Task<IReadOnlyList<CandleRow>>> fetch =
            (requestFrom, _, _, metrics) =>
            {
                firstRunRequests++;
                metrics.AddRequest(TimeSpan.FromMilliseconds(10));
                metrics.AddThrottle(TimeSpan.FromMilliseconds(250));
                return Task.FromResult<IReadOnlyList<CandleRow>>([CreateCandle(requestFrom.UtcDateTime)]);
            };

        var firstRun = await HistoricalFxHistoryCache.LoadAsync(database, 7, 42, "EURUSD",
            simulationFrom, simulationTo, fetch, null, CancellationToken.None);
        var secondRun = await HistoricalFxHistoryCache.LoadAsync(database, 7, 42, "EURUSD",
            simulationFrom, simulationTo,
            (_, _, _, _) => throw new InvalidOperationException("Cache hit must not fetch."), null,
            CancellationToken.None);

        Assert.Equal(firstRun.NetworkRequestCount, firstRunRequests);
        Assert.True(firstRun.NetworkRequestCount > 0);
        Assert.Equal(0, secondRun.NetworkRequestCount);
        Assert.Empty(secondRun.DownloadedIntervals);
        Assert.Equal(firstRun.Candles.Count, secondRun.Candles.Count);
        Assert.Equal(firstRun.Candles.Select(candle => candle.TimeUtc),
            secondRun.Candles.Select(candle => candle.TimeUtc));
        Assert.Equal(250 * firstRun.NetworkRequestCount, (int)firstRun.ThrottleElapsed.TotalMilliseconds);
    }

    [Fact]
    public async Task LoadFromCacheAsync_ReturnsStoredBarsAndUncoveredRangesWithoutFetchingOrWritingCoverage()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var simulationFrom = new DateTimeOffset(2025, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var simulationTo = simulationFrom.AddDays(1).AddTicks(-1);
        DateTime requiredStart = new(2025, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        CandleRow stored = CreateCandle(requiredStart.AddHours(12));
        await database.SaveCandlesAndCoverageAsync(7, 44, "EURUSD", [stored],
            requiredStart, requiredStart.AddDays(1));

        HistoricalFxCacheLoadResult result = await HistoricalFxHistoryCache.LoadFromCacheAsync(
            database, 7, 44, "EURUSD", simulationFrom, simulationTo, null, CancellationToken.None);

        Assert.Equal(0, result.NetworkRequestCount);
        Assert.Empty(result.DownloadedIntervals);
        Assert.Equal(7, result.UncoveredIntervals.Count);
        Assert.Equal(stored.TimeUtc, Assert.Single(result.Candles).TimeUtc);
        Assert.Equal(new CandleCoverageRange(requiredStart, requiredStart.AddDays(1)),
            Assert.Single(await database.LoadCandleCoverageAsync(7, 44, "M1",
                result.RequestedFromUtc, result.RequestedToUtcExclusive)));
    }

    [Fact]
    public async Task LoadAsync_OneUncoveredCandleDoesNotSuppressItsFullDayRequest()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var simulationFrom = new DateTimeOffset(2025, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var simulationTo = simulationFrom.AddDays(1).AddTicks(-1);
        DateTime requiredStart = new DateTime(2025, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        var existingCandle = CreateCandle(requiredStart.AddHours(12));
        await database.SaveCandlesAsync(7, 43, "EURUSD", [existingCandle]);
        for (int day = 1; day < 8; day++)
            await database.SaveCandlesAndCoverageAsync(7, 43, "EURUSD", [],
                requiredStart.AddDays(day), requiredStart.AddDays(day + 1));
        var requested = new List<(DateTimeOffset From, DateTimeOffset To)>();

        var result = await HistoricalFxHistoryCache.LoadAsync(database, 7, 43, "EURUSD",
            simulationFrom, simulationTo,
            CaptureEmptyFetch(requested), null, CancellationToken.None);

        AssertRequestedIntervals(requested, (requiredStart, requiredStart.AddDays(1)));
        Assert.Equal(1, result.NetworkRequestCount);
        Assert.Contains(result.Candles, candle => candle.TimeUtc == existingCandle.TimeUtc);
    }

    [Fact]
    public async Task LoadAsync_MultipleUncoveredCandlesStillRequestTheWholeDay()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var simulationFrom = new DateTimeOffset(2025, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var simulationTo = simulationFrom.AddDays(1).AddTicks(-1);
        DateTime requiredStart = new DateTime(2025, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        var existingCandles = new[]
        {
            CreateCandle(requiredStart.AddHours(5)),
            CreateCandle(requiredStart.AddHours(5).AddMinutes(1)),
            CreateCandle(requiredStart.AddHours(18))
        };
        await database.SaveCandlesAsync(7, 43, "EURUSD", existingCandles);
        for (int day = 1; day < 8; day++)
            await database.SaveCandlesAndCoverageAsync(7, 43, "EURUSD", [],
                requiredStart.AddDays(day), requiredStart.AddDays(day + 1));
        var requested = new List<(DateTimeOffset From, DateTimeOffset To)>();

        var result = await HistoricalFxHistoryCache.LoadAsync(database, 7, 43, "EURUSD",
            simulationFrom, simulationTo, CaptureEmptyFetch(requested), null, CancellationToken.None);

        AssertRequestedIntervals(requested, (requiredStart, requiredStart.AddDays(1)));
        Assert.Equal(1, result.NetworkRequestCount);
        Assert.Equal(existingCandles.Select(candle => candle.TimeUtc),
            result.Candles.Where(candle => candle.TimeUtc.Date == requiredStart.Date).Select(candle => candle.TimeUtc));
    }

    [Fact]
    public async Task LoadAsync_PartialExplicitCoverageRequestsOnlyUncoveredIntervals()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var simulationFrom = new DateTimeOffset(2025, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var simulationTo = simulationFrom.AddDays(1).AddTicks(-1);
        DateTime requiredStart = new DateTime(2025, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        await database.SaveCandlesAndCoverageAsync(7, 43, "EURUSD", [],
            requiredStart, requiredStart.AddDays(2));
        await database.SaveCandlesAndCoverageAsync(7, 43, "EURUSD", [],
            requiredStart.AddDays(3), requiredStart.AddDays(5));
        var requested = new List<(DateTimeOffset From, DateTimeOffset To)>();

        var result = await HistoricalFxHistoryCache.LoadAsync(database, 7, 43, "EURUSD",
            simulationFrom, simulationTo, CaptureEmptyFetch(requested), null, CancellationToken.None);

        AssertRequestedIntervals(requested,
            (requiredStart.AddDays(2), requiredStart.AddDays(3)),
            (requiredStart.AddDays(5), requiredStart.AddDays(6)),
            (requiredStart.AddDays(6), requiredStart.AddDays(7)),
            (requiredStart.AddDays(7), requiredStart.AddDays(8)));
        Assert.Equal(4, result.NetworkRequestCount);
    }

    [Fact]
    public async Task LoadAsync_CompleteExplicitCoverageMakesNoApiRequests()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var simulationFrom = new DateTimeOffset(2025, 1, 10, 0, 0, 0, TimeSpan.Zero);
        var simulationTo = simulationFrom.AddDays(1).AddTicks(-1);
        DateTime requiredStart = new DateTime(2025, 1, 3, 0, 0, 0, DateTimeKind.Utc);
        await database.SaveCandlesAndCoverageAsync(7, 43, "EURUSD", [],
            requiredStart, requiredStart.AddDays(8));

        var result = await HistoricalFxHistoryCache.LoadAsync(database, 7, 43, "EURUSD",
            simulationFrom, simulationTo,
            (_, _, _, _) => throw new InvalidOperationException("Complete coverage must not fetch."),
            null, CancellationToken.None);

        Assert.Empty(result.DownloadedIntervals);
        Assert.Equal(0, result.NetworkRequestCount);
    }

    [Fact]
    public async Task LoadAsync_HonorsCancellationBeforeDatabaseOrNetworkWork()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        int fetchCount = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HistoricalFxHistoryCache.LoadAsync(
            database, 7, 42, "EURUSD", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow,
            (_, _, _, _) =>
            {
                fetchCount++;
                return Task.FromResult<IReadOnlyList<CandleRow>>([]);
            }, null, cancellation.Token));

        Assert.Equal(0, fetchCount);
    }

    [Fact]
    public void XauUsdReferenceCsv_HasExpectedRecordedStatisticsAndConsistentPnlBreakdown()
    {
        string root = FindRepositoryRoot();
        string csvPath = Path.Combine(root, "Simulace", "backtest-XAUUSD-20261231-180527.csv");
        string jsonPath = Path.Combine(root, "Simulace", "backtest-XAUUSD-20261231-180527.json");
        string[] lines = File.ReadAllLines(csvPath, Encoding.UTF8);
        string[] headers = ParseCsvLine(lines[0]);
        var trades = lines.Skip(1).Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => headers.Zip(ParseCsvLine(line), (header, value) => (header, value))
                .ToDictionary(item => item.header, item => item.value, StringComparer.Ordinal))
            .ToArray();

        Assert.Equal(1159, trades.Length);
        Assert.Equal(835, trades.Count(trade => trade["ExitReason"] == "Stop Loss"));
        Assert.Equal(324, trades.Count(trade => trade["ExitReason"] == "TP"));
        Assert.Equal(547, trades.Count(trade => trade["EntryTimeUtc"] == trade["ExitTimeUtc"]));
        Assert.Equal(583, trades.Count(trade => trade["Side"] == "BUY"));
        Assert.Equal(576, trades.Count(trade => trade["Side"] == "SELL"));

        decimal grossPrice = 0m;
        decimal grossAfterSpread = 0m;
        decimal spread = 0m;
        decimal swap = 0m;
        decimal net = 0m;
        foreach (var trade in trades)
        {
            decimal volume = ParseDecimal(trade["Volume"]);
            decimal lots = ParseDecimal(trade["Lots"]);
            decimal lotSize = ParseDecimal(trade["LotSize"]);
            decimal contractSize = ParseDecimal(trade["ContractSizePerLot"]);
            decimal contractUnits = lots * contractSize;
            decimal entryMarketPrice = ParseDecimal(trade["EntryMarketPrice"]);
            decimal entryFx = ParseDecimal(trade["EntryQuoteToAccountCurrencyRate"]);
            decimal expectedBuyMargin = ParseDecimal(trade["ExpectedBuyMarginEur"]);
            decimal expectedSellMargin = ParseDecimal(trade["ExpectedSellMarginEur"]);
            var entryTime = DateTimeOffset.Parse(trade["EntryTimeUtc"], CultureInfo.InvariantCulture);
            var fxSourceTime = DateTimeOffset.Parse(trade["EntryFxSourceTimeUtc"], CultureInfo.InvariantCulture);
            var fxAvailableAt = DateTimeOffset.Parse(trade["EntryFxAvailableAtUtc"], CultureInfo.InvariantCulture);
            var exitTime = DateTimeOffset.Parse(trade["ExitTimeUtc"], CultureInfo.InvariantCulture);
            var exitFxSourceTime = DateTimeOffset.Parse(trade["ExitFxSourceTimeUtc"], CultureInfo.InvariantCulture);
            var exitFxAvailableAt = DateTimeOffset.Parse(trade["ExitFxAvailableAtUtc"], CultureInfo.InvariantCulture);
            decimal entryFxClose = ParseDecimal(trade["EntryFxSourceClose"]);
            decimal exitFxClose = ParseDecimal(trade["ExitFxSourceClose"]);
            decimal expectedEntryFx = bool.Parse(trade["EntryFxSourceIsInverse"]) ? 1m / entryFxClose : entryFxClose;
            decimal expectedExitFx = bool.Parse(trade["ExitFxSourceIsInverse"]) ? 1m / exitFxClose : exitFxClose;

            Assert.Equal(volume / lotSize, lots);
            Assert.InRange(Math.Abs(ParseDecimal(trade["PositionNotionalEur"]) - contractUnits * entryMarketPrice * entryFx), 0m, 0.000001m);
            Assert.Equal(Math.Max(expectedBuyMargin, expectedSellMargin), ParseDecimal(trade["MarginEur"]));
            Assert.Equal(volume, ParseDecimal(trade["ExpectedMarginVolume"]));
            Assert.True(fxAvailableAt > fxSourceTime);
            Assert.Equal(fxSourceTime.AddMinutes(1), fxAvailableAt);
            Assert.True(fxAvailableAt <= entryTime);
            Assert.Equal(expectedEntryFx, entryFx);
            Assert.True(exitFxAvailableAt > exitFxSourceTime);
            Assert.Equal(exitFxSourceTime.AddMinutes(1), exitFxAvailableAt);
            Assert.True(exitFxAvailableAt <= exitTime);
            Assert.Equal(expectedExitFx, ParseDecimal(trade["QuoteToAccountCurrencyRate"]));
            Assert.Equal("True", trade["FxRateUsedFromCompletedPriorCandle"]);
        }

        foreach (var trade in trades)
        {
            decimal pricePnl = ParseDecimal(trade["GrossPriceProfitEur"]);
            decimal gross = ParseDecimal(trade["GrossProfitEur"]);
            decimal spreadCost = ParseDecimal(trade["SpreadEur"]);
            decimal swapCost = ParseDecimal(trade["SwapEur"]);
            decimal profit = ParseDecimal(trade["ProfitEur"]);
            Assert.InRange(Math.Abs(pricePnl - spreadCost - gross), 0m, 0.000001m);
            Assert.InRange(Math.Abs(gross + swapCost - profit), 0m, 0.000001m);
            grossPrice += pricePnl;
            grossAfterSpread += gross;
            spread += spreadCost;
            swap += swapCost;
            net += profit;
        }

        Assert.InRange(Math.Abs(grossPrice - spread - grossAfterSpread), 0m, 0.00001m);
        Assert.InRange(Math.Abs(grossAfterSpread + swap - net), 0m, 0.00001m);
        Assert.InRange(net, -936.19m, -936.17m);
        Assert.InRange(spread, 1135.30m, 1135.32m);
        Assert.InRange(swap, -1.09m, -1.06m);

        using JsonDocument snapshot = JsonDocument.Parse(File.ReadAllText(jsonPath, Encoding.UTF8));
        Assert.Equal(1159, snapshot.RootElement.GetProperty("tradeExposures").GetArrayLength());
    }

    private static decimal ParseDecimal(string value) =>
        decimal.Parse(value, NumberStyles.Number, CultureInfo.InvariantCulture);

    private static Func<DateTimeOffset, DateTimeOffset, CancellationToken, HistoricalM1LoadMetrics,
        Task<IReadOnlyList<CandleRow>>> CaptureEmptyFetch(
        ICollection<(DateTimeOffset From, DateTimeOffset To)> requested) =>
        (from, to, _, metrics) =>
        {
            requested.Add((from, to));
            metrics.AddRequest(TimeSpan.Zero);
            return Task.FromResult<IReadOnlyList<CandleRow>>([]);
        };

    private static void AssertRequestedIntervals(
        IReadOnlyList<(DateTimeOffset From, DateTimeOffset To)> actual,
        params (DateTime StartUtc, DateTime EndUtcExclusive)[] expected)
    {
        Assert.Equal(expected.Select(interval => new DateTimeOffset(interval.StartUtc)),
            actual.Select(interval => interval.From));
        Assert.Equal(expected.Select(interval => new DateTimeOffset(interval.EndUtcExclusive)),
            actual.Select(interval => interval.To));
    }

    private static string[] ParseCsvLine(string line)
    {
        var values = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char character = line[i];
            if (character == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (character == ',' && !quoted)
            {
                values.Add(field.ToString());
                field.Clear();
            }
            else
            {
                field.Append(character);
            }
        }
        values.Add(field.ToString());
        return values.ToArray();
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GalileoTrading.sln")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException("Repository root containing GalileoTrading.sln could not be located.");
    }

    private static CandleRow CreateCandle(DateTime timeUtc) => new()
    {
        TimeUtc = DateTime.SpecifyKind(timeUtc, DateTimeKind.Utc),
        Open = 1.1m,
        High = 1.2m,
        Low = 1.0m,
        Close = 1.15m,
        TickVolume = 10
    };

    private sealed class TestDataDirectory : IAsyncDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "GalileoTrading.Tests", Guid.NewGuid().ToString("N"));
        private string ExecutableDirectory => Path.Combine(_root, "application");
        private string LocalAppDataDirectory => Path.Combine(_root, "local");

        public HistoryDatabase CreateDatabase() => new(new AppDataPathResolver(ExecutableDirectory, LocalAppDataDirectory));

        public ValueTask DisposeAsync()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
            return ValueTask.CompletedTask;
        }
    }
}
