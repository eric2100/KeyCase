using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KeyCase;

internal static partial class Verification
{
    private static void VerifyUi(string report)
    {
        var folder = Directory.CreateTempSubdirectory("KeyCase-ui-").FullName;
        var path = Path.Combine(folder, "shortcuts.json");
        var notice = Path.Combine(folder, "update-error.txt");
        var pages = Enumerable.Range(1, 10).Select(i => new Page($"Test {i}", [])).ToList();
        pages[0].Shortcuts[16] = new Shortcut("Empty group", "", Group: "empty");
        var preferences = new Preferences(Hotkey: "Ctrl + Alt + Shift + F9", HideAfterLaunch: true);
        LibraryFile.Save(path, new Library(pages, [], preferences));
        var window = new MainWindow(null, path);
        var failures = new List<string>();
        void Record(bool passed, string name)
        {
            File.AppendAllText(report, $"{(passed ? "PASS" : "FAIL")} {name}\n");
            if (!passed) failures.Add(name);
        }
        void Pump() => window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
        var handle = new WindowInteropHelper(window).EnsureHandle();
        File.WriteAllText(notice, "test update failure");
        Pump();
        Check(File.Exists(notice), "Hidden startup must retain the update notice");
        void Press(Key key)
        {
            var focused = Keyboard.FocusedElement as UIElement ?? window;
            focused.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, HwndSource.FromHwnd(handle), 0, key)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Pump();
        }
        bool Selected(int index) => ((Button)window.Tabs.Children[index]).FontWeight == FontWeights.Bold;
        var message = "";
        var reply = 0;
        var thread = GetCurrentThreadId();
        // Native message boxes block WPF's dispatcher. Only answer dialogs on this test's UI thread.
        using var timer = new System.Threading.Timer(_ =>
        {
            EnumThreadWindows(thread, (box, _) =>
            {
                var name = new char[128];
                var count = GetClassName(box, name, name.Length);
                if (new string(name, 0, count) != "#32770") return true;
                EnumChildWindows(box, (child, _) =>
                {
                    var kind = new string(name, 0, GetClassName(child, name, name.Length));
                    if (kind != "Static") return true;
                    var text = new char[1024];
                    var length = SendTextMessage(child, 0x000D, text.Length, text);
                    if (length > message.Length) message = new string(text, 0, length);
                    return true;
                }, 0);
                if (reply == 0) PostMessage(box, 0x0010, 0, 0);
                else if (reply > 0) PostMessage(box, 0x0111, reply, 0);
                return false;
            }, 0);
        }, null, 80, 80);
        SendMessage(handle, 0x0312, 1, 0);
        Pump();
        Check(window.IsVisible && !window.HotkeyWarning.IsVisible, "Registered test hotkey");
        Record(message.Contains("test update failure") && !File.Exists(notice), "Startup notice survives showing the window");
        message = "";
        Press(Key.D2);
        Record(Selected(1), "First digit after hotkey, without clicking a tab");
        Press(Key.D0);
        Record(Selected(9), "Zero selects the tenth page");
        window.Search.Focus();
        Press(Key.D2);
        Record(Selected(9) && window.Search.IsKeyboardFocused, "Search keeps numeric input");
        SendMessage(handle, 0x0312, 1, 0);
        SendMessage(handle, 0x0312, 1, 0);
        Pump();
        Press(Key.D1);
        Record(Selected(0), "First digit after hiding with search focused");
        if (!Selected(0)) ((Button)window.Tabs.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ((Button)window.Slots.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Record(window.WindowState == WindowState.Normal && message.Contains("群組"), "Empty group shows an error");
        window.WindowState = WindowState.Normal;
        message = "";
        static IEnumerable<T> Controls<T>(DependencyObject parent) where T : DependencyObject
        {
            if (parent is T match) yield return match;
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
                foreach (var control in Controls<T>(child)) yield return control;
        }
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static void ClickItem(MenuItem item) => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        static Button ButtonNamed(Window owner, string label) =>
            Controls<Button>(owner).Single(button => Equals(button.Content, label));
        void Dialog(Action open, Action<Window> interact)
        {
            Exception? failure = null;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Owner == window);
                if (dialog is null) return;
                try { interact(dialog); }
                catch (Exception error) { failure = error; }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            open();
            if (failure is not null) throw failure;
        }
        void Save(Window dialog) => Click(ButtonNamed(dialog, "儲存"));
        void Cancel(Window dialog) => Click(ButtonNamed(dialog, "取消"));
        void MainButton(string label) => Click(ButtonNamed(window, label));
        void MenuAction(string label)
        {
            Click(window.MenuFilesButton);
            Pump();
            var menu = window.MenuFilesButton.ContextMenu;
            menu.IsOpen = false;
            ClickItem(menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, label)));
        }
        void TabAction(string label)
        {
            var menu = ((Button)window.Tabs.Children[0]).ContextMenu;
            ClickItem(menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, label)));
        }
        MainButton("新增");
        Record(window.Status.Text.Contains("10"), "Add page limit");
        MainButton("選項");
        Pump();
        var options = ButtonNamed(window, "選項").ContextMenu;
        Record(options is { IsOpen: true } && options.Items.Count == 2, "Page options");
        if (options is not null) options.IsOpen = false;
        reply = 6;
        TabAction("刪除分頁");
        reply = 0;
        Record(window.Tabs.Children.Count == 9, "Delete page");
        Click(window.MenuFilesButton);
        Pump();
        window.MenuFilesButton.ContextMenu.IsOpen = false;
        reply = 6;
        ClickItem((MenuItem)window.RestoreMenu.Items[0]);
        reply = 0;
        Record(window.Tabs.Children.Count == 10, "Restore page");
        reply = 6;
        TabAction("刪除分頁");
        reply = 0;
        message = "";
        Dialog(() => MainButton("新增"), dialog =>
        {
            var field = Controls<TextBox>(dialog).Single();
            field.Text = "  ";
            Save(dialog);
            Record(message.Contains("分頁名稱") && dialog.IsVisible, "Blank page name shows an error");
            field.Text = "Test page";
            Save(dialog);
        });
        Record(window.Tabs.Children.Count == 10 && Selected(9), "Add page");
        Dialog(() => TabAction("重新命名"), dialog =>
        {
            Controls<TextBox>(dialog).Single().Text = "Renamed";
            Save(dialog);
        });
        Record(LibraryFile.Load(path).Pages[0].Name == "Renamed", "Rename page");
        Dialog(() => TabAction("重新命名"), Cancel);
        Record(LibraryFile.Load(path).Pages[0].Name == "Renamed", "Cancel rename");
        Dialog(() => MainButton("設定"), dialog =>
        {
            Click(ButtonNamed(dialog, "錄製熱鍵"));
            var field = Controls<TextBox>(dialog).Single();
            field.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, HwndSource.FromHwnd(handle), 0, Key.F8)
                { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            Record(field.Text.Contains("F8"), "Record hotkey");
            Click(ButtonNamed(dialog, "停用"));
            Record(field.Text == HotkeyChord.Disabled, "Disable hotkey");
            foreach (var box in Controls<CheckBox>(dialog)) box.IsChecked = !box.IsChecked;
            Cancel(dialog);
        });
        Record(LibraryFile.Load(path).Preferences == preferences, "Cancel settings");
        Dialog(() => MainButton("設定"), dialog =>
        {
            Controls<CheckBox>(dialog).Single(box => Equals(box.Content, "顯示 F1–F10 常用列")).IsChecked = false;
            Save(dialog);
        });
        Record(!window.FavoritesPanel.IsVisible, "Save settings and hide favorites");
        Dialog(() => MainButton("設定"), dialog =>
        {
            Controls<CheckBox>(dialog).Single(box => Equals(box.Content, "顯示 F1–F10 常用列")).IsChecked = true;
            Save(dialog);
        });
        MenuAction("加入 Windows 常用捷徑");
        Record(LibraryFile.Load(path).Favorites.Count == 10, "Fill Windows favorites");
        MenuAction("加入 Windows 常用捷徑");
        Record(window.Status.Text.Contains("已填滿"), "Full favorites are preserved");
        Dialog(() => Click((Button)window.Slots.Children[0]), dialog =>
        {
            var fields = Controls<TextBox>(dialog).ToArray();
            message = "";
            Save(dialog);
            Record(message.Contains("名稱"), "Invalid shortcut");
            foreach (var label in new[] { "選擇檔案", "選擇資料夾" })
            {
                message = "";
                Click(ButtonNamed(dialog, label));
                Record(fields[1].Text == "", label + " cancel");
            }
            fields[0].Text = "Test file";
            fields[1].Text = path;
            Save(dialog);
        });
        Record(LibraryFile.Load(path).Pages[9].Shortcuts[16].Target == path, "Add shortcut");
        void SlotAction(string label)
        {
            var menu = ((Button)window.Slots.Children[0]).ContextMenu;
            menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
            ClickItem(menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, label)));
        }
        Dialog(() => SlotAction("編輯捷徑"), dialog =>
        {
            Controls<TextBox>(dialog).First().Text = "Changed";
            Controls<ComboBox>(dialog).Single().SelectedIndex = 2;
            Controls<CheckBox>(dialog).Single().IsChecked = true;
            Save(dialog);
        });
        Record(LibraryFile.Load(path).Pages[9].Shortcuts[16] is { Name: "Changed", WindowStyle: 2, AsAdministrator: true },
            "Edit shortcut");
        reply = 6;
        SlotAction("刪除捷徑");
        reply = 0;
        Record(LibraryFile.Load(path).Pages[9].Shortcuts.Count == 0, "Delete shortcut");
        Dialog(() => SlotAction("新增捷徑"), dialog =>
        {
            var fields = Controls<TextBox>(dialog).ToArray();
            fields[0].Text = "Missing file";
            fields[1].Text = Path.Combine(folder, "missing.exe");
            Save(dialog);
        });
        message = "";
        SlotAction("使用檔案總管開啟");
        Record(message.Contains("檔案總管") && message.Contains("missing.exe"), "Explorer reports missing files");
        message = "";
        Click((Button)window.Slots.Children[0]);
        Record(message.Contains("無法啟動") && window.WindowState == WindowState.Normal, "Launch reports missing files");
        reply = 6;
        SlotAction("刪除捷徑");
        reply = 0;
        foreach (var action in new[] { "載入選單", "儲存選單", "另存選單" })
        {
            MenuAction(action);
            Record(LibraryFile.Load(path).MenuPath is null, action + " cancel");
        }
        var menuPath = Path.Combine(folder, "test.keycase");
        window.SaveMenuPath(menuPath);
        Record(File.Exists(menuPath) && LibraryFile.Load(path).MenuPath == menuPath, "Save menu as");
        if (File.Exists(menuPath))
        {
            MenuAction("儲存選單");
            Record(window.Status.Text.Contains("已儲存"), "Save current menu");
            reply = 6;
            window.LoadMenuPath(menuPath);
            reply = 0;
            Record(window.Status.Text.Contains("已載入"), "Load menu");
        }
        Dialog(() => MainButton("關於"), dialog =>
        {
            Record(dialog.Title.Contains("KeyCase"), "About window");
            var update = ButtonNamed(dialog, "檢查線上更新");
            message = "";
            Click(update);
            var wait = System.Diagnostics.Stopwatch.StartNew();
            while (!update.IsEnabled && wait.ElapsedMilliseconds < 10000)
            {
                Thread.Sleep(30);
                Pump();
            }
            Record(update.IsEnabled && message.Contains("最新版"), "Check online updates");
        });
        Record(LibraryFile.Load(path).Preferences == preferences, "Original hotkey and preferences preserved");
        message = "";
        var about = Product.About(window, _ => Task.CompletedTask, _ => throw new System.ComponentModel.Win32Exception());
        about.Show();
        foreach (var link in ((StackPanel)about.Content).Children.OfType<TextBlock>()
                     .SelectMany(block => block.Inlines.OfType<System.Windows.Documents.Hyperlink>()))
        {
            link.RaiseEvent(new System.Windows.Navigation.RequestNavigateEventArgs(link.NavigateUri, "")
                { RoutedEvent = System.Windows.Documents.Hyperlink.RequestNavigateEvent });
            Record(message.Contains(link.NavigateUri.AbsoluteUri), $"Browser failure displays {link.NavigateUri}");
            message = "";
        }
        about.Close();
        timer.Dispose();
        window.ExitLauncher();
        Check(failures.Count == 0, string.Join(", ", failures));
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    private static partial int PostMessage(nint window, int message, nint wParam, nint lParam);
    private delegate bool WindowCallback(nint window, nint data);
    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(uint thread, WindowCallback callback, nint data);
    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(nint window, WindowCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, [Out] char[] text, int capacity);
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)]
    private static extern int SendTextMessage(nint window, int message, int capacity, [Out] char[] text);
}
