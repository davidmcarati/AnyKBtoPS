using InputBridge.Core.Controllers;

namespace InputBridge.Core.Backends;

/// <summary>
/// A driver/library that can create virtual controllers (ViGEmBus today; replaceable, spec 3).
/// Implementations must never install drivers, elevate privileges or touch physical devices.
/// </summary>
public interface IVirtualControllerBackend : IDisposable
{
    /// <summary>Stable identifier, e.g. "vigem".</summary>
    string Id { get; }

    /// <summary>Human-readable name for diagnostics.</summary>
    string DisplayName { get; }

    /// <summary>Controller types this backend can create.</summary>
    IReadOnlyList<VirtualControllerType> SupportedTypes { get; }

    /// <summary>
    /// Checks whether the backend's driver is present and usable. Must be side-effect free:
    /// it may open a handle to the driver but must not create devices or change system state.
    /// </summary>
    BackendProbeResult Probe();

    /// <summary>Creates a disconnected virtual controller of the given type.</summary>
    /// <exception cref="NotSupportedException">The type is not in <see cref="SupportedTypes"/>.</exception>
    /// <exception cref="BackendUnavailableException">The driver is missing or unusable.</exception>
    IVirtualController CreateController(VirtualControllerType type);
}
