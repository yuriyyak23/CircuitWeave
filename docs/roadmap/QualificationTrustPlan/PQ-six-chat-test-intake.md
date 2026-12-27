# PQ six chat test intake

Owner: QualificationTrustPlan test owner. This file is the test owner’s queue; each production chat owns its separate `PQ-XX-test-request.md`. Requests are processed sequentially against an identified source snapshot. Concurrent edits are recorded and are not overwritten.

## Snapshot and inputs

Initial source snapshot: 2026-12-27 (local workspace date), HEADs verified before review:

| Repository | HEAD | Existing local changes preserved |
|---|---|---|
| `C:\Users\Yuriy\Desktop\CircuitWeave-main` | `f47ed43f64ec43381e4cf6beac0461b063e7b7e2` | `docs/TEST_TODO.md`, RepairPlan handoff, several Roslyn/Verification production files and a test file |
| `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main` | `f9aac636720271c0ec3529c71672b3b457b7c49d` | `handoff-studio.md`, Integration reader, ToolProviders smoke test and new smoke test file |
| `C:\Users\Yuriy\Desktop\HybridCPU Compilers` | `062ca5af99a0e4066327c6e66370528f0c92365f` | `MemoryHandshakeLatencyContracts.cs` |

No restore is authorized. No solution-wide command is permitted. The `CircuitWeave.Studio.WinUI` project and its transitive project graph are excluded from inspection, edits, builds, tests, and launch. Build candidates require prior SDK/assets/RID/flags/reference checks. Tests may not manufacture credentials, physical/remote/protected inputs, or authentic evidence. Synthetic fixtures must say `Synthetic` and cannot establish qualification.

Primary inputs: `README.md`; `RepairPlan/handoff-core-hb.md`; `RepairPlan/handoff-studio.md`; `docs/TEST_TODO.md`; latest `PQ-02-role-binding-response-v4-review.md`, `PQ-07-08-v3-crosswalk-review.md`, `PQ-10-owner-decisions-v4-review.md`, `PQ-13-16-v1_9-closure-review.md`, `PQ-18-resolver-response-v4-review.md`, `PQ-COST1-owner-input-intake-review.md`, and their linked owner forms/contracts. These documents define proposed requirements and test boundaries; they do not themselves prove implementation.

## Queue

| Chat / scope | Owner | Test direction and initial disposition | Dependencies / blockers | Status |
|---|---|---|---|---|
| PQ-02 role binding | Core trust/reader owner; test owner executes | Check implemented role/reference binding and refusal behavior; missing, duplicate, conflicting role/pin bindings only where executable production contract exists. Document checks for proposed mapping fields. | Approved roles, independent expected pins, authority/source bytes and live context remain external. | Blocked / NotRun; no implemented PQ reader; P01/P02 stopped on missing checkout fixture |
| PQ-07/08 transport | Host + Studio owners; test owner executes | Inspect TLS/mTLS reader and pin/context one-consume path; test bounded parsing, binding, replay/invalidation if implemented. Proposed sequence/crosswalk gets consistency checks. | Approved credentials, pins, challenge and owner allowlist; do not fabricate. | Blocked / NotRun; adjacent G3 reader inspected; no authorized test fixture |
| PQ-10 observer | HB governance/observer owners; test owner executes | Inventory observer reader/adapters and evidence joins; test lifecycle, loss/unavailable, ordering/replay only for implemented contracts. Proposed observer contract gets document consistency checks. | G1 tuple, observer adapter, authentic same-attempt trace and independent observer evidence. | Blocked / NotRun; observer contract and same-attempt evidence absent |
| PQ-18 resolver | CA + Host + Studio owners; test owner executes | Inspect resolver and policy/runtime gate readers; test scope/attempt/pins, rotation/revocation, stale/replay/invalidation where executable. Proposed governance matrices get consistency checks. | Approved issuer/role/revocation source, trusted time and live context. | Blocked / NotRun; no resolver or approved signed required-set |
| PQ-13–16 physical/verdict | Architecture/IP/EDA/Release and independent verifier; test owner executes | Test real evidence-cardinality, custody, subject/attempt/scope joins and refusal paths if a production reader exists; otherwise consistency-check templates and matrices. | Authentic supplier/physical collateral, runtime lock, constraints, reports and independent receipts unavailable; no synthetic authenticity. | Blocked / NotRun; no authenticated physical inventory reader or authentic collateral |
| COST1 intake | Core/HB + Deployment + independent verifier; test owner executes | Test implemented intake/consumer scope and cache invalidation; otherwise verify crosswalk/matrix/contract consistency. Keep COST1 distinct from COST2 and G1–G5. | Owner D1–D7 values, approved schemas, paired workload/baseline data, trusted custody and same-attempt evidence absent. | Blocked / NotRun; D1–D7 unprovided and no typed consumer |

## Execution log

Commands, selected project paths, source snapshot, SDK/assets/RID/reference checks, results, evidence links and limits will be appended here as work proceeds. Full report: `PQ-six-chat-test-results.md` (to be created after execution inventory).

Qualification boundary: green tests can support only the named implemented behavior at the tested snapshot. They do not promote `BuildConfirmed`, `Integrated`, or `CandidateOnly` to qualification and do not close G1–G5, COST, or any untested scope.

## Requests received

The six owner request files were present during the inventory pass and were read without modification: [PQ-02](PQ-02-test-request.md), [PQ-07/08](PQ-07-08-test-request.md), [PQ-10](PQ-10-test-request.md), [PQ-18](PQ-18-test-request.md), [PQ-13–16](PQ-13-16-test-request.md), and [COST1](PQ-COST1-test-request.md). Local Markdown links in the requests resolve. Request-side statuses are Proposed/NotRun or Blocked/NotRun as stated by their owners.

## Implementation and execution snapshot

The safe implementation scan found no PQ-02 role/custody verifier, PQ-10 observer adapter, PQ-18 status resolver, PQ-13–16 authenticated physical inventory reader, or COST1 typed intake/consumer reader. Studio has `StudioG3AppliedPinSession` and `StudioG3TlsReceiver` for the adjacent G3 transport/pin contract. Their exact context, HMAC and one-consume contract was inspected; there is no matching test in the allowed Studio test tree. Required authorized transport credentials/fixture and governance mapping are absent, so no G3 fixture was invented or test added.

A later status check found additional concurrent owner-form edits and `src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs`; all were preserved. Three selected Core suites were rerun with a stable source fingerprint before and after: SHA-256 `0af457de0a2dbde8ca46117096fcf453df5f338e36d98c8fb2a6044506f53e38` over 715 `src/**/*.cs` files. Detailed outcomes and all exact commands are in [PQ-six-chat-test-results.md](PQ-six-chat-test-results.md).


## Follow-up update

The current Host helper review identifies `tools/linux/csharp-hls-guest-peer.py::studio_tls_provisioner`. It is static reader coverage only. It requires deployment-supplied certificate SHA-256, hostname and TLS context, then checks TLS 1.3, ALPN and peer DER pin before one-use delivery. Authority, custody, deployed caller and receipt mapping remain open.

A safe existing synthetic suite, `CircuitWeave.CWR3.V4Transport.Tests`, was run in Release with `--no-restore`. It passed 15 transport/refusal checks and kept CandidateOnly/NotAdmitted. The real pinned evidence probe was skipped because local pinned evidence files are absent. This adds regression evidence for adjacent transport behavior while PQ-07/08 stays Blocked/EvidenceUnavailable.
