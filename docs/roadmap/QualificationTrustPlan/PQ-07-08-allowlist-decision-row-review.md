# PQ-07/08 · allowlist decision-row review

**ID:** `PQ-07-08-ALLOWLIST-DECISION-ROW-REVIEW-20261227-01`  
**Owner:** PQ-02 register owner + Authority/schema; independent verifier reviews; Host + Deployment + Core prepared this review  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; choice row blank; no mapping or extension selected.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Current [QualificationTrustPlan queue](README.md), [algorithm allowlist owner decision template](PQ-07-08-algorithm-allowlist-owner-decision-template.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.

HEAD matches the revision basis in the allowlist template. The target template and related PQ-07/08 docs are untracked local work; all were preserved. F18/ST07 and F16 handoffs remain contextual evidence of missing approved transport tuple, producer receipt and actual Host-issued context/receipt inputs, not authority for this choice. No WinUI or graph was accessed.

## Decision row review

| Check | Exact row evidence | Result |
|---|---|---|
| Exactly one choice, including unresolved | The row says “Enter exactly one choice”; its three checkboxes are all blank: `EXISTING_NAMED_ITEM_COVERS_ALLOWLIST`, `FORMAL_VERSIONED_REGISTRY_EXTENSION_REQUIRED`, `UNRESOLVED_BLOCKED`. Blank, conflict or partial input is defined as unresolved. | Pass as a blank form; no choice is made. |
| One existing named item, not generic coverage | Existing-item branch asks for the exact one of eight item numbers/title and the normative contract/version/clause binding the allowlist assertion. The form separately says generic availability of bytes/digest, source role, custody, trusted time/revocation or signer/quorum elsewhere is not normative coverage by itself. | Pass as a decision prompt. It does not claim that an existing item or clause currently covers allowlists. |
| Exact bytes and scope before v1 sufficiency | Row requires the clause to bind exact bytes/scope and related fields. The later artifact section asks exact bytes/ref, byte boundary, length/SHA, canonical version, protocol/use, algorithm parameters, package/schema/registry version and endpoint/audience/policy/generation scope. | Pass as blank prompts. If any bytes, byte boundary, scope/purpose or membership rule is omitted, existing-reference sufficiency must be refused/unresolved. |
| Publisher/approver authority and approval | Row names publisher/approver coverage. Later sections distinguish publisher from decision approver and request role authority, key refs, signature/authentication bytes, signature coverage, quorum and key status. | Pass as blank prompts. A selected grant signer's `keyRef` or a generic approver name alone cannot satisfy this condition. |
| Custody and revocation/freshness | Row explicitly lists custody and revocation fields; later sections request delivery, custodian, independent resolver/readback and status source, generation, trusted time, `checkedAt`, maximum age and recheck. | Pass as blank prompts. Missing independent resolution/custody or bounded freshness keeps the choice unresolved. |
| Formal extension alternative | Choice names a formal versioned registry extension. Its branch asks for change description, owner and registry/review dependency while leaving version/ID unassigned. | Pass only as a decision that an extension is required; it does not approve or instantiate that extension, schema fields, version or ID. Those remain a later owner-controlled decision. |
| Generic refs cannot close | Existing `PQ02-EV-REGISTRY-REFS` and `PQ02-EV-SIGNER-REFERENCE` appear as candidates in the later mapping table, whose cells remain blank. The row requires exact bytes/scope/authority/custody/revocation coverage and normative mapping. | Pass. Neither candidate reference alone, nor both named without normative semantics, is accepted. |

## Exact pass and refusal conditions

**Existing-item decision passes only if** an authorized PQ-02 register owner and Authority/schema decision identify exactly one named item; cite an approved contract/version and exact normative clause; and independently resolve the allowlist's exact immutable bytes, byte boundary/length/SHA, scope/purpose, allowed algorithm parameters and membership rule, publisher/approver authorization and signature coverage, custody/readback, and revocation/freshness semantics to that same object. Independent verifier disposition must cite exact artifacts, revisions and limits. A generic field name or candidate reference is insufficient.

**Extension-required decision passes only as a design decision** when the authorized owners state why no existing named item/contract covers the allowlist and identify the formal versioned registry/reference change owner and review dependency. It does not mean the extension is approved, a schema change exists, or an evidence ID/version has been assigned.

**Refuse or retain `UNRESOLVED_BLOCKED`** when no/ multiple choices are selected; an existing-item choice lacks exactly one item number/title or normative clause; any exact allowlist bytes, scope/purpose, signer/approver authority or signature coverage, custody/readback, or revocation/freshness term is absent or ambiguous; membership is not checked against those bytes; or either candidate PQ-02 reference is treated as self-proving. Use only a refusal/status already defined and approved by the relevant PQ-02 contract; this review creates none. Missing proof is `EvidenceUnavailable`/`Blocked`, and a check not performed remains `NotRun`.

## Status, limits and next pool

The row is structurally adequate as a blank choice prompt and explicitly blocks generic-ref substitution. Its pass conditions depend on actual owner inputs and an approved normative mapping, none of which is present. No choice, algorithm, bytes, approval, provenance, evidence ID, schema change, receipt or verdict was added or selected. D1–D6 remain `Proposed` / `Blocked`.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of README, the decision template and current handoffs. Only this review file was created. No tests, build, restore, runtime, live evidence check or production-source inspection. WinUI and its graph were not accessed.

**Blockers:** no named item decision/normative clause; exact allowlist bytes and scope absent; publisher/approver authority/signatures, custody/readback and revocation/freshness evidence absent; no verifier acceptance. The extension branch is not selected or approved.

**Next pool:** PQ-02 register owner + Authority/schema complete the blank decision row using exact authorized source evidence; independent verifier checks the conditions above. Until then retain all choices blank and leave the allowlist reference unresolved.
