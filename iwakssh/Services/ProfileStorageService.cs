using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using iwakssh.Models;

namespace iwakssh.Services;

public sealed class AppUserSettings
{
    public string ThemeVariant { get; set; } = "LiquidGlass";
    public bool AutoScrollTerminal { get; set; } = true;
    public int DefaultSshPort { get; set; } = 22;
}

public sealed class ProfileStorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private readonly string _storageDir;
    private readonly string _legacyDir;
    private readonly string _profilesPath;
    private readonly string _historyPath;
    private readonly string _settingsPath;

    public ProfileStorageService()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _storageDir = Path.Combine(appData, "SshIwak");
        _legacyDir = Path.Combine(appData, "SshTerminal");
        _profilesPath = Path.Combine(_storageDir, "profiles.json");
        _historyPath = Path.Combine(_storageDir, "history.json");
        _settingsPath = Path.Combine(_storageDir, "settings.json");

        MigrateLegacyStorageIfNeeded();
    }

    private void MigrateLegacyStorageIfNeeded()
    {
        try
        {
            if (Directory.Exists(_storageDir) || !Directory.Exists(_legacyDir))
                return;

            Directory.CreateDirectory(_storageDir);
            foreach (string file in Directory.GetFiles(_legacyDir, "*.json"))
            {
                string dest = Path.Combine(_storageDir, Path.GetFileName(file));
                if (!File.Exists(dest))
                    File.Copy(file, dest);
            }
        }
        catch
        {
            // Ignore migration issues.
        }
    }

    public List<SshProfile> LoadProfiles()
    {
        try
        {
            if (File.Exists(_profilesPath))
            {
                string json = File.ReadAllText(_profilesPath);
                var loaded = JsonSerializer.Deserialize<List<SshProfile>>(json, JsonOptions);
                if (loaded is { Count: > 0 })
                {
                    foreach (var p in loaded)
                    {
                        p.Password = UnprotectString(p.EncryptedPassword);
                        p.KeyPassphrase = UnprotectString(p.EncryptedPassphrase);
                    }
                    return loaded;
                }
            }
        }
        catch
        {
            // Fall back to starter profiles if JSON is unreadable.
        }

        return
        [
            new SshProfile
            {
                Name = "Linux Server",
                Host = "192.168.1.10",
                Port = 22,
                Username = "root",
                IconKind = SessionIconKind.LinuxTux
            },
            new SshProfile
            {
                Name = "Web Server",
                Host = "192.168.1.25",
                Port = 22,
                Username = "ubuntu",
                IconKind = SessionIconKind.ServerStack
            }
        ];
    }

    public void SaveProfiles(IEnumerable<SshProfile> profiles)
    {
        Directory.CreateDirectory(_storageDir);
        var serialized = profiles.Select(p => new SshProfile
        {
            Id = p.Id,
            Name = p.Name,
            Host = p.Host,
            Port = p.Port,
            Username = p.Username,
            AuthMethod = p.AuthMethod,
            EncryptedPassword = ProtectString(p.Password),
            PrivateKeyPath = p.PrivateKeyPath,
            EncryptedPassphrase = ProtectString(p.KeyPassphrase),
            IconKind = p.IconKind,
            LastConnectedAt = p.LastConnectedAt
        }).ToList();

        File.WriteAllText(_profilesPath, JsonSerializer.Serialize(serialized, JsonOptions));
    }

    public List<ConnectionHistoryItem> LoadHistory()
    {
        try
        {
            if (File.Exists(_historyPath))
            {
                string json = File.ReadAllText(_historyPath);
                return JsonSerializer.Deserialize<List<ConnectionHistoryItem>>(json, JsonOptions) ?? [];
            }
        }
        catch
        {
            // Ignore malformed history.
        }

        return
        [
            new ConnectionHistoryItem
            {
                ProfileName = "Linux Server",
                Endpoint = "root@192.168.1.10:22",
                Timestamp = DateTime.Now.AddMinutes(-12),
                Status = "Preview",
                Note = "Ubuntu 24.04 LTS local preview session"
            }
        ];
    }

    public void SaveHistory(IEnumerable<ConnectionHistoryItem> items)
    {
        Directory.CreateDirectory(_storageDir);
        File.WriteAllText(_historyPath, JsonSerializer.Serialize(items.Take(100), JsonOptions));
    }

    public AppUserSettings LoadSettings()
    {
        try
        {
            if (File.Exists(_settingsPath))
            {
                string json = File.ReadAllText(_settingsPath);
                return JsonSerializer.Deserialize<AppUserSettings>(json, JsonOptions) ?? new AppUserSettings();
            }
        }
        catch
        {
            // Fall back to defaults.
        }

        return new AppUserSettings();
    }

    public void SaveSettings(AppUserSettings settings)
    {
        try
        {
            Directory.CreateDirectory(_storageDir);
            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, JsonOptions));
        }
        catch
        {
            // Ignore write errors.
        }
    }

    private static string ProtectString(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        byte[] input = Encoding.UTF8.GetBytes(plainText);
        byte[]? protectedBytes = DpapiProtect(input);
        return protectedBytes != null ? Convert.ToBase64String(protectedBytes) : string.Empty;
    }

    private static string UnprotectString(string cipherBase64)
    {
        if (string.IsNullOrWhiteSpace(cipherBase64))
            return string.Empty;

        try
        {
            byte[] input = Convert.FromBase64String(cipherBase64);
            byte[]? plainBytes = DpapiUnprotect(input);
            return plainBytes != null ? Encoding.UTF8.GetString(plainBytes) : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn,
        string? szDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn,
        IntPtr ppszDataDescr,
        IntPtr pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DataBlob pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static byte[]? DpapiProtect(byte[] plainBytes)
    {
        var inBlob = new DataBlob();
        var outBlob = new DataBlob();
        try
        {
            inBlob.cbData = plainBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(plainBytes.Length);
            Marshal.Copy(plainBytes, 0, inBlob.pbData, plainBytes.Length);

            if (!CryptProtectData(ref inBlob, "SshIwakCredential", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1 /* CRYPTPROTECT_UI_FORBIDDEN */, out outBlob))
                return null;

            byte[] result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }

    private static byte[]? DpapiUnprotect(byte[] cipherBytes)
    {
        var inBlob = new DataBlob();
        var outBlob = new DataBlob();
        try
        {
            inBlob.cbData = cipherBytes.Length;
            inBlob.pbData = Marshal.AllocHGlobal(cipherBytes.Length);
            Marshal.Copy(cipherBytes, 0, inBlob.pbData, cipherBytes.Length);

            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1 /* CRYPTPROTECT_UI_FORBIDDEN */, out outBlob))
                return null;

            byte[] result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            if (inBlob.pbData != IntPtr.Zero) Marshal.FreeHGlobal(inBlob.pbData);
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
        }
    }
}
