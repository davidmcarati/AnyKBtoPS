using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using InputBridge.Coexistence.Native;
using static InputBridge.Coexistence.Native.NativeMethods;

namespace InputBridge.Coexistence;

/// <summary>
/// Lists HID game controllers (usage page Generic Desktop, usage Joystick or Gamepad) currently
/// present. Each device is opened with <b>zero access rights and full sharing</b>, which only
/// allows querying attributes. This cannot consume, block or modify controller input or feedback,
/// and does not conflict with Chiaki-ng/SDL opening the same device.
/// </summary>
[SupportedOSPlatform("windows")]
public static class HidControllerEnumerator
{
    private const ushort GenericDesktopPage = 0x01;
    private const ushort JoystickUsage = 0x04;
    private const ushort GamepadUsage = 0x05;
    private const int HIDP_STATUS_SUCCESS = 0x00110000;

    public static IReadOnlyList<GameControllerInfo> Enumerate()
    {
        HidD_GetHidGuid(out var hidGuid);
        var set = SetupDiGetClassDevs(hidGuid, 0, 0, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == -1)
        {
            throw new InvalidOperationException($"SetupDiGetClassDevs failed: {Marshal.GetLastPInvokeError()}");
        }

        var result = new List<GameControllerInfo>();
        try
        {
            for (uint index = 0; ; index++)
            {
                var iface = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
                if (!SetupDiEnumDeviceInterfaces(set, 0, hidGuid, index, ref iface))
                {
                    if (Marshal.GetLastPInvokeError() == ERROR_NO_MORE_ITEMS)
                    {
                        break;
                    }

                    continue;
                }

                if (TryDescribe(set, ref iface) is { } info)
                {
                    result.Add(info);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return result;
    }

    private static GameControllerInfo? TryDescribe(nint set, ref SP_DEVICE_INTERFACE_DATA iface)
    {
        var devInfo = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
        _ = SetupDiGetDeviceInterfaceDetail(set, ref iface, 0, 0, out var required, ref devInfo);
        if (required == 0)
        {
            return null;
        }

        var detail = Marshal.AllocHGlobal((int)required);
        string path;
        try
        {
            // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize is 8 on x64 (4 on x86); the path follows the DWORD.
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetail(set, ref iface, detail, required, out _, ref devInfo))
            {
                return null;
            }

            path = Marshal.PtrToStringUni(detail + 4) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }

        // desiredAccess = 0: query-only handle. No read/write access to the device.
        using var handle = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING, 0, 0);
        if (handle.IsInvalid)
        {
            return null;
        }

        if (!IsGameController(handle, out var inputReportLength))
        {
            return null;
        }

        var attributes = new HIDD_ATTRIBUTES { Size = (uint)Marshal.SizeOf<HIDD_ATTRIBUTES>() };
        if (!HidD_GetAttributes(handle, ref attributes))
        {
            return null;
        }

        var ancestry = ReadAncestry(devInfo.DevInst);
        return new GameControllerInfo(
            attributes.VendorID,
            attributes.ProductID,
            KnownControllers.Describe(attributes.VendorID, attributes.ProductID),
            ReadProductString(handle),
            ControllerOriginClassifier.Classify(ancestry),
            ancestry.Count > 0 ? ancestry[0].DeviceId : string.Empty)
        {
            DevicePath = path,
            InputReportLength = inputReportLength,
        };
    }

    private static bool IsGameController(Microsoft.Win32.SafeHandles.SafeFileHandle handle, out int inputReportLength)
    {
        inputReportLength = 0;
        if (!HidD_GetPreparsedData(handle, out var preparsed))
        {
            return false;
        }

        try
        {
            var ok = HidP_GetCaps(preparsed, out var caps) == HIDP_STATUS_SUCCESS
                && caps.UsagePage == GenericDesktopPage
                && caps.Usage is JoystickUsage or GamepadUsage;
            inputReportLength = caps.InputReportByteLength;
            return ok;
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
    }

    private static unsafe string? ReadProductString(Microsoft.Win32.SafeHandles.SafeFileHandle handle)
    {
        const int chars = 127; // HID spec limit is 126 wide chars + terminator
        var buffer = stackalloc char[chars];
        if (!HidD_GetProductString(handle, buffer, chars * sizeof(char)))
        {
            return null;
        }

        var text = new string(buffer).Trim();
        return text.Length == 0 ? null : text;
    }

    private static List<(string DeviceId, string? Service)> ReadAncestry(uint devInst)
    {
        var chain = new List<(string, string?)>();
        var current = devInst;
        for (var depth = 0; depth < 16; depth++)
        {
            var id = ReadDeviceId(current);
            if (id is null)
            {
                break;
            }

            chain.Add((id, ReadService(current)));
            if (CM_Get_Parent(out var parent, current, 0) != CR_SUCCESS)
            {
                break;
            }

            current = parent;
        }

        return chain;
    }

    private static unsafe string? ReadDeviceId(uint devInst)
    {
        var buffer = stackalloc char[MAX_DEVICE_ID_LEN + 1];
        return CM_Get_Device_ID(devInst, buffer, MAX_DEVICE_ID_LEN + 1, 0) == CR_SUCCESS
            ? new string(buffer)
            : null;
    }

    private static unsafe string? ReadService(uint devInst)
    {
        const int chars = 256;
        var buffer = stackalloc char[chars];
        var length = (uint)(chars * sizeof(char));
        return CM_Get_DevNode_Registry_Property(devInst, CM_DRP_SERVICE, out _, buffer, ref length, 0) == CR_SUCCESS
            ? new string(buffer)
            : null;
    }
}
