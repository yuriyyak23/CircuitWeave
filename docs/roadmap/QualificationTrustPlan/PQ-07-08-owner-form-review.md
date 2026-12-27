# PQ-07/08 · owner input form completeness review

**ID:** `PQ-07-08-OWNER-FORM-REVIEW-20261227-01`  
**Owner:** independent reader review; D1–D6 owner inputs remain Host + Studio, Authority/Schema, Deployment, CA/endpoint, independent pin issuer and verifier/Publishing  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; blank form review only; no owner input or gate accepted.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [Owner input form](PQ-07-08-owner-input-form.md), [owner input sequence v2](PQ-07-08-owner-input-sequence.md), [sequence review](PQ-07-08-sequence-review.md), [pin decision status](PQ-07-08-pin-decision-status.md), [pin owner decisions](PQ-07-08-pin-owner-decisions.md), [PQ-02 external-input register](PQ-02-external-input-register.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs (F18/ST07 and F16).

The documents/handoffs have local uncommitted content; HEADs do not freeze those bytes. The base reader contract header is older than current handoff revisions (Core `fb14dc8…`, HB `add92ff…`, Studio `5f5e585…`); its ACK note cites Studio `76ffca4…`. F18/ST07 says the approved transport tuple and producer receipt are absent. F16 says Host owns the immutable ExpectedContext/receipt source and same-attempt authority, whose inputs are still needed.

## Completeness findings

| Finding | Evidence / consequence | Correction needed before accepting a completed form | State |
|---|---|---|---|
| **R1 · Stage 0 offers a readiness status outside the decision set** | Stage 0 reviewer checkbox includes `ReaderReady`, although stage 0 is only the common frozen-identity prerequisite and D1–D6 are expressly still Proposed. The adjacent caution reduces risk but leaves an ambiguous status choice in a fillable form. | Replace with delivery/review states limited to `Proposed`, `EvidenceUnavailable` and `NotRun`, or a non-readiness disposition such as `Accepted as stage-0 input` that cannot promote PQ-07/08. Preserve overall D1–D6 `Proposed` until their own evidence/review. | Concrete form gap |
| **R2 · Approved algorithm allowlist evidence is not captured** | Stage 0 records signer algorithm, key reference and chain/trust source. PQ-02 `PQ02-IN-SIGNER` also requires an **approved algorithm**, and the signer intake/registry decisions require an allowlist; recording an algorithm does not prove that it is approved. | Add the allowlist artifact/version and exact evidence reference, approving owner/signature, algorithm membership result, validity/revocation and refusal. Keep it with Authority/schema owner input and reviewer disposition. Missing/unapproved algorithm must refuse under existing `PQ02_SIGNATURE_INVALID` or the specific already-approved schema/policy refusal; do not invent a code. | Concrete evidence gap |
| **R3 · Pin-selection “artifact ID” could be mistaken for a new evidence ID** | Stage 1 calls for a binding “artifact ID/reference and version”, while the register already assigns `PQ02-EV-DER-PINS` and `PQ02-EV-INDEPENDENT-PINS` and the form says it creates no new evidence IDs. It is not clear whether this field means a versioned deployment artifact reference or a new evidence ID. | Label the field “versioned deployment binding artifact reference/version (not an evidence ID)” and require it to point only to existing PQ-02 evidence refs. Any additional evidence ID/schema change requires the PQ-02 register/schema owner decision first. | Concrete wording ambiguity |
| **R4 · D5 identifies both policy owners but not their approval evidence separately** | Stage 2 has CA and Deployment accountable owner fields and a policy artifact signature/source, plus a reviewer disposition. It does not show whether both owners approved their assigned decisions or how each approval is evidenced. The sequence requires CA + Deployment to decide generation, time, freshness and rotation policy. | Add explicit CA decision/signature/evidence reference and Deployment decision/signature/evidence reference (or a single jointly signed artifact with roles and covered clauses). Keep these approvals separate from the time-sensitive client/server revocation status rows. No policy approval is inferred from artifact delivery. | Concrete approval-link gap |

## D1–D6 field and dependency check

- **Stage 0 / common prerequisite:** answerable for authority package, registry and deployment identity. First external artifact is the exact canonical grant/package plus registry reference and the Deployment identity tuple, with byte length/SHA, signer/source, revision, endpoint/audience/scope and generation identifiers. Actual pin refs correctly remain absent until stage 1. R1/R2 need correction.
- **D4 / stage 1:** client and server expected pin records are separate and answerable for bytes/reference, length/SHA, source role, custody, independent delivery and correlation. Deployment pin binding follows stage 0 and pin delivery, so v2's dependency order is acyclic. Clarify the binding-artifact field per R3.
- **D5 / stage 2:** policy and current per-credential revocation status are distinct and typed. `checkedAt`, generation, freshness and correlation are present. R4 is needed to capture the joint policy approval evidence, not to merge policy with current status.
- **D1 / stage 3a:** Host owner, exact source revision/path/symbol, TLS direction, check timing, expected server-pin ref, freshness refs, source provenance, limits and reviewer disposition are answerable. Later live observation is correctly separate. No G3 Host source or live check was inspected in this review.
- **D2 / stage 3b:** Studio Integration fields parallel D1 for the connecting client leaf and explicitly exclude WinUI/graph. Static contract assertion remains distinct from source review and live observation. No Studio source was inspected in this review.
- **D3 / stage 4:** both owners, deployment/schema owner, mapping artifact revision/digest, pin/policy refs, session identity and original attempt tuple are answerable. The field correctly rejects attempt/challenge-only join. `PQ02-EV-LIVE-CONTEXT` and existing receipt references are named in adjacent sequence/status inputs; include the exact live-context evidence ref in the filled artifact, not a locally minted ID.
- **D6 / stages 5a and 5b:** design mapping and actual receipt acceptance are distinct and ordered. 5a requests exact schema fields and decision; 5b requests immutable receipt/observation bytes, signatures, source, full tuple and limits. Both have reviewer dispositions. Do not mark 5a as evidence of actual runtime receipt or 5b accepted until exact original-attempt bytes are supplied.

## Status, limits and first external artifact

The form captures accountable owner/role, exact paths/revisions, byte lengths/SHA, signatures or authenticated sources, custody, generation/revocation, limits and reviewer evidence in each relevant stage. It also captures reviewer identity and disposition. It does not itself provide or validate any such data. D1–D6 remain `Proposed`; actual external pin/custody and current status are `EvidenceUnavailable`; source checks, same-session join and receipt acceptance are `NotRun`.

**First external artifact:** the authority/schema owner supplies exact canonical grant/package bytes and registry reference (with signer/algorithm trust and validity); Deployment supplies the matching immutable deployment identity tuple. These are currently absent. The pin pair and its separately versioned selection binding follow; no value is inferred from the live handshake.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of the form, v2 sequence, sequence review, pin status/decisions, PQ-02 register, and targeted reads of current F18/ST07/F16 handoff entries. Only this review file was created. No tests, restore, build, runtime, live TLS or production-source inspection. WinUI and its graph were not accessed; local changes were preserved.

**Blockers:** first package/registry/deployment artifacts absent; no algorithm-allowlist approval evidence; no pin refs/custody or deployment binding; no D5 joint policy approval/current status; no Host/Studio source-boundary evidence; no same-session mapping or signed original-attempt receipt.

**Next pool:** sequence owner may correct R1–R4 in the owner form. Then Authority/schema + Deployment provide stage-0 artifacts; CA/endpoint + independent pin issuer provide stage-1 client/server references and custody; CA + Deployment provide policy approvals and CA supplies current status separately. Review each artifact independently before D1/D2 boundary acceptance, D3 binding and D6 mapping/receipt acceptance. Keep all gates `Proposed` / `Blocked` until the required evidence is supplied and reviewed.
