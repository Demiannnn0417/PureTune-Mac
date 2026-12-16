using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace CloudLitePlayer.Services;

/// <summary>
/// Platform-aware application data locations. On macOS data lives in
/// ~/Library/Application Support/PureTune (the Apple convention) instead of %AppData%\CloudLitePlayer.
/// Set PURETUNE_DATA_DIR to isolate tests or run in portable mode.
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "PureTune";

    public static string DataDirectory { get; } = ResolveDataDirectory();

    public static string LogsDirectory => Path.Combine(DataDirectory, "logs");
    public static string CoversDirectory => Path.Combine(DataDirectory, "covers");
    public static string PlaylistsCacheDirectory => Path.Combine(DataDirectory, "playlists");
    public static string TempDirectory => Path.Combine(Path.GetTempPath(), AppFolderName);

    public static string DataFile(string fileName) => Path.Combine(DataDirectory, fileName);

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(CoversDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }

    private static string ResolveDataDirectory()
    {
        var overrideDir = Environment.GetEnvironmentVariable("PURETUNE_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDir))
            return Path.GetFullPath(overrideDir);

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, "Library", "Application Support", AppFolderName);
        }

        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, AppFolderName);
    }
}

/// <summary>Stores embedded local artwork extracted from MP3/FLAC tags in the cover cache.</summary>
public static class EmbeddedCoverStore
{
    public const string Prefix = "embedded:";

    public static string CacheEmbeddedCover(byte[]? bytes)
    {
        if (bytes == null || bytes.Length == 0) return string.Empty;
        string key = Prefix + Convert.ToHexString(SHA256.HashData(bytes));
        string file = Path.Combine(AppPaths.CoversDirectory, $"{HashKey(key)}.jpg");
        try
        {
            Directory.CreateDirectory(AppPaths.CoversDirectory);
            if (!File.Exists(file) || new FileInfo(file).Length != bytes.Length)
                File.WriteAllBytes(file, bytes);
            return key;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return string.Empty;
        }
    }

    public static string? ResolveEmbeddedCoverPath(string key)
    {
        if (!key.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        string file = Path.Combine(AppPaths.CoversDirectory, $"{HashKey(key)}.jpg");
        return File.Exists(file) ? file : null;
    }

    public static string HashKey(string input)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash.AsSpan(0, 10)).ToLowerInvariant();
    }
}
