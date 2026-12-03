using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyCase;

internal sealed partial class ShortcutIcons
{
    private readonly Dictionary<(string Target, string Custom, int Index, string Base), Task<ImageSource?>> cached = [];

    public Task<ImageSource?> GetAsync(Shortcut shortcut)
    {
        var key = (shortcut.Target, shortcut.IconFile, shortcut.IconIndex, shortcut.RelativeTo);
        if (cached.TryGetValue(key, out var icon)) return icon;
        if (cached.Count >= 512) cached.Clear();
        icon = Task.Run(() => Read(shortcut));
        cached.Add(key, icon);
        return icon;
    }

    private static ImageSource? Read(Shortcut shortcut)
    {
        var com = CoInitializeEx(0, 2);
        try
        {
            var custom = LocalPath(shortcut.IconFile, shortcut.RelativeTo);
            if (custom is not null && File.Exists(custom))
            {
                var image = DecodeImage(custom);
                if (image is not null) return image;
                ExtractIconEx(custom, shortcut.IconIndex, 0, out var small, 1);
                if (small != 0) return FromHandle(small);
            }

            var path = LocalPath(shortcut.Target, shortcut.RelativeTo);
            if (path is not null && (Directory.Exists(path) || File.Exists(path)))
                return ShellIcon(path, 0, 0);
            if (Uri.TryCreate(shortcut.Target, UriKind.Absolute, out var url) && url.Scheme is "http" or "https")
                return ShellIcon("site.url", 0x80, 0x10);
            return string.IsNullOrWhiteSpace(shortcut.Target) ? null : ShellIcon("file" + Path.GetExtension(shortcut.Target), 0x80, 0x10);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or COMException)
        {
            return null;
        }
        finally { if (com >= 0) CoUninitialize(); }
    }

    private static string? LocalPath(string value, string relativeTo)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var path = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.Contains("://", StringComparison.Ordinal)) return null;
        if (Path.IsPathFullyQualified(path)) return path;
        if (relativeTo.Length > 0 && !relativeTo.StartsWith(@"\\", StringComparison.Ordinal))
        {
            var local = Path.GetFullPath(path, relativeTo);
            if (File.Exists(local) || Directory.Exists(local)) return local;
        }
        if (Path.GetFileName(path) != path) return null;
        var names = Path.HasExtension(path) ? new[] { path } : new[] { path, path + ".exe" };
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var directory in directories.Prepend(Environment.SystemDirectory))
        {
            var local = directory.Trim('"');
            if (!Path.IsPathFullyQualified(local) || local.StartsWith(@"\\", StringComparison.Ordinal)) continue;
            foreach (var name in names)
            {
                var candidate = Path.Combine(local, name);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private static ImageSource? DecodeImage(string path)
    {
        if (!new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".ico" }.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            return null;
        try
        {
            using var input = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.StreamSource = input;
            image.DecodePixelWidth = 32;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception error) when (error is NotSupportedException or FormatException or IOException)
        {
            return null;
        }
    }

    private static ImageSource? ShellIcon(string path, uint attributes, uint flags)
    {
        SHGetFileInfo(path, attributes, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags | 0x101);
        return info.Icon == 0 ? null : FromHandle(info.Icon);
    }

    private static ImageSource FromHandle(nint handle)
    {
        try
        {
            var bitmap = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            bitmap.Freeze();
            return bitmap;
        }
        finally { DestroyIcon(handle); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public nint Icon;
        public int Index;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);

    [LibraryImport("shell32.dll", EntryPoint = "ExtractIconExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ExtractIconEx(string path, int index, nint large, out nint small, uint count);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint handle);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();
}
