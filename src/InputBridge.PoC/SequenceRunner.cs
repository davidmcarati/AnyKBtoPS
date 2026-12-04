using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;

namespace InputBridge.PoC;

/// <summary>
/// Plays one test sequence at a time on a background task. Starting a new sequence or stopping
/// cancels the current one; every sequence ends with a neutral report, even when cancelled or
/// when the backend throws.
/// </summary>
internal sealed class SequenceRunner(VirtualControllerSession session)
{
    private CancellationTokenSource? _cts;
    private Task _current = Task.CompletedTask;

    public void Start(string name, IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> steps)
    {
        if (!session.IsConnected)
        {
            Console.WriteLine("Connect first (c).");
            return;
        }

        StopAsync().GetAwaiter().GetResult();
        var cts = new CancellationTokenSource();
        _cts = cts;
        Console.WriteLine($"> {name} ({steps.Count} steps). Press n to abort.");
        _current = Task.Run(() => Play(steps, cts.Token), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        var cts = _cts;
        _cts = null;
        if (cts is null)
        {
            return;
        }

        await cts.CancelAsync().ConfigureAwait(false);
        try
        {
            await _current.ConfigureAwait(false);
        }
        finally
        {
            cts.Dispose();
        }
    }

    private async Task Play(IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> steps, CancellationToken token)
    {
        try
        {
            foreach (var (label, state, hold) in steps)
            {
                token.ThrowIfCancellationRequested();
                if (!session.Submit(state))
                {
                    return;
                }

                if (label.Length > 0)
                {
                    Console.WriteLine($"    {label}");
                }

                if (hold > TimeSpan.Zero)
                {
                    await Task.Delay(hold, token).ConfigureAwait(false);
                }
            }

            Console.WriteLine("  done.");
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("  aborted.");
        }
#pragma warning disable CA1031 // Diagnostics tool: report and fall through to neutral.
        catch (Exception ex)
        {
            Console.WriteLine($"  backend error: {ex.GetType().Name}: {ex.Message}");
        }
#pragma warning restore CA1031
        finally
        {
            try
            {
                session.Neutralize();
            }
#pragma warning disable CA1031
            catch (Exception)
            {
            }
#pragma warning restore CA1031
        }
    }
}
