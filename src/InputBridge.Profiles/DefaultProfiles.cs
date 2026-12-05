using InputBridge.Analog;

namespace InputBridge.Profiles;

/// <summary>
/// Built-in profiles. The GTA VI layout follows the game's default PS5 scheme as described by
/// community guides (not an official Rockstar list) mapped to common PC keys.
/// </summary>
public static class DefaultProfiles
{
    public const string GtaSixId = "builtin0gta6";
    public const string GtaFiveId = "builtin0gta5";
    public const string GenericId = "builtin0generic";

    public static IReadOnlyList<Profile> All() => [GtaSix(), GtaFive(), Generic()];

    public static Profile? ById(string id) => id switch
    {
        GtaSixId => GtaSix(),
        GtaFiveId => GtaFive(),
        GenericId => Generic(),
        _ => null,
    };

    /// <summary>
    /// GTA VI on PS5 (default control scheme as documented by community guides, December 2026),
    /// mapped to familiar PC keys: Shift = run (L3), Space = jump (Cross), E = interact (Triangle),
    /// C = crouch (Circle), F = melee (Square), Q = cover (R1), Tab = holster / hold for weapon
    /// wheel (L1), CapsLock = Focus (L3 + R3), M = map (touchpad).
    /// </summary>
    public static Profile GtaSix()
    {
        var onFoot = new MappingLayer
        {
            Name = "On Foot",
            SelectKey = "1",
            Mouse = GtaMouse(),
            Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.45f },
            Bindings =
            [
                .. WasdTo(ControllerAction.LeftStickUp),
                B("LeftShift", ControllerAction.L3),         // run / sprint (tap again)
                B("Space", ControllerAction.Cross),          // jump / climb
                B("C", ControllerAction.Circle),             // crouch (hold: rest / lean)
                B("E", ControllerAction.Triangle),           // interact / enter vehicle
                B("F", ControllerAction.Square),             // melee
                B("Q", ControllerAction.R1),                 // cover (hold: quick throw)
                B("Tab", ControllerAction.L1),               // holster (hold: weapon wheel)
                B("MouseRight", ControllerAction.L2),        // aim
                B("MouseLeft", ControllerAction.R2),         // shoot
                B("MouseLeft", ControllerAction.R2, 0.5f, "Alt"),
                B("MouseLeft", ControllerAction.R2, 0.25f, "Ctrl"),
                B("MouseLeft", ControllerAction.R2, 0.75f, "Alt", "Ctrl"),
                B("MouseMiddle", ControllerAction.R3),       // look behind / zoom
                B("V", ControllerAction.R3),
                B("CapsLock", ControllerAction.L3),          // Focus = L3 + R3
                B("CapsLock", ControllerAction.R3),
                B("M", ControllerAction.TouchpadClick),      // map
                B("Escape", ControllerAction.Options),       // pause
                B("Backquote", ControllerAction.Share),      // create (screenshot)
                B("Home", ControllerAction.Ps),
                B("Up", ControllerAction.DPadUp),            // phone
                B("Right", ControllerAction.DPadRight),      // hold: partner menu / detonate
                B("Down", ControllerAction.DPadDown),        // objective
                B("Left", ControllerAction.DPadLeft),        // switch shoulder
                B("X", ControllerAction.DPadLeft),
            ],
        };

        var aiming = new MappingLayer
        {
            Name = "Aiming",
            HoldKey = "MouseRight",
            Mouse = GtaMouse(multiplier: 0.6f, smoothing: 0.35f),
            Bindings =
            [
                B("WheelUp", ControllerAction.DPadUp),       // scope zoom in
                B("WheelDown", ControllerAction.DPadDown),   // scope zoom out
            ],
        };

        var sniper = new MappingLayer
        {
            Name = "Sniper Aiming",
            SelectKey = "3",
            Mouse = GtaMouse(multiplier: 0.35f, exponent: 1.4f, smoothing: 0.45f),
        };

        var driving = new MappingLayer
        {
            Name = "Driving",
            SelectKey = "2",
            Mouse = GtaMouse(fullDeflection: 3f),
            Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.4f, RampMs = 140f },
            Bindings =
            [
                Progressive("W", ControllerAction.R2, 300f),  // throttle
                B("W", ControllerAction.R2, 0.5f, "Alt"),     // gentle throttle
                Progressive("S", ControllerAction.L2, 250f),  // brake / reverse
                B("A", ControllerAction.LeftStickLeft),
                B("D", ControllerAction.LeftStickRight),
                B("Space", ControllerAction.Cross),           // handbrake
                B("E", ControllerAction.Triangle),            // exit vehicle
                B("LeftShift", ControllerAction.L3),          // horn / nitrous
                B("H", ControllerAction.Circle),              // headlights
                B("MouseLeft", ControllerAction.R1),          // drive-by fire
                B("MouseRight", ControllerAction.L1),         // vehicle weapon / sidearm
                B("C", ControllerAction.R3),                  // look behind
                B("R", ControllerAction.DPadLeft),            // radio (hold)
                B("Q", ControllerAction.L1),                  // previous station
            ],
        };

        var miniGames = new MappingLayer
        {
            Name = "Mini-Games",
            SelectKey = "4",
            Mouse = GtaMouse(fullDeflection: 3f),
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
            SelectKey = "5",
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

        var fine = new MappingLayer
        {
            Name = "Fine Trigger",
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

        return new Profile
        {
            Id = GtaSixId,
            Name = "GTA VI",
            DefaultsRevision = 3,
            Layers = [onFoot, aiming, sniper, driving, miniGames, menu, fine],
        };
    }

    /// <summary>
    /// GTA V (PS4/PS5 controls as commonly documented; verify in game) on the same PC-style keys as
    /// GTA VI where the action is the same: Shift sprint, Space jump, E enter vehicle, R reload,
    /// Q cover, Tab weapon wheel, C stealth, CapsLock special ability.
    /// </summary>
    public static Profile GtaFive()
    {
        var onFoot = new MappingLayer
        {
            Name = "On Foot",
            SelectKey = "1",
            Mouse = GtaMouse(),
            Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.45f },
            Bindings =
            [
                .. WasdTo(ControllerAction.LeftStickUp),
                B("LeftShift", ControllerAction.Cross),      // sprint (tap)
                B("Space", ControllerAction.Square),         // jump
                B("E", ControllerAction.Triangle),           // enter vehicle
                B("R", ControllerAction.Circle),             // reload / light melee
                B("Q", ControllerAction.R1),                 // cover
                B("Tab", ControllerAction.L1),               // weapon wheel
                B("C", ControllerAction.L3),                 // stealth
                B("V", ControllerAction.R3),                 // look behind
                B("MouseMiddle", ControllerAction.R3),
                B("CapsLock", ControllerAction.L3),          // special ability = L3 + R3
                B("CapsLock", ControllerAction.R3),
                B("MouseRight", ControllerAction.L2),
                B("MouseLeft", ControllerAction.R2),
                B("MouseLeft", ControllerAction.R2, 0.5f, "Alt"),
                B("MouseLeft", ControllerAction.R2, 0.25f, "Ctrl"),
                B("MouseLeft", ControllerAction.R2, 0.75f, "Alt", "Ctrl"),
                B("M", ControllerAction.TouchpadClick),
                B("Escape", ControllerAction.Options),
                B("Backquote", ControllerAction.Share),
                B("Home", ControllerAction.Ps),
                B("Up", ControllerAction.DPadUp),            // phone
                B("Down", ControllerAction.DPadDown),        // character switch (hold)
                B("Left", ControllerAction.DPadLeft),
                B("Right", ControllerAction.DPadRight),
                B("WheelUp", ControllerAction.DPadRight),
                B("WheelDown", ControllerAction.DPadLeft),
            ],
        };

        var aiming = new MappingLayer
        {
            Name = "Aiming",
            HoldKey = "MouseRight",
            Mouse = GtaMouse(multiplier: 0.6f, smoothing: 0.35f),
        };

        var driving = new MappingLayer
        {
            Name = "Driving",
            SelectKey = "2",
            Mouse = GtaMouse(fullDeflection: 3f),
            Movement = new MovementSettings { SlowModifier = "LeftAlt", SlowMagnitude = 0.4f, RampMs = 140f },
            Bindings =
            [
                Progressive("W", ControllerAction.R2, 300f),
                B("W", ControllerAction.R2, 0.5f, "Alt"),
                Progressive("S", ControllerAction.L2, 250f),
                B("A", ControllerAction.LeftStickLeft),
                B("D", ControllerAction.LeftStickRight),
                B("Space", ControllerAction.R1),              // handbrake
                B("E", ControllerAction.Triangle),            // exit vehicle
                B("LeftShift", ControllerAction.L3),          // horn
                B("H", ControllerAction.Circle),              // headlights (tap)
                B("MouseLeft", ControllerAction.R2),
                B("MouseRight", ControllerAction.L1),         // drive-by aim
                B("C", ControllerAction.R3),                  // look behind
                B("Q", ControllerAction.DPadLeft),            // radio
            ],
        };

        var menu = new MappingLayer
        {
            Name = "Menu Navigation",
            SelectKey = "5",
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

        var fine = Generic().Layers[^1];
        return new Profile
        {
            Id = GtaFiveId,
            Name = "GTA V",
            DefaultsRevision = 1,
            Layers = [onFoot, aiming, driving, menu, fine],
        };
    }
    /// <summary>Mouse settings tuned by the owner in the first PS5 test (full deflection ~2.2 in/s, anti-deadzone ~0.19).</summary>
    private static MouseSettings GtaMouse(float multiplier = 1f, float exponent = 1.25f, float fullDeflection = 2.2f, float smoothing = 0f) => new()
    {
        Smoothing = smoothing,
        FullDeflectionSpeed = fullDeflection,
        AntiDeadzone = 0.19f,
        Multiplier = multiplier,
        WindowMs = 12f,
        Curve = new CurveSpec { Kind = CurveKind.Power, Exponent = exponent },
    };
    /// <summary>Minimal general-purpose layout for any third-person game.</summary>
    public static Profile Generic()
    {
        return new Profile
        {
            Id = GenericId,
            Name = "Generic",
            DefaultsRevision = 2,
            Layers =
            [
                new MappingLayer
                {
                    Name = "Base",
                    SelectKey = "1",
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
                    Name = "Fine Trigger",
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
