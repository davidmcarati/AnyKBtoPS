using InputBridge.Coexistence;
using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;
using InputBridge.Profiles;

namespace InputBridge.Controllers;

/// <summary>Which input currently drives the game (spec §12.1).</summary>
public enum InputSource
{
    Disabled,
    Idle,
    KeyboardMouse,
    PhysicalController,
}

/// <summary>Immutable view of the engine for the UI. Built on demand, never on the hot path.</summary>
public sealed record EngineSnapshot
{
    public required BackendProbeResult Backend { get; init; }

    public required bool VirtualConnected { get; init; }

    public required VirtualControllerType ControllerType { get; init; }

    public required CaptureMode CaptureMode { get; init; }

    public required bool CaptureArmed { get; init; }

    public required bool CaptureEffective { get; init; }

    public required bool TargetFocused { get; init; }

    public required string ForegroundProcess { get; init; }

    public required InputSource Source { get; init; }

    public required bool PhysicalPriority { get; init; }

    public required IReadOnlyList<PhysicalPadStatus> PhysicalPads { get; init; }

    public required ControllerState Output { get; init; }

    public required string ProfileName { get; init; }

    public required IReadOnlyList<string> ActiveLayers { get; init; }

    public required bool FineControl { get; init; }

    /// <summary>Layer chosen with a select key / next-layer hotkey (0 = base only).</summary>
    public required int SelectedLayer { get; init; }

    /// <summary>Bit i set = layer i active.</summary>
    public required uint ActiveLayerMask { get; init; }

    public required int TargetRateHz { get; init; }

    public required bool HighResolutionTimer { get; init; }

    public required long Ticks { get; init; }

    public required long ReportsSubmitted { get; init; }

    public required long MissedDeadlines { get; init; }

    public required long InputEvents { get; init; }

    public required long RawMouseEvents { get; init; }

    public required long RawCountsX { get; init; }

    public required long RawCountsY { get; init; }

    public required double ProcessingP50Micros { get; init; }

    public required double ProcessingP95Micros { get; init; }

    public required double ProcessingP99Micros { get; init; }

    public required double ProcessingMaxMicros { get; init; }

    public required double InputToReportP50Micros { get; init; }

    public required double InputToReportP95Micros { get; init; }

    public required double InputToReportMaxMicros { get; init; }

    public required bool MouseSaturated { get; init; }

    public required float MouseRequestedMagnitude { get; init; }

    public required float MouseSpeed { get; init; }

    public required long ConflictFrames { get; init; }

    public required long FeedbackReports { get; init; }

    public required long DriverErrors { get; init; }

    public required string? LastError { get; init; }
}
