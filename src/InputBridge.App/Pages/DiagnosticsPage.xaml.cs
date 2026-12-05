using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using InputBridge.App.Infrastructure;
using InputBridge.Coexistence;
using InputBridge.Controllers;

namespace InputBridge.App.Pages;

public partial class DiagnosticsPage : UserControl, ILivePage
{
    private readonly AppState _state;
    private readonly Process _process = Process.GetCurrentProcess();
    private DateTime _lastSample = DateTime.UtcNow;
    private TimeSpan _lastCpu;
    private long _lastTicks;
    private long _lastReports;
    private long _lastEvents;
    private double _cpu;
    private double _tickRate;
    private double _reportRate;
    private double _eventRate;
    private int _logCount = -1;

    public DiagnosticsPage(AppState state)
    {
        _state = state;
        InitializeComponent();
        _lastCpu = _process.TotalProcessorTime;
    }

    public void OnShown() => Rescan();

    public void OnHidden()
    {
    }

    public void Refresh(EngineSnapshot s)
    {
        var now = DateTime.UtcNow;
        var seconds = (now - _lastSample).TotalSeconds;
        if (seconds >= 1)
        {
            _process.Refresh();
            var cpu = _process.TotalProcessorTime;
            _cpu = (cpu - _lastCpu).TotalSeconds / seconds / Environment.ProcessorCount * 100;
            _tickRate = (s.Ticks - _lastTicks) / seconds;
            _reportRate = (s.ReportsSubmitted - _lastReports) / seconds;
            _eventRate = (s.InputEvents - _lastEvents) / seconds;
            _lastCpu = cpu;
            _lastTicks = s.Ticks;
            _lastReports = s.ReportsSubmitted;
            _lastEvents = s.InputEvents;
            _lastSample = now;
        }

        RuntimeText.Text =
            $"update loop        {_tickRate,8:0} Hz (target {s.TargetRateHz})\n" +
            $"timer              {(s.HighResolutionTimer ? "high-resolution waitable timer" : "standard timer")}\n" +
            $"reports submitted  {_reportRate,8:0} /s (only on change)\n" +
            $"input events       {_eventRate,8:0} /s\n" +
            $"missed deadlines   {s.MissedDeadlines,8}\n" +
            $"processing         P50 {s.ProcessingP50Micros,5:0} µs  P95 {s.ProcessingP95Micros,5:0} µs  P99 {s.ProcessingP99Micros,5:0} µs  max {s.ProcessingMaxMicros,6:0} µs\n" +
            $"input→report       P50 {s.InputToReportP50Micros / 1000,5:0.00} ms  P95 {s.InputToReportP95Micros / 1000,5:0.00} ms  max {s.InputToReportMaxMicros / 1000,6:0.00} ms\n" +
            $"driver errors      {s.DriverErrors,8}  {s.LastError}\n" +
            $"CPU                {_cpu,8:0.00} %\n" +
            $"memory (private)   {_process.PrivateMemorySize64 / 1024.0 / 1024.0,8:0.0} MB\n" +
            $"managed heap       {GC.GetTotalMemory(false) / 1024.0 / 1024.0,8:0.0} MB · GC gen0 {GC.CollectionCount(0)}";

        var pads = s.PhysicalPads;
        var coex =
            $"virtual            {(s.VirtualConnected ? s.ControllerType + " connected" : "not connected")}\n" +
            $"source             {s.Source}\n" +
            $"physical priority  {(s.PhysicalPriority ? "YES (virtual neutral)" : "no")}\n" +
            $"conflict frames    {s.ConflictFrames}  (both inputs active at once)\n" +
            $"feedback to virtual {s.FeedbackReports} reports (ignored, never forwarded)\n";
        foreach (var pad in pads)
        {
            var st = pad.State;
            coex += $"\n{pad.Model} ({pad.Origin}){(pad.Receiving ? string.Empty : "  NO DATA (off?)")}{(pad.Active ? "  ACTIVE" : string.Empty)}\n" +
                    $"  L ({st.LeftX,5:0.00},{st.LeftY,5:0.00})  R ({st.RightX,5:0.00},{st.RightY,5:0.00})\n" +
                    $"  L2 {st.L2 * 100,3:0}%  R2 {st.R2 * 100,3:0}%  buttons 0x{st.Buttons:X4}  reports {pad.Reports}";
        }

        if (pads.Count == 0)
        {
            coex += "\nNo physical DualSense found.";
        }

        CoexText.Text = coex;

        var log = _state.Engine.Log;
        if (log.Count != _logCount)
        {
            _logCount = log.Count;
            LogList.ItemsSource = log.Reverse().Select(l => $"{l.Time:HH:mm:ss}  {l.Message}").ToList();
        }
    }

    private void Rescan()
    {
        try
        {
            var devices = HidControllerEnumerator.Enumerate();
            DevicesText.Text = devices.Count == 0
                ? "none"
                : string.Join("\n", devices.OrderBy(d => d.IsVirtual).Select(d => $"[{(d.IsVirtual ? "virtual " : "physical")}] {d}"));
        }
        catch (InvalidOperationException ex)
        {
            DevicesText.Text = ex.Message;
        }
    }

    private void OnRescan(object sender, RoutedEventArgs e) => Rescan();

    private void OnReset(object sender, RoutedEventArgs e) => _state.Engine.ResetStatistics();
}
