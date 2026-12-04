namespace InputBridge.Core.Controllers;

/// <summary>
/// What a concrete virtual controller can represent. Anything not listed here must not be
/// emulated by other means (spec 5: "Unsupported capabilities must be explicitly exposed").
/// </summary>
[Flags]
public enum ControllerCapabilities : uint
{
    None = 0,

    /// <summary>L2/R2 accept intermediate values (not just pressed/released).</summary>
    AnalogTriggers = 1u << 0,

    /// <summary>PS / Guide button.</summary>
    PsButton = 1u << 1,

    /// <summary>Touchpad click button.</summary>
    TouchpadClick = 1u << 2,

    /// <summary>Touchpad finger coordinates.</summary>
    TouchpadCoordinates = 1u << 3,

    /// <summary>Gyroscope / accelerometer data.</summary>
    MotionSensors = 1u << 4,

    /// <summary>The host can send rumble values to the virtual controller.</summary>
    RumbleFeedback = 1u << 5,

    /// <summary>The host can send light bar colors to the virtual controller.</summary>
    LightbarFeedback = 1u << 6,

    /// <summary>The host can send adaptive trigger effects to the virtual controller.</summary>
    AdaptiveTriggerFeedback = 1u << 7,
}
