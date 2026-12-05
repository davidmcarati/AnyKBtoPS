using InputBridge.Core.Input;
using InputBridge.Profiles;

namespace InputBridge.Mapping;

/// <summary>Severity of an editor warning.</summary>
public enum WarningLevel
{
    Info,
    Warning,
}

/// <summary>One finding shown in the controller editor.</summary>
public sealed record ProfileWarning(WarningLevel Level, string Message);

/// <summary>Finds unmapped buttons and conflicting bindings (spec §12.2).</summary>
public static class ProfileAnalyzer
{
    private static readonly ControllerAction[] ExpectedActions =
    [
        ControllerAction.Cross, ControllerAction.Circle, ControllerAction.Square, ControllerAction.Triangle,
        ControllerAction.L1, ControllerAction.R1, ControllerAction.L2, ControllerAction.R2,
        ControllerAction.L3, ControllerAction.R3, ControllerAction.Options,
        ControllerAction.DPadUp, ControllerAction.DPadDown, ControllerAction.DPadLeft, ControllerAction.DPadRight,
        ControllerAction.LeftStickUp, ControllerAction.LeftStickDown, ControllerAction.LeftStickLeft, ControllerAction.LeftStickRight,
    ];

    public static IReadOnlyList<ProfileWarning> Analyze(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var warnings = new List<ProfileWarning>();
        if (profile.Layers.Count == 0)
        {
            return warnings;
        }

        var baseLayer = profile.Layers[0];
        var bound = baseLayer.Bindings.Select(b => b.Action).ToHashSet();
        foreach (var action in ExpectedActions.Where(a => !bound.Contains(a)))
        {
            warnings.Add(new ProfileWarning(WarningLevel.Info, $"{action} is not mapped in the base layer."));
        }

        if (baseLayer.Mouse is null)
        {
            warnings.Add(new ProfileWarning(WarningLevel.Warning, "The base layer has no mouse settings: the mouse will not move a stick."));
        }

        var hotkeyKeys = new[] { profile.Hotkeys.ToggleCapture, profile.Hotkeys.EmergencyRelease, profile.Hotkeys.NextLayer, profile.Hotkeys.FineControl }
            .Select(text => Hotkey.TryParse(text, out var hotkey) ? hotkey.Key : InputKey.None)
            .Where(k => !k.IsNone)
            .ToHashSet();

        foreach (var layer in profile.Layers)
        {
            var groups = layer.Bindings
                .GroupBy(b => (Input: Normalize(b.Input), Mods: string.Join('+', b.Modifiers.Select(Normalize).Order(StringComparer.Ordinal))))
                .Where(g => g.Count() > 1 && g.Select(b => b.Action).Distinct().Count() < g.Count());
            foreach (var group in groups)
            {
                var label = group.Key.Mods.Length > 0 ? $"{group.Key.Mods}+{group.Key.Input}" : group.Key.Input;
                warnings.Add(new ProfileWarning(WarningLevel.Warning, $"Layer '{layer.Name}': {label} is bound to the same action more than once."));
            }

            foreach (var binding in layer.Bindings)
            {
                if (KeyNames.TryParse(binding.Input, out var key) && hotkeyKeys.Contains(key))
                {
                    warnings.Add(new ProfileWarning(WarningLevel.Warning, $"Layer '{layer.Name}': {binding.Input} is also a hotkey; the hotkey wins."));
                }
            }

            if (!string.IsNullOrEmpty(layer.ToggleKey) && layer.Bindings.Any(b => Normalize(b.Input) == Normalize(layer.ToggleKey)))
            {
                warnings.Add(new ProfileWarning(WarningLevel.Info, $"Layer '{layer.Name}': its toggle key {layer.ToggleKey} is also bound inside the layer."));
            }
        }

        return warnings;
    }

    private static string Normalize(string? key) =>
        KeyNames.TryParse(key, out var k) ? KeyNames.GetName(k) : key ?? string.Empty;
}
