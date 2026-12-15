# R105 · source-pinned faulting helper in typed state transition · 2026-12-15

**Scope:** one non-8080 `ushort` helper with a pinned `InvalidOperationException` condition, bound as an ordered typed helper operation in a `ref ushort` transition. **Disposition:** `DiagnosticOnly/NotAdmitted`.

## Change

The diagnostic `BehavioralHelperBinding` now has a closed `BindThrowOnZeroIncrement` profile for exactly `if (value == 0) throw new System.InvalidOperationException(); return unchecked((ushort)(value + 1));`. It binds the helper symbol and syntax-tree SHA-256, accepts only a `BehavioralHelperCall` classified `MayThrow`, and resolves to `IncrementU16FaultOnZero`. The shared experimental transition evaluator reports the exception as a compute fault identified by its SSA result ID. Validation refuses the faulting opcode if submitted directly without its pinned helper call, preventing bypass of the helper identity/fault boundary.

The fixture is pinned to source SHA-256 `f6f3fc485949cf205e43cd76a94c1b8b76e8c92d674f91a17083d30768dafd57`. Compiled `Step(ref ushort state, bool enable)`, the effect transition and an independent unchecked increment oracle agree over all 65,536 ushort values for both enable states (131,072 comparisons). The enabled zero input throws `InvalidOperationException`; state, version 0 and caller snapshot remain unchanged, no return is emitted and no `WriteState` follows the fault. The remaining enabled values increment with ushort wrap; the hold path preserves state. Mutated throw predicate/type/increment, inherited static initialization, helper symbol/hash, `Fault` classification and direct-opcode bypass refuse. The pre-existing exact caught-helper fixture remains separately tested by the full runner.

This is one pinned diagnostic profile, not general Roslyn helper/exception-edge projection. No source builder, canonical HWIR, timing, production admission, RTL or loader support is added.

## Verification

SDK `11.0.101`; `global.json` pins `11.0.101` with roll-forward disabled.

- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release` — exit `0`, 0 warnings, 0 errors.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll --faulting-helper-only` — exit `0`, 131,072 comparisons, one helper fault.
- `dotnet exec tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/bin/Release/net11.0/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll` — full runner exit `0`.
- Exact outputs/exits: `TempEnv/r105-faulting-helper-state-transition-20261215/`.
- Code pins: `BehavioralEffectTransitionPrototype.cs` 83,605 bytes, SHA-256 `750dd4c6fe097a05bbf2a6a4476fc55e56583a011000f4787ea65a05b0f6808d`; `BehavioralHelperBinding.cs` 7,501 bytes, SHA-256 `82167dc996180287966d1aecec3c23625aa8dca1b0b6bfad66c191b48f6f69b3`; check file 12,638 bytes, SHA-256 `5d5103fb9cc7849c29fe151d79e86ddc574e6a84d211e281aa87feb96bce3041`; `Program.cs` 239,158 bytes, SHA-256 `9bd29b6a2a9106f30fdbe5f3cbb077caf65bea784f50b2e194729a47d7ceedd4`.

Git HEAD/dirty inventory remain `EvidenceUnavailable`; both available `git.exe rev-parse HEAD` and `git.exe status --short` probes exited `-1073741801` with empty stdout/stderr. Exact probes and SDK are captured in `TempEnv/r105-faulting-helper-state-transition-20261215/git-recheck.txt`. See prior R104/R43 receipts for the latest qualification, HardwareBridge and end-to-end route status.