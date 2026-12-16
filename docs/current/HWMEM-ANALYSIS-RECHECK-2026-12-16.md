# Bounded memory analysis recheck · 2026-12-16

Core reference `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`.

`MemoryRegionAnalysis.cs` now checks mutual disjoint-region evidence using ordinal identity comparison, independent of the comparer supplied by caller-owned sets. The CFG analyzer refuses null or blank edge identities and null view identities through diagnostics instead of allowing an argument exception to escape.

The focused preflight smoke covers case-folding disjointness evidence, valid mutual ordinal evidence, a conditional-write memory phi observed by a join read, null view refusal, and null edge refusal.

- `dotnet build tests/CircuitWeave.HWIR.Preflight.Smoke -c Release -m:1 -nr:false --no-restore -p:RunAnalyzers=false` exited 0. Existing XML documentation warnings remain.
- `dotnet tests/CircuitWeave.HWIR.Preflight.Smoke/bin/Release/net11.0/CircuitWeave.HWIR.Preflight.Smoke.dll` exited 0.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release -m:1 -nr:false --no-restore -p:RunAnalyzers=false` exited 0.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build` exited 0. The complete hosted semantic suite passed, including typed BIR/SSA, ordered state effects, CFG predicates and joins, helper/fault boundaries, independent non-8080 checks, and synthetic cases. RTL remains NotRun, SourceToRTL Unmapped, production admission NotAdmitted.
- `dotnet build tests/CircuitWeave.PackedInterop -c Release -m:1 -nr:false --no-restore -p:RunAnalyzers=false` with `HardwareBridgeRoot` and `StudioRoot` set to the intended sibling repositories exited 0.
- `dotnet tests/CircuitWeave.PackedInterop/bin/Release/net11.0/CircuitWeave.PackedInterop.dll` exited 0. v1/v2/v3 serialized fixtures passed, 50 HWIR comparisons passed, packed replay refusals `CWHLS1017`, `CWHLS2010`, and `CWHLS2018` remained enforced, and malformed null fields, arity/timing mutations, and invalid semantic identities were refused.

Hosted log SHA-256 `DA572D34D738DEBEC837EDAF71F55EF1AA94780500314A2E232081487D3C0BCE` and packed interop log SHA-256 `433E76B729818A09D23FC9DF6108D52484A74F4F73135829BC078C76507462DC` are local temporary diagnostic logs, not custody artifacts. Changed-file SHA-256 values are `EE63B6223E63332F3E5EEF0444F177603922BA4820C1CAEAD8645D872649AF68` for `MemoryRegionAnalysis.cs`, `7591E52C772B67BBBFF760541874A93827262A13D1FE178C06E7124FE25AD897` for the focused checks, and `AAA540D4F948FAA6F14F3C10EEF169ACBC9974D1D917DA5BA5E65CAC2FABEE91` for the smoke entry point.
