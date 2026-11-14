# P03 — Canonical HWIR & bounded semantics (candidate only)

## Scope and source boundary

Standalone from current main at commit `4119439cbab0836d0452a81becd530c663b81887`. Only P03 HWIR, schema, dedicated executable smoke, workflow and this document are writable. No Roslyn/CIRCT/Golden dependencies and no proof/accepted-RTL representation.

- `CanonicalHwirSerializer`: versioned `CircuitWeave/HWIR/canonical/v1` UTF-8 JSON, explicit tagged nodes (`const/op/mux/register/memory/channel/assertion/drive/instance`), stable ordinal module/port/node/instance/evidence/map order, preserved operand order, exact source/toolchain/evidence fields, strict unknown/duplicate property rejection and byte-for-byte canonical readback. SHA-256 of `"CircuitWeave/HWIR/canonical/v1\n" + serializedBytes`. Bound: 8 MiB, 128 modules, 4096 nodes/module. `Serialize(HwValidatedDesign)` rejects stale/foreign digest.
- `FailClosedHardwareIrValidator`: bounded graph admission (max 64 modules, 128 ports/module, 2048 nodes+instances/module, 256-bit 2-state values). Full preflight first after size gates. Rejects ambiguous drivers, missing drivers, stale sources, bad type/opcode, cycles/unknown instance, implicit memory and non-qualified time semantics. Candidate digest is not evidence.
- `HwModule.ClockDomains` optional trailing member: explicit rising edge and reset-name identity; unqualified pre-existing clockless register descriptions remain refused.

## Supported profiles and opcode table

| Profile | Supported | Excluded |
| --- | --- | --- |
| `hwp-scalar-v1` | single combinational module; 2-state signed and unsigned; explicit output drives | registers, instances, channels, memory, X/Z |
| `hwp-hwir-comb-v1` | acyclic combinational hierarchy; unparameterized, same-source, non-IP instances; child outputs connect directly to parent output ports, exact port type | arbitrary internal nets, IP, mixed clocks, parameter expansion |
| `hwp-clocked-sync-v1` | one module, one named rising-edge clock, active-high synchronous reset, II=1, latency=1, exact per-register next/enable/reset/width and output drive | async/falling/multi-clock, memory, inter-module clocked composition |

| Opcode | Admitted rule |
| --- | --- |
| `add`, `sub`, `and`, `or`, `xor` | two identical 2-state operand and result types, wrap, no implicit faults |
| `not` | one operand identical to result |
| `trunc` | one wider operand, result same signedness |
| `sext` | one narrower signed operand, signed result |
| `zext` | one narrower unsigned operand, unsigned result |
| `bitcast` | one operand, exact width, signedness may differ |
| `mux` | 1-bit unsigned selector, exact matching data types |
| shifts/div/FP/4-state/checked/saturating | NO-GO: no implicit masking, exceptions, X propagation or rounding |

Memory is **always refused** (`HWI0306`), including apparently known `ReadDuringWrite` values: `HwMemoryNode` has no address, enable, write data, conflict priority or port wiring, so memory geometry alone cannot establish RDW/collision behavior. No attempt is made to deduplicate distinct node IDs. Duplicate IDs, even syntactically equal, are refused by structural preflight.

## Requirement → code → tests → gate

| Requirement | Implementation method | Positive / negative / mutation smoke | Gate |
| --- | --- | --- | --- |
| Canonical identity, deterministic digest | `CanonicalHwirCodec.Encode/ComputeSha256` | byte/hash replay (50x); reordered modules/ports/nodes; stale digest refusal | GO for canonical identity only |
| Safe versioned parsing | `Deserialize/ReadNode/CheckProperties` | roundtrip; malformed JSON, unknown node kind, duplicate/unknown property, noncanonical trailing whitespace | GO for known v0.1 |
| Source/evidence and exact fields | `WriteTyped/ReadModule`, `CheckModule` | source and signed width roundtrip; null source, asserted evidence refused | GO for source-presence checks, NOT independent provenance |
| Exact widths, signedness and operators | `CheckModule` op switch | signed add; shift/saturate/width mutation | GO for opcode table above |
| One output driver, exclusive instances | `Drive`, preflight | complete drive; multi-driver/unknown instance/mixed ownership | GO for restricted topology |
| Clock/next/enable/reset | `ClockDomains`, `CheckModule` | 1-edge clocked register; falling/missing clock, async/incorrect reset, 8-bit enable mutation | GO for bounded contract only |
| Memory/4-state/traps | `CheckModule` & structural preflight | X on 2-state, memory Undefined RDW; unsupported op | NO-GO |
| Cycles and limits | `HardwareIrStructuralPreflight` preceded by bounds | comb and module-cycle tests; graph size bounds | GO for bounded inputs |

## Diagnostic codes

- `HWI0100…HWI0109`: existing structural preflight failures.
- `HWI0300` bounds/profile/evidence; `0301` source/contract; `0302` opcode/type; `0303` driver; `0304` explicit clock/reset/next; `0305` unsupported time; `0306` memory; `0307` instance; `0308` X/unsupported semantics.
- `HWI0400` malformed/unknown key; `0401` version/domain; `0402` unknown kind/collection ownership; `0403` noncanonical wire bytes; `0404` stale/foreign digest.

## Reproduction

```sh
dotnet --info
dotnet restore tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj
dotnet build tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj --no-build -c Release
git diff --name-only origin/main...HEAD
```

Local dotnet is **NOT RUN** (host has no installed `dotnet`). Workflow `cw-p03-hwir.yml` runs these commands on GitHub. Full solution build, independent formal proof, CIRCT, Icarus, Verilator, Golden equivalence: **NOT RUN** / not claimed.

## Integration gates, GO/NO-GO

- INT-01 (P03+P04): builder/validator port and RAM contracts must be reconciled by a later serial owner; do not modify Components now.
- INT-03 (P03+P05+P02): frontend & evidence assembly linking require a later serial owner; do not claim independently verified bindings.
- INT-07/09: clocked RTL and memory cycle differential are deferred until P17/P00/P06 and explicit memory wiring model.
- Existing `tests/CircuitWeave.HWIR.Preflight.Smoke/Program.cs` asserts the *old* `NotImplementedException` behavior of `FailClosedHardwareIrValidator`. Since the file is owned outside P03, do not alter it in this PR. Its legacy assertion will fail once the real validator returns a refusal instead of throwing. This requires a separately owned compatibility-test update; it is **not** a reason to reintroduce a stub or fake PASS.

**GO** only for tested candidate HWIR canonical identity and bounded profiles. **NO-GO** for full HWIR, memory, 4-state, RTL synthesis/equivalence or acceptance. CI failure (including the legacy assertion) blocks merge until resolved by authorized owner.
