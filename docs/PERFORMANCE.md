# Performance

**Nothing has been measured yet.** The project does not claim any number until it has been measured (spec §13).

Phase 0 has no update loop. The probe submits a report only when something changes, so latency targets do not apply yet.

## Targets (spec §13), to be measured from Phase 1

| Metric | Target | Measured |
|---|---|---|
| Internal processing latency P95 | < 1 ms | — |
| Raw input → report submission P95 | < 5 ms at 250 Hz | — |
| Idle CPU | < 0.5 % | — |
| Active CPU | < 2 % (reference hardware) | — |
| RAM | < 150 MB | — |
| Hot-path managed allocations | 0 per update | — |
| Emergency release | < 50 ms | — |

## Planned method

- BenchmarkDotNet (`[MemoryDiagnoser]`) for the mapping and analog pipelines, including an allocation check.
- Runtime histograms based on `Stopwatch.GetTimestamp()` (QueryPerformanceCounter) for each stage: input arrival, mapping, analog, submit. Report P50, P95, P99 and max, plus missed-deadline counts. Windows is not real-time, so outliers are reported rather than hidden.
- Phase 0 design choices that already support the targets: `ControllerState` and `StickPosition` are value types, and quantization is allocation-free.
