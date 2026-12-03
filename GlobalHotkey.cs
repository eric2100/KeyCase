using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace KeyCase;

internal readonly record struct HotkeyChord(ModifierKeys Modifiers, Key Key)
{
    public const string Disabled = "停用";
    public const string Default = "Alt + Oem3";

    public static string Display(string setting) =>
        TryParse(setting, out var chord) && chord.Key == Key.Oem3
            ? chord.ToString().Replace(chord.Key.ToString(), "`", StringComparison.Ordinal)
            : setting;

    public override string ToString()
    {
        List<string> parts = [];
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        parts.Add(Key.ToString());
        return string.Join(" + ", parts);
    }

    public static bool TryParse(string text, out HotkeyChord chord)
    {
        chord = default;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        if (!Enum.TryParse<Key>(parts[^1], out var key) || !Enum.IsDefined(key) || !IsMainKey(key)) return false;
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            var modifier = part switch
            {
                "Win" => ModifierKeys.Windows,
                "Ctrl" => ModifierKeys.Control,
                "Alt" => ModifierKeys.Alt,
                "Shift" => ModifierKeys.Shift,
                _ => ModifierKeys.None
            };
            if (modifier == ModifierKeys.None || modifiers.HasFlag(modifier)) return false;
            modifiers |= modifier;
        }
        chord = new HotkeyChord(modifiers, key);
        return true;
    }

    public static bool IsMainKey(Key key) =>
        key is not (Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed or
            Key.LeftAlt or Key.RightAlt or Key.LeftCtrl or Key.RightCtrl or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) &&
        KeyInterop.VirtualKeyFromKey(key) != 0;
}

internal sealed partial class GlobalHotkey : IDisposable
{
    private const int HotkeyMessage = 0x0312;
    private readonly HwndSource source;
    private readonly Action activate;
    private int registration;
    private HotkeyChord? current;

    public GlobalHotkey(HwndSource source, Action activate)
    {
        this.source = source;
        this.activate = activate;
        source.AddHook(HandleMessage);
    }

    public bool Set(string selection)
    {
        if (selection == HotkeyChord.Disabled)
        {
            Unregister();
            return true;
        }
        if (!HotkeyChord.TryParse(selection, out var chord)) return false;
        if (current == chord) return true;

        // Keep the working chord registered until Windows accepts the replacement.
        var next = registration == 1 ? 2 : 1;
        if (!RegisterHotKey(source.Handle, next, (uint)chord.Modifiers | 0x4000u,
            (uint)KeyInterop.VirtualKeyFromKey(chord.Key))) return false;
        Unregister();
        registration = next;
        current = chord;
        return true;
    }

    private void Unregister()
    {
        if (registration != 0) UnregisterHotKey(source.Handle, registration);
        registration = 0;
        current = null;
    }

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotkeyMessage && registration != 0 && wParam == registration)
        {
            activate();
            handled = true;
        }
        return 0;
    }

    public static int ScanCode(Key key) => (int)MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), 0);

    public void Dispose()
    {
        Unregister();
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
