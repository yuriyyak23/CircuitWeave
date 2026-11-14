# EXT-CW05 — SBY raw formal proof adapter (scoped)

**Status:** implemented **data-only job construction + strict raw-result interpretation + independent-ladder review descriptor**. Native SBY/SAT/SMT executions **NOT RUN**; no accepted RTL, binding promotion or C#↔RTL equivalence is claimed.

**Baseline:** CircuitWeave `main` `4457b4f7222b3325154365e43ca30092d0bd51d3`; PR #48 / #49 merged. Scope limited to `External/FormalProofContracts.cs`, `External/Sby/**`, dedicated `EXT05` tests / CI, and this document. Existing `Formal/BoundedCombinationalFormalVerifier.cs` is left untouched.

## Contract and authority boundaries

- `SbyFormalProofProvider.Prepare(ExternalFormalRequest)` validates exact source SHA-256 digests, target digest, property IDs, top, explicitly unsupported non-`none` clock/reset (temporal scope is blocked), bounded depth 1..256, mode (`bmc`, `prove`, `cover`), engine/solver and non-PATH absolute SBY/Yosys/solver pins. Builds fixed `job.sby` + three immutable-by-value UTF-8 sources and deterministic argv `["-d","cw-ext05","--yosys","/approved/yosys","--smtbmc","/approved/yosys-smtbmc","job.sby"]` (or `--abc` with an approved ABC path), no `-f`. Only canonical POSIX executable paths with simple alphanumeric / `_-.+` segments are admitted, because upstream SBY interpolates child paths into shell command strings. All source snapshots (max 1 MiB each) and tool metadata contribute to the invocation digest.
- One reviewed input `properties.sv` must contain an explicit `assert(...)` or `cover(...)` expression. This **lexical check cannot establish semantic property coverage, reset adequacy or vacuity**. `assumptions.sv` is a separately hashed, explicit source. Property IDs are declared in a distinct inventory and must match the captured inventory; the runner's inventory is **untrusted** until an independent model/property review.
- `ISbyApprovedRunner` is an **injection boundary** for an externally approved, no-shell/isolated process executor. The provider does **not** run a subprocess, invoke Python, resolve any executable by PATH, create an executor/registry or auto-run when a project opens. Native execution is disabled until approved child-process isolation is actually supplied. SBY is itself a Python process orchestrator launching Yosys and solvers: the existing `IHardwareToolBridge` does not independently guarantee constraints for children. Also `CircuitWeave.Verification.csproj` does not reference `CircuitWeave.ToolBridge.csproj`; changing that project file is outside the allowlist. Do not bypass either blocker by adding `Process.Start`.
- `Interpret` requires exactly one terminal `DONE (X, rc=N)` plus SBY's actual `status` line `X N CPU_TIME`, consistent with the observed exit code, bounded non-truncated captured outputs, exact invocation/tool pins and explicit property inventory. It distinguishes `RawPass`, `PropertyFail`, `CoverUnreached`, `Unknown`, `Timeout`, `MissingWitness`, `IncompleteCoverage`, `MissingProperty`, `ToolError` and `Blocked`. BMC/prove FAIL needs a nonempty VCD witness; cover PASS needs a nonempty cover VCD. A digest, VCD header or synthetic tool log **does not validate a witness**.
- Every observation sets `IndependentlyQualified=false`. It records source/assumption/property/target digests, mode, depth, clock/reset/top, engine, exact pins, invocation, logfile and witness artifact digests. `ExternalFormalObservation` is **not** `VerificationEvidence`. `SbyLadderReview.Describe` yields `ExternalEvidenceSubmission` and a scoped `VerificationRequirement(BoundedFormal)`. Only the existing `IIndependentStageAttestationGate`, invoked by `IndependentVerificationRunner` with independently captured `VerificationMaterial`, `VerificationToolRun`, lock/source/HWIR/RTL/target pins and Golden oracle, can qualify an individual proof stage. The P02 binding acceptance authority remains outside this adapter. The review descriptor is not an implementation of that gate and cannot confer `Passed`.
- `cover` PASS is **reachability**, not an assertion proof; `bmc` PASS is only assertion absence within the chosen bound, while `prove` PASS is an unbounded engine claim subject to independent review. No SBY status proves C#↔RTL semantics.

## Supported vs rejected

| Input/output | Raw disposition | Trust level |
|---|---|---|
| BMC or prove PASS, exact pins/digests, one terminal status, property inventory complete | `RawPass` | untrusted; no promotion |
| BMC/prove FAIL with VCD | `PropertyFail` | untrusted counterexample; replay required |
| Cover PASS with `trace0.vcd` | `RawPass` | cover hit only |
| Cover FAIL | `CoverUnreached` | reachability not demonstrated |
| UNKNOWN | `Unknown` | proof inconclusive |
| TIMEOUT / runner cancellation | `Timeout` / `Blocked` | no proof |
| No assert/cover, stale assumption/RTL/property digest | `MissingProperty` / `Blocked` | refusal before runner |
| Empty/missing property inventory or mismatched captured inventory | `Blocked` / `IncompleteCoverage` | no proof |
| FAIL without witness, cover PASS without witness | `MissingWitness` | cannot trust failure/coverage |
| Unsupported engine/mode, missing pins, malformed/contradictory log or child pin, unbounded capture | `Blocked` / `ToolError` | no proof |

Engine allowlist: `smtbmc z3`, `smtbmc bitwuzla` for bmc/prove/cover; `abc pdr` for prove only. Mandatory *minimum* tool IDs are `sby`, `yosys`, `yosys-smtbmc`, and the chosen solver for `smtbmc`, or `sby`, `yosys`, and `abc` for `abc pdr`. Additional children (including witness/conversion helpers, libraries and executable dependencies) must be discovered/pinned by the approved executor before launch. The generated SBY argv binds the **Yosys/ABC/SMTBMC** child executable paths through upstream `--yosys`, `--abc` and `--smtbmc`. SMTBMC itself locates `z3`/`bitwuzla` by program name and SBY can require a Python shebang/interpreter; these are **not made safe by the argv overrides**. The independently approved runner must provide a private executable resolver/mount with exact pinned solver/interpreter/dependencies, deny ambient PATH, enforce child process confinement and refuse execution otherwise. Windows native/alternate path syntax is deliberately **unsupported** until separately reviewed. `EngineVersion` is the engine executable version, not the SMT solver version. The adapter refuses named clock/reset until a separately qualified temporal model binds those signals to actual solver semantics. No arbitrary SMT options, scripts, mode-specific overrides, nested workers or environment interpolation.

## Test matrix and exact commands

All observed status values below are **for the synthetic protocol test runner**, not external formal proof. For real native tool invocation the result is **NOT RUN**.

| Check | Command | Result at authoring time |
|---|---|---|
| Host SDK availability | `command -v dotnet` | **NOT FOUND** |
| SBY binary | `command -v sby` | **NOT FOUND** |
| Yosys binary | `command -v yosys` | **NOT FOUND** |
| Z3 binary | `command -v z3` | **NOT FOUND** |
| Bitwuzla binary | `command -v bitwuzla` | **NOT FOUND** |
| Build | `dotnet build tests/CircuitWeave.EXT05.Sby/CircuitWeave.EXT05.Sby.csproj -c Release` | **NOT RUN** (no SDK) |
| Unit and negative fixtures | `dotnet run --project tests/CircuitWeave.EXT05.Sby/CircuitWeave.EXT05.Sby.csproj -c Release -- --unit` | **NOT RUN** (no SDK) |
| Real SAT / UNSAT / mutation / cover | no approved runnable command; see review gate below | **NOT RUN / BLOCKED** |

Isolated `ext-cw05-sby.yml` CI is intended to build/run only the EXT05 project and emit an explicit native **NOT RUN** notice. At the first PR #60 head, GitHub Actions reported **failure** for EXT05 and several unrelated base workflows within seconds, with **no job steps returned** and job logs inaccessible (GitHub artifact returned BlobNotFound). This is **CI FAILED / build not verified**, not evidence of a compiler error or a test PASS. Cause requires GitHub Actions runner/billing/workflow investigation. No native EDA installation in CI and no unpinned `apt` or network fetch of tools. The `tests/.../fixtures` sources describe three **real SBY-compatible scenarios**, but absence of the native run must never be counted as successful SAT/UNSAT: correct `add8` assertion should have an UNSAT counterexample (SBY PASS), `wrong8` subtraction mutation a SAT counterexample (SBY FAIL with witness), and a cover of `8'hff` should be reachable.

The tests also validate fake status PASS/FAIL/UNKNOWN/TIMEOUT/ERROR, contradictory logfile/status, changed pins, no property, missing witness, incomplete inventory, stale assumptions, changed RTL bytes, invalid engine, no runner, cancellation, and no evidence promotion. **FixtureRunner is deliberately synthetic**, has placeholder non-executable SHA values, and cannot qualify any hardware.

## Pin policy, threat model and OS matrix

Pinned native binary records require **per binary and recursive dependency**: absolute path, immutable executable digest (SHA-256), independently checked exact version, trusted owner/mode/path chain, signed/reviewed distributable provenance, license and SBOM manifest. Those observations are currently **UNRESOLVED**, not fabricated.

| Environment | Managed raw adapter / synthetic fixture | Native SBY + children |
|---|---|---|
| Linux with .NET 11 SDK | Designed; CI has failed without retrievable steps | **BLOCKED** until reviewed isolated runner and exact pins |
| Windows .NET 11 | Designed; CI not run | **BLOCKED**; no approved child-process isolation |
| macOS .NET 11 | Designed; CI not run | **BLOCKED**; no approved child-process isolation |
| Current authoring environment | SDK unavailable; NOT RUN | binaries unavailable; NOT RUN |

Threats: untrusted RTL/SV scripts may cause tool-internal file reads, arbitrary child launches, expensive SAT/SMT, report forgery, symlink/path attacks, output overwrite, timeout escapes, memory/CPU exhaustion, executable replacement, malicious solver plugins, and network/side-effect behavior. Fixed config/argv and strict input digests do **not** mitigate all of them. The externally approved runner must provide a fresh private workspace, no overwrites/symlinks, read-only content-addressed inputs, verified native image and transitive binaries, deny network, audited child process tree, bounded RAM/CPU/wall time/output/files, no inherited PATH/HOME/LD_* or shell, and independently re-hash everything before and after execution. The `-d cw-ext05` target is a fresh subdirectory; never use `-f` to delete an old run. Failure to supply those controls is **HWE0509 BLOCKED**.

Supply chain / embedded NOTICE: the repository has a **GPL version 3** `LICENSE`; newly authored RTL fixtures explicitly carry `SPDX-License-Identifier: MIT` (separately reusable fixture text, not a relicense of CircuitWeave). The EXT05 implementation code remains under the repository's license terms. Preserve MIT fixture notices when redistributing. **No native binary is bundled or downloaded**. SPDX for newly written test fixtures is `MIT`; code follows repository license. Upstream SBY/Yosys/Z3/Bitwuzla license and transitive dependency terms **must be reviewed per exact revision** before deployment/redistribution. No commercial redistribution approval is claimed. A runtime NOTICE and machine-readable SBOM cannot truthfully name unresolved binary SHA/version; gate stays closed until a reviewed artifact manifest exists. Required eventual SBOM fields: package, SPDX license, upstream revision, build recipe, executable SHA-256, all dynamic/static dependency hashes, architecture, OS, build toolchain, reviewer and acceptance record. Source pointers: [SBY](https://github.com/YosysHQ/sby), [Yosys](https://github.com/YosysHQ/yosys), [Z3](https://github.com/Z3Prover/z3), [Bitwuzla](https://github.com/bitwuzla/bitwuzla), [SBY reference](https://symbiyosys.readthedocs.io/en/latest/reference.html).


## Post-merge protocol audit (2026-11-11)

The review of merged PR [#60](https://github.com/yuriyyak23/CircuitWeave/pull/60) identified a **real protocol mismatch** and missing child-tool pins. Reference inspected: SBY [YosysHQ/sby at `79fc9eddca5e33a28cc2f2cd19c9825efd9a7255`](https://github.com/YosysHQ/sby/tree/79fc9eddca5e33a28cc2f2cd19c9825efd9a7255), notably `sbysrc/sby.py` (writes `{task.status} {task.retcode} {task.total_time}` to `status`) and `sbysrc/sby_core.py` (default `expect PASS`, mapping `PASS=0`, `FAIL=2`, `UNKNOWN=4`, `TIMEOUT=8`, `ERROR=16`, `CANCELLED=32` in this profile).

Prior synthetic tests expected a bare `PASS` status token, which genuine SBY never writes. That caused **real successful jobs to be refused**. The corrected test runner writes `PASS 0 0\n` (and matching DONE/exit), refuses bare/extra status text, disallows an unexpected PASS=1 `expect` override, and exercises CANCELLED, unknown and invalid status files. `[options] expect PASS` is now emitted explicitly to freeze the intended exit policy. For actual outputs, all observed codes and optional CPU time remain observational, not proof.

SBY's ABC engine launches `abc` independently. Its SMTBMC engine launches `yosys-smtbmc`; neither child was represented in the previous minimum pin set. The revised ABI requires those minimum pins and still demands the **approved runner** validate every recursive native child/dependency in its isolation boundary. Clock/reset identifiers were formerly hashed but otherwise ignored by the generated job; they are now **refused** unless both `none`, pending a correctly bound temporal/reset model. The prepared job now freezes property IDs and rechecks the original digest-bound request after asynchronous runner completion; mutated inputs or altered job contents cannot silently change a raw result's declared scope. The review-scope digest includes both RTL and invocation hashes. Absolute child executable overrides are now part of the invocation digest, and shell-unsafe path values are refused before preparing any job. These additional guards do not approve native execution.

### Post-merge correction test matrix (synthetic only)

- Genuine-format `status` PASS/FAIL/UNKNOWN/TIMEOUT/ERROR/CANCELLED + DONE/exit consistency.
- Legacy bare `PASS` status, appended status-injection line and unexpected `PASS rc=1` are rejected.
- Injected changed RTL, stale assumptions, absent property, incomplete property IDs, missing witness, conflicting engine/bin pins, unmodeled clock/reset and asynchronous property-ID mutation fail closed.
- `abc pdr` cannot prepare without its pinned ABC executable; `smtbmc` requires a pinned `yosys-smtbmc` child.
- Descriptive review scope changes with RTL bytes; a synthetic raw PASS is still **not** a qualified stage.

**Execution:** `dotnet build tests/CircuitWeave.EXT05.Sby/CircuitWeave.EXT05.Sby.csproj -c Release` and `dotnet run --project tests/CircuitWeave.EXT05.Sby/CircuitWeave.EXT05.Sby.csproj -c Release -- --unit` remain **NOT RUN** in the current authoring container (no .NET 11 SDK; GitHub Actions availability must be independently verified). `sby`, `yosys`, `yosys-smtbmc`, `z3`, `bitwuzla` and `abc` are not installed in this container; real proof cases and exact exit codes/tool versions/digests are **NOT RUN**. No binary download, shell execution, workspace auto-execution or implicit PATH lookup is authorized. The proof-security and attestation-gate blockers remain unchanged.

## Exit criteria / blockers

1. An externally reviewed runner for SBY and every spawned process must be implemented **outside this allowlist** and go through security review before connecting `ISbyApprovedRunner`. The verifier project has no ToolBridge project reference. Do not invent a second executor or change the .csproj in this PR.
2. Independently reviewed `IIndependentStageAttestationGate` must validate actual property occurrence/coverage, assumption adequacy, witness replay, engine protocol, RTL/file hashes and scope; injected property inventory metadata is not independent evidence. Existing ladder further requires canonical lock, source identity, HWIR, target, Golden oracle, and additional mandatory stages.
3. Record **real** SAT/UNSAT/mutation/cover invocations with commands, return codes, pinned tool/dependency versions+digests, independently captured artifacts, resource limits and failures. Until then acceptance of native functionality remains BLOCKED. 
4. No net11 SDK was available in the authoring container, so compilation and unit tests remain NOT RUN locally; independently inspect CI output. If it fails, fix only allowlisted files in the same PR.

**Trust boundary:** `external SBY status + digest + witness filename != independent formal attestation != accepted binding != C#↔RTL equivalence`.
