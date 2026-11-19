# CW-INT-10 — Frozen verification material / bounded Golden source oracle

**Owner:** CircuitWeave Core / Verification. **Scope:** S2 and S6, exact pinned scalar
`YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord(ulong, ulong)`. **Status:** PARTIAL —
capture and fail-closed source/PE/PDB qualification implemented; no independently
qualified production Golden build or RTL/formal runtime is available from this PR.
Not a full CPU or physical-design completion.

## Baseline and trust boundaries

- Audited 2026-11-19: CircuitWeave `master@555672232e46cb4e8b157e2d1b1db1e873c4194e`
  (older baseline `58a7c44c3353a9c95108192224b5ea190f96464b`).
- HardwareBridge `master@94f59223b36659c9162620224f91349ac79fb896`
  (older baseline `c66d2ec2bb8a06e29ced1d884c98a055054b4a26`).
- Golden pinned read-only `HybridCPU-v2@6946ccab9d888f7dae0a4d8e18480f436138acd9`;
  file `HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs`,
  Git blob SHA-1 `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`.
- `hwbindings/v0.2`, `hwbindings.lock/v0.1`,
  `cw.verification.addword-vectors/v1`, `cw.verification.evidence/v2`.
  Existing `HardwareVerificationLadder` and P02 evidence authority are unchanged.
  No `Verification2`, registry, generic delegate loader or custom executor.

`FrozenSessionVerificationMaterialProvider` receives Core-owned
`VerificationSessionCapture` with canonical manifest/lock, previously admitted
resolution/target/HWIR, exact source/PE/PDB/reference paths, RTL set and approved
tool pins. It refuses absent/stale bytes, workspace escapes, symlinked ancestors,
missing complete primary/body/metadata closure, unsupported clocked bindings or
unversioned PDB prerequisites. Paths are rehashed; source and all closure bytes are
copied with create-new writes into `<session>/cw-int10-frozen/`. Source files are
**read only**; the provider writes exclusively inside the owned Core session.
A second capture at that path refuses overwrite. Original paths, frozen paths and
approved executable pins are replayed by the existing ladder after tool execution.
File hashes are SHA-256 lowercase; a hash is an integrity pin, not a signature.

The frozen RTL directory is used by the existing simulator adapter and ladder;
the original and copy must still match their pins at completion. The capture
contains `manifest.json`, `resolution.json`, `target.json`, a complete RTL
input manifest, `vectors.v1.json`, source, lock, canonical HWIR, PE, PDB and
closure files. The vector **payload SHA-256** is separately compared before
evaluation to reject truncation, substitution or reordering; generated manifest
bytes and original files are checked after execution. New source material status
is `Blocked` on any mismatch, not accepted evidence.

## Exact scalar Golden oracle and qualification

`PinnedAddWordOracle` is a typed, deterministic independent evaluator for
`uint sum = unchecked((uint)op1 + (uint)op2)`; result is a signed 32-bit
sign-extension to 64 bits. It does **not** invoke a `Func`, parse a method
name from JSON, load the Golden assembly or run arbitrary user code. It
refuses other selectors, widths, signedness profiles, stateful contracts,
noncanonical vector encodings or unsupported methods. The 22-case deterministic
vector set includes zero, +1, 32-bit wrap and sign boundary, negative values,
ignored high halves, and fixed SplitMix64 seed `4c3a9d0217f6b805`.
Input names `lhs`/`rhs` and output name `result` follow the current scalar
HWIR contract. Vectors are input stimuli, **not proof** of RTL behavior.

`PinnedAddWordOracleProvenanceGate` is independently instantiated. It refuses
attestation **unless** it is supplied an explicitly reviewed
`IIndependentBindingSourceVerifier` (P02 owner) that independently re-derives
the selected method, exact source/body/assembly/reference bytes, contract,
toolchain and target. It additionally checks the exact historical Git blob,
Roslyn v1 symbol fingerprint, matching PE metadata signature, PE→portable-PDB
CodeView ID, SHA-256 PDB document checksum and selected method's source
sequence point. A mere PDB filename, successful compiler exit, matching user
JSON, Bridge `Observed` delegate, SHA checksum or valid PE is insufficient.
The authority receipt is scope-specific; no verification stage or binding is
promoted by the gate itself.

**Important limitation:** a source map alone cannot prove compiled IL semantics.
The P02 verifier must independently establish trusted C# source/assembly and
owned method-body provenance. A compiler-built PE/PDB snapshot, independent
reconstruction and reviewed verifier are prerequisites to any GoldenVectors
attestation. Default configuration (no verifier) always returns
`null` → `HWV0620 Blocked`. The bridge-side `TrustedAddWordOracleV1`
remains `Observed`, not a qualified Golden oracle.

## Stateful / isolated execution status

No generic/stateful Golden host is installed in this slice. Logical cycles,
clock domain, reset polarity/priority, initial state and memory-side effects
are required by a future versioned stateful contract. Their absence is
`HWV1001 Blocked`, never inferred from a scalar method. Stateful Golden replay
needs a separately approved OS-isolated bounded host through the existing
ToolBridge (CW-INT-14), including timeout, cancellation, process-tree/memory
budgets and executable pins. Arbitrary in-process delegate hangs are disallowed
by the strict oracle type gate, not controlled with a fake timeout.

## Migration / integration

1. After CW-INT-03/04/05 has produced an actual source-bound session, inject its
   owner-managed paths and complete current closure file map through
   `VerificationSessionCapture`; use a fresh owned workspace per capture.
2. Construct `FrozenSessionVerificationMaterialProvider` and
   `PinnedAddWordOracle`; inject an independently reviewed P02
   `IIndependentBindingSourceVerifier` into
   `PinnedAddWordOracleProvenanceGate`. No default trust.
3. Pass these instances to the existing `HardwareVerificationLadder` DI
   constructor with an independently approved RTL simulator and external stage
   verifier/attestation gate. A missing simulator, verified PE/PDB, ToolBridge
   pin or native executable remains `Blocked`/`NotRun`.
4. Do not use this provider for stateful CPU sources or bypass the P02/P08
   accepted RTL gate. Candidate emission, independent functional acceptance,
   target observation and physical signoff remain four distinct decisions.

Existing `IVerificationMaterialProvider` and `IGoldenHardwareOracle`
interfaces are retained; legacy P06 fixture material without frozen fields is
supported. Existing v2 evidence schema is unchanged. New optional
`VerificationMaterial` frozen/pin fields are additive.

## QA and provenance

Dedicated existing regression project:

```bash
dotnet restore tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet build tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-build --no-restore -c Release
```

Cases include actual snapshot hashes and source restored byte-for-byte,
immutable replay of source/lock/HWIR/RTL/tool pins, sign-boundary and
high-half cases, wrong overload, PE/PDB absence, arbitrary injected oracle,
truncated/reordered vectors, stale lock, mutated original source and
cancellation. Existing P06 also covers fake formal PASS, mismatch witnesses,
RTL mutations, trace ordering and independent-tool refusal.

At authoring time the execution host has **no dotnet SDK**; no local exit=0
is asserted. GitHub Actions `cw-p06-verification` on the PR is the required
separate build/run gate; attach exact jobs, logs and SHA on completion.

**Downstream Blocked:** CW-INT-03 source/compilation facts current verification,
CW-INT-04 independently qualified PE/PDB/source closure,
CW-INT-05 Core-owned session injection, CW-INT-11 native RTL/formal/equivalence,
CW-INT-12 evidence promotion, CW-INT-13 full clocked CPU, CW-INT-14 OS
isolation, CW-INT-15/16 FPGA/ASIC. No full completion or `Verified` claim.
