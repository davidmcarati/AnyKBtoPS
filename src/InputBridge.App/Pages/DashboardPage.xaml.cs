using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InputBridge.App.Infrastructure;
using InputBridge.Coexistence;
using InputBridge.Controllers;
using InputBridge.Profiles;

namespace InputBridge.App.Pages;

/// <summary>
/// Main "play" page: pick a game, see and switch modes (1–5), see which key presses which button,
/// re-bind by double-click, and tune the mouse for the current game.
/// </summary>
public partial class DashboardPage : UserControl, ILivePage, IProfileAware
{
    private readonly AppState _state;
    private readonly MainWindow _window;
    private readonly List<(Border Chip, Func<EngineSnapshot, bool> IsActive)> _modeChips = [];
    private bool _loading = true; // XAML raises ValueChanged while controls are still being created
    private int _viewedLayer = -1;
    private int _labelsHash;
    private long _lastTicks;
    private DateTime _lastTime = DateTime.UtcNow;
    private double _rate;

    public DashboardPage(AppState state, MainWindow window)
    {
        _state = state;
        _window = window;
        InitializeComponent();
        _state.Profiles.CollectionChanged += (_, _) => BuildGameTiles();
        _loading = false;
        OnProfileSwitched();
    }

    private Profile P => _state.Working;

    public void OnProfileSwitched()
    {
        BuildGameTiles();
        BuildModeBar();
        LoadSensitivity();
        _viewedLayer = -1;
        var h = P.Hotkeys;
        StatusLine.Text = $"{h.ToggleCapture}: start/stop capture  ·  {h.EmergencyRelease}: release everything" +
            (_state.UpgradedProfiles.Count > 0 ? $"  ·  updated defaults: {string.Join(", ", _state.UpgradedProfiles)} (old copy kept as .bak)" : string.Empty);
    }

    public void OnShown()
    {
        BuildModeBar();
        LoadSensitivity();
        _viewedLayer = -1;
    }

    public void OnHidden()
    {
    }

    public void Refresh(EngineSnapshot snapshot)
    {
        var s = snapshot;
        Pad.State = s.Output;

        foreach (var (chip, isActive) in _modeChips)
        {
            SetChipActive(chip, isActive(s));
        }

        var viewed = Math.Clamp(s.SelectedLayer, 0, Math.Max(P.Layers.Count - 1, 0));
        var hash = HashCode.Combine(viewed, ProfileJson.Serialize(P).GetHashCode(StringComparison.Ordinal));
        if (viewed != _viewedLayer || hash != _labelsHash)
        {
            _viewedLayer = viewed;
            _labelsHash = hash;
            Pad.KeyLabels = KeyLabelBuilder.Build(P, viewed);
            Pad.ComboLabels = KeyLabelBuilder.Combos(P, viewed);
            var layer = P.Layers[viewed];
            ControllerTitle.Text = $"KEYS IN MODE: {layer.Name.ToUpperInvariant()}" + (layer.SelectKey is { } k ? $"  (key {k})" : string.Empty);
        }

        SaturationBadge.Visibility = s.MouseSaturated ? Visibility.Visible : Visibility.Hidden;
        UpdateFinePanel(s);
        UpdateDevices(s);
    }

    // ───────────────────────── games ─────────────────────────

    private void BuildGameTiles()
    {
        var tiles = new List<UIElement>();
        string[] builtInOrder = [DefaultProfiles.GtaSixId, DefaultProfiles.GtaFiveId, DefaultProfiles.GenericId];
        var ordered = _state.Profiles
            .OrderBy(p => Array.IndexOf(builtInOrder, p.Id) is var i && i >= 0 ? i : 99)
            .ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var profile in ordered)
        {
            tiles.Add(GameTile(profile, ReferenceEquals(profile, P)));
        }

        GameTiles.ItemsSource = tiles;
    }

    private Border GameTile(Profile profile, bool selected)
    {
        var (from, to, subtitle) = profile.Id switch
        {
            DefaultProfiles.GtaSixId => ("#FF3D7F", "#FF9F45", "Vice City · PS5"),
            DefaultProfiles.GtaFiveId => ("#1F8A44", "#0B3A1F", "Los Santos · PS4/PS5"),
            DefaultProfiles.GenericId => ("#3D7BFD", "#6B3DFD", "any third-person game"),
            _ => ("#3A3F4B", "#22262E", "custom profile"),
        };

        var background = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(from), (Color)ColorConverter.ConvertFromString(to), 35);
        var grid = new Grid();
        if (profile.Id == DefaultProfiles.GtaSixId)
        {
            // A setting sun, for a bit of character (no game artwork in a public repository).
            grid.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 90,
                Height = 90,
                Fill = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xE0, 0x80)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -20, -45),
            });
        }

        var text = new StackPanel { Margin = new Thickness(14, 10, 14, 10), VerticalAlignment = VerticalAlignment.Bottom };
        text.Children.Add(new TextBlock { Text = profile.Name, FontSize = 22, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(0xDD, 0xFF, 0xFF, 0xFF)) });
        grid.Children.Add(text);

        var tile = new Border
        {
            Width = 210,
            Height = 104,
            Margin = new Thickness(0, 0, 12, 0),
            CornerRadius = new CornerRadius(12),
            Background = background,
            BorderBrush = selected ? Brushes.White : Brushes.Transparent,
            BorderThickness = new Thickness(selected ? 3 : 0),
            Opacity = selected ? 1 : 0.75,
            Cursor = Cursors.Hand,
            ClipToBounds = true,
            Child = grid,
            ToolTip = selected ? "Current game" : $"Switch to {profile.Name}",
        };
        tile.MouseLeftButtonUp += (_, _) =>
        {
            if (!ReferenceEquals(profile, P))
            {
                _state.SwitchProfile(profile);
            }
        };
        return tile;
    }

    // ───────────────────────── modes ─────────────────────────

    private void BuildModeBar()
    {
        ModeBar.Children.Clear();
        _modeChips.Clear();

        // Order: numbered modes (1, 2, 3…), then hold layers, toggles, and fine control last.
        int Rank(int li)
        {
            var l = P.Layers[li];
            return l.IsFineControl ? 3 : !string.IsNullOrEmpty(l.HoldKey) ? 1 : !string.IsNullOrEmpty(l.ToggleKey) && string.IsNullOrEmpty(l.SelectKey) ? 2 : 0;
        }

        var order = Enumerable.Range(0, P.Layers.Count)
            .OrderBy(Rank)
            .ThenBy(li => P.Layers[li].SelectKey ?? "~", StringComparer.Ordinal)
            .ToList();
        foreach (var li in order)
        {
            var index = li;
            var layer = P.Layers[li];
            if (layer.IsFineControl)
            {
                AddChip(P.Hotkeys.FineControl, "Fine trigger", s => s.FineControl,
                    click: () => _state.Engine.ToggleFineControl(),
                    rebind: key => P.Hotkeys.FineControl = key, hotkey: true);
            }
            else if (!string.IsNullOrEmpty(layer.HoldKey))
            {
                AddChip("hold " + KeyLabelBuilder.Abbreviate(layer.HoldKey), layer.Name, s => (s.ActiveLayerMask & (1u << index)) != 0,
                    click: null, rebind: key => layer.HoldKey = key, hotkey: false);
            }
            else if (li == 0 || !string.IsNullOrEmpty(layer.SelectKey) || string.IsNullOrEmpty(layer.ToggleKey))
            {
                AddChip(layer.SelectKey ?? "–", layer.Name, s => s.SelectedLayer == index,
                    click: () => _state.Engine.SelectLayer(index),
                    rebind: key => AssignSelectKey(layer, key), hotkey: false);
            }
            else
            {
                AddChip(layer.ToggleKey ?? "–", layer.Name + " (toggle)", s => (s.ActiveLayerMask & (1u << index)) != 0,
                    click: null, rebind: key => layer.ToggleKey = key, hotkey: false);
            }
        }
    }

    private void AssignSelectKey(MappingLayer layer, string key)
    {
        // A key can select only one mode.
        foreach (var other in P.Layers.Where(l => !ReferenceEquals(l, layer) && string.Equals(l.SelectKey, key, StringComparison.OrdinalIgnoreCase)))
        {
            other.SelectKey = null;
        }

        layer.SelectKey = key;
    }

    private void AddChip(string key, string name, Func<EngineSnapshot, bool> isActive, Action? click, Action<string> rebind, bool hotkey)
    {
        var keyBox = new Border
        {
            CornerRadius = new CornerRadius(5),
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            Padding = new Thickness(7, 1, 7, 1),
            Margin = new Thickness(0, 0, 8, 0),
            Child = new TextBlock { Text = KeyLabelBuilder.Abbreviate(key), FontWeight = FontWeights.Bold, Foreground = Brushes.White },
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(keyBox);
        row.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        var chip = new Border
        {
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(6, 6, 14, 6),
            Margin = new Thickness(0, 4, 8, 4),
            Background = (Brush)FindResource("Panel"),
            BorderBrush = (Brush)FindResource("PanelBorder"),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = row,
            ToolTip = (click is null ? string.Empty : "Click to switch. ") + "Double-click to change its key.",
        };
        chip.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount >= 2)
            {
                _window.BeginBind($"New key for '{name}'", newKey =>
                {
                    if (hotkey && !Hotkey.TryParse(newKey, out Hotkey _))
                    {
                        MessageBox.Show("Hotkeys must be keyboard keys (not mouse buttons or modifiers).", "AnyKBtoPS");
                        return;
                    }

                    rebind(newKey);
                    BuildModeBar();
                });
            }
            else
            {
                click?.Invoke();
            }
        };
        ModeBar.Children.Add(chip);
        _modeChips.Add((chip, isActive));
    }

    private void SetChipActive(Border chip, bool active)
    {
        var wanted = active ? (Brush)FindResource("Accent") : (Brush)FindResource("Panel");
        if (!ReferenceEquals(chip.Background, wanted))
        {
            chip.Background = wanted;
        }
    }

    // ───────────────────────── re-binding on the controller ─────────────────────────

    private MappingLayer ViewedLayer => P.Layers[Math.Clamp(_viewedLayer, 0, P.Layers.Count - 1)];

    private void OnPadDoubleClicked(object? sender, ControllerAction action)
    {
        var layer = ViewedLayer;
        if (action is ControllerAction.L3 or ControllerAction.R3)
        {
            var left = action == ControllerAction.L3;
            var menu = new ContextMenu();
            var click = new MenuItem { Header = $"Change the key for clicking the stick ({action})" };
            click.Click += (_, _) => Bind(layer, action);
            var move = new MenuItem { Header = $"Change the movement keys of the {(left ? "left" : "right")} stick (up, left, down, right)" };
            move.Click += (_, _) => BindStick(layer, left ? ControllerAction.LeftStickUp : ControllerAction.RightStickUp, 0);
            menu.Items.Add(click);
            menu.Items.Add(move);
            menu.PlacementTarget = Pad;
            menu.IsOpen = true;
            return;
        }

        Bind(layer, action);
    }

    private void Bind(MappingLayer layer, ControllerAction action)
    {
        Pad.Highlight = action;
        _window.BeginBind($"Key for {action} in mode '{layer.Name}'", key =>
        {
            AppState.SetKey(layer, action, key);
            Pad.Highlight = ControllerAction.None;
            _labelsHash = 0;
        });
    }

    private void BindStick(MappingLayer layer, ControllerAction up, int step)
    {
        string[] names = ["UP", "LEFT", "DOWN", "RIGHT"];
        int[] offsets = [0, 2, 1, 3]; // up, left, down, right in ControllerAction order (up, down, left, right)
        if (step >= 4)
        {
            _labelsHash = 0;
            return;
        }

        var action = up + offsets[step];
        _window.BeginBind($"Stick movement {names[step]} ({step + 1}/4) in mode '{layer.Name}'", key =>
        {
            AppState.SetKey(layer, action, key);
            _labelsHash = 0;
            Dispatcher.BeginInvoke(() => BindStick(layer, up, step + 1));
        });
    }

    // ───────────────────────── mouse ─────────────────────────

    private MouseSettings? BaseMouse => P.Layers.FirstOrDefault(l => l.Mouse is { Target: MouseTarget.RightStick } && string.IsNullOrEmpty(l.HoldKey))?.Mouse;

    private MappingLayer? AimLayer => P.Layers.FirstOrDefault(l => string.Equals(l.HoldKey, "MouseRight", StringComparison.OrdinalIgnoreCase) && l.Mouse is not null);

    private MappingLayer? SniperLayer => P.Layers.FirstOrDefault(l => l.Name.Contains("Sniper", StringComparison.OrdinalIgnoreCase) && l.Mouse is not null);

    private void LoadSensitivity()
    {
        var m = BaseMouse;
        _loading = true;
        if (m is not null)
        {
            SpeedSlider.Value = 10 / Math.Max(m.FullDeflectionSpeed, 0.5f);
            AdzSlider.Value = m.AntiDeadzone;
            SmoothSlider.Value = m.Smoothing;
            InvertBox.IsChecked = m.InvertY;
        }

        AimSlider.Value = AimLayer?.Mouse?.Multiplier ?? 1;
        AimSmoothSlider.Value = AimLayer?.Mouse?.Smoothing ?? 0;
        SniperRow.Visibility = SniperLayer is null ? Visibility.Collapsed : Visibility.Visible;
        SniperSlider.Value = SniperLayer?.Mouse?.Multiplier ?? 1;
        _loading = false;
        UpdateSensitivityLabels();
    }

    private void OnSensitivity(object sender, RoutedPropertyChangedEventArgs<double> e) => ApplySensitivity();

    private void OnSensitivityClick(object sender, RoutedEventArgs e) => ApplySensitivity();

    private void ApplySensitivity()
    {
        if (_loading || BaseMouse is not { } baseMouse)
        {
            return;
        }

        var newFull = (float)(10 / SpeedSlider.Value);
        var factor = newFull / Math.Max(baseMouse.FullDeflectionSpeed, 0.01f);
        var aimLayers = new[] { AimLayer, SniperLayer }.OfType<MappingLayer>().ToList();
        foreach (var layer in P.Layers.Where(l => l.Mouse is { Target: MouseTarget.RightStick }))
        {
            var mouse = layer.Mouse!;
            mouse.FullDeflectionSpeed = Math.Clamp(mouse.FullDeflectionSpeed * factor, 0.2f, 99f);
            mouse.AntiDeadzone = (float)AdzSlider.Value;
            mouse.Smoothing = (float)(aimLayers.Contains(layer) ? AimSmoothSlider.Value : SmoothSlider.Value);
            mouse.InvertY = InvertBox.IsChecked == true;
        }

        if (AimLayer?.Mouse is { } aim)
        {
            aim.Multiplier = (float)AimSlider.Value;
        }

        if (SniperLayer?.Mouse is { } sniper)
        {
            sniper.Multiplier = (float)SniperSlider.Value;
        }

        UpdateSensitivityLabels();
    }

    private void UpdateSensitivityLabels()
    {
        SpeedValue.Text = SpeedSlider.Value.ToString("0.0", CultureInfo.InvariantCulture);
        AimValue.Text = AimSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
        SniperValue.Text = SniperSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
        AdzValue.Text = AdzSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
        SmoothValue.Text = SmoothSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
        AimSmoothValue.Text = AimSmoothSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
    }

    // ───────────────────────── fine trigger ─────────────────────────

    private string? _fineHelpFor;

    private void UpdateFinePanel(EngineSnapshot s)
    {
        FinePanel.Visibility = s.FineControl ? Visibility.Visible : Visibility.Collapsed;
        if (!s.FineControl)
        {
            return;
        }

        FineValues.Text = $"R2 {s.Output.RightTrigger * 100:0}%    L2 {s.Output.LeftTrigger * 100:0}%";
        var fine = P.Layers.FirstOrDefault(l => l.IsFineControl);
        var key = fine is null ? string.Empty : ProfileJson.Serialize(P).GetHashCode(StringComparison.Ordinal).ToString(CultureInfo.InvariantCulture);
        if (fine is null || key == _fineHelpFor)
        {
            return;
        }

        _fineHelpFor = key;
        var lines = fine.Bindings.Select(b =>
        {
            var k = KeyLabelBuilder.Abbreviate(b.Input);
            var trigger = b.Action.ToString();
            return b.Mode switch
            {
                AnalogMode.Incremental => $"{k}: {trigger} {(b.Step >= 0 ? "+" : "−")}{Math.Abs(b.Step) * 100:0}% (stays)",
                AnalogMode.Reset => $"{k}: release {trigger}",
                AnalogMode.Toggle => $"{k}: {trigger} steps {string.Join("/", b.ToggleValues.Select(v => $"{v * 100:0}"))}%",
                AnalogMode.Progressive => $"{k}: hold, {trigger} rises",
                _ => $"{k} (hold): {trigger} {b.Value * 100:0}%",
            };
        });
        FineHelp.Text = "Presses a trigger exactly as hard as you want, e.g. for mini-games or gentle throttle.\n" +
            string.Join("\n", lines) + $"\n{P.Hotkeys.FineControl} again: turn off (values reset).";
    }

    // ───────────────────────── devices ─────────────────────────

    private void UpdateDevices(EngineSnapshot s)
    {
        VirtualText.Text = s.VirtualConnected ? $"● Virtual {s.ControllerType} connected" : s.Backend.IsAvailable ? "● Virtual pad disconnected" : "● Driver missing";
        VirtualText.Foreground = (Brush)FindResource(s.VirtualConnected ? "Good" : "Bad");
        DriverText.Text = s.Backend.IsAvailable ? $"ViGEmBus driver {s.Backend.DriverVersion ?? "?"}" : s.Backend.Message;

        var receiving = s.PhysicalPads.Where(p => p.Receiving).ToList();
        if (receiving.Count > 0)
        {
            var pad = receiving[0];
            PhysicalText.Text = pad.Active ? $"● {pad.Model} in use" : $"● {pad.Model} connected";
            PhysicalText.Foreground = (Brush)FindResource(pad.Active ? "Warn" : "Good");
            PhysicalDetail.Text = $"via {(pad.Origin == ControllerOrigin.Bluetooth ? "Bluetooth" : "USB")}" + (s.PhysicalPriority ? " · has priority" : string.Empty);
        }
        else
        {
            PhysicalText.Text = s.PhysicalPads.Count > 0 ? "● DualSense paired, no data" : "● No DualSense";
            PhysicalText.Foreground = (Brush)FindResource("Muted");
            PhysicalDetail.Text = s.PhysicalPads.Count > 0 ? "Switched off? Press the PS button." : "Connect it by USB or Bluetooth. It is only observed, never captured.";
        }

        var now = DateTime.UtcNow;
        var seconds = (now - _lastTime).TotalSeconds;
        if (seconds >= 0.5)
        {
            _rate = (s.Ticks - _lastTicks) / seconds;
            _lastTicks = s.Ticks;
            _lastTime = now;
        }

        PerfText.Text = $"{_rate:0} Hz loop · processing P95 {s.ProcessingP95Micros:0} µs · input→report P95 {s.InputToReportP95Micros / 1000:0.0} ms";
    }
}
