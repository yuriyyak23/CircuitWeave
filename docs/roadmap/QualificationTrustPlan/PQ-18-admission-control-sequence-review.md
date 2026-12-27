# PQ-18 · governance assignment admission sequence review

## Record

- **ID:** `PQ18-ADMISSION-CONTROL-SEQUENCE-REVIEW-20261227-01`
- **Owner:** CA + Host + Studio governance; Architecture/IP/EDA performs this independent document review. Accountable identities remain unassigned.
- **Status:** controls `Proposed`; admission/operational gates `Blocked`; runtime `NotRun`.
- **Authority:** sequence and refusal review only. No identity, approval, role assignment, governance trust source, external evidence or operational gate closure is asserted.
- **Revisions:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`.

## Exact inputs and limits

Read [QualificationTrustPlan queue](README.md), [PQ-18 phase](02-authority.md#pq-18-ротация-и-отзыв), current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs, [governance packet](PQ-18-governance-decision-packet.md), and [packet v2 review](PQ-18-governance-packet-v2-review.md). Core has existing tracked and untracked local changes; they were preserved. HB HEAD matches the handoff and has a local modified source file; Studio HEAD matches the handoff and working tree was clean. Working-tree status does not establish a complete parallel-chat inventory. No WinUI project or transitive graph was inspected.

This review is limited to the proposed governance assignment check before accepting an event/receipt under a role. It does not specify a runtime implementation, decide governance policy values, validate a real signer, or turn a governance assignment into PQ operational evidence. No approval or governance response exists in the inspected scope.

## Proposed fail-closed admission order

The controls are mutually dependent and should be checked in this order for a role-bound event/receipt. This is a proposed validation sequence, not an accepted protocol:

1. **Resolve exact assignment bytes.** Obtain the immutable versioned assignment record and its scope through the designated governance resolver. Preserve exact bytes and digest; do not reconstruct from mutable fields or a team name.
2. **Verify authority and signature over exact bytes and scope.** Resolve the approver role/authority source, quorum/delegation rule, signature binding and scope. Verify the signature covers the precise immutable record and requested role/resource scope. A valid mathematical signature without authorized role and scope is insufficient.
3. **Resolve current appointment lifecycle state.** Check effective revision, supersession, suspension, compromise and revocation as of the admission decision. A previously valid signature does not prove that the appointment is still current. Resolve authoritative status and causal/version reference; if unavailable or inconsistent, stop.
4. **Apply conflict and substitution record.** Resolve declared conflict/recusal, substitute identity and authority, and the approval record that covers the substitute. Confirm that the producer/operator is not also the sole independent resolver where the gate claims independent proof. Missing or contradictory recusal data stops admission.
5. **Match role and exact scope to the requested artifact.** Confirm the assignment authorizes the named producer, resolver or signer role for this gate, event/receipt type, generation/context, attempt and scope. Do not extend an assignment to other roles, contexts or attempts by inference.
6. **Admit the artifact under that checked assignment revision.** Bind the artifact/receipt to the assignment-record digest/revision and the exact scope/status observation used. If assignment status changes during the admission race, re-resolve and refuse unless owners define an approved atomic/versioned boundary. This final step is evidence admission only; it is not operational admission/use of a generation.

### Refusal at every step

Unknown resolver, missing record, signature mismatch, unverifiable authority, scope mismatch, missing quorum/delegation proof, stale/superseded/suspended/revoked assignment, unresolved conflict, invalid substitute, status race or unavailable lifecycle source yields refusal of the role-bound evidence. Keep the affected qualification gate `Blocked` or `EvidenceUnavailable`; do not infer an approval, current appointment or runtime state. A later successful record cannot retroactively repair an earlier artifact or attempt unless an owner-approved contract explicitly permits and independently verifies that binding.

## Sequence review findings

| Proposed control | Required place in sequence | Exact bytes/scope relationship | Unresolved owner input / fail-closed result |
|---|---|---|---|
| **Signed versioned record** | First, before any assignment is used. Authority and scope verification follows record resolution. | Signature must cover the exact canonical decision bytes and the complete named role/resource scope, with resolvable version and trust path. A content digest alone is not an approval. | Governance must define canonical record and signature profile, approver authority source, quorum/delegation evidence and resolver. Until all verify, no assignment is effective. |
| **Recusal/substitution** | After assignment record and approver authority resolve, before role/scope matching and evidence admission. | Record must identify the conflict disclosure, recusal, substitute and basis, and approver decision; all are within the signed bytes/scope. Do not infer substitution from an absent signer. | Governance must define required fields and independent substitute check. Missing or conflicted approver path refuses admission. |
| **Lifecycle/revocation check** | After signature validation and before each evidence admission/transfer under that assignment. | Current status must resolve to the exact assignment version, role and scope. Superseding/revoking one scope must not be silently treated as revoking or retaining a different one. | Governance must name authoritative status source, resolver, version/counter or causal semantics, change/revocation authority and outage behavior. Unknown status blocks evidence. |
| **Admission binding** | Last, after all prior checks succeed; repeat at any later transfer boundary if owner policy requires fresh status. | Accepted artifact references the exact assignment digest/revision, role, scope and lifecycle-status observation used. The observation and artifact must be immutable and joined, not merely checked in separate mutable state. | Governance + reader owners must define race handling between status check and admission commit. Without an atomic or otherwise verifiable binding, fail closed. |

## Independence boundary

Role assignment and recusal records are governance evidence. They are not freeze, inventory, terminal-state, lease/session closure or lifecycle receipts. A governance verifier may establish who is authorized to perform/resolve a proof role; it cannot establish that the role performed a complete runtime observation. Operational gates still require their own same-attempt artifacts and designated independent resolver. Role assignment never makes a producer's self-report independent and never grants `ReaderReady`, switch, retirement or PQ verdict.

## Commands, evidence and blockers

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; the only file owned for creation is this review. A document-only `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-admission-control-sequence-review.md` is the content check. No build, tests, restore or runtime.
- **Evidence links:** queue, phase, handoffs, packet and review above. These are planning references only. No governance-signed assignment, authority trust source, lifecycle status response, recusal record or admitted operational artifact was supplied.
- **Limits:** no identities, authorities, quorum, signatures, credentials, pins, provenance, receipts or verdicts were generated. No operational evidence was inferred from RepairPlan handoff outcomes.
- **Status:** Proposed controls remain `Proposed`; governance assignment/admission `Blocked`; external governance/runtime evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Blockers:** approver authority/quorum/delegation, exact-byte signature/scope profile, explicit recusal/substitution rule, authoritative current appointment lifecycle/revocation resolver, and race-safe binding of status to evidence admission are unanswered.
- **Next pool:** governance returns the blank GP decisions with a signed, immutable, scope-bound role record and status resolver contract. Core/independent reader owners define exact admission-time validation and refusal mapping. Only afterward can operational owners separately provide same-attempt runtime artifacts; keep all PQ-18 runtime gates `NotRun` until then.
