using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KeyCase;

internal static partial class Verification
{
    public static void Run(string screenshot, string? expectedSettings)
    {
        if (expectedSettings == "rollback")
        {
            var folder = Directory.CreateTempSubdirectory("KeyCase-rollback-").FullName;
            var target = Path.Combine(folder, "KeyCase.Portable.exe");
            var replacement = Path.Combine(folder, "candidate.tmp");
            File.WriteAllText(target, "previous");
            File.WriteAllText(replacement, "candidate");
            try
            {
                Updates.ReplaceAndRestart(replacement, target, () =>
                {
                    Check(File.ReadAllText(target) == "candidate", "New executable is in place before restart");
                    throw new System.ComponentModel.Win32Exception("Simulated launch failure");
                });
                throw new InvalidOperationException("Restart failure was ignored");
            }
            catch (System.ComponentModel.Win32Exception) { }
            Check(File.ReadAllText(target) == "previous", "Failed restart restores the previous executable");
            return;
        }
        if (expectedSettings == "ui")
        {
            VerifyUi(screenshot);
            return;
        }
        if (expectedSettings == "windows-template")
        {
            VerifyWindowsTemplate();
            return;
        }
        var directory = Directory.CreateTempSubdirectory("KeyCase-smoke-");
        var driveRelative = directory.FullName[2..];
        Check(MainWindow.Resolve(driveRelative, directory.FullName) == directory.FullName,
            "A rooted path without a drive uses the source menu's drive when the target exists");
        var absent = Path.Combine(driveRelative, "missing.exe");
        Check(MainWindow.Resolve(absent, directory.FullName) == absent &&
              MainWindow.Resolve("https://example.com/", directory.FullName) == "https://example.com/" &&
              MainWindow.Resolve(@"\\server\share\file.txt", directory.FullName) == @"\\server\share\file.txt",
            "An unresolved drive-less path, a URL and a UNC path keep their original launch behavior");
        var legacy = Path.Combine(directory.FullName, "legacy.mld");
        var settings = Path.Combine(directory.FullName, "settings.json");
        if (expectedSettings == "remote")
            Task.Run(async () =>
            {
                var release = await Updates.CheckAsync(CancellationToken.None, new Version(0, 0, 0));
                Check(release is not null && release.Version == Product.Version, "Published update version");
                var staged = await Updates.DownloadAsync(release!, CancellationToken.None);
                Updates.DeleteStaged(staged);
            }).GetAwaiter().GetResult();
        if (expectedSettings == "portable")
        {
            settings = Path.Combine(Path.GetDirectoryName(Environment.ProcessPath)!, "Data", "shortcuts.json");
            Check(LibraryFile.Location == settings, "可攜版資料夾");
            Check(!File.Exists(settings), "請使用全新解壓縮的可攜版測試");
        }
        else if (expectedSettings == "standard")
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            Check(LibraryFile.Location == Path.Combine(profile, "KeyCase", "shortcuts.json"), "一般版資料夾");
        }
        File.WriteAllText(legacy, """
            <TabControlData>
              <Tab><ID>1</ID><Text>工作</Text>
                <Button><ID>16</ID><Text>記事本</Text><Filename>notepad.exe</Filename><Arguments>/A</Arguments></Button>
                <Button><ID>19</ID><Text>工作資料夾</Text><Filename>C:\Windows</Filename></Button>
                <Button><ID>30</ID><Text>瀏覽器</Text><Filename>https://example.com</Filename></Button>
                <Button><ID>47</ID><Text>檔案總管</Text><Filename>explorer.exe</Filename></Button>
              </Tab>
              <Tab><ID>2</ID><Text>個人</Text></Tab>
              <Tab><ID>0</ID><Text>備用</Text><Button><ID>53</ID><Filename>calc.exe</Filename></Button></Tab>
            </TabControlData>
            """);
        var imported = LibraryFile.Import(legacy, Library.Empty());
        Check(imported.Pages.Count == 10 && imported.Pages[9].Name == "備用", "分頁 0");
        Check(imported.Pages[0].Shortcuts[16].Arguments == "/A" &&
              imported.Pages[9].Shortcuts[53].Target == "calc.exe", "格位與參數");
        File.WriteAllText(legacy, """
            <FavoritesBarData><Button><ID>59</ID><Text>終端機</Text><Filename>wt.exe</Filename></Button>
            <Button><ID>64</ID><Text>下載資料夾</Text><Filename>C:\Windows</Filename></Button></FavoritesBarData>
            """);
        imported = LibraryFile.Import(legacy, imported);
        Check(imported.Favorites[59].Target == "wt.exe" && imported.Pages[0].Name == "工作", "匯入常用列");
        var verifyTray = expectedSettings == "tray";
        const string trayTestChord = "Ctrl + Alt + Shift + F9";
        imported = imported with { Preferences = new Preferences(Hotkey: verifyTray ? trayTestChord : "停用") };
        var menu = Path.Combine(directory.FullName, "工作選單.keycase");
        var copy = Path.Combine(directory.FullName, "選單副本.keycase");
        LibraryFile.SaveMenu(menu, imported);
        var differentPreferences = Library.Empty() with { Preferences = new Preferences(Hotkey: "Ctrl + F10") };
        var loaded = LibraryFile.LoadMenu(menu, differentPreferences);
        Check(loaded.Pages[0].Name == "工作" && loaded.MenuPath == menu && loaded.Favorites.Count == 2 &&
              loaded.Preferences == differentPreferences.Preferences && !loaded.MenuDirty, "Saved menu round trip");
        var originalMenu = File.ReadAllText(menu);
        LibraryFile.SaveMenu(copy, loaded with { Pages = [loaded.Pages[0] with { Name = "選單副本" }] });
        Check(LibraryFile.LoadMenu(copy, differentPreferences).Pages[0].Name == "選單副本" &&
              File.ReadAllText(menu) == originalMenu && !originalMenu.Contains("\"Preferences\"", StringComparison.Ordinal),
              "Save As creates a separate menu without profile preferences");
        var firstSlot = new SlotAddress(0, 16);
        var favoriteSlot = new SlotAddress(null, 59);
        var moved = MenuArrangement.MoveShortcut(imported, firstSlot, favoriteSlot)!;
        Check(moved.Favorites[59] == imported.Pages[0].Shortcuts[16] &&
              moved.Pages[0].Shortcuts[16] == imported.Favorites[59], "Dragging onto an occupied favorite swaps shortcuts");
        var emptyTab = MenuArrangement.FindOpenSlot(moved, firstSlot, 1);
        Check(emptyTab == new SlotAddress(1, 16), "Dropping on another tab prefers the same key");
        var movedAcross = MenuArrangement.MoveShortcut(moved, firstSlot, emptyTab!.Value)!;
        Check(!movedAcross.Pages[0].Shortcuts.ContainsKey(16) &&
              movedAcross.Pages[1].Shortcuts[16] == imported.Favorites[59] &&
              imported.Pages[0].Shortcuts[16].Name == "記事本", "Drag across tabs without changing the original layout");
        var fullPage = moved.Pages.ToList();
        fullPage[1] = fullPage[1] with { Shortcuts = LibraryFile.Slots.ToDictionary(key => key, _ => imported.Favorites[59]) };
        Check(MenuArrangement.FindOpenSlot(moved with { Pages = fullPage }, firstSlot, 1) is null,
            "Dropping on a full tab must not replace a shortcut");
        var arranged = MenuArrangement.ReorderPage(movedAcross, 1, 4)!;
        Check(arranged.Pages[4].Shortcuts[16] == imported.Favorites[59] &&
              arranged.Pages[1].Name == "分頁 2" && MenuArrangement.ShiftedPageIndex(3, 1, 4) == 2,
              "Dragging tabs reassigns number keys and keeps default tab names in sync");
        var deleted = Library.Empty();
        for (var step = 0; step < 12; step++)
        {
            var before = deleted with { Pages = [deleted.Pages[0], new Page($"刪除 {step}", imported.Pages[0].Shortcuts)] };
            deleted = MenuArrangement.DeletePage(before, 1, DateTimeOffset.UnixEpoch.AddMinutes(step))!;
        }
        var historyPath = Path.Combine(directory.FullName, "delete-history.json");
        LibraryFile.Save(historyPath, deleted);
        var recovered = LibraryFile.Load(historyPath);
        Check(recovered.DeleteHistory is { Count: 10 } history && history[0].DeletedPage == "刪除 2",
            "Keep the ten newest deletion backups after reopening");
        var restored = MenuArrangement.RestoreDeletion(recovered, 8)!;
        Check(restored.Pages[1].Name == "刪除 10" && restored.Pages[1].Shortcuts.Count > 0 &&
              restored.DeleteHistory?.Count == 8 && restored.Preferences == recovered.Preferences,
              "Rollback restores the full selection and leaves earlier backups available");
        if (expectedSettings == "design")
            imported = imported with { MenuPath = menu, MenuDirty = true, DeleteHistory = recovered.DeleteHistory };
        LibraryFile.Save(settings, imported);
        LibraryFile.Save(settings, imported);
        Check(File.Exists(settings + ".bak") && LibraryFile.Load(settings).Favorites.Count == 2, "儲存、重讀與備份");
        File.WriteAllText(legacy, "<!DOCTYPE root [<!ENTITY data SYSTEM 'file:///C:/Windows/win.ini'>]><root>&data;</root>");
        try
        {
            LibraryFile.Import(legacy, imported);
            throw new InvalidOperationException("未拒絕 DTD。");
        }
        catch (System.Xml.XmlException) { }

        var window = new MainWindow(null, settings);
        window.Show();
        var failures = new List<string>();
        var namedTab = (System.Windows.Controls.Button)window.Tabs.Children[0];
        var numericTab = (System.Windows.Controls.Button)window.Tabs.Children[5];
        if (namedTab.ActualHeight < 40 || namedTab.FontSize != 14 ||
            namedTab.HorizontalContentAlignment != HorizontalAlignment.Center ||
            numericTab.ActualWidth >= namedTab.ActualWidth)
            failures.Add("Large centered tabs and narrow numeric tabs");

        var emptySlot = window.Slots.Children[1];
        window.Search.Text = "記事本";
        if (window.Tabs.Children[0] != namedTab || window.Slots.Children[1] != emptySlot ||
            ((System.Windows.Controls.Button)window.Favorites.Children[0]).IsEnabled)
            failures.Add("Search only refreshes changed slots");
        var match = window.Slots.Children[0];
        window.Search.Text = "記事";
        if (window.Slots.Children[0] != match || !match.IsEnabled)
            failures.Add("An unchanged search result retains its control");
        window.Search.Clear();
        var favorite = window.Favorites.Children[0];
        if (!favorite.IsEnabled) failures.Add("Clearing the search restores favorites");
        ((System.Windows.Controls.Button)window.Tabs.Children[1]).RaiseEvent(
            new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if (window.Favorites.Children[0] != favorite || window.Tabs.Children[0] != namedTab)
            failures.Add("Switching pages retains tabs and favorites");
        if (window.Slots.Children[1] != emptySlot || window.Slots.Children[0] == match)
            failures.Add("Switching pages reuses an unchanged empty slot and replaces a changed shortcut");
        ((System.Windows.Controls.Button)window.Tabs.Children[0]).RaiseEvent(
            new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if (window.Slots.Children[0] != match)
            failures.Add("Returning to a page reuses the previous shortcut control");

        var invalidSettings = Path.Combine(directory.FullName, "invalid-hotkey.json");
        LibraryFile.Save(invalidSettings, imported with { Preferences = new Preferences(Hotkey: "invalid") });
        var invalidWindow = new MainWindow(null, invalidSettings);
        invalidWindow.Show();
        invalidWindow.Search.Text = "測試";
        ((System.Windows.Controls.Button)invalidWindow.Tabs.Children[1]).RaiseEvent(
            new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        if (!invalidWindow.HotkeyWarning.IsVisible)
            failures.Add("Hotkey warning survives rendering and searching");
        invalidWindow.ExitLauncher();

        var retryFolder = directory.CreateSubdirectory("retry");
        var retrySettings = Path.Combine(retryFolder.FullName, "retry.json");
        LibraryFile.Save(retrySettings, imported with { Preferences = new Preferences(Hotkey: "停用", SilentUpdates: true) });
        File.WriteAllText(Path.Combine(retryFolder.FullName, "update-error.txt"), "retry");
        var retryWindow = new MainWindow(null, retrySettings);
        _ = new WindowInteropHelper(retryWindow).EnsureHandle();
        retryWindow.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
        var timer = (System.Windows.Threading.DispatcherTimer)typeof(MainWindow)
            .GetField("updateTimer", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(retryWindow)!;
        if (!timer.IsEnabled || timer.Interval < TimeSpan.FromMinutes(29) || timer.Interval > TimeSpan.FromMinutes(30))
            failures.Add($"A failed startup update schedules a single wake-up in 30 minutes: {timer.IsEnabled}, {timer.Interval}");
        retryWindow.ResumeFromSleep();
        Check(timer.IsEnabled && timer.Interval > TimeSpan.FromMinutes(29) && timer.Interval <= TimeSpan.FromMinutes(30),
            "An early resume preserves the scheduled retry");
        typeof(MainWindow).GetField("nextCheck", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(retryWindow, DateTimeOffset.UtcNow.AddMinutes(-1));
        retryWindow.ResumeFromSleep();
        Check(timer.IsEnabled && timer.Interval == TimeSpan.FromHours(4), "Overdue resume starts a new check");
        retryWindow.ExitLauncher();
        Check(!timer.IsEnabled, "Exit stops scheduled checks");

        var iconQueue = new ShortcutIcons();
        var pending = Enumerable.Range(0, 64).Select(i =>
            iconQueue.GetAsync(new Shortcut("測試", directory.FullName, IconIndex: i))).ToArray();
        iconQueue.Suspend();
        try { Task.WhenAll(pending).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        if (!pending.Any(task => task.IsCanceled))
            failures.Add("Hiding the window cancels obsolete icon reads");
        var iconFile = new Shortcut("程式", Environment.ProcessPath!, IconFile: Environment.ProcessPath!);
        var firstIcon = iconQueue.GetAsync(iconFile);
        Check(firstIcon.GetAwaiter().GetResult() is not null, "Icon is available for reuse");
        iconQueue.Suspend();
        if (iconQueue.GetAsync(iconFile) != firstIcon)
            failures.Add("A recent, completed icon is reused across a short hide");
        if (iconQueue.GetAsync(iconFile with { IconFile = directory.FullName }) == firstIcon)
            failures.Add("Changing the icon path invalidates the previous icon");
        iconQueue.Clear();
        Check(iconQueue.GetAsync(iconFile) != firstIcon, "Expiry drops cached icons");
        iconQueue.Clear();

        var nullMenu = Path.Combine(directory.FullName, "null-fields.keycase");
        File.WriteAllText(nullMenu, """
            {"FormatVersion":1,"Pages":[{"Name":"測試","Shortcuts":{"16":{"Name":"程式","Target":"notepad.exe",
            "Description":null,"Arguments":null,"WorkingDirectory":null,"Group":null,"IconFile":null,"RelativeTo":null}}}],"Favorites":{}}
            """);
        var nullSlot = LibraryFile.LoadMenu(nullMenu, imported).Pages[0].Shortcuts[16];
        if (nullSlot.Description != "" || nullSlot.Arguments != "" || nullSlot.WorkingDirectory != "" ||
            nullSlot.Group != "" || nullSlot.IconFile != "" || nullSlot.RelativeTo != "")
            failures.Add("Null optional shortcut fields are normalized");
        var nullSettings = Path.Combine(directory.FullName, "null-fields.json");
        File.WriteAllText(nullSettings, File.ReadAllText(nullMenu).Replace("\"FormatVersion\":1", "\"Preferences\":{}"));
        Check(LibraryFile.Load(nullSettings).Pages[0].Shortcuts[16] == nullSlot,
            "Local settings and menu files normalize optional fields consistently");
        File.WriteAllText(nullMenu, File.ReadAllText(nullMenu).Replace("\"notepad.exe\"", "null"));
        try
        {
            LibraryFile.LoadMenu(nullMenu, imported);
            failures.Add("A null target must be rejected");
        }
        catch (InvalidDataException) { }
        Check(failures.Count == 0, string.Join(", ", failures));
        if (verifyTray)
        {
            var handle = new WindowInteropHelper(window).Handle;
            Check(!window.HotkeyWarning.IsVisible, "Test hotkey registration");
            SendMessage(handle, 0x0312, 1, 0);
            Check(!window.IsVisible, "Registered hotkey must hide a visible window");
            Check(window.Slots.Children.Count == 30 && window.Slots.Children[0] == match && window.Tabs.Children.Count > 0 &&
                  window.Favorites.Children.Count > 0 && window.Tabs.Children[0] == namedTab &&
                  window.Favorites.Children[0] == favorite, "Brief hide retains tabs and favorites");
            SendMessage(handle, 0x0312, 1, 0);
            Check(window.IsVisible && window.Slots.Children.Count == 30, "Hotkey restores the keyboard grid");
            Check(window.HasTrayIcon, "KeyCase notification icon");
            window.Close();
            Check(!window.IsVisible && window.HasTrayIcon, "Window close must keep the tray icon");
            window.ResumeFromSleep();
            Check(window.Tabs.Children.Count == 0 && window.Favorites.Children.Count == 0 && window.Slots.Children.Count == 0,
                "Cache expiry releases hidden controls");
            SendMessage(handle, 0x0312, 1, 0);
            Check(window.IsVisible, "Hotkey must restore a window closed to the tray");
            var settingsBefore = LibraryFile.Load(settings);
            Check(settingsBefore.Preferences.Hotkey == trayTestChord, "Tray must preserve the configured hotkey");
            window.WindowState = WindowState.Minimized;
            SendMessage(handle, 0x0312, 1, 0);
            Check(window.IsVisible && window.WindowState == WindowState.Normal, "Hotkey must restore a minimized window");
        }
        Check(window.Title == $"KeyCase v{Product.Version}", "Application title shows the current version");
        Check(window.HeaderText.Text == "KeyCase", "Application heading");
        var fileActions = window.MenuFilesButton.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().ToArray();
        Check(fileActions.Select(item => item.Header).SequenceEqual(new[] { "載入選單", "儲存選單", "另存選單", "加入 Windows 常用捷徑", "還原刪除的分頁" }),
            "Toolbar groups all menu commands");
        var pageActions = ((FrameworkElement)window.Tabs.Children[1]).ContextMenu.Items
            .OfType<System.Windows.Controls.MenuItem>();
        Check(pageActions.Select(item => item.Header).SequenceEqual(new[] { "重新命名", "刪除分頁" }),
            "Right-click actions exist on an unselected tab");
        Check(((FrameworkElement)window.Tabs.Children[0]).AllowDrop &&
              ((FrameworkElement)window.Slots.Children[0]).AllowDrop &&
              ((FrameworkElement)window.Favorites.Children[0]).AllowDrop, "Drag targets are enabled in the window");
        Check(window.Icon is not null, "Application icon");
        static System.Windows.Controls.DockPanel TabLabel(UIElement item) =>
            (System.Windows.Controls.DockPanel)((System.Windows.Controls.Button)item).Content;
        Check(TabLabel(window.Tabs.Children[5]).Children.Count == 1 &&
              TabLabel(window.Tabs.Children[0]).Children.Count == 2,
            "Unused unnamed pages show their key; named pages show their name");
        static bool HasExplorerOption(UIElement slot)
        {
            var button = (System.Windows.Controls.Button)slot;
            var menu = button.ContextMenu;
            menu.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent));
            return menu.Items.OfType<System.Windows.Controls.MenuItem>().Any(item => Equals(item.Header, "使用檔案總管開啟"));
        }
        Check(HasExplorerOption(window.Slots.Children[0]) && HasExplorerOption(window.Slots.Children[3])
            && !HasExplorerOption(window.Slots.Children[10]), "Explorer menu for file and folder targets");
        Check(ShortcutTarget.ResolvePath("notepad.exe", "") is { } program && File.Exists(program),
            "Resolve executable on Windows");
        Check(HotkeyChord.TryParse("Ctrl + Alt + Space", out var legacyHotkey) &&
              legacyHotkey == new HotkeyChord(ModifierKeys.Control | ModifierKeys.Alt, Key.Space), "Legacy hotkey");
        var defaultSetting = Library.Empty().Preferences.Hotkey;
        Check(HotkeyChord.TryParse(defaultSetting, out var defaultHotkey) &&
              defaultHotkey.Modifiers == ModifierKeys.Alt &&
              KeyInterop.VirtualKeyFromKey(defaultHotkey.Key) == 0xC0 &&
              HotkeyChord.Display(defaultSetting) == "Alt + `", "Default hotkey");
        var custom = new HotkeyChord(ModifierKeys.Windows | ModifierKeys.Control | ModifierKeys.Shift, Key.F11);
        Check(HotkeyChord.TryParse(custom.ToString(), out var parsed) && parsed == custom &&
              !HotkeyChord.TryParse("Ctrl + LeftShift", out _), "Custom hotkey round-trip");

        var icons = new ShortcutIcons();
        Check(icons.GetAsync(new Shortcut("資料夾", directory.FullName)).GetAwaiter().GetResult() is not null, "Folder icon");
        Check(icons.GetAsync(new Shortcut("程式", Environment.ProcessPath!)).GetAwaiter().GetResult() is not null, "Application icon");
        var linkPath = Path.Combine(directory.FullName, "KeyCase.lnk");
        var shellType = Type.GetTypeFromProgID("WScript.Shell")!;
        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic link = shell.CreateShortcut(linkPath);
        link.TargetPath = Environment.ProcessPath!;
        link.IconLocation = Environment.ProcessPath! + ",0";
        link.Save();
        Check(icons.GetAsync(new Shortcut("捷徑", linkPath)).GetAwaiter().GetResult() is not null, "Shortcut icon");
        using (var payload = System.Text.Json.JsonDocument.Parse("""
            {"schema":1,"version":"99.1.0","win-x64":{"url":"https://github.com/eric2100/KeyCase-Updates/releases/download/v99.1.0/KeyCase-99.1.0-win-x64.exe","sha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","size":1024}}
            """))
        {
            var json = payload.RootElement.GetRawText();
            Check(Updates.Parse(json, Product.Version)?.Version == new Version(99, 1, 0), "Update feed");
            Check(Updates.Parse(json, new Version(99, 1, 0)) is null, "Skip equal version");
            try
            {
                Updates.Parse(json.Replace("github.com", "example.com"), Product.Version);
                throw new InvalidOperationException("Accepted an untrusted update URL.");
            }
            catch (InvalidDataException) { }
        }
        var legacyPreferences = System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!;
        Check(legacyPreferences.MinimizeOnClose && legacyPreferences.ShowFavorites,
            "Legacy preferences retain the tray and favorites defaults");
        Capture(window, screenshot);
        if (expectedSettings == "design")
        {
            Check(window.MenuFileText.Text.EndsWith("（未儲存）", StringComparison.Ordinal), "Show unsaved menu state");
            window.MenuFilesButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            var menuPopup = window.MenuFilesButton.ContextMenu;
            Check(menuPopup.IsOpen, "Open toolbar menu");
            Check(window.RestoreMenu.IsEnabled && window.RestoreMenu.Items.Count == 10, "Show the ten available backups");
            CaptureElement(menuPopup, screenshot + ".menu.png");
            menuPopup.IsOpen = false;
            fileActions[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            Check(!LibraryFile.Load(settings).MenuDirty && window.MenuFileText.Text == "工作選單.keycase" &&
                  File.Exists(menu + ".bak"), "Save command writes the current file and clears its pending state");
            Forms.Settings(window, new Preferences(), dialog =>
            {
                Capture(dialog, screenshot + ".settings.png");
                dialog.Close();
            });
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            Capture(window, screenshot + ".compact.png");
            CheckCenteredPicture(window.Slots.Children[0], 37);
            CheckCenteredPicture(window.Favorites.Children[0], 27);
            var withoutMinimize = Path.Combine(directory.FullName, "close.json");
            LibraryFile.Save(withoutMinimize, imported with
            {
                Preferences = new Preferences(Hotkey: "停用", MinimizeOnClose: false, ShowFavorites: false)
            });
            var closable = new MainWindow(null, withoutMinimize);
            closable.Show();
            Check(closable.FavoritesPanel.Visibility == Visibility.Collapsed &&
                  closable.FavoritesLabel.Visibility == Visibility.Collapsed &&
                  LibraryFile.Load(withoutMinimize).Favorites.Count == imported.Favorites.Count,
                "Hiding favorites collapses the row and preserves the shortcuts");
            Capture(closable, screenshot + ".no-favorites.png");
            closable.Close();
            Check(!closable.HasTrayIcon, "Closing with minimize-on-close off exits the launcher");
        }
        if (expectedSettings == "hidden-startup")
        {
            var hiddenSettings = Path.Combine(directory.FullName, "hidden.json");
            LibraryFile.Save(hiddenSettings, imported with { Preferences = new Preferences(Hotkey: "停用", SilentUpdates: true) });
            var hidden = new MainWindow(null, hiddenSettings);
            _ = new WindowInteropHelper(hidden).EnsureHandle();
            hidden.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => { }));
            var scheduled = hidden.ChecksForUpdatesInBackground && hidden.HasTrayIcon && !hidden.IsVisible;
            hidden.ExitLauncher();
            Check(scheduled, "A tray-only startup must schedule automatic updates without showing the window");
        }
        window.ExitLauncher();
        if (verifyTray) Check(!window.HasTrayIcon, "Explicit exit must dispose the tray icon");
    }

    private static void VerifyWindowsTemplate()
    {
        var defaults = new Dictionary<int, Shortcut>();
        Check(WindowsFavorites.FillEmpty(defaults) == 10 &&
              defaults[59].Name == "傳統印表機清單" &&
              Path.GetFileName(defaults[59].Target) == "explorer.exe" &&
              File.Exists(defaults[59].Target) &&
              defaults[59].Arguments == "shell:PrintersFolder",
              "The default F1 opens the classic printers folder");

        var directory = Directory.CreateTempSubdirectory("KeyCase-windows-template-");
        var settings = Path.Combine(directory.FullName, "shortcuts.json");
        var existing = new Shortcut("已設定", "notepad.exe");
        var original = Library.Empty() with
        {
            Favorites = new() { [59] = existing, [64] = existing },
            Preferences = new Preferences(Hotkey: "停用")
        };
        LibraryFile.Save(settings, original);
        var window = new MainWindow(null, settings);
        try
        {
            window.Show();
            var action = window.MenuFilesButton.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>()
                .Single(item => Equals(item.Header, "加入 Windows 常用捷徑"));
            action.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            var saved = LibraryFile.Load(settings);
            Check(saved.Favorites.Count == 10 && saved.Favorites[59] == existing && saved.Favorites[64] == existing &&
                  saved.Favorites[60].Arguments == "ncpa.cpl" && saved.Preferences == original.Preferences,
                  "Windows template fills only empty favorite slots");
            var contents = File.ReadAllText(settings);
            action.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            Check(File.ReadAllText(settings) == contents, "A full favorite bar is unchanged");
        }
        finally { window.ExitLauncher(); }
    }

    private static void Capture(Window window, string screenshot)
        => CaptureElement((FrameworkElement)window.Content, screenshot);

    private static void CaptureElement(FrameworkElement content, string screenshot)
    {
        content.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => { }));
        content.UpdateLayout();
        var image = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        var capture = new DrawingVisual();
        using (var drawing = capture.RenderOpen())
        {
            var bounds = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
            drawing.DrawRectangle((Brush)Application.Current.FindResource("Canvas"), null, bounds);
            drawing.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None }, null, bounds);
        }
        image.Render(capture);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var output = File.Create(screenshot)) encoder.Save(output);
    }

    private static void CheckCenteredPicture(UIElement slot, double minimumWidth)
    {
        var cell = (System.Windows.Controls.Grid)((System.Windows.Controls.Button)slot).Content;
        var picture = cell.Children.OfType<System.Windows.Controls.Viewbox>().Single();
        var top = picture.TranslatePoint(new Point(0, 0), cell);
        Check(picture.ActualWidth >= minimumWidth &&
              Math.Abs(top.X + picture.ActualWidth / 2 - cell.ActualWidth / 2) <= 1,
              $"Shortcut picture is large and centered: width={picture.ActualWidth}, x={top.X}, cell={cell.ActualWidth}, minimum={minimumWidth}");
    }

    private static void Check(bool valid, string scenario)
    {
        if (!valid) throw new InvalidOperationException(scenario);
    }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}
