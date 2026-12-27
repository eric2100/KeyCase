using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media.Imaging;

namespace KeyCase;

internal static class Product
{
    public const string Name = "KeyCase";
    public const string Repository = "https://github.com/eric2100/KeyCase";
    public const string Releases = "https://github.com/eric2100/KeyCase-Updates/releases";
    public static Version Version { get; } = new(Assembly.GetExecutingAssembly().GetName().Version!.ToString(3));

    public static BitmapImage Icon() => new(new Uri("pack://application:,,,/Assets/KeyCase.ico"));

    public static Window About(Window owner, Func<Window, Task> check, Action<string>? open = null)
    {
        open ??= url => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        var panel = new StackPanel { Margin = new Thickness(20) };
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var mark = new Image { Source = Icon(), Width = 54, Height = 54, Margin = new Thickness(0, 0, 13, 0) };
        DockPanel.SetDock(mark, Dock.Left);
        title.Children.Add(mark);
        var identity = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        identity.Children.Add(new TextBlock { Text = Name, FontSize = 24, FontWeight = FontWeights.Bold });
        identity.Children.Add(new TextBlock { Text = $"版本 {Version}" });
        title.Children.Add(identity);
        panel.Children.Add(title);
        panel.Children.Add(new TextBlock(Link("GitHub 專案", Repository, open)) { Margin = new Thickness(0, 0, 0, 5) });
        panel.Children.Add(new TextBlock(Link("GitHub 發行記錄", Releases, open)) { Margin = new Thickness(0, 0, 0, 14) });
        var checkButton = new Button { Content = "檢查線上更新", HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(checkButton);
        var dialog = new Window
        {
            Owner = owner, Title = "關於 KeyCase", Icon = Icon(),
            Style = (Style)Application.Current.FindResource(typeof(Window)),
            Content = panel, Width = 360, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        checkButton.Click += async (_, _) =>
        {
            checkButton.IsEnabled = false;
            try { await check(dialog); }
            finally { checkButton.IsEnabled = true; }
        };
        return dialog;
    }

    private static Hyperlink Link(string text, string url, Action<string> open)
    {
        var link = new Hyperlink(new Run(text)) { NavigateUri = new Uri(url) };
        link.RequestNavigate += (_, args) =>
        {
            args.Handled = true;
            try { open(url); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException
                or System.IO.IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(Window.GetWindow(link), $"無法開啟瀏覽器。請複製下方網址，在瀏覽器中開啟。\n\n{url}",
                    Name, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };
        return link;
    }
}
