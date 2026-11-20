# CW-INT-01 / Portable Core-only CI: live audit (2026-11-20)

**Status:** Implemented CI-source remediation (subject to CI); .NET 11 build **NotRun locally**; GitHub master jobs **Failed before job steps**; raw logs unavailable. This is not an RTL / Golden / EDA qualification.

## Immutable inputs actually inspected

- CircuitWeave `master`: `18caf04768df6abf31f5517dbb489e7fea2e1c7e`.
- HybridCPU-Compilers `master`: `797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`.
- Core `global.json` SDK: `11.0.100-rc.2.26504.105` (`rollForward: latestPatch`, `allowPrerelease: true`).
- Default `src/CircuitWeave.Cli/CircuitWeave.Cli.csproj` keeps `BridgeHwirProject` in an explicit `EnableBridgeHwirCompat=true` conditional group; **no unconditional sibling project dependency** identified in this source file.
- GitHub open PRs at time of audit: none returned by REST `pulls?state=open`.

## GitHub Actions facts: original Core master

| Workflow | Run / job ID | Observed conclusion | Root-cause evidence |
| --- | --- | --- | --- |
| [cw-int-01-baseline](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627763218) | 44627763218 / 135926009598 | policy: Failed; managed job 135926036248: Skipped | Job steps []; runner empty; job log HTTP 404 BlobNotFound |
| [net11-scaffold](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627763437) | 44627763437 / 135926010663 | Failed | Job steps null; job log HTTP 404 BlobNotFound |
| [cw-p14-cli](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627763305) | 44627763305 / 135926009984 | Failed | Job steps null; job log HTTP 404 BlobNotFound |
| [cw-p04-elaboration](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627763310) | 44627763310 / 135926009427 | Failed | Job steps null; job log HTTP 404 BlobNotFound |
| [P15 doc-audit](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627763412) | 44627763412 / 135926010039 | Failed | Job steps null; job log HTTP 404 BlobNotFound |
| [cw-int-02-portability](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627763343) | 44627763343 / 135926009661 | Failed | Job steps null; job log HTTP 404 BlobNotFound |
| [EXT-CW03](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44627757586) | 44627757586 / no jobs returned | Failed run; no jobs | Cannot classify without run diagnostics |

**Pre-step failure confirmed from raw jobs REST metadata.** For all six failed jobs above, `runner_name` is empty, `steps` is `[]`, and each recorded interval from `started_at` to `completed_at` is just 2–3 seconds. This excludes a *reached* SDK/restore/build/test step in those specific runs. The proximate category is **pre-runner / pre-step failure**, with its infrastructure/administrative cause still unknown. Do not infer runner exhaustion, billing or permissions without a GitHub diagnostic. No raw job log bytes or SHA-256 are available for these runs. A source-level defective command is *not proof* that an unavailable job ran that command.

## Source-level defects and changes in this PR

1. P04 ownership step referenced non-default `origin/main` unconditionally. Compare to `origin/master`, execute only on P04-owned feature/fix PRs, fail on empty diff or foreign changes. P04 actual .NET tests remain mandatory; workflow is not disabled.
2. The Core-owned optional Bridge launcher previously passed `CircuitWeaveFrontendRoslynProject` but omitted `CircuitWeaveRepoRoot`, `CircuitWeaveExpectedHeadSha` and `BridgeExpectedSdkVersion` required by the Bridge HWIR project. Now require explicit independently reviewed Core/Bridge SDK arguments, validate Core `global.json`, enforce one matching SDK in the joint graph, and check `dotnet --version` before actual execution.
3. Add negative/mutation tests for absent, malformed, inconsistent SDK pins and a Core-only/P04 source-policy regression.
4. **External Bridge-owned blocker:** the live HWIR project still has three unconditional `../../../../../CircuitWeave-main/` project references. Core-owned changes cannot repair that project safely; a separate Bridge owner PR is required. No legacy hardware fixture counts as independent RTL verification.
5. Other stale `origin/main` commands are found in P00/P05/P09/P10/P12/P13 and several EXT workflows; their owners must repair them in separate scoped PRs. No unrelated workflow was disabled to obtain green status.

## PR head: attempted CI, not executed

At PR #34 head `6ad49a7f554bc04143463e903baf33dd39f7268f`:
- [cw-int-01-baseline run 44637148862](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44637148862): policy job `135958461151` failure, runner empty, steps 0; managed skipped.
- [net11-scaffold run 44637149120](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44637149120): architecture `135958461640` failure, runner empty, steps 0.
- [cw-int-02-portability run 44637148749](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44637148749): core-only `135958460390` failure, runner empty, steps 0.
- [cw-p04-elaboration run 44637148839](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44637148839): P04 `135958463455` failure, runner empty, steps 0.

All four raw job log downloads returned `BlobNotFound` (404), so no raw SHA-256 or command exit may be cited. Latest PR head incorporates only additional evidence/documentation edits; commands were **NotRun** on the recorded PR attempt.

## Required reproduction, evidence, and gates

On a fresh Core-only checkout in a writable, isolated CI workspace:

```bash
git rev-parse HEAD
dotnet --version
dotnet --info
python3 -m unittest discover -s tests/CircuitWeave.CWINT01.CI -p 'test_*.py' -v
python3 tests/CircuitWeave.INT02.Portability/BridgeCompatPreflight.Tests.py
dotnet restore src/CircuitWeave.Cli/CircuitWeave.Cli.csproj
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore
dotnet restore tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj
dotnet build tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release --no-build
python3 eng/ci/cw_int_01.py run --root "$PWD" --out "$RUNNER_TEMP/cw-int-01"
(cd "$RUNNER_TEMP/cw-int-01" && sha256sum --check receipt.v1.sha256)
```

For optional legacy Bridge (after a separate Bridge-owned dependency fix) use only the
explicit command in `docs/implementation/CW_INT_02_Portable_Bridge.md`.
Capture per-command raw logs, exits, `global.json` SHA, job URL and the actual run SHA. Do not mark these commands Passed without execution receipts.

**Status separation:**
- **Implemented:** source-only changes in this PR; not yet accepted.
- **Tested in CI:** NotRun on the PR until jobs with actual steps and raw logs finish; original master jobs Failed before any steps, with underlying runner/permission/billing cause unproven.
- **Blocked (Bridge owner):** opt-in legacy joint HWIR, pending reverse ProjectReference removal and matching SDK/checkout pins.
- **NotRun (Core owner):** local .NET restore/build/P14; no dotnet executable in the inspection container. GitHub must supply actual logs/steps for acceptance.
- **NotRun (Golden owner):** original Golden checkout was not accessed: no before/after Golden source hashes and no no-write claim.
- **NotRun (EDA / independent verification owners):** CIRCT, native simulators, formal proof, FPGA/ASIC and full CPU equivalence; unrelated to this R0 CI repair.

Source policy and synthetic fixture tests do not establish successful compilation, Golden integrity or hardware acceptance.
