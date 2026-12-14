# R42 source-CFG state operation catalog crosswalk — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63`.
- SDK: `11.0.101`; `global.json` pins that SDK with `rollForward=disable`.
- Scope: diagnostic-only test crosswalk between existing `ReadState`/`WriteState` catalog rows and the existing Roslyn-derived non-8080 `Fixture.ToggleRef(ref bool state, bool step)` transition.
- No production reader, schema, BIR/HWIR contract, admission policy, clock model, or lowering route changed.

## Slice

The test-only state catalog now exposes typed `ReadState` and `WriteState` row matching. A `ReadState` row has zero value operands, one `StateRead` SSA result and a read effect; a `WriteState` row has one typed value operand, no value result and a write effect. Both rows remain clockless and `ProductionAdmission=false`. The source-derived `ToggleRef` model checks every `ReadState`/`WriteState` operation in both CFG paths against those same rows and exact target/value types.

The `step` path retains the ordered `ReadState@v0 → BooleanNot → WriteState@v0→v1 → ReadState@v1`; the hold path reads version 0 and does not write. The compiled method, existing typed evaluator and independent Boolean formula agree on all four `(initial, step)` vectors. Crosswalk refusals cover an unknown target and target/value width mismatch. Existing typed-validator checks independently refuse stale post-write reads and skipped versions; those malformed operations still match the catalog's type/shape rows, demonstrating that catalog shape does not replace state-version validation. A same-type wrong-value mutation remains structurally valid but is caught by the independent source oracle. A `Compute` operation receives no state-operation row.

This composes two fixture-scoped test routes; it does not create a shared/general builder, common production BIR, clock/commit semantics, or a new operation admission. State operation rows remain diagnostic; canonical HWIR/RTL are `NotRun`.

## Commands and results

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Exit codes: restore `0`, Release build `0` (0 warnings, 0 errors), complete target runner `0`. The runner reported `catalogCrosswalk=passed`, `comparisons=4`, hold/write versions `0/1`, and wrong-value oracle mutation detected. It also reran R41 (`validCases=2048`, `boundaryFaultCases=4`) and the other checks in this target runner. Captured full output: `TempEnv/current-head-r42-runner.log`, 14,159 bytes, SHA-256 `3ce05ac58d1a600eaff0866535e59ae3ec5f0a70d4d0168c9168f55c79714348`.

## Pins

- `BehavioralEffectOperationCompatibilityChecks.cs`: 7,569 bytes, SHA-256 `93d8bbe4ce2f2215359fa8360a0da5e457c1cee6649ad94fbb8b7eeed810ec7f`.
- `BehavioralEffectRefStateWriteChecks.cs`: 23,791 bytes, SHA-256 `e59367cd594f4b78212826e7b724abc445742875e28f90849eb2c82a7821d587`.
- `ToggleRef` source syntax tree SHA-256: `cbddef31009f7f76aa2a655290403f562ad2f536754da0b5cd1f85c8350ac665`.
- SDK pin: `11.0.101`.

The run log is local ignored evidence; this Markdown receipt records its bytes and digest. No external acceptance or admission is implied.
