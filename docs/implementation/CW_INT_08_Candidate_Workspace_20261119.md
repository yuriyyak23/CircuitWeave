# CW-INT-08 — candidate workspace sealing (partial implementation, v2 post-merge hardening)

**Scope:** CircuitWeave Core-owned S5, bounded 2-state scalar `hw/comb` only.
**Status:** **PARTIAL / BLOCKED**, not a completed CW-INT-08 and not independently accepted RTL.
**Baseline reviewed:** `master@555672232e46cb4e8b157e2d1b1db1e873c4194e` (2026-11-19, after planning PR #1).
**SDK contract:** `global.json` — `11.0.100-rc.2.26504.105`; this host has no `dotnet`.

## Change / production boundary

`CirctCandidateWorkspace` is a candidate-only file transport for the **existing**
`CirctScalarCandidateEmitter.EmitCandidateAsync`. It is not another compiler,
executor, registry, source verifier, evidence gate, or native launcher.

1. Re-run `ScalarCirctMlirLowerer` against the same `HwValidatedDesign`.
   It revalidates canonical semantic admission before trusting the supplied
   CIRCT result. Compare canonical HWIR SHA-256, scalar admission SHA-256,
   declared source identity SHA-256, complete MLIR bytes/digest, exact module,
   exit codes and **the existing qualified executable hash**.
2. Accept only the same narrow one-module, one-output, no-register/no-memory
   scalar profile. An emitted `.sv` must be nonempty, <= 1 MiB, have its
   exact SHA-256, and contain exactly one recognizable named module/endmodule.
   This is **structural preflight, NOT a SystemVerilog syntax parser**.
3. Materialize `<module>.sv` and `<module>.f` (LF-delimited one relative
   `.sv` path) under a **caller-owned existing absolute workspace**.
   `FileMode.CreateNew` refuses overwrite, including existing symlinks;
   explicit workspace ancestor symlink checks refuse links. A failure after
   writing one file may leave an unqualified partial file; retries never
   overwrite it. Caller must create a fresh session workspace.
4. Reopen and read the **actual file bytes**; return one `RtlSourceFile`
   with SHA-256 computed from disk, a pinned relative filelist digest, and
   `LoweringDigest` covering version, canonical HWIR, admitted HWIR, MLIR,
   CIRCT binary pin, stable version-banner hash, logical tool ID, RTL name/hash
   and ordered filelist name/hash. Workspace-specific audit identities are
   deliberately separate from this portable candidate lowering digest.
   `Recheck` rereads SV and filelist, refuses path/drift/symlink/tampering,
   and recomputes the versioned provenance digest.
5. The existing P00 *test-only* Golden AddWord → pinned native CIRCT
   harness now calls `Materialize` on its **real P00 emitter output**, tests
   byte-identical replay and negative mutations, and compares original Golden
   source bytes after emission. Historical P00 fixture and `tb.sv` remain
   compatible. No Golden source or HardwareBridge producer files are changed.

**Current contract:** `cw-int08-scalar-files/v2` (replaces unqualified v1). `Receipt.TrustState=CandidateOnly`.
`HardwareBackendResult.Accepted=true` produced by `Materialize` means
**candidate emitted**, per existing backend SPI; it is **not** an independent
acceptance, Verified binding, or physical signoff. HWC0715 = stale/malformed
emitter input; HWC0716 = unsafe, missing or mutated workspace artifact.

## Post-merge corrective integration — v2 (2026-11-19)

**Why this follow-up is mandatory.** Merged PR #8 shipped `Materialize`
with a digest framed using LF (`"\\n"`) but `Recheck` framed its
expected digest with the two literal characters backslash + n
(`"\\\\n"`). Consequently a correct candidate would be rejected by
the `Materialize -> Recheck` path with HWC0716 every time. This is a
deterministic source-level defect, *not* an observed successful native run.

**New contract:** `cw-int08-scalar-files/v2`; no automatic v1 receipt
migration. The v1 receipt is not accepted by the v2 seal: rederive using a
fresh, real P10-audited CIRCT emission. The emitted SV bytes and one-entry
LF filelist are unchanged; the computed lowering digest changes by design.
The current sender/consumer signatures remain source-compatible: the
`CirctScalarCandidateArtifacts` positional constructor is unchanged, with
two additional optional init-only P10 `ToolAuditRecord` fields, and
`Receipt` adds corresponding init-only audit fields and digest pins.
However `Materialize` now *requires* both real observations. Older synthetic
or foreign adapters without the P10 audit refuse HWC0715. This is intentional.

**Validated tool observations:** require qualified executable hash,
matching logical tool IDs, successful exit (0), no output truncation,
successful P10 diagnostic code, well-formed input/stdout/stderr hashes, export
stdout hash equal to real emitted SV and export stderr hash equal to the
captured stderr string. The version and export audits are preserved with their
domain-separated deterministic audit digests. The portable lowering digest
binds version stdout hash plus binary/tool ID, but not workspace-scoped
`InputSha256` because that input fingerprint includes the absolute workspace
path. This preserves byte-identical candidate lowering replay across different
workspace roots, while retaining exact per-session process observations.

**Consumption:** `RecheckAgainstDesign(validatedHwir, receipt, workspace)`
repeats scalar semantic admission and canonical HWIR/MLIR derivation and then
re-reads the actual RTL and filelist. Plain `Recheck` revalidates tool
observation, file bytes, paths and v2 hash chain. Neither API proves that
external source files stayed unchanged; P02 independent source ownership
still checks those bytes. Native tool supply-chain assertions and P10
observations are **not signed isolation attestations** or an RTL equivalence
proof.

**Additional negative tests** in the *existing, real-positive P00 native*
harness: missing audit, wrong tool ID, invalid input SHA, nonzero audited
exit, substituted process observation, malformed module with fake commented
endmodule, trailing injected SV, stale HWIR/seq register, modified audit
receipt digest and same-byte deterministic replay. Only the negative
fixtures forge P10 data in order to verify refusal; they never generate a
claimed positive native PASS.

**Execution remains blocked** until CW-INT-14 supplies a qualified isolated
launch and CW-INT-05/06 dependencies are independently qualified.
`CirctCliBackend.EmitAsync` continues HWC0709: no implicit invocation,
no accepted RTL, no Verified status. Run the exact build/P00 Golden native
commands below on an eligible isolated Linux host. Current local SDK/CIRCT
availability was checked separately; no current native exit, RTL SHA or
new test PASS is available yet.

## Native execution boundary: explicit blocker

`CirctCliBackend.EmitAsync` **still returns HWC0709**. There is deliberately
no opt-in constructor bypassing this refusal and no new native execution in
the production Coordinator. This is **not full implementation of CW-INT-08**.

The current `ExternalToolActionPlanner.ExecuteApprovedAsync` unconditionally
refuses `CW-EXT01-ISOLATION`: the existing
`PinnedProcessToolBridge` checks executable identity and time/output bounds
but does not supply CPU/RSS/kernel containment, file-TOCTOU controls or a
reviewed isolation attestation. **CW-INT-14 must land and pass live tests
before the existing CIRCT emitter can be bound to `IHardwareBackend.EmitAsync`
in production.** A test double or a mocked successful process is never such
an approval.

The existing *legacy P00 integration harness* separately has a pinned Linux
native invocation, which this PR does not newly authorize for production.
It may run only in its already-defined historical test context; it is not
an isolation proof. CW-INT-05's owned-session composition and CW-INT-06's
generalized semantic frontend are also not established by this slice.
No candidate is automatically promoted through P06/P02. Downstream
CW-INT-09, -11, -12, -13, -15 and -16 remain **Blocked**.

## Compatibility and migration

- Existing `IHardwareBackend`, `HardwareBackendOptions`,
  `HardwareBackendResult`, Coordinator, CLI and Studio signatures **unchanged**.
- Legacy `new CirctCliBackend().EmitAsync(...)` remains fail-closed (HWC0709).
- The P00 emitter API and its fixed CIRCT CLI argv remain unchanged:
  `--version`, then `--export-verilog <content-hash>.mlir -o /dev/null`.
- Current P00 qualified tool pin: `CIRCT firtool-1.160.0`,
  `circt-opt` SHA-256
  `187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e`.
  `ToolchainPath` is not a replacement for pinned isolated tool identity.
- Following CW-INT-14, an approved integration should pass the
  `HardwareBuildSession.WorkspaceRoot` (not a Golden source directory),
  invoke the existing emitter with exact tool pins through the qualified
  isolated host, call `Materialize`, recheck after native lint and again
  before independent ladder/evidence promotion, and preserve candidate status
  until P06/P02 independently accept. No fallback to text-only fixture mode.

## Verification and reproducibility

The checked-out host in this session has **no .NET SDK, circt-opt, iverilog
or external network/Git clone**. Consequently all compile, native and
runtime regression results for this branch are **NotRun**, not PASS. The
following commands are for a prepared, isolated and **explicitly approved**
qualification host; do not execute native steps before the CW-INT-14 gate.

```bash
dotnet --info
dotnet restore tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj
dotnet build tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj --no-restore -c Release
mkdir -p "$PWD/candidate-work"
dotnet run --no-build -c Release --project tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj -- \
  pinned-golden/HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs \
  samples/HybridCPU/bindings.v0.2.json "$CIRCT_OPT" "$PWD/candidate-work"
sha256sum candidate-work/cw-int08-session/scalar_addw.sv \
  candidate-work/cw-int08-session/scalar_addw.f
cat candidate-work/cw-int08-session/scalar_addw.f
iverilog -g2012 -s tb -o "$PWD/candidate-work/sim.vvp" \
  candidate-work/scalar_addw.sv candidate-work/tb.sv
vvp candidate-work/sim.vvp
```

The test-only harness covers wrong CIRCT version/hash, prohibited loader env,
missing registry pin, nonzero tool exit, timeout/truncation, wrong source/HWIR
digest, unsupported registers/memories, malformed/empty SV, candidate tampering,
filelist mutation, unsafe relative path, workspace link, collision/overwrite,
replay equality and Golden byte invariance. **These tests have not executed
for this branch on this host.** Post-emission syntax/lint requires real
`iverilog`/qualified parser; a module/endmodule preflight cannot replace it.
Additional tests for nested filesystem races, native process-tree containment,
CPU/RSS and full SystemVerilog grammar are blocked by isolation/tool prerequisites.

The parent P00 historical CI receipts documented in
[P00_CIRCT_RECOVERY.md](P00_CIRCT_RECOVERY.md) are earlier sample runs, not
new CW-INT-08 evidence. No current binary exit code, current generated RTL
SHA-256 or current mutation PASS can be asserted until the commands above
actually execute with captured logs.

**References:** [CW-INT master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md),
[CW-INT dependency package](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md),
[Core P00](P00_CIRCT_RECOVERY.md), [P08](P08_Orchestration_Acceptance.md),
[EXT11 isolation findings](EXT11_IsolatedFlow.md), [P16](P16_Processor_Traceability_20261114.md),
[planning PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1),
[HardwareBridge planning PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4).
