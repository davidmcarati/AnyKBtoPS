using System.IO;
using System.Windows;
using System.Windows.Controls;
using InputBridge.App.Infrastructure;
using InputBridge.Core.Controllers;
using InputBridge.Profiles;
using Binding = InputBridge.Profiles.Binding;
using Microsoft.Win32;

namespace InputBridge.App.Pages;

public partial class ProfilesPage : UserControl, IProfileAware, ILivePage
{
    private readonly AppState _state;
    private bool _loading = true; // XAML raises ValueChanged while controls are still being created

    public ProfilesPage(AppState state, MainWindow window)
    {
        _state = state;
        InitializeComponent();
        ProfileBox.ItemsSource = state.Profiles;
        CaptureModeBox.ItemsSource = Enum.GetValues<CaptureMode>();
        ControllerTypeBox.ItemsSource = Enum.GetValues<VirtualControllerType>();
        RateBox.ItemsSource = ProfileValidator.SupportedRates;
        CloseBox.ItemsSource = Enum.GetValues<CloseBehavior>();
        UiRateBox.ItemsSource = new[] { 15, 30, 60 };
        StorageText.Text = $"Stored in {App.DataFolderLabel(state)}";
        OnProfileSwitched();
    }

    public void OnProfileSwitched()
    {
        _loading = true;
        var p = _state.Working;
        ProfileBox.SelectedItem = p;
        NameBox.Text = p.Name;
        LayerGrid.ItemsSource = null;
        LayerGrid.ItemsSource = p.Layers;
        CaptureModeBox.SelectedItem = p.Capture.Mode;
        TargetsBox.Text = string.Join(", ", p.Capture.TargetProcesses);
        SuppressBox.IsChecked = p.Capture.SuppressInput;
        LockCursorBox.IsChecked = p.Capture.LockCursor;
        InjectedBox.IsChecked = p.Capture.AcceptInjectedKeyboard;
        ControllerTypeBox.SelectedItem = p.ControllerType;
        RateBox.SelectedItem = p.UpdateRateHz;
        HkCapture.Text = p.Hotkeys.ToggleCapture;
        HkLayer.Text = p.Hotkeys.NextLayer;
        HkFine.Text = p.Hotkeys.FineControl;
        HkEmergency.Text = p.Hotkeys.EmergencyRelease;
        MonitorBox.IsChecked = p.Coexistence.MonitorPhysicalController;
        StickThr.Value = p.Coexistence.StickThreshold;
        TrigThr.Value = p.Coexistence.TriggerThreshold;
        HoldMs.Value = p.Coexistence.ReleaseHoldMs;
        CloseBox.SelectedItem = _state.Settings.CloseBehavior;
        MinimizeTrayBox.IsChecked = _state.Settings.MinimizeToTray;
        UiRateBox.SelectedItem = _state.Settings.UiRefreshHz;
        _loading = false;
    }

    public void OnShown() => OnProfileSwitched();

    public void OnHidden() => LayerGrid.CommitEdit(DataGridEditingUnit.Row, true);

    public void Refresh(Controllers.EngineSnapshot snapshot)
    {
    }

    private void OnProfileSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading && ProfileBox.SelectedItem is Profile p && !ReferenceEquals(p, _state.Working))
        {
            _state.SwitchProfile(p);
        }
    }

    private void OnNameChanged(object sender, RoutedEventArgs e)
    {
        if (!_loading && !string.IsNullOrWhiteSpace(NameBox.Text))
        {
            _state.Working.Name = NameBox.Text.Trim();
            RefreshProfileList();
        }
    }

    private void OnSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        var p = _state.Working;
        if (CaptureModeBox.SelectedItem is CaptureMode mode)
        {
            p.Capture.Mode = mode;
        }

        p.Capture.TargetProcesses = [.. TargetsBox.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        p.Capture.SuppressInput = SuppressBox.IsChecked == true;
        p.Capture.LockCursor = LockCursorBox.IsChecked == true;
        p.Capture.AcceptInjectedKeyboard = InjectedBox.IsChecked == true;
        if (ControllerTypeBox.SelectedItem is VirtualControllerType type)
        {
            p.ControllerType = type;
        }

        if (RateBox.SelectedItem is int rate)
        {
            p.UpdateRateHz = rate;
        }

        p.Hotkeys.ToggleCapture = HkCapture.Text.Trim();
        p.Hotkeys.NextLayer = HkLayer.Text.Trim();
        p.Hotkeys.FineControl = HkFine.Text.Trim();
        p.Hotkeys.EmergencyRelease = HkEmergency.Text.Trim();
        p.Coexistence.MonitorPhysicalController = MonitorBox.IsChecked == true;
        p.Coexistence.StickThreshold = (float)StickThr.Value;
        p.Coexistence.TriggerThreshold = (float)TrigThr.Value;
        p.Coexistence.ReleaseHoldMs = (int)HoldMs.Value;
    }

    private void OnSlider(object sender, RoutedPropertyChangedEventArgs<double> e) => OnSettingsChanged(sender, e);

    private void OnAppSettingsChanged(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (CloseBox.SelectedItem is CloseBehavior close)
        {
            _state.Settings.CloseBehavior = close;
        }

        _state.Settings.MinimizeToTray = MinimizeTrayBox.IsChecked == true;
        if (UiRateBox.SelectedItem is int hz)
        {
            _state.Settings.UiRefreshHz = hz;
        }

        _state.SaveSettings();
    }

    private void OnNew(object sender, RoutedEventArgs e)
    {
        var profile = DefaultProfiles.Generic();
        profile.Id = Guid.NewGuid().ToString("N");
        profile.Name = "My profile";
        AddAndSwitch(profile);
    }

    private void OnDuplicate(object sender, RoutedEventArgs e)
    {
        var copy = ProfileJson.Clone(_state.Working);
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = _state.Working.Name + " (copy)";
        AddAndSwitch(copy);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (_state.Profiles.Count <= 1)
        {
            return;
        }

        var victim = _state.Working;
        if (MessageBox.Show($"Delete profile '{victim.Name}'? This removes its file.", "AnyKBtoPS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        _state.Store.Delete(victim);
        _state.Profiles.Remove(victim);
        _state.SwitchProfile(_state.Profiles[0]);
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "AnyKBtoPS profile (*.json)|*.json" };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var profile = ProfileStore.Import(dialog.FileName);
            var errors = ProfileValidator.Validate(profile);
            if (errors.Count > 0)
            {
                MessageBox.Show("The profile is invalid:\n\n" + string.Join("\n", errors.Take(10)), "Import", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            AddAndSwitch(profile);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, "Import", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "AnyKBtoPS profile (*.json)|*.json", FileName = _state.Working.Name + ".json" };
        if (dialog.ShowDialog() == true)
        {
            ProfileStore.Export(_state.Working, dialog.FileName);
        }
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show($"Reset '{_state.Working.Name}' to its default bindings and settings?", "AnyKBtoPS", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        var current = _state.Working;
        var fresh = DefaultProfiles.ById(current.Id) ?? DefaultProfiles.Generic();
        fresh.Id = current.Id;
        if (DefaultProfiles.ById(current.Id) is null)
        {
            fresh.Name = current.Name;
        }

        var index = _state.Profiles.IndexOf(current);
        _state.Profiles[index] = fresh;
        _state.SwitchProfile(fresh);
    }

    private void OnAddLayer(object sender, RoutedEventArgs e)
    {
        LayerGrid.CommitEdit(DataGridEditingUnit.Row, true);
        _state.Working.Layers.Add(new MappingLayer { Name = "New layer", ToggleKey = "F4" });
        RefreshLayers();
    }

    private void OnRemoveLayer(object sender, RoutedEventArgs e)
    {
        if (LayerGrid.SelectedIndex > 0)
        {
            LayerGrid.CancelEdit();
            _state.Working.Layers.RemoveAt(LayerGrid.SelectedIndex);
            RefreshLayers();
        }
    }

    private void OnLayerUp(object sender, RoutedEventArgs e) => MoveLayer(-1);

    private void OnLayerDown(object sender, RoutedEventArgs e) => MoveLayer(+1);

    private void MoveLayer(int delta)
    {
        var index = LayerGrid.SelectedIndex;
        var target = index + delta;
        var layers = _state.Working.Layers;

        // The base layer (index 0) always stays first.
        if (index <= 0 || target <= 0 || target >= layers.Count)
        {
            return;
        }

        LayerGrid.CommitEdit(DataGridEditingUnit.Row, true);
        (layers[index], layers[target]) = (layers[target], layers[index]);
        RefreshLayers();
        LayerGrid.SelectedIndex = target;
    }

    private void RefreshLayers()
    {
        LayerGrid.ItemsSource = null;
        LayerGrid.ItemsSource = _state.Working.Layers;
    }

    private void AddAndSwitch(Profile profile)
    {
        _state.Profiles.Add(profile);
        _state.Store.Save(profile);
        _state.SwitchProfile(profile);
    }

    private void RefreshProfileList()
    {
        var current = _state.Working;
        ProfileBox.Items.Refresh();
        ProfileBox.SelectedItem = current;
    }
}
