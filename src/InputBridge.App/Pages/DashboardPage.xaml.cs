using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using InputBridge.App.Infrastructure;
using InputBridge.Coexistence;
using InputBridge.Controllers;
using InputBridge.Profiles;

namespace InputBridge.App.Pages;

public partial class DashboardPage : UserControl, ILivePage, IProfileAware
{
    private readonly AppState _state;
    private bool _loading;
    private long _lastTicks;
    private DateTime _lastTime = DateTime.UtcNow;
    private double _rate;

    public DashboardPage(AppState state, MainWindow window)
    {
        _state = state;
        InitializeComponent();
        ProfileBox.ItemsSource = state.Profiles;
        OnProfileSwitched();
    }

    public void OnProfileSwitched()
    {
        _loading = true;
        ProfileBox.SelectedItem = _state.Working;
        LayerBox.ItemsSource = new[] { "Base only" }.Concat(_state.Working.Layers.Skip(1).Where(l => !l.IsFineControl).Select(l => l.Name)).ToList();
        LayerBox.SelectedIndex = 0;
        var h = _state.Working.Hotkeys;
        HelpText.Text =
            $"1. Open Chiaki-ng and connect to your PlayStation.\n" +
            $"2. Press {h.ToggleCapture} (or Start capture). Capture works while the Chiaki window has focus.\n" +
            $"3. Play with keyboard & mouse. Pick up the DualSense any time; it takes over by itself.\n" +
            $"4. {h.NextLayer}: next layer · {h.FineControl}: fine trigger control · {h.EmergencyRelease}: release everything.\n" +
            "Tip: in Chiaki-ng settings you may turn off its own keyboard and mouse-touch controls; while capturing, AnyKBtoPS also hides mapped keys from Chiaki.";
        _loading = false;
    }

    public void OnShown()
    {
    }

    public void OnHidden()
    {
    }

    public void Refresh(EngineSnapshot s)
    {
        Pad.State = s.Output;

        VirtualText.Text = s.VirtualConnected ? $"{s.ControllerType} connected" : s.Backend.IsAvailable ? "Disconnected" : "Driver missing";
        VirtualText.Foreground = (Brush)FindResource(s.VirtualConnected ? "Good" : "Bad");
        DriverText.Text = s.Backend.IsAvailable
            ? $"ViGEmBus driver {s.Backend.DriverVersion ?? "?"}"
            : $"{s.Backend.Message}";

        var pads = s.PhysicalPads.Where(p => p.Receiving).ToList();
        if (pads.Count == 0 && s.PhysicalPads.Count > 0)
        {
            PhysicalText.Text = "Paired, no data";
            PhysicalText.Foreground = (Brush)FindResource("Muted");
            PhysicalDetail.Text = "Windows knows the DualSense but it sends nothing. Is it switched off? Press the PS button.";
        }
        else if (pads.Count == 0)
        {
            PhysicalText.Text = "Not detected";
            PhysicalText.Foreground = (Brush)FindResource("Muted");
            PhysicalDetail.Text = "Connect a DualSense by USB or Bluetooth. It is only observed, never captured.";
        }
        else
        {
            var pad = pads[0];
            PhysicalText.Text = pad.Active ? $"{pad.Model} in use" : $"{pad.Model} connected";
            PhysicalText.Foreground = (Brush)FindResource(pad.Active ? "Warn" : "Good");
            PhysicalDetail.Text = $"via {(pad.Origin == ControllerOrigin.Bluetooth ? "Bluetooth" : "USB")}" +
                (s.PhysicalPriority ? " · has priority (virtual released)" : string.Empty) +
                (pads.Count > 1 ? $" · {pads.Count} pads" : string.Empty);
        }

        ProfileText.Text = s.ProfileName;
        LayerText.Text = string.Join(" + ", s.ActiveLayers) + (s.FineControl ? "  (fine control ON)" : string.Empty);
        FineButton.IsChecked = s.FineControl;
        VirtualButton.IsChecked = s.VirtualConnected;

        var now = DateTime.UtcNow;
        var seconds = (now - _lastTime).TotalSeconds;
        if (seconds >= 0.5)
        {
            _rate = (s.Ticks - _lastTicks) / seconds;
            _lastTicks = s.Ticks;
            _lastTime = now;
        }

        RateText.Text = $"{_rate:0} Hz loop";
        LatencyText.Text = $"Target {s.TargetRateHz} Hz · processing P95 {s.ProcessingP95Micros:0} µs · input→report P95 {s.InputToReportP95Micros / 1000:0.0} ms";
    }

    private void OnProfileChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ProfileBox.SelectedItem is Profile p && !ReferenceEquals(p, _state.Working))
        {
            _state.SwitchProfile(p);
        }
    }

    private void OnLayerChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || LayerBox.SelectedIndex < 0)
        {
            return;
        }

        if (LayerBox.SelectedIndex == 0)
        {
            _state.Engine.SelectLayer(0);
            return;
        }

        var name = (string)LayerBox.SelectedItem;
        var index = _state.Working.Layers.FindIndex(l => l.Name == name);
        _state.Engine.SelectLayer(index);
    }

    private void OnFine(object sender, RoutedEventArgs e) => _state.Engine.ToggleFineControl();

    private void OnVirtual(object sender, RoutedEventArgs e) => _state.Engine.SetVirtualConnected(VirtualButton.IsChecked == true);
}
