using InputBridge.Coexistence;

namespace InputBridge.UnitTests;

public class ControllerOriginClassifierTests
{
    [Fact]
    public void ViGEm_ancestor_marks_virtual_even_with_sony_ids()
    {
        var origin = ControllerOriginClassifier.Classify(
        [
            (@"HID\VID_054C&PID_05C4\7&1A2B&0&0000", "HidUsb"),
            (@"USB\VID_054C&PID_05C4\1&2D595CA7&0&01", null),
            (@"ROOT\SYSTEM\0001", "ViGEmBus"),
            (@"HTREE\ROOT\0", null),
        ]);

        Assert.Equal(ControllerOrigin.ViGEmVirtual, origin);
    }

    [Fact]
    public void Usb_dualsense_is_physical_usb()
    {
        var origin = ControllerOriginClassifier.Classify(
        [
            (@"HID\VID_054C&PID_0CE6&MI_03\8&ABC&0&0000", "HidUsb"),
            (@"USB\VID_054C&PID_0CE6&MI_03\7&123&0&0003", "usbaudio"),
            (@"USB\VID_054C&PID_0CE6\5&XYZ&0&1", "usbccgp"),
            (@"USB\ROOT_HUB30\4&1&0&0", "USBHUB3"),
        ]);

        Assert.Equal(ControllerOrigin.Usb, origin);
    }

    [Fact]
    public void Bluetooth_dualsense_is_physical_bluetooth()
    {
        var origin = ControllerOriginClassifier.Classify(
        [
            (@"HID\{00001124-0000-1000-8000-00805F9B34FB}_VID&0002054C_PID&0CE6\9&1&0&0000", "HidBth"),
            (@"BTHENUM\{00001124-0000-1000-8000-00805F9B34FB}_VID&0002054C_PID&0CE6\8&2&0&AABBCCDDEEFF_C00000000", "HidBth"),
            (@"USB\VID_8087&PID_0033\5&1&0&10", "BTHUSB"),
        ]);

        Assert.Equal(ControllerOrigin.Bluetooth, origin);
    }

    [Fact]
    public void Service_name_comparison_is_case_insensitive()
    {
        Assert.Equal(
            ControllerOrigin.ViGEmVirtual,
            ControllerOriginClassifier.Classify([(@"ROOT\SYSTEM\0002", "vigembus")]));
    }

    [Fact]
    public void Empty_ancestry_is_unknown() =>
        Assert.Equal(ControllerOrigin.Unknown, ControllerOriginClassifier.Classify([]));

    [Theory]
    [InlineData(0x054C, 0x0CE6, true)]
    [InlineData(0x054C, 0x0DF2, true)]
    [InlineData(0x054C, 0x05C4, false)]
    [InlineData(0x045E, 0x0CE6, false)]
    public void DualSense_detection_by_vid_pid(int vid, int pid, bool expected) =>
        Assert.Equal(expected, KnownControllers.IsDualSense((ushort)vid, (ushort)pid));
}
