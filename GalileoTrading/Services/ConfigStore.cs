using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class ConfigStore
{
    private readonly string _path = GetConfigPath();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string GetConfigPath()
    {
        // Prefer a file next to the EXE (also works with PublishSingleFile).
        // If the EXE is installed in a protected folder, use the user's local app-data folder.
        string besideExe = Path.Combine(AppContext.BaseDirectory, "galileotrading.json");
        try
        {
            string? directory = Path.GetDirectoryName(besideExe);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                string probe = Path.Combine(directory, ".gt_write_test");
                using (File.Create(probe)) { }
                File.Delete(probe);
                return besideExe;
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }

        string fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GalileoTrading");
        Directory.CreateDirectory(fallback);
        return Path.Combine(fallback, "galileotrading.json");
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
