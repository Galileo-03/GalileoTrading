using Microsoft.Data.Sqlite;
using System.Diagnostics;
using System.Text.Json;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

/// <summary>Range successfully requested from the history provider; it does not prove that every market minute had a bar.</summary>
public sealed record CandleCoverageRange(DateTime StartUtc, DateTime EndUtcExclusive);

public sealed class HistoryDatabase
{
    private const int CurrentSchemaVersion = 3;
    private const int BusyRetryCount = 3;
    private static readonly string[] SupportedTimeframeValues = ["M1", "M5", "M15", "M30", "H1", "H2", "H12", "D2", "W1", "MN1"];
    private static readonly HashSet<string> SupportedTimeframeSet = new(SupportedTimeframeValues, StringComparer.Ordinal);
    private static readonly JsonSerializerOptions SnapshotJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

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

            Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);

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

    public async Task<FinancialConditionSnapshotSaveResult> SaveInstrumentFinancialConditionSnapshotsAsync(
        IEnumerable<CTraderInstrumentFinancialMetadataSnapshot> snapshots)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        CTraderInstrumentFinancialMetadataSnapshot[] snapshotBatch = snapshots
            .Select(NormalizeFinancialConditionSnapshot)
            .ToArray();
        var instrumentKeys = new HashSet<(long AccountId, long SymbolId)>();
        foreach (CTraderInstrumentFinancialMetadataSnapshot snapshot in snapshotBatch)
        {
            if (snapshot.AccountId <= 0 || snapshot.SymbolId <= 0)
                throw new ArgumentOutOfRangeException(nameof(snapshots), "AccountId a SymbolId musí být kladná.");
            if (snapshot.SchemaVersion <= 0)
                throw new ArgumentOutOfRangeException(nameof(snapshots), "Verze schématu snapshotu musí být kladná.");
            if (snapshot.CapturedAtUtc == default)
                throw new ArgumentException("CapturedAtUtc snapshotu musí být nastaveno.", nameof(snapshots));
            if (!instrumentKeys.Add((snapshot.AccountId, snapshot.SymbolId)))
                throw new ArgumentException("Dávka obsahuje více snapshotů stejného AccountId a SymbolId.", nameof(snapshots));
        }

        if (snapshotBatch.Length == 0)
            return new FinancialConditionSnapshotSaveResult();

        return await WithInitializedConnectionAsync(async connection =>
        {
            await using var transaction = connection.BeginTransaction();
            int newSnapshotCount = 0;
            int reobservedSnapshotCount = 0;
            foreach (CTraderInstrumentFinancialMetadataSnapshot snapshot in snapshotBatch)
            {
                string fingerprint = FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(snapshot);
                string snapshotJson = JsonSerializer.Serialize(snapshot, SnapshotJsonOptions);
                long? latestSnapshotId = null;
                string? latestSnapshotJson = null;
                int? latestSnapshotSchemaVersion = null;
                string? latestCapturedUtc = null;
                string? latestObservedUtc = null;
                long latestObservationCount = 0;
                await using (var latestCommand = connection.CreateCommand())
                {
                    latestCommand.Transaction = transaction;
                    latestCommand.CommandText = """
                        SELECT SnapshotId, SnapshotJson, SnapshotSchemaVersion, CapturedAtUtc, LastObservedAtUtc, ObservationCount
                        FROM InstrumentFinancialConditionSnapshots
                        WHERE AccountId = $account AND SymbolId = $symbol
                        ORDER BY CapturedAtUtc DESC, SnapshotId DESC
                        LIMIT 1;
                        """;
                    latestCommand.Parameters.AddWithValue("$account", snapshot.AccountId);
                    latestCommand.Parameters.AddWithValue("$symbol", snapshot.SymbolId);
                    await using var reader = await latestCommand.ExecuteReaderAsync();
                    if (await reader.ReadAsync())
                    {
                        latestSnapshotId = reader.GetInt64(0);
                        latestSnapshotJson = reader.GetString(1);
                        latestSnapshotSchemaVersion = reader.GetInt32(2);
                        latestCapturedUtc = reader.GetString(3);
                        latestObservedUtc = reader.GetString(4);
                        latestObservationCount = reader.GetInt64(5);
                    }
                }

                CTraderInstrumentFinancialMetadataSnapshot? latestSnapshot = null;
                DateTimeOffset? previousObservedAtUtc = null;
                bool jsonDeserializationFailed = false;
                if (latestSnapshotId.HasValue)
                {
                    try
                    {
                        CTraderInstrumentFinancialMetadataSnapshot? deserializedSnapshot =
                            JsonSerializer.Deserialize<CTraderInstrumentFinancialMetadataSnapshot>(
                                latestSnapshotJson!, SnapshotJsonOptions);
                        latestSnapshot = deserializedSnapshot;
                    }
                    catch (JsonException exception)
                    {
                        jsonDeserializationFailed = true;
                        Trace.TraceWarning(
                            "Financial snapshot deduplication skipped: AccountId={0}, SymbolId={1}, SnapshotId={2}, reason={3}.",
                            snapshot.AccountId, snapshot.SymbolId, latestSnapshotId.Value, exception.GetType().Name);
                    }

                    if (latestSnapshot is null)
                    {
                        if (!jsonDeserializationFailed)
                            Trace.TraceWarning(
                                "Financial snapshot deduplication skipped: AccountId={0}, SymbolId={1}, SnapshotId={2}, reason=historical data validation.",
                                snapshot.AccountId, snapshot.SymbolId, latestSnapshotId.Value);
                    }
                    else
                    {
                        try
                        {
                            ValidateHistoricalSnapshotForDeduplication(
                                latestSnapshot, snapshot.AccountId, snapshot.SymbolId, latestSnapshotSchemaVersion!.Value,
                                latestCapturedUtc!,
                                latestObservedUtc!, latestObservationCount);
                            previousObservedAtUtc = ParseUtcTimestamp(latestObservedUtc!);
                        }
                        catch (InvalidDataException exception)
                        {
                            latestSnapshot = null;
                            Trace.TraceWarning(
                                "Financial snapshot deduplication skipped: AccountId={0}, SymbolId={1}, SnapshotId={2}, reason={3}.",
                                snapshot.AccountId, snapshot.SymbolId, latestSnapshotId.Value, exception.GetType().Name);
                        }
                        catch (FormatException exception)
                        {
                            latestSnapshot = null;
                            Trace.TraceWarning(
                                "Financial snapshot deduplication skipped: AccountId={0}, SymbolId={1}, SnapshotId={2}, reason={3}.",
                                snapshot.AccountId, snapshot.SymbolId, latestSnapshotId.Value, exception.GetType().Name);
                        }
                    }
                }

                if (latestSnapshotId.HasValue && latestSnapshot is not null &&
                    string.Equals(
                        FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(latestSnapshot),
                        fingerprint,
                        StringComparison.Ordinal))
                {
                    DateTimeOffset lastObservedAtUtc = snapshot.CapturedAtUtc > previousObservedAtUtc!.Value
                        ? snapshot.CapturedAtUtc
                        : previousObservedAtUtc.Value;
                    await using var updateCommand = connection.CreateCommand();
                    updateCommand.Transaction = transaction;
                    updateCommand.CommandText = """
                        UPDATE InstrumentFinancialConditionSnapshots
                        SET LastObservedAtUtc = $lastObserved, ObservationCount = $count
                        WHERE SnapshotId = $snapshotId;
                        """;
                    updateCommand.Parameters.AddWithValue("$lastObserved", lastObservedAtUtc.ToString("O"));
                    updateCommand.Parameters.AddWithValue("$count", checked(latestObservationCount + 1));
                    updateCommand.Parameters.AddWithValue("$snapshotId", latestSnapshotId.Value);
                    await updateCommand.ExecuteNonQueryAsync();
                    reobservedSnapshotCount++;
                    continue;
                }

                await using var insertCommand = connection.CreateCommand();
                insertCommand.Transaction = transaction;
                insertCommand.CommandText = """
                    INSERT INTO InstrumentFinancialConditionSnapshots
                    (AccountId, SymbolId, SnapshotSchemaVersion, Fingerprint, CapturedAtUtc,
                     LastObservedAtUtc, ObservationCount, SnapshotJson)
                    VALUES ($account, $symbol, $schemaVersion, $fingerprint, $captured, $observed, 1, $json);
                    """;
                insertCommand.Parameters.AddWithValue("$account", snapshot.AccountId);
                insertCommand.Parameters.AddWithValue("$symbol", snapshot.SymbolId);
                insertCommand.Parameters.AddWithValue("$schemaVersion", snapshot.SchemaVersion);
                insertCommand.Parameters.AddWithValue("$fingerprint", fingerprint);
                insertCommand.Parameters.AddWithValue("$captured", snapshot.CapturedAtUtc.ToString("O"));
                insertCommand.Parameters.AddWithValue("$observed", snapshot.CapturedAtUtc.ToString("O"));
                insertCommand.Parameters.AddWithValue("$json", snapshotJson);
                await insertCommand.ExecuteNonQueryAsync();
                newSnapshotCount++;
            }

            await transaction.CommitAsync();
            return new FinancialConditionSnapshotSaveResult
            {
                NewSnapshotCount = newSnapshotCount,
                ReobservedSnapshotCount = reobservedSnapshotCount
            };
        });
    }

    public static async Task<FinancialConditionSnapshotAuditDatabaseData> ReadFinancialConditionSnapshotAuditDataAsync(
        string databasePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        string fullDatabasePath = Path.GetFullPath(databasePath);
        if (!File.Exists(fullDatabasePath))
            throw new FileNotFoundException("SQLite databáze finančních snapshotů nebyla nalezena.", fullDatabasePath);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = fullDatabasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Private,
            DefaultTimeout = 5,
            Pooling = false
        };
        await using var connection = new SqliteConnection(builder.ToString());
        await connection.OpenAsync(cancellationToken);
        await using (var queryOnlyCommand = connection.CreateCommand())
        {
            queryOnlyCommand.CommandText = "PRAGMA query_only = ON;";
            await queryOnlyCommand.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var transaction = connection.BeginTransaction(deferred: true);
        int schemaVersion;
        await using (var versionCommand = connection.CreateCommand())
        {
            versionCommand.Transaction = transaction;
            versionCommand.CommandText = "PRAGMA user_version;";
            schemaVersion = Convert.ToInt32(await versionCommand.ExecuteScalarAsync(cancellationToken));
        }
        if (schemaVersion < CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"SQLite schéma verze {schemaVersion} neobsahuje ověřitelnou historii finančních snapshotů (vyžadována verze {CurrentSchemaVersion}). Audit databázi nemění.");

        long databaseRowCount;
        await using (var countCommand = connection.CreateCommand())
        {
            countCommand.Transaction = transaction;
            countCommand.CommandText = "SELECT COUNT(*) FROM InstrumentFinancialConditionSnapshots;";
            databaseRowCount = Convert.ToInt64(await countCommand.ExecuteScalarAsync(cancellationToken));
        }

        var rows = new List<FinancialConditionSnapshotAuditStoredRow>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                SELECT CAST(SnapshotId AS TEXT), CAST(AccountId AS TEXT), CAST(SymbolId AS TEXT),
                       CAST(SnapshotSchemaVersion AS TEXT), CAST(Fingerprint AS TEXT),
                       CAST(CapturedAtUtc AS TEXT), CAST(LastObservedAtUtc AS TEXT),
                       CAST(ObservationCount AS TEXT), CAST(SnapshotJson AS TEXT)
                FROM InstrumentFinancialConditionSnapshots
                ORDER BY AccountId, SymbolId, CapturedAtUtc, SnapshotId;
                """;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                string? snapshotIdRaw = ReadNullableText(reader, 0);
                string? accountIdRaw = ReadNullableText(reader, 1);
                string? symbolIdRaw = ReadNullableText(reader, 2);
                string? schemaVersionRaw = ReadNullableText(reader, 3);
                string? observationCountRaw = ReadNullableText(reader, 7);
                rows.Add(new FinancialConditionSnapshotAuditStoredRow
                {
                    SnapshotIdRaw = snapshotIdRaw,
                    SnapshotId = ParseNullableInt64(snapshotIdRaw),
                    AccountIdRaw = accountIdRaw,
                    AccountId = ParseNullableInt64(accountIdRaw),
                    SymbolIdRaw = symbolIdRaw,
                    SymbolId = ParseNullableInt64(symbolIdRaw),
                    SnapshotSchemaVersionRaw = schemaVersionRaw,
                    SnapshotSchemaVersion = ParseNullableInt32(schemaVersionRaw),
                    Fingerprint = ReadNullableText(reader, 4),
                    CapturedAtUtcRaw = ReadNullableText(reader, 5),
                    LastObservedAtUtcRaw = ReadNullableText(reader, 6),
                    ObservationCountRaw = observationCountRaw,
                    ObservationCount = ParseNullableInt64(observationCountRaw),
                    SnapshotJson = ReadNullableText(reader, 8) ?? ""
                });
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new FinancialConditionSnapshotAuditDatabaseData
        {
            DatabaseSchemaVersion = schemaVersion,
            DatabaseRowCount = databaseRowCount,
            Rows = rows
        };
    }

    public async Task<IReadOnlyList<InstrumentFinancialConditionSnapshotRecord>> LoadInstrumentFinancialConditionSnapshotsAsync(
        long accountId,
        long symbolId)
    {
        ValidateFinancialConditionIdentity(accountId, symbolId);
        return await WithInitializedConnectionAsync<IReadOnlyList<InstrumentFinancialConditionSnapshotRecord>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT SnapshotId, AccountId, SymbolId, Fingerprint, CapturedAtUtc,
                       LastObservedAtUtc, ObservationCount, SnapshotJson
                FROM InstrumentFinancialConditionSnapshots
                WHERE AccountId = $account AND SymbolId = $symbol
                ORDER BY CapturedAtUtc, SnapshotId;
                """;
            command.Parameters.AddWithValue("$account", accountId);
            command.Parameters.AddWithValue("$symbol", symbolId);
            var snapshots = new List<InstrumentFinancialConditionSnapshotRecord>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                CTraderInstrumentFinancialMetadataSnapshot snapshot =
                    JsonSerializer.Deserialize<CTraderInstrumentFinancialMetadataSnapshot>(reader.GetString(7), SnapshotJsonOptions)
                    ?? throw new InvalidDataException("SQLite obsahuje prázdný JSON snapshot finančních podmínek.");
                snapshots.Add(new InstrumentFinancialConditionSnapshotRecord
                {
                    SnapshotId = reader.GetInt64(0),
                    AccountId = reader.GetInt64(1),
                    SymbolId = reader.GetInt64(2),
                    Fingerprint = reader.GetString(3),
                    CapturedAtUtc = ParseUtcTimestamp(reader.GetString(4)),
                    LastObservedAtUtc = ParseUtcTimestamp(reader.GetString(5)),
                    ObservationCount = reader.GetInt64(6),
                    Snapshot = snapshot
                });
            }
            return snapshots;
        });
    }

    public async Task<InstrumentFinancialConditionSnapshotHistorySummary> GetInstrumentFinancialConditionSnapshotHistorySummaryAsync(
        long accountId,
        long symbolId)
    {
        ValidateFinancialConditionIdentity(accountId, symbolId);
        return await WithInitializedConnectionAsync(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT COUNT(*), COALESCE(SUM(ObservationCount), 0), MAX(CapturedAtUtc), MAX(LastObservedAtUtc)
                FROM InstrumentFinancialConditionSnapshots
                WHERE AccountId = $account AND SymbolId = $symbol;
                """;
            command.Parameters.AddWithValue("$account", accountId);
            command.Parameters.AddWithValue("$symbol", symbolId);
            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
                throw new InvalidDataException("SQLite nevrátil souhrn historie finančních snapshotů.");
            return new InstrumentFinancialConditionSnapshotHistorySummary
            {
                AccountId = accountId,
                SymbolId = symbolId,
                SnapshotCount = reader.GetInt32(0),
                TotalObservationCount = reader.GetInt64(1),
                LatestCapturedAtUtc = reader.IsDBNull(2) ? null : ParseUtcTimestamp(reader.GetString(2)),
                LastObservedAtUtc = reader.IsDBNull(3) ? null : ParseUtcTimestamp(reader.GetString(3))
            };
        });
    }

    public async Task<IReadOnlyList<CandleCoverageRange>> LoadCandleCoverageAsync(
        long accountId,
        long symbolId,
        string timeframe,
        DateTime fromUtc,
        DateTime toUtcExclusive)
    {
        ValidateTimeframe(timeframe);
        ValidateCoverageRange(fromUtc, toUtcExclusive);
        return await WithInitializedConnectionAsync<IReadOnlyList<CandleCoverageRange>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT FromUtc, ToUtcExclusive
                FROM CandleCoverage
                WHERE AccountId = $account
                  AND SymbolId = $symbol
                  AND Timeframe = $timeframe
                  AND ToUtcExclusive > $from
                  AND FromUtc < $to
                ORDER BY FromUtc;
                """;
            command.Parameters.AddWithValue("$account", accountId);
            command.Parameters.AddWithValue("$symbol", symbolId);
            command.Parameters.AddWithValue("$timeframe", timeframe);
            command.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
            command.Parameters.AddWithValue("$to", toUtcExclusive.ToString("O"));

            var ranges = new List<CandleCoverageRange>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                ranges.Add(new CandleCoverageRange(
                    DateTime.Parse(reader.GetString(0), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime(),
                    DateTime.Parse(reader.GetString(1), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime()));
            return ranges;
        });
    }

    public async Task SaveCandlesAndCoverageAsync(
        long accountId,
        long symbolId,
        string symbolName,
        IEnumerable<CandleRow> candles,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        string timeframe = "M1")
    {
        ArgumentNullException.ThrowIfNull(candles);
        ValidateTimeframe(timeframe);
        ValidateCoverageRange(fromUtc, toUtcExclusive);
        CandleRow[] candleSnapshot = DeduplicateAndValidateCandles(candles, fromUtc, toUtcExclusive);

        await WithInitializedConnectionAsync(async connection =>
        {
            await using var transaction = connection.BeginTransaction();
            var existingByTime = new Dictionary<DateTime, CandleRow>();
            await using (var readCommand = connection.CreateCommand())
            {
                readCommand.Transaction = transaction;
                readCommand.CommandText = """
                    SELECT TimeUtc, Open, High, Low, Close, TickVolume
                    FROM Candles
                    WHERE AccountId = $account
                      AND SymbolId = $symbol
                      AND Timeframe = $timeframe
                      AND TimeUtc >= $from
                      AND TimeUtc < $to;
                    """;
                readCommand.Parameters.AddWithValue("$account", accountId);
                readCommand.Parameters.AddWithValue("$symbol", symbolId);
                readCommand.Parameters.AddWithValue("$timeframe", timeframe);
                readCommand.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
                readCommand.Parameters.AddWithValue("$to", toUtcExclusive.ToString("O"));
                await using var reader = await readCommand.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    var existing = new CandleRow
                    {
                        TimeUtc = DateTime.Parse(reader.GetString(0), null, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime(),
                        Open = (decimal)reader.GetDouble(1),
                        High = (decimal)reader.GetDouble(2),
                        Low = (decimal)reader.GetDouble(3),
                        Close = (decimal)reader.GetDouble(4),
                        TickVolume = reader.GetInt64(5)
                    };
                    existingByTime.Add(existing.TimeUtc, existing);
                }
            }

            foreach (var candle in candleSnapshot)
            {
                if (existingByTime.TryGetValue(candle.TimeUtc, out var existing) && !CandlesMatch(existing, candle))
                    throw new InvalidOperationException(
                        $"Historická svíčka {symbolName} {candle.TimeUtc:O} v SQLite koliduje s novou odpovědí cTraderu; cache nebyla změněna.");
            }

            foreach (var candle in candleSnapshot)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT OR IGNORE INTO Candles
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

            await using (var coverageCommand = connection.CreateCommand())
            {
                coverageCommand.Transaction = transaction;
                coverageCommand.CommandText = """
                    INSERT OR IGNORE INTO CandleCoverage
                    (AccountId, SymbolId, Timeframe, FromUtc, ToUtcExclusive)
                    VALUES ($account, $symbol, $timeframe, $from, $to);
                    """;
                coverageCommand.Parameters.AddWithValue("$account", accountId);
                coverageCommand.Parameters.AddWithValue("$symbol", symbolId);
                coverageCommand.Parameters.AddWithValue("$timeframe", timeframe);
                coverageCommand.Parameters.AddWithValue("$from", fromUtc.ToString("O"));
                coverageCommand.Parameters.AddWithValue("$to", toUtcExclusive.ToString("O"));
                await coverageCommand.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
            return true;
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
                case 1:
                    await ExecuteNonQueryAsync(connection, transaction, """
                        CREATE TABLE IF NOT EXISTS CandleCoverage (
                            AccountId INTEGER NOT NULL,
                            SymbolId INTEGER NOT NULL,
                            Timeframe TEXT NOT NULL,
                            FromUtc TEXT NOT NULL,
                            ToUtcExclusive TEXT NOT NULL,
                            PRIMARY KEY (AccountId, SymbolId, Timeframe, FromUtc, ToUtcExclusive),
                            CHECK (FromUtc < ToUtcExclusive)
                        );
                        CREATE INDEX IF NOT EXISTS IX_CandleCoverage_Symbol_Time
                            ON CandleCoverage(AccountId, SymbolId, Timeframe, FromUtc, ToUtcExclusive);
                        PRAGMA user_version = 2;
                        """);
                    version = 2;
                    break;
                case 2:
                    await ExecuteNonQueryAsync(connection, transaction, """
                        CREATE TABLE IF NOT EXISTS InstrumentFinancialConditionSnapshots (
                            SnapshotId INTEGER PRIMARY KEY AUTOINCREMENT,
                            AccountId INTEGER NOT NULL,
                            SymbolId INTEGER NOT NULL,
                            SnapshotSchemaVersion INTEGER NOT NULL,
                            Fingerprint TEXT NOT NULL,
                            CapturedAtUtc TEXT NOT NULL,
                            LastObservedAtUtc TEXT NOT NULL,
                            ObservationCount INTEGER NOT NULL CHECK (ObservationCount > 0),
                            SnapshotJson TEXT NOT NULL
                        );
                        CREATE INDEX IF NOT EXISTS IX_InstrumentFinancialConditionSnapshots_AccountSymbolCaptured
                            ON InstrumentFinancialConditionSnapshots(AccountId, SymbolId, CapturedAtUtc);
                        PRAGMA user_version = 3;
                        """);
                    version = 3;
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

        var coverageColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var coveragePrimaryKeyColumns = new SortedDictionary<int, string>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA table_info(CandleCoverage);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                coverageColumns.Add(reader.GetString(1));
                int primaryKeyOrder = reader.GetInt32(5);
                if (primaryKeyOrder > 0)
                    coveragePrimaryKeyColumns[primaryKeyOrder] = reader.GetString(1);
            }
        }
        string[] requiredCoverageColumns = ["AccountId", "SymbolId", "Timeframe", "FromUtc", "ToUtcExclusive"];
        if (requiredCoverageColumns.Any(column => !coverageColumns.Contains(column)) ||
            !coveragePrimaryKeyColumns.Values.SequenceEqual(requiredCoverageColumns, StringComparer.Ordinal))
            throw new InvalidOperationException("Tabulka CandleCoverage nemá očekávaná pole nebo primární klíč.");

        bool coverageIndexExists = false;
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA index_list(CandleCoverage);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                coverageIndexExists |= string.Equals(reader.GetString(1), "IX_CandleCoverage_Symbol_Time", StringComparison.Ordinal);
        }
        if (!coverageIndexExists)
            throw new InvalidOperationException("Databáze neobsahuje očekávaný index IX_CandleCoverage_Symbol_Time.");

        var snapshotColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var snapshotPrimaryKeyColumns = new SortedDictionary<int, string>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA table_info(InstrumentFinancialConditionSnapshots);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                snapshotColumns.Add(reader.GetString(1));
                int primaryKeyOrder = reader.GetInt32(5);
                if (primaryKeyOrder > 0)
                    snapshotPrimaryKeyColumns[primaryKeyOrder] = reader.GetString(1);
            }
        }
        string[] requiredSnapshotColumns =
        [
            "SnapshotId", "AccountId", "SymbolId", "SnapshotSchemaVersion", "Fingerprint",
            "CapturedAtUtc", "LastObservedAtUtc", "ObservationCount", "SnapshotJson"
        ];
        if (requiredSnapshotColumns.Any(column => !snapshotColumns.Contains(column)) ||
            !snapshotPrimaryKeyColumns.Values.SequenceEqual(["SnapshotId"], StringComparer.Ordinal))
            throw new InvalidOperationException("Tabulka InstrumentFinancialConditionSnapshots nemá očekávaná pole nebo primární klíč.");

        bool snapshotIndexExists = false;
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA index_list(InstrumentFinancialConditionSnapshots);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                snapshotIndexExists |= string.Equals(reader.GetString(1),
                    "IX_InstrumentFinancialConditionSnapshots_AccountSymbolCaptured", StringComparison.Ordinal);
        }
        if (!snapshotIndexExists)
            throw new InvalidOperationException("Databáze neobsahuje index finančních snapshotů podle účtu, symbolu a času.");

        var snapshotIndexColumns = new List<string>();
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "PRAGMA index_info(IX_InstrumentFinancialConditionSnapshots_AccountSymbolCaptured);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                snapshotIndexColumns.Add(reader.GetString(2));
        }
        if (!snapshotIndexColumns.SequenceEqual(["AccountId", "SymbolId", "CapturedAtUtc"], StringComparer.Ordinal))
            throw new InvalidOperationException("Sloupce indexu finančních snapshotů nemají očekávané pořadí.");
    }

    private static CTraderInstrumentFinancialMetadataSnapshot NormalizeFinancialConditionSnapshot(
        CTraderInstrumentFinancialMetadataSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        InstrumentFinancialMetadata? otherMetadata = snapshot.OtherInstrumentMetadata;
        if (otherMetadata?.TradingCalendar is { } calendar)
        {
            otherMetadata = otherMetadata with
            {
                TradingCalendar = calendar with
                {
                    CapturedAtUtc = DateTime.SpecifyKind(calendar.CapturedAtUtc, DateTimeKind.Utc)
                }
            };
        }
        return snapshot with
        {
            CapturedAtUtc = snapshot.CapturedAtUtc.ToUniversalTime(),
            OtherInstrumentMetadata = otherMetadata
        };
    }

    private static string? ReadNullableText(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : Convert.ToString(reader.GetValue(ordinal), System.Globalization.CultureInfo.InvariantCulture);

    private static long? ParseNullableInt64(string? value) =>
        long.TryParse(value, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out long parsed) ? parsed : null;

    private static int? ParseNullableInt32(string? value) =>
        int.TryParse(value, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out int parsed) ? parsed : null;

    private static DateTimeOffset ParseUtcTimestamp(string value) => DateTimeOffset.Parse(
        value, System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();

    private static void ValidateHistoricalSnapshotForDeduplication(
        CTraderInstrumentFinancialMetadataSnapshot snapshot,
        long accountId,
        long symbolId,
        int storedSchemaVersion,
        string capturedAtUtc,
        string lastObservedAtUtc,
        long observationCount)
    {
        if (snapshot.AccountId != accountId || snapshot.SymbolId != symbolId ||
            snapshot.SchemaVersion <= 0 || snapshot.SchemaVersion != storedSchemaVersion ||
            snapshot.CapturedAtUtc == default || string.IsNullOrWhiteSpace(snapshot.InstrumentCode) ||
            string.IsNullOrWhiteSpace(snapshot.AccountCurrency) || observationCount <= 0)
            throw new InvalidDataException("Historický snapshot neprošel validací identity, schématu nebo počtu pozorování.");

        DateTimeOffset storedCapturedAtUtc = ParseUtcTimestamp(capturedAtUtc);
        DateTimeOffset storedLastObservedAtUtc = ParseUtcTimestamp(lastObservedAtUtc);
        if (snapshot.CapturedAtUtc.ToUniversalTime() != storedCapturedAtUtc ||
            storedLastObservedAtUtc < storedCapturedAtUtc)
            throw new InvalidDataException("Historický snapshot neodpovídá uloženým časům zachycení a pozorování.");
    }

    private static void ValidateFinancialConditionIdentity(long accountId, long symbolId)
    {
        if (accountId <= 0)
            throw new ArgumentOutOfRangeException(nameof(accountId));
        if (symbolId <= 0)
            throw new ArgumentOutOfRangeException(nameof(symbolId));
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

    private static void ValidateCoverageRange(DateTime fromUtc, DateTime toUtcExclusive)
    {
        if (fromUtc.Kind != DateTimeKind.Utc || toUtcExclusive.Kind != DateTimeKind.Utc ||
            fromUtc.Ticks % TimeSpan.TicksPerMinute != 0 ||
            toUtcExclusive.Ticks % TimeSpan.TicksPerMinute != 0 || toUtcExclusive <= fromUtc)
            throw new ArgumentException("FX cache interval musí být neprázdný, UTC a zarovnaný na celé M1 minuty.");
    }

    private static CandleRow[] DeduplicateAndValidateCandles(
        IEnumerable<CandleRow> candles, DateTime fromUtc, DateTime toUtcExclusive)
    {
        var unique = new Dictionary<DateTime, CandleRow>();
        foreach (var candle in candles)
        {
            ArgumentNullException.ThrowIfNull(candle);
            if (candle.TimeUtc.Kind != DateTimeKind.Utc ||
                candle.TimeUtc.Ticks % TimeSpan.TicksPerMinute != 0 ||
                candle.TimeUtc < fromUtc || candle.TimeUtc >= toUtcExclusive ||
                candle.Open <= 0m || candle.High < candle.Low || candle.High < candle.Open ||
                candle.High < candle.Close || candle.Low > candle.Open || candle.Low > candle.Close)
                throw new InvalidOperationException($"FX cache obsahuje neplatnou nebo interval přesahující M1 svíčku {candle.TimeUtc:O}.");

            if (unique.TryGetValue(candle.TimeUtc, out var duplicate) && !CandlesMatch(duplicate, candle))
                throw new InvalidOperationException($"FX odpověď obsahuje konfliktní duplicitní svíčku {candle.TimeUtc:O}.");
            unique[candle.TimeUtc] = candle;
        }
        return unique.Values.OrderBy(candle => candle.TimeUtc).ToArray();
    }

    private static bool CandlesMatch(CandleRow first, CandleRow second) =>
        first.TimeUtc == second.TimeUtc &&
        first.Open == second.Open && first.High == second.High && first.Low == second.Low &&
        first.Close == second.Close && first.TickVolume == second.TickVolume;
}
