# PQ-07/08 · allowlist owner-template crosswalk

**ID:** `PQ-07-08-ALLOWLIST-TEMPLATE-CROSSWALK-20261227-01`  
**Owner:** PQ-02 register owner + Authority/schema; independent verifier reviews; Host + Deployment + Core prepared this crosswalk  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; allowlist-to-PQ-02 item/slot mapping blank and unresolved; D1–D6 remain open.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [QualificationTrustPlan queue](README.md), [PQ-07/08 algorithm allowlist owner decision template](PQ-07-08-algorithm-allowlist-owner-decision-template.md), [PQ-07/08 owner form v3](PQ-07-08-owner-input-form.md), [PQ-02 v1 mapping response template](PQ-02-v1-mapping-response-template.md), [PQ-02 referenced-evidence contract owner form](PQ-02-reference-contract-owner-form.md), [PQ-02 external-input register](PQ-02-external-input-register.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs (F18/ST07 and F16).

The README was read first. Current Core/HB/Studio revisions match the expected handoff values above. The target files and handoffs contain uncommitted content; source HEAD does not freeze these document bytes. F18/ST07 and F16 remain context only: approved transport tuple, producer receipt and actual Host-issued context/receipt inputs are absent. No WinUI or graph was inspected.

## Exact field/path crosswalk

`PQ-02-v1-mapping-response-template.md` provides reusable answer fields, but its eight item records do not name “algorithm allowlist” as a provenance item. The left column names the exact allowlist-template path; the middle column points to the closest PQ-02 response path and states its coverage limit.

| Allowlist template path / field | Closest PQ-02 response path / reusable fields | What can be answered there | What remains a separate owner decision / blank |
|---|---|---|---|
| [Decision identity and choice](PQ-07-08-algorithm-allowlist-owner-decision-template.md#decision-identity-and-choice): item label, decision owners, scope, choice, contract ID/version | [Common owner decision record](PQ-02-v1-mapping-response-template.md#response-rules) and [eight item response records](PQ-02-v1-mapping-response-template.md#eight-item-response-records): one choice token per existing item; [global owner and signer/quorum response](PQ-02-v1-mapping-response-template.md#global-owner-and-signerquorum-response) | Can record one typed `V1_REFERENCE_SUFFICIENT`, `VERSIONED_EXTENSION_REQUIRED`, or `UNRESOLVED_BLOCKED` decision for an **existing named item**, its owner and exact contract version. | No row names allowlist artifact/policy as an item. Blank owner decision must first identify whether this is an existing item or requires a separately versioned response/register mapping. Do not select any token here. |
| [Exact allowlist artifact, bytes and scope](PQ-07-08-algorithm-allowlist-owner-decision-template.md#exact-allowlist-artifact-bytes-and-scope): exact bytes, boundary, length/SHA, canonical version, purpose, algorithms/parameters and applicability | [2. Raw observation bytes and digest](PQ-02-v1-mapping-response-template.md#2-raw-observation-bytes-and-digest): object schema, byte boundary, length/digest rule and canonicalization; [common decision record](PQ-02-v1-mapping-response-template.md#common-owner-decision-record): exact signed bytes and contract version | Can describe byte-level verification and proposed field mapping if owners assign the allowlist artifact to a specific provenance item and normative contract clause. | PQ-02 item 2 is about raw observation bytes, not explicitly a policy allowlist. No response item defines allowlist TLS/signature purpose, accepted algorithm parameters, schema/protocol/endpoint scope or membership semantics. These applicability semantics and their item mapping require explicit owner decision. Fields remain blank. |
| [Publisher, approver, signature and authority](PQ-07-08-algorithm-allowlist-owner-decision-template.md#publisher-approver-signature-and-authority): separate publisher/approver identities, authorization, key refs, signature coverage and quorum | [1. Capture source and role](PQ-02-v1-mapping-response-template.md#1-capture-source-and-role): issuer/source role, key authorization, signature coverage; [global owner and signer/quorum response](PQ-02-v1-mapping-response-template.md#global-owner-and-signerquorum-response): required roles, quorum and decision signature | Can record publisher/source role and the governance decision signer/quorum once an allowlist item and roles are authorized. | Existing PQ-02 form does not already establish that a specific allowlist publisher/approver is authorized, nor that the signature covers exact allowlist bytes, scope and decision. Do not equate selected grant signer `keyRef` with allowlist approver authority. |
| [Custody, resolver and readback](PQ-07-08-algorithm-allowlist-owner-decision-template.md#custody-resolver-and-readback): source owner, delivery, transfer, exact-byte checks, independent resolver, retention/readback | [8. Custody and transfer](PQ-02-v1-mapping-response-template.md#8-custody-and-transfer): sender/recipient roles, transfer event, digest at hops, transformations, retention/readback; [common owner decision record](PQ-02-v1-mapping-response-template.md#common-owner-decision-record): custody/resolver rule | Can specify custody mechanics and exact-byte readback if the allowlist object is explicitly covered by the chosen contract/item. | Existing response form does not bind this chain to an algorithm allowlist object by default. Allowlist-specific source, custodian, protected reference, independent resolver and readback evidence remain blank until that binding is decided. |
| [Revocation, expiry and freshness](PQ-07-08-algorithm-allowlist-owner-decision-template.md#revocation-expiry-and-freshness): list/key generation, trusted time, status source, `checkedAt`, maximum age, recheck and expiry | [5. Trusted time and revocation](PQ-02-v1-mapping-response-template.md#5-trusted-time-and-revocation): trusted clock, CA/authority response, generation, checkedAt/max-age, event binding and stale/unavailable refusal; [global owner and signer/quorum response](PQ-02-v1-mapping-response-template.md#global-owner-and-signerquorum-response): signer revocation/check event | Can specify those checks if owners identify the exact allowlist and approval keys/generations as covered by the trusted-time/revocation item. | The existing row covers upstream grant/endpoint events and does not explicitly mention an allowlist artifact or its approver/list generation. Owner must state whether it covers this object and define recheck event; current status/threshold remains blank. |
| [Existing PQ-02 reference mapping decision](PQ-07-08-algorithm-allowlist-owner-decision-template.md#existing-pq-02-reference-mapping-decision): compare `PQ02-EV-REGISTRY-REFS` and `PQ02-EV-SIGNER-REFERENCE` | [PQ-02 typed per-item mapping records](PQ-02-v1-mapping-response-template.md#typed-per-item-mapping-decision-records): exact v1 fields/semantics vs extension; [common owner decision record](PQ-02-v1-mapping-response-template.md#common-owner-decision-record) | Can record exact mapping, contract clause, resolver, signer/quorum and refusal **after** a decision owner names an applicable item and exact contract. | There is no existing allowlist row or exact clause in these templates that conclusively maps either candidate reference to full allowlist bytes + approval + custody. Existing candidates are not accepted by appearance. This mapping choice and any register change stay blank. |
| [Reviewer disposition and signatures](PQ-07-08-algorithm-allowlist-owner-decision-template.md#reviewer-disposition-and-signatures) and [fail-closed disposition](PQ-07-08-algorithm-allowlist-owner-decision-template.md#fail-closed-disposition) | [Common owner decision record](PQ-02-v1-mapping-response-template.md#common-owner-decision-record), [global owner and signer/quorum response](PQ-02-v1-mapping-response-template.md#global-owner-and-signerquorum-response), and per-item verifier/refusal fields | Can record authorized reviewer identity, checks, outcome, effective version and known refusal after owner mapping exists. | No reviewer can accept bytes or scope that are absent. Exact allowlist evidence and a supported evidence-reference mapping must precede acceptance; blank choice remains `UNRESOLVED_BLOCKED`. |

## Minimum separate owner decision

Before populating the allowlist fields as evidence, PQ-02 register owner + Authority/schema owner, with independent verifier review, must complete the PQ-02 response form for a specifically identified item or decide that a separately versioned item/register mapping is required. The decision must explicitly cover:

- whether an existing item can normatively represent an algorithm allowlist and which exact template path/contract clause does so;
- whether `PQ02-EV-REGISTRY-REFS`, `PQ02-EV-SIGNER-REFERENCE`, both, or neither resolve the exact allowlist bytes, scope/purpose and selected-algorithm membership rule;
- how publisher and approver authority, signature coverage, custody/readback and revocation/freshness are bound to that same allowlist object;
- which existing approved refusal/status applies to missing, unauthorized, stale or mismatched data; and
- if no existing mapping covers these semantics, which separately versioned PQ-02 register/reference-contract decision is needed. Leave any new ID unassigned for the register owner.

All corresponding choice fields in both templates remain blank. The PQ-02 v1 form can host the decision-authority/quorum, source-role, raw-byte, custody and trusted-time answers, but those reusable field paths do not themselves create an allowlist item or prove that their existing v1 contracts cover one.

## Blank and refusal cases

- Blank/conflicting/unsupported PQ-02 choice: `UNRESOLVED_BLOCKED`; no default v1 sufficiency.
- Candidate reference only, with no exact object/contract and item mapping: keep allowlist slot `UNRESOLVED`; `EvidenceUnavailable` / `Blocked`.
- Exact bytes or byte boundary/length/SHA unavailable or mismatched: do not accept; retain unresolved/blocked under the applicable owner-approved refusal.
- Purpose/scope or membership rule omitted: the algorithm cannot be accepted for this use; unresolved/blocked.
- Publisher/approver role authorization, signature coverage or custody/readback not independently resolved: unresolved/blocked.
- Revocation/status source, generation, trusted-time rule, `checkedAt`, max-age or recheck missing/stale/indeterminate: `EvidenceUnavailable` / `Blocked` under the applicable approved refusal.
- Versioned extension needed but not owner-approved/registered: unresolved/blocked; do not assign an ID here.

No new refusal code is introduced. Draft PQ02 refusal names remain planning labels unless an approved contract establishes their behavior. A missing allowlist is not a verified failed check and cannot be turned into `Rejected`.

## Status, limits and next pool

**Status:** document-only crosswalk, `Proposed` / `Blocked`. No response choice, owner mapping, artifact, approval or verifier outcome was filled. No evidence ID or schema field was added. Pins/algorithms remain blank; D1–D6 remain open. No build/test/restore/runtime or live evidence command was run; WinUI/graph were not accessed.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of README, both templates, PQ-02 owner form/register and current handoffs, plus scoped `rg` for exact field paths. Only this crosswalk file was created.

**Blockers:** the PQ-02 response template has no named allowlist item; exact v1 coverage and candidate-reference mapping are unresolved; exact approved allowlist bytes, scope/purpose, authorized publisher/approver, custody/readback and revocation/freshness inputs are absent.

**Next pool:** PQ-02 register owner + Authority/schema owner choose an existing named provenance item or request a separately versioned register mapping, with independent verifier concurrence. Only then populate exact field paths and artifact references; until then leave all choices blank and preserve `UNRESOLVED_BLOCKED`.
