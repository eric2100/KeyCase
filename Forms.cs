using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace KeyCase;

internal static class Forms
{
    public static Shortcut? EditShortcut(Window owner, Shortcut previous)
    {
        var (dialog, panel) = Create(owner, "編輯捷徑", 510);
        var name = Field(panel, "名稱", previous.Name, 80);
        var target = Field(panel, "目標路徑或網址", previous.Target);
        var browse = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var file = new Button { Content = "選擇檔案", Margin = new Thickness(0, 0, 5, 0) };
        file.Click += (_, _) =>
        {
            var picker = new OpenFileDialog();
            if (picker.ShowDialog(dialog) == true) target.Text = picker.FileName;
        };
        var folder = new Button { Content = "選擇資料夾" };
        folder.Click += (_, _) =>
        {
            var picker = new OpenFolderDialog();
            if (picker.ShowDialog(dialog) == true) target.Text = picker.FolderName;
        };
        browse.Children.Add(file);
        browse.Children.Add(folder);
        panel.Children.Add(browse);
        var args = Field(panel, "命令列參數", previous.Arguments);
        var directory = Field(panel, "工作資料夾", previous.WorkingDirectory);
        var description = Field(panel, "說明", previous.Description);
        var group = Field(panel, "啟動群組", previous.Group, 80);
        var style = Choice(panel, "視窗狀態", ["一般", "隱藏", "最小化", "最大化"], Math.Clamp(previous.WindowStyle, 0, 3));
        var sensitive = new CheckBox
        {
            Content = "以系統管理員身分執行",
            IsChecked = previous.AsAdministrator,
            Margin = new Thickness(0, 8, 0, 0)
        };
        panel.Children.Add(sensitive);
        Actions(dialog, panel, () =>
        {
            if (name.Text.Trim().Length > 0 && (target.Text.Trim().Length > 0 || group.Text.Trim().Length > 0)) return true;
            MessageBox.Show(dialog, "請填寫名稱，並指定啟動目標或群組。", "編輯捷徑", MessageBoxButton.OK, MessageBoxImage.Information);
            return false;
        });
        name.SelectAll();
        dialog.Loaded += (_, _) => name.Focus();
        return dialog.ShowDialog() == true
            ? previous with
            {
                Name = name.Text.Trim(), Target = target.Text.Trim(), Arguments = args.Text,
                WorkingDirectory = directory.Text.Trim(), Description = description.Text.Trim(),
                Group = group.Text.Trim(), WindowStyle = style.SelectedIndex,
                AsAdministrator = sensitive.IsChecked == true
            }
            : null;
    }

    public static Preferences? Settings(Window owner, Preferences previous, Action<Window>? shown = null)
    {
        var (dialog, panel) = Create(owner, "KeyCase 設定", 420);
        var currentHotkey = previous.Hotkey;
        var keys = SettingsSection(panel, "喚出 KeyCase");
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var clear = new Button { Content = "停用", Margin = new Thickness(6, 0, 0, 0) };
        var record = new Button { Content = "錄製熱鍵", Margin = new Thickness(6, 0, 0, 0) };
        var hotkey = new TextBox { Text = HotkeyChord.Display(currentHotkey), IsReadOnly = true, IsTabStop = false };
        AutomationProperties.SetName(hotkey, "喚出 KeyCase 的熱鍵");
        DockPanel.SetDock(clear, Dock.Right);
        DockPanel.SetDock(record, Dock.Right);
        row.Children.Add(clear);
        row.Children.Add(record);
        row.Children.Add(hotkey);
        keys.Children.Add(row);
        record.Click += (_, _) =>
        {
            hotkey.Focus();
            hotkey.Text = "請按下要使用的熱鍵";
        };
        clear.Click += (_, _) => hotkey.Text = currentHotkey = HotkeyChord.Disabled;
        hotkey.LostKeyboardFocus += (_, _) => hotkey.Text = HotkeyChord.Display(currentHotkey);
        hotkey.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            e.Handled = true;
            if (e.IsRepeat || !HotkeyChord.IsMainKey(key)) return;
            currentHotkey = new HotkeyChord(Keyboard.Modifiers, key).ToString();
            hotkey.Text = HotkeyChord.Display(currentHotkey);
            record.Focus();
        };
        var window = SettingsSection(panel, "視窗");
        var minimizeOnClose = SettingsOption(window, "關閉時最小化", previous.MinimizeOnClose,
            "按 × 時縮到系統匣。關閉這項設定後，按 × 會結束程式。");
        var top = SettingsOption(window, "永遠置頂", previous.StayOnTop);
        var hide = SettingsOption(window, "啟動捷徑後最小化", previous.HideAfterLaunch);
        var showFavorites = SettingsOption(window, "顯示 F1–F10 常用列", previous.ShowFavorites);
        var updatesSection = SettingsSection(panel, "更新");
        var updates = SettingsOption(updatesSection, "全自動靜默更新", previous.SilentUpdates,
            "下載並驗證新版後，KeyCase 會立即結束並重新啟動。");
        Actions(dialog, panel, () => true);
        if (shown is not null) dialog.Loaded += (_, _) => shown(dialog);
        return dialog.ShowDialog() == true
            ? new Preferences(top.IsChecked == true, hide.IsChecked == true, currentHotkey, updates.IsChecked == true,
                minimizeOnClose.IsChecked == true, showFavorites.IsChecked == true)
            : null;
    }

    private static StackPanel SettingsSection(Panel panel, string heading)
    {
        var section = new StackPanel();
        section.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeights.SemiBold });
        var border = new Border
        {
            Child = section, Margin = new Thickness(0, 0, 0, 7), Padding = new Thickness(12, 9, 12, 10),
            CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1)
        };
        border.SetResourceReference(Border.BackgroundProperty, "Surface");
        border.SetResourceReference(Border.BorderBrushProperty, "Line");
        panel.Children.Add(border);
        return section;
    }

    private static CheckBox SettingsOption(Panel panel, string name, bool enabled, string? help = null)
    {
        var checkBox = new CheckBox { Content = name, IsChecked = enabled, Margin = new Thickness(0, 7, 0, 0) };
        panel.Children.Add(checkBox);
        if (help is not null)
        {
            var note = new TextBlock { Text = help, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(18, 3, 0, 0) };
            note.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
            panel.Children.Add(note);
        }
        return checkBox;
    }

    public static string? AskName(Window owner, string title, string initial)
    {
        var (dialog, panel) = Create(owner, title, 350);
        var input = Field(panel, "分頁名稱", initial, 30);
        Actions(dialog, panel, () =>
        {
            if (!string.IsNullOrWhiteSpace(input.Text)) return true;
            MessageBox.Show(dialog, "請輸入分頁名稱。", title, MessageBoxButton.OK, MessageBoxImage.Information);
            input.Focus();
            return false;
        });
        dialog.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? input.Text.Trim() : null;
    }

    private static (Window Window, StackPanel Panel) Create(Window owner, string title, double width)
    {
        var panel = new StackPanel { Margin = new Thickness(16, 8, 16, 16) };
        var dialog = new Window
        {
            Title = title,
            Owner = owner,
            Style = (Style)Application.Current.FindResource(typeof(Window)),
            Width = width,
            MaxHeight = SystemParameters.WorkArea.Height * 0.9,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }
        };
        return (dialog, panel);
    }

    private static TextBox Field(Panel panel, string label, string value, int maxLength = 0)
    {
        var box = new TextBox { Text = value, MaxLength = maxLength };
        AddLabeled(panel, label, box);
        return box;
    }

    private static ComboBox Choice(Panel panel, string label, string[] values, int selected)
    {
        var box = new ComboBox { ItemsSource = values, SelectedIndex = selected, MinHeight = 28 };
        AddLabeled(panel, label, box);
        return box;
    }

    private static void AddLabeled(Panel panel, string label, Control control)
    {
        AutomationProperties.SetName(control, label);
        panel.Children.Add(new Label
        {
            Content = label, Target = control, Padding = new Thickness(0, 7, 0, 2),
            Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("Ink")
        });
        panel.Children.Add(control);
    }

    private static void Actions(Window window, Panel panel, Func<bool> validate)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        row.Children.Add(new Button { Content = "取消", IsCancel = true, Margin = new Thickness(0, 0, 6, 0) });
        var save = new Button { Content = "儲存", IsDefault = true };
        save.SetResourceReference(Control.BackgroundProperty, "Tint");
        save.Click += (_, _) => { if (validate()) window.DialogResult = true; };
        row.Children.Add(save);
        panel.Children.Add(row);
    }
}
