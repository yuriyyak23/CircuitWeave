# P00 — restore bounded CIRCT hw/comb → candidate SystemVerilog

## Scope and provenance

Standalone recovery from [stacked PR #15](https://github.com/yuriyyak23/CircuitWeave/pull/15);
base is **current main** at task start, 4119439cbab0836d0452a81becd530c663b81887,
not PR #15's feature-branch base. No merge/cherry-pick of its original workflow,
original tests or architectural docs: the new tests/workflow/doc have independent P00-owned paths.

The one supported hardware profile is 2-state scalar, one source-owned
combinational HWIR module with one explicitly driven output, no hierarchy,
no constants, no clocks, no registers, no memory, no unknown opcodes.
CIRCT is a CLI-first backend, not the authority for C# semantics. The
Golden oracle is exactly two **unaltered** method ASTs (AddWord and
SignExtendWord), not an original full CPU assembly build.

Gold source: yuriyyak23/HybridCPU-v2 at
6946ccab9d888f7dae0a4d8e18480f436138acd9;
git blob c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc;
path HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs.

### Requirements → method → positive/negative/mutation → gate

| Requirement | Implementation | Test/CI | Gate |
|---|---|---|---|
| Canonical, immutable HWIR admission | ScalarCirctMlirLowerer.LowerToMlir re-runs ScalarCombinationalHardwareIrValidator and compares CanonicalDigest | Golden projection emits hw.module/comb.add/extract/replicate/concat; stale digest, unknown opcode, malformed sign extension, missing ref, register, memory refuse HWC0701 | Candidate only |
| Stable SSA / topological emission | ScalarCirctMlirLowerer.LowerToMlir orders dependency edges; unsigned wrap add, strict trunc, sign/zero extension, width-preserving bitcast alias, exact hw.output | Reversed node declaration order must produce identical MLIR and HWIR hashes; dangling refs fail | Candidate only |
| Public lowering entry | CirctMlirLowerer.LowerToMlir delegates to restricted lowerer | Real Golden MLIR; incorrect BackendId gives HWC0700 | Not general-purpose seq/memory backend |
| Fixed CIRCT tool and fail-closed execution | CirctScalarCandidateEmitter.EmitCandidateAsync requires Linux absolute workspace, exclusive CreateNew MLIR file, existing PinnedProcessToolBridge, 2-minute timeout, 1 MiB output bound, exact release banner + pinned executable SHA-256 on both probe and export | Real circt-opt --version and --export-verilog; unregistered/wrong-hash/version, nonzero exit, truncated output and missing module reject HWC0705–HWC0708 | Candidate SV only |
| Accepted RTL requires independent verification | CirctCliBackend.EmitAsync returns Accepted=false, no files, diagnostic HWC0709 | Explicit test of denied accepted backend | **NO-GO for accepted RTL** |
| Deterministic artifact replay | same Golden bytes/manifest/tool → scalar MLIR and CIRCT SV SHA-256 | Two real CLI invocations and digest equality, source/projection/closure/HWIR/RTL hashes printed | Sample evidence only |
| Independent differential/mutation | P00 recovery harness compiles unaltered Golden method AST to .NET oracle, then generates a SystemVerilog TB; dedicated workflow runs Icarus | 100 boundary cross-product + 2048 seeded pairs = 2148 vectors; separate mutant forces incorrect DUT result and MUST fail simulator | **GO for candidate only if new P00 CI is green** |
| Exclusivity | dedicated cw-p00-circt-recovery.yml checks git diff origin/main...HEAD paths | Workflow fails for any changed path not exclusively owned by P00 | Merge blocker |

### Diagnostics

- HWC0700 — wrong backend ID
- HWC0701 — candidate fails full validation or digest mismatch (including unknown opcode, width/signedness, missing ref, state)
- HWC0702 — outside this bounded one-output profile / invalid scalar identifiers
- HWC0703 — unbound SSA value or cycle (defence-in-depth; HWIR preflight normally refuses first)
- HWC0704 — unsupported comb opcode (defence-in-depth; HWIR validator normally refuses HWC0701 first)
- HWC0705 — invalid workspace or existing candidate MLIR file
- HWC0706 — ToolBridge process/registry/time-budget refusal
- HWC0707 — CIRCT export failed, truncated, or did not produce complete scalar_addw module
- HWC0708 — wrong CIRCT release banner, executable hash, or tool identity
- HWC0709 — acceptance-facing backend is explicitly blocked

### Pinned tools and historical reference evidence

**Old run (NOT current PR evidence):** [PR #15 green CI #42744114634](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42744114634),
head bf4ed3a2f7eb66d15bd3ba73757b1e62feff3454:

| Item | Historical actual version/hash |
|---|---|
| .NET SDK | 11.0.100-rc.2.26504.105 |
| CIRCT distribution | firtool-1.160.0, archive SHA-256 1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823 |
| circt-opt | CIRCT firtool-1.160.0 / LLVM 24.0.0git, executable SHA-256 187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e |
| Icarus | 12.0 stable, /usr/bin/iverilog SHA-256 f5036494e3adabe20f064adbcf1717f6de65c4688773899ae08534d09dd80bf1 |
| MLIR SHA-256 | c4fe665f2d32258e475a4a4ee2cf67c14d9d3a0035bce542a2a44e5a313999a3 |
| RTL SHA-256 | 07e6df3f6e67d9912dd566488bb6656d3da0e1be5ad205c31b7430b99e8641af |
| Testbench SHA-256 | 98ce5e7d9e6025f1347d701dfa3fe5e47e2b7359ff5655145688daa839e195e2 |
| Sample result | 2148 Golden C#↔Icarus vectors PASS |
| Fault injection | forced DUT result 0 produced mismatch at vector 1, nonzero vvp; PASS |

The original sample was **not formal equivalence**. The simulator binary and
package are checked in CI as previous pinned hashes; simulator transitive
dependencies/runtime environment are not a fully qualified independent
verification lock. This is not accepted RTL, binding verified, or CPU synthesis.

### Reproduce

From checkout of the P00 branch on Ubuntu Linux (with .NET SDK per global.json,
pinned CIRCT release and Icarus installed exactly as in dedicated workflow):

```bash
dotnet restore src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj
dotnet build src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj --no-restore -c Release
dotnet restore tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj
dotnet build tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj --no-restore -c Release
mkdir -p "$PWD/candidate-work"
dotnet run --no-build -c Release --project tests/CircuitWeave.P00.Circt.Recovery/CircuitWeave.P00.Circt.Recovery.csproj -- \
  pinned-golden/HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs \
  samples/HybridCPU/bindings.v0.2.json \
  "$CIRCT_OPT" "$PWD/candidate-work"
iverilog -g2012 -s tb -o "$PWD/candidate-work/sim.vvp" \
  candidate-work/scalar_addw.sv candidate-work/tb.sv
vvp candidate-work/sim.vvp
git fetch origin main
git diff --name-only origin/main...HEAD
```

### New P00 run log — real execution

[First P00 dedicated green run #42748215413](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748215413)
on branch head e89194e2fe55ef748c40c6063fab9ec816be3e66,
2026-11-10. Build of CIRCT library and recovery console project: **0 errors**.
The run checked the exclusive P00 paths, pinned Golden commit/blob,
CIRCT release banner/archive/executable SHA-256, Icarus 12.0 binary SHA-256,
and actually executed circt-opt → iverilog → vvp. The test executed negative
cases (malformed candidate, unregistered tool, bad hash/version, nonzero tool
exit, truncated output, accepted-backend refusal) and two deterministic CIRCT
exports.

| Reproducible artifact | SHA-256 from new P00 CI |
|---|---|
| Golden source bytes | f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe |
| Golden Git blob SHA-1 | c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc |
| Binding authoring manifest (v0.2) | d0f85c17ba4662128ca6b42e95c91ae67dbad36c0c88399f05bcad0f6ea3f458 |
| Example lock JSON (NOT verified evidence) | ba13655b754bfd63972b46947682c2a233896b20062fa124d3ac0e9aa3db4131 |
| Roslyn projection source | 5e2e863903eabffa923faac5a7339d8a0e5d098425867678cec9d80c890d2593 |
| Owned closure | 4ccd65f94c2f86c6c9e384529e768ffcf8d8b2e3dadbc4cd0b7c1603fc005258 |
| Selected symbol | ffde0f839ea751c98de2c5821cc6d6ea6b98b8eb2761cd14b5aaf7c8886ec4af |
| HWIR canonical | 2e16b4bf19c997118c40fe3730f521789c9faa708d1343a46a9c2739c96e5878 |
| CIRCT MLIR | c4fe665f2d32258e475a4a4ee2cf67c14d9d3a0035bce542a2a44e5a313999a3 |
| CIRCT SV | 07e6df3f6e67d9912dd566488bb6656d3da0e1be5ad205c31b7430b99e8641af |
| Icarus testbench | 98ce5e7d9e6025f1347d701dfa3fe5e47e2b7359ff5655145688daa839e195e2 |

**Replay comparison:** new MLIR and SV hashes exactly match previous
PR #15 green run (#42744114634). Independent sampled simulation:
**PASS 2148/2148**. Injected incorrect output: vvp reported
"Golden/RTL mismatch at vector 1" and exited nonzero — mutation gate PASS.
This is not accepted RTL and does not prove full CPU or formal equivalence.

The local executor itself has no .NET/CIRCT/Icarus binaries and could not
run restore/build natively: **local NOT RUN**, but the linked P00 CI
performed restore/build/simulation. Later documentation-only pushes must
be checked for their own latest workflow status.

### Pending integration / strict No-Go

INT-04 (P00 + P08 + P06): acceptance-facing orchestration, independently
linked target/lock/evidence and trusted verification ladder MUST be integrated
in a separate serial PR. No edits outside P00 ownership here.

No formal proof; no complete HybridCPU compile or equivalence; no sequential
clock/memory model. Successful restore/build/sampled vectors never set
HardwareBackendResult.Accepted=true or mark a binding verified.

### Local WSL2 replay and Studio viewer handoff — 2026-11-13

This is a local follow-up to the upstream CI record above; it does not alter
producer source or claim a producer checkout revision (the local producer copy
has no Git metadata). The pinned Golden source was restored by commit and
verified by blob SHA-1 and SHA-256. CIRCT firtool 1.160.0 archive and executable
hashes, binding manifest hash, Icarus/VVP versions and binary hashes were
recorded in the Studio ExTool artifact pack. The P00 recovery runner was
published self-contained for Linux x64 from .NET SDK 11.0.100, then run under
WSL2. The live run produced candidate HWIR/MLIR/SystemVerilog, compared the
independent C# projection against candidate RTL for **2,148/2,148 vectors**,
and rejected a forced-zero DUT mutation at vector 1. A separately instrumented
copy of the generated testbench produced the VCD used for the Studio preview
and explicit GTKWave launch. Studio kept the result at `RTL verification
NotRun`.

This local replay is a bounded AddWord projection and sampled simulation. It
does not qualify the full CPU, accepted RTL, formal equivalence, binding
verification, or evidence promotion. The P00 source is unchanged. The artifact
pack is local and candidate-only; its README and SHA256SUMS list exact files.
