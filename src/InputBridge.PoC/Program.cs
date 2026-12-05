using System.Globalization;
using InputBridge.Backend.ViGEm;
using InputBridge.Coexistence;
using InputBridge.Core.Backends;
using InputBridge.Core.Controllers;
using InputBridge.PoC;

// AnyKBtoPS Phase 0 probe.
// Usage:
//   AnyKBtoPS.Probe            interactive probe with a virtual DualShock 4
//   AnyKBtoPS.Probe --x360     interactive probe with a virtual Xbox 360 controller
//   AnyKBtoPS.Probe --list     print backend status and game controllers, then exit
var useX360 = args.Contains("--x360", StringComparer.OrdinalIgnoreCase);
var listOnly = args.Contains("--list", StringComparer.OrdinalIgnoreCase);

// Diagnostic: print raw DualSense input reports (controller data only, nothing from the keyboard).
if (args.Contains("--dump-dualsense", StringComparer.OrdinalIgnoreCase))
{
    foreach (var pad in HidControllerEnumerator.Enumerate().Where(c => c.IsDualSense && !c.IsVirtual))
    {
        Console.WriteLine($"{pad} report length {pad.InputReportLength}");
        var seconds = args.Select(a => int.TryParse(a, out var n) ? n : 0).FirstOrDefault(n => n > 0, 12);
        var reports = DualSenseMonitor.ReadRawReports(pad, 100_000, TimeSpan.FromSeconds(seconds));
        Console.WriteLine($"  {reports.Count} reports in {seconds} s; showing reports whose first 12 bytes changed:");
        byte[]? previous = null;
        var shown = 0;
        foreach (var report in reports)
        {
            if (previous is not null && report.AsSpan(0, Math.Min(12, report.Length)).SequenceEqual(previous.AsSpan(0, Math.Min(12, previous.Length))))
            {
                continue;
            }

            previous = report;
            if (++shown > 60)
            {
                break;
            }

            DualSenseReportParser.TryParse(report, pad.Origin == ControllerOrigin.Bluetooth, out var state);
            Console.WriteLine($"  len {report.Length,3}  {Convert.ToHexString(report.AsSpan(0, Math.Min(16, report.Length)))}  buttons=0x{state.Buttons:X4} hat={state.Hat} L=({state.LeftX:0.00},{state.LeftY:0.00}) R=({state.RightX:0.00},{state.RightY:0.00}) L2={state.L2:0.00} R2={state.R2:0.00}");
        }
    }

    return 0;
}

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine("AnyKBtoPS Phase 0 probe - virtual controller coexistence test");
Console.WriteLine("Offline. Does not capture keyboard/mouse, does not touch physical controllers.");
Console.WriteLine();

using var backend = new ViGEmBackend();
var probe = backend.Probe();
Console.WriteLine($"Backend : {backend.DisplayName} - {probe.Availability}");
Console.WriteLine($"Driver  : {probe.DriverVersion ?? "not detected"}");
Console.WriteLine($"Details : {probe.Message}");
Console.WriteLine();
ListControllers();

if (listOnly)
{
    return probe.IsAvailable ? 0 : 2;
}

if (!probe.IsAvailable)
{
    Console.WriteLine();
    Console.WriteLine("The virtual controller driver is required. Install it yourself, then run the probe again.");
    Console.WriteLine($"Official download: {probe.OfficialDownloadUrl}");
    return 2;
}

var type = useX360 ? VirtualControllerType.Xbox360 : VirtualControllerType.DualShock4;
var feedback = new FeedbackStats();
var controllerDevice = backend.CreateController(type);
controllerDevice.FeedbackReceived += (_, e) => feedback.Record(e);
using var session = new VirtualControllerSession(controllerDevice);
var runner = new SequenceRunner(session);

// Best-effort neutral + unplug on every exit path (spec 11.2).
AppDomain.CurrentDomain.ProcessExit += (_, _) => session.Dispose();
AppDomain.CurrentDomain.UnhandledException += (_, _) => session.Dispose();
using var quit = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    quit.Cancel();
};

var manual = ControllerState.Neutral;
PrintHelp(type);

while (!quit.IsCancellationRequested)
{
    if (!Console.KeyAvailable)
    {
        await Task.Delay(15).ConfigureAwait(false);
        continue;
    }

    var key = Console.ReadKey(intercept: true);
    switch (char.ToLowerInvariant(key.KeyChar))
    {
        case 'c':
            Connect();
            break;
        case 'd':
            await runner.StopAsync().ConfigureAwait(false);
            session.Disconnect();
            manual = ControllerState.Neutral;
            Console.WriteLine("Virtual controller disconnected (neutral sent first).");
            break;
        case 'l':
            ListControllers();
            break;
        case '1':
            StartSequence("button sweep", TestSequences.Buttons());
            break;
        case '2':
            StartSequence("trigger steps", TestSequences.Triggers());
            break;
        case '3':
            StartSequence("left stick circle", TestSequences.StickCircle(right: false));
            break;
        case '4':
            StartSequence("right stick circle", TestSequences.StickCircle(right: true));
            break;
        case '5':
            StartSequence("d-pad sweep", TestSequences.DPad());
            break;
        case 'x':
            StartSequence("tap Cross", [("Cross", ControllerState.Neutral with { Buttons = ControllerButtons.Cross }, TimeSpan.FromMilliseconds(200)), ("release", ControllerState.Neutral, TimeSpan.Zero)]);
            break;
        case ']':
            manual = manual with { RightTrigger = StepTrigger(manual.RightTrigger, +0.05f) };
            SubmitManual();
            break;
        case '[':
            manual = manual with { RightTrigger = StepTrigger(manual.RightTrigger, -0.05f) };
            SubmitManual();
            break;
        case '\'':
            manual = manual with { LeftTrigger = StepTrigger(manual.LeftTrigger, +0.05f) };
            SubmitManual();
            break;
        case ';':
            manual = manual with { LeftTrigger = StepTrigger(manual.LeftTrigger, -0.05f) };
            SubmitManual();
            break;
        case 'n':
        case (char)27: // Esc
            await runner.StopAsync().ConfigureAwait(false);
            manual = ControllerState.Neutral;
            Console.WriteLine(session.Neutralize() ? "Emergency release: neutral report sent." : "Not connected - nothing to release.");
            break;
        case 'f':
            Console.WriteLine(feedback.Describe());
            break;
        case 'h':
        case '?':
            PrintHelp(type);
            break;
        case 'q':
            quit.Cancel();
            break;
        default:
            break;
    }
}

await runner.StopAsync().ConfigureAwait(false);
session.Dispose();
Console.WriteLine("Neutral sent, virtual controller unplugged. Bye.");
return 0;

void Connect()
{
    if (session.IsConnected)
    {
        Console.WriteLine("Already connected.");
        return;
    }

    var before = SnapshotIds();
    try
    {
        session.Connect();
    }
    catch (Exception ex) when (ex is not OutOfMemoryException)
    {
        Console.WriteLine($"Connect failed: {ex.GetType().Name}: {ex.Message}");
        return;
    }

    Console.WriteLine($"Virtual {type} connected and neutral. Waiting for Windows to enumerate it...");
    Thread.Sleep(1500);
    var added = HidControllerEnumerator.Enumerate().Where(c => !before.Contains(c.InstanceId)).ToList();
    if (added.Count == 0)
    {
        Console.WriteLine("  No new HID game controller appeared yet (press 'l' to re-check).");
    }

    foreach (var controller in added)
    {
        Console.WriteLine($"  New device: {controller}");
    }
}

HashSet<string> SnapshotIds() =>
    HidControllerEnumerator.Enumerate().Select(c => c.InstanceId).ToHashSet(StringComparer.OrdinalIgnoreCase);

void ListControllers()
{
    IReadOnlyList<GameControllerInfo> controllers;
    try
    {
        controllers = HidControllerEnumerator.Enumerate();
    }
    catch (InvalidOperationException ex)
    {
        Console.WriteLine($"Controller enumeration failed: {ex.Message}");
        return;
    }

    Console.WriteLine($"HID game controllers present ({controllers.Count}):");
    foreach (var c in controllers.OrderBy(c => c.IsVirtual))
    {
        var tag = c.IsVirtual ? "VIRTUAL " : "physical";
        Console.WriteLine($"  [{tag}] {c}");
    }

    if (controllers.Count == 0)
    {
        Console.WriteLine("  (none)");
    }
}

void StartSequence(string name, IReadOnlyList<(string Label, ControllerState State, TimeSpan Hold)> steps)
{
    manual = ControllerState.Neutral;
    runner.Start(name, steps);
}

void SubmitManual()
{
    if (!session.IsConnected)
    {
        Console.WriteLine("Connect first (c).");
        return;
    }

    runner.StopAsync().GetAwaiter().GetResult();
    session.Submit(manual);
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"Held: L2 {manual.LeftTrigger:P0}  R2 {manual.RightTrigger:P0}  (press n to release)"));
}

static float StepTrigger(float value, float delta) => MathF.Round(Math.Clamp(value + delta, 0f, 1f), 2);

void PrintHelp(VirtualControllerType t)
{
    Console.WriteLine();
    Console.WriteLine($"Virtual controller type: {t}. Keys (this console window must be focused):");
    Console.WriteLine("  c  connect virtual controller     d  disconnect     l  list controllers");
    Console.WriteLine("  1  button sweep    2  L2/R2 steps 10..100%    3  left stick circle");
    Console.WriteLine("  4  right stick circle    5  d-pad sweep    x  tap Cross");
    Console.WriteLine("  [ ]  R2 -/+ 5% (held)    ; '  L2 -/+ 5% (held)");
    Console.WriteLine("  n / Esc  emergency release (neutral)    f  feedback stats    q  quit");
    Console.WriteLine();
}
