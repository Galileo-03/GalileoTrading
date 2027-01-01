using System.Security.AccessControl;
using System.Text.Json;
using GalileoTrading;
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
        Assert.Equal(3, Convert.ToInt32(await ScalarAsync(connection, "PRAGMA user_version;")));
        Assert.Equal("ok", Convert.ToString(await ScalarAsync(connection, "PRAGMA integrity_check;")));
        Assert.Equal("wal", Convert.ToString(await ScalarAsync(connection, "PRAGMA journal_mode;")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Candles';")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'index' AND name = 'IX_Candles_Symbol_Time';")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'CandleCoverage';")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(connection,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'InstrumentFinancialConditionSnapshots';")));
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
        Assert.Equal(3, Convert.ToInt32(await ScalarAsync(connection, "PRAGMA user_version;")));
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
        Assert.Equal(3, Convert.ToInt32(await ScalarAsync(connection, "PRAGMA user_version;")));
        Assert.Contains(Directory.GetFiles(directory.ExecutableDirectory), file => file.Contains(".backup-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InitializeAsync_MigratesVersionOneAndPreservesSavedCandles()
    {
        await using var directory = new TestDataDirectory();
        string path = directory.PreferredDatabasePath;
        await CreateLegacyDatabaseAsync(path, CreateCandle(SampleTimeUtc));
        await using (var connection = await OpenDatabaseAsync(path))
            await ExecuteAsync(connection, "PRAGMA user_version = 1;");
        var database = directory.CreateDatabase();

        await database.InitializeAsync();

        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
        await using var migrated = await OpenDatabaseAsync(path);
        Assert.Equal(3, Convert.ToInt32(await ScalarAsync(migrated, "PRAGMA user_version;")));
        Assert.Equal(1L, Convert.ToInt64(await ScalarAsync(migrated,
            "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'CandleCoverage';")));
    }

    [Fact]
    public async Task InitializeAsync_MigratesVersionTwoAndPreservesExistingHistory()
    {
        await using var directory = new TestDataDirectory();
        string path = directory.PreferredDatabasePath;
        await CreateLegacyDatabaseAsync(path, CreateCandle(SampleTimeUtc));
        DateTime from = SampleTimeUtc;
        DateTime to = from.AddMinutes(2);
        await using (var connection = await OpenDatabaseAsync(path))
        {
            await ExecuteAsync(connection, """
                CREATE TABLE CandleCoverage (
                    AccountId INTEGER NOT NULL,
                    SymbolId INTEGER NOT NULL,
                    Timeframe TEXT NOT NULL,
                    FromUtc TEXT NOT NULL,
                    ToUtcExclusive TEXT NOT NULL,
                    PRIMARY KEY (AccountId, SymbolId, Timeframe, FromUtc, ToUtcExclusive),
                    CHECK (FromUtc < ToUtcExclusive)
                );
                CREATE INDEX IX_CandleCoverage_Symbol_Time
                    ON CandleCoverage(AccountId, SymbolId, Timeframe, FromUtc, ToUtcExclusive);
                PRAGMA user_version = 2;
                """);
            await using var coverageCommand = connection.CreateCommand();
            coverageCommand.CommandText = """
                INSERT INTO CandleCoverage (AccountId, SymbolId, Timeframe, FromUtc, ToUtcExclusive)
                VALUES (7, 42, 'M1', $from, $to);
                """;
            coverageCommand.Parameters.AddWithValue("$from", from.ToString("O"));
            coverageCommand.Parameters.AddWithValue("$to", to.ToString("O"));
            await coverageCommand.ExecuteNonQueryAsync();
        }
        var database = directory.CreateDatabase();

        await database.InitializeAsync();

        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", from, to));
        Assert.Single(await database.LoadCandleCoverageAsync(7, 42, "M1", from, to));
        await using var migrated = await OpenDatabaseAsync(path);
        Assert.Equal(3, Convert.ToInt32(await ScalarAsync(migrated, "PRAGMA user_version;")));
        Assert.Equal(0L, Convert.ToInt64(await ScalarAsync(migrated,
            "SELECT COUNT(*) FROM InstrumentFinancialConditionSnapshots;")));
        Assert.Equal("ok", Convert.ToString(await ScalarAsync(migrated, "PRAGMA integrity_check;")));
    }

    [Fact]
    public async Task FinancialConditionSnapshots_PreserveRawNullAndDecodedValuesInUtc()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset captured = new(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(-5));
        CTraderInstrumentFinancialMetadataSnapshot snapshot = CreateFinancialSnapshot(capturedAtUtc: captured);

        FinancialConditionSnapshotSaveResult saved =
            await database.SaveInstrumentFinancialConditionSnapshotsAsync([snapshot]);
        InstrumentFinancialConditionSnapshotRecord loaded = Assert.Single(
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(snapshot.AccountId, snapshot.SymbolId));

        Assert.Equal(1, saved.NewSnapshotCount);
        Assert.Equal(0, saved.ReobservedSnapshotCount);
        Assert.Equal(captured.ToUniversalTime(), loaded.CapturedAtUtc);
        Assert.Equal(captured.ToUniversalTime(), loaded.Snapshot.CapturedAtUtc);
        Assert.Equal(12_345_678L, loaded.Snapshot.PreciseTradingCommissionRateRaw);
        Assert.Equal(0.12345678m, loaded.Snapshot.PreciseTradingCommissionRateDecoded);
        Assert.Equal(0L, loaded.Snapshot.CommissionBaseRaw);
        Assert.Null(loaded.Snapshot.PnlConversionFeeRateRaw);
        Assert.Null(loaded.Snapshot.PnlConversionFeeRateFraction);
        Assert.Equal(0L, loaded.Snapshot.BaseAsset.AssetId);
        Assert.Null(loaded.Snapshot.QuoteAsset.AssetId);
        Assert.Equal(0m, loaded.Snapshot.MinVolumeApiUnits);
        Assert.Null(loaded.Snapshot.MaxVolumeApiUnits);
    }

    [Fact]
    public async Task FinancialConditionSnapshots_DeduplicateUnchangedMetadataAndTrackLastObservation()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset firstObserved = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        DateTimeOffset observedAgain = firstObserved.AddDays(1);
        CTraderInstrumentFinancialMetadataSnapshot first = CreateFinancialSnapshot(firstObserved);
        CTraderInstrumentFinancialMetadataSnapshot sameValuesLater = CreateFinancialSnapshot(observedAgain);

        FinancialConditionSnapshotSaveResult firstSave =
            await database.SaveInstrumentFinancialConditionSnapshotsAsync([first]);
        FinancialConditionSnapshotSaveResult secondSave =
            await database.SaveInstrumentFinancialConditionSnapshotsAsync([sameValuesLater]);
        InstrumentFinancialConditionSnapshotRecord stored = Assert.Single(
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(first.AccountId, first.SymbolId));
        InstrumentFinancialConditionSnapshotHistorySummary summary =
            await database.GetInstrumentFinancialConditionSnapshotHistorySummaryAsync(first.AccountId, first.SymbolId);

        Assert.Equal(1, firstSave.NewSnapshotCount);
        Assert.Equal(1, secondSave.ReobservedSnapshotCount);
        Assert.Equal(firstObserved, stored.CapturedAtUtc);
        Assert.Equal(observedAgain, stored.LastObservedAtUtc);
        Assert.Equal(2, stored.ObservationCount);
        Assert.Equal(1, summary.SnapshotCount);
        Assert.Equal(2, summary.TotalObservationCount);
        Assert.Equal(firstObserved, summary.LatestCapturedAtUtc);
        Assert.Equal(observedAgain, summary.LastObservedAtUtc);
    }

    [Fact]
    public async Task FinancialConditionSnapshots_KeepChangedValuesAndAccountSymbolHistoriesSeparate()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset firstAt = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot first = CreateFinancialSnapshot(firstAt);
        CTraderInstrumentFinancialMetadataSnapshot changed = CreateFinancialSnapshot(firstAt.AddHours(1)) with
        {
            PreciseTradingCommissionRateRaw = 20_000_000,
            PreciseTradingCommissionRateDecoded = 0.2m
        };
        CTraderInstrumentFinancialMetadataSnapshot otherAccount = CreateFinancialSnapshot(firstAt.AddHours(2)) with
        {
            AccountId = 8
        };
        CTraderInstrumentFinancialMetadataSnapshot otherSymbol = CreateFinancialSnapshot(firstAt.AddHours(3)) with
        {
            SymbolId = 43
        };

        await database.SaveInstrumentFinancialConditionSnapshotsAsync([first]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([changed]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([otherAccount]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([otherSymbol]);
        IReadOnlyList<InstrumentFinancialConditionSnapshotRecord> history =
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(first.AccountId, first.SymbolId);
        IReadOnlyList<InstrumentFinancialConditionSnapshotRecord> accountHistory =
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(otherAccount.AccountId, first.SymbolId);
        IReadOnlyList<InstrumentFinancialConditionSnapshotRecord> symbolHistory =
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(first.AccountId, otherSymbol.SymbolId);

        Assert.Equal(2, history.Count);
        Assert.Equal(firstAt, history[0].CapturedAtUtc);
        Assert.Equal(12_345_678L, history[0].Snapshot.PreciseTradingCommissionRateRaw);
        Assert.Equal(20_000_000L, history[1].Snapshot.PreciseTradingCommissionRateRaw);
        Assert.Equal(firstAt.AddHours(1), history[1].CapturedAtUtc);
        Assert.Single(accountHistory);
        Assert.Equal(8, accountHistory[0].AccountId);
        Assert.Single(symbolHistory);
        Assert.Equal(43, symbolHistory[0].SymbolId);
    }

    [Fact]
    public async Task FinancialConditionSnapshots_ReturnChronologicalHistoryAndSurfaceWriteFailures()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset origin = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot newest = CreateFinancialSnapshot(origin.AddHours(3)) with
        {
            PreciseTradingCommissionRateRaw = 30_000_000
        };
        CTraderInstrumentFinancialMetadataSnapshot oldest = CreateFinancialSnapshot(origin) with
        {
            PreciseTradingCommissionRateRaw = 10_000_000
        };
        CTraderInstrumentFinancialMetadataSnapshot middle = CreateFinancialSnapshot(origin.AddHours(1)) with
        {
            PreciseTradingCommissionRateRaw = 20_000_000
        };
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([newest]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([oldest]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([middle]);
        IReadOnlyList<InstrumentFinancialConditionSnapshotRecord> history =
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(newest.AccountId, newest.SymbolId);

        Assert.Collection(history,
            item => Assert.Equal(origin, item.CapturedAtUtc),
            item => Assert.Equal(origin.AddHours(1), item.CapturedAtUtc),
            item => Assert.Equal(origin.AddHours(3), item.CapturedAtUtc));

        CTraderInstrumentFinancialMetadataSnapshot damagedHistory = CreateFinancialSnapshot(origin.AddHours(3)) with
        {
            SymbolId = 44,
            InstrumentCode = "DAMAGED"
        };
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([damagedHistory]);
        await using var connection = await OpenDatabaseAsync(database.DatabasePath);
        await using (var damageCommand = connection.CreateCommand())
        {
            damageCommand.CommandText = "UPDATE InstrumentFinancialConditionSnapshots SET SnapshotJson = '{broken' WHERE SymbolId = 44;";
            Assert.Equal(1, await damageCommand.ExecuteNonQueryAsync());
        }
        await ExecuteAsync(connection, """
            CREATE TRIGGER RejectFinancialSnapshotInsert
            BEFORE INSERT ON InstrumentFinancialConditionSnapshots
            BEGIN
                SELECT RAISE(FAIL, 'test write failure');
            END;
            """);
        await Assert.ThrowsAsync<SqliteException>(() => database.SaveInstrumentFinancialConditionSnapshotsAsync(
            [CreateFinancialSnapshot(origin.AddHours(4)) with { SymbolId = 44 }]));
        InstrumentFinancialConditionSnapshotHistorySummary unchanged =
            await database.GetInstrumentFinancialConditionSnapshotHistorySummaryAsync(newest.AccountId, 44);
        Assert.Equal(1, unchanged.SnapshotCount);
        FinancialConditionSnapshotAuditReport audit = FinancialConditionSnapshotAuditor.CreateReport(
            await HistoryDatabase.ReadFinancialConditionSnapshotAuditDataAsync(database.DatabasePath), origin.AddDays(1));
        Assert.Equal("{broken", Assert.Single(audit.Instruments.Single(instrument => instrument.SymbolId == 44).Versions)
            .UnparsedSnapshotJson);
    }

    [Fact]
    public async Task FinancialConditionSnapshots_IgnoreNonFinancialMetadataAndPreserveLegacyRow()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset firstAt = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot original = CreateFinancialSnapshot(firstAt);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([original]);
        await using (var connection = await OpenDatabaseAsync(database.DatabasePath))
            await ExecuteAsync(connection, """
                UPDATE InstrumentFinancialConditionSnapshots
                SET Fingerprint = 'legacy-fingerprint-v1'
                WHERE AccountId = 7 AND SymbolId = 42;
                """);
        CTraderInstrumentFinancialMetadataSnapshot sameFinancialTerms = original with
        {
            CapturedAtUtc = firstAt.AddDays(1),
            InstrumentCode = "RENAMED",
            InstrumentName = "Renamed display label",
            OtherInstrumentMetadata = original.OtherInstrumentMetadata! with
            {
                Digits = 5,
                PipPosition = 3,
                MinimumPriceStep = 0.00001m,
                TradingCalendar = new TradingCalendarSnapshot
                {
                    SymbolId = 42,
                    CapturedAtUtc = firstAt.AddDays(1).UtcDateTime,
                    Source = "Changed calendar source",
                    Periods = [new TradingCalendarPeriodSnapshot { ScheduleTimeZone = "Europe/Prague" }]
                }
            }
        };

        FinancialConditionSnapshotSaveResult result =
            await database.SaveInstrumentFinancialConditionSnapshotsAsync([sameFinancialTerms]);
        InstrumentFinancialConditionSnapshotRecord stored = Assert.Single(
            await database.LoadInstrumentFinancialConditionSnapshotsAsync(7, 42));

        Assert.Equal(0, result.NewSnapshotCount);
        Assert.Equal(1, result.ReobservedSnapshotCount);
        Assert.Equal("legacy-fingerprint-v1", stored.Fingerprint);
        Assert.Equal("TEST", stored.Snapshot.InstrumentCode);
        Assert.Equal(firstAt, stored.CapturedAtUtc);
        Assert.Equal(firstAt.AddDays(1), stored.LastObservedAtUtc);
        Assert.Equal(2, stored.ObservationCount);
        Assert.Equal("Synthetic test snapshot", stored.Snapshot.OtherInstrumentMetadata!.TradingCalendar!.Source);
    }

    [Theory]
    [InlineData("{broken", "JsonDeserializationError")]
    [InlineData("{}", "SnapshotValidationError")]
    public async Task SaveInstrumentFinancialConditionSnapshotsAsync_PreservesUnreadableHistoryAndSavesWholeBatch(
        string damagedJson,
        string expectedErrorKind)
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset capturedAtUtc = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot original = CreateFinancialSnapshot(capturedAtUtc);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([original]);

        await using (var connection = await OpenDatabaseAsync(database.DatabasePath))
        {
            await using var update = connection.CreateCommand();
            update.CommandText = "UPDATE InstrumentFinancialConditionSnapshots SET SnapshotJson = $json WHERE AccountId = 7 AND SymbolId = 42;";
            update.Parameters.AddWithValue("$json", damagedJson);
            Assert.Equal(1, await update.ExecuteNonQueryAsync());
        }

        CTraderInstrumentFinancialMetadataSnapshot reobserved = original with { CapturedAtUtc = capturedAtUtc.AddHours(1) };
        CTraderInstrumentFinancialMetadataSnapshot otherInstrument = original with
        {
            SymbolId = 43,
            InstrumentCode = "OTHER",
            CapturedAtUtc = capturedAtUtc.AddHours(1)
        };
        FinancialConditionSnapshotSaveResult result =
            await database.SaveInstrumentFinancialConditionSnapshotsAsync([reobserved, otherInstrument]);
        FinancialConditionSnapshotAuditReport audit = FinancialConditionSnapshotAuditor.CreateReport(
            await HistoryDatabase.ReadFinancialConditionSnapshotAuditDataAsync(database.DatabasePath),
            capturedAtUtc.AddDays(1));

        Assert.Equal(2, result.NewSnapshotCount);
        Assert.Equal(0, result.ReobservedSnapshotCount);
        FinancialConditionSnapshotAuditInstrument history = Assert.Single(
            audit.Instruments.Where(instrument => instrument.SymbolId == 42));
        Assert.Equal(2, history.SnapshotCount);
        Assert.Equal(expectedErrorKind, history.Versions[0].SnapshotJsonErrorKind);
        Assert.Equal(damagedJson, history.Versions[0].UnparsedSnapshotJson ?? history.Versions[0].Snapshot?.GetRawText());
        Assert.Single(audit.Instruments.Single(instrument => instrument.SymbolId == 43).Versions);
    }

    [Theory]
    [InlineData("AA", 1, 0, false)]
    [InlineData("AB", 0, 0, true)]
    [InlineData("ABA", 0, 0, true)]
    [InlineData("ABBA", 1, 0, true)]
    [InlineData("AXA", 0, 1, false)]
    public void FinancialConditionSnapshotAudit_DetectsOnlyAdjacentDuplicatesAndMarksUncertainHistory(
        string sequence,
        int expectedAdjacentDuplicatePairs,
        int expectedUncertainAdjacencies,
        bool expectedConditionsChanged)
    {
        DateTimeOffset origin = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        var rows = new List<FinancialConditionSnapshotAuditStoredRow>();
        for (int index = 0; index < sequence.Length; index++)
        {
            char item = sequence[index];
            if (item == 'X')
            {
                rows.Add(CreateSnapshotAuditRow(index + 1, "damaged", "{broken", origin.AddMinutes(index)));
                continue;
            }

            long rateRaw = item == 'A' ? 12_345_678 : 20_000_000;
            CTraderInstrumentFinancialMetadataSnapshot snapshot = CreateFinancialSnapshot(origin.AddMinutes(index)) with
            {
                PreciseTradingCommissionRateRaw = rateRaw,
                PreciseTradingCommissionRateDecoded = rateRaw / 100_000_000m
            };
            string fingerprint = FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(snapshot);
            rows.Add(CreateSnapshotAuditRow(index + 1, fingerprint, JsonSerializer.Serialize(snapshot,
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }), snapshot.CapturedAtUtc));
        }

        FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
            new FinancialConditionSnapshotAuditDatabaseData
            {
                DatabaseSchemaVersion = 3,
                DatabaseRowCount = rows.Count,
                Rows = rows
            }, origin.AddDays(1));
        FinancialConditionSnapshotAuditInstrument instrument = Assert.Single(report.Instruments);

        Assert.Equal(expectedAdjacentDuplicatePairs, instrument.AdjacentFinancialConditionDuplicatePairCount);
        Assert.Equal(expectedUncertainAdjacencies, instrument.UncertainFinancialConditionAdjacencyCount);
        Assert.Equal(expectedConditionsChanged, instrument.FinancialConditionsChanged);
        Assert.Equal(expectedAdjacentDuplicatePairs, report.AdjacentFinancialConditionDuplicatePairCount);
        Assert.Equal(expectedUncertainAdjacencies, report.UncertainFinancialConditionAdjacencyCount);
        Assert.Equal(expectedAdjacentDuplicatePairs > 0 ? 1 : 0, report.DuplicateFinancialConditionsGroupCount);
        Assert.Equal(expectedUncertainAdjacencies > 0
            ? "IndeterminateDueToInvalidSnapshot"
            : expectedConditionsChanged ? "Changed" : "NoChangeObserved", instrument.FinancialConditionsChangeAssessment);
        if (sequence == "ABA")
        {
            Assert.Equal(1, report.DuplicateStoredFingerprintGroupCount);
            Assert.Equal(0, report.DuplicateFinancialConditionsGroupCount);
        }
        if (sequence == "ABBA")
            Assert.Equal("SuspectedAdjacentDuplicate", instrument.Versions[2].FinancialConditionsAdjacencyStatus);
        if (sequence == "AXA")
        {
            Assert.Equal("UnreadableOrInvalid", instrument.Versions[1].FinancialConditionsAdjacencyStatus);
            Assert.Equal("UncertainDueToInvalidIntermediateSnapshot", instrument.Versions[2].FinancialConditionsAdjacencyStatus);
            Assert.Equal("JsonDeserializationError", instrument.Versions[1].SnapshotJsonErrorKind);
        }

        string historyCsv = FinancialConditionSnapshotAuditExporter.WriteHistoryCsv(report);
        Assert.Contains("FinancialConditionsAdjacencyStatus", historyCsv);
        Assert.Contains(instrument.Versions[0].FinancialConditionsAdjacencyStatus, historyCsv);
        using JsonDocument exported = JsonDocument.Parse(JsonSerializer.Serialize(report,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        Assert.Equal(expectedAdjacentDuplicatePairs,
            exported.RootElement.GetProperty("adjacentFinancialConditionDuplicatePairCount").GetInt32());
    }

    [Fact]
    public void FinancialConditionSnapshotAudit_MissingStoredFingerprintBreaksAdjacencyAndReportsIssue()
    {
        DateTimeOffset origin = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot snapshot = CreateFinancialSnapshot(origin);
        FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
            new FinancialConditionSnapshotAuditDatabaseData
            {
                DatabaseSchemaVersion = 3,
                DatabaseRowCount = 3,
                Rows =
                [
                    CreateSnapshotAuditRow(1, "same", SerializeSnapshot(snapshot), origin),
                    CreateSnapshotAuditRow(2, null, SerializeSnapshot(snapshot with { CapturedAtUtc = origin.AddMinutes(1) }), origin.AddMinutes(1)),
                    CreateSnapshotAuditRow(3, "same", SerializeSnapshot(snapshot with { CapturedAtUtc = origin.AddMinutes(2) }), origin.AddMinutes(2))
                ]
            }, origin.AddDays(1));
        FinancialConditionSnapshotAuditInstrument instrument = Assert.Single(report.Instruments);

        Assert.Equal(0, instrument.AdjacentFinancialConditionDuplicatePairCount);
        Assert.Equal(1, instrument.UncertainFinancialConditionAdjacencyCount);
        Assert.Null(instrument.Versions[1].SnapshotJsonErrorKind);
        Assert.Equal("HistoricalDataValidationError", instrument.Versions[1].HistoricalDataValidationErrorKind);
        Assert.Contains(report.Issues, issue => issue.Category == "MissingRequiredValue" && issue.Field == "Fingerprint");
    }

    [Fact]
    public async Task FinancialConditionFingerprint_ChangesForCommissionMinimumAndConversionTerms()
    {
        CTraderInstrumentFinancialMetadataSnapshot original = CreateFinancialSnapshot();
        string originalFingerprint = FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(original);
        CTraderInstrumentFinancialMetadataSnapshot changedRate = original with
        {
            PreciseTradingCommissionRateRaw = 20_000_000,
            PreciseTradingCommissionRateDecoded = 0.2m
        };
        CTraderInstrumentFinancialMetadataSnapshot changedMinimum = original with
        {
            PreciseMinCommissionRaw = 1_000_000,
            PreciseMinCommissionDecoded = 0.01m
        };
        CTraderInstrumentFinancialMetadataSnapshot changedMinimumType = original with
        {
            MinCommissionTypeRaw = 2,
            MinCommissionType = "QUOTE_CURRENCY"
        };
        CTraderInstrumentFinancialMetadataSnapshot changedCommissionType = original with
        {
            CommissionTypeRaw = 2,
            CommissionType = "USD_PER_LOT"
        };
        CTraderInstrumentFinancialMetadataSnapshot changedPnlFee = original with
        {
            PnlConversionFeeRateRaw = 15,
            PnlConversionFeeRateFraction = 0.0015m,
            PnlConversionFeeRatePercent = 0.15m
        };

        Assert.NotEqual(originalFingerprint,
            FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(changedRate));
        Assert.NotEqual(originalFingerprint,
            FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(changedMinimum));
        Assert.NotEqual(originalFingerprint,
            FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(changedMinimumType));
        Assert.NotEqual(originalFingerprint,
            FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(changedCommissionType));
        Assert.NotEqual(originalFingerprint,
            FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(changedPnlFee));
    }

    [Fact]
    public async Task FinancialConditionSnapshotAudit_ReadsReadOnlyAndExportsExactJsonAndCsv()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTimeOffset captured = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot original = CreateFinancialSnapshot(captured);
        CTraderInstrumentFinancialMetadataSnapshot changed = original with
        {
            CapturedAtUtc = captured.AddHours(1),
            PreciseTradingCommissionRateRaw = 20_000_000,
            PreciseTradingCommissionRateDecoded = 0.2m
        };
        CTraderInstrumentFinancialMetadataSnapshot zeroRate = CreateFinancialSnapshot(captured) with
        {
            SymbolId = 43,
            InstrumentCode = "ZERO",
            PreciseTradingCommissionRateRaw = 0,
            PreciseTradingCommissionRateDecoded = 0m,
            PreciseMinCommissionRaw = 0,
            PreciseMinCommissionDecoded = 0m,
            PnlConversionFeeRateRaw = 0,
            PnlConversionFeeRateFraction = 0m,
            PnlConversionFeeRatePercent = 0m
        };
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([original]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([changed]);
        await database.SaveInstrumentFinancialConditionSnapshotsAsync([zeroRate]);
        FinancialConditionSnapshotAuditDatabaseData source =
            await HistoryDatabase.ReadFinancialConditionSnapshotAuditDataAsync(database.DatabasePath);
        FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
            source, DateTimeOffset.Parse("2027-01-01T00:00:00Z"));
        var exportDirectory = Path.Combine(directory.Root, "audit-export");
        new FinancialConditionSnapshotAuditExporter().Write(exportDirectory, report);

        Assert.Equal(3, report.SnapshotCount);
        Assert.True(report.SnapshotCountMatchesDatabaseRowCount);
        Assert.Equal(3, report.TotalObservationCount);
        Assert.Equal(2, report.InstrumentCount);
        Assert.Equal(1, report.SingleSnapshotInstrumentCount);
        Assert.Equal(1, report.MultiSnapshotInstrumentCount);
        Assert.Null(report.InstrumentCountWithoutHistory);
        Assert.False(report.Instruments.Single(instrument => instrument.SymbolId == 43).FinancialConditionsChanged);
        Assert.True(report.Instruments.Single(instrument => instrument.SymbolId == 42).FinancialConditionsChanged);
        Assert.Equal(1, report.FieldPresence["preciseTradingCommissionRateRaw"].ExplicitZeroCount);
        Assert.Contains("snapshot-audit.json", Directory.GetFiles(exportDirectory).Select(Path.GetFileName));
        Assert.Contains("snapshot-instruments.csv", Directory.GetFiles(exportDirectory).Select(Path.GetFileName));
        Assert.Contains("snapshot-history.csv", Directory.GetFiles(exportDirectory).Select(Path.GetFileName));

        using JsonDocument exported = JsonDocument.Parse(await File.ReadAllTextAsync(
            Path.Combine(exportDirectory, "snapshot-audit.json")));
        JsonElement firstPayload = exported.RootElement.GetProperty("instruments")[0]
            .GetProperty("versions")[0].GetProperty("snapshot");
        Assert.Equal("12345678", firstPayload.GetProperty("preciseTradingCommissionRateRaw").GetRawText());
        Assert.Equal("0.12345678", firstPayload.GetProperty("preciseTradingCommissionRateDecoded").GetRawText());
        Assert.Equal(JsonValueKind.Null, firstPayload.GetProperty("pnlConversionFeeRateRaw").ValueKind);
        string historyCsv = await File.ReadAllTextAsync(Path.Combine(exportDirectory, "snapshot-history.csv"));
        Assert.Contains("0.12345678", historyCsv);
        Assert.Contains(",null,", historyCsv);
        Assert.Contains(",0,", historyCsv);
    }

    [Fact]
    public void FinancialConditionSnapshotAudit_ClassifiesInvalidAndInconsistentValuesWithoutTreatingZeroAsMissing()
    {
        string payload = """
            {
              "schemaVersion": 1,
              "accountId": 0,
              "symbolId": 42,
              "instrumentCode": "ZERO",
              "instrumentName": "Zero rate",
              "capturedAtUtc": "2026-12-01T10:00:00Z",
              "commissionTypeRaw": 1,
              "commissionType": "USD_PER_MILLION_USD",
              "preciseTradingCommissionRateRaw": 0,
              "preciseTradingCommissionRateDecoded": 0.1,
              "lotSizeRawProtocol": 100,
              "lotSizeRawUnits": 0.5,
              "pnlConversionFeeRateRaw": null
            }
            """;
        var source = new FinancialConditionSnapshotAuditDatabaseData
        {
            DatabaseSchemaVersion = 3,
            DatabaseRowCount = 1,
            Rows =
            [
                new FinancialConditionSnapshotAuditStoredRow
                {
                    SnapshotIdRaw = "1",
                    SnapshotId = 1,
                    AccountIdRaw = "7",
                    AccountId = 7,
                    SymbolIdRaw = "42",
                    SymbolId = 42,
                    SnapshotSchemaVersionRaw = "1",
                    SnapshotSchemaVersion = 1,
                    Fingerprint = "fingerprint",
                    CapturedAtUtcRaw = "not-a-date",
                    LastObservedAtUtcRaw = "2026-12-01T09:00:00Z",
                    ObservationCountRaw = "0",
                    ObservationCount = 0,
                    SnapshotJson = payload
                }
            ]
        };

        FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
            source, DateTimeOffset.Parse("2027-01-01T00:00:00Z"));

        Assert.True(report.InvalidValueCount > 0);
        Assert.True(report.MissingRequiredValueCount > 0);
        Assert.True(report.MissingOptionalValueCount > 0);
        Assert.True(report.InconsistentRawAndDecodedValueCount >= 2);
        Assert.Equal(0, report.FieldPresence["preciseTradingCommissionRateRaw"].NullCount);
        Assert.Equal(1, report.FieldPresence["preciseTradingCommissionRateRaw"].ExplicitZeroCount);
        Assert.DoesNotContain(report.Issues, issue =>
            issue.Category == "MissingOptionalValue" && issue.Field == "preciseTradingCommissionRateRaw");
    }

    [Fact]
    public void FinancialConditionSnapshotAudit_InvalidCurrentFingerprintBreaksAdjacencyAndReportsMismatch()
    {
        DateTimeOffset origin = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot snapshot = CreateFinancialSnapshot(origin);
        FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
            new FinancialConditionSnapshotAuditDatabaseData
            {
                DatabaseSchemaVersion = 3,
                DatabaseRowCount = 3,
                Rows =
                [
                    CreateSnapshotAuditRow(1, "same", SerializeSnapshot(snapshot), origin),
                    CreateSnapshotAuditRow(2, "FC2:bad", SerializeSnapshot(snapshot with { CapturedAtUtc = origin.AddMinutes(1) }), origin.AddMinutes(1)),
                    CreateSnapshotAuditRow(3, "same", SerializeSnapshot(snapshot with { CapturedAtUtc = origin.AddMinutes(2) }), origin.AddMinutes(2))
                ]
            }, origin.AddDays(1));
        FinancialConditionSnapshotAuditInstrument instrument = Assert.Single(report.Instruments);

        Assert.Equal(0, instrument.AdjacentFinancialConditionDuplicatePairCount);
        Assert.Equal(1, instrument.UncertainFinancialConditionAdjacencyCount);
        Assert.Equal("HistoricalDataValidationError", instrument.Versions[1].HistoricalDataValidationErrorKind);
        Assert.Contains(report.Issues, issue => issue.Category == "InvalidValue" && issue.Field == "Fingerprint");
    }

    [Fact]
    public void FinancialConditionSnapshotAudit_UsesCTraderLotSizeAndVolumeScalesConsistently()
    {
        const long protocolLotSize = 10_000_000;
        const long protocolVolume = 100_000;
        DateTimeOffset capturedAtUtc = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        CTraderInstrumentFinancialMetadataSnapshot original = CreateFinancialSnapshot(capturedAtUtc);
        CTraderInstrumentFinancialMetadataSnapshot snapshot = original with
        {
            LotSizeRawProtocol = protocolLotSize,
            LotSizeRawUnits = 100_000m,
            LotSizeApiUnitsDerived = protocolLotSize,
            OtherInstrumentMetadata = original.OtherInstrumentMetadata! with
            {
                RawLotSizeProtocol = protocolLotSize,
                ContractSizePerLotDerived = 100_000m
            }
        };
        string payload = JsonSerializer.Serialize(snapshot,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        string fingerprint = FinancialConditionSnapshotAuditor.CreateFinancialConditionsFingerprint(snapshot);
        FinancialConditionSnapshotAuditReport report = FinancialConditionSnapshotAuditor.CreateReport(
            new FinancialConditionSnapshotAuditDatabaseData
            {
                DatabaseSchemaVersion = 3,
                DatabaseRowCount = 1,
                Rows = [CreateSnapshotAuditRow(1, fingerprint, payload, capturedAtUtc)]
            }, capturedAtUtc.AddDays(1));

        Assert.Equal(0.01m, TradeEconomicsCalculator.CalculateLots(protocolVolume, protocolLotSize));
        Assert.Equal(100_000m, TradeEconomicsCalculator.GetContractSizePerLot(protocolLotSize));
        Assert.Equal(10_000_000, TradeEconomicsCalculator.GetApiUnitsPerLot(protocolLotSize));
        Assert.DoesNotContain(report.Issues, issue => issue.Category == "InconsistentRawAndDecodedValue" &&
            (issue.Field == "lotSizeRawProtocol" || issue.Field == "rawLotSizeProtocol"));
        Assert.Equal(0, report.InvalidValueCount);
    }

    [Fact]
    public async Task SaveCandlesAndCoverageAsync_PersistsBarsAndEmptyRangeCoverage()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = SampleTimeUtc;
        DateTime to = from.AddMinutes(2);
        var candle = CreateCandle(from);

        await database.SaveCandlesAndCoverageAsync(7, 42, "EURUSD", [candle], from, to);

        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", from, to.AddTicks(-1)));
        Assert.Equal(new CandleCoverageRange(from, to), Assert.Single(await database.LoadCandleCoverageAsync(7, 42, "M1", from, to)));
        await database.SaveCandlesAndCoverageAsync(7, 42, "EMPTY", [], to, to.AddMinutes(1));
        Assert.Collection(await database.LoadCandleCoverageAsync(7, 42, "M1", from, to.AddMinutes(1)),
            range => Assert.Equal(new CandleCoverageRange(from, to), range),
            range => Assert.Equal(new CandleCoverageRange(to, to.AddMinutes(1)), range));
    }

    [Fact]
    public async Task SaveCandlesAndCoverageAsync_RejectsConflictingCandleWithoutReplacingCache()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        DateTime from = SampleTimeUtc;
        DateTime to = from.AddMinutes(1);
        var original = CreateCandle(from);
        await database.SaveCandlesAndCoverageAsync(7, 42, "EURUSD", [original], from, to);
        var conflicting = CreateCandle(from, close: 10.75m);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            database.SaveCandlesAndCoverageAsync(7, 42, "EURUSD", [conflicting], from, to));

        Assert.Contains("koliduje", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(original.Close,
            Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", from, from)).Close);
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
    public async Task InitializeAsync_DoesNotIgnoreAnInvalidDatabaseWhenFallbackWouldBeSelected()
    {
        await using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredDatabasePath, "not a SQLite database");
        byte[] originalContents = File.ReadAllBytes(directory.PreferredDatabasePath);
        string preferredDirectory = Path.GetFullPath(directory.ExecutableDirectory);
        var resolver = directory.CreateResolver(path =>
            !string.Equals(Path.GetFullPath(path), preferredDirectory, StringComparison.OrdinalIgnoreCase));

        var exception = Assert.Throws<InvalidOperationException>(() => new HistoryDatabase(resolver));

        Assert.Contains(directory.PreferredDatabasePath, exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(originalContents, File.ReadAllBytes(directory.PreferredDatabasePath));
        Assert.False(File.Exists(directory.FallbackDatabasePath));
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
    public async Task InitializeAsync_UsesExistingFallbackDatabaseAndConfigWhenExecutableDirectoryBecomesWritable()
    {
        await using var directory = new TestDataDirectory();
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackDatabasePath)!);
        await CreateLegacyDatabaseAsync(directory.FallbackDatabasePath, CreateCandle(SampleTimeUtc));
        File.WriteAllText(directory.FallbackConfigPath, "{\"ClientId\":\"preserved\"}");
        var resolver = directory.CreateResolver();
        var database = new HistoryDatabase(resolver);

        await database.InitializeAsync();
        var loaded = await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc);
        var configStore = new ConfigStore(resolver);
        var config = configStore.Load();
        var paths = resolver.ResolvePaths();

        Assert.Equal(Path.GetFullPath(directory.FallbackDatabasePath), database.DatabasePath);
        Assert.Equal(Path.GetFullPath(directory.FallbackConfigPath), configStore.ConfigPath);
        Assert.True(File.Exists(directory.FallbackDatabasePath));
        Assert.False(File.Exists(directory.PreferredDatabasePath));
        Assert.False(File.Exists(directory.PreferredConfigPath));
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

    [Fact]
    public async Task ResolveDatabase_UsesPreferredCopyWhenOnlyPreferredExists()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));

        var database = directory.CreateDatabase();
        await database.InitializeAsync();

        Assert.Equal(Path.GetFullPath(directory.PreferredDatabasePath), database.DatabasePath);
        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
        Assert.False(File.Exists(directory.FallbackDatabasePath));
    }

    [Fact]
    public async Task ResolveDatabase_UsesFallbackCopyWhenOnlyFallbackExists()
    {
        await using var directory = new TestDataDirectory();
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackDatabasePath)!);
        await CreateLegacyDatabaseAsync(directory.FallbackDatabasePath, CreateCandle(SampleTimeUtc));

        var database = directory.CreateDatabase();
        await database.InitializeAsync();

        Assert.Equal(Path.GetFullPath(directory.FallbackDatabasePath), database.DatabasePath);
        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
        Assert.False(File.Exists(directory.PreferredDatabasePath));
    }

    [Fact]
    public async Task ResolveDatabase_PrefersExecutableCopyWhenLogicalContentsMatch()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        await using (var connection = await OpenDatabaseAsync(directory.PreferredDatabasePath))
            await ExecuteAsync(connection, "PRAGMA user_version = 1;");
        SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackDatabasePath)!);
        File.Copy(directory.PreferredDatabasePath, directory.FallbackDatabasePath);
        await using (var fallback = await OpenDatabaseAsync(directory.FallbackDatabasePath))
            await ExecuteAsync(fallback, "PRAGMA page_size = 8192; VACUUM;");
        SqliteConnection.ClearAllPools();
        Assert.False(File.ReadAllBytes(directory.PreferredDatabasePath)
            .AsSpan().SequenceEqual(File.ReadAllBytes(directory.FallbackDatabasePath)));

        var database = directory.CreateDatabase();
        await database.InitializeAsync();

        Assert.Equal(Path.GetFullPath(directory.PreferredDatabasePath), database.DatabasePath);
        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
    }

    [Fact]
    public async Task ResolveDatabase_DetectsDifferentCommittedChangesPresentOnlyInWalFiles()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        await using (var connection = await OpenDatabaseAsync(directory.PreferredDatabasePath))
            await ExecuteAsync(connection, "PRAGMA user_version = 1;");
        SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackDatabasePath)!);
        File.Copy(directory.PreferredDatabasePath, directory.FallbackDatabasePath);

        await using var preferredConnection = await OpenDatabaseAsync(directory.PreferredDatabasePath, pooling: false);
        await using var fallbackConnection = await OpenDatabaseAsync(directory.FallbackDatabasePath, pooling: false);
        await ExecuteAsync(preferredConnection, "PRAGMA journal_mode = WAL;");
        await ExecuteAsync(fallbackConnection, "PRAGMA journal_mode = WAL;");
        await ExecuteAsync(preferredConnection, "UPDATE Candles SET Close = 10.75;");
        await ExecuteAsync(fallbackConnection, "UPDATE Candles SET Close = 12.75;");

        Assert.True(File.Exists(directory.PreferredDatabasePath + "-wal"));
        Assert.True(File.Exists(directory.FallbackDatabasePath + "-wal"));
        var exception = Assert.Throws<InvalidOperationException>(() => directory.CreateDatabase());

        Assert.Contains("dvě rozdílné kopie", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.PreferredDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.FallbackDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveDatabase_RejectsDifferentCopiesAndReportsBothFullPaths()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc, 10.5m));
        await CreateLegacyDatabaseAsync(directory.FallbackDatabasePath, CreateCandle(SampleTimeUtc, 12.5m));
        SqliteConnection.ClearAllPools();

        byte[] preferredOriginal = File.ReadAllBytes(directory.PreferredDatabasePath);
        byte[] fallbackOriginal = File.ReadAllBytes(directory.FallbackDatabasePath);

        var exception = Assert.Throws<InvalidOperationException>(() => directory.CreateDatabase());

        Assert.Contains("dvě rozdílné kopie", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.PreferredDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.FallbackDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(preferredOriginal, File.ReadAllBytes(directory.PreferredDatabasePath));
        Assert.Equal(fallbackOriginal, File.ReadAllBytes(directory.FallbackDatabasePath));
    }

    [Fact]
    public async Task ResolveDatabase_RejectsFallbackEmptyDatabaseWhenPreferredHasHistory()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackDatabasePath)!);
        await using (var emptyFallback = await OpenDatabaseAsync(directory.FallbackDatabasePath)) { }

        var exception = Assert.Throws<InvalidOperationException>(() => directory.CreateDatabase());

        Assert.Contains(Path.GetFullPath(directory.PreferredDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.FallbackDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveDatabase_RejectsNewPreferredEmptyDatabaseWhenFallbackHasHistory()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.FallbackDatabasePath, CreateCandle(SampleTimeUtc));
        Directory.CreateDirectory(directory.ExecutableDirectory);
        await using (var emptyPreferred = await OpenDatabaseAsync(directory.PreferredDatabasePath)) { }

        var exception = Assert.Throws<InvalidOperationException>(() => directory.CreateDatabase());

        Assert.Contains(Path.GetFullPath(directory.PreferredDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.FallbackDatabasePath), exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveDatabase_RetainsFallbackAfterDirectoryWriteabilityChanges()
    {
        await using var directory = new TestDataDirectory();
        string preferredDirectory = Path.GetFullPath(directory.ExecutableDirectory);
        var firstResolver = directory.CreateResolver(path =>
            !string.Equals(Path.GetFullPath(path), preferredDirectory, StringComparison.OrdinalIgnoreCase));
        var firstRunDatabase = new HistoryDatabase(firstResolver);
        await firstRunDatabase.InitializeAsync();
        await firstRunDatabase.SaveCandlesAsync(7, 42, "TEST", [CreateCandle(SampleTimeUtc)]);
        SqliteConnection.ClearAllPools();

        var secondRunDatabase = directory.CreateDatabase();
        await secondRunDatabase.InitializeAsync();

        Assert.Equal(Path.GetFullPath(directory.FallbackDatabasePath), secondRunDatabase.DatabasePath);
        Assert.Single(await secondRunDatabase.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
    }

    [Fact]
    public async Task ResolveDatabase_UsesIdenticalWritableFallbackWhenPreferredCopyIsReadOnly()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        await using (var connection = await OpenDatabaseAsync(directory.PreferredDatabasePath))
            await ExecuteAsync(connection, "PRAGMA user_version = 1;");
        SqliteConnection.ClearAllPools();
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackDatabasePath)!);
        File.Copy(directory.PreferredDatabasePath, directory.FallbackDatabasePath);
        File.SetAttributes(directory.PreferredDatabasePath, File.GetAttributes(directory.PreferredDatabasePath) | FileAttributes.ReadOnly);

        try
        {
            var database = directory.CreateDatabase();
            await database.InitializeAsync();

            Assert.Equal(Path.GetFullPath(directory.FallbackDatabasePath), database.DatabasePath);
            Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
        }
        finally
        {
            File.SetAttributes(directory.PreferredDatabasePath, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task ResolveDatabase_RejectsReadOnlyExistingDatabaseWithoutSwitchingStores()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        File.SetAttributes(directory.PreferredDatabasePath, File.GetAttributes(directory.PreferredDatabasePath) | FileAttributes.ReadOnly);

        try
        {
            var exception = Assert.Throws<InvalidOperationException>(() => directory.CreateDatabase());
            Assert.Contains(directory.PreferredDatabasePath, exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(directory.FallbackDatabasePath));
        }
        finally
        {
            File.SetAttributes(directory.PreferredDatabasePath, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task ResolveDatabase_RejectsFileLockedAgainstReadWriteAccess()
    {
        await using var directory = new TestDataDirectory();
        await CreateLegacyDatabaseAsync(directory.PreferredDatabasePath, CreateCandle(SampleTimeUtc));
        SqliteConnection.ClearAllPools();
        using var lockedFile = new FileStream(directory.PreferredDatabasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var exception = Assert.Throws<InvalidOperationException>(() => directory.CreateDatabase());

        Assert.Contains(directory.PreferredDatabasePath, exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(directory.FallbackDatabasePath));
    }

    [Fact]
    public void ResolvePaths_UsesWritableLocalAppDataWhenExecutableDirectoryCannotBeWritten()
    {
        using var directory = new TestDataDirectory();
        string preferredDirectory = Path.GetFullPath(directory.ExecutableDirectory);
        var resolver = directory.CreateResolver(path =>
            !string.Equals(Path.GetFullPath(path), preferredDirectory, StringComparison.OrdinalIgnoreCase));

        var paths = resolver.ResolvePaths();

        Assert.Equal(Path.GetFullPath(directory.FallbackConfigPath), paths.ConfigFilePath);
        Assert.Equal(Path.GetFullPath(directory.FallbackDatabasePath), paths.DatabaseFilePath);
    }

    [Fact]
    public Task ResolveConfig_UsesPreferredCopyWhenOnlyPreferredExists()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"preferred\"}");

        var store = new ConfigStore(directory.CreateResolver());

        Assert.Equal(Path.GetFullPath(directory.PreferredConfigPath), store.ConfigPath);
        Assert.Equal("preferred", store.Load().ClientId);
        return Task.CompletedTask;
    }

    [Fact]
    public Task ResolveConfig_UsesFallbackCopyWhenOnlyFallbackExists()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackConfigPath)!);
        File.WriteAllText(directory.FallbackConfigPath, "{\"ClientId\":\"fallback\"}");

        var store = new ConfigStore(directory.CreateResolver());

        Assert.Equal(Path.GetFullPath(directory.FallbackConfigPath), store.ConfigPath);
        Assert.Equal("fallback", store.Load().ClientId);
        return Task.CompletedTask;
    }

    [Fact]
    public Task ResolveConfig_PrefersExecutableCopyWhenBothContentsMatch()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackConfigPath)!);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"same\"}");
        File.Copy(directory.PreferredConfigPath, directory.FallbackConfigPath);

        var store = new ConfigStore(directory.CreateResolver());

        Assert.Equal(Path.GetFullPath(directory.PreferredConfigPath), store.ConfigPath);
        Assert.Equal("same", store.Load().ClientId);
        return Task.CompletedTask;
    }

    [Fact]
    public Task ResolveConfig_RejectsDifferentCopiesAndReportsBothFullPaths()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackConfigPath)!);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"one\"}");
        File.WriteAllText(directory.FallbackConfigPath, "{\"ClientId\":\"two\"}");

        var exception = Assert.Throws<InvalidOperationException>(() => new ConfigStore(directory.CreateResolver()));

        Assert.Contains("dvě rozdílné kopie", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.PreferredConfigPath), exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.GetFullPath(directory.FallbackConfigPath), exception.Message, StringComparison.OrdinalIgnoreCase);
        return Task.CompletedTask;
    }

    [Fact]
    public Task ResolveConfig_UsesIdenticalWritableFallbackWhenPreferredCopyIsReadOnly()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(directory.FallbackConfigPath)!);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"same\"}");
        File.Copy(directory.PreferredConfigPath, directory.FallbackConfigPath);
        File.SetAttributes(directory.PreferredConfigPath, File.GetAttributes(directory.PreferredConfigPath) | FileAttributes.ReadOnly);

        try
        {
            var store = new ConfigStore(directory.CreateResolver());

            Assert.Equal(Path.GetFullPath(directory.FallbackConfigPath), store.ConfigPath);
            Assert.Equal("same", store.Load().ClientId);
            return Task.CompletedTask;
        }
        finally
        {
            File.SetAttributes(directory.PreferredConfigPath, FileAttributes.Normal);
        }
    }

    [Fact]
    public Task ConfigStore_LoadRejectsCorruptJsonAndNeverAllowsOverwriteAfterFailure()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        const string corruptJson = "{ definitely not json";
        File.WriteAllText(directory.PreferredConfigPath, corruptJson);
        var store = new ConfigStore(directory.CreateResolver());

        var exception = Assert.Throws<InvalidOperationException>(() => store.Load());

        Assert.Contains(directory.PreferredConfigPath, exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => store.Save(new AppConfig()));
        Assert.Equal(corruptJson, File.ReadAllText(directory.PreferredConfigPath));
        return Task.CompletedTask;
    }

    [Fact]
    public Task ResolveConfig_RejectsReadOnlyFileAndPreservesIt()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"keep\"}");
        File.SetAttributes(directory.PreferredConfigPath, File.GetAttributes(directory.PreferredConfigPath) | FileAttributes.ReadOnly);

        try
        {
            var exception = Assert.Throws<InvalidOperationException>(() => new ConfigStore(directory.CreateResolver()));
            Assert.Contains(directory.PreferredConfigPath, exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("{\"ClientId\":\"keep\"}", File.ReadAllText(directory.PreferredConfigPath));
        }
        finally
        {
            File.SetAttributes(directory.PreferredConfigPath, FileAttributes.Normal);
        }
        return Task.CompletedTask;
    }

    [Fact]
    public Task ConfigStore_LoadFailureDoesNotReplaceOriginalFileOnSubsequentSaveAttempt()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        const string original = "[]";
        File.WriteAllText(directory.PreferredConfigPath, original);
        var store = new ConfigStore(directory.CreateResolver());

        Assert.Throws<InvalidOperationException>(() => store.Load());
        Assert.Throws<InvalidOperationException>(() => store.Save(new AppConfig { ClientId = "changed" }));

        Assert.Equal(original, File.ReadAllText(directory.PreferredConfigPath));
        return Task.CompletedTask;
    }

    [Fact]
    public Task ConfigStore_SaveDoesNotOverwriteConfigChangedSinceLoad()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"before\"}");
        var store = new ConfigStore(directory.CreateResolver());
        var config = store.Load();
        const string externalContents = "{\"ClientId\":\"external\"}";
        File.WriteAllText(directory.PreferredConfigPath, externalContents);

        var exception = Assert.Throws<InvalidOperationException>(() => store.Save(config));

        Assert.Contains("změnila", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(externalContents, File.ReadAllText(directory.PreferredConfigPath));
        return Task.CompletedTask;
    }

    [Fact]
    public Task ConfigStore_SaveDoesNotOverwriteFileCreatedAfterMissingConfigWasLoaded()
    {
        using var directory = new TestDataDirectory();
        var store = new ConfigStore(directory.CreateResolver());
        var config = store.Load();
        const string externalContents = "{\"ClientId\":\"newer\"}";
        File.WriteAllText(store.ConfigPath, externalContents);

        Assert.Throws<InvalidOperationException>(() => store.Save(config));

        Assert.Equal(externalContents, File.ReadAllText(store.ConfigPath));
        return Task.CompletedTask;
    }

    [Fact]
    public Task ConfigStore_SaveUsesAtomicReplacementAfterSuccessfulLoad()
    {
        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"before\"}");
        var store = new ConfigStore(directory.CreateResolver());
        var config = store.Load();
        config.ClientId = "after";

        store.Save(config);

        Assert.Equal("after", store.Load().ClientId);
        Assert.Empty(Directory.GetFiles(directory.ExecutableDirectory, "*.tmp"));
        return Task.CompletedTask;
    }

    [Fact]
    public void ConfigStore_SavePreservesWindowsAcl()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var directory = new TestDataDirectory();
        Directory.CreateDirectory(directory.ExecutableDirectory);
        File.WriteAllText(directory.PreferredConfigPath, "{\"ClientId\":\"before\"}");

        var original = new FileInfo(directory.PreferredConfigPath);
        var security = original.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access);
        string originalSddl = security.GetSecurityDescriptorSddlForm(
            AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access);

        var store = new ConfigStore(directory.CreateResolver());
        var config = store.Load();
        config.ClientId = "after";
        store.Save(config);

        var replaced = new FileInfo(directory.PreferredConfigPath);
        var replacedSecurity = replaced.GetAccessControl(
            AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access);
        string replacedSddl = replacedSecurity.GetSecurityDescriptorSddlForm(
            AccessControlSections.Owner | AccessControlSections.Group | AccessControlSections.Access);

        Assert.Equal(originalSddl, replacedSddl);
    }

    [Fact]
    public void SingleInstanceMutex_RejectsSecondInstance()
    {
        using var first = new SingleInstanceMutex();
        Assert.True(first.Acquired);
        using var second = new SingleInstanceMutex();
        Assert.False(second.Acquired);
    }

    [Fact]
    public async Task ConcurrentReadersAndWriters_CompleteAfterBusyWriterReleasesLock()
    {
        await using var directory = new TestDataDirectory();
        var database = directory.CreateDatabase();
        await database.InitializeAsync();
        await using var lockConnection = await OpenDatabaseAsync(database.DatabasePath);
        await ExecuteAsync(lockConnection, "BEGIN IMMEDIATE;");
        Task saveTask = database.SaveCandlesAsync(7, 42, "TEST", [CreateCandle(SampleTimeUtc)]);

        await Task.Delay(TimeSpan.FromMilliseconds(5200));
        await ExecuteAsync(lockConnection, "COMMIT;");
        await saveTask;

        Assert.Single(await database.LoadCandlesAsync(7, 42, "M1", SampleTimeUtc, SampleTimeUtc));
    }

    [Fact]
    public void MainForm_ParameterlessConstructorCreatesDesignerSurfaceWithoutRuntimeServices()
    {
        Exception? constructionError = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new MainForm();
                Assert.Equal("MainForm", form.Name);
                Assert.Equal("Galileo Trading – cTrader API test", form.Text);
                var favoritesGrid = (DataGridView)typeof(MainForm).GetField("gridFavorites", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form)!;
                var instrumentsGrid = (DataGridView)typeof(MainForm).GetField("gridInstruments", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form)!;
                var favoriteColumns = favoritesGrid.Columns.Cast<DataGridViewColumn>().ToDictionary(column => column.Name);
                Assert.Equal(16, favoriteColumns.Count);
                AssertFavoriteColumn(favoriteColumns, "FavoriteId", "Id", "ID instrumentu", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteCode", "Code", "Kód", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteName", "Name", "Název instrumentu", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteMinLots", "MinLots", "Min. loty", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteWatch", "Watch", "Sledovat", typeof(DataGridViewCheckBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteAutoTrading", "AutoTrading", "Auto", typeof(DataGridViewCheckBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteTradeApproval", "TradeApprovalEnabled", "Schvalovat", typeof(DataGridViewCheckBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteMaxLots", "MaxLots", "Max. loty", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteStepLots", "StepLots", "Krok lotů", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteMarginEur", "MarginEur", "Marže / obchod (EUR)", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "FavoriteSpreadPips", "SpreadPips", "Spread (pips)", typeof(DataGridViewTextBoxColumn));
                AssertFavoriteColumn(favoriteColumns, "BacktestAction", "", "Backtest", typeof(DataGridViewButtonColumn));
                AssertFavoriteColumn(favoriteColumns, "DemoTradeAction", "", "Demo", typeof(DataGridViewButtonColumn));
                AssertFavoriteColumn(favoriteColumns, "MonitorAction", "", "Monitor", typeof(DataGridViewButtonColumn));
                AssertFavoriteColumn(favoriteColumns, "StrategyAction", "", "Strategie", typeof(DataGridViewButtonColumn));
                AssertFavoriteColumn(favoriteColumns, "RemoveFavorite", "", "Odebrat", typeof(DataGridViewButtonColumn));

                var instrumentColumns = instrumentsGrid.Columns.Cast<DataGridViewColumn>().ToDictionary(column => column.Name);
                Assert.Equal(9, instrumentColumns.Count);
                AssertInstrumentColumn(instrumentColumns, "InstrumentId", "Id", "ID instrumentu", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentCode", "Code", "Kód", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentName", "Name", "Název instrumentu", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentDigits", "Digits", "Desetinná místa", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentMinLots", "MinLots", "Min. loty", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentMaxLots", "MaxLots", "Max. loty", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentStepLots", "StepLots", "Krok lotů", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "InstrumentLotSizeUnits", "LotSizeUnits", "Jednotek / lot", typeof(DataGridViewTextBoxColumn));
                AssertInstrumentColumn(instrumentColumns, "FavoriteAction", "", "Oblíbené", typeof(DataGridViewButtonColumn));
                Assert.Null(typeof(MainForm).GetField("_api", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form));
                Assert.Null(typeof(MainForm).GetField("_configStore", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form));
                Assert.Null(typeof(MainForm).GetField("_database", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(form));
            }
            catch (Exception exception)
            {
                constructionError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(constructionError);
    }

    [Fact]
    public async Task MainForm_RuntimeConstructorInitializesFavoritesGridTooltips()
    {
        await using var directory = new TestDataDirectory();
        var resolver = directory.CreateResolver();
        var database = new HistoryDatabase(resolver);
        await database.InitializeAsync();
        var configStore = new ConfigStore(resolver);
        var storedConfig = configStore.Load();
        storedConfig.Instruments.Add(new InstrumentConfig { Id = 42, Code = "TEST", Name = "Test instrument", Favorite = true });
        configStore.Save(storedConfig);

        Exception? constructionError = null;
        string? spreadToolTip = null;
        string? minLotsToolTip = null;
        string? maxLotsToolTip = null;
        string? stepLotsToolTip = null;
        string[] favoriteActionNames = [];
        string[] favoriteActionTexts = [];
        string[] instrumentColumnNames = [];
        string[] favoriteColumnHeaders = [];
        string[] instrumentColumnHeaders = [];
        int favoriteColumnCount = 0;
        int favoriteRowCount = 0;
        int instrumentRowCount = 0;
        string? favoriteDisplayedCode = null;
        string? instrumentDisplayedCode = null;
        string? favoriteDisplayedId = null;
        string? instrumentDisplayedId = null;
        bool autoGenerateColumnsDisabled = false;
        bool allFavoriteColumnsVisible = false;
        bool allInstrumentColumnsVisible = false;
        bool instrumentColumnsCanBeReordered = false;
        bool instrumentHeaderCanBeResized = false;
        int persistedInstrumentHeaderHeight = 0;
        string? persistedInstrumentDisplayOrder = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var form = new MainForm(configStore, database);
                var grid = (DataGridView)typeof(MainForm)
                    .GetField("gridFavorites", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                var instrumentsGrid = (DataGridView)typeof(MainForm)
                    .GetField("gridInstruments", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .GetValue(form)!;
                typeof(MainForm)
                    .GetField("_catalogItems", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .SetValue(form, new List<InstrumentCatalogItem>
                    {
                        new() { Id = 42, Code = "TEST", Name = "Test instrument", MinVolume = 100, MaxVolume = 1000, StepVolume = 100, LotSize = 100 }
                    });
                typeof(MainForm)
                    .GetMethod("ApplyInstrumentFilter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                    .Invoke(form, null);
                spreadToolTip = grid.Columns
                    .Cast<DataGridViewColumn>()
                    .FirstOrDefault(column => column.DataPropertyName == nameof(InstrumentConfig.SpreadPips))?.ToolTipText;
                minLotsToolTip = grid.Columns
                    .Cast<DataGridViewColumn>()
                    .FirstOrDefault(column => column.DataPropertyName == nameof(InstrumentConfig.MinLots))?.ToolTipText;
                maxLotsToolTip = grid.Columns
                    .Cast<DataGridViewColumn>()
                    .FirstOrDefault(column => column.DataPropertyName == nameof(InstrumentConfig.MaxLots))?.ToolTipText;
                stepLotsToolTip = grid.Columns
                    .Cast<DataGridViewColumn>()
                    .FirstOrDefault(column => column.DataPropertyName == nameof(InstrumentConfig.StepLots))?.ToolTipText;
                favoriteColumnCount = grid.Columns.Count;
                favoriteRowCount = grid.Rows.Count;
                instrumentRowCount = instrumentsGrid.Rows.Count;
                favoriteDisplayedCode = Convert.ToString(grid.Rows[0].Cells["FavoriteCode"].Value);
                instrumentDisplayedCode = Convert.ToString(instrumentsGrid.Rows[0].Cells["InstrumentCode"].Value);
                favoriteDisplayedId = Convert.ToString(grid.Rows[0].Cells["FavoriteId"].Value);
                instrumentDisplayedId = Convert.ToString(instrumentsGrid.Rows[0].Cells["InstrumentId"].Value);
                allFavoriteColumnsVisible = grid.Columns.Cast<DataGridViewColumn>().All(column => column.Visible);
                allInstrumentColumnsVisible = instrumentsGrid.Columns.Cast<DataGridViewColumn>().All(column => column.Visible);
                instrumentColumnsCanBeReordered = instrumentsGrid.AllowUserToOrderColumns;
                instrumentHeaderCanBeResized = instrumentsGrid.ColumnHeadersHeightSizeMode == DataGridViewColumnHeadersHeightSizeMode.EnableResizing;
                instrumentsGrid.Columns["InstrumentCode"]!.DisplayIndex = instrumentsGrid.Columns.Count - 1;
                instrumentsGrid.ColumnHeadersHeight = 37;
                var actionColumns = grid.Columns
                    .Cast<DataGridViewColumn>()
                    .OfType<DataGridViewButtonColumn>()
                    .ToArray();
                favoriteActionNames = actionColumns.Select(column => column.Name).ToArray();
                favoriteActionTexts = actionColumns.Select(column => column.Text).ToArray();
                instrumentColumnNames = instrumentsGrid.Columns
                    .Cast<DataGridViewColumn>()
                    .Select(column => column.Name)
                    .ToArray();
                favoriteColumnHeaders = grid.Columns
                    .Cast<DataGridViewColumn>()
                    .Select(column => column.HeaderText)
                    .ToArray();
                instrumentColumnHeaders = instrumentsGrid.Columns
                    .Cast<DataGridViewColumn>()
                    .Select(column => column.HeaderText)
                    .ToArray();
                autoGenerateColumnsDisabled = !grid.AutoGenerateColumns && !instrumentsGrid.AutoGenerateColumns;
            }
            catch (Exception exception)
            {
                constructionError = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        var persistedConfig = configStore.Load();
        persistedConfig.GridColumnHeaderHeights.TryGetValue("gridInstruments", out persistedInstrumentHeaderHeight);
        persistedConfig.GridColumnDisplayOrders.TryGetValue("gridInstruments", out persistedInstrumentDisplayOrder);

        Assert.Null(constructionError);
        Assert.Equal(
            "cTrader nevrací pevný spread v metadatech instrumentu. Zadej ručně typický spread v pipech; historický spread se nemění v čase.",
            spreadToolTip);
        Assert.Equal("Minimum šarže převedené z objemových metadat cTraderu.", minLotsToolTip);
        Assert.Equal("Maximum šarže převedené z objemových metadat cTraderu.", maxLotsToolTip);
        Assert.Equal("Krok šarže převedený z objemových metadat cTraderu.", stepLotsToolTip);
        Assert.Equal(16, favoriteColumnCount);
        Assert.Equal(1, favoriteRowCount);
        Assert.Equal(1, instrumentRowCount);
        Assert.Equal("TEST", favoriteDisplayedCode);
        Assert.Equal("TEST", instrumentDisplayedCode);
        Assert.Equal("42", favoriteDisplayedId);
        Assert.Equal("42", instrumentDisplayedId);
        Assert.Equal(
            ["BacktestAction", "DemoTradeAction", "MonitorAction", "StrategyAction", "RemoveFavorite"],
            favoriteActionNames);
        Assert.Equal(["Simulace", "Demo obchod", "Sledovat obchody", "Parametry strategie", "Odebrat z oblíbených"],
            favoriteActionTexts);
        Assert.Equal(
            ["InstrumentId", "InstrumentCode", "InstrumentName", "InstrumentDigits", "InstrumentMinLots", "InstrumentMaxLots", "InstrumentStepLots", "InstrumentLotSizeUnits", "FavoriteAction"],
            instrumentColumnNames);
        Assert.Contains("Kód", favoriteColumnHeaders);
        Assert.Contains("Název instrumentu", favoriteColumnHeaders);
        Assert.Contains("Kód", instrumentColumnHeaders);
        Assert.Contains("Název instrumentu", instrumentColumnHeaders);
        Assert.True(allFavoriteColumnsVisible);
        Assert.True(allInstrumentColumnsVisible);
        Assert.True(instrumentColumnsCanBeReordered);
        Assert.True(instrumentHeaderCanBeResized);
        Assert.Equal(37, persistedInstrumentHeaderHeight);
        Assert.Contains("InstrumentCode=8", persistedInstrumentDisplayOrder);
        Assert.True(autoGenerateColumnsDisabled);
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

    private static CTraderInstrumentFinancialMetadataSnapshot CreateFinancialSnapshot(
        DateTimeOffset? capturedAtUtc = null) => new()
    {
        SchemaVersion = 1,
        AccountId = 7,
        SymbolId = 42,
        InstrumentCode = "TEST",
        InstrumentName = "Test instrument",
        CapturedAtUtc = capturedAtUtc ?? DateTimeOffset.Parse("2026-12-01T10:00:00Z"),
        AccountCurrency = "EUR",
        BaseAsset = new CTraderAssetFinancialSnapshot { AssetId = 0, AssetName = "Zero asset" },
        QuoteAsset = new CTraderAssetFinancialSnapshot(),
        LotSizeRawProtocol = 100_000_000,
        LotSizeRawUnits = 1_000_000m,
        LotSizeApiUnitsDerived = 100_000_000m,
        CommissionBaseRaw = 0,
        MinVolumeRawProtocol = 0,
        MinVolumeApiUnits = 0m,
        PreciseTradingCommissionRateRaw = 12_345_678,
        PreciseTradingCommissionRateDecoded = 0.12345678m,
        CommissionTypeRaw = 1,
        CommissionType = "USD_PER_MILLION_USD",
        PnlConversionFeeRateRaw = null,
        PnlConversionFeeRateFraction = null,
        OtherInstrumentMetadata = new InstrumentFinancialMetadata
        {
            TradingCalendar = new TradingCalendarSnapshot
            {
                SymbolId = 42,
                CapturedAtUtc = (capturedAtUtc ?? DateTimeOffset.Parse("2026-12-01T10:00:00Z")).UtcDateTime,
                Source = "Synthetic test snapshot"
            }
        }
    };

    private static FinancialConditionSnapshotAuditStoredRow CreateSnapshotAuditRow(
        long snapshotId,
        string? fingerprint,
        string snapshotJson,
        DateTimeOffset capturedAtUtc) => new()
    {
        SnapshotIdRaw = snapshotId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        SnapshotId = snapshotId,
        AccountIdRaw = "7",
        AccountId = 7,
        SymbolIdRaw = "42",
        SymbolId = 42,
        SnapshotSchemaVersionRaw = "1",
        SnapshotSchemaVersion = 1,
        Fingerprint = fingerprint,
        CapturedAtUtcRaw = capturedAtUtc.ToString("O"),
        LastObservedAtUtcRaw = capturedAtUtc.ToString("O"),
        ObservationCountRaw = "1",
        ObservationCount = 1,
        SnapshotJson = snapshotJson
    };

    private static string SerializeSnapshot(CTraderInstrumentFinancialMetadataSnapshot snapshot) =>
        JsonSerializer.Serialize(snapshot,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });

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

    private static async Task<SqliteConnection> OpenDatabaseAsync(string path, bool pooling = true)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5,
            Pooling = pooling
        }.ToString());
        await connection.OpenAsync();
        return connection;
    }

    private static void AssertFavoriteColumn(IReadOnlyDictionary<string, DataGridViewColumn> columns,
        string name, string dataPropertyName, string headerText, Type columnType)
    {
        Assert.True(columns.TryGetValue(name, out var column), $"Chybí sloupec {name}.");
        Assert.Equal(columnType, column!.GetType());
        Assert.True(column.Visible, $"Sloupec {name} není viditelný.");
        Assert.Equal(headerText, column.HeaderText);
        Assert.Equal(dataPropertyName, column.DataPropertyName);
    }

    private static void AssertInstrumentColumn(IReadOnlyDictionary<string, DataGridViewColumn> columns,
        string name, string dataPropertyName, string headerText, Type columnType) =>
        AssertFavoriteColumn(columns, name, dataPropertyName, headerText, columnType);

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

    private sealed class TestDataDirectory : IAsyncDisposable, IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "GalileoTrading.Tests", Guid.NewGuid().ToString("N"));
        public string ExecutableDirectory => Path.Combine(Root, "application");
        public string LocalAppDataDirectory => Path.Combine(Root, "local");
        public string PreferredConfigPath => Path.Combine(ExecutableDirectory, "galileotrading.json");
        public string PreferredDatabasePath => Path.Combine(ExecutableDirectory, "galileotrading.db");
        public string FallbackConfigPath => Path.Combine(LocalAppDataDirectory, "GalileoTrading", "galileotrading.json");
        public string FallbackDatabasePath => Path.Combine(LocalAppDataDirectory, "GalileoTrading", "galileotrading.db");

        public AppDataPathResolver CreateResolver(Func<string, bool>? directoryWritable = null) =>
            new(ExecutableDirectory, LocalAppDataDirectory, directoryWritable);

        public HistoryDatabase CreateDatabase() => new(CreateResolver());

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
