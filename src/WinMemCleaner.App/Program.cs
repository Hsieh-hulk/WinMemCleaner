using WinMemCleaner.App.Logging;

namespace WinMemCleaner.App;

internal static class Program
{
    private const string MutexName = @"Local\WinMemCleaner.SingleInstance";
    private const string ShowEventName = @"Local\WinMemCleaner.ShowMainWindow";

    private static readonly AppLog CrashLog = new();
    private static int _reporting;

    [STAThread]
    private static int Main(string[] args)
    {
        using var mutex = new Mutex(true, MutexName, out var createdNew);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!createdNew)
        {
            // Another instance owns the tray icon and hotkey: ask it to show its window and quit quietly.
            showEvent.Set();
            return 0;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Report("UI 執行緒未處理例外", e.Exception, fatal: false);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Report("未處理例外", e.ExceptionObject as Exception, fatal: e.IsTerminating);

        ApplicationConfiguration.Initialize();
        Application.SetDefaultFont(Views.Theme.Ui(10f));

        var startMinimized = args.Contains(Startup.StartupTask.MinimizedArg, StringComparer.OrdinalIgnoreCase);
        try
        {
            using var host = new AppHost();
            using var context = new TrayApplicationContext(host, startMinimized, showEvent);
            host.Start();
            Application.Run(context);
            return 0;
        }
        catch (Exception ex)
        {
            Report("啟動失敗", ex, fatal: true);
            return 1;
        }
    }

    private static void Report(string title, Exception? ex, bool fatal)
    {
        CrashLog.Write($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [Error] {title}: {ex}");
        if (Interlocked.Exchange(ref _reporting, 1) != 0)
        {
            return;
        }

        try
        {
            MessageBox.Show(
                $"{title}:{ex?.Message}\n\n詳細資訊已寫入:{CrashLog.FilePath}" + (fatal ? "\n程式即將結束。" : string.Empty),
                "WinMemCleaner",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        finally
        {
            Interlocked.Exchange(ref _reporting, 0);
        }
    }
}
