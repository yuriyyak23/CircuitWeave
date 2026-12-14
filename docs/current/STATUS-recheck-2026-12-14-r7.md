# Current recheck · 2026-12-14 · after U8 r6

This append-only recheck supplements the historical [U8 r6 custody snapshot](../../artifacts/csharp-hls/qualification-preflight/20261213-u4-adc-preq-r6/README.md), captured at 04:32:11 +03:00. It does not rewrite r6 or transfer its test claims to newer revisions.

## Repository state

| Repository | Branch / HEAD | Origin | Worktree at 04:39:27 +03:00 |
|---|---|---|---|
| Core | `master` / `308abf9640d4f47d5b7cffebd190120506dac5fe` | `010c9dcea74b01ae47598406a7343b67a4b1569c` | One untracked file: `docs/implementation/CW_HLS_generic_effect_transition_review_matrix_2026-12-14.md` |
| Studio | `master` / `b782acda82c23d69aee692152b20397c485bd2cb` | same | Clean |
| HardwareBridge | `master` / `97c0d7ed1225e30dc548d81c92d10b8d5d11c33b` | same | Clean |

Core commit `308abf9` is a documentation-only commit. A read-only HardwareBridge commit audit at 04:39:47 +03:00 confirmed that commits `3c7fd55` and `97c0d7e` are now on origin/master. Commit `3c7fd55` deletes 582 tracked `.artifacts/**` files and 1,768 tracked `TempEnv/**` files, and adds `/HWEnv/` to `.gitignore`; these include receipts, captured analyzer files and test evidence, not only build output. Custody impact for historical packages is unresolved. Commit `97c0d7e` changes 12 project/solution files (+23/−16): Companion adds CIL/Core references and `Microsoft.CodeAnalysis.CSharp` 5.12.0; ten test projects replace hard-coded Core paths with `$(CircuitWeaveHwirRepoRoot)`; the solution adds Core CIRCT/Publishing and non-WinUI Studio GraphNavigation/Integration projects. No source, fixture, schema or lockfile files change. `Directory.Build.props` resolves the Core root to sibling `../CircuitWeave-HB-Core-87d4a39`, expects exact HEAD `87d4a39b2b7f95d2e934e048f8724129c2449195`, SDK 11.0.101 and defaults `AllowDirtyCircuitWeaveCore=true`. This sibling exists and is clean on this host; cross-host availability is not established. The solution also references sibling `../CircuitWeave-Studio-main`. No review acceptance or build/test result for these commits is recorded. Keep task 9 open: the commits are upstream, but custody and reproducibility checks remain outstanding.

## Execution status by allocation

### 70% · HLS/EDA

The synthetic six-output ALU route and its exhaustive RTL evidence are already established for that fixture; this recheck does not repeat or widen those claims. The new [generic effect-transition owner-review matrix](../implementation/CW_HLS_generic_effect_transition_review_matrix_2026-12-14.md) keeps the next ADC step proposal-only. ADR-0020 remains the pure/stateless admission boundary; ADR-0028 and ADR-0030 remain Proposed/Pending; ADR-0021 defers parity-ROM implementation. No production effect IR or actual ADC lowering is authorized. Actual ADC exact Csc consumption/U2 remains `NotEstablished`/`NotRun`; `GetParity` remains refused; actual RTL, publication, and Actual8080 UIv2 import remain `NotRun`; Source→RTL remains `Unmapped`.

The generic review matrix records owner decisions needed for typed targets, state versions and CFG joins, alias/overlap, nested evaluation order, exceptional/partial writes, return-state binding, independent reference semantics, and a separate temporal profile. A future U2 capture must prove Csc consumption; stable `/analyzerconfig` paths/bytes alone are insufficient.

### 20% · CI, tests, stabilization

The local recovery checklist remains **1/9 closed**: task 1 only. Task 4 remains `Partial`; restore results are test-time evidence at Core `735c0f529c2958e05a52a17a7737c4322aadd879` and paired HardwareBridge `1f1e75495130214570798eb191886ef73d354bc3`, not current-head reruns. No approved full RID matrix is recorded.

Task 9 has a completed Stage A reader-test slice bound to Core `735c0f5...` and HardwareBridge `1f1e754...`. Do not rebind it to current heads. The later HB project/solution wiring is now on origin/master at `97c0d7e`, but review and scoped verification are not established, so task 9 is still open. HB ProcessIsolation and Prototype raw run logs remain `EvidenceUnavailable`; the CscFileIO log is available only as an exact hash-matched copy in Core `TempEnv`.

### 10% · Qualification readiness

R6 remains a historical `PreQualificationOnly` snapshot. Its verifier passed seven entries / 18 pins with zero mismatches; self-test passed eight checks. The captured snapshot said `qualificationAccepted=false`, `admission=None`, signing false, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`. Current repository state is recorded separately in the r7 observation; no qualification or admission state is promoted.

## Retry conditions

- Review historical receipt custody affected by `3c7fd55`; confirm each deleted package either remains covered by an immutable manifest/copy or mark its raw bytes `EvidenceUnavailable`. Validate the `97c0d7e` sibling-root/SDK contract on a clean host. Build Companion and the ten rewired test projects with explicit roots and isolated outputs; verify lockfiles remain unchanged, then run all three Stage A reader suites and retain exact exits/logs.
- Expand task 4 only after the supported RID set is accepted; then run every declared RID from a clean SDK `11.0.101` checkout and verify lockfiles remain unchanged.
- Reopen ADC effect-model implementation only after the generic boundary and applicable ADR owner decisions, accepted ADR-0028 capture/closure, and applicable ADR-0021 ROM evidence are complete.
