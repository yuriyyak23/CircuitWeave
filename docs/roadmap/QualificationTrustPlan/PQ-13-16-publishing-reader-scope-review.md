# PQ-13–16 · Publishing reader-scope review

**ID:** `PQ-13-16-PUBLISHING-READER-SCOPE-20261228-01`. **Owner:** Publishing + independent verifier. **Status:** `Proposed` / `Blocked`; `EvidenceUnavailable`; G1–G5 and predicate enforcement `NotRun`.

## Current revisions and inputs

Core HEAD `66026e17ac1e0ed0f491feb54207eff62711ebeb`, HB HEAD `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`, Studio HEAD `6ceb6e049b3174a174a54e1d95e06f241b94bcb7`. Read-only inputs: current [QualificationTrustPlan queue](README.md), [physical phase](05-physical.md), [Publishing source scope](../../src/CircuitWeave.Visualization.Publishing/StudioCandidateEvidenceGate.cs), current Core/HB and Studio handoffs, [v1.10 form boundary](PQ-13-16-version-approval-form.md), and [test request](PQ-13-16-test-request.md). Existing local modifications to the two handoffs were preserved.

Commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, `rg --files`, and `rg` against the permitted Publishing scope. No tests, test harness, build, restore, runtime, EDA or measurement was run. WinUI and its transitive graph were not read or inspected.

## Reader-first finding

`StudioCandidateEvidenceGate` is a producer-side candidate integrity gate. It emits `CandidateOnly`, `Blocked` or `Refused`, validates local structure and hashes, and explicitly refuses to claim independent evidence promotion. Its provenance text describes `candidateUnqualified`; no PQ-13–16 envelope reader, detached transfer inventory reader, independent signer/trust verifier, custody join or same-attempt physical receipt consumer exists in the inspected Publishing scope. The current source therefore cannot safely consume the proposed v1.10 boundary without a versioned shared contract and an owner-approved external inventory reader.

No concrete production edit is justified in this scope. Adding a local parser or interpreting `CandidateOnly` provenance as PQ evidence would cross the stated authority boundary and fabricate a trust input. A safe next implementation would require a separately owned reader contract, bounded byte codec, exact inventory/custody schemas, trusted-key/revocation source, same-attempt tuple and refusal vocabulary. Those inputs are absent from the queue and handoffs.

## Limits and blocker

This is a source-scope review only. Existing RepairPlan `CandidateOnly`, build records and local hashes do not become PQ evidence. Standard/ExtendedLocal, protected/remote/physical/COST and G1–G5 remain separate. No credentials, approvals, provenance, pins, receipts or verdicts were created. Blocker: no approved non-circular inventory contract, independent expected context, signed receipts or physical collateral.

## Next open pool

**Modernization:** Publishing + independent verifier, with Deployment/Host/HB and Architecture/IP/EDA dependencies. Nearest result: owner-approved reader/inventory/custody contract and refusal matrix, followed by a bounded reader implementation in an explicitly owned file.

**Testing:** test owner through the coordinator, using [PQ-13–16-test-request.md](PQ-13-16-test-request.md). Dependency: approved reader contract and authentic or explicitly scoped fixtures. Nearest result: positive/refusal outcomes for byte identity, duplicate joins, custody mismatch, stale/revoked trust and scope mismatch; all remain `NotRun`.
