namespace GalileoTrading.Services;

public sealed record AppDataPaths(
    string BaseDirectory,
    string ConfigFilePath,
    string DatabaseFilePath,
    string PreferredConfigFilePath,
    string PreferredDatabaseFilePath,
    bool UsesFallback);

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
            if (TryPrepareWritableDirectory(_executableDirectory))
            {
                _resolvedPaths = new AppDataPaths(_executableDirectory, preferredConfig, preferredDatabase,
                    preferredConfig, preferredDatabase, UsesFallback: false);
                return _resolvedPaths;
            }

            string fallbackDirectory = Path.Combine(_localAppDataDirectory, ApplicationDirectoryName);
            try
            {
                Directory.CreateDirectory(fallbackDirectory);
                if (!IsDirectoryWritable(fallbackDirectory))
                    throw new UnauthorizedAccessException("Adresář fallbacku není zapisovatelný.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"Nelze použít adresář aplikace ani fallback '{fallbackDirectory}'.", exception);
            }

            string configPath = Path.Combine(fallbackDirectory, ConfigFileName);
            string databasePath = Path.Combine(fallbackDirectory, DatabaseFileName);
            MigrateConfigIfNeeded(preferredConfig, configPath);
            _resolvedPaths = new AppDataPaths(fallbackDirectory, configPath, databasePath,
                preferredConfig, preferredDatabase, UsesFallback: true);
            return _resolvedPaths;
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

    private static void MigrateConfigIfNeeded(string preferredPath, string fallbackPath)
    {
        if (!File.Exists(preferredPath) || File.Exists(fallbackPath))
            return;

        string temporaryPath = fallbackPath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(preferredPath, temporaryPath);
            if (new FileInfo(preferredPath).Length != new FileInfo(temporaryPath).Length ||
                !File.ReadAllBytes(preferredPath).AsSpan().SequenceEqual(File.ReadAllBytes(temporaryPath)))
                throw new IOException("Kopie konfigurace neodpovídá původnímu souboru.");

            File.Move(temporaryPath, fallbackPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
            throw new InvalidOperationException(
                $"Konfiguraci '{preferredPath}' se nepodařilo bezpečně zkopírovat do '{fallbackPath}'.", exception);
        }
    }

    private static string GetExecutableDirectory()
    {
        string executablePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Nelze určit cestu ke spuštěnému EXE pro bezpečné umístění dat aplikace.");
        return Path.GetDirectoryName(executablePath)
            ?? throw new InvalidOperationException("Nelze určit adresář spuštěného EXE pro umístění dat aplikace.");
    }
}
