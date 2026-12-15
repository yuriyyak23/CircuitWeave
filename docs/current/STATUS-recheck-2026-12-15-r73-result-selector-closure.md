# R73 · close typed function result selectors · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref is `c5b4faca7bf61bd81673c177213b1a4691cd0695`. At this recheck `git rev-parse --verify HEAD` and `git status --short` both exited `1` without output; exact current revision/dirty inventory is `EvidenceUnavailable`, and no clean-tree claim is made. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. `CircuitWeave.Studio.WinUI` was excluded.

## Typed result boundary

`BehavioralStateTransitionEventProjector` now validates the boundary's own `Selectors` collection against the typed `Results` and every CFG return site. Each result ordinal must resolve exactly once at each return, and its selector value must equal that site's ordered return value. This closes a gap where state projection validated CFG returns but ignored inconsistent function-level selector metadata. Existing result order/type, return SSA availability, state-write selector, and memory fail-closed checks remain in force.

Production-assembly mutations remove a selector, replace one selector value with an undefined value, and duplicate selectors across result ordinals. All refuse. The non-8080 compiled-C# state fixture still produces 10 successful atomic snapshot commits against the independent formula; the existing phi edge, memory target/operation, and malformed snapshot checks pass.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1,020 CS1591 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production-assembly selector refusals, snapshot commits and existing PublicFrontend checks pass
```

The independent fixture remains diagnostic. Admission is `NotAdmitted`, RTL is `NotRun`, Source→RTL is `Unmapped`, and qualification is `NotEstablished`.

## Source pins

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 31428 | `5faf29ab410a504af72b4f7f0025fd2f4e2f63bfd553ceb4f1ddf4019ac636f3` |
| `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/TypedStateSnapshotCommitEntryChecks.cs` | 14779 | `76f5a8c95dbe55713f826065bea5c435453b18562ba48e212f20cb32304cc144` |
