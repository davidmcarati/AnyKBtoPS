using InputBridge.Core.Controllers;

namespace InputBridge.PoC;

/// <summary>
/// Scripted report sequences for Phase 0. Each sequence is a list of (state, duration) steps and
/// always ends in <see cref="ControllerState.Neutral"/>.
/// </summary>
internal static class TestSequences
{
    public static IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> Buttons()
    {
        var hold = TimeSpan.FromMilliseconds(400);
        var gap = TimeSpan.FromMilliseconds(150);
        var steps = new List<(string, ControllerState, TimeSpan)>();
        foreach (var button in new[]
                 {
                     ControllerButtons.Cross, ControllerButtons.Circle, ControllerButtons.Square,
                     ControllerButtons.Triangle, ControllerButtons.L1, ControllerButtons.R1,
                     ControllerButtons.L3, ControllerButtons.R3, ControllerButtons.Share,
                     ControllerButtons.Options, ControllerButtons.TouchpadClick,
                 })
        {
            steps.Add((button.ToString(), ControllerState.Neutral with { Buttons = button }, hold));
            steps.Add(("release", ControllerState.Neutral, gap));
        }

        return steps;
    }

    public static IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> DPad()
    {
        var hold = TimeSpan.FromMilliseconds(350);
        var steps = new List<(string, ControllerState, TimeSpan)>();
        foreach (var direction in Enum.GetValues<DPadDirection>().Where(d => d != DPadDirection.None))
        {
            steps.Add(($"D-pad {direction}", ControllerState.Neutral with { DPad = direction }, hold));
        }

        steps.Add(("release", ControllerState.Neutral, TimeSpan.Zero));
        return steps;
    }

    /// <summary>L2 then R2 through 0/10/25/50/75/90/100 %, held long enough to read on a tester.</summary>
    public static IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> Triggers()
    {
        float[] levels = [0.10f, 0.25f, 0.50f, 0.75f, 0.90f, 1.00f];
        var hold = TimeSpan.FromMilliseconds(900);
        var steps = new List<(string, ControllerState, TimeSpan)>();
        foreach (var level in levels)
        {
            steps.Add(($"L2 {level:P0}", ControllerState.Neutral with { LeftTrigger = level }, hold));
        }

        steps.Add(("release", ControllerState.Neutral, TimeSpan.FromMilliseconds(300)));
        foreach (var level in levels)
        {
            steps.Add(($"R2 {level:P0}", ControllerState.Neutral with { RightTrigger = level }, hold));
        }

        steps.Add(("release", ControllerState.Neutral, TimeSpan.Zero));
        return steps;
    }

    /// <summary>Full-deflection circle on one stick (~3 s), in 10 ms steps.</summary>
    public static IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> StickCircle(bool right)
    {
        const int steps = 300;
        var label = right ? "right stick circle" : "left stick circle";
        var result = new List<(string, ControllerState, TimeSpan)>(steps + 1);
        for (var i = 0; i < steps; i++)
        {
            var angle = 2 * MathF.PI * i / steps;
            var position = StickPosition.Create(MathF.Cos(angle), MathF.Sin(angle));
            var state = right
                ? ControllerState.Neutral with { RightStick = position }
                : ControllerState.Neutral with { LeftStick = position };
            result.Add((i == 0 ? label : string.Empty, state, TimeSpan.FromMilliseconds(10)));
        }

        result.Add(("release", ControllerState.Neutral, TimeSpan.Zero));
        return result;
    }
}
