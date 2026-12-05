using System.IO;
using System.Windows;
using InputBridge.App.Infrastructure;
using InputBridge.Profiles;

namespace InputBridge.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, "AnyKBtoPS.SingleInstance", out var first);
        if (!first)
        {
            MessageBox.Show("AnyKBtoPS is already running (see the system tray).", "AnyKBtoPS", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        string? screenshotDir = null;
        for (var i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i] == "--screenshots")
            {
                screenshotDir = e.Args[i + 1];
            }
        }

        try
        {
            _state = new AppState(ProfileStore.DefaultRoot(AppContext.BaseDirectory));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"AnyKBtoPS could not start:\n\n{ex.Message}", "AnyKBtoPS", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var window = new MainWindow(_state, screenshotDir);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _state?.Dispose(); // neutral report, unplug virtual pad, remove hooks
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }

        base.OnExit(e);
    }

    internal static string Version =>
        typeof(App).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    internal static string DataFolderLabel(AppState state) => Path.GetFullPath(state.Store.RootDirectory);
}
