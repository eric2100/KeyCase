using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;

namespace KeyCase;

public partial class App : Application
{
    private Mutex? instance;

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

        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(LibraryFile.Location.ToUpperInvariant())));
        instance = new Mutex(initiallyOwned: true, @"Local\KeyCase-" + key, out var firstInstance);
        if (!firstInstance)
        {
            instance.Dispose();
            instance = null;
            MessageBox.Show("KeyCase 已開啟。請從工作列或用快速鍵切回原視窗。", "KeyCase");
            Shutdown();
            return;
        }
        new MainWindow(e.Args.FirstOrDefault()).Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        instance?.ReleaseMutex();
        instance?.Dispose();
        base.OnExit(e);
    }
}
