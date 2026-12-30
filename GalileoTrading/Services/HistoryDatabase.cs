using Microsoft.Data.Sqlite;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class HistoryDatabase
{
    private const int CurrentSchemaVersion = 1;
    private const int BusyRetryCount = 3;
    private static readonly string[] SupportedTimeframeValues = ["M1", "M5", "M15", "M30", "H1", "H2", "H12", "D2", "W1", "MN1"];
    private static readonly HashSet<string> SupportedTimeframeSet = new(SupportedTimeframeValues, StringComparer.Ordinal);

    private readonly AppDataPaths _paths;
    private readonly string _connectionString;
    private readonly SemaphoreSlim _initializationGate = new(1, 1);
    private bool _initialized;

    public HistoryDatabase(AppDataPathResolver? pathResolver = null)
    {
        _paths = (pathResolver ?? new AppDataPathResolver()).ResolvePaths();
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _paths.DatabaseFilePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5
        }.ToString();
    }

    public string DatabasePath => _paths.DatabaseFilePath;

    public static IReadOnlyList<string> SupportedTimeframes { get; } = Array.AsReadOnly(SupportedTimeframeValues);

    public async Task InitializeAsync()
    {
        await _initializationGate.WaitAsync();
        try
        {
            if (_initialized)
                return;

            Directory.CreateDirectory(_paths.BaseDirectory);
            await RestorePreferredDatabaseIfNeededAsync();

            bool databaseExisted = File.Exists(DatabasePath);
            int existingVersion = await WithConnectionRetryAsync(connection => ReadUserVersionAsync(connection));
            if (existingVersion > CurrentSchemaVersion)
                throw new InvalidOperationException(
                    $"Databáze používá novější verzi schématu ({existingVersion}); aplikace podporuje nejvýše verzi {CurrentSchemaVersion}.");

            if (databaseExisted && existingVersion < CurrentSchemaVersion)
                await CreateMigrationBackupAsync(DatabasePath);

            await WithBusyRetryAsync(async () =>
            {
                await using var connection = new SqliteConnection(_connectionString);
                await connection.OpenAsync();
                await MigrateAsync(connection);
                await VerifyIntegrityAsync(connection);
                await VerifySchemaAsync(connection);

                await using var journalCommand = connection.CreateCommand();
                journalCommand.CommandText = "PRAGMA journal_mode = WAL;";
                string? journalMode = Convert.ToString(await journalCommand.ExecuteScalarAsync());
                if (!string.Equals(journalMode, "wal", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"SQLite WAL režim se nepodařilo zapnout (výsledek: {journalMode ?? "null"}).");
                return true;
            });

            _initialized = true;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"SQLite databázi '{DatabasePath}' se nepodařilo inicializovat: {exception.Message}", exception);
        }
        finally
        {
            _initializationGate.Release();
        }
    }

    public async Task<DateTime?> GetLatestCandleUtcAsync(long accountId, long symbolId, string timeframe)
    {
        ValidateTimeframe(timeframe);
        return await WithInitializedConnectionAsync<DateTime?>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT MAX(TimeUtc)
                FROM Candles
                WHERE AccountId = $account
                  AND SymbolId = $symbol
                  AND Timeframe = $timeframe;
                """;
            command.Parameters.AddWithValue("$account", accountId);
            command.Parameters.AddWithValue("$symbol", symbolId);
            command.Parameters.AddWithValue("$timeframe", timeframe);
            var value = await command.ExecuteScalarAsync();
            if (value is null || value is DBNull) return null;
            return DateTime.Parse((string)value, null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();
        });
    }

    public async Task<IReadOnlyList<CandleRow>> LoadCandlesAsync(
        long accountId,
        long symbolId,
        string timeframe,
        DateTime fromUtc,
        DateTime toUtc)
    {
        ValidateTimeframe(timeframe);
        return await WithInitializedConnectionAsync<IReadOnlyList<CandleRow>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT TimeUtc, Open, High, Low, Close, TickVolume
                FROM Candles
                WHERE AccountId = $account
                  AND SymbolId = $symbol
                  AND Timeframe = $timeframe
                  AND TimeUtc >= $from
                  AND TimeUtc <= $to
                ORDER BY TimeUtc;
                """;
            command.Parameters.AddWithValue("$account", accountId);
            command.Parameters.AddWithValue("$symbol", symbolId);
            command.Parameters.AddWithValue("$timeframe", timeframe);
            command.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
            command.Parameters.AddWithValue("$to", toUtc.ToString("O"));

            var result = new List<CandleRow>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                result.Add(new CandleRow
                {
                    TimeUtc = DateTime.Parse(reader.GetString(0), null, System.Globalization.DateTimeStyles.RoundtripKind),
                    Open = (decimal)reader.GetDouble(1),
                    High = (decimal)reader.GetDouble(2),
                    Low = (decimal)reader.GetDouble(3),
                    Close = (decimal)reader.GetDouble(4),
                    TickVolume = reader.GetInt64(5)
                });
            }
            return result;
        });
    }

    public async Task SaveCandlesAsync(
        long accountId,
        long symbolId,
        string symbolName,
        IEnumerable<CandleRow> candles,
        string timeframe = "M1")
    {
        ArgumentNullException.ThrowIfNull(candles);
        ValidateTimeframe(timeframe);
        CandleRow[] candleSnapshot = candles.ToArray();

        await WithInitializedConnectionAsync(async connection =>
        {
            await using var transaction = connection.BeginTransaction();
            foreach (var candle in candleSnapshot)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT OR REPLACE INTO Candles
                    (AccountId, SymbolId, SymbolName, Timeframe, TimeUtc, Open, High, Low, Close, TickVolume)
                    VALUES ($account, $symbol, $name, $timeframe, $time, $open, $high, $low, $close, $volume);
                    """;
                command.Parameters.AddWithValue("$account", accountId);
                command.Parameters.AddWithValue("$symbol", symbolId);
                command.Parameters.AddWithValue("$name", symbolName);
                command.Parameters.AddWithValue("$timeframe", timeframe);
                command.Parameters.AddWithValue("$time", candle.TimeUtc.ToString("O"));
                command.Parameters.AddWithValue("$open", (double)candle.Open);
                command.Parameters.AddWithValue("$high", (double)candle.High);
                command.Parameters.AddWithValue("$low", (double)candle.Low);
                command.Parameters.AddWithValue("$close", (double)candle.Close);
                command.Parameters.AddWithValue("$volume", candle.TickVolume);
                await command.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
            return true;
        });
    }

    public static bool IsSupportedTimeframe(string timeframe) =>
        !string.IsNullOrWhiteSpace(timeframe) && SupportedTimeframeSet.Contains(timeframe);

    private static void ValidateTimeframe(string timeframe)
    {
        if (!IsSupportedTimeframe(timeframe))
            throw new ArgumentOutOfRangeException(nameof(timeframe), timeframe,
                $"Nepodporovaný timeframe. Povolené hodnoty: {string.Join(", ", SupportedTimeframes)}.");
    }

    private async Task RestorePreferredDatabaseIfNeededAsync()
    {
        if (!_paths.UsesFallback || File.Exists(DatabasePath) || !File.Exists(_paths.PreferredDatabaseFilePath))
            return;

        string temporaryPath = DatabasePath + $".{Guid.NewGuid():N}.copy";
        try
        {
            await CreateSqliteSnapshotAsync(_paths.PreferredDatabaseFilePath, temporaryPath);
            File.Move(temporaryPath, DatabasePath);
        }
        catch (Exception exception)
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
            throw new InvalidOperationException(
                $"Existující databázi '{_paths.PreferredDatabaseFilePath}' se nepodařilo bezpečně zkopírovat do '{DatabasePath}'. Původní soubor zůstal zachován.",
                exception);
        }
    }

    private async Task CreateMigrationBackupAsync(string sourcePath)
    {
        string backupPath = sourcePath + $".backup-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{Guid.NewGuid():N}";
        try
        {
            await CreateSqliteSnapshotAsync(sourcePath, backupPath);
        }
        catch (Exception exception)
        {
            if (File.Exists(backupPath))
                File.Delete(backupPath);
            throw new InvalidOperationException(
                $"Před migrací se nepodařilo vytvořit a ověřit zálohu databáze '{sourcePath}'. Migrace nebyla provedena.",
                exception);
        }
    }

    private static async Task CreateSqliteSnapshotAsync(string sourcePath, string destinationPath)
    {
        try
        {
            await WithBusyRetryAsync(async () =>
            {
                var sourceBuilder = new SqliteConnectionStringBuilder
                {
                    DataSource = sourcePath,
                    Mode = SqliteOpenMode.ReadOnly,
                    DefaultTimeout = 5,
                    Pooling = false
                };
                var destinationBuilder = new SqliteConnectionStringBuilder
                {
                    DataSource = destinationPath,
                    Mode = SqliteOpenMode.ReadWriteCreate,
                    DefaultTimeout = 5,
                    Pooling = false
                };
                await using var source = new SqliteConnection(sourceBuilder.ToString());
                await source.OpenAsync();
                await VerifyIntegrityAsync(source);
                await using var destination = new SqliteConnection(destinationBuilder.ToString());
                await destination.OpenAsync();
                source.BackupDatabase(destination);
                await VerifyIntegrityAsync(destination);
                return true;
            });

            if (!File.Exists(destinationPath) || new FileInfo(destinationPath).Length == 0)
                throw new IOException("SQLite záloha nebyla vytvořena.");
            await VerifyDatabaseFileAsync(destinationPath);
        }
        catch
        {
            if (File.Exists(destinationPath))
                File.Delete(destinationPath);
            throw;
        }
    }

    private static async Task VerifyDatabaseFileAsync(string path)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            DefaultTimeout = 5,
            Pooling = false
        };
        await WithBusyRetryAsync(async () =>
        {
            await using var connection = new SqliteConnection(builder.ToString());
            await connection.OpenAsync();
            await VerifyIntegrityAsync(connection);
            return true;
        });
    }

    private static async Task MigrateAsync(SqliteConnection connection)
    {
        await using var transaction = connection.BeginTransaction();
        int version = await ReadUserVersionAsync(connection, transaction);
        if (version > CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"Databáze používá novější verzi schématu ({version}); aplikace podporuje nejvýše verzi {CurrentSchemaVersion}.");

        while (version < CurrentSchemaVersion)
        {
            switch (version)
            {
                case 0:
                    await ExecuteNonQueryAsync(connection, transaction, """
                        CREATE TABLE IF NOT EXISTS Candles (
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
                        CREATE INDEX IF NOT EXISTS IX_Candles_Symbol_Time ON Candles(SymbolId, TimeUtc);
                        PRAGMA user_version = 1;
                        """);
                    version = 1;
                    break;
                default:
                    throw new InvalidOperationException($"Pro schéma databáze verze {version} není definována migrace.");
            }
        }

        await VerifyIntegrityAsync(connection, transaction);
        await VerifySchemaAsync(connection, transaction);
        await transaction.CommitAsync();
    }

    private static async Task ExecuteNonQueryAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string sql)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> ReadUserVersionAsync(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    private static async Task VerifySchemaAsync(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        int version = await ReadUserVersionAsync(connection, transaction);
        if (version != CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"Po migraci byla očekávána verze schématu {CurrentSchemaVersion}, ale databáze uvádí {version}.");

        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var primaryKeyColumns = new SortedDictionary<int, string>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA table_info(Candles);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                string columnName = reader.GetString(1);
                columns.Add(columnName);
                int primaryKeyOrder = reader.GetInt32(5);
                if (primaryKeyOrder > 0)
                    primaryKeyColumns[primaryKeyOrder] = columnName;
            }
        }

        string[] requiredColumns = ["AccountId", "SymbolId", "SymbolName", "Timeframe", "TimeUtc", "Open", "High", "Low", "Close", "TickVolume"];
        string[] missing = requiredColumns.Where(column => !columns.Contains(column)).ToArray();
        if (missing.Length > 0)
            throw new InvalidOperationException($"Tabulka Candles nemá očekávané sloupce: {string.Join(", ", missing)}.");
        if (!primaryKeyColumns.Values.SequenceEqual(["AccountId", "SymbolId", "Timeframe", "TimeUtc"], StringComparer.Ordinal))
            throw new InvalidOperationException("Primární klíč tabulky Candles neodpovídá očekávanému klíči účtu, symbolu, timeframe a času.");

        bool indexExists = false;
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA index_list(Candles);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                indexExists |= string.Equals(reader.GetString(1), "IX_Candles_Symbol_Time", StringComparison.Ordinal);
        }
        if (!indexExists)
            throw new InvalidOperationException("Databáze neobsahuje očekávaný index IX_Candles_Symbol_Time.");

        var indexColumns = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA index_info(IX_Candles_Symbol_Time);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                indexColumns.Add(reader.GetString(2));
        }
        if (!indexColumns.SequenceEqual(["SymbolId", "TimeUtc"], StringComparer.Ordinal))
            throw new InvalidOperationException("Sloupce indexu IX_Candles_Symbol_Time neodpovídají očekávanému pořadí.");
    }

    private static async Task VerifyIntegrityAsync(SqliteConnection connection, SqliteTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA integrity_check;";
        var result = Convert.ToString(await command.ExecuteScalarAsync());
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"SQLite integrity_check selhal: {result ?? "bez výsledku"}.");
    }

    private async Task<T> WithInitializedConnectionAsync<T>(Func<SqliteConnection, Task<T>> operation)
    {
        if (!_initialized)
            throw new InvalidOperationException("Databáze nebyla inicializována. Nejprve zavolej InitializeAsync().");
        return await WithConnectionRetryAsync(operation);
    }

    private async Task<T> WithConnectionRetryAsync<T>(Func<SqliteConnection, Task<T>> operation) =>
        await WithBusyRetryAsync(async () =>
        {
            await using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            return await operation(connection);
        });

    private static async Task<T> WithBusyRetryAsync<T>(Func<Task<T>> operation)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (SqliteException exception) when (IsBusyOrLocked(exception) && attempt < BusyRetryCount)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100 * (attempt + 1)));
            }
        }
    }

    private static bool IsBusyOrLocked(SqliteException exception)
    {
        int primaryCode = exception.SqliteErrorCode & 0xFF;
        return primaryCode is 5 or 6;
    }
}
