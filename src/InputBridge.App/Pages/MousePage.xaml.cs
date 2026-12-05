using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using InputBridge.Analog;
using InputBridge.App.Infrastructure;
using InputBridge.Controllers;
using InputBridge.Profiles;

namespace InputBridge.App.Pages;

public partial class MousePage : UserControl, ILivePage, IProfileAware
{
    private readonly AppState _state;
    private bool _loading = true; // XAML raises ValueChanged while controls are still being created
    private MouseSettings? _settings;
    private long _lastEvents;
    private long _lastX;
    private long _lastY;
    private DateTime _lastSample = DateTime.UtcNow;
    private long? _calibrationStartX;
    private int _measuredDpi;

    public MousePage(AppState state)
    {
        _state = state;
        InitializeComponent();
        TargetBox.ItemsSource = Enum.GetValues<MouseTarget>();
        CurveKindBox.ItemsSource = Enum.GetValues<CurveKind>();
        _loading = false;
        OnProfileSwitched();
    }

    public void OnProfileSwitched()
    {
        ContextBox.ItemsSource = _state.Working.Layers.Select(l => l.Name).ToList();
        ContextBox.SelectedIndex = 0;
    }

    public void OnShown()
    {
        _state.Engine.SetMouseMonitoring(true);
        var index = ContextBox.SelectedIndex;
        ContextBox.ItemsSource = _state.Working.Layers.Select(l => l.Name).ToList();
        ContextBox.SelectedIndex = Math.Clamp(index, 0, _state.Working.Layers.Count - 1);
    }

    public void OnHidden() => _state.Engine.SetMouseMonitoring(false);

    public void Refresh(EngineSnapshot s)
    {
        var now = DateTime.UtcNow;
        var seconds = (now - _lastSample).TotalSeconds;
        if (seconds >= 0.25)
        {
            var events = s.RawMouseEvents - _lastEvents;
            var dx = s.RawCountsX - _lastX;
            var dy = s.RawCountsY - _lastY;
            var countsPerSecond = Math.Sqrt((dx * dx) + (dy * dy)) / seconds;
            var dpi = _settings?.Dpi ?? 800;
            LiveText.Text =
                $"events/s     {events / seconds,8:0}   (≈ polling rate while moving)\n" +
                $"counts/s     {countsPerSecond,8:0}\n" +
                $"hand speed   {countsPerSecond / dpi,8:0.00} in/s\n" +
                $"capture      {(s.CaptureEffective ? "ACTIVE" : "off (stats only)")}\n" +
                $"stick out    R ({s.Output.RightStick.X,5:0.00}, {s.Output.RightStick.Y,5:0.00})  L ({s.Output.LeftStick.X,5:0.00}, {s.Output.LeftStick.Y,5:0.00})";
            _lastEvents = s.RawMouseEvents;
            _lastX = s.RawCountsX;
            _lastY = s.RawCountsY;
            _lastSample = now;
            if (_calibrationStartX is { } start)
            {
                CalibrationText.Text = $"Counted {Math.Abs(s.RawCountsX - start)} counts so far…";
            }
        }

        Curve.LiveInput = s.MouseRequestedMagnitude;
        Curve.Saturated = s.MouseSaturated;
        Curve.Refresh();
    }

    private MappingLayer? SelectedLayer =>
        ContextBox.SelectedIndex >= 0 && ContextBox.SelectedIndex < _state.Working.Layers.Count
            ? _state.Working.Layers[ContextBox.SelectedIndex]
            : null;

    private void OnContextChanged(object sender, SelectionChangedEventArgs e) => LoadLayer();

    private void LoadLayer()
    {
        var layer = SelectedLayer;
        if (layer is null)
        {
            return;
        }

        _settings = layer.Mouse;
        var hasOwn = _settings is not null;
        Editor.IsEnabled = hasOwn;
        OverrideButton.Visibility = hasOwn ? Visibility.Collapsed : Visibility.Visible;
        InheritText.Text = hasOwn ? string.Empty : $"'{layer.Name}' inherits mouse settings from the layer below it.";
        _settings ??= InheritedSettings(layer);
        if (_settings is null)
        {
            return;
        }

        _loading = true;
        var m = _settings;
        TargetBox.SelectedItem = m.Target;
        DpiBox.Text = m.Dpi.ToString("0", CultureInfo.InvariantCulture);
        FullSlider.Value = m.FullDeflectionSpeed;
        SensX.Value = m.SensitivityX;
        SensY.Value = m.SensitivityY;
        MultSlider.Value = m.Multiplier;
        AdzSlider.Value = m.AntiDeadzone;
        MaxSlider.Value = m.MaxDeflection;
        WindowSlider.Value = m.WindowMs;
        SmoothSlider.Value = m.Smoothing;
        JitterSlider.Value = m.JitterSpeed;
        AccelSlider.Value = m.Acceleration;
        InvertX.IsChecked = m.InvertX;
        InvertY.IsChecked = m.InvertY;
        CurveKindBox.SelectedItem = m.Curve.Kind;
        ExponentSlider.Value = m.Curve.Kind == CurveKind.Exponential ? m.Curve.Steepness : m.Curve.Exponent;
        _loading = false;
        UpdateCurveView();
    }

    private MouseSettings? InheritedSettings(MappingLayer layer)
    {
        var index = _state.Working.Layers.IndexOf(layer);
        for (var i = index - 1; i >= 0; i--)
        {
            if (_state.Working.Layers[i].Mouse is { } m)
            {
                return m;
            }
        }

        return null;
    }

    private void OnOverride(object sender, RoutedEventArgs e)
    {
        var layer = SelectedLayer;
        if (layer is null)
        {
            return;
        }

        var inherited = InheritedSettings(layer);
        layer.Mouse = inherited is null ? new MouseSettings() : CloneSettings(inherited);
        LoadLayer();
    }

    private static MouseSettings CloneSettings(MouseSettings m) => new()
    {
        Target = m.Target,
        Dpi = m.Dpi,
        FullDeflectionSpeed = m.FullDeflectionSpeed,
        SensitivityX = m.SensitivityX,
        SensitivityY = m.SensitivityY,
        Multiplier = m.Multiplier,
        InvertX = m.InvertX,
        InvertY = m.InvertY,
        Curve = m.Curve.Clone(),
        AntiDeadzone = m.AntiDeadzone,
        MaxDeflection = m.MaxDeflection,
        WindowMs = m.WindowMs,
        Smoothing = m.Smoothing,
        JitterSpeed = m.JitterSpeed,
        Acceleration = m.Acceleration,
    };

    private void OnEdited(object sender, RoutedEventArgs e)
    {
        if (_loading || _settings is null || SelectedLayer?.Mouse is null)
        {
            return;
        }

        var m = _settings;
        if (TargetBox.SelectedItem is MouseTarget target)
        {
            m.Target = target;
        }

        if (float.TryParse(DpiBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dpi))
        {
            m.Dpi = dpi;
        }

        m.FullDeflectionSpeed = (float)FullSlider.Value;
        m.SensitivityX = (float)SensX.Value;
        m.SensitivityY = (float)SensY.Value;
        m.Multiplier = (float)MultSlider.Value;
        m.AntiDeadzone = (float)AdzSlider.Value;
        m.MaxDeflection = (float)MaxSlider.Value;
        m.WindowMs = (float)WindowSlider.Value;
        m.Smoothing = (float)SmoothSlider.Value;
        m.JitterSpeed = (float)JitterSlider.Value;
        m.Acceleration = (float)AccelSlider.Value;
        m.InvertX = InvertX.IsChecked == true;
        m.InvertY = InvertY.IsChecked == true;
        if (m.Curve.Kind == CurveKind.Exponential)
        {
            m.Curve.Steepness = (float)ExponentSlider.Value;
        }
        else
        {
            m.Curve.Exponent = (float)ExponentSlider.Value;
        }

        UpdateCurveView();
    }

    private void OnSlider(object sender, RoutedPropertyChangedEventArgs<double> e) => OnEdited(sender, e);

    private void OnCurveKind(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _settings is null || SelectedLayer?.Mouse is null || CurveKindBox.SelectedItem is not CurveKind kind)
        {
            return;
        }

        _settings.Curve.Kind = kind;
        if (kind == CurveKind.Piecewise && _settings.Curve.Points.Count < 2)
        {
            _settings.Curve.Points = [new(0.15f, 0.08f), new(0.4f, 0.3f), new(0.7f, 0.65f), new(1f, 1f)];
        }

        _loading = true;
        ExponentSlider.Value = kind == CurveKind.Exponential ? _settings.Curve.Steepness : _settings.Curve.Exponent;
        _loading = false;
        UpdateCurveView();
    }

    private void OnCurveDragged(object? sender, EventArgs e) => UpdateCurveView();

    private void UpdateCurveView()
    {
        if (_settings is null)
        {
            return;
        }

        var kind = _settings.Curve.Kind;
        ExponentRow.Visibility = kind is CurveKind.Power or CurveKind.Exponential ? Visibility.Visible : Visibility.Collapsed;
        ExponentLabel.Text = kind == CurveKind.Exponential ? "Steepness" : "Exponent";
        CurveHint.Text = kind switch
        {
            CurveKind.Piecewise => "Custom curve: drag the white points. The curve always stays monotonic.",
            CurveKind.Power => "Exponent > 1: finer aim at low speed, faster turns at high speed.",
            CurveKind.Exponential => "Exponential: strong low-speed precision.",
            _ => "Linear: stick deflection proportional to hand speed.",
        };
        Curve.Spec = _settings.Curve;
        Curve.AntiDeadzone = _settings.AntiDeadzone;
        Curve.MaxDeflection = _settings.MaxDeflection;
        Curve.Refresh();
    }

    private void OnCalibrate(object sender, RoutedEventArgs e)
    {
        var snapshot = _state.Engine.Snapshot();
        if (_calibrationStartX is null)
        {
            _calibrationStartX = snapshot.RawCountsX;
            CalibrateButton.Content = "Stop";
            ApplyDpiButton.IsEnabled = false;
            CalibrationText.Text = "Move the mouse to the right now…";
            return;
        }

        var counts = Math.Abs(snapshot.RawCountsX - _calibrationStartX.Value);
        _calibrationStartX = null;
        CalibrateButton.Content = "Start";
        if (!double.TryParse(InchesBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var inches) || inches <= 0)
        {
            CalibrationText.Text = "Enter the distance in inches.";
            return;
        }

        _measuredDpi = (int)Math.Round(counts / inches);
        CalibrationText.Text = $"{counts} counts over {inches} in → {_measuredDpi} DPI";
        ApplyDpiButton.IsEnabled = _measuredDpi is >= 50 and <= 50000;
    }

    private void OnApplyDpi(object sender, RoutedEventArgs e)
    {
        foreach (var layer in _state.Working.Layers)
        {
            if (layer.Mouse is { } m)
            {
                m.Dpi = _measuredDpi;
            }
        }

        LoadLayer();
        CalibrationText.Text = $"Applied {_measuredDpi} DPI to every context.";
    }
}
