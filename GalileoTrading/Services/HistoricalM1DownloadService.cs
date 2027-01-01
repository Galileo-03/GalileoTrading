using GalileoTrading.Models;

namespace GalileoTrading.Services;

public static class HistoricalM1DownloadService
{
    public static DateTime FloorToMinuteUtc(DateTime value)
    {
        DateTime normalized = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        return new DateTime(normalized.Ticks - normalized.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
    }

    public static IReadOnlyList<CandleCoverageRange> SplitAtUtcDayBoundaries(DateTime fromUtc, DateTime toUtcExclusive)
    {
        ValidateRange(fromUtc, toUtcExclusive);
        var intervals = new List<CandleCoverageRange>();
        DateTime cursor = fromUtc;
        while (cursor < toUtcExclusive)
        {
            DateTime nextUtcMidnight = cursor.Date.AddDays(1);
            DateTime end = nextUtcMidnight < toUtcExclusive ? nextUtcMidnight : toUtcExclusive;
            intervals.Add(new CandleCoverageRange(cursor, end));
            cursor = end;
        }
        return Array.AsReadOnly(intervals.ToArray());
    }

    public static async Task<IReadOnlyList<CandleRow>> DownloadAndSaveAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        string symbolName,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        Func<DateTimeOffset, DateTimeOffset, CancellationToken, Task<IReadOnlyList<CandleRow>>> fetchAsync,
        Action<string>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(fetchAsync);
        ValidateRange(fromUtc, toUtcExclusive);
        cancellationToken.ThrowIfCancellationRequested();

        var downloaded = new List<CandleRow>();
        IReadOnlyList<CandleCoverageRange> intervals = SplitAtUtcDayBoundaries(fromUtc, toUtcExclusive);
        for (int index = 0; index < intervals.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CandleCoverageRange interval = intervals[index];
            progress?.Invoke($"Historie {symbolName}: stahuji interval {index + 1:N0}/{intervals.Count:N0} " +
                $"({interval.StartUtc:yyyy-MM-dd HH:mm} až {interval.EndUtcExclusive:yyyy-MM-dd HH:mm} UTC)...");
            IReadOnlyList<CandleRow> candles = await fetchAsync(
                new DateTimeOffset(interval.StartUtc), new DateTimeOffset(interval.EndUtcExclusive), cancellationToken);
            ArgumentNullException.ThrowIfNull(candles);

            await database.SaveCandlesAndCoverageAsync(accountId, symbolId, symbolName, candles,
                interval.StartUtc, interval.EndUtcExclusive, "M1");
            downloaded.AddRange(candles);
        }

        return DeduplicateAndCheck(downloaded);
    }

    public static IReadOnlyList<CandleRow> DeduplicateAndCheck(IEnumerable<CandleRow> candles)
    {
        ArgumentNullException.ThrowIfNull(candles);
        var unique = new Dictionary<DateTime, CandleRow>();
        foreach (CandleRow candle in candles)
        {
            if (unique.TryGetValue(candle.TimeUtc, out CandleRow? existing))
            {
                if (!CandlesMatch(existing, candle))
                    throw new InvalidOperationException($"Historická M1 odpověď obsahuje konfliktní svíčku {candle.TimeUtc:O}.");
                continue;
            }
            unique.Add(candle.TimeUtc, candle);
        }
        return Array.AsReadOnly(unique.Values.OrderBy(candle => candle.TimeUtc).ToArray());
    }

    private static bool CandlesMatch(CandleRow left, CandleRow right) =>
        left.Open == right.Open && left.High == right.High && left.Low == right.Low &&
        left.Close == right.Close && left.TickVolume == right.TickVolume;

    private static void ValidateRange(DateTime fromUtc, DateTime toUtcExclusive)
    {
        if (fromUtc.Kind != DateTimeKind.Utc || toUtcExclusive.Kind != DateTimeKind.Utc ||
            fromUtc.Ticks % TimeSpan.TicksPerMinute != 0 ||
            toUtcExclusive.Ticks % TimeSpan.TicksPerMinute != 0 || toUtcExclusive <= fromUtc)
            throw new ArgumentOutOfRangeException(nameof(toUtcExclusive),
                "Historický M1 interval musí být neprázdný, UTC a zarovnaný na celé minuty.");
    }
}
