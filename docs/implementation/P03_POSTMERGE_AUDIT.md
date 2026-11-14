# P03 post-merge review — bounded HWIR safety follow-up

Reviewed merged [P03 PR #17](https://github.com/yuriyyak23/CircuitWeave/pull/17)
against current main base `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` (2026-11-10).
All modifications remain within P03's exclusive HWIR, P03-test and documentation paths.
This is **candidate-only** validation, not CIRCT RTL proof or HybridCPU acceptance.

## Confirmed defects and repairs

| Defect in merged P03 | Severity | Exact change | Positive / negative or mutation evidence | Gate |
| --- | --- | --- | --- | --- |
| Structural preflight followed null ports from a referenced module, null constant type, null operation/mux dependencies and null instance mappings; these could trigger `NullReferenceException` or `ArgumentNullException` rather than HWI refusal | P0: fail-closed reliability | `HardwareIrStructuralPreflight.Check` makes a complete, globally bounded shape pass *before* traversing any module graph or references; preserves HWI010x codes | Existing valid scalar/clocked/hierarchy smoke; new malformed parent/child, null type/operands/mux, invalid instance map tests | No raw exceptions for these malformed inputs |
| Canonical writer permitted duplicate module, port, node, clock-domain and evidence identifiers or collisions between ports, nodes and instances; sorting by duplicated IDs preserves ambiguous input ordering | P1: non-unique identity | `CanonicalHwirCodec.Encode/Unique` refuses duplicate/empty identifier and mixed symbol ownership with `HWI0405` | Existing stable canonical byte/hash replay; five duplicate ID/evidence and ownership mutation tests | No digest for ambiguous identity |
| Identity encoder could serialize missing mandatory typed node fields or null declared contract ports into bytes that its own strict reader would refuse; `ComputeSha256` could thus return an unusable hash | P1: codec self-roundtrip gap | `CanonicalHwirCodec.Encode/WriteNode` checks mandatory fields and contract-port shape before hashing and uses typed `HWI0400` refusal | Existing canonical scalar/hierarchy/evidence roundtrips; new null constant type, operand list and contract-port hash mutations | Bytes emitted by the encoder must be decodable under its own wire contract |
| `HwPortContract.ClockDomain` was silently ignored on data ports | P1: temporal meaning silently unqualified | `BoundedHwirSemanticValidator.CheckModule` refuses unbound data domains with `HWI0304` | Existing positive comb/one-clock fixture; wrong-domain mutations for both profiles | Explicit bounded domain only |
| Register with non-null `Enable` passed even though current v0.1 has no encoded priority between synchronous reset and enable | P0: incomplete temporal semantics | `CheckModule` refuses all enabled registers until a versioned reset-vs-enable priority contract is modeled and tested | Existing synchronous active-high rising-edge fixture remains positive; correctly typed 1-bit enable now negative with `HWI0304` | No invented reset/enable priority |
| A clocked module advertised latency=1 but could wire its output directly from a same-cycle input while keeping an unused register | P0: false temporal admission | `CheckModule` requires each clocked output driver to connect directly to a register ID, with `HWI0304` refusal for bypass | Positive registered output retained; new input-to-output bypass mutation | No 0-cycle path under latency=1 contract |

Clocked outputs are now constrained to direct registered drivers as well as explicit reset/edge semantics. This is a conservative restriction. Enabling register + synchronous reset later requires an explicitly versioned control contract, a matching evaluator/backend, mutation of the priority, and independent cycle evidence. Width checking alone is insufficient.

## Existing evidence and reproducible commands

- Prior P03 final merged-head workflow [`cw-p03-hwir` #42749711240](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749711240): **PASS** (previous SHA `cb55937f2d7787c802bcb842628b43991a4c30ce`), includes Release restore/build and deterministic smoke.
- Same P03 head: `hwir-scalar-semantics`, `golden-addword-hwir`, `scalar-reference-evaluator`, `roslyn-scalar-effects`: **PASS**.
- Same P03 head: `net11-scaffold` and `hwir-structural-preflight`: **FAIL** because their read-only tests expected a now-removed `NotImplementedException` from `FailClosedHardwareIrValidator`. This remains a *separate authorized integration/test ownership issue*; replacing the real validator with a stub would violate fail-closed.
- This follow-up head: `dotnet restore/build/run` locally **NOT RUN** (no installed local SDK). CI statuses, precise head SHA, and any correction commits must be recorded in the draft PR when available.
- Full `dotnet build CircuitWeave.slnx`, Yosys/formal, CIRCT, Icarus, Verilator, Golden CPU differential: **NOT RUN**; no equivalence or accepted RTL is claimed.

```sh
git fetch origin main
dotnet --info
dotnet restore tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj
dotnet build tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj --no-build -c Release
git diff --name-only origin/main...HEAD
```

## Reviewed remaining boundaries / deliberate NO-GO

- `ScalarCombinationalHardwareIrValidator` retains a **separate legacy** `CircuitWeave/scalar-candidate/v1` digest calculation, consumed by existing Golden, backend, CLI, verification and publishing components. Replacing it here would silently migrate content identities and change cross-assembly behavior without a versioned adapter. This follow-up does not alter its hash. **Serial integration gate**: explicit versioned legacy-to-`CircuitWeave/HWIR/canonical/v1` digest conversion + cross-repository/artifact compatibility tests; until then, the two hashes are *not interchangeable*.
- `HardwareIrStructuralPreflight` checks structural shape only; `FailClosedHardwareIrValidator` is required for positive candidate admission. A semantic admission is not trusted independent source/evidence verification.
- Memory RDW/collision and port geometry, 4-state propagation, IP, floating point, shifts/saturation, external proof/lock/target matching, and arbitrary timed hierarchy remain **NO-GO**.
- `HwValidatedDesign` is a public data record and `CanonicalHwirSerializer.Serialize` confirms identity/digest coherence only; no caller should infer independent admission, artifact provenance, or accepted RTL from a matching digest.

**GO** for bounded 2-state combinational and explicitly no-enable rising-edge clocked *candidate* checks if the new dedicated CI is green. **NO-GO** for full HWIR, actual sequential equivalence and accepted RTL. **NO MERGE** while any required CI remains red or the legacy test ownership incompatibility remains unaddressed.
