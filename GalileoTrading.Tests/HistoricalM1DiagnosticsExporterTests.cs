using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using GalileoTrading.Models;
using GalileoTrading.Services;
using Microsoft.Data.Sqlite;

namespace GalileoTrading.Tests;

public sealed class HistoricalM1DiagnosticsExporterTests
{
    [Fact]
    public async Task CaptureBeforeAndAfter_CreatesVersionableDiagnosticsForAllScenarioInstruments()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var exporter = new HistoricalM1DiagnosticsExporter(directory.OutputRoot);
        DateTime from = new(2026, 12, 15, 0, 0, 0, DateTimeKind.Utc);
        DateTime to = from.AddMinutes(2);

        foreach ((string code, long symbolId) in new[]
        {
            ("JAPAN 225", 1L), ("XAUUSD", 2L), ("XBRUSD", 3L)
        })
        {
            HistoricalM1DiagnosticsRun run = await exporter.CaptureBeforeAsync(database, 9, symbolId,
                code, code, from, to, calendar: null, CancellationToken.None);
            string output = await exporter.CaptureAfterAsync(database, run,
                "No historical calendar; no repair attempted.");

            Assert.Equal(run.DirectoryPath, output);
            Assert.Equal(new[]
            {
                "Coverage-after.csv", "Coverage-before.csv", "M1-after.csv", "M1-before.csv",
                "comparison.json", "trading-calendar.json"
            }, Directory.GetFiles(output).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal));
            Assert.Equal("TimeUtc,Open,High,Low,Close,TickVolume", File.ReadLines(Path.Combine(output, "M1-before.csv")).First());
            Assert.Equal("FromUtc,ToUtcExclusive", File.ReadLines(Path.Combine(output, "Coverage-after.csv")).First());
            Assert.Empty(File.ReadLines(Path.Combine(output, "M1-before.csv")).Skip(1));

            using JsonDocument comparison = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "comparison.json")));
            JsonElement root = comparison.RootElement;
            Assert.Equal("Unverifiable", root.GetProperty("HistoryStatusBefore").GetString());
            Assert.Equal("Unverifiable", root.GetProperty("HistoryStatusAfter").GetString());
            Assert.Equal(0, root.GetProperty("AddedCandleCount").GetInt32());
            Assert.Equal(0, root.GetProperty("RemovedCandleCount").GetInt32());
            Assert.Equal(0, root.GetProperty("ChangedCandleCount").GetInt32());
            Assert.Contains("M1 svíčky i coverage intervaly shodné", root.GetProperty("Diagnostic").GetString());
            Assert.Equal(root.GetProperty("M1Before").GetProperty("Sha256").GetString(),
                Hash(Path.Combine(output, "M1-before.csv")));
            Assert.Equal(0, root.GetProperty("M1Before").GetProperty("RowCount").GetInt32());

            using JsonDocument calendarJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "trading-calendar.json")));
            Assert.Equal(code, calendarJson.RootElement.GetProperty("InstrumentCode").GetString());
            Assert.False(calendarJson.RootElement.GetProperty("HistoricalValidityVerified").GetBoolean());
        }
    }

    [Fact]
    public async Task CaptureAfter_ReportsAddedRemovedAndModifiedCandlesAndHashesEveryCsv()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var exporter = new HistoricalM1DiagnosticsExporter(directory.OutputRoot);
        DateTime from = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        DateTime to = from.AddMinutes(3);
        CandleRow original = Candle(from, 10.5m);
        CandleRow removed = Candle(from.AddMinutes(1), 20m);
        await database.SaveCandlesAsync(9, 8, "TEST", [original, removed]);
        var calendar = new TradingCalendarSnapshot
        {
            SymbolId = 8,
            CapturedAtUtc = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc),
            Source = "fixed cTrader metadata fixture",
            Periods = [new TradingCalendarPeriodSnapshot
            {
                EffectiveFromUtc = from,
                EffectiveToUtcExclusive = to,
                ScheduleTimeZone = "UTC",
                WeeklyIntervals = [new TradingSessionIntervalSnapshot(
                    24 * 60 * 60 + 10 * 60 * 60, 24 * 60 * 60 + 11 * 60 * 60)],
                Holidays = [new TradingHolidaySnapshot(
                    (long)(new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc) - DateTime.UnixEpoch).TotalDays,
                    false, "UTC", 0, 86_400, "Christmas")]
            }]
        };
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        HistoricalM1DiagnosticsRun run;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("cs-CZ");
            run = await exporter.CaptureBeforeAsync(database, 9, 8,
                "TEST", "Test instrument", from, to, calendar, CancellationToken.None);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        await database.SaveCandlesAsync(9, 8, "TEST", [Candle(from, 11m)]);
        await using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database.DatabasePath,
            Mode = SqliteOpenMode.ReadWrite
        }.ToString()))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM Candles WHERE AccountId = $account AND SymbolId = $symbol AND Timeframe = 'M1' AND TimeUtc = $time;";
            command.Parameters.AddWithValue("$account", 9);
            command.Parameters.AddWithValue("$symbol", 8);
            command.Parameters.AddWithValue("$time", removed.TimeUtc.ToString("O", CultureInfo.InvariantCulture));
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }
        await database.SaveCandlesAndCoverageAsync(9, 8, "TEST", [Candle(from.AddMinutes(2), 30m)],
            from.AddMinutes(2), to, "M1");
        await exporter.CaptureAfterAsync(database, run, "Test comparison.");

        using JsonDocument comparison = JsonDocument.Parse(File.ReadAllText(Path.Combine(run.DirectoryPath, "comparison.json")));
        JsonElement root = comparison.RootElement;
        Assert.Equal(2, root.GetProperty("CandleCountBefore").GetInt32());
        Assert.Equal(2, root.GetProperty("CandleCountAfter").GetInt32());
        Assert.Equal(1, root.GetProperty("AddedCandleCount").GetInt32());
        Assert.Equal(1, root.GetProperty("RemovedCandleCount").GetInt32());
        Assert.Equal(1, root.GetProperty("ChangedCandleCount").GetInt32());
        Assert.Equal(0, root.GetProperty("CoverageIntervalCountBefore").GetInt32());
        Assert.Equal(1, root.GetProperty("CoverageIntervalCountAfter").GetInt32());
        Assert.Single(root.GetProperty("AddedCoverageIntervals").EnumerateArray());
        Assert.Equal(from.AddMinutes(2).ToString("O", CultureInfo.InvariantCulture),
            root.GetProperty("AddedCandleTimesUtc")[0].GetString());
        Assert.Equal(from.AddMinutes(1).ToString("O", CultureInfo.InvariantCulture),
            root.GetProperty("RemovedCandleTimesUtc")[0].GetString());
        Assert.Equal("PROBLÉM: během doplnění se změnily nebo odstranily již uložené svíčky.",
            root.GetProperty("Diagnostic").GetString());
        string csvRow = File.ReadLines(Path.Combine(run.DirectoryPath, "M1-before.csv")).Skip(1).First();
        Assert.Equal("2026-12-15T10:00:00.0000000Z,10.5,11.5,9.5,11,10", csvRow);

        using JsonDocument calendarJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(run.DirectoryPath, "trading-calendar.json")));
        JsonElement calendarRoot = calendarJson.RootElement;
        Assert.Equal(8, calendarRoot.GetProperty("SymbolId").GetInt64());
        Assert.Equal("2026-12-14T12:00:00.0000000Z", calendarRoot.GetProperty("MetadataCapturedAtUtc").GetString());
        Assert.Equal("fixed cTrader metadata fixture", calendarRoot.GetProperty("MetadataSource").GetString());
        Assert.True(calendarRoot.GetProperty("HistoricalValidityVerified").GetBoolean());
        JsonElement period = calendarRoot.GetProperty("Periods")[0];
        Assert.Equal(122_400u, period.GetProperty("WeeklyIntervals")[0].GetProperty("StartSecond").GetUInt32());
        Assert.Equal(126_000u, period.GetProperty("WeeklyIntervals")[0].GetProperty("EndSecond").GetUInt32());
        Assert.Equal("Christmas", period.GetProperty("Holidays")[0].GetProperty("Name").GetString());

        foreach (string fileName in new[]
        {
            "M1-before.csv", "M1-after.csv", "Coverage-before.csv", "Coverage-after.csv"
        })
        {
            string metadataProperty = fileName switch
            {
                "M1-before.csv" => "M1Before",
                "M1-after.csv" => "M1After",
                "Coverage-before.csv" => "CoverageBefore",
                _ => "CoverageAfter"
            };
            JsonElement metadata = root.GetProperty(metadataProperty);
            string filePath = Path.Combine(run.DirectoryPath, fileName);
            Assert.Equal(Hash(filePath), metadata.GetProperty("Sha256").GetString());
            Assert.Equal(File.ReadLines(filePath).Count() - 1, metadata.GetProperty("RowCount").GetInt32());
        }
    }

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private static CandleRow Candle(DateTime time, decimal price) => new()
    {
        TimeUtc = time,
        Open = price,
        High = price + 1m,
        Low = price - 1m,
        Close = price + 0.5m,
        TickVolume = 10
    };

    private sealed class TestDataDirectory : IAsyncDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "GalileoTrading.Tests", Guid.NewGuid().ToString("N"));

        public string OutputRoot => Path.Combine(_root, "diagnostics");

        public HistoryDatabase CreateDatabase() => new(new AppDataPathResolver(
            Path.Combine(_root, "application"), Path.Combine(_root, "local")));

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
            return ValueTask.CompletedTask;
        }
    }
}
