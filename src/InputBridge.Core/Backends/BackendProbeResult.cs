namespace InputBridge.Core.Backends;

/// <summary>Whether a backend driver can be used.</summary>
public enum BackendAvailability
{
    /// <summary>Driver found and a client connection succeeded.</summary>
    Available,

    /// <summary>The driver is not installed (or not running).</summary>
    DriverMissing,

    /// <summary>The driver is installed but too old or otherwise incompatible.</summary>
    DriverIncompatible,

    /// <summary>Anything else; see <see cref="BackendProbeResult.Message"/>.</summary>
    Error,
}

/// <summary>Outcome of <see cref="IVirtualControllerBackend.Probe"/>.</summary>
/// <param name="Availability">Overall result.</param>
/// <param name="Message">Plain-language explanation for the user.</param>
/// <param name="DriverVersion">Detected driver version, when it could be read.</param>
/// <param name="OfficialDownloadUrl">Where to get the official installer (never downloaded automatically).</param>
public sealed record BackendProbeResult(
    BackendAvailability Availability,
    string Message,
    string? DriverVersion = null,
    Uri? OfficialDownloadUrl = null)
{
    public bool IsAvailable => Availability == BackendAvailability.Available;
}

/// <summary>The backend driver is missing or cannot be used.</summary>
public sealed class BackendUnavailableException : Exception
{
    public BackendUnavailableException()
    {
    }

    public BackendUnavailableException(string message)
        : base(message)
    {
    }

    public BackendUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
