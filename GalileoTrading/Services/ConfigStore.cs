using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class ConfigStore
{
    private readonly string _path;
    private bool _loaded;
    private string? _loadedContents;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public ConfigStore(AppDataPathResolver? pathResolver = null)
    {
        _path = (pathResolver ?? new AppDataPathResolver()).ResolvePaths().ConfigFilePath;
    }

    public string ConfigPath => _path;

    public AppConfig Load()
    {
        _loaded = false;
        _loadedContents = null;
        string? contents;
        try
        {
            contents = ReadConfigIfPresent(_path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($"Konfiguraci '{_path}' nelze přečíst.", exception);
        }

        if (contents is null)
        {
            _loaded = true;
            return new AppConfig();
        }

        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(contents, JsonOptions)
                ?? throw new JsonException("JSON obsahuje null místo objektu konfigurace.");
            _loadedContents = contents;
            _loaded = true;
            return config;
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"Konfigurace '{_path}' je poškozená nebo nemá očekávaný formát. Původní soubor nebyl změněn.", exception);
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (!_loaded)
            throw new InvalidOperationException("Konfiguraci nelze uložit, dokud nebylo úspěšně dokončeno její načtení.");
        if (!string.Equals(ReadConfigIfPresent(_path), _loadedContents, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Konfigurace '{_path}' se od načtení změnila. Uložení bylo zastaveno, aby nedošlo k přepsání novějších dat.");

        string temporaryPath = _path + $".{Guid.NewGuid():N}.tmp";
        byte[] contents = JsonSerializer.SerializeToUtf8Bytes(config, JsonOptions);
        try
        {
            if (File.Exists(_path) && (File.GetAttributes(_path) & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException($"Konfigurace '{_path}' je označena pouze pro čtení.");

            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough))
            {
                stream.Write(contents);
                stream.Flush(flushToDisk: true);
            }

            PreserveExistingFileSecurity(temporaryPath);
            if (File.Exists(_path))
            {
                try
                {
                    File.Replace(temporaryPath, _path, destinationBackupFileName: null);
                }
                catch (UnauthorizedAccessException)
                {
                    WriteExistingFileInPlace(contents);
                }
            }
            else
            {
                File.Move(temporaryPath, _path);
            }
            _loadedContents = Encoding.UTF8.GetString(contents);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try
                {
                    File.Delete(temporaryPath);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    private void WriteExistingFileInPlace(byte[] contents)
    {
        byte[] originalContents = File.ReadAllBytes(_path);
        if (!string.Equals(Encoding.UTF8.GetString(originalContents), _loadedContents, StringComparison.Ordinal))
            throw new InvalidOperationException(
                $"Konfigurace '{_path}' se před náhradním zápisem změnila. Novější data nebyla přepsána.");

        using var stream = new FileStream(_path, FileMode.Open, FileAccess.Write, FileShare.None,
            4096, FileOptions.WriteThrough);
        try
        {
            stream.SetLength(0);
            stream.Position = 0;
            stream.Write(contents);
            stream.Flush(flushToDisk: true);
        }
        catch (Exception writeException)
        {
            try
            {
                stream.SetLength(0);
                stream.Position = 0;
                stream.Write(originalContents);
                stream.Flush(flushToDisk: true);
            }
            catch (Exception restoreException)
            {
                throw new AggregateException(
                    $"Uložení konfigurace '{_path}' selhalo a obnovení původního obsahu také nebylo možné.",
                    writeException, restoreException);
            }

            throw new IOException(
                $"Atomické nahrazení konfigurace '{_path}' není povoleno. Zápis selhal a původní obsah byl obnoven.",
                writeException);
        }
    }

    private void PreserveExistingFileSecurity(string temporaryPath)
    {
        if (!File.Exists(_path) || !OperatingSystem.IsWindows())
            return;

        try
        {
            var original = new FileInfo(_path);
            var temporary = new FileInfo(temporaryPath);
            FileAttributes attributes = original.Attributes;
            temporary.Attributes = attributes & ~FileAttributes.ReadOnly;

            var security = original.GetAccessControl(
                System.Security.AccessControl.AccessControlSections.Owner |
                System.Security.AccessControl.AccessControlSections.Group |
                System.Security.AccessControl.AccessControlSections.Access);
            temporary.SetAccessControl(security);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException or System.Security.AccessControl.PrivilegeNotHeldException)
        {
            throw new InvalidOperationException(
                $"Oprávnění původní konfigurace '{_path}' se nepodařilo zachovat. Soubor nebyl nahrazen.", exception);
        }
    }

    private static string? ReadConfigIfPresent(string path)
    {
        try
        {
            _ = File.GetAttributes(path);
            return File.ReadAllText(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    public static string Protect(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        byte[] encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    public static string Unprotect(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        byte[] decrypted = ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(decrypted);
    }
}
