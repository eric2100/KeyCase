using System.Drawing;
using System.Windows.Forms;

namespace KeyCase;

internal sealed class TrayIcon : IDisposable
{
    private readonly ContextMenuStrip menu = new();
    private readonly NotifyIcon notification;
    private readonly Icon icon;

    public TrayIcon(Action show, Action toggle, Action install, Action exit,
        Func<bool> launcherVisible, Func<bool> updateReady)
    {
        var resource = System.Windows.Application.GetResourceStream(
            new Uri("pack://application:,,,/Assets/KeyCase.ico"));
        using (var stream = resource.Stream)
        using (var source = new Icon(stream))
            icon = (Icon)source.Clone();

        var visibility = new ToolStripMenuItem("顯示 KeyCase");
        visibility.Click += (_, _) => toggle();
        var update = new ToolStripMenuItem("安裝已下載的更新") { Visible = false };
        update.Click += (_, _) => install();
        var quit = new ToolStripMenuItem("結束 KeyCase");
        quit.Click += (_, _) => exit();
        menu.Items.AddRange([visibility, update, new ToolStripSeparator(), quit]);
        menu.Opening += (_, _) =>
        {
            visibility.Text = launcherVisible() ? "隱藏 KeyCase" : "顯示 KeyCase";
            update.Visible = updateReady();
        };

        notification = new NotifyIcon { Icon = icon, Text = "KeyCase", ContextMenuStrip = menu, Visible = true };
        notification.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) show(); };
    }

    internal bool IsVisible => notification.Visible;

    public void Dispose()
    {
        notification.Dispose();
        menu.Dispose();
        icon.Dispose();
    }
}
