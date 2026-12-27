# PQ-07/08 · allowlist owner decision template v3 review

**ID:** `PQ-07-08-ALLOWLIST-OWNER-TEMPLATE-V3-REVIEW-20261227-01`  
**Owner:** PQ-02 register owner + Authority/schema; independent verifier review  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; canonical selector blank; D1–D6 remain open.

## Revision and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [QualificationTrustPlan queue](README.md), [template v3](PQ-07-08-algorithm-allowlist-owner-decision-template.md), [template v2 review](PQ-07-08-allowlist-owner-template-v2-review.md), [PQ-02 algorithm link review](PQ-07-08-algorithm-link-v3-review.md), [PQ-02 owner form](PQ-02-reference-contract-owner-form.md), [PQ-02 external-input register](PQ-02-external-input-register.md), current [Core/HB handoff](../RepairPlan/handoff-core-hb.md) and [Studio handoff](../RepairPlan/handoff-studio.md).

The target template and prior review are untracked local documents; they were preserved. Current handoffs retain external blockers for approved transport tuple, producer receipt and Host-issued context/receipt inputs. They provide no allowlist approval or artifact evidence. No WinUI or transitive graph was accessed.

## Audit findings

| Check | Finding | Result |
|---|---|---|
| One authoritative selector | The canonical PQ-02 item-mapping choice is explicitly the only authoritative selector. The three options are mutually exclusive by instruction and remain unselected. | Pass structurally. |
| Legacy field non-authority | The former top-level choice is marked deprecated, non-authoritative, and “do not complete or use.” The text says it cannot override the canonical selector. | Pass structurally. |
| Existing named-item branch linkage | Requires exactly one named PQ-02 item, approved contract/registry version and exact normative clause/field path. The row separately requests exact artifact/version, bytes/boundary/length/SHA, scope/purpose/membership, publisher and approver authority/signatures, custody/readback, and revocation/freshness; candidate PQ-02 references must be tied to exact clauses. | Pass as blank prompts. No item or clause is proven to cover the allowlist. |
| Versioned-extension branch linkage | Requires reason, decision owner/authority, proposed registry/reference change, required semantics, schema review dependency and refusal while absent/unapproved. Shared artifact and evidence sections provide blank slots for bytes, scope, authority/signature, custody and status. | Pass as a design prompt only. The extension and its exact normative mapping do not exist in this evidence set, so this branch cannot establish allowlist acceptance. |
| Generic references | `PQ02-EV-REGISTRY-REFS` and `PQ02-EV-SIGNER-REFERENCE` remain candidates; the form expressly says generic fields are not normative coverage by themselves. | Pass; candidate refs alone must be refused as insufficient. |
| Conflicting legacy value | A legacy value cannot decide or override the canonical choice. Text directs owner clarification on conflict; the fail-closed section leaves the slot unresolved pending exact evidence and independent resolution. | Pass with a handling limit: any conflicting historical value remains a refusal/unresolved condition until owner clarification; it is not silently reconciled. |
| Fail-closed omissions | Blank/multiple/conflicting/partially supported canonical choices, missing evidence, and unknown/stale/revoked/indeterminate status remain unresolved/blocked or evidence unavailable; checks not performed remain `NotRun`. No new refusal code is introduced. | Pass as preparation language. |

## Remaining evidence and acceptance boundary

The wording resolves the v2 two-selector ambiguity without supplying any decision. For the existing-item branch, acceptance still requires an owner-provided exact item/clause mapping and verifier-checkable evidence for every listed semantic. For the extension branch, selecting “required” can record only that a versioned change is needed; it cannot stand in for the approved extension, its normative mapping, or the allowlist evidence. No branch presently passes because values, authorities, bytes and approvals are absent.

All status language remains preparatory. `Proposed` / `Blocked` is not ReaderReady or a PQ verdict; D1–D6 remain open. No choice or ID was added.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of the queue, v3 template, prior v2 review, PQ-02 inputs and current handoffs. Created only this review file. No tests, build, restore, runtime, live evidence check or production-source inspection. WinUI and its graph were not accessed.

**Blockers:** absent exact approved allowlist bytes/scope; publisher and approver authority/signatures; custody/resolver/readback; freshness/revocation evidence; PQ-02 owner decision and normative mapping; independent verifier acceptance.

**Next pool:** PQ-02 register and Authority/schema owners resolve the canonical branch and provide exact referenced artifacts and authority evidence; independent verifier checks the branch against those exact bytes and semantics. Keep the selector blank and D1–D6 `Proposed` / `Blocked` until those inputs exist.
