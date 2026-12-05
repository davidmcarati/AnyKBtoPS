using System.IO;
using System.Windows;
using InputBridge.App.Infrastructure;
using InputBridge.Profiles;

namespace InputBridge.App;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private EventWaitHandle? _showSignal;
    private AppState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? screenshotDir = null;
        for (var i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i] == "--screenshots")
            {
                screenshotDir = e.Args[i + 1];
            }
        }

        if (screenshotDir is null && !ClaimSingleInstance())
        {
            return;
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

    /// <summary>
    /// Only one interactive instance runs; starting it again brings the running window back.
    /// Screenshot mode (--screenshots) skips this so documentation images can be made at any time.
    /// </summary>
    private bool ClaimSingleInstance()
    {
        _singleInstance = new Mutex(true, "AnyKBtoPS.SingleInstance", out var first);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "AnyKBtoPS.ShowWindow");
        if (!first)
        {
            // Already running (possibly hidden in the tray): bring that window back instead of starting twice.
            _showSignal.Set();
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return false;
        }

        var listener = new Thread(() =>
        {
            while (_showSignal.WaitOne())
            {
                Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.ShowFromTray());
            }
        })
        { IsBackground = true, Name = "AnyKBtoPS.ShowListener" };
        listener.Start();

        return true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _state?.Dispose(); // neutral report, unplug virtual pad, remove hooks
        _showSignal?.Dispose();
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
