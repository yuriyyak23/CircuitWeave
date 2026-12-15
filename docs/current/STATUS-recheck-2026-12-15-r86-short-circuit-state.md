# R86 · non-8080 short-circuit CFG through typed state · 2026-12-15

## Slice

Added a held-out C# source fixture to the shared diagnostic route: Roslyn `ControlFlowGraph` → common typed BIR → `BindPackedResults` → explicit ordered state-event projection → snapshot commit. `GuardedStateFixture.Step(bool enabled, bool ready, byte delta, ushort current)` uses `enabled && ready && delta != 0` to select an unchecked `ushort` update. The bound state target advances from version `17` to `18`; the common projector preserves three conditional CFG blocks and all six true/false path predicates, with ordered state read, compute and return-site write events.

The compiled C# implementation and a separately written arithmetic formula agreed with BIR evaluation for **1,048,576** vectors: all enable/readiness combinations, four boundary deltas, and every `ushort` state. Swapping the first predicate's CFG edges remains structurally valid but diverges from the oracle. A second fixture with guarded integer division refuses because the shared BIR has no admitted division/fault contract; it is not partially lowered or speculatively evaluated. A selected compiled return also committed against the immutable typed pre-transition snapshot at the expected wrap boundary.

This adds a diagnostic compatibility row and held-out path evidence; the shared builder/projector implementation itself was not broadened. It does not establish fault execution or handling, production admission, general Boolean-expression support, memory semantics, clock/timing, canonical HWIR, RTL, publication, or UIv2 acceptance. ADC and Actual8080 routes remain untouched.

## Verification

Core SDK is `11.0.101`; `global.json` pins that SDK with roll-forward disabled. Commands and final exits:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --locked-mode -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore -v:q
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore -- --typed-packed-state-only
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Restore/build/focused-run/full-run exited `0/0/0/0`. The final Release build had 0 warnings and 0 errors. Two intermediate focused runs failed while authoring the fixture (the state formal was not in the binder's required trailing position; then the test's return-site selector was ambiguous); both harness issues were fixed, and their logs remain in `TempEnv/r86-short-circuit-state-20261215/`. The final focused and full runs are the pinned passing records below.

| Record | Bytes | SHA-256 |
|---|---:|---|
| Final build | 152 | `159d5038359ee097e1a0ea952b84d4dab5cdc00db3fe64a35de36fdd58865db5` |
| Final focused run | 1,945 | `ac09ac6ce8bd4065f5ba9567342828301eb3bf1023a0541623afb04821f19109` |
| Focused exits | 20 | `91959263e330609d74bc941287456b75d987f4e061714d24063509f1c1af864f` |
| Full runner | 19,741 | `bbdfedfbcc80c87b6589d9650d6b2830016917e006dddb61573b735afa877591` |
| Full-run exit | 12 | `f289d4d614ee8bf61de5f86774fcae1bc39d94970c3f8a3936db9b764bb2d900` |
| Fixture source | 15,064 | `f69dfc3a75f53f000c36724e0c1f7a04f1b4179491515f80842b382db68696d6` |
| Runner wiring (`Program.cs`) | 236,920 | `21e3d1cf2205ac452e5ac69211345086dd15935b5a4bd3b45d1dbe5b5f6bab9d` |

The final Core `git status --short` and `git rev-parse HEAD` remain unavailable (`-1073741801`). Last observed Core revision is `c5b4faca7bf61bd81673c177213b1a4691cd0695`; dirty inventory is `EvidenceUnavailable`, not clean. Studio WinUI and Golden were not accessed.

## Disposition

`DiagnosticOnly/NotAdmitted`. No candidate artifact was published; canonical HWIR, RTL, native GUI and UIv2 loader acceptance are `NotRun`; Source→RTL is `Unmapped` without an applicable signed v3 endpoint. R58 custody stays separate and non-promoting: M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`.
