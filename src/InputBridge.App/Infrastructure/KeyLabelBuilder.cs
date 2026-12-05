using InputBridge.Core.Input;
using InputBridge.Profiles;

namespace InputBridge.App.Infrastructure;

/// <summary>
/// Builds the short key labels shown on the controller drawing: for a given layer, which keys
/// press each controller button once that layer is active (bindings of lower layers are inherited
/// unless the same key is re-bound higher up).
/// </summary>
public static class KeyLabelBuilder
{
    /// <summary>
    /// Keys that press several buttons at once (e.g. CapsLock → L3 + R3), as ready-to-draw texts
    /// such as "L3+R3: Caps". Those keys are left out of the per-button labels.
    /// </summary>
    public static IReadOnlyList<string> Combos(Profile profile, int layerIndex)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return [.. EffectiveBindings(profile, layerIndex)
            .Select(group => (Key: group.Key, Actions: ComboActions(group.Value)))
            .Where(c => c.Actions.Count >= 2)
            .Select(c => $"{string.Join("+", c.Actions.Select(ActionName))}{(IsBothSticks(c.Actions) ? " (both sticks)" : string.Empty)}: {Abbreviate(c.Key)}")];
    }

    public static IReadOnlyDictionary<ControllerAction, string> Build(Profile profile, int layerIndex)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var effective = EffectiveBindings(profile, layerIndex);
        layerIndex = Math.Clamp(layerIndex, 0, Math.Max(profile.Layers.Count - 1, 0));
        var byAction = new Dictionary<ControllerAction, List<string>>();
        foreach (var binding in effective.Values.Where(group => ComboActions(group).Count < 2).SelectMany(b => b))
        {
            var key = Abbreviate(binding.Input);
            var text = binding.Modifiers.Count > 0
                ? string.Join('+', binding.Modifiers.Select(Abbreviate)) + "+" + key
                : key;
            if (binding.Modifiers.Count > 0 && binding.Action is ControllerAction.L2 or ControllerAction.R2)
            {
                continue; // pressure variants (Alt+LMB 50 %) would clutter the picture
            }

            if (!byAction.TryGetValue(binding.Action, out var list))
            {
                byAction[binding.Action] = list = [];
            }

            if (!list.Contains(text))
            {
                list.Add(text);
            }
        }

        var labels = new Dictionary<ControllerAction, string>();
        foreach (var (action, keys) in byAction)
        {
            if (action is >= ControllerAction.LeftStickUp and <= ControllerAction.RightStickRight)
            {
                continue;
            }

            labels[action] = string.Join(" / ", keys.Take(2));
        }

        // Stick clicks and stick movement look alike on a picture: say which is which.
        foreach (var click in new[] { ControllerAction.L3, ControllerAction.R3 })
        {
            if (labels.TryGetValue(click, out var text))
            {
                labels[click] = "click: " + text;
            }
        }

        labels[ControllerAction.LeftStickUp] = StickLabel(byAction, ControllerAction.LeftStickUp, MouseTargetFor(profile, layerIndex) == MouseTarget.LeftStick);
        labels[ControllerAction.RightStickUp] = StickLabel(byAction, ControllerAction.RightStickUp, MouseTargetFor(profile, layerIndex) == MouseTarget.RightStick);
        return labels;
    }

    /// <summary>For every input, the bindings of the highest layer (≤ layerIndex) that uses it.</summary>
    private static Dictionary<string, List<Binding>> EffectiveBindings(Profile profile, int layerIndex)
    {
        layerIndex = Math.Clamp(layerIndex, 0, Math.Max(profile.Layers.Count - 1, 0));
        var effective = new Dictionary<string, List<Binding>>(StringComparer.OrdinalIgnoreCase);
        for (var li = 0; li <= layerIndex && li < profile.Layers.Count; li++)
        {
            foreach (var group in profile.Layers[li].Bindings.GroupBy(b => Normalize(b.Input)))
            {
                effective[group.Key] = [.. group];
            }
        }

        return effective;
    }

    /// <summary>Distinct buttons pressed together by the plain (no modifier, fixed) bindings of one key.</summary>
    private static List<ControllerAction> ComboActions(List<Binding> bindings) =>
        [.. bindings.Where(b => b.Modifiers.Count == 0 && b.Mode == AnalogMode.Fixed).Select(b => b.Action).Distinct().Order()];

    private static bool IsBothSticks(List<ControllerAction> actions) =>
        actions.Count == 2 && actions.Contains(ControllerAction.L3) && actions.Contains(ControllerAction.R3);

    private static string ActionName(ControllerAction a) => a switch
    {
        ControllerAction.TouchpadClick => "Touchpad",
        ControllerAction.DPadUp => "D-pad↑",
        ControllerAction.DPadDown => "D-pad↓",
        ControllerAction.DPadLeft => "D-pad←",
        ControllerAction.DPadRight => "D-pad→",
        _ => a.ToString(),
    };

    private static MouseTarget? MouseTargetFor(Profile profile, int layerIndex)
    {
        for (var li = layerIndex; li >= 0; li--)
        {
            if (profile.Layers[li].Mouse is { } mouse)
            {
                return mouse.Target;
            }
        }

        return null;
    }

    private static string StickLabel(Dictionary<ControllerAction, List<string>> byAction, ControllerAction up, bool mouse)
    {
        string First(ControllerAction a) => byAction.TryGetValue(a, out var k) && k.Count > 0 ? k[0] : string.Empty;
        var u = First(up);
        var d = First(up + 1);
        var l = First(up + 2);
        var r = First(up + 3);
        var keys = u == "W" && l == "A" && d == "S" && r == "D" ? "WASD" : string.Concat(u, l, d, r);
        if (mouse)
        {
            return "move: " + (keys.Length > 0 ? keys + " + Mouse" : "Mouse");
        }

        return keys.Length > 0 ? "move: " + keys : string.Empty;
    }

    private static string Normalize(string? key) => KeyNames.TryParse(key, out var k) ? KeyNames.GetName(k) : key ?? string.Empty;

    /// <summary>Compact names for the picture.</summary>
    public static string Abbreviate(string key) => Normalize(key) switch
    {
        "MouseLeft" => "LMB",
        "MouseRight" => "RMB",
        "MouseMiddle" => "MMB",
        "MouseX1" => "Mouse4",
        "MouseX2" => "Mouse5",
        "WheelUp" => "Wheel↑",
        "WheelDown" => "Wheel↓",
        "LeftShift" => "Shift",
        "RightShift" => "RShift",
        "LeftCtrl" => "Ctrl",
        "RightCtrl" => "RCtrl",
        "LeftAlt" => "Alt",
        "RightAlt" => "RAlt",
        "Escape" => "Esc",
        "Backquote" => "~",
        "CapsLock" => "Caps",
        "Backspace" => "Bksp",
        "Up" => "↑",
        "Down" => "↓",
        "Left" => "←",
        "Right" => "→",
        var other => other,
    };
}
