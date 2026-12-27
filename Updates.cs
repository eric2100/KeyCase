using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace KeyCase;

internal sealed record UpdateRelease(Version Version, Uri Download, byte[] Hash, long Size);

internal static class Updates
{
    private const string Repository = "eric2100/KeyCase-Updates";
#if KEYCASE_SHARED_RUNTIME
    private const bool SharedRuntime = true;
#else
    private const bool SharedRuntime = false;
#endif
    private const long MaximumSize = 180_000_000;
    private static readonly Uri Feed = new($"https://raw.githubusercontent.com/{Repository}/main/update.json");
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(2) };
    private static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "KeyCase-Updates");

    public static async Task<UpdateRelease?> CheckAsync(CancellationToken token, Version? current = null)
    {
        using var response = await Client.GetAsync(Feed, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(8192, token);
        return Parse(await response.Content.ReadAsStringAsync(token), current ?? Product.Version, SharedRuntime);
    }

    internal static UpdateRelease? Parse(string json, Version current, bool sharedRuntime = false)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.GetProperty("schema").GetInt32() != 1 ||
            !Version.TryParse(root.GetProperty("version").GetString(), out var version) ||
            version.Build < 0 || version.Revision >= 0)
            throw new InvalidDataException("更新資訊格式無法辨識。");

        if (version <= current) return null;
        var kind = sharedRuntime ? "win-x64-shared" : "win-x64";
        if (!root.TryGetProperty(kind, out var asset))
        {
            if (sharedRuntime) return null;
            throw new InvalidDataException("更新資訊缺少適用的版本。");
        }
        var expected = $"https://github.com/{Repository}/releases/download/v{version}/KeyCase-{version}-{kind}.exe";
        if (!string.Equals(asset.GetProperty("url").GetString(), expected, StringComparison.Ordinal))
            throw new InvalidDataException("更新檔來源有誤。");

        var hash = Convert.FromHexString(asset.GetProperty("sha256").GetString() ?? "");
        var size = asset.GetProperty("size").GetInt64();
        if (hash.Length != 32 || size is <= 0 or > MaximumSize)
            throw new InvalidDataException("更新檔資訊有誤。");

        return new UpdateRelease(version, new Uri(expected), hash, size);
    }

    public static async Task<string> DownloadAsync(UpdateRelease release, CancellationToken token)
    {
        var folder = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "KeyCase.Update.exe");
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromMinutes(5));
            using var response = await Client.GetAsync(release.Download, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync(deadline.Token);
            await using (var output = File.Create(path))
            {
                var buffer = new byte[128 * 1024];
                long written = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, deadline.Token)) != 0)
                {
                    written += read;
                    if (written > release.Size) throw new InvalidDataException("更新檔大小不符。");
                    await output.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
                }
                if (written != release.Size) throw new InvalidDataException("更新檔下載不完整。");
            }
            await using (var file = File.OpenRead(path))
            {
                var actual = await SHA256.HashDataAsync(file, deadline.Token);
                if (!CryptographicOperations.FixedTimeEquals(actual, release.Hash))
                    throw new InvalidDataException("更新檔驗證失敗。");
            }
            if (FileVersion(path) != release.Version) throw new InvalidDataException("更新檔版本不符。");
            return path;
        }
        catch
        {
            DeleteStaged(path);
            throw;
        }
    }

    public static void QueueInstall(string staged, string? resume = null)
    {
        var target = Environment.ProcessPath ?? throw new InvalidOperationException("找不到目前的程式位置。");
        using var current = Process.GetCurrentProcess();
        var start = new ProcessStartInfo(staged) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[]
        {
            "--install-update", target, current.Id.ToString(CultureInfo.InvariantCulture),
            current.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)
        })
            start.ArgumentList.Add(argument);
        if (resume is not null) start.ArgumentList.Add(resume);
        using var helper = Process.Start(start) ?? throw new InvalidOperationException("無法啟動更新程式。");
    }

    public static void Reopen(string target, string state)
    {
        if (Path.GetFileName(target) is not ("KeyCase.exe" or "KeyCase.Portable.exe"))
            throw new InvalidDataException("無法確認要啟動的程式。");
        FileVersion(target);
        var start = new ProcessStartInfo(target) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add("--resume-after-update");
        start.ArgumentList.Add(state);
        using var application = Process.Start(start) ?? throw new InvalidOperationException("無法重新啟動 KeyCase。");
    }

    public static void Install(string target, int processId, long startTicks, Action? restart)
    {
        var self = Environment.ProcessPath!;
        var directory = Path.GetDirectoryName(target)!;
        var replacement = Path.Combine(directory, $".KeyCase-{Guid.NewGuid():N}.tmp");
        var targetName = Path.GetFileName(target);
        if (targetName is not ("KeyCase.exe" or "KeyCase.Portable.exe") ||
            !string.Equals(Path.GetFileName(self), "KeyCase.Update.exe", StringComparison.Ordinal) ||
            !Directory.Exists(directory) || !File.Exists(target))
            throw new InvalidDataException("無法確認要更新的程式。");

        using var guard = new Mutex(false, App.InstanceName(LibraryFile.LocationFor(target)));
        try
        {
            Process? owner;
            try { owner = Process.GetProcessById(processId); }
            catch (ArgumentException) { owner = null; } // The launcher already exited.
            using (owner)
            {
                if (owner is not null && owner.StartTime.ToUniversalTime().Ticks == startTicks &&
                    !owner.WaitForExit(30_000))
                    throw new IOException("KeyCase 尚未關閉。");
            }
            try
            {
                if (!guard.WaitOne(TimeSpan.FromSeconds(3))) throw new IOException("KeyCase 已重新開啟。");
            }
            catch (AbandonedMutexException) { }

            var held = true;
            try
            {
                // The restarted launcher must be able to acquire its instance mutex.
                void Resume()
                {
                    guard.ReleaseMutex();
                    held = false;
                    restart?.Invoke();
                }
                if (FileVersion(target) >= Product.Version)
                {
                    Resume();
                    return;
                }
                File.Copy(self, replacement);
                ReplaceAndRestart(replacement, target, Resume);
            }
            finally { if (held) guard.ReleaseMutex(); }
        }
        finally { if (File.Exists(replacement)) File.Delete(replacement); }
    }

    internal static void ReplaceAndRestart(string replacement, string target, Action restart)
    {
        var backup = replacement + ".previous";
        File.Replace(replacement, target, backup);
        try { restart(); }
        catch
        {
            File.Replace(backup, target, null);
            throw;
        }
        try { File.Delete(backup); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static Version FileVersion(string path)
    {
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName != Product.Name || info.FileMajorPart < 0 || info.FileMinorPart < 0 ||
            info.FileBuildPart < 0)
            throw new InvalidDataException("檔案不是 KeyCase。");
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    public static void DeleteStaged(string path)
    {
        try
        {
            File.Delete(path);
            Directory.Delete(Path.GetDirectoryName(path)!);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static void Cleanup()
    {
        try
        {
            if (!Directory.Exists(TempRoot)) return;
            foreach (var path in Directory.EnumerateDirectories(TempRoot))
            {
                if (!Guid.TryParseExact(Path.GetFileName(path), "N", out _) ||
                    File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) ||
                    Directory.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-1)) continue;
                DeleteStaged(Path.Combine(path, "KeyCase.Update.exe"));
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
