# Current recheck r8 · 2026-12-14

Captured at 04:54 +03:00. This supplements the historical r6/r7 snapshots without changing their bytes or transferring their test claims. The current task cycle is split by primary outcome: 70% HLS/EDA, 20% stabilization, 10% qualification readiness. This is a local execution note; it does not change official GitHub backlog state or any admission gate.

## Repository snapshot

| Repository | HEAD / origin | Worktree at capture |
|---|---|---|
| Core | `a821f0c7dd9825659c313eec7f615ee571d9666a` / same | Modified `docs/current/REGRESSION_RECOVERY_2026-12-14.md`; new effect-transition proposal and this recheck are untracked. |
| Studio | `b782acda82c23d69aee692152b20397c485bd2cb` / same | Clean. |
| HardwareBridge | `97c0d7ed1225e30dc548d81c92d10b8d5d11c33b` / same | `TempEnv/` has isolated logs/build outputs; no source, fixture, project, schema or lockfile edits. |
| Pinned Core sibling used by HB | `87d4a39b2b7f95d2e934e048f8724129c2449195` | Clean; its `global.json` pins 11.0.100 with roll-forward disabled. Invoking `dotnet` from that sibling fails locally because 11.0.100 is not installed; an HB-root invocation selects 11.0.101 and uses that MSBuild for project references. Clean-host reproducibility remains unverified. |

No work inspected, built, tested or launched `CircuitWeave.Studio.WinUI`.

## 70% · Functional HLS/EDA

Fact check against the pinned Actual8080 fixture confirms that ADC's current route is conditional and ordered: narrow `a+b` to `ushort`; read Carry; use the Carry-dependent branch and AuxCarry overload; then `CalcSZPC` writes Zero, Sign, Parity and Carry; increment PC and return the low byte. `Flags` stores packed `_flags` and performs separate bit read-modify-writes. A wrapper's later accumulator write is outside the private ADC helper unless the captured owned entry point is the wrapper. The current Roslyn probe checks bounded CFG/call order but marks calls, assignments and increments `NotLowered`; it does not supply generic state versions, path-predicate lowering or a complete effect trace. The common BIR CFG path is pure-oriented, and the HWIR materializer requires `ProvenPure`.

The recommended next semantic boundary is a generic, internal typed effect-transition model that keeps ordinary SSA values separate from versioned state and represents ordered effects plus branch predicates. It must not infer registers, clocks or commit cycles; those remain in a separate accepted temporal profile. The exact branch distinction and helper closure are recorded in [the effect-transition/ADC vertical-slice note](../implementation/CW_HLS_effect_ir_and_adc_vertical_slice_2026-12-14.md). This remains a proposal and diagnostic-only design point, not production lowering authorization.

Plan crosswalk: U4-CW-B1/B2, S1–S2, CW-INT-06 for common typed operations/CFG and exact-symbol fixture checks; U2-CW1/U2-HB1/U2-HB2 and U5-HB-F for actual inputs and complete helper closure; U5-CW-T/M/S and S3 for state/temporal semantics; U5-CW-M/S and ADR-0021 for immutable parity ROM; U6-CW-H/IP and S6 for common HWIR/ToolBridge/publication; U7-E1 for independent replay; U3-ST1/U8-ST-Q for ordinary UIv2 and native acceptance. Work on the already established synthetic six-output ALU and the completed Actual8080 sample is not reopened.

| Owner | Dependency | Closure condition | Status |
|---|---|---|---|
| Primary: generic state/effect boundary and ADC gate | Owner decisions on generic types, state versions, joins/predicates, aliases, evaluation order, exceptions/partial writes, return-state binding; applicable ADR decisions | Independent transition oracle and mutations; exact accepted input/capture/helper closure before lowering | Proposal fact-checked; effect model not implemented; ADC `NotLowered`; actual RTL/publication/import `NotRun`. |
| Primary: common actual route | Accepted ADR-0028 observation and complete same-run input/closure; applicable ADR-0021 parity contract | Ordinary common effect→HWIR, pinned safe ToolBridge, atomic Design Set with last-good preservation, ordinary non-WinUI UIv2 loader | Blocked on contracts/capture; Source→RTL `Unmapped`, qualification `NotEstablished`. |

The model must not expand into ADC-specific BIR, HWIR materializer, ToolBridge, Studio workspace or qualification infrastructure. ADC-specific fixtures and independent state-transition oracle are valid inputs to shared behavior.

## 20% · CI, tests and stabilization

The proposal-only regression checklist remains 1/9 locally closed. Task 9 remains open. The append-only recheck in [the recovery checklist](REGRESSION_RECOVERY_2026-12-14.md) corrects the former cleanup characterization: `3c7fd55` deleted 2,350 tracked HB paths, including 17 directly cited historical files. Exact examples are recoverable from the parent commit, but current-path custody is broken until each reference has a pinned copy or explicit `EvidenceUnavailable` disposition. The absent ProcessIsolation/Prototype raw logs predate those deletions and are a separate gap.

Current-head HardwareBridge Stage A suites ran under SDK 11.0.101 at HB `97c0d7e`; command, exit-code and log files are retained under `HardwareBridge/TempEnv/stage-a-current-r2/`:

| Suite | Result | Log length / SHA-256 |
|---|---|---|
| `CscFileIoObservationV2` | `dotnet run ... --configuration Release --artifacts-path <r2>/csc-fileio`; exit 0; 28 checks. Diagnostic only, `NotAdmitted`. | 133 B / `12afc3633e4fc2d9ab8690a4e659145e1ae2715d188cc578fe34d48ea558eafd` |
| `ProcessIsolationReceiptV1` | Isolated Release run; exit 0; positive plus seven refusals/mutations. Authentication `NotEstablished`, admission `NotAdmitted`. | 608 B / `df7fca3da268ab9e0166244b533e06cd1189af696ad2fc76dde4235483b23dae` |
| `PrototypeLinuxRtlCandidateReceiptV2` build | Explicit Core root and isolated bin/obj; exit 0, no warnings/errors. | 751 B / `30df8b385990fdd8d15b30311afbcba8f870533ba5648a229813391b2760b8b6` |
| `PrototypeLinuxRtlCandidateReceiptV2` run | Isolated DLL run; exit 0. Authentication `NotEstablished`, admission `NotAdmitted`. | 137 B / `944a685569c8e3e88d75a6f63fb8b0e92c6bd9caba0d495db5a73c34b943ce29` |

The two tracked HB lockfiles had unchanged length/hash before and after the Stage A run. Full command strings and `0` exit files are preserved alongside the logs. These results validate reader/refusal contracts only; they do not establish Csc consumption, authentication, emission, RTL or admission.

The Companion locked restore at current HB `97c0d7e` completed with exit 0; its 1,039 B log SHA-256 is `4f7576aedd405bdf5e37c7c3140701aa4f0ee5b5a0be19175ad8d3620117d9b7`. The isolated Release build log is 4,470 B / SHA-256 `3eec9e01cb1204165a648199294db8c1912804f582fc9ac68788a9c081bdbf7d`; MSBuild reported success, three warnings and zero errors, but the process exit code was not retained. The first restore invocation failed with `MSB1008` because PowerShell argument construction split an MSBuild property; it is an invocation error, not evidence of a product failure.

| Subagent task | Dependency | Criterion | Status |
|---|---|---|---|
| `stage_a_current_run`: three Stage A contracts | Current HB checkout and Core fixtures | Exact exits/log pins; no tracked lock/source changes | Complete; all four build/run exits 0. |
| `hb_rewired_projects`: ten non-WinUI test projects | Current HB 97c wiring, explicit roots, isolated outputs | Scoped build/test each safe project; no lock updates; exact failures and exits | In progress at capture. |
| Primary: recovery documentation | Agent fact-check of 3c7 custody and exact recorded results | Append facts without rewriting historical receipts or official backlog | Updated locally; `git diff --check` passes. |

The retry condition for full task 9 closure is: finish the ten-project scoped review, establish SDK/root reproducibility, reconcile every cited deleted path to exact pins/custody or `EvidenceUnavailable`, and review the wiring as one coherent change. Do not merge unrelated changes by bulk operation.

## 10% · Qualification readiness

The r7 package is internally verified only for its captured observation: four entries/four pins, zero mismatches; it preserves `qualificationAccepted=false`, `admission=None`, signing disabled, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`. It is not current M0-Q evidence. Qualification agent ownership is scoped to an append-only recovery-candidate manifest/package sourced only from exact parent-commit Git blobs whose surviving document pins match. No acceptance or admission is promoted.

| Owner | Dependency | Closure condition | Status |
|---|---|---|---|
| `hb_custody_candidate` | Surviving documented length/SHA pins and exact parent-commit bytes | New, separately pinned recovery-candidate package; every included byte matches; unresolved paths excluded and listed | In progress; r6/r7 remain untouched. |
| Qualification owner | Independent pins/custody, applicable signed evidence and clean-host deployment | M0-Q acceptance on exact scope; separately complete M6-Q/M8-Q | M0-Q `Blocked`; M6-Q/M8-Q `NotRun`; overall `NotEstablished`. |

## Open work and retry conditions

- Accept a generic typed effect/state contract and applicable ADR decisions before any production lowering. The ADC diagram must preserve Carry-controlled branch-local effects and ordered packed-flag writes.
- Prove exact production Csc consumption and complete source/compiler/helper closure; retry U2 only with the accepted observer/capture contract and a same-run pinned snapshot.
- Resolve ADR-0021 and prove the exact 256-entry parity payload before claiming full ADC flags.
- Complete common effect→HWIR and ordinary publication/Studio checks only after the above; require atomic failure/cancel last-good evidence. Keep `Unmapped`, `NotRun`, `NotEstablished`, `Blocked`, and `EvidenceUnavailable` distinctions.
- For qualification, verify the candidate custody manifest/package independently; it is not acceptance evidence by itself.
- Preserve every historical receipt, current `TempEnv` output and dirty path; do not reconstruct bytes from metadata or update lockfiles without an accepted RID policy.

## Append-only follow-up after the 04:54 capture

### Current HardwareBridge project checks

At current HB `97c0d7e`, all ten rewired non-WinUI test projects built in Release with SDK `11.0.101`, `--no-restore`, one isolated `--artifacts-path` per project, the pinned Core sibling `87d4a39`, `AllowDirtyCircuitWeaveCore=false`, and locked generation disabled. All ten build logs end in `EXIT 0`; normalized Git diff is clean for tracked source/fixture/lock paths. The current lockfiles are 1,169 B / worktree SHA-256 `6edeef6c7516add2e1c25bcea4c1809b4eddd1721b0a8118349209297c7cd227` (HEAD blob `e86cb18189755d7ee13ab3ae65a4978a393ae309`) and 1,036 B / worktree SHA-256 `c0ab31dd6c6fe7fd63bd58506cf8a2b6c73d494c3407774b6f9de3948acbb26c` (HEAD blob `492b04c256a102362c31ea6d4e18ecdb7e7c5dff`). Git normalizes their line endings, so the CRLF worktree SHA-256 is distinct from the committed blob identity. The project batch used `--no-restore` and did not retain a separate pre-run raw-byte hash snapshot. Logs are retained under `HardwareBridge/TempEnv/hb-r7-projects-r1/corrected-r2/`.

Runtime status is distinct from build status: `IssuePacketLaneResolution`, `IssuePacketMaterializationComposition`, and `IssuePacketMaterializationEligibility` exited `0`; `AssistCandidateAttempt` exited `-532462766` with `InvalidDataException: Pinned SMT outer-gate source identity differs`; five other runner startups were attempted but exited `-532462766` at the argument-usage guard, so their test bodies/evidence are `NotRun` pending documented source/oracle/output arguments and pinned fixtures (`IssuePacketNonScalarResolver`, `PageFaultDeliveryProjection.Runner`, `StageAwareFaultWinner.Runner`, `TrapCarrier.Runner`, `VectorPodCsr.Runner`). `VectorSegmentRead` startup also failed when `git ls-tree` targeted an unavailable historical temporary Golden Git repository, so its test body is `NotRun`. An exploratory invocation without required inputs is not treated as a product failure. No fixture was fabricated or fetched. These results do not close task 9; retry only with documented exact inputs and a reviewed pin correction where applicable.

The `AssistCandidateAttempt` pin failure is specifically `MicroOp.LoadStore.cs`: expected SHA-256 `5dac6c801751a25234c49c7f905dd56a6472bef8bcdc9de2e30cba872026193f`; current modified worktree member is 51,805 B / `56e1eb3be7fbe8555a3424e5f03639ce2febf33eb0c41b95a48c79bf25ef1742`; the pinned repository HEAD blob is 38,634 B / `1fc7371ca400931682d6373b367582df93724a156eae1544ec2d30233bd20920`. The other seven of eight checked input identities match. No expected bytes were found in reachable history or the local unpinned ZIP. Keep this failure open for the HardwareBridge outer-gate pin maintainer and HybridCPU source custodian; retry only with trusted matching bytes or an owner-reviewed source revision and complete pin update. Do not edit the SHA constant alone.

### Qualification custody candidate

An independent candidate package was prepared from exact parent blobs of HB commit `3c7fd55`: three CSR artifacts, **749,220 B total**, match deletion membership and the surviving length/SHA pins. The 6,734 B manifest SHA-256 is `b0340a4292acd8f55d211bf143591f09d18126efac21a0a5d22c3bb6e8d94ca9`. Its verifier exited `0` and was independently rerun. `csr-semantic-crosscheck.json` is excluded as `NotIncluded_PinMismatch`: documented expected SHA-256 `cc2e14b95a4bd1f7033eebb825a1c089720ed87662d868a8bc10dd3245768d4d` differs from the 668 B parent blob SHA-256 `5dc9ff2036498eb0f7a0199be7a613b7bff23c8bd2e395ab31df29fdebea49af`; other cited file families remain `NotIncluded` pending individual pin review. The README and verifier are at [the local candidate package](../../artifacts/csharp-hls/qualification-preflight/20261214-hb-3c7-custody-candidate/README.md).

The candidate directory is ignored by Core `.gitignore:88` (`artifacts/`) and is not staged or committed; it is a local recovery candidate, not tracked/accepted custody evidence. r6 and r7 remain unchanged. M0-Q remains `Blocked`, M6-Q/M8-Q `NotRun`, overall `NotEstablished`, admission `None`, signing disabled.

### Historical state-only model checkpoint

The first internal model checkpoint now exists in `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralEffectTransitionPrototype.cs`, with examples in `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectTransitionPrototypeChecks.cs` and a call at the start of that runner. It is nonserialized and not connected to the producer/materializer. It covers distinct SSA refs and state versions, ordered state reads/writes, complete disjoint Boolean path predicates, exact return-state versions, explicit alias proofs, a Carry-shaped diamond, branch-local read, a non-8080 clear/enable counter, reference formulas and state/order/type/alias/predicate mutations.

This is not yet a complete generic effect IR: it has no ordered Compute, Call, Throw or partial-write event and receives ordinary SSA inputs as transition-entry values. It cannot represent ADC's `a+b` before Carry read or helper invocation order; actual ADC remains `NotLowered`. Next generic extension is typed computation/evaluation order and helper effects, with exceptional/partial writes modeled or refused. Keep the existing common materializer pure-only and unchanged.

Under SDK `11.0.101`, `dotnet restore` with `RestoreLockedMode=true` exited `0`; Release `dotnet run --no-restore --artifacts-path ...` exited `0` and logged `DiagnosticOnly effect-transition prototype PASS`. Final confirmation log is 7,699 B / SHA-256 `e72332a1c400ea36c9f3f93958a5838131658d8296c5a823a528d9846aa0df3e`, with 0 warnings and 0 errors. The isolated restore log is 726 B / `a3a4f3d05a5c9ec5f1ba8d94cb79e695af3a136898abd5c471839cb2233518a7`; the earlier invalid restore invocation (explicit `RestorePackagesWithLockFile=false`) failed `NU1005` and was corrected to locked restore. Twenty tracked Core lockfiles had 0 length/SHA mismatches from the pre-attempt snapshot to the post-confirmation snapshot. Commands and exit files are retained under [`TempEnv/effect-transition-prototype-r2`](../../TempEnv/effect-transition-prototype-r2/); lock snapshots from r1 are in [`TempEnv/effect-transition-prototype-r1`](../../TempEnv/effect-transition-prototype-r1/).

The model was reviewed independently; the reviewer confirmed the branch-local ReadState fix and flagged the scope limitation above. All model checks passed in the full `CircuitWeave.CWINT06.BehavioralMultiResultPrototype` runner. The existing six-output synthetic ALU result was not repeated as new evidence; the runner's historical SyntheticOnly outputs remain unchanged in status.

## Core snapshot at the state-only checkpoint · 05:20 +03:00

Core is now at `eaafe8c6fb77266756b7ead6dd1fa2dcd6a9347b`, equal to `origin/master`. That commit contains the diagnostic transition-model source, its test helper before the final visible PASS marker, the runner invocation, and the first documentation pass. At this later observation the worktree has five modified tracked paths: this r8 note, the recovery checklist, the effect-transition proposal, the S-slice roadmap, and the test helper (the helper's visible PASS marker was added after the commit and included in the run below). The source model is committed; no `Program.cs` or production materializer change remains dirty.

The final runner used `Program.cs` 219,149 B / SHA-256 `8fb21eb6982144ce78ba1c7bc5ea3aa3d7b6a9134ae22dbde5afef849982ef11`, model source 20,520 B / `0321ec0f672c8d5aabc575c652058ff2295c9348588ec69cafcff9d8d5cf698c`, and helper source 16,462 B / `e42eb833a20265ae9839cd37acdacd475556a757296d34419cbd7b754cb0ed38`. These source pins bind this run only. The repository remains non-WinUI.

## Subsequent test-only model update

The worktree moves the model from the Roslyn source project to the CW-INT-06 test project's `Experimental/` directory and adds typed Compute with event tracing. The SDK 11.0.101 receipt above covers the state-only predecessor. The new build and runner are `NotRun`. Read-only review found that the swapped-predicate mutation accepts a changed path or a changed return, so it still needs assertions for the expected path, return and state together.

## Subsequent TempEnv custody audit

An independent verifier exited 0 for the [local custody candidate](../../artifacts/csharp-hls/qualification-preflight/20261214-hb-3c7-tempenv-custody-candidate/README.md). All nine cited TempEnv entries are `NotIncluded` because their Git parent blob pins differ from the documented historical pins. The candidate contains zero recovered payload bytes. Its manifest is 5,639 B, SHA-256 `b829558abe2e5730ef3ca594dfe82d64eca60d62e4255965a68b88e148953c7e`. Status is `RecoveryCandidateOnly`. M0-Q remains `Blocked`.

## Documentation consolidation checkout

HardwareBridge local HEAD `52cf4e563c72b256184045b7ea3b0e0d96ba8cd5` adds 11 `TempEnv` evidence files over `97c0d7ed1225e30dc548d81c92d10b8d5d11c33b`, the observed `origin/master` and tested revision. It adds the rewired project manifest and selected Stage A commands, exits and lock snapshots. Results retain the tested revision and input pins above. This consolidation ran documentation checks only.
