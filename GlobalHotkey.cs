using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace KeyCase;

internal sealed partial class GlobalHotkey(HwndSource source, Action activate) : IDisposable
{
    private const int Id = 1;
    private const int HotkeyMessage = 0x0312;
    private bool registered;

    public static readonly string[] Options = ["停用", "Ctrl + Alt + Space", "Ctrl + Shift + Space", "Win + Alt + Space"];

    public bool Set(string selection)
    {
        if (registered) UnregisterHotKey(source.Handle, Id);
        source.RemoveHook(HandleMessage);
        var modifiers = selection switch
        {
            "Ctrl + Alt + Space" => 0x0003u,
            "Ctrl + Shift + Space" => 0x0006u,
            "Win + Alt + Space" => 0x0009u,
            _ => 0u
        };
        registered = modifiers != 0 && RegisterHotKey(source.Handle, Id, modifiers | 0x4000u, 0x20);
        if (registered) source.AddHook(HandleMessage);
        return modifiers == 0 || registered;
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotkeyMessage && wParam == Id)
        {
            activate();
            handled = true;
        }
        return 0;
    }

    public static int ScanCode(Key key) => (int)MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 0);

    public void Dispose()
    {
        if (registered) UnregisterHotKey(source.Handle, Id);
        source.RemoveHook(HandleMessage);
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    private static partial uint MapVirtualKey(uint code, uint mapType);
}
