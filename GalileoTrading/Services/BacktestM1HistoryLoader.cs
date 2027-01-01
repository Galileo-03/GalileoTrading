using System.Diagnostics;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record BacktestM1HistoryLoadResult(
    IReadOnlyList<CandleRow> Candles,
    HistoricalM1VerificationSnapshot Verification,
    int SqliteCandleReadCount,
    TimeSpan CandleReadElapsed,
    TimeSpan CoverageReadElapsed,
    TimeSpan IntegrityCheckElapsed)
{
    public int HistoricalApiRequestCount => 0;
}

public sealed class BacktestM1HistoryLoader
{
    public async Task<BacktestM1HistoryLoadResult> LoadFromSqliteAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        TradingCalendarSnapshot? calendar,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        if (fromUtc.Kind != DateTimeKind.Utc || toUtcExclusive.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Meze simulace musí být v UTC.");
        if (toUtcExclusive <= fromUtc)
            throw new ArgumentOutOfRangeException(nameof(toUtcExclusive), "Konec simulace musí být po začátku.");

        cancellationToken.ThrowIfCancellationRequested();
        var candleTimer = Stopwatch.StartNew();
        IReadOnlyList<CandleRow> candles = await database.LoadCandlesAsync(accountId, symbolId, "M1",
            fromUtc, toUtcExclusive.AddTicks(-1));
        candleTimer.Stop();
        cancellationToken.ThrowIfCancellationRequested();

        var coverageTimer = Stopwatch.StartNew();
        IReadOnlyList<CandleCoverageRange> coverage = await database.LoadCandleCoverageAsync(accountId,
            symbolId, "M1", fromUtc, toUtcExclusive);
        coverageTimer.Stop();
        cancellationToken.ThrowIfCancellationRequested();

        var integrityTimer = Stopwatch.StartNew();
        HistoricalM1VerificationSnapshot verification = await Task.Run(
            () => HistoricalM1IntegrityService.Check(fromUtc, toUtcExclusive, candles, coverage,
                calendar, cancellationToken, symbolId), cancellationToken);
        integrityTimer.Stop();

        return new BacktestM1HistoryLoadResult(candles, verification, 1,
            candleTimer.Elapsed, coverageTimer.Elapsed, integrityTimer.Elapsed);
    }
}
