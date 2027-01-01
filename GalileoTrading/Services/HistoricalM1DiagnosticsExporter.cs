using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record HistoricalM1DiagnosticsRun(
    string DirectoryPath,
    long AccountId,
    long SymbolId,
    string InstrumentCode,
    string InstrumentName,
    DateTime FromUtc,
    DateTime ToUtcExclusive,
    TradingCalendarSnapshot? Calendar,
    IReadOnlyList<CandleRow> CandlesBefore,
    IReadOnlyList<CandleCoverageRange> CoverageBefore,
    HistoricalM1VerificationSnapshot VerificationBefore);

public sealed class HistoricalM1DiagnosticsExporter
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();
    private readonly string _outputRoot;

    public HistoricalM1DiagnosticsExporter(string? outputRoot = null)
    {
        _outputRoot = outputRoot ?? ResolveDefaultOutputRoot();
    }

    public async Task<HistoricalM1DiagnosticsRun> CaptureBeforeAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        string instrumentCode,
        string instrumentName,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        TradingCalendarSnapshot? calendar,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentCode);
        ValidateRange(fromUtc, toUtcExclusive);
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<CandleRow> candles = await database.LoadCandlesAsync(accountId, symbolId, "M1",
            fromUtc, toUtcExclusive.AddTicks(-1));
        IReadOnlyList<CandleCoverageRange> coverage = await database.LoadCandleCoverageAsync(accountId, symbolId,
            "M1", fromUtc, toUtcExclusive);
        HistoricalM1VerificationSnapshot verification = await Task.Run(
            () => HistoricalM1IntegrityService.Check(fromUtc, toUtcExclusive, candles, coverage, calendar,
                cancellationToken, symbolId), cancellationToken);

        string runTimestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss.fffffff'Z'", CultureInfo.InvariantCulture) +
            "-" + Guid.NewGuid().ToString("N");
        string directoryPath = Path.Combine(_outputRoot, SanitizePathSegment(instrumentCode), runTimestamp);
        Directory.CreateDirectory(directoryPath);
        await Task.Run(() =>
        {
            WriteCandles(Path.Combine(directoryPath, "M1-before.csv"), candles);
            WriteCoverage(Path.Combine(directoryPath, "Coverage-before.csv"), coverage);
            WriteTradingCalendar(Path.Combine(directoryPath, "trading-calendar.json"),
                symbolId, instrumentCode, instrumentName, fromUtc, toUtcExclusive, calendar);
        }, cancellationToken);

        return new HistoricalM1DiagnosticsRun(directoryPath, accountId, symbolId, instrumentCode, instrumentName,
            fromUtc, toUtcExclusive, calendar, candles, coverage, verification);
    }

    public async Task<string> CaptureAfterAsync(
        HistoryDatabase database,
        HistoricalM1DiagnosticsRun run,
        string checkResult,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(run);
        IReadOnlyList<CandleRow> candles = await database.LoadCandlesAsync(run.AccountId, run.SymbolId, "M1",
            run.FromUtc, run.ToUtcExclusive.AddTicks(-1));
        IReadOnlyList<CandleCoverageRange> coverage = await database.LoadCandleCoverageAsync(run.AccountId,
            run.SymbolId, "M1", run.FromUtc, run.ToUtcExclusive);
        HistoricalM1VerificationSnapshot verification = await Task.Run(
            () => HistoricalM1IntegrityService.Check(run.FromUtc, run.ToUtcExclusive, candles, coverage,
                run.Calendar, cancellationToken, run.SymbolId), cancellationToken);

        await Task.Run(() =>
        {
            FileMetadata m1Before = GetFileMetadata(Path.Combine(run.DirectoryPath, "M1-before.csv"),
                run.CandlesBefore.Count);
            FileMetadata coverageBefore = GetFileMetadata(Path.Combine(run.DirectoryPath, "Coverage-before.csv"),
                run.CoverageBefore.Count);
            FileMetadata m1After = WriteCandles(Path.Combine(run.DirectoryPath, "M1-after.csv"), candles);
            FileMetadata coverageAfter = WriteCoverage(Path.Combine(run.DirectoryPath, "Coverage-after.csv"), coverage);
            var comparison = Compare(run, candles, coverage, verification, checkResult,
                m1Before, m1After, coverageBefore, coverageAfter);
            string json = JsonSerializer.Serialize(comparison, JsonOptions);
            File.WriteAllText(Path.Combine(run.DirectoryPath, "comparison.json"), json,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }, cancellationToken);

        return run.DirectoryPath;
    }

    public async Task<string> CaptureCurrentApiComparisonAsync(
        HistoryDatabase database,
        HistoricalM1DiagnosticsRun run,
        long actualAccountId,
        long actualSymbolId,
        string actualInstrumentCode,
        bool isAuthorizedDemoAccount,
        Func<DateTimeOffset, DateTimeOffset, CancellationToken, HistoricalM1LoadMetrics,
            Task<IReadOnlyList<CandleRow>>> fetchAsync,
        CancellationToken cancellationToken,
        HistoricalM1VerificationSnapshot? verificationAfter = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(fetchAsync);

        DateTime comparisonStartedUtc = DateTime.UtcNow;
        IReadOnlyList<CandleRow> localCandles = [];
        IReadOnlyList<CandleRow> apiCandles = [];
        bool localReadSucceeded = false;
        string? error = null;
        int? apiResponseCandleCount = null;
        HistoricalM1LoadMetrics apiMetrics = new();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!isAuthorizedDemoAccount)
                throw new InvalidOperationException("Porovnání vyžaduje aktuálně autorizovaný demo účet cTraderu.");
            if (actualAccountId != run.AccountId)
                throw new InvalidOperationException(
                    $"ID autorizovaného účtu ({actualAccountId}) neodpovídá účtu diagnostického běhu ({run.AccountId}).");
            if (actualSymbolId != run.SymbolId ||
                !string.Equals(actualInstrumentCode, run.InstrumentCode, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Aktuální symbol {actualInstrumentCode} (ID {actualSymbolId}) neodpovídá instrumentu " +
                    $"{run.InstrumentCode} (ID {run.SymbolId}).");

            localCandles = await database.LoadCandlesAsync(run.AccountId, run.SymbolId, "M1",
                run.FromUtc, run.ToUtcExclusive.AddTicks(-1));
            localReadSucceeded = true;
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<CandleRow> fetched = await fetchAsync(new DateTimeOffset(run.FromUtc),
                new DateTimeOffset(run.ToUtcExclusive), cancellationToken, apiMetrics);
            ArgumentNullException.ThrowIfNull(fetched);
            int duplicateCountReportedByLoader = apiMetrics.DuplicateCandleCount;
            apiResponseCandleCount = fetched.Count + duplicateCountReportedByLoader;
            int responseDuplicates = CountDuplicateTimes(fetched);
            apiMetrics.AddDuplicateCandles(responseDuplicates);
            apiCandles = HistoricalM1DownloadService.DeduplicateAndCheck(fetched);
        }
        catch (Exception exception)
        {
            error = $"{exception.GetType().Name}: {exception.Message}";
        }

        DateTime comparisonCompletedUtc = DateTime.UtcNow;
        FileMetadata referenceFile = WriteCandles(
            Path.Combine(run.DirectoryPath, "M1-ctrader-reference.csv"), apiCandles);
        bool comparisonSucceeded = localReadSucceeded && error is null;
        var localByTime = localCandles.ToDictionary(candle => candle.TimeUtc);
        var apiByTime = apiCandles.ToDictionary(candle => candle.TimeUtc);
        CandleRow[] localOnly = comparisonSucceeded
            ? localCandles.Where(candle => !apiByTime.ContainsKey(candle.TimeUtc)).OrderBy(candle => candle.TimeUtc).ToArray()
            : [];
        CandleRow[] apiOnly = comparisonSucceeded
            ? apiCandles.Where(candle => !localByTime.ContainsKey(candle.TimeUtc)).OrderBy(candle => candle.TimeUtc).ToArray()
            : [];
        ChangedApiCandle[] changed = comparisonSucceeded
            ? localCandles.Where(candle => apiByTime.TryGetValue(candle.TimeUtc, out CandleRow? api) && !SameCandle(candle, api))
                .OrderBy(candle => candle.TimeUtc)
                .Select(candle => new ChangedApiCandle(FormatUtc(candle.TimeUtc), ToCandleValues(candle),
                    ToCandleValues(apiByTime[candle.TimeUtc])))
                .ToArray()
            : [];
        bool? dataSetsMatch = comparisonSucceeded
            ? localOnly.Length == 0 && apiOnly.Length == 0 && changed.Length == 0
            : null;
        string comparisonStatus = !comparisonSucceeded
            ? "ApiComparisonFailed"
            : dataSetsMatch == true
                ? "DatabaseMatchesCurrentCTraderHistory"
                : "DatabaseDiffersFromCurrentCTraderHistory";
        string calendarStatus = IsHistoricalValidityVerified(run.Calendar, run.FromUtc, run.ToUtcExclusive)
            ? "HistoricalTradingCalendarVerified"
            : "HistoricalTradingCalendarUnverifiable";
        var comparison = new ApiComparisonDocument(
            comparisonStatus,
            run.AccountId,
            run.SymbolId,
            run.InstrumentCode,
            FormatUtc(run.FromUtc),
            FormatUtc(run.ToUtcExclusive),
            FormatUtc(comparisonStartedUtc),
            FormatUtc(comparisonCompletedUtc),
            localReadSucceeded ? localCandles.Count : null,
            comparisonSucceeded ? apiResponseCandleCount : null,
            comparisonSucceeded ? apiCandles.Count : null,
            apiMetrics.DuplicateCandleCount,
            localOnly.Length,
            apiOnly.Length,
            changed.Length,
            localOnly.Select(candle => new CandleAtTime(FormatUtc(candle.TimeUtc), ToCandleValues(candle))).ToArray(),
            apiOnly.Select(candle => new CandleAtTime(FormatUtc(candle.TimeUtc), ToCandleValues(candle))).ToArray(),
            changed,
            FirstTime(localCandles, localReadSucceeded),
            LastTime(localCandles, localReadSucceeded),
            FirstTime(apiCandles, comparisonSucceeded),
            LastTime(apiCandles, comparisonSucceeded),
            referenceFile.Sha256,
            referenceFile.RowCount,
            dataSetsMatch,
            calendarStatus,
            run.VerificationBefore.Status.ToString(),
            (verificationAfter ?? run.VerificationBefore).Status.ToString(),
            error,
            "Shoda s aktuální odpovědí cTraderu nedokazuje existenci baru v každé otevřené obchodní minutě; " +
            "API nemusí vrátit bar v minutě bez obchodní aktivity. Porovnání také neověřuje historickou účinnost kalendáře.");
        File.WriteAllText(Path.Combine(run.DirectoryPath, "api-comparison.json"),
            JsonSerializer.Serialize(comparison, JsonOptions),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return comparisonStatus;
    }

    private static HistoryComparisonDocument Compare(
        HistoricalM1DiagnosticsRun run,
        IReadOnlyList<CandleRow> candlesAfter,
        IReadOnlyList<CandleCoverageRange> coverageAfter,
        HistoricalM1VerificationSnapshot verificationAfter,
        string checkResult,
        FileMetadata m1BeforeFile,
        FileMetadata m1AfterFile,
        FileMetadata coverageBeforeFile,
        FileMetadata coverageAfterFile)
    {
        var beforeByTime = run.CandlesBefore.ToDictionary(candle => candle.TimeUtc);
        var afterByTime = candlesAfter.ToDictionary(candle => candle.TimeUtc);
        CandleRow[] added = candlesAfter.Where(candle => !beforeByTime.ContainsKey(candle.TimeUtc))
            .OrderBy(candle => candle.TimeUtc).ToArray();
        CandleRow[] removed = run.CandlesBefore.Where(candle => !afterByTime.ContainsKey(candle.TimeUtc))
            .OrderBy(candle => candle.TimeUtc).ToArray();
        ChangedCandle[] changed = run.CandlesBefore
            .Where(candle => afterByTime.TryGetValue(candle.TimeUtc, out CandleRow? after) && !SameCandle(candle, after))
            .OrderBy(candle => candle.TimeUtc)
            .Select(candle => new ChangedCandle(FormatUtc(candle.TimeUtc), ToCandleValues(candle),
                ToCandleValues(afterByTime[candle.TimeUtc])))
            .ToArray();
        CandleCoverageRange[] beforeCoverage = run.CoverageBefore.OrderBy(range => range.StartUtc)
            .ThenBy(range => range.EndUtcExclusive).ToArray();
        CandleCoverageRange[] afterCoverage = coverageAfter.OrderBy(range => range.StartUtc)
            .ThenBy(range => range.EndUtcExclusive).ToArray();
        CandleCoverageRange[] addedCoverage = afterCoverage.Except(beforeCoverage).ToArray();
        CandleCoverageRange[] removedCoverage = beforeCoverage.Except(afterCoverage).ToArray();

        string statusDiagnostic = changed.Length > 0 || removed.Length > 0
            ? "PROBLÉM: během doplnění se změnily nebo odstranily již uložené svíčky."
            : added.Length == 0 && addedCoverage.Length == 0 && removedCoverage.Length == 0
                ? "Před a po doplnění jsou M1 svíčky i coverage intervaly shodné."
                : added.Length == 0
                    ? $"M1 svíčky jsou shodné; coverage se změnilo (přidáno {addedCoverage.Length}, odstraněno {removedCoverage.Length} intervalů)."
                    : $"Přibylo {added.Length} M1 svíček; žádná dříve uložená svíčka nebyla změněna ani odstraněna.";

        return new HistoryComparisonDocument(
            run.AccountId,
            run.SymbolId,
            run.InstrumentCode,
            run.InstrumentName,
            "M1",
            FormatUtc(run.FromUtc),
            FormatUtc(run.ToUtcExclusive),
            run.CandlesBefore.Count,
            candlesAfter.Count,
            added.Length,
            removed.Length,
            changed.Length,
            added.Select(candle => FormatUtc(candle.TimeUtc)).ToArray(),
            removed.Select(candle => FormatUtc(candle.TimeUtc)).ToArray(),
            changed,
            run.CoverageBefore.Count,
            coverageAfter.Count,
            addedCoverage.Select(ToCoverageValues).ToArray(),
            removedCoverage.Select(ToCoverageValues).ToArray(),
            run.VerificationBefore.Status.ToString(),
            verificationAfter.Status.ToString(),
            run.VerificationBefore,
            verificationAfter,
            checkResult,
            statusDiagnostic,
            new CsvFileMetadata(m1BeforeFile.FileName, m1BeforeFile.RowCount, m1BeforeFile.Sha256),
            new CsvFileMetadata(m1AfterFile.FileName, m1AfterFile.RowCount, m1AfterFile.Sha256),
            new CsvFileMetadata(coverageBeforeFile.FileName, coverageBeforeFile.RowCount, coverageBeforeFile.Sha256),
            new CsvFileMetadata(coverageAfterFile.FileName, coverageAfterFile.RowCount, coverageAfterFile.Sha256));
    }

    private static FileMetadata WriteCandles(string path, IReadOnlyList<CandleRow> candles)
    {
        using (var writer = CreateWriter(path))
        {
            writer.WriteLine("TimeUtc,Open,High,Low,Close,TickVolume");
            foreach (CandleRow candle in candles.OrderBy(candle => candle.TimeUtc))
            {
                if (candle.TimeUtc.Kind != DateTimeKind.Utc)
                    throw new InvalidDataException($"Svíčka {candle.TimeUtc:O} nemá čas UTC.");
                writer.Write(FormatUtc(candle.TimeUtc));
                writer.Write(',');
                writer.Write(candle.Open.ToString("G29", CultureInfo.InvariantCulture));
                writer.Write(',');
                writer.Write(candle.High.ToString("G29", CultureInfo.InvariantCulture));
                writer.Write(',');
                writer.Write(candle.Low.ToString("G29", CultureInfo.InvariantCulture));
                writer.Write(',');
                writer.Write(candle.Close.ToString("G29", CultureInfo.InvariantCulture));
                writer.Write(',');
                writer.WriteLine(candle.TickVolume.ToString(CultureInfo.InvariantCulture));
            }
        }
        return GetFileMetadata(path, candles.Count);
    }

    private static FileMetadata WriteCoverage(string path, IReadOnlyList<CandleCoverageRange> coverage)
    {
        using (var writer = CreateWriter(path))
        {
            writer.WriteLine("FromUtc,ToUtcExclusive");
            foreach (CandleCoverageRange range in coverage.OrderBy(range => range.StartUtc))
            {
                if (range.StartUtc.Kind != DateTimeKind.Utc || range.EndUtcExclusive.Kind != DateTimeKind.Utc)
                    throw new InvalidDataException("Coverage interval neobsahuje UTC hranice.");
                writer.Write(FormatUtc(range.StartUtc));
                writer.Write(',');
                writer.WriteLine(FormatUtc(range.EndUtcExclusive));
            }
        }
        return GetFileMetadata(path, coverage.Count);
    }

    private static void WriteTradingCalendar(
        string path,
        long requestedSymbolId,
        string instrumentCode,
        string instrumentName,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        TradingCalendarSnapshot? calendar)
    {
        var document = new TradingCalendarDocument(
            calendar?.SymbolId,
            requestedSymbolId,
            instrumentCode,
            instrumentName,
            calendar is { CapturedAtUtc.Kind: DateTimeKind.Utc }
                ? FormatUtc(calendar.CapturedAtUtc)
                : null,
            calendar?.Source,
            IsHistoricalValidityVerified(calendar, fromUtc, toUtcExclusive),
            calendar?.Periods?.Select(period => new CalendarPeriodDocument(
                period.EffectiveFromUtc is DateTime effectiveFrom ? FormatUtc(effectiveFrom) : null,
                period.EffectiveToUtcExclusive is DateTime effectiveTo ? FormatUtc(effectiveTo) : null,
                period.ScheduleTimeZone,
                period.WeeklyIntervals?.Select(interval => new WeeklyIntervalDocument(
                    interval.StartSecond,
                    interval.EndSecond,
                    DescribeWeekSecond(interval.StartSecond),
                    DescribeWeekSecond(interval.EndSecond))).ToArray(),
                period.Holidays?.Select(holiday => new HolidayDocument(
                    holiday.HolidayDateEpochDays,
                    holiday.HolidayDateEpochDays is long epochDays
                        ? FormatUtc(DateTime.UnixEpoch.AddDays(epochDays))
                        : null,
                    holiday.IsRecurring,
                    holiday.ScheduleTimeZone,
                    holiday.StartSecond,
                    holiday.EndSecond,
                    holiday.StartSecond is int start ? DescribeDaySecond(start) : null,
                    holiday.EndSecond is int end ? DescribeDaySecond(end) : null,
                    holiday.Name)).ToArray())).ToArray());
        File.WriteAllText(path, JsonSerializer.Serialize(document, JsonOptions),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static bool IsHistoricalValidityVerified(
        TradingCalendarSnapshot? calendar,
        DateTime fromUtc,
        DateTime toUtcExclusive)
    {
        if (calendar?.Periods is not { Count: > 0 })
            return false;
        DateTime cursor = fromUtc;
        foreach (TradingCalendarPeriodSnapshot period in calendar.Periods.OrderBy(period => period.EffectiveFromUtc))
        {
            if (period.EffectiveFromUtc is not DateTime start || period.EffectiveToUtcExclusive is not DateTime end ||
                start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc || end <= start)
                return false;
            if (end <= cursor || start >= toUtcExclusive)
                continue;
            if (start > cursor)
                return false;
            cursor = end < toUtcExclusive ? end : toUtcExclusive;
            if (cursor >= toUtcExclusive)
                return true;
        }
        return false;
    }

    private static string DescribeWeekSecond(uint value)
    {
        if (value == 7 * 24 * 60 * 60)
            return "Sunday 24:00:00";
        int dayIndex = (int)(value / (24 * 60 * 60));
        int secondsOfDay = (int)(value % (24 * 60 * 60));
        return $"{((DayOfWeek)dayIndex).ToString()} {TimeSpan.FromSeconds(secondsOfDay):hh\\:mm\\:ss}";
    }

    private static string DescribeDaySecond(int value) => TimeSpan.FromSeconds(value).ToString("hh\\:mm\\:ss", CultureInfo.InvariantCulture);

    private static StreamWriter CreateWriter(string path) => new(path, append: false,
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

    private static FileMetadata GetFileMetadata(string path, int rowCount)
    {
        using FileStream stream = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(stream));
        return new FileMetadata(Path.GetFileName(path), rowCount, hash);
    }

    private static CandleValues ToCandleValues(CandleRow candle) => new(
        candle.Open, candle.High, candle.Low, candle.Close, candle.TickVolume);

    private static CoverageValues ToCoverageValues(CandleCoverageRange range) =>
        new(FormatUtc(range.StartUtc), FormatUtc(range.EndUtcExclusive));

    private static bool SameCandle(CandleRow left, CandleRow right) =>
        left.Open == right.Open && left.High == right.High && left.Low == right.Low &&
        left.Close == right.Close && left.TickVolume == right.TickVolume;

    private static int CountDuplicateTimes(IReadOnlyList<CandleRow> candles)
    {
        var times = new HashSet<DateTime>();
        int duplicates = 0;
        foreach (CandleRow candle in candles)
        {
            if (!times.Add(candle.TimeUtc))
                duplicates++;
        }
        return duplicates;
    }

    private static string? FirstTime(IReadOnlyList<CandleRow> candles, bool available) =>
        available && candles.Count > 0 ? FormatUtc(candles.Min(candle => candle.TimeUtc)) : null;

    private static string? LastTime(IReadOnlyList<CandleRow> candles, bool available) =>
        available && candles.Count > 0 ? FormatUtc(candles.Max(candle => candle.TimeUtc)) : null;

    private static string FormatUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new InvalidDataException($"Čas {value:O} není v UTC.");
        return value.ToString("O", CultureInfo.InvariantCulture);
    }

    private static string SanitizePathSegment(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string sanitized = new(value.Select(character => invalid.Contains(character) ? '_' : character).ToArray());
        return string.IsNullOrWhiteSpace(sanitized) ? "unknown-instrument" : sanitized;
    }

    private static string ResolveDefaultOutputRoot()
    {
        string? repositoryRoot = FindRepositoryRoot(AppContext.BaseDirectory) ??
            FindRepositoryRoot(Environment.CurrentDirectory);
        string root = repositoryRoot ?? Environment.CurrentDirectory;
        return Path.Combine(root, "TestResults", "HistoryDiagnostics");
    }

    private static string? FindRepositoryRoot(string start)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GalileoTrading.sln")))
                return directory.FullName;
            directory = directory.Parent;
        }
        return null;
    }

    private static void ValidateRange(DateTime fromUtc, DateTime toUtcExclusive)
    {
        if (fromUtc.Kind != DateTimeKind.Utc || toUtcExclusive.Kind != DateTimeKind.Utc ||
            fromUtc.Ticks % TimeSpan.TicksPerMinute != 0 ||
            toUtcExclusive.Ticks % TimeSpan.TicksPerMinute != 0 || toUtcExclusive <= fromUtc)
            throw new ArgumentOutOfRangeException(nameof(toUtcExclusive),
                "Diagnostický interval musí mít celé minuty UTC a kladnou délku.");
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private sealed record FileMetadata(string FileName, int RowCount, string Sha256);
    private sealed record CsvFileMetadata(string FileName, int RowCount, string Sha256);
    private sealed record CandleValues(decimal Open, decimal High, decimal Low, decimal Close, long TickVolume);
    private sealed record CoverageValues(string FromUtc, string ToUtcExclusive);
    private sealed record ChangedCandle(string TimeUtc, CandleValues Before, CandleValues After);
    private sealed record CandleAtTime(string TimeUtc, CandleValues Values);
    private sealed record ChangedApiCandle(string TimeUtc, CandleValues SQLite, CandleValues Api);
    private sealed record ApiComparisonDocument(string Status, long AccountId, long SymbolId,
        string InstrumentCode, string FromUtc, string ToUtcExclusive, string ComparisonStartedUtc,
        string ComparisonCompletedUtc, int? LocalCandleCount, int? ApiCandleCount, int? ApiUniqueCandleCount,
        int ApiDuplicateTimeCount,
        int LocalNotReturnedByApiCount, int ApiMissingInSqliteCount, int ChangedCandleCount,
        IReadOnlyList<CandleAtTime> LocalNotReturnedByApi, IReadOnlyList<CandleAtTime> ApiMissingInSqlite,
        IReadOnlyList<ChangedApiCandle> ChangedCandles, string? FirstLocalCandleUtc,
        string? LastLocalCandleUtc, string? FirstApiCandleUtc, string? LastApiCandleUtc,
        string ReferenceCsvSha256, int ReferenceCsvRowCount, bool? DataSetsMatch,
        string HistoricalTradingCalendarStatus, string HistoryVerificationStatusBefore,
        string HistoryVerificationStatusAfter, string? Error,
        string InterpretationLimit);
    private sealed record WeeklyIntervalDocument(uint StartSecond, uint EndSecond, string StartDisplay, string EndDisplay);
    private sealed record HolidayDocument(long? HolidayDateEpochDays, string? HolidayDateUtc, bool? IsRecurring,
        string? ScheduleTimeZone, int? StartSecond, int? EndSecond, string? StartDisplay, string? EndDisplay, string Name);
    private sealed record CalendarPeriodDocument(string? EffectiveFromUtc, string? EffectiveToUtcExclusive,
        string? ScheduleTimeZone, IReadOnlyList<WeeklyIntervalDocument>? WeeklyIntervals,
        IReadOnlyList<HolidayDocument>? Holidays);
    private sealed record TradingCalendarDocument(long? SymbolId, long RequestedSymbolId, string InstrumentCode,
        string InstrumentName, string? MetadataCapturedAtUtc, string? MetadataSource,
        bool HistoricalValidityVerified, IReadOnlyList<CalendarPeriodDocument>? Periods);
    private sealed record HistoryComparisonDocument(long AccountId, long SymbolId, string InstrumentCode,
        string InstrumentName, string Timeframe, string FromUtc, string ToUtcExclusive,
        int CandleCountBefore, int CandleCountAfter, int AddedCandleCount, int RemovedCandleCount,
        int ChangedCandleCount, IReadOnlyList<string> AddedCandleTimesUtc,
        IReadOnlyList<string> RemovedCandleTimesUtc, IReadOnlyList<ChangedCandle> ChangedCandles,
        int CoverageIntervalCountBefore, int CoverageIntervalCountAfter,
        IReadOnlyList<CoverageValues> AddedCoverageIntervals,
        IReadOnlyList<CoverageValues> RemovedCoverageIntervals,
        string HistoryStatusBefore, string HistoryStatusAfter,
        HistoricalM1VerificationSnapshot VerificationBefore, HistoricalM1VerificationSnapshot VerificationAfter,
        string CheckResult, string Diagnostic, CsvFileMetadata M1Before, CsvFileMetadata M1After,
        CsvFileMetadata CoverageBefore, CsvFileMetadata CoverageAfter);
}
