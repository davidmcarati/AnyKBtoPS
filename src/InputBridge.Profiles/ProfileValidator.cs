using InputBridge.Analog;
using InputBridge.Core.Input;

namespace InputBridge.Profiles;

/// <summary>
/// Checks a profile before it is activated. An invalid profile is never applied, so it cannot
/// cause capture or non-neutral output (spec §16).
/// </summary>
public static class ProfileValidator
{
    public static readonly int[] SupportedRates = [125, 200, 250, 500];

    public static IReadOnlyList<string> Validate(Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            errors.Add("Profile name is empty.");
        }

        if (!SupportedRates.Contains(profile.UpdateRateHz))
        {
            errors.Add($"Update rate must be one of {string.Join(", ", SupportedRates)} Hz.");
        }

        if (profile.Layers.Count == 0)
        {
            errors.Add("Profile needs at least one (base) layer.");
        }
        else if (!string.IsNullOrEmpty(profile.Layers[0].HoldKey) || !string.IsNullOrEmpty(profile.Layers[0].ToggleKey))
        {
            errors.Add("The base layer (first) is always active and cannot have a hold or toggle key.");
        }

        ValidateHotkey(profile.Hotkeys.ToggleCapture, "Toggle capture", errors, required: true);
        ValidateHotkey(profile.Hotkeys.EmergencyRelease, "Emergency release", errors, required: true);
        ValidateHotkey(profile.Hotkeys.NextLayer, "Next layer", errors, required: false);
        ValidateHotkey(profile.Hotkeys.FineControl, "Fine control", errors, required: false);

        var c = profile.Coexistence;
        if (c.StickThreshold is < 0.05f or > 1f || c.TriggerThreshold is < 0.02f or > 1f || c.ReleaseHoldMs is < 0 or > 10000)
        {
            errors.Add("Coexistence thresholds are out of range.");
        }

        for (var li = 0; li < profile.Layers.Count; li++)
        {
            var layer = profile.Layers[li];
            var where = $"Layer '{layer.Name}'";
            CheckOptionalKey(layer.HoldKey, $"{where} hold key", errors);
            CheckOptionalKey(layer.ToggleKey, $"{where} toggle key", errors);
            CheckOptionalKey(layer.SelectKey, $"{where} select key", errors);
            CheckOptionalKey(layer.Movement?.SlowModifier, $"{where} slow modifier", errors);

            if (layer.Mouse is { } mouse)
            {
                if (mouse.Dpi is < 50 or > 50000 || mouse.FullDeflectionSpeed is <= 0 or > 100
                    || mouse.SensitivityX is <= 0 or > 50 || mouse.SensitivityY is <= 0 or > 50
                    || mouse.Multiplier is <= 0 or > 50 || mouse.AntiDeadzone is < 0 or > 0.95f
                    || mouse.MaxDeflection is <= 0 or > 1 || mouse.WindowMs is < 0 or > 100
                    || mouse.Smoothing is < 0 or > 0.95f || mouse.JitterSpeed is < 0 or > 5
                    || mouse.Acceleration is < 0 or > 10)
                {
                    errors.Add($"{where}: a mouse setting is out of range.");
                }

                errors.AddRange(ResponseCurve.Validate(mouse.Curve).Select(e => $"{where} mouse curve: {e}"));
            }

            if (layer.Movement is { } movement && (movement.SlowMagnitude is <= 0 or > 1 || movement.RampMs is < 0 or > 5000))
            {
                errors.Add($"{where}: movement setting out of range.");
            }

            for (var bi = 0; bi < layer.Bindings.Count; bi++)
            {
                ValidateBinding(layer.Bindings[bi], $"{where} binding {bi + 1}", errors);
            }
        }

        return errors;
    }

    private static void ValidateBinding(Binding b, string where, List<string> errors)
    {
        if (!KeyNames.TryParse(b.Input, out _))
        {
            errors.Add($"{where}: unknown input '{b.Input}'.");
        }

        foreach (var modifier in b.Modifiers)
        {
            if (!KeyNames.TryParse(modifier, out _))
            {
                errors.Add($"{where}: unknown modifier '{modifier}'.");
            }
        }

        if (b.Action == ControllerAction.None)
        {
            errors.Add($"{where}: no action.");
        }

        var isTrigger = b.Action is ControllerAction.L2 or ControllerAction.R2;
        if (b.Mode is AnalogMode.Incremental or AnalogMode.Toggle or AnalogMode.Reset or AnalogMode.Progressive && !isTrigger
            && !IsStick(b.Action))
        {
            errors.Add($"{where}: {b.Mode} mode needs an analog action (L2, R2 or a stick direction).");
        }

        if (b.Mode is AnalogMode.Incremental or AnalogMode.Toggle or AnalogMode.Reset && !isTrigger)
        {
            errors.Add($"{where}: {b.Mode} mode is supported for L2/R2 only.");
        }

        if (!InUnit(b.Value) || !InUnit(b.InitialValue) || !InUnit(b.Min) || !InUnit(b.Max) || b.Min > b.Max)
        {
            errors.Add($"{where}: values must be within 0..1 (and Min ≤ Max).");
        }

        if (b.RiseMs is < 0 or > 60000 || b.ReleaseMs is < 0 or > 60000 || !float.IsFinite(b.Step) || MathF.Abs(b.Step) > 1)
        {
            errors.Add($"{where}: timing/step out of range.");
        }

        if (b.Mode == AnalogMode.Toggle && (b.ToggleValues.Count < 2 || b.ToggleValues.Any(v => !InUnit(v))))
        {
            errors.Add($"{where}: toggle needs at least 2 values within 0..1.");
        }

        if (b.Curve is not null)
        {
            errors.AddRange(ResponseCurve.Validate(b.Curve).Select(e => $"{where} curve: {e}"));
        }
    }

    private static bool IsStick(ControllerAction a) => a is >= ControllerAction.LeftStickUp and <= ControllerAction.RightStickRight;

    private static bool InUnit(float v) => float.IsFinite(v) && v is >= 0 and <= 1;

    private static void CheckOptionalKey(string? key, string what, List<string> errors)
    {
        if (!string.IsNullOrWhiteSpace(key) && !KeyNames.TryParse(key, out _))
        {
            errors.Add($"{what}: unknown key '{key}'.");
        }
    }

    private static void ValidateHotkey(string? text, string what, List<string> errors, bool required)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            if (required)
            {
                errors.Add($"{what} hotkey is required.");
            }

            return;
        }

        if (!Hotkey.TryParse(text, out _))
        {
            errors.Add($"{what} hotkey '{text}' is invalid.");
        }
    }
}

/// <summary>A key with Ctrl/Alt/Shift/Win modifiers, e.g. "Ctrl+Alt+F12".</summary>
public readonly record struct Hotkey(InputKey Key, bool Ctrl, bool Alt, bool Shift, bool Win)
{
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        bool ctrl = false, alt = false, shift = false, win = false;
        InputKey key = InputKey.None;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToUpperInvariant())
            {
                case "CTRL" or "CONTROL":
                    ctrl = true;
                    break;
                case "ALT":
                    alt = true;
                    break;
                case "SHIFT":
                    shift = true;
                    break;
                case "WIN":
                    win = true;
                    break;
                default:
                    if (!key.IsNone || !KeyNames.TryParse(raw, out key) || key.IsMouse || key.IsModifier)
                    {
                        return false;
                    }

                    break;
            }
        }

        if (key.IsNone)
        {
            return false;
        }

        hotkey = new Hotkey(key, ctrl, alt, shift, win);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Ctrl)
        {
            parts.Add("Ctrl");
        }

        if (Alt)
        {
            parts.Add("Alt");
        }

        if (Shift)
        {
            parts.Add("Shift");
        }

        if (Win)
        {
            parts.Add("Win");
        }

        parts.Add(KeyNames.GetName(Key));
        return string.Join('+', parts);
    }
}
