using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // MainWindow captures the current SynchronizationContext for AudioPlayerService callbacks.
            SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
            InstallGlobalExceptionHandlers();
            AppPaths.EnsureDirectories();
            DiagnosticLogger.Info("App", $"Startup | macOS | .NET {Environment.Version} | data={AppPaths.DataDirectory}");

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var window = new MainWindow();
            desktop.MainWindow = window;
            desktop.ShutdownRequested += (_, _) =>
            {
                if (window is MainWindow mw) mw.QuitApplication(fromSystem: true);
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void InstallGlobalExceptionHandlers()
    {
        // Recover from non-fatal UI exceptions instead of aborting the process (and losing playback).
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            DiagnosticLogger.Error("Crash", "DispatcherUnhandledException", args.Exception);
            LogCrash("DispatcherUnhandledException", args.Exception);
            args.Handled = true;
            try
            {
                if (Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow mw })
                    mw.NotifyUnhandledUiError();
            }
            catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            DiagnosticLogger.Error("Crash", "UnhandledException", args.ExceptionObject as Exception);
            LogCrash("UnhandledException", args.ExceptionObject as Exception);
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            DiagnosticLogger.Error("Crash", "UnobservedTaskException", args.Exception);
            args.SetObserved();
        };
    }

    private static void LogCrash(string source, Exception? ex)
    {
        try
        {
            AppPaths.EnsureDirectories();
            string path = AppPaths.DataFile("crash.log");
            if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path);
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {source}\n{ex}\n{new string('-', 60)}\n");
        }
        catch { }
    }
}
