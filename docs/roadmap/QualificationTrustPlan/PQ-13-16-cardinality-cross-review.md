# PQ-13–16 · receipt cardinality cross-review

**ID:** `PQ-13-16-CARDINALITY-CROSS-REVIEW-v1`. **Owner:** Publishing + independent verifier; Deployment and artifact owners supply trust/custody inputs. **Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`.

## Revisions and inputs

Checked Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core has concurrent edits, preserved. Reviewed [receipt cardinality decisions](PQ-13-16-receipt-cardinality-decisions.md), [artifact closure proposal](PQ-13-16-artifact-closure-proposal.md), [evidence template](PQ-13-16-evidence-template.md), [verdict crosswalk](PQ-13-16-verdict-crosswalk.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [negative/refusal review](PQ-17-20-negative-refusal-review.md), current queue and latest visible Core/HB + Studio handoffs. Commands: read-only `Get-Content`, `git rev-parse HEAD`, `git status --short --untracked-files=no`. No build, test, restore, runtime, WinUI or graph command was run.

## Cardinality comparison

| Question | One aggregate G5 receipt per closure | Per-child receipts plus closure receipt | PQ-17 v1 support |
|---|---|---|---|
| Parent vs child | Aggregate receipt can name parent package digest and explicitly cover each child ID/length/SHA; parent digest alone is insufficient | Parent has its own identity/receipt and each child is separately signed/receipted | One evidence row carries one evidence digest and one `receiptId`/`receiptDigest`; no parent/child relation exists |
| Receipt cardinality | Exactly one independent receipt for one closure tuple, covering canonical child set | Exactly one valid child receipt per required child, plus one closure receipt over the receipt set | One receipt reference per row; multiple rows could reference different receipts, but no normative child linkage/cardinality is defined |
| Canonical child set | Receipt signs canonical ordered child IDs + raw length/SHA + roles and tuple, via a specified set/root digest | Closure receipt signs canonical ordered child receipt IDs/digests and the same tuple | No child ordering, set digest, nested inventory or recursive coverage is defined |
| Custody | Must bind each child’s owner/custodian/recipient/transfer even under one signer | Must bind each child receipt and custody chain, then closure custody | No custody or recipient fields in the verdict evidence row |
| Replay/omission | Replayed receipt/nonce or omitted required child invalidates whole closure | Replayed child/closure receipt or missing child receipt invalidates the affected closure | General receipt replay refusal exists, but no constituent-set nonce/cardinality/omission rules |
| Mismatch/invalidation | Any child byte/tuple/role change invalidates aggregate signature/closure | Child mismatch invalidates child receipt and closure receipt | Evidence or receipt digest mismatch is refused, but no defined child cascade/invalidation |
| Migration | Requires a new receipt/closure envelope and mapping to one v1 row, or new outer version | Requires per-child receipt inventory and closure mapping, likely new envelope and possibly outer version | Neither representation is normatively specified |

## What is representable today

PQ-17 v1 can represent **one G5 evidence object** with one digest and one signed-receipt reference that binds the evidence kind/digest and same-attempt subject/policy/scope/pins. If owners supply a separately versioned closure artifact, its entire canonical bytes could be treated as that one evidence object and its aggregate receipt referenced by the one row. However, the current contract does not define or validate that the closure bytes contain every required child, how the child set is ordered/digested, or how the aggregate receipt covers child raw bytes and custody. Therefore neither the aggregate form nor the per-child-plus-closure form is fully representable as a verified constituent closure in v1. The single-row aggregate reference is only a possible external packaging approach, not accepted v1 semantics.

## Exact owner decision

Publishing and the independent verifier must jointly choose one cardinality model and publish a versioned contract that states: (1) parent and child artifact identities, (2) child role/cardinality and canonical ordering, (3) exact raw length/SHA and parent relation, (4) canonical child-set bytes and digest algorithm, (5) signer/source role for each receipt layer, (6) custody/recipient references, (7) nonce/replay, expiry/revocation and omission/mismatch invalidation, and (8) how the chosen closure maps to the v1 single G5 evidence row or a separately versioned outer verdict. Deployment must approve trust roots, signer/recipient identities and revocation source; artifact owners must supply custody records. Preserve v1 bytes and reject unknown versions; do not reinterpret a lone `receiptId` as a child-set receipt.

## Limits, status and next pool

No constituent artifact, child-set or aggregate package numeric limits are established by this cross-review. PQ-17 v1 limits apply only to its verdict artifact and listed references; owners must set separate per-file, child-count, aggregate, identifier and pre-allocation limits for the closure.

No receipt, custody record or evidence was supplied or created. Status is `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; G5 `NotRun`. Next pool: Publishing + independent verifier decide and version the cardinality/closure semantics; Deployment supplies trusted signer/recipient/revocation inputs; artifact owners supply raw child inventory and custody. Then perform reader-first refusal review before writer activation.

