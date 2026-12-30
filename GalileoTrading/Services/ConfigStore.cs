using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class ConfigStore
{
    private readonly string _path;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public ConfigStore(AppDataPathResolver? pathResolver = null)
    {
        _path = (pathResolver ?? new AppDataPathResolver()).ResolvePaths().ConfigFilePath;
    }

    public AppConfig Load()
    {
        if (!File.Exists(_path)) return new AppConfig();
        try { return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(_path), JsonOptions) ?? new AppConfig(); }
        catch { return new AppConfig(); }
    }

    public void Save(AppConfig config) => File.WriteAllText(_path, JsonSerializer.Serialize(config, JsonOptions));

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
