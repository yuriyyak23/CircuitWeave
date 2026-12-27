# PQ-07/08 · allowlist owner decision template v2 review

**ID:** `PQ-07-08-ALLOWLIST-OWNER-TEMPLATE-V2-REVIEW-20261227-01`  
**Owner:** PQ-02 register owner + Authority/schema; independent verifier reviews; Host + Deployment + Core prepared this audit  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; no branch selected; allowlist evidence slot remains `UNRESOLVED`.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Current [QualificationTrustPlan README](README.md), [allowlist owner decision template v2](PQ-07-08-algorithm-allowlist-owner-decision-template.md), [decision-row review](PQ-07-08-allowlist-decision-row-review.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.

The target template and decision-row review are untracked local documents; they were preserved. F18/ST07 and F16 handoffs remain contextual evidence of missing approved transport tuple, producer receipt and Host-issued context/receipt inputs, not authority or allowlist evidence. No WinUI or graph was accessed.

## Post-update audit

| Check | Exact template evidence | Result |
|---|---|---|
| Choice cardinality within the new mapping row | “Exactly one choice (none selected)” offers `EXISTING_NAMED_ITEM_COVERS_ALLOWLIST`, `FORMAL_VERSIONED_REGISTRY_EXTENSION_REQUIRED`, or `UNRESOLVED_BLOCKED`; introductory text says blank/conflicting/partial means unresolved. | Pass locally; all three options are blank. |
| Existing named item and normative clause | Existing branch asks for exactly one of eight item numbers/title, approved contract/registry version and exact normative clause/field path. | Pass as a blank prompt. It does not assert that any named item currently covers an allowlist. |
| Extension alternative | Separate branch asks why existing coverage is insufficient, change owner/authority, proposed change description, affected registry/reference contract, review dependency and old/unknown-reader refusal; version/ID are explicitly unassigned. | Pass as a design-choice prompt only. No extension, schema fields, version or ID is approved or created. |
| Bytes and digest | Existing-item branch asks exact artifact reference/version, bytes, byte boundary, byte length and SHA-256. The full artifact section separately requests canonical/media/schema version and verifier. | Pass as blank slots; no bytes/digest supplied. |
| Scope and purpose | Existing-item branch asks protocol/purpose, scope, accepted algorithms/parameters and membership rule. Full artifact section asks package/schema/registry and endpoint/audience/policy/generation scope and exclusions. | Pass as blank slots; omitted or ambiguous applicability must refuse existing-item sufficiency. |
| Publisher/approver and signatures | Separate publisher and approver sections request owner/role, authorization/key references, signature/authentication reference, bytes/decision coverage, quorum and key status. Mapping row requires those fields to be covered by the normative clause. | Pass as blank prompts; no authority or approval is present. |
| Custody/readback | Artifact section requests source/custodian, delivery, transfer, per-hop length/SHA, independent resolver, exact returned object, retention and immutable readback. | Pass as blank prompts; no custody chain supplied. |
| Revocation/freshness | Fields request list/key generation, trusted time, authenticated status, `checkedAt`, maximum age, recheck, expiry and rollback/future handling. Mapping branch requires coverage of the same fields. | Pass as blank prompts; no status or approved threshold supplied. |
| Generic refs | Candidate `PQ02-EV-REGISTRY-REFS` and `PQ02-EV-SIGNER-REFERENCE` remain in an unselected mapping table. Text says generic fields are not normative coverage by themselves. | Pass; candidate refs alone cannot satisfy the row. |

## Remaining choice-consistency gap

The template retains an earlier top-level **Decision choice** field (`EXISTING_REFERENCE_SUFFICIENT`, `VERSIONED_REGISTER_OR_REFERENCE_CHANGE_REQUIRED`, `UNRESOLVED_BLOCKED`) and adds the separate PQ-02 item-mapping choice (`EXISTING_NAMED_ITEM_COVERS_ALLOWLIST`, `FORMAL_VERSIONED_REGISTRY_EXTENSION_REQUIRED`, `UNRESOLVED_BLOCKED`). Each field says to choose exactly one, but the template does not say whether both must be completed or how their values must agree. A response could select one existing reference as sufficient at the top and a formal extension in the mapping row while satisfying each field's local cardinality.

Until an owner resolves that relationship, **refuse/leave unresolved** if both fields are populated inconsistently, if one is selected while the other is blank when both are treated as required, or if an answer relies on a generic reference without the named item and normative clause. The safe reading is that no whole-template decision can be accepted while this ambiguity remains. This review does not choose which field is authoritative or edit the template.

## Exact pass and refusal conditions

- **Existing-item branch:** passes only with exactly one named item, approved contract/version and exact normative clause binding the allowlist object; exact bytes/boundary/length/SHA; purpose and scope; algorithm membership rule/result; authorized publisher and approver with signature coverage; custody/resolver/readback; and current revocation/freshness semantics. Reviewer must resolve the exact artifacts and record limits.
- **Formal extension branch:** passes only as a decision that a versioned registry/reference change is required, with owner, reason and registry/schema review dependency. It does not approve the future extension or assign its version/ID.
- **Generic candidate refs:** neither `PQ02-EV-REGISTRY-REFS` nor `PQ02-EV-SIGNER-REFERENCE`, alone or together, passes without exact normative mapping to the complete semantics above.
- **Fail closed:** blank, multiple, conflicting or incomplete choices; missing bytes/scope/authority/signature/custody/freshness; or unresolved top-level-vs-mapping choice consistency remain `UNRESOLVED_BLOCKED` / `EvidenceUnavailable` as applicable. A check not performed remains `NotRun`. Use only refusal/status semantics already approved by the applicable contract; do not mint a code.

## Limits, status and next pool

Audit result: the new choice row and detailed evidence slots meet their local structural requirements, but the top-level and mapping choice fields are not explicitly reconciled. This remains a document-only gap; no choice, ID, schema field, value, approval, provenance, receipt or verdict was added or selected. Status is `Proposed` / `Blocked`; D1–D6 remain open.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of README, template v2, decision-row review and current handoffs. Only this review file was created. No tests, build, restore, runtime, live evidence check or production-source inspection. WinUI and its graph were not accessed.

**Blockers:** choice-field consistency unresolved; exact allowlist bytes/scope, publisher/approver authorization/signatures, custody/readback and revocation/freshness inputs absent; no verifier acceptance.

**Next pool:** PQ-02 register owner + Authority/schema decide whether the mapping row is the sole authoritative choice or define an exact consistency rule between both choice fields. Then independent verifier checks the completed branch against exact bytes and semantics. Keep all choices blank and D1–D6 `Proposed` / `Blocked` until then.
