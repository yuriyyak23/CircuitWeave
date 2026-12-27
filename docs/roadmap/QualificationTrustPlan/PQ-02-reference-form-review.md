# PQ-02 · reference-form completeness review

**Review ID:** PQ-02-reference-form-review-20261227-01
**Owner:** Deployment/Core document review; PQ-17/20 schema/verifier and governance owners resolve decision authority.
**Status:** Proposed / Blocked
**Conclusion:** The owner form provides fillable sections for every requested provenance item and keeps all choices blank. It does not yet make the v1-vs-extension decision fully typed or sufficiently governed: it lacks an explicit per-item field mapping to exact existing v1 fields/semantics, a mutual-exclusion rule for choices, and an owner signer/quorum and decision-signature contract. Do not treat any blank or partial form as evidence of v1 sufficiency or approval.

## Completeness audit

| Requirement | Current form coverage | Gap / exact clarification needed |
|---|---|---|
| Evidence item | Separate sections cover capture source/role, raw bytes/digest, time/revocation, nonce replay, Consume/ACK, custody/transfer and common tuple. | Good coverage of topics. Add a stable owner-side item label/category per response (not a PQ evidence ID) and specify whether one response may cover more than one item. Evidence IDs must remain blank until register-owner decision. |
| Owner/source role | Common record asks decision owner(s), independent verifier, exact source role, capture point and source; item sections expand these. | Distinguish the **decision authority** from the **evidence source/observer role**, and require each role's scope and independently resolvable authorization source. A source name alone is not approval. |
| Accepted v1 field or extension | Form asks for contract ID/version and describes a v1-versus-extension choice. | **Missing exact field mapping.** It does not require the owner to name the exact v1 evidence-row field(s) and normative receipt semantics relied upon for each item, or the exact new field/receipt object introduced by an extension. Add required mapping columns: provenance assertion → v1 field(s) → normative contract clause/bytes → verifier rule, or extension field/schema ID/version → signature coverage. “Existing contract sufficient” alone is not answerable. |
| Choice typing | Checkboxes offer existing v1, extension or unresolved in common and each section. | **Ambiguous if multiple boxes are checked.** Require exactly one selection, encoded as a single enumerated value: V1_REFERENCE_SUFFICIENT, VERSIONED_EXTENSION_REQUIRED, or UNRESOLVED_BLOCKED. A missing, conflicting or partially completed selection must resolve to UNRESOLVED_BLOCKED. |
| Exact bytes/digest/custody | Form requests raw object, byte boundary, length, digest domain, independently supplied reference, signature coverage, resolver, transfer, retention and readback. | Require each response to say whether values are policy requirements or actual supplied evidence. No actual evidence is present now. For any future response, record exact object bytes/reference and source, not a digest entered only by the producing party. |
| Verifier/refusal | Common and item sections ask verifier, checks, refusals and unavailable behavior. | Require an authorized verifier role/key reference and the independent registry/delegation reference used to authorize it. Require typed outcomes distinguishing Refused (bad/mismatched/replayed), EvidenceUnavailable (source absent/indeterminate), and Blocked (owner decision or dependency absent). |
| Effective version/compatibility | Common record and per-item blocks ask effective version/extension and old-reader behavior. | Require one effective date/revision and supported-reader set; state old v1 reader behavior for each extension (must refuse unknown version) and whether any existing v1 reader can resolve the referenced object without parsing unknown fields. Do not silently promote v1. |
| Signer/quorum / approval authority | H asks for owner names/roles and signed decision bytes; common record asks for decision owner(s), verifier identity and role. | **Missing signer/quorum contract.** The form never defines which roles must sign the schema/contract decision, whether concurrence is unanimous or threshold-based, how conflicts/abstentions are handled, signer key authorization/revocation, canonical decision bytes/signature coverage, or the final quorum result. Governance/schema owners must define this before the form can record a decision. A blank authority approval reference correctly remains blank. |
| Unresolved state | Form explicitly says all choices are unselected and has unresolved/Blocked options. | Add a rule that absent contract ID/version, v1-field mapping, required signer/quorum, exact source/capture fields or refusal makes the row UNRESOLVED_BLOCKED; there is no default to v1 sufficiency. H “per-item decisions complete” cannot be yes when any such field is blank. |

## Field-specific checks

- **Capture source/role:** answerable in outline, but needs distinct source-role versus decision-owner typing, source authorization resolution, capture event and exact v1 field/extension mapping.
- **Raw bytes/digest:** fields exist for byte boundary, length, digest, canonicalization, independent reference and readback. The form must make clear these are future evidence requirements until actual bytes arrive and that producer-supplied digest alone cannot establish identity/custody.
- **Time/revocation:** source, issuance and admission events, generation, checkedAt/max age/rollback and refusal are requested. Require explicit mapping to a referenced object or extension fields; verdict signer lifecycle fields cannot satisfy upstream grant/endpoint checks.
- **Replay transition:** operation, authority, nonce representation, state version, result and atomicity are requested. Require exact mapping to the same original session/attempt and explicit challenge≠nonce unless approved.
- **ACK/custody:** event fields distinguish Consume, ACK attempt/completion, receiver return, peer receipt and durable commit/readback. Require source role and independent observation for each claimed boundary; local ACK must not satisfy durable commit or peer receipt.

## Default-path and approval check

No form choice is currently selected, which is correct. The common and per-item checkboxes could nevertheless be read as nonexclusive, and the final H section offers “design approved by named owners” without a defined signer set/quorum or decision-signature format. A form filled with “existing contract sufficient” plus a contract name but no exact v1 field/semantic mapping could falsely imply coverage.

The fail-closed default must be explicit: any missing/ambiguous field or missing signer/quorum yields UNRESOLVED_BLOCKED. Neither v1 coverage nor extension approval is inferred from silence, a named contract, a populated evidence reference, or this review.

## Owner decisions required before form closure

1. **Schema/verifier:** define the exact per-item v1 field/receipt-semantic mapping, or exact extension fields/schema/signature coverage.
2. **Governance:** define required decision-signing roles, quorum/concurrence, signer authorization/revocation and canonical decision-signature format.
3. **PQ-02/registry:** define the contract/version lookup and unsupported-reader refusal.
4. **Evidence owners:** supply actual exact source bytes/capture and custody only after those rules are approved; do not fill evidence IDs in this review.
5. **Form owner:** amend the form in a separately authorized task to make choice mutually exclusive and require every item to remain blocked until its mapping and governance fields are complete. This review does not edit the form.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; other tracked/untracked work exists and was preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh handoff read. No WinUI project or graph inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-reference-contract-owner-form.md; PQ-02-reference-scope-decision-memo.md; PQ-02-referenced-evidence-decision-packet.md; PQ-02-referenced-evidence-review.md; PQ-17-20-scoped-verdict-schema.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [owner form](PQ-02-reference-contract-owner-form.md), [scope memo](PQ-02-reference-scope-decision-memo.md), [decision packet](PQ-02-referenced-evidence-decision-packet.md), [acceptance gap review](PQ-02-referenced-evidence-review.md), [PQ-17/20 schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short and Get-Content completed. No tests, restore, build, runtime, external evidence check or WinUI/graph operation was run.
- **Limits:** review-only; owner form not edited or filled. No evidence ID, contract ID, signer/quorum, approval, bytes, digest, receipt or verdict created.
- **Status/blocker:** Proposed / Blocked. Form is not decision-ready until exact v1-field/semantics mapping or extension shape, typed mutually exclusive choices and signer/quorum authority are defined.
- **Next pool:** schema/verifier owners define the referenced-evidence semantics and mapping fields; governance defines decision signer/quorum; then form owner can update the form and keep every unanswered item explicitly Blocked pending real evidence.
