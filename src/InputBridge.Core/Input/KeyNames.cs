using System.Collections.Frozen;
using System.Globalization;

namespace InputBridge.Core.Input;

/// <summary>
/// Stable, human-readable names for <see cref="InputKey"/> values, used in profiles and the UI.
/// Names are case-insensitive when parsed.
/// </summary>
public static class KeyNames
{
    private static readonly FrozenDictionary<ushort, string> CodeToName;
    private static readonly FrozenDictionary<string, ushort> NameToCode;

    static KeyNames()
    {
        var map = new Dictionary<ushort, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x13] = "Pause", [0x14] = "CapsLock",
            [0x1B] = "Escape", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End",
            [0x24] = "Home", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
            [0x2C] = "PrintScreen", [0x2D] = "Insert", [0x2E] = "Delete",
            [0x10] = "Shift", [0x11] = "Ctrl", [0x12] = "Alt",
            [0xA0] = "LeftShift", [0xA1] = "RightShift", [0xA2] = "LeftCtrl", [0xA3] = "RightCtrl",
            [0xA4] = "LeftAlt", [0xA5] = "RightAlt", [0x5B] = "LeftWin", [0x5C] = "RightWin", [0x5D] = "Menu",
            [0x6A] = "NumpadMultiply", [0x6B] = "NumpadAdd", [0x6D] = "NumpadSubtract",
            [0x6E] = "NumpadDecimal", [0x6F] = "NumpadDivide", [0x90] = "NumLock", [0x91] = "ScrollLock",
            [0xBA] = "Semicolon", [0xBB] = "Equals", [0xBC] = "Comma", [0xBD] = "Minus", [0xBE] = "Period",
            [0xBF] = "Slash", [0xC0] = "Backquote", [0xDB] = "LeftBracket", [0xDC] = "Backslash",
            [0xDD] = "RightBracket", [0xDE] = "Quote",
            [0x100] = "MouseLeft", [0x101] = "MouseRight", [0x102] = "MouseMiddle",
            [0x103] = "MouseX1", [0x104] = "MouseX2", [0x110] = "WheelUp", [0x111] = "WheelDown",
        };

        for (var c = 'A'; c <= 'Z'; c++)
        {
            map[c] = c.ToString();
        }

        for (var d = 0; d <= 9; d++)
        {
            map[(ushort)(0x30 + d)] = d.ToString(CultureInfo.InvariantCulture);
            map[(ushort)(0x60 + d)] = "Numpad" + d.ToString(CultureInfo.InvariantCulture);
        }

        for (var f = 1; f <= 24; f++)
        {
            map[(ushort)(0x6F + f)] = "F" + f.ToString(CultureInfo.InvariantCulture);
        }

        CodeToName = map.ToFrozenDictionary();
        NameToCode = map.ToFrozenDictionary(kv => kv.Value, kv => kv.Key, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>All named keys, for pickers.</summary>
    public static IEnumerable<string> AllNames => CodeToName.Values.Order(StringComparer.Ordinal);

    public static string GetName(InputKey key) =>
        CodeToName.TryGetValue(key.Code, out var name) ? name : $"VK_{key.Code:X2}";

    public static bool TryParse(string? text, out InputKey key)
    {
        key = InputKey.None;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = text.Trim();
        if (NameToCode.TryGetValue(text, out var code))
        {
            key = new InputKey(code);
            return true;
        }

        if (text.StartsWith("VK_", StringComparison.OrdinalIgnoreCase)
            && ushort.TryParse(text.AsSpan(3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code)
            && code is > 0 and < InputKey.CodeSpace)
        {
            key = new InputKey(code);
            return true;
        }

        return false;
    }

    public static InputKey Parse(string text) =>
        TryParse(text, out var key) ? key : throw new FormatException($"Unknown key name '{text}'.");
}
