# EXT02 — CIRCT scalar candidate and independent Verilator lint

**Status: candidate-only / NOT RUN native EDA.** Base: CircuitWeave main at 4457b4f7222b3325154365e43ca30092d0bd51d3; PR #48 and #49 merged. Ownership: CIRCT backend + isolated EXT02 test/CI/docs, no edits to Studio, source admission, HWIR, ToolBridge, verification authority or common solution. Normative inputs: [External Tools Roadmap](../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md), [G0–G8](../roadmap/circuitweave/08_Audit_Implementation_Gates.md), merged provider scaffold and P00/P10.

## Implemented boundary

The existing ScalarCirctMlirLowerer still handles one revalidated, two-state scalar combinational HWIR candidate. It emits hw.module/hw.output; comb.add/sub/and/or/xor, comb.extract, comb.replicate, comb.concat and hw.constant, with an equal-width bitcast SSA alias. Signedness is handled by explicit sext/zext, not by CIRCT signless integer type inference. Ordinal-name ordering of module ports makes the ABI independent of module port-list order. **Limitation:** the existing scalar validator serializes `Contract.Ports` in input order, so permuting that contract list changes the scalar admission digest and MLIR digest even when canonical HWIR wire bytes are identical; fixing its schema is outside this package's allowlist. A nonempty clock-domain list is explicitly refused.

The existing CirctScalarCandidateEmitter now accepts any safe top-module name, not only scalar_addw. It uses only the existing IHardwareToolBridge and explicitly named, version- and SHA-pinned CIRCT; it refuses unexpected module count/name, truncated stdout, unknown tool, pin mismatch and failure. The returned artifact carries exact SHA-256 for MLIR UTF-8, SV UTF-8, canonical HWIR wire-domain identity, scalar admission digest and *declared* source origin; it records both CIRCT exit codes and TrustState = CandidateOnly. The backend acceptance-facing EmitAsync still refuses with HWC0709; no fabricated Accepted=true.

The isolated executable fixture is external to Golden AddWord: IndependentScalarFixture.Compute(sbyte, ushort) models sign-extension then XOR. **Important:** its typed HWIR is explicitly hand-authored and independently shape-validated, NOT a Roslyn import or proven source closure. The test includes a coherent change from signed input/sext to unsigned input/zext, preserving valid HWIR shape while changing semantics. Negative cases now assert their *actual HWIR diagnostic codes*, not merely rejection of an old digest; negative-only CIRCT bridge fixtures test wrong-module/truncated/multiple-module/export-hash failure without accepting fake SV. Witness: -128 XOR 0x0023 is 0xffa3 for the C# reference and 0x00a3 for the zero-extension mutant. This detects a candidate semantic difference; it does not prove *generated SV* equivalence.

Optional, explicitly requested native mode emits SV for both candidates using pinned CIRCT, asserts deterministic replay, and calls preprovisioned pinned Verilator with --lint-only and --top-module. It records two lint exit codes and checks the written candidate SV file hashes before and after the lint calls; a syntactically correct wrong-sign mutant may also lint successfully. **Both are candidates.** An independently simulated RTL counterexample, cocotb and independent evidence ladder were not implemented.

## Admitted vs blocked

| Area | Supported | Refused |
| --- | --- | --- |
| HWIR | Exactly 1 scalar combinational 2-state module, max 16 ports and 257 nodes, 64-bit widths, one output, explicit wrap/no-fault timing | Unsupported width/fault/overflow, X/Z, invalid digest, missing source identity, non-scalar graphs |
| MLIR | hw/comb listed above, stable port ABI, explicit sext/zext | seq/register, clock/reset, memory, channel, IP instances, unsupported mux/not/constant lowering |
| CIRCT CLI | Linux only, pinned circt-opt, exact release banner and hash, bounded arguments/time/output | Missing binary, replaced executable, nonzero exit, extra/mismatched module, output truncation, pre-existing MLIR path |
| Verilator | Caller-pinned exact executable/version, SV parser/lint only | Missing pin, refused input, nonzero exit, no claim of semantic equivalence |
| Evidence | Candidate digests and negative tests | Accepted RTL, source or binding proof, target timing/PPA, formal/cycle/full-CPU equivalence |

## Reproduce and exact run-state

From repository root, on .NET 11:

~~~bash
dotnet --info
dotnet restore tests/CircuitWeave.EXT02.Circt/CircuitWeave.EXT02.Circt.csproj
dotnet build tests/CircuitWeave.EXT02.Circt/CircuitWeave.EXT02.Circt.csproj -c Release --no-restore
CW_EXT02_SOURCE_COMMIT="$(git rev-parse HEAD)" dotnet run -c Release --no-build --project tests/CircuitWeave.EXT02.Circt/CircuitWeave.EXT02.Circt.csproj
dotnet test tests/CircuitWeave.EXT02.Circt/CircuitWeave.EXT02.Circt.csproj -c Release --no-restore
~~~

The EXT02 project is an **executable assertion harness** (following P00), not a VSTest-registered suite; dotnet test performs discovery/build but cannot be counted as executed assertions. Real assertions run through dotnet run and fail with a nonzero exit code. It checks determinism, typed gate failures for state, memory, clock, overflow, wrong sign, spoofed digest, bad version and missing tool.

For real native calls an operator needs an approved, isolated Linux runner with root-owned, immutable nonsymlink native executable paths (including ancestors), qualified shared-library dependency closure, an existing empty workspace, and an explicit source commit. Invoke:

~~~bash
export CW_EXT02_SOURCE_COMMIT="$(git rev-parse HEAD)"
dotnet run -c Release --project tests/CircuitWeave.EXT02.Circt/CircuitWeave.EXT02.Circt.csproj -- \
  --native /trusted/bin/circt-opt \
  187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e \
  /trusted/bin/verilator ACTUAL_PINNED_VERILATOR_SHA256 \
  /trusted/existing-empty-workspace "EXACT VERILATOR VERSION OUTPUT"
~~~

All paths and Verilator pin in this example are placeholders, not qualified binaries. Nothing is looked up through PATH by the backend. The dedicated [EXT02 workflow](../../.github/workflows/ext-cw02-circt.yml) builds and executes *offline* tests on PR. Its native job is skipped unless manually dispatched with CW_EXT02_NATIVE_ENABLED=true on a pre-provisioned, tagged trusted self-hosted runner with exact CI vars for both paths/hashes and Verilator version. No native downloads, package installation or automatic execution when opening a project.

| Probe/command | Authoring environment result (2026-11-11) | Status |
| --- | --- | --- |
| GitHub main and PR #48/#49 | main 4457b4f..., both merged | Verified baseline |
| git --version | exit 0, git 2.47.3 | Available |
| dotnet --info | exit 127, dotnet: command not found | Build and tests **NOT RUN** |
| command -v circt-opt, firtool, circt-translate, verilator, slang | all absent | Native EDA **NOT RUN** |
| Native external fixture SV and Verilator lint | No installed pinned tools | **BLOCKED**, not PASS |
| New-head GitHub Actions | Run 42910466717, job 130159478654 failure without assigned runner or executed steps | CI **FAILED / NOT EXECUTED** |
| Independent C#↔RTL oracle and formal gate | Not part of scoped test | **NOT RUN**; accepted RTL NO-GO |

## Pins, SPDX/NOTICE, supply chain, threat model

CIRCT upstream: https://github.com/llvm/circt and https://circt.llvm.org. Reuse P00 release **firtool-1.160.0**, Linux x64 shared archive SHA-256 **1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823**, circt-opt executable SHA-256 **187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e**. License **SPDX Apache-2.0 WITH LLVM-exception**. Separate bundled LLVM third-party notices and library hashes remain an external runner obligation.

Verilator upstream: https://github.com/verilator/verilator and https://verilator.org/guide/latest/exe_verilator.html. License **SPDX (LGPL-3.0-only OR Artistic-2.0)** per upstream dual-license statement. **No globally qualified Verilator executable version/hash is claimed in this PR.** The operator must review and supply both and hash its dependency closure. Native path is blocked without these; a runtime-provided SHA is a pin, **not independent supply-chain approval**.

**SBOM/NOTICE:** this PR vendors no native executable, archive or bundled third-party source and redistributes no new EDA binary. A later approved runner must retain SPDX notices, CIRCT/Verilator exact release and executable hashes, all transitive shared-object hashes, OS image digest and installation provenance in an attested SBOM. No implicit loader environment overrides are allowed.

**Threat model:** malicious HWIR/names, symlink/path substitution, stale digests, tool replacement, truncated output, graph explosion, unsafe environment, untrusted syntax and false elevation to accepted. Controls: source-origin structure + scalar admission, bounded graph, stable HDL identifiers, deterministic MLIR, exclusive temporary MLIR file, tool ID/hash/version, bounded ToolBridge invocation and explicit candidate classification. Linux ToolBridge requires trusted root-owned executable path chains and forbids arbitrary LD_*; it is **not a sandbox**. Path-based Process.Start is not atomic fd execution, and trusted native parser vulnerabilities, shared-library changes, workspace contents and CPU/memory/FS side effects outside the timeout remain risks. Only isolated, explicitly approved CI is eligible. The test harness creates SV files exclusively, not general project scripts; it does not spawn shell or nested build tools.

**Trust boundary:** declared source SHA and HWIR canonical SHA are identity claims, not independently verified closure. CIRCT exit 0, well-formed RTL, stable artifact digests, Verilator lint 0 and the sign-extension witness are insufficient for C#↔RTL equivalence. Only a separate independent evidence authority may promote candidates.

Files changed: CirctScalarCandidateEmitter.cs, ScalarCirctMlirLowerer.cs, tests/CircuitWeave.EXT02.Circt/**, ext-cw02-circt.yml, EXT02_Circt.md. No out-of-allowlist changes. A full Roslyn→manifest→HWIR source proof, functional simulation/cocotb and seq/memory/clock lowering remain explicit blockers owned by later packages.

## Observed draft-PR CI blocker (2026-11-11)

After opening [draft PR #54](https://github.com/yuriyyak23/CircuitWeave/pull/54), its [EXT02 workflow run 42910466717](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910466717) completed with conclusion **failure**. Job 130159478654 reported no assigned runner name, **zero steps**, and completed within seconds; the job-log endpoint returned BlobNotFound. Consequently no dotnet restore/build/run/test command from this new workflow ran; its assertions are **NOT RUN**, not failed test cases or PASS. The optional explicit-native job was correctly **skipped**.

For comparison, unrelated existing workflows on the same head (net11-scaffold 42910466514, cw-p00-circt-recovery 42910466646, hwir-scalar-semantics and others) also immediately failed with no executed steps. This indicates an execution infrastructure/eligibility blocker is possible, but its root cause is **unconfirmed**; no code-level failure diagnosis should be inferred without runner logs. The PR remains draft and **NO-GO** for promotion until an actual successful .NET 11 job and, for native claims, qualified CIRCT/Verilator invocations produce auditable results. 

## Post-merge audit and corrective EXT02 PR (2026-11-11)

**Reviewed merge:** [PR #54](https://github.com/yuriyyak23/CircuitWeave/pull/54), merged 2026-11-10 22:51:43 UTC as `b90e4a7199220f2efc516169f5486eed4ff3d693`.
**Correction branch baseline:** current CircuitWeave main `dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a` (no Studio writes). Analysis covered the 7 merged files and the current HWIR scalar validator, canonical codec, backend API and P10 ToolBridge; all edits remain within the original EXT02 allowlist.

| Finding | Severity | Evidence / why it matters | Correction / acceptance |
| --- | --- | --- | --- |
| Reordering `Contract.Ports` incorrectly expected an equal scalar digest | P0 — reproducible offline assertion failure | `ScalarCombinationalHardwareIrValidator.Validate` hashes `module.Contract` without normalizing its port list; canonical HWIR codec separately sorts contract ports | Test now permutes `module.Ports` and nodes only for the stable digest case, and explicitly asserts the **different** scalar digest and **same** wire digest for reordered `Contract.Ports`; do not change the HWIR contract outside allowlist |
| State, memory, clock, overflow and invalid sign "tests" used stale candidate digest | P1 — false test coverage | The original `ChangeModule` kept the original SHA; HWC0701 was returned before proving which invalid semantics were refused | New direct validator assertions check exact HWI0107, HWI0202, HWI0203, HWI0205 before testing stale-candidate HWC0701; separately valid-but-unsupported `not`, constant and explicit clock-domain cases reach HWC0704/HWC0702 |
| SystemVerilog identifiers could be reserved words | P1 — malformed exported HDL | Legacy `SafeName` omitted keywords such as `bit`, `int`, `class`, `clocking`, `endclass`; user names were not escaped | Extend conservative keyword denylist and add independently scalar-admitted negative keyword fixtures; no generic HDL lexer added |
| `StringBuilder.AppendLine` made MLIR bytes platform dependent | P1 — cross-host digest drift | Windows produces CRLF vs Linux LF; lowerer computes SHA directly from emitted string | Normalize all emitted MLIR to LF before digest; test asserts no CR and checks digest against exact UTF-8 |
| Candidate SV could be changed on disk between export and lint | P1 — stale artifact review | Test wrote `.sv` then invoked Verilator without rechecking the exact file content | Compare full SHA-256 of both written SV files against emitter artifacts immediately before and after lint |
| Fail-closed bridge conditions lacked direct EXT02 negative coverage | P2 | Original EXT02 checked missing tool/bad version only | Negative-only simulated bridge checks mismatched module, multiple modules, incomplete output, truncation and changed export executable hash; no fake success path |
| Allowlist check depended on moving `origin/main` and on merge HEAD | P2 — misleading CI diagnostics | PR merge refs and concurrent main updates can distort a three-dot diff | CI PR job now compares immutable `pull_request.base.sha...pull_request.head.sha`; manual workflow dispatch does not claim a PR diff |

### Verification status and restrictions

**Local audit host:** `git --version` exited 0 (2.47.3); `dotnet --info` exited 127 (no dotnet executable). `circt-opt`, `firtool`, `verilator` and `slang` not installed. Therefore new .NET build, executable test assertions, native CIRCT SV generation and independent Verilator lint are **NOT RUN** locally. A static source review is **not** a substitute for compilation or tool invocation.

**Existing GitHub execution blocker:** PR #54's final [EXT02 run 42910904480](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910904480) failed with no assigned runner/steps. Current main [net11-scaffold run 42923385170](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42923385170) also reported failure without executed steps; the observed GitHub job detail supplies no diagnostic root cause. Confirm new-head CI runner eligibility and rerun `dotnet restore`, `dotnet build`, actual `dotnet run` and `dotnet test` commands before merging a correction. All unexecuted tests are **NOT RUN**, never PASS.

**Scope still blocked:** code corrections do not constitute an independent source-to-RTL proof. A real external `.sv` from the corrected emitter, Verilator lint, sign-extension mutation *kill on emitted RTL*, a validated Verilator supply-chain pin/dependency SBOM, and a source/lock→HWIR→RTL→verification evidence chain remain **NO-GO** until actually executed with approved native tools and independent evidence authority. The native job must not run on project open and cannot be auto-installed via PATH or network.
