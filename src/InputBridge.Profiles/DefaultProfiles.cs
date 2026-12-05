using InputBridge.Analog;

namespace InputBridge.Profiles;

/// <summary>
/// Built-in profiles. The GTA VI layout is provisional: it follows the GTA V PlayStation control
/// scheme until it is calibrated against GTA VI itself (docs/CALIBRATION.md).
/// </summary>
public static class DefaultProfiles
{
    public const string GtaSixId = "builtin0gta6";
    public const string GenericId = "builtin0generic";

    public static IReadOnlyList<Profile> All() => [GtaSix(), Generic()];

    public static Profile? ById(string id) => id switch
    {
        GtaSixId => GtaSix(),
        GenericId => Generic(),
        _ => null,
    };

    /// <summary>Third-person action game, provisional GTA VI layout (7 layers, spec §10).</summary>
    public static Profile GtaSix()
    {
        var onFoot = new MappingLayer
        {
            Name = "On Foot",
            Mouse = new MouseSettings { FullDeflectionSpeed = 4f, AntiDeadzone = 0.12f, Curve = new CurveSpec { Kind = CurveKind.Power, Exponent = 1.25f } },
            Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.45f },
            Bindings =
            [
                .. WasdTo(ControllerAction.LeftStickUp),
                B("MouseLeft", ControllerAction.R2),
                B("MouseLeft", ControllerAction.R2, 0.5f, "Alt"),
                B("MouseLeft", ControllerAction.R2, 0.25f, "Ctrl"),
                B("MouseLeft", ControllerAction.R2, 0.75f, "Alt", "Ctrl"),
                B("MouseRight", ControllerAction.L2),
                B("LeftShift", ControllerAction.Cross),
                B("Space", ControllerAction.Square),
                B("F", ControllerAction.Triangle),
                B("R", ControllerAction.Circle),
                B("Q", ControllerAction.R1),
                B("Tab", ControllerAction.L1),
                B("C", ControllerAction.L3),
                B("V", ControllerAction.R3),

                // Special ability (GTA V: L3 + R3 together). One key, two buttons.
                B("E", ControllerAction.L3),
                B("E", ControllerAction.R3),
                B("Escape", ControllerAction.Options),
                B("M", ControllerAction.TouchpadClick),
                B("Backspace", ControllerAction.Share),
                B("Home", ControllerAction.Ps),
                B("Up", ControllerAction.DPadUp),
                B("Down", ControllerAction.DPadDown),
                B("Left", ControllerAction.DPadLeft),
                B("Right", ControllerAction.DPadRight),
                B("1", ControllerAction.DPadUp),
                B("2", ControllerAction.DPadRight),
                B("3", ControllerAction.DPadDown),
                B("4", ControllerAction.DPadLeft),
                B("WheelUp", ControllerAction.DPadRight),
                B("WheelDown", ControllerAction.DPadLeft),
            ],
        };

        var aiming = new MappingLayer
        {
            Name = "Aiming",
            HoldKey = "MouseRight",
            Mouse = new MouseSettings { FullDeflectionSpeed = 4f, Multiplier = 0.6f, AntiDeadzone = 0.12f, Curve = new CurveSpec { Kind = CurveKind.Power, Exponent = 1.25f } },
        };

        var sniper = new MappingLayer
        {
            Name = "Sniper Aiming",
            ToggleKey = "Z",
            Mouse = new MouseSettings { FullDeflectionSpeed = 4f, Multiplier = 0.35f, AntiDeadzone = 0.12f, Curve = new CurveSpec { Kind = CurveKind.Power, Exponent = 1.4f } },
        };

        var driving = new MappingLayer
        {
            Name = "Driving",
            ToggleKey = "F6",
            Mouse = new MouseSettings { FullDeflectionSpeed = 5f, AntiDeadzone = 0.1f },
            Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.4f, RampMs = 140f },
            Bindings =
            [
                Progressive("W", ControllerAction.R2, 350f),
                Progressive("S", ControllerAction.L2, 250f),
                B("W", ControllerAction.R2, 0.5f, "Ctrl"),
                B("A", ControllerAction.LeftStickLeft),
                B("D", ControllerAction.LeftStickRight),
                B("Space", ControllerAction.R1),
                B("F", ControllerAction.Triangle),
                B("E", ControllerAction.L3),
                B("H", ControllerAction.Circle),
                B("MouseLeft", ControllerAction.R2),
                B("MouseRight", ControllerAction.L1),
            ],
        };

        var fine = new MappingLayer
        {
            Name = "Fine Analog Control",
            IsFineControl = true,
            Bindings =
            [
                new Binding { Input = "WheelUp", Action = ControllerAction.R2, Mode = AnalogMode.Incremental, Step = 0.05f },
                new Binding { Input = "WheelDown", Action = ControllerAction.R2, Mode = AnalogMode.Incremental, Step = -0.05f },
                B("LeftShift", ControllerAction.R2, 0.5f),
                B("LeftCtrl", ControllerAction.R2, 0.25f),
                new Binding { Input = "Space", Action = ControllerAction.R2, Mode = AnalogMode.Reset },
                new Binding { Input = "E", Action = ControllerAction.L2, Mode = AnalogMode.Incremental, Step = 0.05f },
                new Binding { Input = "Q", Action = ControllerAction.L2, Mode = AnalogMode.Incremental, Step = -0.05f },
                new Binding { Input = "X", Action = ControllerAction.L2, Mode = AnalogMode.Reset },
            ],
        };

        var miniGames = new MappingLayer
        {
            Name = "Mini-Games",
            ToggleKey = "F7",
            Mouse = new MouseSettings { FullDeflectionSpeed = 3f, AntiDeadzone = 0.08f },
            Bindings =
            [
                Progressive("MouseLeft", ControllerAction.R2, 800f),
                Progressive("MouseRight", ControllerAction.L2, 800f),
                new Binding { Input = "T", Action = ControllerAction.R2, Mode = AnalogMode.Toggle, ToggleValues = [0f, 0.25f, 0.5f, 0.75f, 1f] },
                B("Space", ControllerAction.Cross),
            ],
        };

        var menu = new MappingLayer
        {
            Name = "Menu Navigation",
            ToggleKey = "F5",
            Mouse = new MouseSettings { Target = MouseTarget.LeftStick, FullDeflectionSpeed = 6f, AntiDeadzone = 0.1f },
            Bindings =
            [
                B("W", ControllerAction.DPadUp),
                B("S", ControllerAction.DPadDown),
                B("A", ControllerAction.DPadLeft),
                B("D", ControllerAction.DPadRight),
                B("Enter", ControllerAction.Cross),
                B("MouseLeft", ControllerAction.Cross),
                B("Backspace", ControllerAction.Circle),
                B("MouseRight", ControllerAction.Circle),
                B("Q", ControllerAction.L1),
                B("E", ControllerAction.R1),
            ],
        };

        return new Profile
        {
            Id = GtaSixId,
            Name = "GTA VI (provisional)",
            Layers = [onFoot, aiming, sniper, driving, miniGames, menu, fine],
        };
    }

    /// <summary>Minimal general-purpose layout for any third-person game.</summary>
    public static Profile Generic()
    {
        return new Profile
        {
            Id = GenericId,
            Name = "Generic third-person",
            Layers =
            [
                new MappingLayer
                {
                    Name = "Base",
                    Mouse = new MouseSettings(),
                    Movement = new MovementSettings(),
                    Bindings =
                    [
                        .. WasdTo(ControllerAction.LeftStickUp),
                        B("MouseLeft", ControllerAction.R2),
                        B("MouseRight", ControllerAction.L2),
                        B("Space", ControllerAction.Cross),
                        B("LeftShift", ControllerAction.L3),
                        B("E", ControllerAction.Triangle),
                        B("R", ControllerAction.Square),
                        B("Q", ControllerAction.Circle),
                        B("Tab", ControllerAction.L1),
                        B("G", ControllerAction.R1),
                        B("V", ControllerAction.R3),
                        B("Escape", ControllerAction.Options),
                        B("M", ControllerAction.TouchpadClick),
                        B("Up", ControllerAction.DPadUp),
                        B("Down", ControllerAction.DPadDown),
                        B("Left", ControllerAction.DPadLeft),
                        B("Right", ControllerAction.DPadRight),
                    ],
                },
                new MappingLayer
                {
                    Name = "Fine Analog Control",
                    IsFineControl = true,
                    Bindings =
                    [
                        new Binding { Input = "WheelUp", Action = ControllerAction.R2, Mode = AnalogMode.Incremental, Step = 0.05f },
                        new Binding { Input = "WheelDown", Action = ControllerAction.R2, Mode = AnalogMode.Incremental, Step = -0.05f },
                        B("LeftShift", ControllerAction.R2, 0.5f),
                        B("LeftCtrl", ControllerAction.R2, 0.25f),
                        new Binding { Input = "Space", Action = ControllerAction.R2, Mode = AnalogMode.Reset },
                    ],
                },
            ],
        };
    }

    private static Binding[] WasdTo(ControllerAction up) =>
    [
        B("W", up),
        B("S", up + 1),
        B("A", up + 2),
        B("D", up + 3),
    ];

    private static Binding B(string input, ControllerAction action, float value = 1f, params string[] modifiers) =>
        new() { Input = input, Action = action, Value = value, Modifiers = [.. modifiers] };

    private static Binding Progressive(string input, ControllerAction action, float riseMs) =>
        new() { Input = input, Action = action, Mode = AnalogMode.Progressive, RiseMs = riseMs, ReleaseMs = 120f };
}
