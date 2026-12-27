# PQ-18 · resolver response v4 independent review

- **ID:** `PQ18-RESOLVER-RESPONSE-V4-REVIEW-20261227-01`
- **Owner:** Governance + Host admission reader; independent document review. Accountable identities and approver remain blank.
- **Status:** `Proposed` / `Blocked`; external evidence `EvidenceUnavailable`; runtime `NotRun`.
- **Revision:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB and Studio revision bases in the reviewed form are `9b71dd854d34f220998249558c5d5509a8cdf93c` and `76ffca4459ac417b072cc06288601538a0dad062` respectively; their HEADs were not independently checked in this pass.

## Exact inputs and limits

Read [updated owner response](PQ-18-status-resolver-owner-response.md), [v3 review](PQ-18-resolver-response-v3-review.md), [queue](README.md), [PQ-18 phase](02-authority.md#pq-18-ротация-и-отзыв), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoff tails. Core target documents were already untracked; existing changes were preserved. Status cannot enumerate other chats. No WinUI project or dependency graph was inspected. This is a document review; no signed assignment, source response, receipt or operational proof was supplied.

## Finding-by-finding review

| Finding | Current coverage | Remaining reader/owner boundary |
|---|---|---|
| **Signed projection** | Common text now expressly covers response version, every selected R1–R18 response, unresolved/refused entries, full scope and authorized attachments or independently verifiable versioned joins. V4 question asks exact projection and preimage. | Wording addresses the former R1–R6 omission. The selection rule must still prevent an omitted required row being silently treated as not applicable; V4 questions themselves are not explicitly named in common coverage. Owner must define required row set, signed response version and whether V4 answers are in the signed record/join. No bytes or signature exist. |
| **Typed outcomes** | Blank questions distinguish lifecycle, resolver transport/error and admission outcome domains and request mappings/unknown refusal. | Enums, transitions and projection from each domain remain unanswered; no candidate state is approved. Unknown values cannot become successful admission. |
| **Status-source authority/freshness** | Blank fields request signer/issuer role, independent authority, signed projection/scope, trusted observation time, freshness policy and signer revocation. | No authority, exact time proof, policy preimage/bound, clock uncertainty or transfer-time recheck is selected. Missing or untrusted inputs refuse. |
| **Revocation cross-product** | Blank question asks lifecycle state × CA credential/signer status, precedence, effective time, propagation, reissue and conflict resolver. | Required states, issuer hierarchy and the result for each pair remain unfilled. No historical receipt or reissue outcome can be inferred. |
| **Receipt persistence** | Blank fields ask causal order of status read, linearization/commit and persistence, atomicity proof, crash recovery, resolver and replay/correction. | No mechanism proves that a receipt reflects the committed operation; the owner must specify durable outcome recovery if commit succeeds but receipt persistence fails. Unknown commit remains `Unknown`. |
| **Idempotency preimage** | Blank fields request canonical key preimage and namespace bound to assignment revision, status epoch, complete artifact bytes/digest/scope and original request/attempt; collision and concurrent lookup rules requested. | Grammar, exact byte framing/domain, collision handling and same-request outcome lookup are not defined. A digest claim alone does not establish exact artifact identity. |
| **Closure wording** | Response form continues to state `Proposed` / `Blocked`, external evidence absent and runtime `NotRun`; it separates assignment from operational gates. | Shape coverage is not an approved contract or live evidence. The form's prior command/outcome section describes its earlier creation; this review does not treat it as verification of this update. |

## Cross-reference and closure result

The prior v3 signed-projection omission is addressed for the selected R1–R18 range and attachments **as proposed wording**. The additional V4 questions sit outside that named range, so their signed inclusion or separately authenticated join is still an explicit owner decision. The form references the v3 review; its actual response version, selected required rows, canonical signed bytes and authorized signer remain blank. No mechanism, enum or trust source is chosen here.

## Commands, evidence and next pool

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` and `rg`; `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-resolver-response-v4-review.md` is the document check. The new review is untracked, so `git diff --check` alone does not inspect its contents; no test/build/restore/runtime was run.
- **Evidence:** planning documents and handoff references above only. No owner decision, status response, trust input, signature or admission receipt was supplied.
- **Limits:** no values/identities filled, no policy selected and no operational or PQ verdict inferred. Runtime `NotRun`.
- **Blockers:** required-row and V4 signature coverage, typed outcome decisions, authorized status source/freshness, revocation ordering, commit/receipt proof and exact idempotency bytes remain unresolved.
- **Next pool:** Governance + Host admission reader decide the signed version/required rows and V4 coverage, then return independently resolvable owner decisions for source authority, revocation, persistence and idempotency. Reader verification and any same-attempt operational proof remain separate later gates.
