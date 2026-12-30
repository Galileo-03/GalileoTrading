using GalileoTrading.Models;
using GalileoTrading.Services;
using Microsoft.Data.Sqlite;

namespace GalileoTrading.Tests;

public sealed class HistoryDatabaseTests
{
    private static readonly DateTime SampleTimeUtc = new(2025, 1, 2, 3, 4, 0, DateTimeKind.Utc);

    [Fact]
    public async Task InitializeAsync_CreatesCurrentSchemaAndEnablesWal()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();

        await database.InitializeAsync();

        await using var connection = await OpenDatabaseAsync(database.DatabasePath);
        Assert.Equal(1, Convert.ToInt32(await ScalarAsync(connection, "PRAGMA user_version;")));
        Assert.Equal("ok", Convert.ToString(await ScalarAsync(connection, "PRAGMA integrity_check;")));
        Assert.Equal("wal", Convert.ToString(await ScalarAsync(connection, "PRAGMA journal_mode;")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Candles';")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_Candles_Symbol_Time';")));
    }

    [Fact]
    public async Task InitializeAsync_IsIdempotentForRepeatedCallsAndInstances()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();

        await database.InitializeAsync();
        await database.InitializeAsync();
        await directory.CreateDatabase().InitializeAsync();

        await using var connection = await OpenDatabaseAsync(database.DatabasePath);
        Assert.Equal(1, Convert.ToInt32(await ScalarAsync(connection, "PRAGMA user_version;")));
    }

    [Fact]
    public async Task DatabaseOperations_RejectUseBeforeInitialization()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();

        await Assert.ThrowsAsync<InvalidOperationException>(() => database.GetLatestCandleUtcAsync(7, 42, "M1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            database.SaveCandlesAsync(7, 42, "TEST", [CreateCandle(SampleTimeUtc)]));
    }

    [Fact]
    public async Task LoadCandlesAsync_ReturnsEmptyForInitializedEmptyDatabase()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();

        var candles = await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc.AddDays(-1), SampleTimeUtc.AddDays(1));

        Assert.Empty(candles);
        Assert.Null(await database.GetLatestCandleUtcAsync(7, 42, "M1"));
    }

    [Fact]
    public async Task LatestSaveLoadSequence_WorksOnNewDatabase()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var candle = CreateCandle(SampleTimeUtc);

        Assert.Null(await database.GetLatestCandleUtcAsync(7, 42, "M1"));
        await database.SaveCandlesAsync(7, 42, "TEST", [candle]);
        var latest = await database.GetLatestCandleUtcAsync(7, 42, "M1");
        var loaded = await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc);

        Assert.Equal(SampleTimeUtc, latest);
        Assert.Collection(loaded, saved => Assert.Equal(candle.Close, saved.Close));
    }

    [Fact]
    public async Task SaveCandlesAsync_ReplacesDuplicateKeyWithoutCreatingDuplicateRows()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        var first = CreateCandle(SampleTimeUtc);
        var replacement = CreateCandle(SampleTimeUtc, close: 10.75m);

        await database.SaveCandlesAsync(7, 42, "TEST", [first]);
        await database.SaveCandlesAsync(7, 42, "TEST", [replacement]);
        var loaded = await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc);

        Assert.Single(loaded);
        Assert.Equal(replacement.Close, loaded[0].Close);
    }

    [Fact]
    public async Task InitializeAsync_MigratesVersionZeroAndPreservesCandles()
    {
        await using var directory = new TestDataDirectory();
        string path = directory.PreferredDatabasePath;
        await CreateLegacyDatabaseAsync(path, CreateCandle(SampleTimeUtc));
        var database = directory.CreateDatabase();

        await database.InitializeAsync();
        var loaded = await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc);

        Assert.Single(loaded);
        Assert.Equal(10.5m, loaded[0].Close);
        await using var connection = await OpenDatabaseAsync(path);
        Assert.Equal(1, Convert.ToInt32(await ScalarAsync(connection, "PRAGMA user_version;")));
        Assert.Contains(Directory.GetFiles(directory.ExecutableDirectory), file => file.Contains(".backup-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InitializeAsync_RejectsUnknownNewerSchemaWithoutChangingVersion()
    {
        await using var directory = new TestDataDirectory();
        string path = directory.PreferredDatabasePath;
        await CreateLegacyDatabaseAsync(path, CreateCandle(SampleTimeUtc));
        await using (var connection = await OpenDatabaseAsync(path))
            await ExecuteAsync(connection, "PRAGMA user_version = 99;");
        var database = directory.CreateDatabase();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => database.InitializeAsync());

        Assert.Contains("novější verzi schématu (99)", exception.Message, StringComparison.Ordinal);
        await using var verify = await OpenDatabaseAsync(path);
        Assert.Equal(99, Convert.ToInt32(await ScalarAsync(verify, "PRAGMA user_version;")));
    }

    [Fact]
    public async Task InitializeAsync_RollsBackFailedMigrationAndKeepsBackup()
    {
        await using var directory = new TestDataDirectory();
        string path = directory.PreferredDatabasePath;
        Directory.CreateDirectory(directory.ExecutableDirectory);
        await using (var connection = await OpenDatabaseAsync(path))
        {
            await ExecuteAsync(connection, "CREATE TABLE Candles (Broken TEXT NOT NULL); INSERT INTO Candles VALUES ('keep');");
        }
        var database = directory.CreateDatabase();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => database.InitializeAsync());

        Assert.Contains("inicializovat", exception.Message, StringComparison.OrdinalIgnoreCase);
        string backupPath = Assert.Single(Directory.GetFiles(directory.ExecutableDirectory, "galileotrading.db.backup-*"));
        await using (var backup = await OpenDatabaseAsync(backupPath))
            Assert.Equal("ok", Convert.ToString(await ScalarAsync(backup, "PRAGMA integrity_check;")));
        await using var original = await OpenDatabaseAsync(path);
        Assert.Equal(0, Convert.ToInt32(await ScalarAsync(original, "PRAGMA user_version;")));
        Assert.Equal("keep", Convert.ToString(await ScalarAsync(original, "SELECT Broken FROM Candles;")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(original,
            "SELECT COUNT(*) FROM pragma_table_info('Candles') WHERE name = 'Broken';")));
    }

    [Fact]
    public async Task InitializeAsync_DoesNotUseFallbackWhenSourceDatabaseCopyIsInvalid()
    {
        await using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredDatabasePath, "not a SQLite database");
        byte[] originalContents = File.ReadAllBytes(directory.PreferredDatabasePath);
        string preferredDirectory = Path.GetFullPath(directory.ExecutableDirectory);
        var resolver = directory.CreateResolver(path =>
            !string.Equals(Path.GetFullPath(path), preferredDirectory, StringComparison.OrdinalIgnoreCase));
        var database = new HistoryDatabase(resolver);

        await Assert.ThrowsAsync<InvalidOperationException>(() => database.InitializeAsync());

        Assert.False(File.Exists(database.DatabasePath));
        Assert.Equal(originalContents, File.ReadAllBytes(directory.PreferredDatabasePath));
    }

    [Fact]
    public async Task InitializeAsync_RollsBackWhenMigratedSchemaFailsValidation()
    {
        await using var directory = new TestDataDirectory();
        string path = directory.PreferredDatabasePath;
        Directory.CreateDirectory(directory.ExecutableDirectory);
        await using (var connection = await OpenDatabaseAsync(path))
        {
            await ExecuteAsync(connection, """
                CREATE TABLE Candles (
                    AccountId INTEGER NOT NULL,
                    SymbolId INTEGER NOT NULL,
                    SymbolName TEXT NOT NULL,
                    Timeframe TEXT NOT NULL,
                    TimeUtc TEXT NOT NULL,
                    Open REAL NOT NULL,
                    High REAL NOT NULL,
                    Low REAL NOT NULL,
                    Close REAL NOT NULL,
                    TickVolume INTEGER NOT NULL,
                    PRIMARY KEY (SymbolId, AccountId, Timeframe, TimeUtc)
                );
                CREATE INDEX IX_Candles_Symbol_Time ON Candles(SymbolId, TimeUtc);
                INSERT INTO Candles VALUES (7, 42, 'TEST', 'M1', '2025-01-02T03:04:00.0000000Z', 10, 11, 9, 10.5, 3);
                """);
        }
        var database = directory.CreateDatabase();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => database.InitializeAsync());

        Assert.Contains("Primární klíč", exception.Message, StringComparison.Ordinal);
        await using var original = await OpenDatabaseAsync(path);
        Assert.Equal(0, Convert.ToInt32(await ScalarAsync(original, "PRAGMA user_version;")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(original, "SELECT COUNT(*) FROM Candles;")));
    }

    [Fact]
    public async Task InitializeAsync_UsesFallbackAndSafelyCopiesExistingDatabaseAndConfig()
    {
        await using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"preserved\"}");
        string preferredDirectory = Path.GetFullPath(directory.ExecutableDirectory);
        var resolver = directory.CreateResolver(path =>
            !string.Equals(Path.GetFullPath(path), preferredDirectory, StringComparison.OrdinalIgnoreCase));
        var database = new HistoryDatabase(resolver);

        await database.InitializeAsync();
        var loaded = await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc);
        var configStore = new ConfigStore(resolver);
        var config = configStore.Load();
        var paths = resolver.ResolvePaths();

        Assert.True(paths.UsesFallback);
        Assert.StartsWith(Path.Combine(directory.LocalAppDataDirectory, "GalileoTrading"), database.DatabasePath, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(directory.PreferredDatabasePath));
        Assert.True(File.Exists(paths.DatabaseFilePath));
        Assert.True(File.Exists(paths.ConfigFilePath));
        Assert.Equal("preserved", config.ClientId);
        Assert.Single(loaded);
        await using var original = await OpenDatabaseAsync(directory.PreferredDatabasePath);
        Assert.Equal(0, Convert.ToInt32(await ScalarAsync(original, "PRAGMA user_version;")));
    }

    [Fact]
    public async Task SaveAndLoadCandlesAsync_SupportsEachConfiguredTimeframe()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();

        foreach (string timeframe in HistoryDatabase.SupportedTimeframes)
        {
            await database.SaveCandlesAsync(7, 42, "TEST", [CreateCandle(SampleTimeUtc)], timeframe);
            var candles = await database.LoadCandlesAsync(7, 42, timeframe, SampleTimeUtc, SampleTimeUtc);
            Assert.Single(candles);
            Assert.Equal(SampleTimeUtc, await database.GetLatestCandleUtcAsync(7, 42, timeframe));
        }

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            database.SaveCandlesAsync(7, 42, "TEST", [CreateCandle(SampleTimeUtc)], "M2"));
    }

    [Fact]
    public async Task ConcurrentReadersAndWriters_CompleteWithoutLosingRows()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();

        Task[] writers = Enumerable.Range(0, 3).Select(writer => Task.Run(async () =>
        {
            var candles = Enumerable.Range(0, 40)
                .Select(index => CreateCandle(SampleTimeUtc.AddMinutes(index), close: writer + index + 10m))
                .ToArray();
            await database.SaveCandlesAsync(7, 100 + writer, "TEST", candles);
        })).ToArray();
        Task[] readers = Enumerable.Range(0, 3).Select(readerId => Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 20; attempt++)
                await database.LoadCandlesAsync(7, 100 + readerId, "M1", SampleTimeUtc, SampleTimeUtc.AddHours(1));
        })).ToArray();

        await Task.WhenAll(writers.Concat(readers));

        for (long symbolId = 100; symbolId < 103; symbolId++)
        {
            var candles = await database.LoadCandlesAsync(7, symbolId, "M1", SampleTimeUtc, SampleTimeUtc.AddHours(1));
            Assert.Equal(40, candles.Count);
        }
    }

    private static CandleRow CreateCandle(DateTime timeUtc, decimal close = 10.5m) => new()
    {
        TimeUtc = timeUtc,
        Open = 10m,
        High = Math.Max(11m, close),
        Low = 9m,
        Close = close,
        TickVolume = 3
    };

    private static async Task CreateLegacyDatabaseAsync(string path, CandleRow candle)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var connection = await OpenDatabaseAsync(path);
        await ExecuteAsync(connection, """
            CREATE TABLE Candles (
                AccountId INTEGER NOT NULL,
                SymbolId INTEGER NOT NULL,
                SymbolName TEXT NOT NULL,
                Timeframe TEXT NOT NULL,
                TimeUtc TEXT NOT NULL,
                Open REAL NOT NULL,
                High REAL NOT NULL,
                Low REAL NOT NULL,
                Close REAL NOT NULL,
                TickVolume INTEGER NOT NULL,
                PRIMARY KEY (AccountId, SymbolId, Timeframe, TimeUtc)
            );
            CREATE INDEX IX_Candles_Symbol_Time ON Candles(SymbolId, TimeUtc);
            """);
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO Candles (AccountId, SymbolId, SymbolName, Timeframe, TimeUtc, Open, High, Low, Close, TickVolume)
            VALUES (7, 42, 'TEST', 'M1', $time, $open, $high, $low, $close, $volume);
            """;
        insert.Parameters.AddWithValue("$time", candle.TimeUtc.ToString("O"));
        insert.Parameters.AddWithValue("$open", (double)candle.Open);
        insert.Parameters.AddWithValue("$high", (double)candle.High);
        insert.Parameters.AddWithValue("$low", (double)candle.Low);
        insert.Parameters.AddWithValue("$close", (double)candle.Close);
        insert.Parameters.AddWithValue("$volume", candle.TickVolume);
        await insert.ExecuteNonQueryAsync();
    }

    private static async Task<SqliteConnection> OpenDatabaseAsync(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5
        }.ToString());
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<object?> ScalarAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync();
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private sealed class TestDataDirectory : IAsyncDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "GalileoTrading.Tests", Guid.NewGuid().ToString("N"));
        public string ExecutableDirectory => Path.Combine(Root, "application");
        public string LocalAppDataDirectory => Path.Combine(Root, "local");
        public string PreferredConfigPath => Path.Combine(ExecutableDirectory, "galileotrading.json");
        public string PreferredDatabasePath => Path.Combine(ExecutableDirectory, "galileotrading.db");

        public AppDataPathResolver CreateResolver(Func<string, bool>? directoryWritable = null) =>
            new(ExecutableDirectory, LocalAppDataDirectory, directoryWritable);

        public HistoryDatabase CreateDatabase() => new(CreateResolver());

        public ValueTask DisposeAsync()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
            return ValueTask.CompletedTask;
        }
    }
}
