namespace InputBridge.Core.Controllers;

/// <summary>Kind of virtual device a backend creates.</summary>
public enum VirtualControllerType
{
    /// <summary>Sony DualShock 4 (primary target, spec 5).</summary>
    DualShock4,

    /// <summary>Microsoft Xbox 360 (fallback target, spec 5).</summary>
    Xbox360,
}
