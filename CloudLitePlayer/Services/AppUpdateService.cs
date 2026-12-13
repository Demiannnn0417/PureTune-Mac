using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace CloudLitePlayer.Services;

public sealed record ReleaseUpdateInfo(
    bool HasUpdate,
    string CurrentVersion,
    string LatestVersion,
    string ReleaseNotes,
    string ReleasePageUrl,
    string? DownloadUrl,
    string? AssetFileName,
    long AssetSizeBytes);

/// <summary>
/// 检查 GitHub 仓库（i-han9/PureTune）最新 Release，支持一键下载并自动替换重启。
/// </summary>
public static class AppUpdateService
{
    public const string RepoOwner = "i-han9";
    public const string RepoName = "PureTune";
    private const string LatestReleaseApi = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PureTune", AppSettings.CurrentAppVersion));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static async Task<ReleaseUpdateInfo> CheckLatestReleaseAsync(CancellationToken ct = default)
    {
        using var resp = await Http.GetAsync(LatestReleaseApi, ct);
        resp.EnsureSuccessStatusCode();

        await using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;

        string tagName = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? string.Empty).Trim() : string.Empty;
        string htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? $"https://github.com/{RepoOwner}/{RepoName}/releases") : $"https://github.com/{RepoOwner}/{RepoName}/releases";
        string body = root.TryGetProperty("body", out var bodyEl) ? (bodyEl.GetString() ?? string.Empty).Trim() : string.Empty;

        string latestVerStr = tagName.TrimStart('v', 'V');
        bool hasUpdate = IsNewerVersion(latestVerStr, AppSettings.CurrentAppVersion);

        string? downloadUrl = null;
        string? assetName = null;
        long assetSize = 0;

        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            // 优先匹配可直接覆盖运行的 .exe 单文件包，其次 .zip
            foreach (var asset in assetsEl.EnumerateArray())
            {
                string name = asset.TryGetProperty("name", out var nEl) ? (nEl.GetString() ?? string.Empty) : string.Empty;
                string dl = asset.TryGetProperty("browser_download_url", out var dEl) ? (dEl.GetString() ?? string.Empty) : string.Empty;
                long sz = asset.TryGetProperty("size", out var sEl) && sEl.TryGetInt64(out var parsedSz) ? parsedSz : 0;

                if (string.IsNullOrWhiteSpace(dl)) continue;
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = dl;
                    assetName = name;
                    assetSize = sz;
                    break;
                }
                if (downloadUrl == null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    downloadUrl = dl;
                    assetName = name;
                    assetSize = sz;
                }
            }
        }

        return new ReleaseUpdateInfo(
            hasUpdate,
            AppSettings.CurrentAppVersion,
            string.IsNullOrEmpty(latestVerStr) ? tagName : latestVerStr,
            body,
            htmlUrl,
            downloadUrl,
            assetName,
            assetSize);
    }

    public static bool IsNewerVersion(string remoteVersion, string localVersion)
    {
        if (Version.TryParse(NormalizeVersion(remoteVersion), out var remote) &&
            Version.TryParse(NormalizeVersion(localVersion), out var local))
        {
            return remote > local;
        }
        return !string.IsNullOrWhiteSpace(remoteVersion) &&
               !string.Equals(remoteVersion.Trim(), localVersion.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeVersion(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "0.0.0";
        string cleaned = raw.Trim().TrimStart('v', 'V');
        int dash = cleaned.IndexOfAny(['-', '+']);
        if (dash > 0) cleaned = cleaned[..dash];
        return cleaned;
    }

    public static async Task<string> DownloadAssetAsync(
        string downloadUrl,
        string fileName,
        IProgress<(long Downloaded, long Total)>? progress,
        CancellationToken ct = default)
    {
        string updateDir = Path.Combine(Path.GetTempPath(), "PureTune_Update");
        Directory.CreateDirectory(updateDir);
        string safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName)) safeName = "PureTune_update.exe";
        string destPath = Path.Combine(updateDir, safeName);
        string tmpPath = destPath + ".downloading";

        using var dlClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        dlClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("PureTune", AppSettings.CurrentAppVersion));

        using var resp = await dlClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        long totalBytes = resp.Content.Headers.ContentLength ?? -1;
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(tmpPath))
        {
            var buffer = new byte[81920];
            long downloaded = 0;
            int read;
            long lastReportTicks = 0;
            while ((read = await src.ReadAsync(buffer, ct)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct);
                downloaded += read;
                long now = Environment.TickCount64;
                if (now - lastReportTicks >= 120 || read == 0)
                {
                    lastReportTicks = now;
                    progress?.Report((downloaded, totalBytes));
                }
            }
            progress?.Report((downloaded, totalBytes));
        }

        // 基本完整性检查：EXE 必须以 MZ 开头且大于 1MB
        if (destPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            var fi = new FileInfo(tmpPath);
            if (fi.Length < 1024 * 1024)
            {
                try { File.Delete(tmpPath); } catch { }
                throw new InvalidDataException("下载的安装包体积异常，已中止替换");
            }
            byte[] header = new byte[2];
            using (var fs = File.OpenRead(tmpPath))
                _ = fs.Read(header, 0, 2);
            if (header[0] != (byte)'M' || header[1] != (byte)'Z')
            {
                try { File.Delete(tmpPath); } catch { }
                throw new InvalidDataException("下载文件不是有效的 Windows 可执行程序");
            }
        }

        File.Move(tmpPath, destPath, overwrite: true);
        return destPath;
    }

    /// <summary>
    /// 启动独立更新批处理：等待当前进程退出 -> 覆盖原 exe -> 自动重启新版本并清理临时脚本。
    /// </summary>
    public static bool LaunchSelfReplaceAndRestart(string downloadedExePath)
    {
        string? currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe) || !File.Exists(downloadedExePath))
            return false;

        int pid = Environment.ProcessId;
        string updateDir = Path.GetDirectoryName(downloadedExePath) ?? Path.GetTempPath();
        string scriptPath = Path.Combine(updateDir, "apply_puretune_update.cmd");

        string script = $"""
            @echo off
            chcp 65001 >nul
            :waitloop
            tasklist /FI "PID eq {pid}" 2>nul | find "{pid}" >nul
            if not errorlevel 1 (
                timeout /t 1 /nobreak >nul
                goto waitloop
            )
            timeout /t 1 /nobreak >nul
            copy /Y "{downloadedExePath}" "{currentExe}" >nul
            if errorlevel 1 (
                timeout /t 2 /nobreak >nul
                copy /Y "{downloadedExePath}" "{currentExe}" >nul
            )
            start "" "{currentExe}"
            del /F /Q "{downloadedExePath}" >nul 2>&1
            del /F /Q "%~f0" >nul 2>&1
            """;

        File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        Process.Start(psi);
        return true;
    }
}
