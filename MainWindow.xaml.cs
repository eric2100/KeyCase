using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KeyCase;

public partial class MainWindow : Window
{
    private const string KeyLabels = "QWERTYUIOPASDFGHJKL;ZXCVBNM,./";
    private readonly string path;
    private Library library;
    private int selected;
    private GlobalHotkey? hotkey;
    private bool canSave = true;
    private readonly CancellationTokenSource updateLifetime = new();
    private bool checkingUpdate;
    private bool manuallyRequestedUpdate;
    private string? stagedUpdate;
    private readonly ShortcutIcons icons = new();
    private readonly Button?[] emptySlots = new Button[LibraryFile.Slots.Length];
    private readonly Button?[] previousSlots = new Button[LibraryFile.Slots.Length];
    private readonly DispatcherTimer cacheExpiry = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly DispatcherTimer updateTimer = new();
    private DateTimeOffset nextCheck;
    private bool resumeAfterUpdate;
    private bool lastUpdateFailed;
    private string? updateNotice;
    private const string LayoutDragFormat = "KeyCase.MenuLayout";
    private readonly DispatcherTimer tabHoverTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private object? layoutDrag;
    private int? hoverPage;
    private bool exitRequested;
    private TrayIcon? tray;

    public MainWindow() : this(null) { }

    internal MainWindow(string? openPath, string? libraryPath = null)
    {
        path = libraryPath ?? LibraryFile.Location;
        library = Library.Empty();
        InitializeComponent();
        Title = $"{Product.Name} v{Product.Version}";
        try
        {
            library = LibraryFile.Load(path);
        }
        catch (Exception error)
        {
            canSave = false;
            Loaded += (_, _) => ShowError("無法讀取捷徑設定。請檢查設定檔或用備份還原後再開啟 KeyCase。", error);
        }
        Topmost = library.Preferences.StayOnTop;
        IsVisibleChanged += (_, _) => UpdateLayoutVisibility();
        StateChanged += (_, _) => UpdateLayoutVisibility();
        if (openPath is not null) Loaded += (_, _) => LoadMenuPath(openPath);
        updateTimer.Tick += async (_, _) => await AutomaticUpdateTick();
        cacheExpiry.Tick += (_, _) => ClearCaches();
        tabHoverTimer.Tick += (_, _) =>
        {
            var target = hoverPage;
            StopTabHover();
            if (layoutDrag is SlotAddress && target is int index && index != selected) SelectPage(index, false);
        };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        tray = new TrayIcon(source, ShowLauncher, ToggleLauncher, InstallReadyUpdate, ExitLauncher,
            () => IsVisible && WindowState != WindowState.Minimized, () => stagedUpdate is not null);
        hotkey = new GlobalHotkey(source, ToggleLauncher);
        RegisterHotkey(library.Preferences.Hotkey);
        SystemEvents.PowerModeChanged += PowerModeChanged;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (updateLifetime.IsCancellationRequested) return;
            ShowUpdateNotice();
            RefreshUpdateSchedule();
        }));
    }

    protected override void OnClosed(EventArgs e)
    {
        updateLifetime.Cancel();
        SystemEvents.PowerModeChanged -= PowerModeChanged;
        ClearCaches();
        updateTimer.Stop();
        tabHoverTimer.Stop();
        hotkey?.Dispose();
        tray?.Dispose();
        tray = null;
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (!exitRequested && library.Preferences.MinimizeOnClose && tray?.IsVisible == true)
        {
            e.Cancel = true;
            HideLauncher();
            return;
        }
        if (stagedUpdate is null) return;
        try
        {
            var resume = resumeAfterUpdate
                ? (!IsVisible ? "hidden" : WindowState == WindowState.Minimized ? "minimized" : "normal")
                : null;
            Updates.QueueInstall(stagedUpdate, resume);
        }
        catch (Exception error)
        {
            if (resumeAfterUpdate)
            {
                e.Cancel = true;
                exitRequested = false;
                resumeAfterUpdate = false;
                ScheduleUpdate(TimeSpan.FromMinutes(30));
                Status.Text = "無法啟動自動更新。可從「關於」再試一次。";
            }
            else if (IsVisible)
                ShowError("無法啟動更新。可從「關於」再試一次。", error);
            Updates.DeleteStaged(stagedUpdate);
        }
        stagedUpdate = null;
    }

    internal bool HasTrayIcon => tray?.IsVisible == true;
    internal bool ChecksForUpdatesInBackground => updateTimer.IsEnabled;

    internal void ExitLauncher()
    {
        exitRequested = true;
        Close();
    }

    internal void AllowSessionExit() => exitRequested = true;

    private void InstallReadyUpdate()
    {
        if (stagedUpdate is null) return;
        resumeAfterUpdate = true;
        ExitLauncher();
    }

    private void ToggleLauncher()
    {
        if (IsVisible && WindowState != WindowState.Minimized) HideLauncher();
        else ShowLauncher();
    }

    private void HideLauncher()
    {
        if (OwnedWindows.Cast<Window>().Any(window => window.IsVisible)) return;
        Hide();
    }

    private void ShowLauncher()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (Tabs.Children.Count > selected) ((Button)Tabs.Children[selected]).Focus();
    }

    private void Render()
    {
        if (Tabs is null) return;
        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            ClearHiddenLayout();
            return;
        }
        MenuFileText.Text = library.MenuPath is null
            ? "未命名選單"
            : Path.GetFileName(library.MenuPath) + (library.MenuDirty ? "（未儲存）" : "");
        MenuFileText.ToolTip = library.MenuPath is null
            ? "選「儲存選單」即可建立選單檔。"
            : library.MenuPath;
        HotkeyText.Text = library.Preferences.Hotkey == HotkeyChord.Disabled
            ? "" : HotkeyChord.Display(library.Preferences.Hotkey);
        Tabs.Children.Clear();
        Tabs.ColumnDefinitions.Clear();
        for (var index = 0; index < library.Pages.Count; index++)
        {
            var pageIndex = index;
            var pageNumber = (index + 1) % 10;
            var page = library.Pages[index];
            var pageName = page.Name;
            var generatedName = pageName == $"分頁 {pageNumber}";
            var showName = !generatedName || page.Shortcuts.Count > 0;
            Tabs.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = showName ? new GridLength(1, GridUnitType.Star) : new GridLength(40)
            });
            var tabLabel = new DockPanel();
            var key = new TextBlock
            {
                Text = pageNumber.ToString(),
                FontWeight = FontWeights.SemiBold,
                Margin = showName ? new Thickness(0, 0, 6, 0) : default
            };
            DockPanel.SetDock(key, Dock.Left);
            tabLabel.Children.Add(key);
            if (showName) tabLabel.Children.Add(new TextBlock
            {
                Text = generatedName ? "分頁" : pageName,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var button = new Button
            {
                Content = tabLabel,
                Padding = new Thickness(4, 5, 4, 5),
                Margin = new Thickness(4, 0, 0, 0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                FontSize = 14,
                ToolTip = showName ? pageName : "空白分頁"
            };
            Grid.SetColumn(button, index);
            SetTabSelection(button, index == selected);
            AutomationProperties.SetName(button, showName ? $"分頁 {pageNumber}：{pageName}" : $"分頁 {pageNumber}，空白");
            button.Click += (_, _) => SelectPage(pageIndex, true);
            button.ContextMenu = PageMenu(pageIndex, button);
            WirePageDrag(button, pageIndex);
            Tabs.Children.Add(button);
        }

        Favorites.Children.Clear();
        var favoritesVisibility = library.Preferences.ShowFavorites ? Visibility.Visible : Visibility.Collapsed;
        FavoritesLabel.Visibility = favoritesVisibility;
        FavoritesPanel.Visibility = favoritesVisibility;
        if (library.Preferences.ShowFavorites)
            foreach (var slot in LibraryFile.Favorites)
                Favorites.Children.Add(MakeSlot(slot, "F" + (slot - 58), library.Favorites, true));

        RenderPage();
    }

    private static void SetTabSelection(Button button, bool active)
    {
        button.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
        if (active)
        {
            button.SetResourceReference(BackgroundProperty, "Accent");
            button.SetResourceReference(ForegroundProperty, SystemParameters.HighContrast ? SystemColors.HighlightTextBrushKey : "Surface");
        }
        else
        {
            button.ClearValue(BackgroundProperty);
            button.ClearValue(ForegroundProperty);
        }
    }

    private void RenderPage()
    {
        RefreshSlots(Slots, LibraryFile.Slots, library.Pages[selected].Shortcuts, false);
        CancelUnusedIcons();
        UpdateStatus();
    }

    private void UpdateStatus()
    {
        var shortcuts = library.Pages[selected].Shortcuts;
        var count = (library.Preferences.ShowFavorites ? library.Favorites.Values.Count(Matches) : 0) + shortcuts.Values.Count(Matches);
        var searchScope = library.Preferences.ShowFavorites ? "這個分頁和常用列" : "這個分頁";
        Status.Text = Search.Text.Trim().Length > 0
            ? $"{searchScope}有 {count} 筆符合"
            : shortcuts.Count == 0
                ? "點空格或拖入檔案，即可新增捷徑。"
                : "按 1–0 切換分頁。按格上的鍵啟動，按右鍵編輯。";
    }

    private void UpdateLayoutVisibility()
    {
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            cacheExpiry.Stop();
            if (Tabs.Children.Count == 0) Render();
            else
            {
                foreach (var button in Favorites.Children.OfType<Button>()) EnsureIcon(button);
                RenderPage();
            }
            if (updateNotice is not null) Dispatcher.BeginInvoke(DispatcherPriority.Background, PresentUpdateNotice);
            return;
        }
        icons.Suspend();
        cacheExpiry.Start();
    }

    private void ClearHiddenLayout()
    {
        Slots.Children.Clear();
        Tabs.Children.Clear();
        Tabs.ColumnDefinitions.Clear();
        Favorites.Children.Clear();
    }

    private void ClearCaches()
    {
        cacheExpiry.Stop();
        ClearHiddenLayout();
        icons.Clear();
        Array.Clear(emptySlots);
        Array.Clear(previousSlots);
    }

    private Button MakeSlot(int slot, string key, Dictionary<int, Shortcut> entries, bool favorite)
    {
        entries.TryGetValue(slot, out var item);
        var name = item?.Name ?? "新增捷徑";
        var showItem = item is not null && Matches(item);
        var candidate = new Button
        {
            Tag = item,
            Margin = new Thickness(2),
            Padding = new Thickness(favorite ? 6 : 4, 4, favorite ? 6 : 4, 4),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            AllowDrop = true,
            ToolTip = item is null ? "新增捷徑" : string.Join("\n", new[] { item.Name, item.Description, item.Target }.Where(value => value.Length > 0))
        };
        AutomationProperties.SetName(candidate, $"{key} {name}");
        var contents = new Grid();
        contents.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contents.RowDefinitions.Add(new RowDefinition());
        contents.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var label = new TextBlock { Text = key, FontSize = 11, FontWeight = FontWeights.SemiBold };
        label.SetResourceReference(ForegroundProperty, "Muted");
        var keycap = new Border
        {
            Child = label, Padding = new Thickness(favorite ? 4 : 2, 0, favorite ? 4 : 2, 0), CornerRadius = new CornerRadius(3),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        keycap.SetResourceReference(Border.BackgroundProperty, "KeyFill");
        contents.Children.Add(keycap);
        if (showItem)
        {
            var size = favorite ? 28 : 44;
            var image = new Image { Width = size, Height = size, Stretch = System.Windows.Media.Stretch.Uniform };
            System.Windows.Media.RenderOptions.SetBitmapScalingMode(image, System.Windows.Media.BitmapScalingMode.HighQuality);
            var picture = new Viewbox
            {
                Child = image,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetRow(picture, 1);
            contents.Children.Add(picture);
            _ = SetShortcutIcon(image, item!);
        }
        var caption = new TextBlock
        {
            Text = showItem ? name : item is null ? "＋" : "",
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            Margin = showItem ? new Thickness(0, 1, 0, 0) : new Thickness(),
            FontWeight = showItem ? FontWeights.SemiBold : FontWeights.Normal
        };
        Grid.SetRow(caption, showItem ? 2 : 1);
        contents.Children.Add(caption);
        candidate.Content = contents;
        candidate.IsEnabled = item is null || showItem;
        if (!showItem) candidate.SetResourceReference(BackgroundProperty, "Canvas");
        candidate.Click += (_, _) => { if (item is null) Edit(slot, favorite); else Launch(item); };
        var menu = new ContextMenu();
        menu.Opened += (_, _) =>
        {
            if (menu.Items.Count == 0) PopulateSlotMenu(menu, slot, favorite, item);
        };
        candidate.ContextMenu = menu;
        SlotAddress Address() => new(favorite ? null : selected, slot);
        if (showItem) EnableDrag(candidate, () => Address());
        candidate.DragOver += (_, e) =>
        {
            e.Effects = InternalDrag(e) && layoutDrag is SlotAddress source && source != Address()
                ? DragDropEffects.Move
                : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            MarkDropTarget(candidate, e.Effects != DragDropEffects.None);
            e.Handled = true;
        };
        candidate.DragLeave += (_, _) => MarkDropTarget(candidate, false);
        candidate.Drop += (_, e) =>
        {
            MarkDropTarget(candidate, false);
            if (InternalDrag(e) && layoutDrag is SlotAddress source)
                e.Effects = MoveShortcut(source, Address()) ? DragDropEffects.Move : DragDropEffects.None;
            else if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths)
                Edit(slot, favorite, paths[0]);
            else if (e.Data.GetDataPresent(DataFormats.FileDrop))
                Status.Text = "一次可拖入一個檔案或資料夾。";
            e.Handled = true;
        };
        return candidate;
    }

    private void PopulateSlotMenu(ContextMenu menu, int slot, bool favorite, Shortcut? item)
    {
        var edit = new MenuItem { Header = item is null ? "新增捷徑" : "編輯捷徑" };
        edit.Click += (_, _) => Edit(slot, favorite);
        menu.Items.Add(edit);
        if (item is not null)
        {
            if (ShortcutTarget.IsFileTarget(item.Target))
            {
                var explorer = new MenuItem { Header = "使用檔案總管開啟" };
                explorer.Click += (_, _) =>
                {
                    try { ShortcutTarget.OpenInExplorer(item); }
                    catch (Exception error) { ShowError($"無法在檔案總管開啟「{item.Target}」。", error); }
                };
                menu.Items.Insert(0, explorer);
            }
            var remove = new MenuItem { Header = "刪除捷徑" };
            remove.Click += (_, _) =>
            {
                if (Confirm($"要刪除「{item.Name}」嗎？")) SetSlot(slot, favorite, null);
            };
            menu.Items.Add(remove);
        }
    }

    private void EnableDrag(Button button, Func<object> payload)
    {
        Point? start = null;
        button.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(this);
        button.PreviewMouseLeftButtonUp += (_, _) => start = null;
        button.LostMouseCapture += (_, _) => start = null;
        button.PreviewMouseMove += (_, e) =>
        {
            if (start is not Point origin || e.LeftButton != MouseButtonState.Pressed || layoutDrag is not null) return;
            var distance = e.GetPosition(this) - origin;
            if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;

            start = null;
            e.Handled = true;
            button.ReleaseMouseCapture();
            layoutDrag = payload();
            try
            {
                DragDrop.DoDragDrop(this, new DataObject(LayoutDragFormat, "KeyCase"), DragDropEffects.Move);
            }
            finally
            {
                layoutDrag = null;
                StopTabHover();
            }
        };
    }

    private void WirePageDrag(Button button, int pageIndex)
    {
        button.AllowDrop = true;
        if (library.Pages.Count > 1) EnableDrag(button, () => pageIndex);
        button.DragOver += (_, e) =>
        {
            if (!InternalDrag(e)) return;
            e.Effects = DragDropEffects.None;
            if (layoutDrag is SlotAddress source && source.PageIndex != pageIndex)
            {
                if (pageIndex != selected && hoverPage != pageIndex)
                {
                    tabHoverTimer.Stop();
                    hoverPage = pageIndex;
                    tabHoverTimer.Start();
                }
                if (MenuArrangement.FindOpenSlot(library, source, pageIndex) is not null)
                    e.Effects = DragDropEffects.Move;
            }
            else if (layoutDrag is int from && from != pageIndex)
                e.Effects = DragDropEffects.Move;
            MarkDropTarget(button, e.Effects == DragDropEffects.Move);
            e.Handled = true;
        };
        button.DragLeave += (_, _) =>
        {
            if (hoverPage == pageIndex) StopTabHover();
            MarkDropTarget(button, false);
        };
        button.Drop += (_, e) =>
        {
            if (!InternalDrag(e)) return;
            StopTabHover();
            MarkDropTarget(button, false);
            e.Effects = DragDropEffects.None;
            if (layoutDrag is SlotAddress source &&
                MenuArrangement.FindOpenSlot(library, source, pageIndex) is SlotAddress destination)
            {
                if (MoveShortcut(source, destination, showPage: true)) e.Effects = DragDropEffects.Move;
            }
            else if (layoutDrag is int from && MenuArrangement.ReorderPage(library, from, pageIndex) is { } arranged)
            {
                var oldSelection = selected;
                if (Commit(arranged))
                {
                    SelectPage(MenuArrangement.ShiftedPageIndex(oldSelection, from, pageIndex), false);
                    Status.Text = "已調整分頁順序。";
                    e.Effects = DragDropEffects.Move;
                }
            }
            e.Handled = true;
        };
    }

    private bool InternalDrag(DragEventArgs e) =>
        layoutDrag is not null && e.Data.GetDataPresent(LayoutDragFormat, autoConvert: false);

    private void StopTabHover()
    {
        tabHoverTimer.Stop();
        hoverPage = null;
    }

    private static void MarkDropTarget(Button button, bool marked)
    {
        if (marked) button.SetResourceReference(BorderBrushProperty, "Accent");
        else button.ClearValue(BorderBrushProperty);
    }

    private bool MoveShortcut(SlotAddress source, SlotAddress target, bool showPage = false)
    {
        var moved = MenuArrangement.MoveShortcut(library, source, target);
        if (moved is null || !Commit(moved)) return false;
        if (showPage && target.PageIndex is int pageIndex && pageIndex != selected) SelectPage(pageIndex, false);
        Status.Text = "已移動捷徑。";
        return true;
    }

    private void EnsureIcon(Button button)
    {
        if (button.Tag is Shortcut item && button.Content is Grid grid &&
            grid.Children.OfType<Viewbox>().FirstOrDefault()?.Child is Image { Source: null } image)
            _ = SetShortcutIcon(image, item);
    }

    private async Task SetShortcutIcon(Image image, Shortcut item)
    {
        try
        {
            var read = icons.GetAsync(item);
            if (read.IsCompletedSuccessfully) image.Source = read.Result;
            else
            {
                var source = await read;
                if (image.IsVisible) image.Source = source;
            }
        }
        catch (OperationCanceledException) { }
    }

    private bool Matches(Shortcut item)
    {
        var query = Search.Text.Trim();
        return query.Length == 0 || new[] { item.Name, item.Target, item.Description }
            .Any(value => value.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsVisible || WindowState == WindowState.Minimized || Tabs is null || Tabs.Children.Count == 0) return;
        RefreshSlots(Slots, LibraryFile.Slots, library.Pages[selected].Shortcuts, false);
        if (library.Preferences.ShowFavorites)
            RefreshSlots(Favorites, LibraryFile.Favorites, library.Favorites, true);
        CancelUnusedIcons();
        UpdateStatus();
    }

    private void CancelUnusedIcons()
    {
        var visible = Slots.Children.OfType<Button>().Concat(Favorites.Children.OfType<Button>())
            .Where(button => button.IsEnabled).Select(button => button.Tag).OfType<Shortcut>();
        icons.CancelUnused(visible);
    }

    private void RefreshSlots(Panel panel, int[] keys, Dictionary<int, Shortcut> entries, bool favorite)
    {
        for (var index = 0; index < keys.Length; index++)
        {
            var slot = keys[index];
            entries.TryGetValue(slot, out var item);
            var current = index < panel.Children.Count ? (Button)panel.Children[index] : null;
            var enabled = item is null || Matches(item);
            if (current is not null && Equals(current.Tag, item) && current.IsEnabled == enabled)
            {
                if (current.IsLoaded && current.IsVisible) EnsureIcon(current);
                continue;
            }
            var label = favorite ? "F" + (index + 1) : KeyLabels[index].ToString();
            Button replacement;
            if (!favorite && item is null)
                replacement = emptySlots[index] ??= MakeSlot(slot, label, entries, false);
            else if (!favorite && previousSlots[index] is { } previous &&
                     Equals(previous.Tag, item) && previous.IsEnabled == enabled)
            {
                replacement = previous;
                previousSlots[index] = null;
                EnsureIcon(replacement);
            }
            else replacement = MakeSlot(slot, label, entries, favorite);
            if (current is not null)
            {
                panel.Children.RemoveAt(index);
                if (!favorite && current.Tag is Shortcut) previousSlots[index] = current;
            }
            panel.Children.Insert(index, replacement);
        }
    }

    private void SelectPage(int index, bool focus)
    {
        if (selected != index)
        {
            SetTabSelection((Button)Tabs.Children[selected], false);
            selected = index;
            SetTabSelection((Button)Tabs.Children[selected], true);
            RenderPage();
        }
        if (focus) ((Button)Tabs.Children[index]).Focus();
    }

    private void HandleKey(object sender, KeyEventArgs e)
    {
        var modifiers = Keyboard.Modifiers;
        if (!e.IsRepeat && modifiers == ModifierKeys.Control && e.Key == Key.O)
        {
            e.Handled = true;
            ChooseMenuFile();
            return;
        }
        if (!e.IsRepeat && (modifiers == ModifierKeys.Control ||
            modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) && e.Key == Key.S)
        {
            e.Handled = true;
            SaveMenu(modifiers.HasFlag(ModifierKeys.Shift));
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            Search.Focus();
            Search.SelectAll();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && Search.Text.Length > 0)
        {
            Search.Clear();
            ((Button)Tabs.Children[selected]).Focus();
            e.Handled = true;
            return;
        }
        if (Search.IsKeyboardFocused || Keyboard.Modifiers != ModifierKeys.None || e.IsRepeat) return;

        if (e.Key is >= Key.D0 and <= Key.D9 or >= Key.NumPad0 and <= Key.NumPad9)
        {
            var digit = e.Key <= Key.D9 ? e.Key - Key.D0 : e.Key - Key.NumPad0;
            var index = (digit + 9) % 10;
            if (index < library.Pages.Count) SelectPage(index, true);
            e.Handled = true;
            return;
        }

        var code = GlobalHotkey.ScanCode(e.Key);
        if ((library.Favorites.TryGetValue(code, out var item) ||
             library.Pages[selected].Shortcuts.TryGetValue(code, out item)) && Matches(item))
        {
            Launch(item);
            e.Handled = true;
        }
    }

    private void Edit(int slot, bool favorite, string? target = null)
    {
        var entries = favorite ? library.Favorites : library.Pages[selected].Shortcuts;
        entries.TryGetValue(slot, out var old);
        var item = old ?? new Shortcut("", "");
        if (target is not null)
            item = item with { Name = Path.GetFileName(target.TrimEnd('\\', '/')), Target = target };
        var result = Forms.EditShortcut(this, item);
        if (result is not null) SetSlot(slot, favorite, result);
    }

    private void SetSlot(int slot, bool favorite, Shortcut? item)
    {
        var page = library.Pages[selected];
        var entries = new Dictionary<int, Shortcut>(favorite ? library.Favorites : page.Shortcuts);
        if (item is null) entries.Remove(slot); else entries[slot] = item;
        var pages = library.Pages.ToList();
        if (!favorite) pages[selected] = page with { Shortcuts = entries };
        Commit(favorite ? library with { Favorites = entries } : library with { Pages = pages });
    }

    private void AddTab(object sender, RoutedEventArgs e)
    {
        if (library.Pages.Count == 10)
        {
            Status.Text = "最多可設 10 個分頁。";
            return;
        }
        var name = Forms.AskName(this, "新增分頁", $"分頁 {(library.Pages.Count + 1) % 10}");
        if (name is not null && Commit(library with { Pages = [.. library.Pages, new Page(name, [])] }))
            SelectPage(library.Pages.Count - 1, true);
    }

    private void TabOptions(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu = PageMenu(selected, button);
        button.ContextMenu.IsOpen = true;
    }

    private ContextMenu PageMenu(int index, Button button)
    {
        var choice = new ContextMenu { PlacementTarget = button };
        var rename = new MenuItem { Header = "重新命名" };
        rename.Click += (_, _) =>
        {
            var name = Forms.AskName(this, "重新命名分頁", library.Pages[index].Name);
            if (name is null) return;
            var pages = library.Pages.ToList();
            pages[index] = pages[index] with { Name = name };
            Commit(library with { Pages = pages });
        };
        var delete = new MenuItem { Header = "刪除分頁", IsEnabled = library.Pages.Count > 1 };
        delete.Click += (_, _) =>
        {
            if (!Confirm($"要刪除「{library.Pages[index].Name}」和裡面的捷徑嗎？\n\nKeyCase 會先備份選單。"))
                return;
            var next = MenuArrangement.DeletePage(library, index, DateTimeOffset.UtcNow);
            if (next is not null && Commit(next, selection: index < selected ? selected - 1 : selected))
                Status.Text = "已刪除分頁。可從「選單」還原。";
        };
        choice.Items.Add(rename);
        choice.Items.Add(delete);
        return choice;
    }

    private bool RegisterHotkey(string chord)
    {
        var registered = hotkey?.Set(chord) != false;
        HotkeyWarning.Visibility = registered ? Visibility.Collapsed : Visibility.Visible;
        return registered;
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        var previous = library.Preferences;
        hotkey?.Set(HotkeyChord.Disabled);
        var next = Forms.Settings(this, library.Preferences);
        if (next is null)
        {
            RegisterHotkey(previous.Hotkey);
            return;
        }
        if (!RegisterHotkey(next.Hotkey))
        {
            RegisterHotkey(previous.Hotkey);
            MessageBox.Show(this, "Windows 保留了這個熱鍵，或已有其他程式使用。請選另一組。",
                "KeyCase", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!Commit(library with { Preferences = next }))
        {
            RegisterHotkey(previous.Hotkey);
            return;
        }
        Topmost = next.StayOnTop;
        if (!next.SilentUpdates && !manuallyRequestedUpdate && stagedUpdate is not null)
        {
            Updates.DeleteStaged(stagedUpdate);
            stagedUpdate = null;
        }
        if (previous.SilentUpdates != next.SilentUpdates) RefreshUpdateSchedule();
    }

    private void RefreshUpdateSchedule()
    {
        updateTimer.Stop();
        if (!library.Preferences.SilentUpdates)
            return;
        if (lastUpdateFailed) ScheduleUpdate(TimeSpan.FromMinutes(30));
        else
        {
            nextCheck = DateTimeOffset.UtcNow;
            _ = AutomaticUpdateTick();
        }
    }

    private void ScheduleUpdate(TimeSpan delay)
    {
        updateTimer.Stop();
        if (!library.Preferences.SilentUpdates || updateLifetime.IsCancellationRequested) return;
        nextCheck = DateTimeOffset.UtcNow + delay;
        updateTimer.Interval = delay;
        updateTimer.Start();
    }

    private void PowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(new Action(ResumeFromSleep));
    }

    internal void ResumeFromSleep()
    {
        if (cacheExpiry.IsEnabled) ClearCaches();
        if (updateTimer.IsEnabled) _ = AutomaticUpdateTick();
    }

    private async Task AutomaticUpdateTick()
    {
        updateTimer.Stop();
        if (updateLifetime.IsCancellationRequested || !library.Preferences.SilentUpdates || stagedUpdate is not null) return;
        var remaining = nextCheck - DateTimeOffset.UtcNow;
        if (remaining > TimeSpan.Zero)
        {
            updateTimer.Interval = remaining;
            updateTimer.Start();
            return;
        }
        ScheduleUpdate(TimeSpan.FromHours(4));
        if (checkingUpdate) return;
        await CheckUpdate(null);
    }

    private void OpenAbout(object sender, RoutedEventArgs e) => Product.About(this, CheckUpdate).ShowDialog();

    private async Task CheckUpdate(Window? dialog)
    {
        if (checkingUpdate)
        {
            if (dialog is not null) MessageBox.Show(dialog, "正在檢查或下載更新。", "KeyCase");
            return;
        }
        if (stagedUpdate is not null)
        {
            if (dialog is not null)
                MessageBox.Show(dialog, "更新已下載。可從系統匣選「安裝已下載的更新」，或在結束 KeyCase 時安裝。", "KeyCase");
            return;
        }

        checkingUpdate = true;
        try
        {
            var release = await Updates.CheckAsync(updateLifetime.Token);
            if (release is null)
            {
                if (dialog?.IsVisible == true) MessageBox.Show(dialog, $"目前已是最新版（{Product.Version}）。", "KeyCase");
                return;
            }
            var installAutomatically = library.Preferences.SilentUpdates;
            if (dialog is null && !installAutomatically) return;
            if (!installAutomatically && dialog is not null &&
                (!dialog.IsVisible || MessageBox.Show(dialog,
                    $"有新版本 {release.Version}。要現在下載嗎？下載後可從系統匣安裝。", "KeyCase",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes))
                return;

            var path = await Updates.DownloadAsync(release, updateLifetime.Token);
            if (updateLifetime.IsCancellationRequested || (installAutomatically && !library.Preferences.SilentUpdates))
            {
                Updates.DeleteStaged(path);
                return;
            }
            stagedUpdate = path;
            manuallyRequestedUpdate = !installAutomatically;
            if (!manuallyRequestedUpdate)
            {
                InstallReadyUpdate();
                return;
            }
            Status.Text = $"已下載 {release.Version}，可從系統匣安裝更新。";
            if (dialog?.IsVisible == true) MessageBox.Show(dialog, Status.Text, "KeyCase");
        }
        catch (OperationCanceledException) when (updateLifetime.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (dialog?.IsVisible == true)
                MessageBox.Show(dialog, $"無法完成線上更新。\n\n{error.Message}", "KeyCase",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            else if (IsVisible) Status.Text = "自動更新暫時無法使用，可從「關於」重試。";
            if (dialog is null) ScheduleUpdate(TimeSpan.FromMinutes(30));
        }
        finally { checkingUpdate = false; }
    }

    private void ShowUpdateNotice()
    {
        var notice = Path.Combine(Path.GetDirectoryName(path)!, "update-error.txt");
        try
        {
            if (!File.Exists(notice)) return;
            lastUpdateFailed = true;
            updateNotice = $"上次更新未完成：{File.ReadAllText(notice)}";
            PresentUpdateNotice();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void PresentUpdateNotice()
    {
        if (!IsVisible || WindowState == WindowState.Minimized || updateNotice is null) return;
        var message = updateNotice;
        updateNotice = null;
        MessageBox.Show(this, message, "KeyCase", MessageBoxButton.OK, MessageBoxImage.Warning);
        try { File.Delete(Path.Combine(Path.GetDirectoryName(path)!, "update-error.txt")); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void OpenMenuFiles(object sender, RoutedEventArgs e)
    {
        MenuFilesButton.ContextMenu.PlacementTarget = MenuFilesButton;
        MenuFilesButton.ContextMenu.IsOpen = true;
    }

    private void RefreshRestoreActions(object sender, RoutedEventArgs e)
    {
        RestoreMenu.Items.Clear();
        var history = library.DeleteHistory;
        RestoreMenu.IsEnabled = history is { Count: > 0 };
        if (history is null) return;
        for (var index = history.Count - 1; index >= 0; index--)
        {
            var entry = index;
            var backup = history[index];
            var menuName = backup.MenuPath is null ? "未命名選單" : Path.GetFileName(backup.MenuPath);
            var item = new MenuItem
            {
                Header = backup.DeletedPage.Replace("_", "__"),
                InputGestureText = backup.Created.ToLocalTime().ToString("MM/dd HH:mm"),
                ToolTip = menuName
            };
            item.Click += (_, _) =>
            {
                if (!Confirm($"要還原「{menuName}」到刪除「{backup.DeletedPage}」之前嗎？\n\n目前的分頁與常用捷徑會換成備份內容。這筆及之後的備份會從清單移除。"))
                    return;
                var restored = MenuArrangement.RestoreDeletion(library, entry);
                if (restored is not null && Commit(restored)) Status.Text = "已還原選單。";
            };
            RestoreMenu.Items.Add(item);
        }
    }

    private void OpenMenuFile(object sender, RoutedEventArgs e) => ChooseMenuFile();

    private void AddWindowsFavorites(object sender, RoutedEventArgs e)
    {
        var favorites = new Dictionary<int, Shortcut>(library.Favorites);
        var added = WindowsFavorites.FillEmpty(favorites);
        if (added == 0)
        {
            Status.Text = "F1–F10 已填滿，沒有新增捷徑。";
            return;
        }
        if (Commit(library with { Favorites = favorites }))
            Status.Text = $"已加入 {added} 個 Windows 捷徑到常用列。";
    }

    private void SaveCurrentMenu(object sender, RoutedEventArgs e) => SaveMenu(saveAs: false);

    private void SaveMenuCopy(object sender, RoutedEventArgs e) => SaveMenu(saveAs: true);

    private void ChooseMenuFile()
    {
        var picker = new OpenFileDialog
        {
            Title = "載入選單",
            Filter = "選單檔 (*.keycase;*.mld;favorites.cfg)|*.keycase;*.mld;favorites.cfg|所有檔案 (*.*)|*.*"
        };
        if (picker.ShowDialog(this) == true) LoadMenuPath(picker.FileName);
    }

    internal void LoadMenuPath(string menuPath)
    {
        try
        {
            var keyCaseFile = LibraryFile.IsMenuPath(menuPath);
            var next = keyCaseFile ? LibraryFile.LoadMenu(menuPath, library) : LibraryFile.Import(menuPath, library);
            var favoritesOnly = !keyCaseFile && !ReferenceEquals(next.Favorites, library.Favorites);
            var contents = favoritesOnly ? "常用列" : keyCaseFile ? "分頁和常用捷徑" : "分頁和捷徑";
            var unsaved = library.MenuDirty && library.MenuPath is not null ? "目前的變更尚未儲存到選單檔。\n\n" : "";
            if (!Confirm($"{unsaved}載入「{Path.GetFileName(menuPath)}」會取代目前的{contents}。要繼續嗎？")) return;
            if (!keyCaseFile && !favoritesOnly) next = next with { MenuPath = null };
            if (Commit(next, useSavedMenu: keyCaseFile)) Status.Text = $"已載入「{Path.GetFileName(menuPath)}」。";
        }
        catch (Exception error)
        {
            ShowError("無法載入這個選單檔。", error);
        }
    }

    private void SaveMenu(bool saveAs)
    {
        var target = library.MenuPath;
        if (saveAs || target is null)
        {
            var picker = new SaveFileDialog
            {
                Title = saveAs ? "另存選單" : "儲存選單",
                Filter = "KeyCase 選單 (*.keycase)|*.keycase",
                DefaultExt = LibraryFile.MenuExtension,
                AddExtension = true,
                FileName = Path.GetFileNameWithoutExtension(target) ?? "我的選單"
            };
            if (picker.ShowDialog(this) != true) return;
            target = picker.FileName;
        }
        SaveMenuPath(target);
    }

    internal void SaveMenuPath(string target)
    {
        try
        {
            LibraryFile.SaveMenu(target, library);
            if (Commit(library with { MenuPath = target, MenuDirty = false }, useSavedMenu: true))
                Status.Text = $"已儲存「{Path.GetFileName(target)}」。";
            else
                Status.Text = "選單檔已儲存，無法記住目前的選單位置。";
        }
        catch (Exception error)
        {
            ShowError("無法儲存選單。請確認選單檔可寫入。", error);
        }
    }

    private bool Commit(Library next, bool useSavedMenu = false, int? selection = null)
    {
        if (!canSave)
        {
            Status.Text = "請先修正設定檔，再重新開啟 KeyCase。";
            return false;
        }
        try
        {
            if (!useSavedMenu && (!ReferenceEquals(library.Pages, next.Pages) ||
                !ReferenceEquals(library.Favorites, next.Favorites)))
                next = next with { MenuDirty = true };
            LibraryFile.Save(path, next);
            library = next;
            selected = Math.Min(selection ?? selected, library.Pages.Count - 1);
            Render();
            return true;
        }
        catch (Exception error)
        {
            ShowError("無法儲存變更。請確認設定資料夾可寫入。", error);
            return false;
        }
    }

    private void Launch(Shortcut item)
    {
        var items = string.IsNullOrWhiteSpace(item.Group)
            ? [item]
            : library.Favorites.Values.Concat(library.Pages.SelectMany(page => page.Shortcuts.Values))
                .Where(shortcut => shortcut.Group == item.Group && shortcut.Target.Length > 0).ToArray();
        if (items.Length == 0)
        {
            MessageBox.Show(this, $"群組「{item.Group}」沒有可啟動的捷徑。請先設定啟動目標。", "KeyCase",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        List<string> errors = [];
        foreach (var shortcut in items)
        {
            try
            {
                var target = Resolve(shortcut.Target, shortcut.RelativeTo);
                if (ShortcutTarget.IsFileTarget(target) &&
                    (target.EndsWith(".mld", StringComparison.OrdinalIgnoreCase) || LibraryFile.IsMenuPath(target)))
                {
                    LoadMenuPath(target);
                    continue;
                }
                var start = new ProcessStartInfo(target, shortcut.Arguments)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Resolve(shortcut.WorkingDirectory, shortcut.RelativeTo),
                    Verb = shortcut.AsAdministrator ? "runas" : "",
                    WindowStyle = shortcut.WindowStyle switch
                    {
                        1 => ProcessWindowStyle.Hidden,
                        2 => ProcessWindowStyle.Minimized,
                        3 => ProcessWindowStyle.Maximized,
                        _ => ProcessWindowStyle.Normal
                    }
                };
                using var process = Process.Start(start);
            }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223) { }
            catch (Exception error)
            {
                errors.Add($"{shortcut.Name}：{error.Message}");
            }
        }
        if (errors.Count > 0) ShowError("有捷徑無法啟動。請檢查目標和路徑。", new InvalidOperationException(string.Join("\n", errors)));
        else if (library.Preferences.HideAfterLaunch) WindowState = WindowState.Minimized;
    }

    internal static string Resolve(string value, string baseDirectory)
    {
        value = Environment.ExpandEnvironmentVariables(value.Trim());
        if (value.Length > 0 && (value[0] is '\\' or '/') &&
            !Path.IsPathFullyQualified(value) && Path.IsPathFullyQualified(baseDirectory))
        {
            var rootedCandidate = Path.GetFullPath(value, baseDirectory);
            if (File.Exists(rootedCandidate) || Directory.Exists(rootedCandidate)) return rootedCandidate;
        }
        if (value.Length == 0 || baseDirectory.Length == 0 || Path.IsPathRooted(value) ||
            Uri.TryCreate(value, UriKind.Absolute, out _)) return value;

        var candidate = Path.GetFullPath(value, baseDirectory);
        return File.Exists(candidate) || Directory.Exists(candidate) || value.Contains('\\') || value.Contains('/')
            ? candidate : value;
    }

    private bool Confirm(string question) => MessageBox.Show(this, question, "KeyCase",
        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void ShowError(string message, Exception error) =>
        MessageBox.Show(this, message + "\n\n" + error.Message, "KeyCase", MessageBoxButton.OK, MessageBoxImage.Error);
}
