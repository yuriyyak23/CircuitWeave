# PQ-07/08 · algorithm allowlist evidence-reference review

**ID:** `PQ-07-08-ALGORITHM-LINK-REVIEW-20261227-01`  
**Owner:** Host + Deployment + Core; PQ-02 register owner and Authority/schema owner must decide mapping; independent verifier reviews it  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; allowlist evidence-reference slot `UNRESOLVED`; D1–D6 remain open.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4` (matches expected).
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [QualificationTrustPlan queue](README.md), [PQ-02 external-input register](PQ-02-external-input-register.md), current [PQ-02 referenced-evidence contract owner form](PQ-02-reference-contract-owner-form.md), [PQ-02 reference-form review](PQ-02-reference-form-review.md), [PQ-02 reference-scope decision memo](PQ-02-reference-scope-decision-memo.md), [PQ-02 referenced-evidence decision packet](PQ-02-referenced-evidence-decision-packet.md), [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [PQ-07/08 owner form v3](PQ-07-08-owner-input-form.md), [sequence v2](PQ-07-08-owner-input-sequence.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.

The README was read first. Current working tree has parallel tracked changes and numerous untracked QualificationTrustPlan documents; none were reverted. The PQ-02 reference owner form is blank by design and leaves per-item v1-versus-extension decisions unresolved. Handoffs F18/ST07 and F16 still report missing approved transport tuple/producer receipt and actual Host-issued context/receipt inputs. Their text is context, not allowlist approval.

## Reader-first crosswalk

| Existing reference | What the register explicitly says it covers | Does that prove exact allowlist artifact, approval and custody? |
|---|---|---|
| `PQ02-EV-SIGNER-REFERENCE` (`PQ02-IN-SIGNER`, authority owner) | Signer role, opaque `keyRef`, approved algorithm and signature-chain reference; expiry/revocation applies to signer/key generation. | **Partial only.** It can identify the selected signer's algorithm and key/chain reference. The register does not say this reference resolves exact immutable allowlist bytes, allowlist version, approving decision/signature, custody/provenance or membership rule. A selected algorithm value is not by itself the allowlist artifact. |
| `PQ02-EV-REGISTRY-REFS` (`PQ02-IN-REGISTRY`, schema registry owner) | Registry records for `cw.qualification.role-pin/v1`, `cw-g3-provision/1`, and `circuitweave.g3-applied-pin-handoff/v1`; registry revision must remain valid and revoked entry refuses. | **Not established.** The listed records could be a place where algorithm support is published, but the reviewed register does not state that the registry evidence includes a normative TLS/signature algorithm allowlist, exact artifact bytes/version, approving authority, signature coverage or signer membership result. |
| PQ-17/20 v1 outer evidence references | `evidenceId`, `kind`, `digest`, `status`, attempt/subject/policy/scope bindings, `receiptId`, `receiptDigest`, `independentSource`, `limitsDigest`; referenced evidence must resolve to immutable bytes and signed receipt. | **Not a PQ-02 register mapping.** The outer row can name an evidence artifact only after an approved reference contract resolves its bytes/source/semantics. The blank PQ-02 owner form expressly requires owner decision for exact v1-field semantics or a versioned extension; it does not authorize an allowlist ID or a mapping here. |

Therefore there is no demonstrated, exact existing slot for the full allowlist artifact **and** its approval/custody. The two existing references are relevant candidate inputs with distinct partial roles, but assigning either (or both) as the complete evidence identity would overstate the current contract.

## Minimal unresolved owner decision

The PQ-02 register owner, Authority/schema owner and verifier must decide and record one of these outcomes in the existing PQ-02 referenced-evidence owner form:

1. **Existing slots sufficient:** explicitly map the exact approved allowlist artifact/version and signer-algorithm membership rule to existing `PQ02-EV-REGISTRY-REFS` and/or `PQ02-EV-SIGNER-REFERENCE`. The decision must identify which slot resolves the immutable allowlist bytes, byte boundary/length/digest, approval and signer authority, custody/provenance, revocation/freshness, and how the selected `alg` is checked against that allowlist. It must state whether both slots are required and give the normative contract/registry clause and verifier refusal behavior.
2. **Existing slots insufficient:** keep the allowlist slot unresolved and propose a separately versioned PQ-02 register/reference-contract change through its owner. The new ID, if any, is for the register owner to assign only after that decision; this review creates none.

Required decision dependencies: accountable PQ-02 register owner and Authority/schema decision signer/quorum authorization; exact allowlist bytes/reference/version and signature coverage; registry/key/source authorization; algorithm membership rule/result; expiry/revocation/freshness; independent resolver/custody; and fail-closed behavior on unknown, unapproved or stale algorithm. Until those inputs and the owner decision exist, the form slot remains `UNRESOLVED`, `EvidenceUnavailable`/`Blocked`; do not infer `PQ02_SIGNATURE_INVALID` as an implemented result or mark an algorithm approved.

## Form update and limits

[PQ-07-08-owner-input-form.md](PQ-07-08-owner-input-form.md) is v3. Its new stage-0 prompt explicitly leaves the allowlist evidence-reference slot **UNRESOLVED**, lists the two existing references only as candidates, and forbids a new ID. This is a document pointer, not a PQ-02 owner decision or evidence mapping. Pins and algorithm values remain blank; no approval/provenance/receipt/verdict was created.

**Commands/outcome:** read-only `git rev-parse HEAD`, `git status --short`, `rg --files`, scoped `rg`, and `Get-Content` of the queue, PQ-02 forms/register/memos/decision packet, owner form and handoffs. Only the assigned PQ-07/08 form was edited and this minimal review file was added under the stated fallback. No shared schema/register or handoff was changed. No tests, build, restore, runtime or live evidence checks. WinUI and its transitive graph were not inspected.

**Blockers:** no exact allowlist bytes/version, approving signer/quorum or custody proof; no approved mapping of that artifact to an existing PQ-02 reference; no current verifier decision proving v1 sufficiency; no signer algorithm membership or freshness observation.

**Next pool:** PQ-02 register owner + Authority/schema owner resolve the minimal decision above in their owner form, with independent verifier review. If the owner maps it to existing references, the PQ-07/08 form can record those exact refs without adding an ID. If no existing reference contract covers it, the register owner decides a versioned update and assigns any ID; until then the slot and D1–D6 remain `Proposed` / `Blocked`.
