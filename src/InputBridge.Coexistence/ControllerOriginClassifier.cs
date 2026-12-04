namespace InputBridge.Coexistence;

/// <summary>
/// Pure classification of a device from its PnP ancestry, kept separate from the Win32 calls so it
/// can be unit-tested. A device is ViGEm-virtual when any ancestor is served by the "ViGEmBus"
/// driver service (backend-specific identification, spec 9.5). VID/PID alone is NOT used for this,
/// because the virtual DS4 deliberately uses a real Sony VID/PID.
/// </summary>
public static class ControllerOriginClassifier
{
    public const string ViGEmBusServiceName = "ViGEmBus";

    /// <param name="ancestry">Device ids and services from the HID node up to the root.</param>
    public static ControllerOrigin Classify(IEnumerable<(string DeviceId, string? Service)> ancestry)
    {
        ArgumentNullException.ThrowIfNull(ancestry);

        var sawBluetooth = false;
        var sawUsb = false;
        foreach (var (deviceId, service) in ancestry)
        {
            if (string.Equals(service, ViGEmBusServiceName, StringComparison.OrdinalIgnoreCase))
            {
                return ControllerOrigin.ViGEmVirtual;
            }

            if (deviceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase)
                || deviceId.Contains("{00001124-0000-1000-8000-00805F9B34FB}", StringComparison.OrdinalIgnoreCase))
            {
                sawBluetooth = true;
            }
            else if (deviceId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase))
            {
                sawUsb = true;
            }
        }

        return sawBluetooth ? ControllerOrigin.Bluetooth
            : sawUsb ? ControllerOrigin.Usb
            : ControllerOrigin.Unknown;
    }
}
