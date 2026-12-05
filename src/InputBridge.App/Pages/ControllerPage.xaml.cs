using System.Windows;
using System.Windows.Controls;
using InputBridge.App.Infrastructure;
using InputBridge.Controllers;
using InputBridge.Mapping;
using InputBridge.Profiles;

namespace InputBridge.App.Pages;

public partial class ControllerPage : UserControl, ILivePage, IProfileAware
{
    private readonly AppState _state;
    private int _refreshCountdown;
    private string _lastLabelsKey = string.Empty;

    public ControllerPage(AppState state, MainWindow window)
    {
        _state = state;
        InitializeComponent();
        Bindings.Host = window;
        Bindings.Changed += (_, _) => UpdateLabels(force: true);
        OnProfileSwitched();
    }

    public void OnProfileSwitched()
    {
        LayerBox.ItemsSource = _state.Working.Layers.Select(l => l.Name).ToList();
        LayerBox.SelectedIndex = 0;
        UpdateLabels(force: true);
    }

    public void OnShown()
    {
        var index = LayerBox.SelectedIndex;
        LayerBox.ItemsSource = _state.Working.Layers.Select(l => l.Name).ToList();
        LayerBox.SelectedIndex = Math.Clamp(index, 0, _state.Working.Layers.Count - 1);
        UpdateWarnings();
        UpdateLabels(force: true);
    }

    public void OnHidden()
    {
    }

    public void Refresh(EngineSnapshot snapshot)
    {
        Pad.State = snapshot.Output;
        if (--_refreshCountdown <= 0)
        {
            _refreshCountdown = 15;
            UpdateWarnings();
            UpdateLabels(force: false);
        }
    }

    private void UpdateLabels(bool force)
    {
        var index = Math.Max(LayerBox.SelectedIndex, 0);
        var key = index + "|" + ProfileJson.Serialize(_state.Working).GetHashCode(StringComparison.Ordinal);
        if (!force && key == _lastLabelsKey)
        {
            return;
        }

        _lastLabelsKey = key;
        Pad.KeyLabels = KeyLabelBuilder.Build(_state.Working, index);
        Pad.ComboLabels = KeyLabelBuilder.Combos(_state.Working, index);
    }

    private void UpdateWarnings()
    {
        var warnings = ProfileAnalyzer.Analyze(_state.Working).Where(w => w.Level == WarningLevel.Warning).ToList();
        if (warnings.Count == 0)
        {
            warnings.Add(new ProfileWarning(WarningLevel.Info, "No conflicts found."));
        }

        WarningList.ItemsSource = warnings;
    }

    private void OnLayerSelected(object sender, SelectionChangedEventArgs e)
    {
        var index = LayerBox.SelectedIndex;
        if (index < 0 || index >= _state.Working.Layers.Count)
        {
            Bindings.SetLayer(null);
            return;
        }

        var layer = _state.Working.Layers[index];
        Bindings.SetLayer(layer);
        LayerInfo.Text = index == 0 ? "always active"
            : layer.IsFineControl ? $"toggled by {_state.Working.Hotkeys.FineControl}"
            : !string.IsNullOrEmpty(layer.HoldKey) ? $"active while {layer.HoldKey} is held"
            : !string.IsNullOrEmpty(layer.ToggleKey) ? $"toggled by {layer.ToggleKey}"
            : $"selected with {_state.Working.Hotkeys.NextLayer}";
        UpdateLabels(force: true);
    }

    private void OnPadClicked(object? sender, ControllerAction action)
    {
        Pad.Highlight = action;
        Bindings.BindAction(action, () => Pad.Highlight = ControllerAction.None);
    }

    private void OnResetLayer(object sender, RoutedEventArgs e)
    {
        var index = LayerBox.SelectedIndex;
        if (index < 0)
        {
            return;
        }

        var name = _state.Working.Layers[index].Name;
        if (MessageBox.Show($"Reset layer '{name}' to its default bindings and mouse settings?", "AnyKBtoPS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        if (!_state.ResetLayerToDefaults(index))
        {
            MessageBox.Show($"The defaults have no layer called '{name}'. Use 'Reset whole profile' instead.", "AnyKBtoPS", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Bindings.SetLayer(_state.Working.Layers[index]);
        UpdateLabels(force: true);
    }

    private void OnResetProfile(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show($"Reset the whole profile '{_state.Working.Name}' to its defaults? All your changes in it are lost.", "AnyKBtoPS", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            _state.ResetProfileToDefaults();
        }
    }
}
