using System.Windows;
using System.Windows.Controls;
using InputBridge.App.Infrastructure;
using InputBridge.Controllers;
using InputBridge.Profiles;
using Binding = InputBridge.Profiles.Binding;

namespace InputBridge.App.Pages;

public partial class TriggersPage : UserControl, ILivePage, IProfileAware
{
    private readonly AppState _state;

    public TriggersPage(AppState state, MainWindow window)
    {
        _state = state;
        InitializeComponent();
        Bindings.Host = window;
        Bindings.RowFilter = b => b.Action is ControllerAction.L2 or ControllerAction.R2;
        Bindings.NewBindingAction = ControllerAction.R2;
        Bindings.ShowAdvanced(true);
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
    }

    public void OnHidden()
    {
    }

    public void Refresh(EngineSnapshot s)
    {
        L2Fill.Height = 220 * s.Output.LeftTrigger;
        R2Fill.Height = 220 * s.Output.RightTrigger;
        L2Text.Text = $"L2  {s.Output.LeftTrigger * 100:0}%";
        R2Text.Text = $"R2  {s.Output.RightTrigger * 100:0}%";
        FineButton.IsChecked = s.FineControl;
        FineText.Text = s.FineControl
            ? "Fine control is ON: wheel ±5% R2, Shift 50%, Ctrl 25%, Space releases (default profile)."
            : $"Fine control is off. Press {_state.Working.Hotkeys.FineControl} to adjust trigger pressure precisely with the wheel.";
    }

    private void OnLayerSelected(object sender, SelectionChangedEventArgs e)
    {
        var index = LayerBox.SelectedIndex;
        Bindings.SetLayer(index >= 0 && index < _state.Working.Layers.Count ? _state.Working.Layers[index] : null);
    }

    private void OnFine(object sender, RoutedEventArgs e) => _state.Engine.ToggleFineControl();
}
