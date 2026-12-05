namespace InputBridge.Coexistence;

/// <summary>How a controller is attached.</summary>
public enum ControllerOrigin
{
    Unknown,

    /// <summary>Physical device on USB.</summary>
    Usb,

    /// <summary>Physical device on Bluetooth.</summary>
    Bluetooth,

    /// <summary>Virtual device created by ViGEmBus (by this or any other application).</summary>
    ViGEmVirtual,
}

/// <summary>
/// One HID game controller as observed (never opened for input) on this machine.
/// </summary>
/// <param name="VendorId">USB vendor id.</param>
/// <param name="ProductId">USB product id.</param>
/// <param name="Model">Known model name, or a generic description.</param>
/// <param name="ProductString">HID product string reported by the device/driver, if any.</param>
/// <param name="Origin">USB, Bluetooth or ViGEm virtual device.</param>
/// <param name="InstanceId">Windows device instance id of the HID node (stable per port/pairing).</param>
public sealed record GameControllerInfo(
    ushort VendorId,
    ushort ProductId,
    string Model,
    string? ProductString,
    ControllerOrigin Origin,
    string InstanceId)
{
    /// <summary>HID interface path (for opening read-only by the activity monitor).</summary>
    public string DevicePath { get; init; } = string.Empty;

    /// <summary>Input report length including the report id byte.</summary>
    public int InputReportLength { get; init; }

    public bool IsVirtual => Origin == ControllerOrigin.ViGEmVirtual;

    public bool IsDualSense => KnownControllers.IsDualSense(VendorId, ProductId);

    public override string ToString() =>
        $"{Model} [{VendorId:X4}:{ProductId:X4}] via {Origin}{(ProductString is null ? string.Empty : $" \"{ProductString}\"")}";
}
