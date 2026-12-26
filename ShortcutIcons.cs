using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyCase;

internal sealed partial class ShortcutIcons
{
    private readonly record struct IconKey(string Target, string Custom, int Index, string Base)
    {
        public IconKey(Shortcut item) : this(item.Target, item.IconFile, item.IconIndex, item.RelativeTo) { }
    }
    private readonly Dictionary<IconKey, Task<ImageSource?>> cached = [];
    private readonly Dictionary<IconKey, CancellationTokenSource> pending = [];
    private readonly SemaphoreSlim readers = new(2);

    internal void Clear()
    {
        CancelUnused([]);
        cached.Clear();
    }

    internal void Suspend()
    {
        CancelUnused([]);
        var keep = cached.Where(entry => entry.Value.IsCompletedSuccessfully && entry.Value.Result is not null)
            .TakeLast(40).ToArray();
        cached.Clear();
        foreach (var entry in keep) cached.Add(entry.Key, entry.Value);
    }

    internal void CancelUnused(IEnumerable<Shortcut> visible)
    {
        if (pending.Count == 0) return;
        var needed = visible.Select(item => new IconKey(item)).ToHashSet();
        foreach (var (key, source) in pending.ToArray())
        {
            if (needed.Contains(key) && !cached[key].IsCompleted) continue;
            if (!cached[key].IsCompleted)
            {
                source.Cancel();
                cached.Remove(key);
            }
            source.Dispose();
            pending.Remove(key);
        }
    }

    public Task<ImageSource?> GetAsync(Shortcut shortcut)
    {
        var key = new IconKey(shortcut);
        if (cached.TryGetValue(key, out var icon)) return icon;
        if (cached.Count >= 512) Clear();
        var source = new CancellationTokenSource();
        pending.Add(key, source);
        icon = ReadAsync(shortcut, source.Token);
        cached.Add(key, icon);
        return icon;
    }

    private async Task<ImageSource?> ReadAsync(Shortcut shortcut, CancellationToken token)
    {
        await readers.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var image = await Task.Run(() => Read(shortcut), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return image;
        }
        finally { readers.Release(); }
    }

    private static ImageSource? Read(Shortcut shortcut)
    {
        var com = CoInitializeEx(0, 2);
        try
        {
            var custom = ShortcutTarget.ResolvePath(shortcut.IconFile, shortcut.RelativeTo);
            if (custom is not null && File.Exists(custom))
            {
                var image = DecodeImage(custom);
                if (image is not null) return image;
                ExtractIconEx(custom, shortcut.IconIndex, out var large, 0, 1);
                if (large != 0) return FromHandle(large);
            }

            var path = ShortcutTarget.ResolvePath(shortcut.Target, shortcut.RelativeTo);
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
            image.DecodePixelWidth = 48;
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
        SHGetFileInfo(path, attributes, out var info, (uint)Marshal.SizeOf<ShellFileInfo>(), flags | 0x100);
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
    private static partial uint ExtractIconEx(string path, int index, out nint large, nint small, uint count);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint handle);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint flags);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();
}
