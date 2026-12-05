using System.Windows.Controls;
using InputBridge.App.Infrastructure;
using InputBridge.Controllers;
using InputBridge.Mapping;
using InputBridge.Profiles;
using Binding = InputBridge.Profiles.Binding;

namespace InputBridge.App.Pages;

public partial class ControllerPage : UserControl, ILivePage, IProfileAware
{
    private readonly AppState _state;
    private int _warningCountdown;

    public ControllerPage(AppState state, MainWindow window)
    {
        _state = state;
        InitializeComponent();
        Bindings.Host = window;
        OnProfileSwitched();
    }

    public void OnProfileSwitched()
    {
        LayerBox.ItemsSource = _state.Working.Layers.Select(l => l.Name).ToList();
        LayerBox.SelectedIndex = 0;
    }

    public void OnShown()
    {
        var index = LayerBox.SelectedIndex;
        LayerBox.ItemsSource = _state.Working.Layers.Select(l => l.Name).ToList();
        LayerBox.SelectedIndex = Math.Clamp(index, 0, _state.Working.Layers.Count - 1);
        UpdateWarnings();
    }

    public void OnHidden()
    {
    }

    public void Refresh(EngineSnapshot snapshot)
    {
        Pad.State = snapshot.Output;
        if (--_warningCountdown <= 0)
        {
            _warningCountdown = 30;
            UpdateWarnings();
        }
    }

    private void UpdateWarnings()
    {
        var warnings = ProfileAnalyzer.Analyze(_state.Working).ToList();
        if (warnings.Count == 0)
        {
            warnings.Add(new ProfileWarning(WarningLevel.Info, "No problems found."));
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
    }

    private void OnPadClicked(object? sender, ControllerAction action)
    {
        Pad.Highlight = action;
        Bindings.AddAndBind(action);
    }
}
