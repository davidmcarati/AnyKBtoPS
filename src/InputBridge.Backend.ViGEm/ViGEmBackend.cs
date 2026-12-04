using System.Diagnostics;
using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;
using Microsoft.Win32;
using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Exceptions;

namespace InputBridge.Backend.ViGEm;

/// <summary>
/// Virtual controller backend on top of ViGEmBus (kernel bus driver) and ViGEm.NET (user-mode client).
/// The driver must be installed by the user with the official installer; this class never installs,
/// updates or configures anything. It only opens a client handle to the existing bus.
/// </summary>
public sealed class ViGEmBackend : IVirtualControllerBackend
{
    /// <summary>Official, final ViGEmBus release (upstream project is retired).</summary>
    public static readonly Uri OfficialDownloadUrl = new("https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0");

    private const string ServiceRegistryKey = @"SYSTEM\CurrentControlSet\Services\ViGEmBus";

    private static readonly VirtualControllerType[] Types = [VirtualControllerType.DualShock4, VirtualControllerType.Xbox360];

    private readonly Lock _gate = new();
    private ViGEmClient? _client;
    private bool _disposed;

    public string Id => "vigem";

    public string DisplayName => "ViGEmBus";

    public IReadOnlyList<VirtualControllerType> SupportedTypes => Types;

    public BackendProbeResult Probe()
    {
        var version = ReadDriverVersion();
        try
        {
            _ = GetClient();
            return new BackendProbeResult(
                BackendAvailability.Available,
                "ViGEmBus is installed and accepted a client connection.",
                version,
                OfficialDownloadUrl);
        }
        catch (BackendUnavailableException ex)
        {
            var availability = ex.InnerException is VigemBusVersionMismatchException
                ? BackendAvailability.DriverIncompatible
                : BackendAvailability.DriverMissing;
            return new BackendProbeResult(availability, ex.Message, version, OfficialDownloadUrl);
        }
    }

    public IVirtualController CreateController(VirtualControllerType type)
    {
        var client = GetClient();
        return type switch
        {
            VirtualControllerType.DualShock4 => new ViGEmDualShock4Controller(client.CreateDualShock4Controller()),
            VirtualControllerType.Xbox360 => new ViGEmXbox360Controller(client.CreateXbox360Controller()),
            _ => throw new NotSupportedException($"ViGEm backend cannot create {type}."),
        };
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _client?.Dispose();
            _client = null;
        }
    }

    /// <summary>
    /// Reads the installed driver file version, read-only: the service's ImagePath from the
    /// registry, then the file version of that .sys file. Returns null when not installed.
    /// </summary>
    private static string? ReadDriverVersion()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(ServiceRegistryKey, writable: false);
            if (key?.GetValue("ImagePath") is not string imagePath)
            {
                return null;
            }

            var path = ResolveDriverPath(imagePath);
            return path is not null && File.Exists(path)
                ? FileVersionInfo.GetVersionInfo(path).FileVersion
                : null;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }

    private static string? ResolveDriverPath(string imagePath)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        const string systemRootPrefix = @"\SystemRoot\";
        if (imagePath.StartsWith(systemRootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(windows, imagePath[systemRootPrefix.Length..]);
        }

        if (imagePath.StartsWith(@"system32\", StringComparison.OrdinalIgnoreCase))
        {
            return Path.Combine(windows, imagePath);
        }

        return imagePath.StartsWith(@"\??\", StringComparison.Ordinal) ? imagePath[4..] : imagePath;
    }

    private ViGEmClient GetClient()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_client is not null)
            {
                return _client;
            }

            try
            {
                _client = new ViGEmClient();
                return _client;
            }
            catch (VigemBusNotFoundException ex)
            {
                throw new BackendUnavailableException(
                    $"ViGEmBus driver not found. Install it yourself from the official release page: {OfficialDownloadUrl}",
                    ex);
            }
            catch (VigemBusVersionMismatchException ex)
            {
                throw new BackendUnavailableException(
                    $"Installed ViGEmBus version is not compatible with this client. Official release: {OfficialDownloadUrl}",
                    ex);
            }
            catch (VigemBusAccessFailedException ex)
            {
                throw new BackendUnavailableException("ViGEmBus is installed but could not be opened.", ex);
            }
        }
    }
}
