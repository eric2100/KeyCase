using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace KeyCase;

internal sealed partial class TrayIcon : IDisposable
{
    private const int CallbackMessage = 0x8001;
    private const int ContextMenuMessage = 0x007b;
    private const int LeftButtonUp = 0x0202;
    private const int MouseSelect = 0x0400;
    private const int KeyboardSelect = 0x0401;
    private const uint Add = 0, Delete = 2, SetVersion = 4;
    private readonly HwndSource source;
    private readonly Action show, toggle, install, exit;
    private readonly Func<bool> launcherVisible, updateReady;
    private readonly uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private NotifyIconData data;
    internal bool IsVisible { get; private set; }

    internal TrayIcon(HwndSource source, Action show, Action toggle, Action install, Action exit,
        Func<bool> launcherVisible, Func<bool> updateReady)
    {
        this.source = source;
        this.show = show;
        this.toggle = toggle;
        this.install = install;
        this.exit = exit;
        this.launcherVisible = launcherVisible;
        this.updateReady = updateReady;
        ExtractIconEx(Environment.ProcessPath!, 0, 0, out var icon, 1);
        data = new NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NotifyIconData>(), Window = source.Handle, Id = 1,
            Flags = 0x87, Callback = CallbackMessage, Icon = icon, Tip = "KeyCase", Version = 4
        };
        source.AddHook(HandleMessage);
        Register();
    }

    private void Register()
    {
        IsVisible = data.Icon != 0 && ShellNotifyIcon(Add, ref data);
        if (IsVisible) ShellNotifyIcon(SetVersion, ref data);
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (taskbarCreated != 0 && message == taskbarCreated) Register();
        if (message != CallbackMessage) return 0;
        handled = true;
        var notification = (int)(lParam & 0xffff);
        if (notification is LeftButtonUp or MouseSelect or KeyboardSelect) show();
        if (notification == ContextMenuMessage)
            OpenMenu((short)(wParam & 0xffff), (short)((wParam >> 16) & 0xffff));
        return 0;
    }

    private void OpenMenu(int x, int y)
    {
        var menu = CreatePopupMenu();
        if (menu == 0) return;
        uint selected;
        try
        {
            AppendMenu(menu, 0, 1, launcherVisible() ? "隱藏 KeyCase" : "顯示 KeyCase");
            if (updateReady()) AppendMenu(menu, 0, 2, "安裝已下載的更新");
            AppendMenu(menu, 0x800, 0, null);
            AppendMenu(menu, 0, 3, "結束 KeyCase");
            _ = SetForegroundWindow(source.Handle);
            selected = TrackPopupMenuEx(menu, 0x0182, x, y, source.Handle, 0);
            _ = PostMessage(source.Handle, 0, 0, 0);
        }
        finally { DestroyMenu(menu); }
        if (selected == 1) toggle();
        if (selected == 2) install();
        if (selected == 3) exit();
    }

    public void Dispose()
    {
        if (IsVisible) ShellNotifyIcon(Delete, ref data);
        IsVisible = false;
        source.RemoveHook(HandleMessage);
        if (data.Icon != 0) DestroyIcon(data.Icon);
        data.Icon = 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, Callback;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string? Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string? InfoTitle;
        public uint InfoFlags;
        public Guid Guid;
        public nint BalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellNotifyIcon(uint operation, ref NotifyIconData data);

    [LibraryImport("shell32.dll", EntryPoint = "ExtractIconExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ExtractIconEx(string path, int index, nint large, out nint small, uint count);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string message);

    [LibraryImport("user32.dll")]
    private static partial nint CreatePopupMenu();

    [LibraryImport("user32.dll", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AppendMenu(nint menu, uint flags, nuint id, string? text);

    [LibraryImport("user32.dll")]
    private static partial uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint options);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyMenu(nint menu);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);
}
