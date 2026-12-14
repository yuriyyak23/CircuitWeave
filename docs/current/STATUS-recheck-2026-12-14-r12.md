# Core status recheck r12 · bounded Roslyn CFG path enumeration · 2026-12-14

## Snapshot and scope

Core HEAD at the R36 test run was `382efc8b50260febffb60c2268a5a707753dfc19`, with 26 dirty paths (19 code/test and seven documentation, including the new enumerator source); SDK pin and active SDK were `11.0.101`. This receipt records the test-only `BehavioralRoslynCfgPathEnumerator` and its wiring into the existing R35 `ToggleRef(ref bool state, bool step)` diagnostic. It does not claim a production CFG adapter, complete BIR, general effect extraction, helper/fault semantics, admission, or a hardware interpretation of state.

The enumerator accepts only bounded acyclic Roslyn CFGs with 3–32 blocks and at most 64 entry-to-exit paths. It requires one entry and one exit, all CFG blocks to be reached by enumerated entry-to-exit paths, and caller-supplied typed SSA value binding for every conditional `BranchValue`. It returns path block ordinals and branch predicate expectations. Loops, switch/try operations, exceptional/process-termination edges, cycles, unsupported successors, missing predicate bindings and profiles outside these bounds refuse. This is path/control extraction only: the R35 caller separately verifies the exact pinned `ref bool` syntax/symbol shape, binds the `step` predicate to `input.step`, identifies the assignment block, and manually projects the enumerated paths into fixture-specific typed state events. An unbound-predicate call is required to refuse. The enumerator itself does not extract state reads/writes, SSA values generally, compute operations, helper calls, or fault behavior.

## Verification

Commands run from the Core repository root with SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Build and full runner exited `0/0`; the Release build reported zero warnings and zero errors. The full runner includes the R35 explicit-ref state check, which passes four compiled-source/independent-oracle vectors and checks refusal for an unbound CFG predicate. The effect trace remains the R35 fixture result: step reads version 0, computes Boolean NOT, writes version 1 and reads back version 1; hold remains at version 0. No new vector coverage for generic path shapes is claimed.

`TempEnv/r36-cfg-effect-build.log`: 835 B, SHA-256 `FED7A479DD16C5A855AD4BE8AC102691748EA96CC35F015EBB69B0AF13E83675`.

`TempEnv/r36-cfg-effect-run.log`: 12,657 B, SHA-256 `6A586E87AF780F0724AB84CBC2D5E25EB4AEC37F47D12558F6F13CD4A12F65D9`.

Source and binary pins:

- `BehavioralRoslynCfgPathEnumerator.cs`: 6,110 B, SHA-256 `06B6B26B00B7DEB2AB702203FC61DC3C98B74AF50269296026842253BA020943`.
- `BehavioralEffectRefStateWriteChecks.cs`: 20,346 B, SHA-256 `E8E668605B8F1F75D34BABB39C41BF48F86EFEA6B1FEB7E865EDD23CF4A973D9`.
- Release runner DLL: 909,312 B, SHA-256 `2709FA68AD6C23BFC41F6C93F852E72483A4E847F03EB94265B693D98378469A`.

The diagnostic is `DiagnosticOnly`. It does not modify production readers/admission, shared BIR or HWIR contracts, canonical output, RTL, or UIv2 publication. Clock/commit behavior and general source-to-effect semantics remain open; applicable state/effect admission remains gated by ADR-0020.
