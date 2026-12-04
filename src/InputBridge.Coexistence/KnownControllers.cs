namespace InputBridge.Coexistence;

/// <summary>VID/PID table for controllers relevant to coexistence diagnostics.</summary>
public static class KnownControllers
{
    public const ushort SonyVendorId = 0x054C;
    public const ushort MicrosoftVendorId = 0x045E;

    public const ushort DualSenseProductId = 0x0CE6;
    public const ushort DualSenseEdgeProductId = 0x0DF2;
    public const ushort DualShock4V1ProductId = 0x05C4; // also ViGEmBus' default virtual DS4 id
    public const ushort DualShock4V2ProductId = 0x09CC;
    public const ushort Xbox360ProductId = 0x028E; // also ViGEmBus' default virtual X360 id

    public static bool IsDualSense(ushort vendorId, ushort productId) =>
        vendorId == SonyVendorId && productId is DualSenseProductId or DualSenseEdgeProductId;

    public static string Describe(ushort vendorId, ushort productId) => (vendorId, productId) switch
    {
        (SonyVendorId, DualSenseProductId) => "DualSense",
        (SonyVendorId, DualSenseEdgeProductId) => "DualSense Edge",
        (SonyVendorId, DualShock4V1ProductId) => "DualShock 4 (v1)",
        (SonyVendorId, DualShock4V2ProductId) => "DualShock 4 (v2)",
        (MicrosoftVendorId, Xbox360ProductId) => "Xbox 360 Controller",
        (SonyVendorId, _) => "Sony controller",
        _ => "Game controller",
    };
}
