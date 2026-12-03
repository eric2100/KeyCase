using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KeyCase;

internal static partial class ShortcutTarget
{
    public static bool IsFileTarget(string value) =>
        !string.IsNullOrWhiteSpace(value) &&
        (!Uri.TryCreate(value.Trim().Trim('"'), UriKind.Absolute, out var uri) || uri.IsFile);

    public static string? ResolvePath(string value, string relativeTo, bool allowNetwork = false)
    {
        if (!IsFileTarget(value)) return null;
        var path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(path, UriKind.Absolute, out var file) && file.IsFile)
            path = file.LocalPath;
        if (!allowNetwork && IsNetwork(path)) return null;
        if (Path.IsPathFullyQualified(path)) return path;

        var basePath = relativeTo.Length == 0 ? Environment.CurrentDirectory : relativeTo;
        if (Path.IsPathFullyQualified(basePath) && (allowNetwork || !IsNetwork(basePath)))
        {
            var local = Path.GetFullPath(path, basePath);
            if (File.Exists(local) || Directory.Exists(local)) return local;
        }
        if (Path.GetFileName(path) != path) return null;

        var names = Path.HasExtension(path) ? new[] { path } : new[] { path, path + ".exe" };
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var directory in directories.Prepend(Environment.SystemDirectory))
        {
            var local = directory.Trim('"');
            if (!Path.IsPathFullyQualified(local) || IsNetwork(local)) continue;
            foreach (var name in names)
            {
                var candidate = Path.Combine(local, name);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    public static void OpenInExplorer(Shortcut shortcut)
    {
        var path = ResolvePath(shortcut.Target, shortcut.RelativeTo, allowNetwork: true);
        if (Directory.Exists(path))
        {
            using var explorer = Process.Start(new ProcessStartInfo(path!) { UseShellExecute = true });
            return;
        }
        if (!File.Exists(path)) throw new FileNotFoundException("找不到捷徑指定的檔案或資料夾。", shortcut.Target);

        var com = CoInitializeEx(0, 2);
        try
        {
            Marshal.ThrowExceptionForHR(SHParseDisplayName(path!, 0, out var item, 0, out _));
            try { Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item, 0, 0, 0)); }
            finally { Marshal.FreeCoTaskMem(item); }
        }
        finally { if (com >= 0) CoUninitialize(); }
    }

    private static bool IsNetwork(string path) => path.StartsWith(@"\\", StringComparison.Ordinal);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHParseDisplayName(string name, nint bind, out nint item, uint mask, out uint attributes);

    [LibraryImport("shell32.dll")]
    private static partial int SHOpenFolderAndSelectItems(nint item, uint count, nint items, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();
}
