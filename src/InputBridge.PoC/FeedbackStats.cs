using System.Globalization;
using InputBridge.Core.Backends;

namespace InputBridge.PoC;

/// <summary>
/// Aggregate statistics about output reports the host (e.g. Chiaki-ng) sent to the VIRTUAL
/// controller. Used to answer "did the host route rumble/LED to the virtual pad instead of, or in
/// addition to, the DualSense?" (spec 9.6). Nothing is forwarded anywhere; nothing is written to disk.
/// </summary>
internal sealed class FeedbackStats
{
    private long _reports;
    private long _nonZeroRumble;
    private int _lastLarge;
    private int _lastSmall;
    private string _lastLightbar = "n/a";

    public void Record(VirtualControllerFeedbackEventArgs e)
    {
        Interlocked.Increment(ref _reports);
        if (e.LargeMotor != 0 || e.SmallMotor != 0)
        {
            Interlocked.Increment(ref _nonZeroRumble);
        }

        Volatile.Write(ref _lastLarge, e.LargeMotor);
        Volatile.Write(ref _lastSmall, e.SmallMotor);
        if (e.Lightbar is { } color)
        {
            Volatile.Write(ref _lastLightbar, $"#{color.Red:X2}{color.Green:X2}{color.Blue:X2}");
        }
    }

    public string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"Feedback to virtual controller: {Interlocked.Read(ref _reports)} reports, "
        + $"{Interlocked.Read(ref _nonZeroRumble)} with rumble; last motors L={Volatile.Read(ref _lastLarge)} "
        + $"S={Volatile.Read(ref _lastSmall)}; last lightbar {Volatile.Read(ref _lastLightbar)}");
}
