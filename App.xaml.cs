using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace KeyCase;

public partial class App : Application
{
    private Mutex? instance;

    internal static string InstanceName(string path) =>
        @"Local\KeyCase-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())));

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (SystemParameters.HighContrast)
        {
            Resources["Canvas"] = SystemColors.WindowBrush;
            Resources["Surface"] = SystemColors.WindowBrush;
            Resources["Ink"] = SystemColors.WindowTextBrush;
            Resources["Muted"] = SystemColors.WindowTextBrush;
            Resources["Line"] = SystemColors.WindowTextBrush;
            Resources["Accent"] = SystemColors.HighlightBrush;
            Resources["Tint"] = SystemColors.WindowBrush;
            Resources["KeyFill"] = SystemColors.WindowBrush;
            Resources["Toolbar"] = SystemColors.WindowBrush;
            Resources["ToolbarButton"] = SystemColors.WindowBrush;
            Resources["ToolbarLine"] = SystemColors.WindowTextBrush;
            Resources["ToolbarInk"] = SystemColors.WindowTextBrush;
        }

        if (e.Args.Length is 2 or 3 && e.Args[0] == "--verify")
        {
            var path = e.Args[1];
            try
            {
                Verification.Run(path, e.Args.Length == 3 ? e.Args[2] : null);
                Shutdown(0);
            }
            catch (Exception error)
            {
                File.WriteAllText(path + ".error", error.ToString());
                Shutdown(1);
            }
            return;
        }

        if (e.Args.Length is 4 or 5 && e.Args[0] == "--install-update" &&
            int.TryParse(e.Args[2], out var processId) && long.TryParse(e.Args[3], out var startTicks))
        {
            var target = e.Args[1];
            var restart = e.Args.Length == 5 && e.Args[4] is "normal" or "minimized" or "hidden";
            try
            {
                Updates.Install(target, processId, startTicks);
                if (restart) Updates.Reopen(target, e.Args[4]);
                Shutdown(0);
            }
            catch (Exception error)
            {
                var notice = Path.Combine(Path.GetDirectoryName(LibraryFile.LocationFor(target))!, "update-error.txt");
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(notice)!);
                    File.WriteAllText(notice, error.Message);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                if (restart)
                {
                    try { Updates.Reopen(target, e.Args[4]); }
                    catch (Exception reopenError) when (reopenError is IOException or InvalidDataException or UnauthorizedAccessException
                        or System.ComponentModel.Win32Exception or InvalidOperationException) { }
                }
                Shutdown(1);
            }
            return;
        }

        var resume = e.Args is ["--resume-after-update", "normal" or "minimized" or "hidden"];
        instance = new Mutex(initiallyOwned: true, InstanceName(LibraryFile.Location), out var firstInstance);
        if (!firstInstance)
        {
            instance.Dispose();
            instance = null;
            if (!resume) MessageBox.Show("KeyCase 已開啟。請從系統匣或用熱鍵喚出視窗。", "KeyCase");
            Shutdown();
            return;
        }
        Updates.Cleanup();
        var window = new MainWindow(resume ? null : e.Args.FirstOrDefault());
        SessionEnding += (_, _) => window.AllowSessionExit();
        var startInTray = resume ? e.Args[1] != "normal" : e.Args.Length == 0;
        if (startInTray)
        {
            _ = new WindowInteropHelper(window).EnsureHandle();
            if (window.HasTrayIcon) return;
        }

        if (resume) window.ShowActivated = false;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
