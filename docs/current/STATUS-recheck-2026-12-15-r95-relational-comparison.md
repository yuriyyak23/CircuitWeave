# R95 — Signed and unsigned relational comparison through typed CFG state BIR

**Date:** 2026-12-15  
**Scope:** non-8080 diagnostic `LessThanOrEqual` value semantics  
**Disposition:** `DiagnosticOnly/NotAdmitted`

## Change

Extended the shared snapshot interpreter operation fixture with source-derived signed and unsigned `<=` CFGs. Each method computes an integer/unsigned result through an `if/else` comparison and includes a trailing state formal neutralized with a bitwise zero. The test binds two data arguments and one typed state target, evaluates both CFG paths, compares result bits with compiled C# and an independent formula, and verifies that evaluation leaves the snapshot version/bits unchanged. A subsequent atomic commit verifies the typed output and version advance.

Coverage includes every pair in the signed 8-bit value domain (65,536 cases) and an unsigned 32-bit boundary grid (64 cases), for 65,600 comparisons total. Mutating `LessThanOrEqual` to the type-compatible `GreaterThanOrEqual` remains evaluable but disagrees with the independent oracle on discriminating signed and unsigned inputs; both mutations are detected. This adds value evidence for one relation operator, not the full relational family or general Boolean-to-integer conversion semantics.

The first full runner attempt failed because the unsigned fixture assigned `int` literals to `uint`, which introduced a conversion operation outside the current builder profile. The fixture now uses explicit `1U/0U` branch literals; the rebuilt full runner passed. Production code was not changed.

## Verification

- SDK: `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet run --no-build -c Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj` — exit `0`; full runner passed. New output: `comparisons=65600`, `signedInt8Domain=exhaustive`, `unsignedBoundaryGrid=passed`, `relationMutation=detected`.
- Logs/exits: `TempEnv/r95-relational-comparison-20261215/` (`build.log`, `build.exit`, `full-runner.log`, `full-runner.exit`; both exit files contain `0`).
- SHA-256: `build.log` `c58d2fb0a51a4d55b5229a9eaebbe3a0968379df52518ae469aebe754c324f08`; `full-runner.log` `3c99a1fa01553f77939b12c089d839e7026362103c5ba22d992fbe91d482e6f6`.

## Boundaries and status

Diagnostic compatibility evidence only. No operation admission, full comparison-family coverage, clock/timing, effects/faults, memory, canonical HWIR, RTL, publisher, or UIv2 change. ADR-0020 remains the state/timing admission boundary; ADR-0030 owner decisions gate general helper/fault semantics. Qualification remains `M0-Q=Blocked`, `M6-Q/M8-Q=NotRun`, readiness `NotEstablished`; RTL `NotRun`, Source→RTL `Unmapped`, UIv2 loader `NotRun`. Core HEAD and dirty inventory remain `EvidenceUnavailable` (`git` probes exit `-1073741801`).
