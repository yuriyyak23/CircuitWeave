# CW-INT-01 — R0 CI/branch and immutable-source baseline

**Scope:** S1 cross-repo portable build prerequisite; not RTL acceptance or Physical Design.
**Owner:** CircuitWeave Core. **Contract:** circuitweave.ci.r0-receipt/v1.
**Audited baseline:** Core master@555672232e46cb4e8b157e2d1b1db1e873c4194e (PR #1 merged);
HardwareBridge master@94f59223b36659c9162620224f91349ac79fb896 (2026-11-19).
**Qualification:** Partial R0 until hosted .NET 11 receipts, real managed results and Golden byte evidence.
**Follow-up baseline:** Core master@26724fc70a1cb7c403aa50d8e0f41383202a22ac after PR #4 merge; portable Core CLI mode from CW-INT-02 is now default.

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
It asks the **real MSBuild evaluator** for active ProjectReference items via
dotnet msbuild src/CircuitWeave.Cli/CircuitWeave.Cli.csproj
-getItem:ProjectReference -verbosity:quiet -property:EnableBridgeHwirCompat=false.
It refuses malformed output, unknown/unexpanded items, symlinks, missing or
non-Core paths. Such a refusal makes overall R0 **Blocked (exit 20)** even when
its already executed architecture smoke is independently recorded as Passed;
there is no green baseline with a blocked portable CLI prerequisite. The inactive, opt-in HardwareBridge ProjectReference is **not**
treated as a mandatory dependency. The R0 command host clears inherited BridgeHwirProject/BridgeHwirRevision and fixes EnableBridgeHwirCompat=false for every dotnet call; the captured MSBuild inventory has its own SHA-256. After passing the guard it runs
CircuitWeave.slnx restore/build, **separate P14 csproj restore/build**, and finally
P14 --no-build --no-restore smoke (P14 is not in CircuitWeave.slnx). A failed command retains nonzero exit and raw output.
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


## Post-merge CI runner diagnostics (2026-11-19)

For Core master@26724fc70a1cb7c403aa50d8e0f41383202a22ac,
[CW-INT-01 run 44558546212](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44558546212),
[net11-scaffold 44558546443](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44558546443),
and [P14 44558546270](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44558546270)
all report GitHub Actions failure but their job API returns **steps=[]**.
No managed tests or native commands were executed in these jobs, so the correct
interpretation is infrastructure/runner **Blocked** with managed tests **NotRun**,
not a failed dotnet restore/build. Do not reroute CI around this failure, suppress
required checks or claim R0 Passed without actual hosted command receipts.

Real installed .NET 11 SDK and MSBuild ProjectReference evaluation remain **NotRun**
on the available authoring host. The new negative/mutation unit tests use
controlled Python fixtures and do not constitute cross-repo qualification.

## Contracts, migration and known limitations

CW-INT-01 introduces no HWIR/RTL, sidecar, Bindings or compiler behavior schema.
HardwareBridge remains hybridcpu.hardwarebridge.sidecar/v1; v2 index is proposal only.
At current master, CW-INT-02 has already introduced **default Core-only CLI**
(EnableBridgeHwirCompat=false) and an explicit BridgeHwirProject opt-in. The R0
preflight must evaluate these MSBuild Conditions in the **same default mode**
as the subsequent managed build. Legacy opt-in builds still require an exact
external Bridge project/revision and separately reviewed HB-INT-01 tests.
CW-INT-01 does not modify either exporter or consumer contract. It does **not**
claim the Core+Bridge cross-repo release closure has been independently proven.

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

## Current Windows/.NET runner update (2026-11-25)

The initial clean-checkout section above records the prerelease/Python baseline from its original date; it is historical. Current Core `global.json` pins stable .NET SDK `11.0.100` with prerelease disabled. Windows `eng/build.ps1` calls the C# runner `eng/CircuitWeave.R0Receipt`; the default R0 CI policy and managed receipt jobs now run on `windows-latest` and use the C# policy tests/runner. `eng/build.sh` only invokes the Windows PowerShell entrypoint through WSL interop and fails closed without that boundary; it does not run CircuitWeave natively on Linux.

Local verification on Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` (dirty worktree, SDK 11.0.100): the C# policy suite passed 26 checks; the legacy Python observer suite passed 25 tests with 2 platform skips (log SHA-256 `f94cab3afbfb2346aee067b797715eeaf6579dc5e5f96d71071d190897181ab0`). C# and legacy Python static workflow audits produced byte-identical inventory for 50 workflows, SHA-256 `107d7e760e92d3e49c9e314390c208c5d72e188e114f046cbfcde9a7c2325c27`. The actual Windows `eng/build.ps1 -ReceiptOut <new TEMP directory>` run executed 11 commands with exit 0: SDK version/info, architecture smoke restore/build/run, evaluated MSBuild ProjectReference inventory, Core solution restore/build, and P14 restore/build/run. Receipt result `Passed`; Golden snapshot is `NotRun` because no Golden path was supplied. [Receipt](../../artifacts/processor-20261114/r0-dotnet-runner-final-receipt-20261125/receipt.v1.json), SHA-256 `58c071d1b21d38475d433e087ad4451a2942e5b401c6024e43286f23bb501d21`. Hosted run on an exact committed SHA and optional Golden before/after snapshot remain outstanding. This establishes local R0 only; no Csc Golden execution, trusted handoff, independent RTL verification, Processor state proof or hardware admission is implied.

The legacy Python observer had a false-green edge when `dotnet msbuild -getItem:ProjectReference` exited nonzero after mandatory smoke success; it now sets overall R0 status to `Failed` and has a regression test. Windows CI no longer depends on Python for the R0 policy gate or receipt path. Python audit scripts used by specialist workflows remain developer/CI tooling outside the CircuitWeave application runtime.
