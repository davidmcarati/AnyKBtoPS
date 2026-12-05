using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using InputBridge.Profiles;
using Binding = InputBridge.Profiles.Binding;

namespace InputBridge.App.Pages;

/// <summary>Editable table of a layer's bindings, optionally filtered (e.g. triggers only).</summary>
public partial class BindingsGrid : UserControl
{
    private MappingLayer? _layer;
    private ListCollectionView? _view;

    public BindingsGrid()
    {
        InitializeComponent();
        ActionColumn.ItemsSource = Enum.GetValues<ControllerAction>().Where(a => a != ControllerAction.None).ToList();
        ModeColumn.ItemsSource = Enum.GetValues<AnalogMode>();
    }

    public MainWindow? Host { get; set; }

    /// <summary>Raised after any edit made through this grid.</summary>
    public event EventHandler? Changed;

    /// <summary>Only rows matching this are shown; new rows use <see cref="NewBindingAction"/>.</summary>
    public Predicate<Binding>? RowFilter { get; set; }

    public ControllerAction NewBindingAction { get; set; } = ControllerAction.Cross;

    public MappingLayer? Layer => _layer;

    public void SetLayer(MappingLayer? layer)
    {
        _layer = layer;
        if (layer is null)
        {
            Grid.ItemsSource = null;
            CountText.Text = string.Empty;
            return;
        }

        _view = new ListCollectionView(layer.Bindings);
        if (RowFilter is { } filter)
        {
            _view.Filter = o => filter((Binding)o);
        }

        Grid.ItemsSource = _view;
        UpdateCount();
    }

    /// <summary>Adds a binding for <paramref name="action"/> and immediately asks for its input.</summary>
    public void AddAndBind(ControllerAction action)
    {
        if (_layer is null)
        {
            return;
        }

        var binding = new Binding { Input = "Space", Action = action };
        _layer.Bindings.Add(binding);
        Refresh();
        Grid.SelectedItem = binding;
        Grid.ScrollIntoView(binding);
        Host?.BeginBind($"New binding for {action}", key =>
        {
            binding.Input = key;
            Refresh();
        });
    }

    public void Refresh()
    {
        Grid.CommitEdit(DataGridEditingUnit.Row, true);
        _view?.Refresh();
        UpdateCount();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Click-to-bind: asks for a key and assigns it to <paramref name="action"/>. If the layer already
    /// has a plain binding for that button, its key is replaced (no duplicates); otherwise one is added.
    /// </summary>
    public void BindAction(ControllerAction action, Action? done = null)
    {
        if (_layer is null)
        {
            return;
        }

        var existing = _layer.Bindings.FirstOrDefault(b => b.Action == action && b.Modifiers.Count == 0 && b.Mode == AnalogMode.Fixed);
        var prompt = existing is null
            ? $"Press the key for {action}"
            : $"Press the new key for {action} (now: {existing.Input})";
        Host?.BeginBind(prompt, key =>
        {
            var binding = existing ?? new Binding { Action = action };
            binding.Input = key;
            if (existing is null)
            {
                _layer.Bindings.Add(binding);
            }

            Refresh();
            Grid.SelectedItem = binding;
            Grid.ScrollIntoView(binding);
            done?.Invoke();
        });
    }

    private void UpdateCount() => CountText.Text = _view is null ? string.Empty : $"{_view.Count} binding(s) in '{_layer?.Name}'";

    private void OnAdd(object sender, RoutedEventArgs e) => AddAndBind(NewBindingAction);

    private void OnCellEdited(object? sender, DataGridCellEditEndingEventArgs e) =>
        Dispatcher.BeginInvoke(() => Changed?.Invoke(this, EventArgs.Empty));

    private void OnAdvanced(object sender, RoutedEventArgs e) => ShowAdvanced(AdvancedBox.IsChecked == true);

    /// <summary>Shows or hides the analog columns (mode, strength, timings, steps, toggle values).</summary>
    public void ShowAdvanced(bool show)
    {
        AdvancedBox.IsChecked = show;
        foreach (var column in Grid.Columns.Skip(3))
        {
            column.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        if (_layer is not null && Grid.SelectedItem is Binding binding)
        {
            Grid.CancelEdit();
            _layer.Bindings.Remove(binding);
            Refresh();
        }
    }

    private void OnBind(object sender, RoutedEventArgs e)
    {
        if (Grid.SelectedItem is not Binding binding)
        {
            return;
        }

        Grid.CommitEdit(DataGridEditingUnit.Row, true);
        Host?.BeginBind($"Input for {binding.Action}", key =>
        {
            binding.Input = key;
            Refresh();
        });
    }
}
