# Performance

Numbers here are **measured**, with the method and conditions stated. Anything not measured says so.

## Measurements

### 2026-12-05: reference workstation, app idle, capture off, no gameplay

The figures are from the Diagnostics page, read after about 10 s of runtime. They were captured in screenshot mode, while the UI was rendering every page.

| Metric | Target (spec §13) | Measured | Status |
|---|---|---|---|
| Update loop rate | 250 Hz | 250 Hz | ✅ |
| Timer | no busy-wait | high-resolution waitable timer | ✅ |
| Internal processing P50 / P95 / P99 | P95 < 1 ms | 5 µs / 10 µs / 20 µs | ✅ (idle; mapping not exercised) |
| Missed deadlines | report | 3 (all during start-up) | ℹ️ |
| Input → report P95 | < 5 ms @ 250 Hz | not measured (no input during the run) | ⏳ |
| Idle CPU | < 0.5 % | 2.56 % *while the UI was rendering every page*; real idle not yet measured with the window hidden | ⏳ |
| RAM (private bytes) | < 150 MB | **158.8 MB** (managed heap 14.3 MB) | ❌ over target. Most of it is WPF + WinForms + Fluent theme resources, not the engine. |
| Hot-path allocations | 0 per tick | by design (value types, arrays compiled once); no allocation test yet | ⏳ |
| Emergency release | < 50 ms | by design: synchronous neutral report from the hotkey thread; not timed yet | ⏳ |

### Still to measure

- Input → report latency during real mouse movement (Diagnostics page, P50/P95/max)
- Idle CPU with the window in the tray
- RAM after reducing UI resources. Options: trim WinForms (tray via Shell_NotifyIcon P/Invoke), or measure in the tray, where WPF releases the render target.
- An allocation test with BenchmarkDotNet `[MemoryDiagnoser]` on `MappingEngine.Evaluate`
- Behaviour under heavy CPU load (missed deadlines, P99)

## Method

- `Stopwatch.GetTimestamp()` (QueryPerformanceCounter) brackets every tick. The **processing** histogram measures tick start → submit returned. **input → report** measures the timestamp of the oldest raw event in a frame → submit returned, so it includes the wait for the next tick (on average half a period, 2 ms at 250 Hz).
- The histograms have fixed bins: 5 µs bins for processing, 20 µs bins for input→report. Percentiles are bin upper edges.
- A missed deadline is a tick that woke more than one period late. The loop then resynchronises instead of bursting to catch up, so no backlog of reports builds up.
- Windows is not a real-time OS. Outliers are reported, not hidden.
