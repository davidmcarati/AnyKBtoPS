namespace InputBridge.Core.Controllers;

/// <summary>
/// Digital buttons of a logical (backend-independent) controller, named after the PlayStation layout.
/// Backends translate these to their own report format; see <see cref="ControllerCapabilities"/>
/// for which ones a given virtual controller can actually expose.
/// </summary>
[Flags]
public enum ControllerButtons : uint
{
    None = 0,
    Cross = 1u << 0,
    Circle = 1u << 1,
    Square = 1u << 2,
    Triangle = 1u << 3,
    L1 = 1u << 4,
    R1 = 1u << 5,
    L3 = 1u << 6,
    R3 = 1u << 7,
    Options = 1u << 8,
    Share = 1u << 9,

    /// <summary>PS button (Guide on Xbox 360). Requires <see cref="ControllerCapabilities.PsButton"/>.</summary>
    Ps = 1u << 10,

    /// <summary>Touchpad click. Requires <see cref="ControllerCapabilities.TouchpadClick"/>.</summary>
    TouchpadClick = 1u << 11,

    /// <summary>Buttons every supported virtual controller type can represent.</summary>
    Standard = Cross | Circle | Square | Triangle | L1 | R1 | L3 | R3 | Options | Share,
}
