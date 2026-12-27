# PQ six chat test results

Test owner: QualificationTrustPlan dedicated test owner. Execution date: 2026-12-27 local workspace date. This is the complete report for the six requests present at the time of the inventory. It records scoped regression results and blockers; no qualification verdict is issued.

## Revisions and preserved work

| Repository | HEAD checked | Worktree context |
|---|---|---|
| Core `C:\Users\Yuriy\Desktop\CircuitWeave-main` | `f47ed43f64ec43381e4cf6beac0461b063e7b7e2` | Already had RepairPlan handoff, TEST_TODO, source and test edits. During this work, PQ owner forms and test requests were also modified/added by their owners, and `PinnedStepSchedule.cs` appeared. Preserved. |
| Studio `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main` | `f9aac636720271c0ec3529c71672b3b457b7c49d` | `handoff-studio.md`, Integration reader and ToolProviders smoke edits existed. Preserved. |
| HybridCPU `C:\Users\Yuriy\Desktop\HybridCPU Compilers` | `062ca5af99a0e4066327c6e66370528f0c92365f` | Existing `MemoryHandshakeLatencyContracts.cs` edit preserved. |

No restore was run. No solution-wide command was run. `CircuitWeave.Studio.WinUI` and its transitive graph were not inspected, built or run. The tested Core project reference graphs were checked for forbidden references; the CLI's optional HardwareBridge edge is disabled by its checked-in default (`EnableBridgeHwirCompat=false`). The selected test projects had `project.assets.json` targeting `net11.0`, no RID declared, and no new restore was requested. `global.json` selects SDK `11.0.101` with roll-forward disabled; that SDK is installed.

A concurrent source edit appeared during the first inventory. For the final three-suite execution, SHA-256 over sorted paths plus file SHA-256 values for all 715 Core `src/**/*.cs` files was identical before and after (`0af457de0a2dbde8ca46117096fcf453df5f338e36d98c8fb2a6044506f53e38`). Those three results therefore share a stable current working-tree source snapshot. HEAD alone does not capture those local edits.

## Request-by-request disposition

| ID | Executable scope found | Result/status | Evidence and limits |
|---|---|---|---|
| PQ-02 role binding | No implemented PQ role/issuer/verifier, signed custody-chain or PQ tuple reader identified. The owner response remains Proposed/Blocked with authority, typed custody resolution and exact signed bytes unresolved. General binding tests below do not implement this contract. | **Blocked / NotRun** for requested PQ behavior. | No authorized schema, original-attempt tuple, independent pins or signed/custody fixture. No test file created. |
| PQ-07/08 transport | Studio `StudioG3TlsReceiver.ReceiveAsync` plus `StudioG3AppliedPinSession.Consume` are real adjacent G3 transport contracts. They validate a caller-owned TLS transport, approved client leaf, expected context, HMAC frame, exact pin context and one-consume state. No matching test exists in the allowed test tree. | **Blocked / NotRun** for requested PQ-07/08 behavior. | Request's positive case needs approved independent pins and authorized fixture. No credentials/session key/remote or protected input was fabricated. TLS reader behavior is not promoted to PQ-07/08 or protected-host qualification. |
| PQ-10 observer | No same-attempt independent observer adapter or PQ-10 response reader identified. | **Blocked / NotRun**. | G1 tuple, observer adapter, key/custody inputs and authentic same-attempt trace remain unavailable. |
| PQ-18 resolver | No executable PQ-18 status resolver identified. The R1–R18/V4 owner response is a blank Proposed/Blocked form; signed required-set and authority semantics are unapproved. | **Blocked / NotRun**. | No authorized profile, source/revocation authority, resolver implementation or fixture. |
| PQ-13–16 physical/verdict | No authenticated physical inventory/approval reader implementing the proposed non-circular signed-root/custody joins identified. Existing process/isolation and build-input readers have different scope. | **Blocked / NotRun**. | Authentic collateral, signed inventory, authority and independent receipt are missing. The proposed v1.10 form is not an executable oracle. |
| COST1 intake | No typed D1–D7 reader/consumer/cache implementation identified. The intake review marks D1–D7 unprovided and capture/COST1/COST2 NotRun. | **Blocked / NotRun**. | No approved schema, expected context/pins, role/time/revocation source or same-attempt paired workload evidence. |

### Document consistency checks

Read the current QualificationTrustPlan README, six latest review files, `docs/TEST_TODO.md`, both RepairPlan handoffs, the six owner test requests, and their referenced owner forms/contracts. Confirmed each request file exists; Markdown links that appear in request files resolve; request and review status wording stays Proposed/Blocked/EvidenceUnavailable/NotRun as applicable. Owner forms retain unresolved blanks. In particular, PQ-02 custody/role/quorum choices are unresolved, PQ-07/08 selector and pin policy remain owner inputs, PQ-10 G1/G2 remain NotRun, PQ-18 required signed set and resolver authority remain blank, PQ-13–16 root/custody approval remains Proposed, and COST1 D1–D7 remain unprovided. These are document consistency observations, not tests of a live reader.

## Commands and outcomes

All commands below ran from `C:\Users\Yuriy\Desktop\CircuitWeave-main`. They are project-specific Release builds/runs with `--no-restore`; none targeted a solution.

| Command | Outcome |
|---|---|
| `dotnet run --no-restore --configuration Release --project tests\CircuitWeave.P01.Bindings.Schema\CircuitWeave.P01.Bindings.Schema.csproj` | Build completed; executable stopped before assertions because `samples\HybridCPU\bindings.v0.2.json` is absent from this checkout. Exit `-532462766` (unhandled `HardwareManifestException`, HWB0105). **Blocked / NotRun**, not a contract assertion failure. |
| `dotnet run --no-restore --configuration Release --project tests\CircuitWeave.P02.BindingResolution\CircuitWeave.P02.BindingResolution.csproj` | Build completed (two nullable warnings); executable stopped before assertions for the same absent `samples\HybridCPU\bindings.v0.2.json`. Exit `-532462766`. **Blocked / NotRun**. |
| `dotnet run --no-restore --configuration Release --project tests\CircuitWeave.RunPolicy.Smoke\CircuitWeave.RunPolicy.Smoke.csproj -- tests\CircuitWeave.RunPolicy.Smoke\Fixtures` | **Passed**, exit 0. Shared v1 pair; seven result and five session refusal vectors; six limit-boundary vectors; byte/depth/string/row bounds; typed resolution; no-write policy refusals; strict legacy transport. Build emitted existing documentation/platform analyzer warnings. This tests local run-policy behavior, not PQ role authority or qualification. |
| `dotnet run --no-restore --configuration Release --project tests\CircuitWeave.ProcessIsolationReceipt.Smoke\CircuitWeave.ProcessIsolationReceipt.Smoke.csproj` | **Passed**, exit 0. Shared synthetic positive fixture, seven refusals, external process pin mismatch, canonical artifact digest; preserved CandidateOnly/NotAdmitted/authentication-not-established. Not a signed PQ receipt or authentic protected evidence. |
| `dotnet run --no-restore --configuration Release --project tests\CircuitWeave.SameRunTargetInputsV1.Tests\CircuitWeave.SameRunTargetInputsV1.Tests.csproj` | **Passed**, exit 0. v1/v2 same-run input readers, order/refusal fixtures, missing images, DiagnosticOnly/NotAdmitted. Synthetic/local build-input evidence only. |

P01/P02 were initially invoked once from the aggregator workspace, which also lacked their expected repository-relative fixture path; they were rerun from Core and reached the same missing-input blocker. The final dispositions above are from the Core-rooted invocations.

## What the passes establish

The three green suites are useful adjacent regression coverage for bounded parsing, policy binding, pins, receipt refusal and same-run evidence joins in their existing local scopes. Existing test fixtures are synthetic/test-only; they do not supply authority, trusted custody, independent expected pins, real credentials, deployment approval, physical collateral or protected/remote evidence. No new test fixture or production code was created because the requested PQ contracts do not have an approved executable oracle and some require prohibited-to-fabricate inputs.

Green tests do not promote `BuildConfirmed`, `Integrated` or `CandidateOnly` to qualification. They do not close PQ-02/07/08/10/13–16/18, G1–G5, COST1/COST2, pair/improvement, protected, remote, physical or runtime scopes.

## Next open pool

### Модернизация

| Owner | Dependency | Nearest checkable result |
|---|---|---|
| Governance + Deployment + Core + Studio (PQ-02) | Versioned role/schema mapping, independent expected-pin custody, exact signed bytes and same-attempt context. | Frozen proposed reader contract with typed role/custody references and explicit refusal rules; no authority activated. |
| Host + Studio + Deployment/CA (PQ-07/08) | Approved D1–D6 policy, independent pins/credentials and an owned same-connection receipt contract. | Reader owner identifies exact non-WinUI path and supplies approved fixture contract; transport-before-G3 ordering and Consume/ACK semantics stated. |
| HB governance + independent observer (PQ-10) | G1 tuple, observer adapter, key custody/revocation and same-attempt trace. | Versioned observer coverage/loss/order contract plus an adapter boundary that can be reviewed without claiming live evidence. |
| Governance + Host (PQ-18) | Approved signed required-set version including R1–R18/V4, authority and revocation semantics. | Versioned resolver grammar and persistence/idempotency boundary with explicit unresolved/refused status behavior. |
| Architecture + IP + EDA + Release (PQ-13–16) | Authentic physical collateral, signer authority, frozen inventory grammar and independent custody receipt. | Versioned inventory/reader contract that binds root, signatures and custody without circular pins. |
| Core/HB + Deployment + independent verifier (COST1) | Completed D1–D7, expected context/pins, resolver and authorized time/revocation sources. | Frozen typed intake/consumer contract preserving attempt, scope, limitations and standalone nonprojection. |

### Тестирование

| Owner | Dependency | Nearest checkable result |
|---|---|---|
| Test owner + Core binding owner (PQ-02) | Approved executable role contract, independently authorized synthetic fixture scheme and P01/P02 missing sample restored through an authorized input source. | Run role binding missing/duplicate/conflicting/custody/scope/attempt refusal vectors against the identified reader; preserve current P01/P02 NotRun until the missing sample exists. |
| Test owner + Host/Studio (PQ-07/08) | Approved fixture source and session contract for G3; no fabricated key/cert/pin. | Add a new test-owned smoke file only after owner-supplied authorized fixture data, covering one-use, context/pin mismatch and trailing-data/shutdown ordering. |
| Test owner + HB observer owner (PQ-10) | Implemented observer adapter and authentic or explicitly synthetic owner-approved trace contract. | Test event loss, replay/order, invalidation and same-attempt joins in that reader’s declared scope. |
| Test owner + resolver owner (PQ-18) | Implemented resolver and approved versioned required-set fixtures. | Test missing/duplicate R/V4 rows, scope/digest mismatch, replay and transitive invalidation with distinct Blocked/Refused outcomes. |
| Test owner + independent verifier (PQ-13–16) | Implemented inventory/custody reader and approved synthetic fixtures; authentic physical evidence remains external. | Test root/signature/custody cardinality, duplicate/missing members, wrong attempt/scope and non-circular pin binding. |
| Test owner + Core/HB/Deployment (COST1) | Implemented D1–D7 contract, resolver/cache consumer and owner-approved fixture set. | Test type/version/scope/attempt joins, replay/expiry/revocation invalidation and nonprojection to PQ/G1–G5/COST2. |

`docs/roadmap/QualificationTrustPlan/PQ-six-chat-test-intake.md` contains the owner queue and request links. Requests remain sequential; new requests or implementation edits require a fresh exact snapshot before their dependent tests.

## Follow-up snapshot and Host reader recheck

A follow-up pass found Core HEAD `66026e17ac1e0ed0f491feb54207eff62711ebeb`, Studio `6ceb6e049b3174a174a54e1d95e06f241b94bcb7`, and HybridCPU `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`. New local edits, including `PQ-07-08-current-host-reader-recheck.md` and `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Fg01ProcessEdgeChecks.cs`, were preserved. The recheck identifies `tools/linux/csharp-hls-guest-peer.py::studio_tls_provisioner` as a static Host helper. It validates a supplied SHA-256 pin, TLS 1.3, ALPN, peer certificate equality, deadline and one-use delivery. It does not establish pin authority, deployment custody, a deployed caller, or an approved receipt mapping. PQ-07/08 remains Blocked/EvidenceUnavailable.

The existing `tests/CircuitWeave.CWR3.V4Transport.Tests` project had assets and a static project closure with no WinUI reference. Command

`dotnet run --no-restore -c Release --project tests/CircuitWeave.CWR3.V4Transport.Tests/CircuitWeave.CWR3.V4Transport.Tests.csproj`

passed with 15 synthetic transport and refusal checks. It covered candidate resolver byte freezing, stale pin and changed source refusals, complete and partial V4 pin groups, changed output and witness pins, generated-source ordering, no session or stage receipt publication, and CandidateOnly/NotAdmitted outcomes. The real current-Core probe reported `SKIP` because pinned local evidence files were absent. This is adjacent synthetic transport regression evidence. It does not establish PQ-07/08 credentials, independent pin custody, protected host evidence, or qualification.

The follow-up selected projects used SDK `11.0.101` from the checked-in `global.json`, `net11.0`, existing `project.assets.json`, no RID and no restore. Optional HardwareBridge project references remained disabled by default. No WinUI project or graph was accessed.
