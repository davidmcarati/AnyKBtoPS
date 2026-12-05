using System.Globalization;
using System.Windows.Data;
using System.Windows.Input;
using InputBridge.Core.Input;

namespace InputBridge.App.Infrastructure;

/// <summary>List of key names ↔ "Alt+Ctrl".</summary>
public sealed class ModifierListConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is IEnumerable<string> list ? string.Join('+', list) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value as string ?? string.Empty)
            .Split(['+', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
}

/// <summary>List of floats ↔ "0, 0.25, 0.5".</summary>
public sealed class FloatListConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is IEnumerable<float> list ? string.Join(", ", list.Select(v => v.ToString("0.###", CultureInfo.InvariantCulture))) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value as string ?? string.Empty)
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : float.NaN)
            .ToList();
}

/// <summary>Comma-separated strings ↔ list.</summary>
public sealed class StringListConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is IEnumerable<string> list ? string.Join(", ", list) : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        (value as string ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
}

/// <summary>Turns WPF keyboard/mouse events into profile key names (click-to-bind).</summary>
public static class KeyCapture
{
    public static string? FromKey(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };

        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk is <= 0 or >= 0xFF)
        {
            return null;
        }

        // WPF reports generic modifiers for some layouts; prefer the sided key.
        vk = key switch
        {
            Key.LeftShift => 0xA0,
            Key.RightShift => 0xA1,
            Key.LeftCtrl => 0xA2,
            Key.RightCtrl => 0xA3,
            Key.LeftAlt => 0xA4,
            Key.RightAlt => 0xA5,
            _ => vk,
        };
        return KeyNames.GetName(new InputKey((ushort)vk));
    }

    public static string FromMouse(MouseButton button) => button switch
    {
        MouseButton.Left => "MouseLeft",
        MouseButton.Right => "MouseRight",
        MouseButton.Middle => "MouseMiddle",
        MouseButton.XButton1 => "MouseX1",
        _ => "MouseX2",
    };
}
