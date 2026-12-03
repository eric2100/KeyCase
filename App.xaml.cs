using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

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

        if (e.Args is ["--install-update", var target, var pid, var ticks] &&
            int.TryParse(pid, out var processId) && long.TryParse(ticks, out var startTicks))
        {
            try
            {
                Updates.Install(target, processId, startTicks);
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
                Shutdown(1);
            }
            return;
        }

        instance = new Mutex(initiallyOwned: true, InstanceName(LibraryFile.Location), out var firstInstance);
        if (!firstInstance)
        {
            instance.Dispose();
            instance = null;
            MessageBox.Show("KeyCase 已開啟。請從工作列或用快速鍵切回原視窗。", "KeyCase");
            Shutdown();
            return;
        }
        Updates.Cleanup();
        new MainWindow(e.Args.FirstOrDefault()).Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
