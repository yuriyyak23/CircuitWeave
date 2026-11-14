# EXT07 — MCY mutation-coverage report adapter

**Scope:** a working data-only importer for MCY's unfiltered list --details text and positional mutations.txt ledger, plus positive/negative synthetic tests. **MCY/Yosys execution: NOT RUN / BLOCKED**. A mutation score is advisory test sensitivity, never Golden equivalence proof.

## Provenance, input and security boundary

- CircuitWeave base main: 4457b4f7222b3325154365e43ca30092d0bd51d3 (merged PRs [#48](https://github.com/yuriyyak23/CircuitWeave/pull/48) and [#49](https://github.com/yuriyyak23/CircuitWeave/pull/49)).
- Governing docs: [external-tool roadmap](../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md), G0–G8, existing independent verification ladder and ToolBridge ownership.
- MCY upstream source **review reference only**, not an installed binary: [YosysHQ/mcy at 5a2cad0cbefceb7f23051c08348bd23128fd1046](https://github.com/YosysHQ/mcy/tree/5a2cad0cbefceb7f23051c08348bd23128fd1046).
- Upstream formats: [MCY commands](https://mcy.readthedocs.io/en/stable/cmds.html), [configuration/logic](https://mcy.readthedocs.io/en/stable/config.html), [official mutation tutorial](https://yosyshq.readthedocs.io/projects/ap400/en/latest/).
- Target host: .NET 11 / C# 15, repo global.json SDK 11.0.100-rc.2.26504.105. Native MCY, Yosys, interpreter, simulator and child tools **have no real installed version/hash pins in this environment**. They are not downloaded, auto-discovered or invoked.

Existing positional constructors of ExternalMutationRequest / ExternalMutationObservation remain supported. Request adds explicit SHA-256 pins for RTL set, tests, policy, mutation set and separate **MCY/Yosys executable bytes**, MCY source commit, seed and sim/eq test names. The injected IMcyCampaignCaptureSource supplies immutable decoded UTF-8 text and the trusted runner's completion facts; null capture is NotRun. McyCoverageAdapter never launches a process, reads the workspace, uses implicit PATH, shells out, downloads files or promotes independent verification evidence.

Capture protocol: byte-exact MCY database/mutations.txt (one Yosys mutate command per line), unfiltered stdout of mcy list --details (numbered ID + tags + mutation command + per-test results), and separately attested RunFinished, ExitCode, PendingTasks and OutputTruncated. **The capture source itself must be independently authenticated and approved.** Tool labels and hashes supplied by this source are checked against request pins, but this importer cannot prove the runner executed those bytes. Digests provide relative consistency, not authenticity or an independent Golden oracle.

Reject empty or mismatched executable/policy/source/mutation pins, absent seed, inconsistent input/report ordering, unknown/duplicate tags, duplicate/missing IDs and test results, contradictory outcomes, non-LF line endings, NUL, truncated text, uncompleted/failed/queued jobs, >4096 mutations, >4096-character commands, and >1 MiB per captured text. Raw mutation commands and raw per-test status strings are retained in the returned ledger, with SHA-256 for both source ledger and details.

## Normalization and score semantics

MCY config's [logic] is executable Python, and arbitrary projects can define any tags and statuses. EXT07 supports a **reviewed tag policy**, not every MCY project. The policy must declare COVERED, UNCOVERED, NOCHANGE, EQGAP, INVALID, NON_EQUIVALENT, INCONCLUSIVE as applicable and emit these unambiguous combinations:

| MCY tags / per-test results | Classification | Treatment |
|---|---|---|
| COVERED + NON_EQUIVALENT; sim FAIL, eq FAIL | killed, **reported** non-equivalent | eligible and detected |
| UNCOVERED + NON_EQUIVALENT; sim PASS, eq FAIL | survived, **reported** non-equivalent | eligible and undetected |
| NOCHANGE; sim PASS, eq PASS | reportedly equivalent/no-change | excluded |
| INVALID | invalid mutant (separate from non-equivalent) | excluded |
| EQGAP or INCONCLUSIVE, missing eq outcome/qualifier | inconclusive | campaign Blocked |
| no-tags, pending test, missing ID | untested/incomplete | campaign Blocked |

Test names are configurable but must be pinned, distinct and syntactically bounded. Inconclusive/untested, zero eligible mutants, missing completion flag, nonzero exit, pending jobs or truncated capture yield **Blocked + null score**; no capture yields **NotRun + null score**. Unknown or corrupt format blocks rather than interpreting an incomplete total as success.

For a complete structural observation, sensitivity = 100 * killed / (killed + survived). Equivalent and invalid mutants are excluded only by the pinned reported policy. Reported non-equivalence and purported equivalence are **not independently checked** here. Do not infer equivalent from survived, or formal correctness from a high score. The enum Complete means structurally valid observation only, **not accepted RTL, functional equivalence or Golden evidence**.

Comparison requires two complete reports with different test-suite digests but identical RTL, mutation policy, source revision, MCY/Yosys binary hashes, seed, raw mutation-list digest and classified eligible/equivalent/invalid counts. Changed mutants under the same seed/pins are a **mismatch**, not silently averaged nondeterminism. The scoring result retains the exact percentage-point delta and refuses dissimilar campaigns.

## Demonstration fixture and tests (synthetic, no MCY launch)

Small RTL source identity: a two-input AND module, with y = a & b. Five synthetic entries: unmutated reference, OR, XOR, constant-zero, invalid. The console smoke suite independently evaluates these simple Boolean functions over test vectors before constructing MCY-shaped raw text. Baseline vectors 00/01/10/11: 3 killed, 0 survived, 1 equivalent/no-change, 1 invalid; sensitivity = 100%. Deliberately weakened suite 00/11: 2 killed, 1 survived; sensitivity = 66.67%. The raw ledger and synthetic seed/tool pins remain identical; suite digest differs.

These tests **exercise the real adapter and its comparison contract**, but the mutation descriptions and tool digests are **test-only placeholders** (including a dummy MCY revision). They do not claim actual MCY generation, an actual executable digest, independent equivalent/non-equivalent assessment, native seed reproducibility or a real EDA PASS. Re-importing identical captured text yields stable scores and content hashes. Replacing a raw mutation while preserving the old pin is Blocked. Only two actual independent MCY runs will qualify real seed determinism.

Negative assertions: unknown/duplicate classifications, duplicate/missing entries, inconsistent raw mutation strings, corrupted/truncated reports, invalid + non-equivalent contradiction, tag vs sim/eq result mismatch, absent independent non-equivalence qualifier, incomplete or queued work, nonzero exit, stdout truncation, incorrect binary/test pins, oversized report, read I/O failure, missing capture, comparison with incomplete data and cancellation.

## Execution policy, threat model and trust

MCY runs Python logic and shell scripts from config.mcy [setup] and [test] sections and may spawn Yosys/simulators. Merely pinning the parent executable is insufficient. **No MCY execution is authorized by this PR**; there is no shell fallback, workspace auto-execution or parallel private runner. A future privileged runner must be separately reviewed for explicit user approval, absolute paths, immutable binary and script hashes (MCY, interpreter, Yosys, simulator, solvers, scripts, libraries), offline network policy, mount/UID isolation, resource/stdio/file limits, timeouts, process-tree cancellation, command/environment transcript, no unapproved nested executables and TOCTOU mitigation.

Even a perfect MCY report cannot replace Roslyn admission, Bindings lock, HWIR provenance, independent verification ladder or accepted evidence authority. No source editing, Studio publishing, HWIR changes, RTL candidate acceptance, ToolBridge registration, DI or IP qualification is performed.

## Licensing, NOTICE and SBOM

- New CircuitWeave code: GPL version 3, SPDX-License-Identifier: GPL-3.0-only. See the repository LICENSE; no upstream source copied.
- MCY upstream [COPYING](https://github.com/YosysHQ/mcy/blob/5a2cad0cbefceb7f23051c08348bd23128fd1046/COPYING) includes ISC-style permission plus copyright/notice retention; **not bundled here**.
- Yosys upstream [COPYING](https://github.com/YosysHQ/yosys/blob/main/COPYING) uses ISC. Python packages, ABC, simulators, solvers and other toolchain parts have their own terms; redistribution approval is NOT established.
- Native SPDX/CycloneDX SBOM: **NOT PRODUCED**, because no native distribution selected or installed. A future runner requires a dependency-closure SBOM, exact binary/source hashes, NOTICE/license and redistribution assessment before approval. No NuGet packages, generic schemas, shared props or SDK dependencies are added by EXT07.

## Files, test commands and tool/OS matrix

Only six allowlisted paths are modified:

1. src/CircuitWeave.Verification/External/MutationCoverageContracts.cs
2. src/CircuitWeave.Verification/External/Mcy/McyCoverageAdapter.cs
3. tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj
4. tests/CircuitWeave.EXT07.Mcy/Program.cs
5. .github/workflows/ext-cw07-mcy.yml
6. docs/implementation/EXT07_Mcy.md

Standalone smoke test project follows the existing console convention; **dotnet test does not discover assertions in this project**, so only dotnet run constitutes test execution. The dedicated ext-cw07-mcy-offline workflow is configured to restore, build and run it; a workflow being created does not mean tests executed. No .slnx or global workflows are changed.

Commands requested for a machine with the pinned SDK (build/run must actually succeed before any PASS claim):

    dotnet --info
    dotnet restore tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj
    dotnet build tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj -c Release
    dotnet run --project tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj -c Release
    dotnet test tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj -c Release

Observed in authoring environment (2026-11-11): command -v dotnet/mcy/yosys/iverilog each exit 1 (absent); dotnet --info, dotnet build and dotnet test each exit **127** (command not found). **Compilation and actual .NET assertions NOT RUN**, not PASS. Native MCY command NOT INVOKED. Initial PR #64 GitHub Actions run [42910938957](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910938957) concluded FAILURE before executing steps: job reported an empty step list and no assigned runner. Six other PR checks also failed at job startup. The exact scheduling/runner cause is unconfirmed; this is a CI infrastructure blocker, not evidence of C# compilation. Git available: 2.47.3.

| Function | Linux / .NET 11 | Windows / .NET 11 | macOS / .NET 11 |
|---|---|---|---|
| Offline C# import | implemented; SDK absent locally, CI run failed pre-steps | not tested | not tested |
| Real MCY and nested EDA execution | Blocked | Blocked | Blocked |
| Native RTL campaign / independent correctness proof | NotRun | NotRun | NotRun |

## Remaining blockers

1. Approved isolated runner and verified, real native executable/version SHA-256 pins with complete dependency/license/SBOM audit.
2. Real pinned MCY mutation generation and two identical-seed captures; compare their full raw mutation lists and record nondeterminism if present.
3. Real baseline and intentionally weakened test suite against an identical RTL/mutation ledger; independently adjudicate invalid/non-equivalent claims, test oracle and replay.
4. .NET 11 build/test CI and cross-OS validation; revise real MCY report grammar only with independently reviewed, sanitized capture and tests.

**Trust boundary:** EXT07 is a strict normalization and test-quality advisory adapter. It never turns MCY tags, tool exit codes or high mutation percentages into accepted independent verification evidence.

## Post-merge audit and integrity hardening — 2026-11-11

Source reviewed: merged [PR #64](https://github.com/yuriyyak23/CircuitWeave/pull/64), latest inspected main dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a, all six EXT07 paths, MCY upstream list implementation and GitHub Actions. This corrective patch remains within the original EXT07 allowlist.

### Confirmed defects and fixes

1. **P0 report-substitution vulnerability:** the previous importer pinned mutations.txt but not the entire list --details output. A coherent change of both COVERED/UNCOVERED and its matching FAIL/PASS result could silently alter a Complete score. Requests now require an independently established expected McyListDetailsDigest (SHA-256 of exact unfiltered UTF-8 text). The importer blocks a missing/mismatched digest **before interpreting tags**. Regression tests include a coherent score forgery and an extra blank line, each preserving the old expected digest.
2. **P1 swapped observations:** the old comparer did not prove that an observation corresponded to its declared request. The imported observation now contains a domain-separated RequestIdentityDigest over the exact RTL/test/policy/source/native-tool/seed/ledger/report/test-name pins. The comparer requires both digest match and complete report state.
3. **P1 inconsistent counters and coordinated forged ledger:** the comparer recalculates counts and sensitivity from each ledger, then **replays parsing against the exact bounded original mutations.txt and list --details strings** and verifies their pinned hashes and per-ID classification/tags/results. It rejects a coherent alteration of both disposition and recalculated counters without modifying the separately trusted report pin. Original report text is retained in the structurally Complete observation for this re-derivation; this is not a trusted run transcript or independent proof.
4. **P1 incomplete raw evidence:** preserved the raw per-mutation tag tokens alongside the original mutate commands and per-test results; unapproved additional test names fail closed under the pinned two-test profile.
5. **Test-quality negatives:** invalid record/claim, mismatched hash, cross-wired observation, forged percentage/counter, coordinated altered ledger and totals, changed invalid/equivalent identity, unknown test and original report-corruption cases are exercised by synthetic console assertions. A deliberately named test-only re-pin helper is used when testing parser semantics, NOT when testing anti-tampering.

### Threat model and true trust boundary

The expected report digest must be computed/preserved by a separately authenticated, explicitly authorized capture authority and bound to its execution transcript and native tool/policy pins. **Recomputing the digest from the same untrusted report defeats this integrity check.** A hash or RequestIdentityDigest alone is not a signature, cannot establish trustworthy origin or prove actual tool execution, and does not promote source-to-RTL/Golden equivalence. The new request/observation binding detects accidental cross-wiring and unsupported independent mutations; a malicious party who controls all identities and report bytes can still invent internally consistent data. No MCY scripts or child tools are executed in this package.

MCY source reference: [YosysHQ/mcy @ 5a2cad0cbefceb7f23051c08348bd23128fd1046](https://github.com/YosysHQ/mcy/tree/5a2cad0cbefceb7f23051c08348bd23128fd1046). Its list --details output prints numbered mutation IDs, tags, optional queued tests, the raw mutation command and cached per-test outcomes. The synthetic fixture uses fake mutation modes and binary hashes **solely to exercise import logic**; these are not native MCY recordings. The previous license, NOTICE/SBOM and shell/Python isolation restrictions remain in force.

### Audit execution matrix

| Command | Observed |
|---|---|
| git --version | exit 0; version 2.47.3 |
| dotnet --info | exit 127; .NET SDK unavailable |
| dotnet build tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj -c Release | exit 127; NOT RUN |
| dotnet test tests/CircuitWeave.EXT07.Mcy/CircuitWeave.EXT07.Mcy.csproj -c Release | exit 127; NOT RUN |
| mcy --help | exit 127; NOT RUN |
| yosys -V | exit 127; NOT RUN |

On merged PR #64 and recent main commits, GitHub Actions checks were failing. The prior EXT07 job had **zero executed steps**, with runner name absent. This does not constitute a compile/test result. New workflow results must be inspected separately; **do not call this code build-verified until the .NET 11 assertions actually execute**.

Latest follow-up draft PR #71 CI run [43018857618](https://github.com/yuriyyak23/CircuitWeave/actions/runs/43018857618) also completed with FAILURE, runner name empty and 0 steps (observed on its initial head commit). This is an infrastructure/runner scheduling blocker, **not** a .NET compilation result. New commits can enqueue fresh runs; no build PASS is asserted until a runner executes actual steps.

Outstanding blockers: independently verified native MCY/Yosys/Python/child executable digests and native SBOM, reviewed sandboxed process tree runner, two real identical-seed campaigns, independent equivalence/validity adjudication and an actual native baseline-versus-weakened test demonstration. None is newly claimed by this audit correction.
