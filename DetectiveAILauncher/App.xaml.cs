using System.IO;
using System.Windows;
using System.Windows.Threading;
using MessageBox = System.Windows.MessageBox;

namespace DetectiveAILauncher;

public partial class App : System.Windows.Application
{
    public App()
    {
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
    }

    private void App_OnStartup(object sender, StartupEventArgs e)
    {
        try
        {
            new MainWindow().Show();
        }
        catch (Exception ex)
        {
            ReportCrash("Startup", ex);
            Shutdown(1);
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        ReportCrash("Dispatcher", e.Exception);
        e.Handled = true;
        Shutdown(1);
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        ReportCrash("Unhandled", (Exception)e.ExceptionObject);
    }

    private static void ReportCrash(string context, Exception ex)
    {
        var msg = $"{context}: {ex.GetType().Name}\n\n{ex.Message}\n\n{ex.StackTrace}";
        var crashDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DetectiveAILauncher");
        try
        {
            Directory.CreateDirectory(crashDir);
            var crashFile = Path.Combine(crashDir, "crash-log.txt");
            File.WriteAllText(crashFile, $"{DateTime.Now:O}\n\n{msg}\n\n---\n{ex}");
        }
        catch { }
        try
        {
            MessageBox.Show(msg + "\n\n(Also saved to %LocalAppData%\\DetectiveAILauncher\\crash-log.txt)", "Detective AI Launcher - Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch { }
    }
}
