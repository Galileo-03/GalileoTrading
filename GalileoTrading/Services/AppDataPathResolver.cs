using Microsoft.Data.Sqlite;

namespace GalileoTrading.Services;

public sealed record AppDataPaths(string ConfigFilePath, string DatabaseFilePath);

public sealed class AppDataPathResolver
{
    private const string ApplicationDirectoryName = "GalileoTrading";
    private const string ConfigFileName = "galileotrading.json";
    private const string DatabaseFileName = "galileotrading.db";

    private readonly string _executableDirectory;
    private readonly string _localAppDataDirectory;
    private readonly Func<string, bool>? _directoryWritable;
    private readonly object _sync = new();
    private AppDataPaths? _resolvedPaths;

    public AppDataPathResolver(
        string? executableDirectory = null,
        string? localAppDataDirectory = null,
        Func<string, bool>? directoryWritable = null)
    {
        _executableDirectory = Path.GetFullPath(executableDirectory ?? GetExecutableDirectory());
        _localAppDataDirectory = Path.GetFullPath(localAppDataDirectory ??
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        _directoryWritable = directoryWritable;
    }

    public AppDataPaths ResolvePaths()
    {
        lock (_sync)
        {
            if (_resolvedPaths is not null)
                return _resolvedPaths;

            string preferredConfig = Path.Combine(_executableDirectory, ConfigFileName);
            string preferredDatabase = Path.Combine(_executableDirectory, DatabaseFileName);
            string fallbackDirectory = Path.Combine(_localAppDataDirectory, ApplicationDirectoryName);
            string fallbackConfig = Path.Combine(fallbackDirectory, ConfigFileName);
            string fallbackDatabase = Path.Combine(fallbackDirectory, DatabaseFileName);
            bool preferredDirectoryWritable = TryPrepareWritableDirectory(_executableDirectory);
            string baseDirectory = preferredDirectoryWritable
                ? _executableDirectory
                : EnsureWritableFallbackDirectory(fallbackDirectory);

            string configPath = ResolveFilePath(preferredConfig, fallbackConfig, baseDirectory,
                "konfigurace", AreConfigFilesEqual);
            string databasePath = ResolveFilePath(preferredDatabase, fallbackDatabase, baseDirectory,
                "databáze", AreDatabaseFilesEqual);
            _resolvedPaths = new AppDataPaths(configPath, databasePath);
            return _resolvedPaths;
        }
    }

    private string ResolveFilePath(
        string preferredPath,
        string fallbackPath,
        string newFileDirectory,
        string dataDescription,
        Func<string, string, bool> areEqual)
    {
        bool preferredExists = FileExists(preferredPath);
        bool fallbackExists = !PathsEqual(preferredPath, fallbackPath) && FileExists(fallbackPath);

        if (preferredExists && fallbackExists)
        {
            bool equal;
            try
            {
                equal = areEqual(preferredPath, fallbackPath);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SqliteException or InvalidOperationException)
            {
                throw new InvalidOperationException(
                    $"Nelze bezpečně ověřit obě kopie {dataDescription}: '{preferredPath}' a '{fallbackPath}'. Inicializace byla zastavena.", exception);
            }

            if (!equal)
                throw CreateConflictException(dataDescription, preferredPath, fallbackPath);

            bool preferredUsable = CanUseExistingFile(preferredPath, out string preferredFailure);
            bool fallbackUsable = CanUseExistingFile(fallbackPath, out string fallbackFailure);
            if (preferredUsable)
                return preferredPath;
            if (fallbackUsable)
                return fallbackPath;

            throw new InvalidOperationException(
                $"Obě obsahově shodné kopie {dataDescription} existují, ale ani jednu nelze bezpečně používat. " +
                $"'{preferredPath}': {preferredFailure} '{fallbackPath}': {fallbackFailure}");
        }

        if (preferredExists || fallbackExists)
        {
            string existingPath = preferredExists ? preferredPath : fallbackPath;
            if (CanUseExistingFile(existingPath, out string failure))
                return existingPath;

            string otherPath = preferredExists ? fallbackPath : preferredPath;
            throw new InvalidOperationException(
                $"Existující {dataDescription} '{existingPath}' nelze bezpečně používat ({failure}). " +
                $"Druhé umístění '{otherPath}' neobsahuje ověřenou shodnou kopii; aplikace proto nepřepne na jiné úložiště.");
        }

        if (PathsEqual(preferredPath, fallbackPath))
            return preferredPath;
        return Path.Combine(newFileDirectory, Path.GetFileName(preferredPath));
    }

    private bool CanUseExistingFile(string path, out string failure)
    {
        try
        {
            string directory = Path.GetDirectoryName(path)!;
            if (!IsDirectoryWritable(directory))
            {
                failure = $"adresář '{directory}' není zapisovatelný";
                return false;
            }

            if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
            {
                failure = "soubor je označen pouze pro čtení";
                return false;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite,
                FileShare.ReadWrite | FileShare.Delete);
            failure = string.Empty;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            failure = exception.Message;
            return false;
        }
    }

    private bool TryPrepareWritableDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            return IsDirectoryWritable(directory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private string EnsureWritableFallbackDirectory(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            if (!IsDirectoryWritable(directory))
                throw new UnauthorizedAccessException("Adresář fallbacku není zapisovatelný.");
            return directory;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"Nelze použít adresář aplikace ani fallback '{directory}'.", exception);
        }
    }

    private bool IsDirectoryWritable(string directory)
    {
        if (_directoryWritable is not null)
            return _directoryWritable(directory);

        string probePath = Path.Combine(directory, $".galileotrading-write-test-{Guid.NewGuid():N}");
        try
        {
            using (new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
            File.Delete(probePath);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool FileExists(string path)
    {
        try
        {
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.Directory) != 0)
                throw new InvalidOperationException($"Datová cesta '{path}' označuje adresář, nikoli soubor.");
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
            throw new InvalidOperationException($"Nelze zjistit stav datového souboru '{path}'.", exception);
        }
    }

    private static bool AreConfigFilesEqual(string firstPath, string secondPath) =>
        File.ReadAllBytes(firstPath).AsSpan().SequenceEqual(File.ReadAllBytes(secondPath));

    private static bool AreDatabaseFilesEqual(string firstPath, string secondPath)
    {
        string snapshotDirectory = Path.Combine(Path.GetTempPath(), $"GalileoTrading-compare-{Guid.NewGuid():N}");
        Directory.CreateDirectory(snapshotDirectory);
        Exception? comparisonException = null;
        try
        {
            string firstSnapshot = Path.Combine(snapshotDirectory, "first.db");
            string secondSnapshot = Path.Combine(snapshotDirectory, "second.db");
            for (int attempt = 0; ; attempt++)
            {
        try
        {
                    CreateDatabaseSnapshot(firstPath, firstSnapshot);
                    CreateDatabaseSnapshot(secondPath, secondSnapshot);
                    return AreDatabaseSnapshotsEqual(firstSnapshot, secondSnapshot);
                }
                catch (SqliteException exception) when (IsBusyOrLocked(exception) && attempt < 3)
                {
                    TryDeleteSnapshot(firstSnapshot);
                    TryDeleteSnapshot(secondSnapshot);
                    Thread.Sleep(100 * (attempt + 1));
                }
            }
        }
        catch (Exception exception)
        {
            comparisonException = exception;
            throw;
        }
        finally
        {
            try
            {
                Directory.Delete(snapshotDirectory, recursive: true);
            }
            catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
            {
                if (comparisonException is null)
                {
                    throw new InvalidOperationException(
                        $"Dočasný adresář snapshotu '{snapshotDirectory}' se nepodařilo odstranit.", cleanupException);
                }
            }
        }
    }

    private static void CreateDatabaseSnapshot(string sourcePath, string snapshotPath)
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
            DataSource = snapshotPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5,
            Pooling = false
        };
        using var source = new SqliteConnection(sourceBuilder.ToString());
        source.Open();
        VerifySqliteIntegrity(source);
        using var destination = new SqliteConnection(destinationBuilder.ToString());
        destination.Open();
        source.BackupDatabase(destination);
        VerifySqliteIntegrity(destination);
    }

    private static bool AreDatabaseSnapshotsEqual(string firstPath, string secondPath)
    {
        using var first = OpenReadOnlyDatabase(firstPath);
        using var second = OpenReadOnlyDatabase(secondPath);
        if (ReadPragmaInt(first, "user_version") != ReadPragmaInt(second, "user_version") ||
            ReadPragmaInt(first, "application_id") != ReadPragmaInt(second, "application_id"))
            return false;

        const string schemaQuery = "SELECT type, name, tbl_name, sql FROM sqlite_schema ORDER BY type, name, tbl_name, sql;";
        if (!QueryResultsEqual(first, schemaQuery, second, schemaQuery))
            return false;

        List<string> firstTables = ReadTableNames(first);
        List<string> secondTables = ReadTableNames(second);
        if (!firstTables.SequenceEqual(secondTables, StringComparer.Ordinal))
            return false;

        foreach (string table in firstTables)
        {
            string quotedTable = QuoteIdentifier(table);
            List<string> columns = ReadColumnNames(first, quotedTable);
            if (!columns.SequenceEqual(ReadColumnNames(second, quotedTable), StringComparer.Ordinal))
                return false;

            string orderBy = columns.Count == 0 ? string.Empty :
                " ORDER BY " + string.Join(", ", columns.Select(QuoteIdentifier));
            string query = $"SELECT * FROM {quotedTable}{orderBy};";
            if (!QueryResultsEqual(first, query, second, query))
                return false;
        }

        return true;
    }

    private static SqliteConnection OpenReadOnlyDatabase(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            DefaultTimeout = 5,
            Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }

    private static int ReadPragmaInt(SqliteConnection connection, string pragma)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"PRAGMA {pragma};";
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static List<string> ReadTableNames(SqliteConnection connection)
    {
        var names = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_schema WHERE type = 'table' ORDER BY name;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
            names.Add(reader.GetString(0));
        return names;
    }

    private static List<string> ReadColumnNames(SqliteConnection connection, string quotedTable)
    {
        var columns = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT * FROM {quotedTable} LIMIT 0;";
        using var reader = command.ExecuteReader();
        for (int index = 0; index < reader.FieldCount; index++)
            columns.Add(reader.GetName(index));
        return columns;
    }

    private static bool QueryResultsEqual(SqliteConnection first, string query, SqliteConnection second, string secondQuery)
    {
        using var firstCommand = first.CreateCommand();
        firstCommand.CommandText = query;
        using var secondCommand = second.CreateCommand();
        secondCommand.CommandText = secondQuery;
        using var firstReader = firstCommand.ExecuteReader();
        using var secondReader = secondCommand.ExecuteReader();
        if (firstReader.FieldCount != secondReader.FieldCount)
            return false;

        while (true)
        {
            bool firstHasRow = firstReader.Read();
            bool secondHasRow = secondReader.Read();
            if (firstHasRow != secondHasRow)
                return false;
            if (!firstHasRow)
                return true;

            for (int index = 0; index < firstReader.FieldCount; index++)
            {
                object firstValue = firstReader.GetValue(index);
                object secondValue = secondReader.GetValue(index);
                if (firstValue is byte[] firstBytes && secondValue is byte[] secondBytes)
                {
                    if (!firstBytes.AsSpan().SequenceEqual(secondBytes))
                        return false;
                }
                else if (firstValue.GetType() != secondValue.GetType() || !Equals(firstValue, secondValue))
                {
                    return false;
                }
            }
        }
        }

    private static string QuoteIdentifier(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static void VerifySqliteIntegrity(SqliteConnection connection)
        {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        if (!string.Equals(Convert.ToString(command.ExecuteScalar()), "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SQLite integrity_check nevrátil 'ok'.");
        }

    private static InvalidOperationException CreateConflictException(string description, string preferredPath, string fallbackPath) =>
        new($"Konflikt {description}: existují dvě rozdílné kopie.\n" +
            $"Kopie vedle EXE: '{preferredPath}'\nKopie v LocalAppData: '{fallbackPath}'\n" +
            "Aplikace nepřepíše, nesmaže ani automaticky nesloučí žádnou kopii. Rozhodněte ručně, kterou kopii zachovat.");

    private static bool PathsEqual(string firstPath, string secondPath) =>
        string.Equals(Path.GetFullPath(firstPath), Path.GetFullPath(secondPath), StringComparison.OrdinalIgnoreCase);

    private static void TryDeleteSnapshot(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool IsBusyOrLocked(SqliteException exception) =>
        (exception.SqliteErrorCode & 0xFF) is 5 or 6;

    private static string GetExecutableDirectory()
    {
        string executablePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Nelze určit cestu ke spuštěnému EXE pro bezpečné umístění dat aplikace.");
        return Path.GetDirectoryName(executablePath)
            ?? throw new InvalidOperationException("Nelze určit adresář spuštěného EXE pro umístění dat aplikace.");
    }
}
