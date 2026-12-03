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

    public static Preferences? Settings(Window owner, Preferences previous)
    {
        var (dialog, panel) = Create(owner, "設定", 410);
        var currentHotkey = previous.Hotkey;
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var clear = new Button { Content = "停用", Margin = new Thickness(6, 0, 0, 0) };
        var record = new Button { Content = "錄製熱鍵", Margin = new Thickness(6, 0, 0, 0) };
        var hotkey = new TextBox { Text = HotkeyChord.Display(currentHotkey), IsReadOnly = true, IsTabStop = false };
        AutomationProperties.SetName(hotkey, "喚出 KeyCase 的熱鍵");
        DockPanel.SetDock(clear, Dock.Right);
        DockPanel.SetDock(record, Dock.Right);
        row.Children.Add(clear);
        row.Children.Add(record);
        row.Children.Add(hotkey);
        panel.Children.Add(row);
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
        var top = new CheckBox { Content = "永遠置頂", IsChecked = previous.StayOnTop, Margin = new Thickness(0, 8, 0, 0) };
        var hide = new CheckBox { Content = "啟動捷徑後最小化", IsChecked = previous.HideAfterLaunch, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(top);
        panel.Children.Add(hide);
        var updates = new CheckBox
        {
            Content = "全自動靜默更新", IsChecked = previous.SilentUpdates,
            Margin = new Thickness(0, 8, 0, 0)
        };
        panel.Children.Add(updates);
        var updateHelp = new TextBlock
        {
            Text = "背景檢查與下載。KeyCase 閒置時自行更新並重新開啟。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(18, 3, 0, 0)
        };
        updateHelp.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        panel.Children.Add(updateHelp);
        Actions(dialog, panel, () => true);
        return dialog.ShowDialog() == true
            ? new Preferences(top.IsChecked == true, hide.IsChecked == true, currentHotkey, updates.IsChecked == true)
            : null;
    }

    public static string? AskName(Window owner, string title, string initial)
    {
        var (dialog, panel) = Create(owner, title, 350);
        var input = Field(panel, "分頁名稱", initial, 30);
        Actions(dialog, panel, () => input.Text.Trim().Length > 0);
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
