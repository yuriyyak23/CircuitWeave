# R61 · synchronous reset / enable priority contract · 2026-12-15

## Revision and toolchain

Core branch ref remains `c5b4faca7bf61bd81673c177213b1a4691cd0695`. Bundled Git `status` exits `-1073741801`, so complete dirty inventory is `EvidenceUnavailable`. SDK pin is `11.0.101` with roll-forward disabled.

Known R61 file: `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/ClockedTransitionEntryChecks.cs`, linked and run by `CircuitWeave.CWINT06.PublicFrontend.Tests`. No production lowering, HWIR schema, or admission behavior changed.

## Contract and oracle

Extended the public clocked transition fixture to verify the extracted single register has rising-edge clock intent, synchronous active-high reset value zero, explicit `enable`, and `ResetDominatesHold` policy. The same source bytes are used by the pinned Roslyn input and a separately compiled C# next-value oracle.

The exact source SHA-256 is `58c4d907401734065f3d0e9c12e8c3de37fa9ad08d5e8607aae5626fb74cf36b`. The independent edge formula is `reset ? resetValue : enable ? nextValue : current`. It covers 5 boundary `ushort` states × 4 deltas × 4 reset/enable combinations (80 vectors), including reset and enable asserted together and modulo-2^16 wraparound. The oracle evaluates the extracted `HwRegisterNode.NextValue` combinational HWIR graph (bounded `zext`/`sext`/`trunc`/`bitcast`/`add`/`sub`/`mux`) and compares it both to the independently compiled C# method and the edge formula. A graph mutation from `add` to `sub` is detected. A reset+enable case confirms an enable-dominant priority mutation would differ. Removing `EnablePolicy` or changing reset polarity refuses through `FailClosedHardwareIrValidator` with `HWI0304`; missing clock/equation and pre-cancelled extraction refusal checks still pass.

This verifies the diagnostic HWIR priority contract and source-derived next-value boundary only. It does not execute emitted RTL or establish cycle-level timing, stalls, flush/replay, fault recovery, independent sequence equivalence, or S3/U5 completion. RTL remains `NotRun`; disposition is `DiagnosticOnly/NotAdmitted`.

## Verification

SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj
# exit 0
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore
# exit 0; 0 warnings, 0 errors
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore
# exit 0; source SHA pinned; hwirGraphOracle=80; resetEnableOracle=80; add mutation detected; policy/polarity HWI0304 refusals; memory, CFG and scheduling entrypoints passed
```
