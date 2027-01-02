using System.Diagnostics;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class HistoricalM1LoadMetrics
{
    public int RequestCount { get; private set; }
    public int DuplicateCandleCount { get; private set; }
    public TimeSpan RequestElapsed { get; private set; }
    public TimeSpan ThrottleElapsed { get; private set; }

    public void AddRequest(TimeSpan elapsed)
    {
        RequestCount++;
        RequestElapsed += elapsed;
    }

    public void AddThrottle(TimeSpan elapsed) => ThrottleElapsed += elapsed;

    public void AddDuplicateCandles(int count)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count));
        DuplicateCandleCount += count;
    }
}

public sealed record HistoricalFxCacheLoadResult(
    IReadOnlyList<CandleRow> Candles,
    DateTime RequestedFromUtc,
    DateTime RequestedToUtcExclusive,
    int CachedCandleCount,
    int DownloadedCandleCount,
    int NetworkRequestCount,
    TimeSpan CacheReadElapsed,
    TimeSpan DownloadElapsed,
    TimeSpan CacheWriteElapsed,
    TimeSpan ApiRequestElapsed,
    TimeSpan ThrottleElapsed,
    IReadOnlyList<CandleCoverageRange> DownloadedIntervals,
    IReadOnlyList<CandleCoverageRange> UncoveredIntervals);

public static class HistoricalFxHistoryCache
{
    private static readonly TimeSpan MaximumApiRequestDuration = TimeSpan.FromDays(1);
    private static readonly TimeSpan FxRateReserve = TimeSpan.FromDays(7);

    public static (DateTime FromUtc, DateTime ToUtcExclusive) GetRequiredRange(
        DateTimeOffset simulationFromInclusive, DateTimeOffset simulationToInclusive)
    {
        if (simulationToInclusive < simulationFromInclusive)
            throw new ArgumentOutOfRangeException(nameof(simulationToInclusive), "Konec simulace nesmí být před začátkem.");

        DateTime simulationFrom = FloorToMinute(simulationFromInclusive.UtcDateTime);
        DateTime simulationLastMinute = FloorToMinute(simulationToInclusive.UtcDateTime);
        return (simulationFrom.Subtract(FxRateReserve), simulationLastMinute.AddMinutes(1));
    }

    public static async Task<HistoricalFxCacheLoadResult> LoadAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        string symbolName,
        DateTimeOffset simulationFromInclusive,
        DateTimeOffset simulationToInclusive,
        Func<DateTimeOffset, DateTimeOffset, CancellationToken, HistoricalM1LoadMetrics, Task<IReadOnlyList<CandleRow>>> fetchMissingAsync,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(fetchMissingAsync);
        return await LoadCoreAsync(database, accountId, symbolId, symbolName, simulationFromInclusive,
            simulationToInclusive, fetchMissingAsync, progress, cancellationToken);
    }

    public static Task<HistoricalFxCacheLoadResult> LoadFromCacheAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        string symbolName,
        DateTimeOffset simulationFromInclusive,
        DateTimeOffset simulationToInclusive,
        Action<string>? progress,
        CancellationToken cancellationToken) =>
        LoadCoreAsync(database, accountId, symbolId, symbolName, simulationFromInclusive,
            simulationToInclusive, null, progress, cancellationToken);

    private static async Task<HistoricalFxCacheLoadResult> LoadCoreAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        string symbolName,
        DateTimeOffset simulationFromInclusive,
        DateTimeOffset simulationToInclusive,
        Func<DateTimeOffset, DateTimeOffset, CancellationToken, HistoricalM1LoadMetrics, Task<IReadOnlyList<CandleRow>>>? fetchMissingAsync,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var (fromUtc, toUtcExclusive) = GetRequiredRange(simulationFromInclusive, simulationToInclusive);
        cancellationToken.ThrowIfCancellationRequested();

        var cacheTimer = Stopwatch.StartNew();
        Task<IReadOnlyList<CandleRow>> candleTask = database.LoadCandlesAsync(accountId, symbolId, "M1",
            fromUtc, toUtcExclusive.AddTicks(-1));
        Task<IReadOnlyList<CandleCoverageRange>> coverageTask = database.LoadCandleCoverageAsync(accountId,
            symbolId, "M1", fromUtc, toUtcExclusive);
        await Task.WhenAll(candleTask, coverageTask);
        cancellationToken.ThrowIfCancellationRequested();
        var cachedCandles = await candleTask;
        var savedCoverage = await coverageTask;
        cacheTimer.Stop();

        var coveredIntervals = new List<CandleCoverageRange>(savedCoverage);
        var missingIntervals = SubtractCoverage(fromUtc, toUtcExclusive, coveredIntervals)
            .SelectMany(SplitAtUtcDayBoundaries)
            .ToArray();
        progress?.Invoke($"FX {symbolName}: požadovaný rozsah [{fromUtc:O}, {toUtcExclusive:O}) UTC; " +
            $"cache {cachedCandles.Count:N0} svíček; chybí {missingIntervals.Length:N0} coverage intervalů; " +
            "dokončené API požadavky 0.");
        var combinedCandles = new List<CandleRow>(cachedCandles);
        var downloadedIntervals = new List<CandleCoverageRange>(missingIntervals.Length);
        var networkMetrics = new HistoricalM1LoadMetrics();
        TimeSpan downloadElapsed = TimeSpan.Zero;
        TimeSpan cacheWriteElapsed = TimeSpan.Zero;
        int downloadedCandleCount = 0;
        for (int index = 0; fetchMissingAsync is not null && index < missingIntervals.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CandleCoverageRange interval = missingIntervals[index];
            progress?.Invoke($"FX {symbolName}: cache {cachedCandles.Count:N0} svíček; chybí interval {index + 1:N0}/{missingIntervals.Length:N0} " +
                $"({interval.StartUtc:yyyy-MM-dd HH:mm} až {interval.EndUtcExclusive:yyyy-MM-dd HH:mm} UTC); " +
                $"dokončené API požadavky {networkMetrics.RequestCount:N0}. Stahuji...");
            DateTimeOffset requestFrom = new(interval.StartUtc);
            DateTimeOffset requestToExclusive = new(interval.EndUtcExclusive);
            var fetchTimer = Stopwatch.StartNew();
            IReadOnlyList<CandleRow> fetched = await fetchMissingAsync(requestFrom, requestToExclusive,
                cancellationToken, networkMetrics);
            fetchTimer.Stop();
            downloadElapsed += fetchTimer.Elapsed;
            cancellationToken.ThrowIfCancellationRequested();

            var saveTimer = Stopwatch.StartNew();
            await database.SaveCandlesAndCoverageAsync(accountId, symbolId, symbolName, fetched,
                interval.StartUtc, interval.EndUtcExclusive);
            saveTimer.Stop();
            cacheWriteElapsed += saveTimer.Elapsed;
            cancellationToken.ThrowIfCancellationRequested();
            combinedCandles.AddRange(fetched);
            downloadedCandleCount += fetched.Count;
            downloadedIntervals.Add(interval);
        }
        var deduplicated = DeduplicateAndCheck(combinedCandles);
        var result = new HistoricalFxCacheLoadResult(Array.AsReadOnly(deduplicated), fromUtc, toUtcExclusive,
            cachedCandles.Count, downloadedCandleCount, networkMetrics.RequestCount, cacheTimer.Elapsed,
            downloadElapsed, cacheWriteElapsed, networkMetrics.RequestElapsed, networkMetrics.ThrottleElapsed,
            Array.AsReadOnly(downloadedIntervals.ToArray()),
            Array.AsReadOnly((fetchMissingAsync is null ? missingIntervals : []).ToArray()));
        progress?.Invoke($"FX {symbolName}: příprava dokončena; {result.Candles.Count:N0} svíček, " +
            $"nově staženo {result.DownloadedCandleCount:N0}, API požadavky {result.NetworkRequestCount:N0}.");
        return result;
    }

    private static IEnumerable<CandleCoverageRange> SubtractCoverage(
        DateTime fromUtc, DateTime toUtcExclusive, IEnumerable<CandleCoverageRange> coverage)
    {
        DateTime cursor = fromUtc;
        foreach (var range in coverage
            .Select(range => new CandleCoverageRange(
                range.StartUtc < fromUtc ? fromUtc : range.StartUtc,
                range.EndUtcExclusive > toUtcExclusive ? toUtcExclusive : range.EndUtcExclusive))
            .Where(range => range.EndUtcExclusive > range.StartUtc)
            .OrderBy(range => range.StartUtc))
        {
            if (range.StartUtc > cursor)
                yield return new CandleCoverageRange(cursor, range.StartUtc);
            if (range.EndUtcExclusive > cursor)
                cursor = range.EndUtcExclusive;
            if (cursor >= toUtcExclusive)
                yield break;
        }
        if (cursor < toUtcExclusive)
            yield return new CandleCoverageRange(cursor, toUtcExclusive);
    }

    private static IEnumerable<CandleCoverageRange> SplitAtUtcDayBoundaries(CandleCoverageRange range)
    {
        DateTime cursor = range.StartUtc;
        while (cursor < range.EndUtcExclusive)
        {
            DateTime nextBoundary = cursor.Date.AddDays(1);
            DateTime end = nextBoundary < range.EndUtcExclusive ? nextBoundary : range.EndUtcExclusive;
            if (end - cursor > MaximumApiRequestDuration)
                end = cursor.Add(MaximumApiRequestDuration);
            yield return new CandleCoverageRange(cursor, end);
            cursor = end;
        }
    }

    private static CandleRow[] DeduplicateAndCheck(IEnumerable<CandleRow> candles)
    {
        var unique = new Dictionary<DateTime, CandleRow>();
        foreach (var candle in candles)
        {
            if (unique.TryGetValue(candle.TimeUtc, out var existing))
            {
                if (existing.Open != candle.Open || existing.High != candle.High || existing.Low != candle.Low ||
                    existing.Close != candle.Close || existing.TickVolume != candle.TickVolume)
                    throw new InvalidOperationException($"FX historie obsahuje konfliktní M1 svíčku {candle.TimeUtc:O}.");
                continue;
            }
            unique.Add(candle.TimeUtc, candle);
        }
        return unique.Values.OrderBy(candle => candle.TimeUtc).ToArray();
    }

    private static DateTime FloorToMinute(DateTime utc)
    {
        DateTime normalized = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
        return new DateTime(normalized.Ticks - normalized.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
    }
}
