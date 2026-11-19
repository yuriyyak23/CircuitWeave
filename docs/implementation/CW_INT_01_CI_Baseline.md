# CW-INT-01 — R0 CI/branch and immutable-source baseline

**Scope:** S1 cross-repo portable build prerequisite; not RTL acceptance or Physical Design.
**Owner:** CircuitWeave Core. **Contract:** circuitweave.ci.r0-receipt/v1.
**Audited baseline:** Core master@555672232e46cb4e8b157e2d1b1db1e873c4194e (PR #1 merged);
HardwareBridge master@94f59223b36659c9162620224f91349ac79fb896 (2026-11-19).
**Qualification:** Partial R0 until hosted .NET 11 receipts and portable CLI bridge work.

## Trigger and CI class matrix

The default branch is master. CW-INT-01 restores push: master in seven existing workflows:
net11-scaffold, P04, P06, P14, P15, EXT01, EXT15; and adds cw-int-01-baseline.yml.
Other specialist jobs are PR-path-filtered and workflow-dispatch; their triggers remain unchanged.
The P14 historical exclusive-ownership check is restricted to P14-named feature pull requests;
ordinary master merges still run P14 smoke. P14 origin/main and P15 fetch now use master.
EXT15 native exit 42 remains an intentional mandatory release **No-Go**.

| Class | Trigger | Evidence allowed | Unavailable prerequisite |
| --- | --- | --- | --- |
| Mandatory managed R0 | PR and push master | real architecture smoke command exit/hash | Failed on test failure; NotRun on missing dotnet; Blocked on SDK mismatch |
| Conditional CLI/full solution | after R0 managed pass | real restore/build/P14 smoke only if portable | Blocked if sibling HardwareBridge project is absent |
| Conditional native | approved pinned provider jobs | actually executed native observation only | NotRun without approved native session |
| Documented No-Go | EXT15 native release gate | explicit independent-signoff blocker | Blocked (exit 42, not green) |
| Golden byte guard | explicitly provided separate Golden checkout | actual pre/post byte and worktree hashes | NotRun when missing; Failed on any mutation |

A job with **zero executed steps** does not imply success. The check-step policy rejects
Passed with zero steps, missing commands, nonzero exit or forged native success without a
native execution receipt. Static inventory cannot verify the Actions runtime step count:
review job/step API data. Cancellation, timeout and skipped jobs must not become Passed.
Incorrect P10 ToolBridge version/hash pins remain fail-closed.

## Clean checkout reproduction

Use the reviewed Core commit in any directory name. Install global.json SDK
11.0.100-rc.2.26504.105 (prerelease, latestPatch). The R0 runner requires that exact
version. Directory.Packages.props pins Microsoft.CodeAnalysis 5.9.0.
Python 3 is needed for R0 observer and policy unittest suite.

~~~bash
git clone https://github.com/yuriyyak23/CircuitWeave.git core
cd core
git rev-parse HEAD
dotnet --version
python3 -m unittest discover -s tests/CircuitWeave.CWINT01.CI -p 'test_*.py' -v
python3 eng/ci/cw_int_01.py audit --root . > "$HOME/cw-int-01-workflow-inventory.json"
python3 eng/ci/cw_int_01.py run --root . --out "$HOME/cw-int-01-r0"
(cd "$HOME/cw-int-01-r0" && sha256sum --check receipt.v1.sha256)
~~~

The R0 runner executes dotnet --version, dotnet --info, then restore, build
(--no-restore -c Release) and run (--no-build --no-restore -c Release) for
tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj.
It separately inspects CLI ProjectReferences before attempting CircuitWeave.slnx
restore/build and P14 smoke. A failed command retains nonzero exit and raw output.
receipt.v1.json, receipt.v1.sha256 and numbered raw .log files are written **outside
all source worktrees**. Receipt fields bind commit, root, SDK pinned/observed,
Python version, global.json/package-props/CLI project SHA-256, argv, exit code,
log hash, scope, class statuses and downstream limitations. A receipt is an
observational CI record, not independent verification or a signed attestation.

For a separate, explicit read-only Golden checkout at a reviewed source commit:

~~~bash
python3 eng/ci/cw_int_01.py run --root . --out "$HOME/cw-int-01-golden-r0" --golden-root "/separate/HybridCPU-v2"
~~~

The guard refuses symlinked Golden files and nested output workspaces.
It hashes exact .cs bytes and **all other non-.git files** before and after.
Thus even a newly generated bin/obj file fails integrity. Nothing executes in
the Golden worktree. Hosted CI without a separate Golden checkout reports NotRun;
synthetic mutation regression is not proof that actual Golden was checked.

## Contracts, migration and known limitations

CW-INT-01 introduces no HWIR/RTL, sidecar, Bindings or compiler behavior schema.
HardwareBridge remains hybridcpu.hardwarebridge.sidecar/v1; v2 index is proposal only.
Core CLI still references a fixed sibling HybridCPU Compilers directory and
HardwareBridge.Hwir.csproj. This is explicitly **Blocked** on standalone checkout,
not repaired by silently substituting fixtures. Remove the circular portability
dependency in CW-INT-02 and HB-INT-01 with independently verified Core consumer
and opt-in read-only producer; no companion exporter schema change is needed here.

CW-INT-03/04 (ingest and evidence), CW-INT-05 (production composition),
CW-INT-08 (native RTL candidate emission), CW-INT-10/11/12 (independent evidence),
CW-INT-14 (native isolation), CW-INT-15 (FPGA), CW-INT-16 (ASIC) remain
Blocked/NotRun in this package. P16 full CPU top remains INCOMPLETE.
SDK, restore/build exit 0, checksum, fixture, or Studio snapshot never advances
Candidate to independent RTL Accepted, target observation, or Physical signoff.

Review evidence: check the actual PR diff against latest master, recorded command
exit/log digests and runtime Actions step list. Check Golden pre/post digests when
the optional external worktree exists. Do not waive EXT15 native No-Go.

**Related:** [Core roadmap PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1),
[HardwareBridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4),
[CW-INT package backlog](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md),
[P16](P16_Processor_Traceability_20261114.md).
