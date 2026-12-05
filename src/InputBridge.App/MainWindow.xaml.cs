using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using InputBridge.App.Infrastructure;
using InputBridge.App.Pages;
using InputBridge.Controllers;
using InputBridge.Profiles;
using CaptureMode = InputBridge.Profiles.CaptureMode;

namespace InputBridge.App;

/// <summary>A page that shows live engine data.</summary>
public interface ILivePage
{
    void Refresh(EngineSnapshot snapshot);

    void OnShown();

    void OnHidden();
}

public partial class MainWindow : Window
{
    private readonly AppState _state;
    private readonly List<FrameworkElement> _pages;
    private readonly DispatcherTimer _refresh;
    private readonly DispatcherTimer _sync;
    private readonly TrayIcon _tray;
    private readonly string? _screenshotDir;
    private ILivePage? _current;
    private Action<string>? _pendingBind;
    private bool _exiting;
    private bool _trayHintShown;

    public MainWindow(AppState state, string? screenshotDir)
    {
        ArgumentNullException.ThrowIfNull(state);
        _state = state;
        _screenshotDir = screenshotDir;
        InitializeComponent();
        VersionText.Text = $"v{App.Version} · keyboard & mouse → controller";

        _pages =
        [
            new DashboardPage(state, this),
            new ControllerPage(state, this),
            new MousePage(state),
            new TriggersPage(state, this),
            new ProfilesPage(state, this),
            new DiagnosticsPage(state),
        ];

        _tray = new TrayIcon(ShowFromTray, () => state.Engine.ToggleCapture(), () => state.Engine.EmergencyRelease(), ExitApp);

        _refresh = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / Math.Clamp(state.Settings.UiRefreshHz, 5, 60)) };
        _refresh.Tick += (_, _) => RefreshLive();
        _refresh.Start();

        _sync = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _sync.Tick += (_, _) => state.Sync();
        _sync.Start();

        state.ValidationChanged += (_, _) => UpdateBanner();
        state.ProfileSwitched += (_, _) => _pages.OfType<IProfileAware>().ToList().ForEach(p => p.OnProfileSwitched());

        Nav.SelectedIndex = 0;
        Loaded += OnLoaded;
    }

    /// <summary>Asks for the next key / mouse button / wheel notch and passes its name to <paramref name="onKey"/>.</summary>
    public void BeginBind(string prompt, Action<string> onKey)
    {
        _pendingBind = onKey;
        ShowBanner($"{prompt} — press a key, mouse button or turn the wheel in this window. Esc cancels.", "#3D7BFD");
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_pendingBind is not null)
        {
            e.Handled = true;
            var name = KeyCapture.FromKey(e);
            if (e.Key == Key.Escape || name is null)
            {
                EndBind(null);
            }
            else
            {
                EndBind(name);
            }

            return;
        }

        base.OnPreviewKeyDown(e);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_pendingBind is not null && e.ChangedButton != MouseButton.Left)
        {
            e.Handled = true;
            EndBind(KeyCapture.FromMouse(e.ChangedButton));
            return;
        }

        if (_pendingBind is not null && e.ChangedButton == MouseButton.Left && e.OriginalSource is not Button)
        {
            e.Handled = true;
            EndBind("MouseLeft");
            return;
        }

        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_pendingBind is not null)
        {
            e.Handled = true;
            EndBind(e.Delta > 0 ? "WheelUp" : "WheelDown");
            return;
        }

        base.OnPreviewMouseWheel(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (!_exiting && _state.Settings.CloseBehavior == CloseBehavior.MinimizeToTray && _screenshotDir is null)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _refresh.Stop();
        _sync.Stop();
        _state.Sync();
        _tray.Dispose();
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized && _state.Settings.MinimizeToTray && _screenshotDir is null)
        {
            HideToTray();
        }
    }

    /// <summary>Hides the window and tells the user where it went (once per session).</summary>
    private void HideToTray()
    {
        Hide();
        if (!_trayHintShown)
        {
            _trayHintShown = true;
            _tray.ShowHint(
                "AnyKBtoPS is still running",
                $"It is in the system tray. Double-click the icon or start AnyKBtoPS again to open it. Capture hotkey: {_state.Working.Hotkeys.ToggleCapture}.");
        }
    }

    private void EndBind(string? key)
    {
        var callback = _pendingBind;
        _pendingBind = null;
        UpdateBanner();
        if (key is not null)
        {
            callback?.Invoke(key);
        }
    }

    private void OnNavigate(object sender, SelectionChangedEventArgs e)
    {
        _current?.OnHidden();
        var page = _pages[Math.Max(Nav.SelectedIndex, 0)];
        PageHost.Content = page;
        _current = page as ILivePage;
        _current?.OnShown();
    }

    private void RefreshLive()
    {
        if (!IsVisible)
        {
            return;
        }

        var snapshot = _state.Engine.Snapshot();
        var armed = snapshot.CaptureArmed;
        var effective = snapshot.CaptureEffective;
        string text;
        Brush brush;
        if (!armed)
        {
            text = "Capture off";
            brush = (Brush)FindResource("Muted");
        }
        else if (effective)
        {
            text = "Capturing keyboard & mouse";
            brush = (Brush)FindResource("Good");
        }
        else
        {
            text = snapshot.CaptureMode == CaptureMode.TargetWindow ? "Armed — waiting for Chiaki window focus" : "Armed";
            brush = (Brush)FindResource("Warn");
        }

        CaptureText.Text = text;
        CaptureDot.Fill = brush;
        CapturePill.Background = new SolidColorBrush(Color.FromArgb(0x30, ((SolidColorBrush)brush).Color.R, ((SolidColorBrush)brush).Color.G, ((SolidColorBrush)brush).Color.B));
        CaptureButton.Content = armed ? $"Stop capture  ({_state.Working.Hotkeys.ToggleCapture})" : $"Start capture  ({_state.Working.Hotkeys.ToggleCapture})";
        EmergencyButton.Content = $"Emergency release  ({_state.Working.Hotkeys.EmergencyRelease})";
        SourceText.Text = snapshot.Source switch
        {
            InputSource.KeyboardMouse => "Active input: keyboard & mouse",
            InputSource.PhysicalController => "Active input: DualSense (physical)",
            InputSource.Idle => "Active input: idle",
            _ => "Active input: disabled",
        };
        _tray.SetTooltip($"AnyKBtoPS — {text}");
        _current?.Refresh(snapshot);
    }

    private void UpdateBanner()
    {
        if (_pendingBind is not null)
        {
            return;
        }

        if (_state.Errors.Count > 0)
        {
            ShowBanner("Profile not applied: " + string.Join("  •  ", _state.Errors.Take(4)), "#B3261E");
        }
        else
        {
            Banner.Visibility = Visibility.Collapsed;
        }
    }

    private void ShowBanner(string text, string color)
    {
        BannerText.Text = text;
        Banner.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        Banner.Visibility = Visibility.Visible;
    }

    private void OnToggleCapture(object sender, RoutedEventArgs e) => _state.Engine.ToggleCapture();

    private void OnEmergency(object sender, RoutedEventArgs e) => _state.Engine.EmergencyRelease();

    internal void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_screenshotDir is null)
        {
            return;
        }

        Directory.CreateDirectory(_screenshotDir);
        string[] names = ["1-dashboard", "2-controller", "3-mouse", "4-triggers", "5-layers-profiles", "6-diagnostics"];
        for (var i = 0; i < _pages.Count; i++)
        {
            Nav.SelectedIndex = i;
            await Task.Delay(1200);
            RefreshLive();
            UpdateLayout();
            await Task.Delay(300);
            SaveScreenshot(Path.Combine(_screenshotDir, names[i] + ".png"));
        }

        ExitApp();
    }

    private void SaveScreenshot(string path)
    {
        var root = (FrameworkElement)Content;
        var dpi = VisualTreeHelper.GetDpi(this);
        var bitmap = new RenderTargetBitmap(
            (int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)FindResource("Bg"), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }

        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}

/// <summary>Pages that must reload when another profile is selected.</summary>
public interface IProfileAware
{
    void OnProfileSwitched();
}
