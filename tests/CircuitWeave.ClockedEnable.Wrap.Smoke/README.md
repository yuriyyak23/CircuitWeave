# Clocked enabled UInt64 wrap fixture

This focused S3 candidate fixture exercises the existing `hwp-clocked-init-enable-v1` register profile at the unsigned upper boundary. It models one resetless 64-bit state value initialized to `UInt64.MaxValue`, a one-bit `advance` enable, and a rising `step_clk` edge. Before the active edge the output is `S[t]`; on the edge the profile commits `S[t+1] = (advance ? S[t] + 1 : S[t]) mod 2^64`. Latency and initiation interval are one cycle. The operation has no faults; the fixture contains no memory, channels, assertions, or instances.

The independent C# transition model emits 516 edge records. The first four explicitly cover disabled-at-max, enabled wrap to zero, held zero, and increment to one; the remaining 512 use a deterministic enable sequence. The pinned Icarus testbench checks both pre-edge old-state output and post-edge committed-state output. It also checks two RTL mutations: removing the enable guard and saturating at `UInt64.MaxValue`; both must fail simulation. The candidate payload round-trips byte-for-byte, missing resetless initialization and an unconditional update are refused, and a stale candidate digest is rejected.

Run with SDK `11.0.101`:

```powershell
dotnet build tests\CircuitWeave.ClockedEnable.Wrap.Smoke\CircuitWeave.ClockedEnable.Wrap.Smoke.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.ClockedEnable.Wrap.Smoke\CircuitWeave.ClockedEnable.Wrap.Smoke.csproj -c Release --no-build -- <new-absolute-output-directory>
.\tests\CircuitWeave.ClockedEnable.Wrap.Smoke\Run-PinnedWslIcarus.ps1 -OutputDirectory <new-absolute-output-directory>
```

The simulation wrapper rebuilds/emits into a new output directory and checks exact SHA-256 pins for Icarus Verilog 12.0 stable and VVP 12.0 stable before running the candidate and both mutations. The current checked result and copied artifacts are in [`artifacts/csharp-hls/semantic-slices/20261210-clocked-enable-wrap-u64-r1`](../../artifacts/csharp-hls/semantic-slices/20261210-clocked-enable-wrap-u64-r1/).

Result: `CandidateOnly`. This fixture does not establish physical power-up initialization, source provenance, C# state lowering, strict canonical HWIR admission, or S3 closure. It uses the current emitter API unchanged and makes no hardware timing or target claim.
