# PQ-07/08 · owner input form v2 review

**ID:** `PQ-07-08-OWNER-FORM-V2-REVIEW-20261227-01`  
**Owner:** independent reader review; D1–D6 owner inputs remain Host + Studio, Authority/Schema, Deployment, CA/endpoint, independent pin issuer and verifier/Publishing  
**Revision:** v1  
**Status:** `Proposed` / `Blocked`; review only; D1–D6 remain open.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- Authoritative [owner input form v2](PQ-07-08-owner-input-form.md), [owner input sequence v2](PQ-07-08-owner-input-sequence.md), [sequence review](PQ-07-08-sequence-review.md), [pin decision status](PQ-07-08-pin-decision-status.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs (F18/ST07 and F16).

The form, sequence and handoffs contain uncommitted content; the HEAD values identify source revisions and do not freeze those document bytes. The base reader contract header is stale relative to current handoff revisions (Core `fb14dc8…`, HB `add92ff…`, Studio `5f5e585…`); its ACK clarification cites Studio `76ffca4…`. F18/ST07 still lacks the approved transport tuple and producer receipt. F16 still requires actual Host-issued ExpectedContext/receipt-source inputs.

## R1–R4 confirmation

| Review correction | v2 form finding | Uniqueness/type/owner-signer/approval check | Result |
|---|---|---|---|
| **R1 · Stage-0 disposition cannot raise readiness** | Stage 0 now has “Artifact not supplied”, `EvidenceUnavailable`, `NotRun`, or “Submitted for reviewer decision”; text explicitly says it does not change PQ-07/08 readiness. No `ReaderReady` choice remains in this block. | One stage-specific intake disposition, with reviewer result/limits in a separate prompt. No deployment/schema or evidence ID is implied by choosing an intake state. | Confirmed |
| **R2 · Approved TLS/signature algorithm allowlist evidence** | Form requests allowlist artifact/version; byte length/SHA/signature or authenticated registry source; approving owner/role and approval evidence; membership result and applicable rule; validity/expiry/revocation lookup. | Prompts distinguish the observed signer algorithm from proof that it is on the approved allowlist; Authority/schema owner and allowlist approver are named. Values are blank. | Present; evidence unavailable |
| **R3 · Pin-selection reference is not an evidence ID** | Stage 1 now labels it “Versioned deployment pin-selection binding artifact reference and version (**not a new evidence ID**)”. | The field is uniquely described as a versioned deployment artifact. Existing pin evidence refs are in the same stage; no new evidence ID or pin is assigned. | Confirmed |
| **R4 · Separate CA and Deployment D5 approvals** | Stage 2 has distinct CA and Deployment clauses, approver name/role, approval date and signature/authenticated evidence-reference prompts; it allows a joint artifact only if both roles/covered clauses/evidence refs are listed. | Policy decision approvals are explicitly separate from the time-sensitive client/server revocation-status rows. | Confirmed |

## Dependency, blankness and status check

The form follows sequence v2: stage 0 identity/generation identifiers → stage 1 independent client/server refs and separate pin-selection binding → stage 2 policy plus current per-credential status → parallel Host D1 and Studio D2 source-boundary inputs → D3 same-session/original-attempt mapping → D6 mapping design (5a) → actual receipt/evidence acceptance (5b). No dependency cycle was found. D5 policy and current revocation status are separate; D6 schema/mapping design and actual immutable receipt acceptance are separate.

No approved algorithm, pin value, custody proof, source revision/path, generation, revocation result, signature, approval or receipt is filled in. Prompts ask owners to supply those items but do not claim they exist. Stage 0 does not offer a readiness promotion. The form preserves D1–D6 as `Proposed`; live/external inputs remain `EvidenceUnavailable`, and source/live/join checks remain `NotRun` as applicable.

## Remaining traceability gap

The allowlist prompts request an artifact and approval reference, but do not state which **existing** PQ-02 evidence reference is to carry that allowlist artifact, or record the PQ-02 register-owner decision that binds it. No allowlist evidence ID exists in the reviewed register. Before acceptance, the Authority/schema and PQ-02 register owners must identify an already registered evidence reference/package component or make a separately versioned register decision. Do not invent an evidence ID or silently map it to `PQ02-EV-SIGNER-REFERENCE`/`PQ02-EV-REGISTRY-REFS` without owner decision. Until then the form is complete as a blank prompt, but allowlist evidence traceability is unresolved and remains `EvidenceUnavailable`.

The rest of the form captures accountable owners, exact artifact path/version/revision, bytes/length/SHA, signatures or authenticated sources, custodian, validity/revocation, limits, reviewer identity/disposition and evidence reference. Source boundary notes and later live observations are distinguished. No production source or WinUI/graph was inspected for this review.

## First external artifact, limits and next pool

**First external artifact:** Authority/schema supplies exact canonical grant/package bytes and registry reference with signer/algorithm trust and validity; Deployment supplies the matching immutable deployment identity tuple. These inputs are absent. They precede independent client/server pin refs and custody. No pin can be derived from handshake evidence.

**Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of the authoritative form, sequence v2/review, pin status and targeted F18/ST07/F16 handoff reads. Only this review file was created. No tests, restore, build, runtime, live TLS or production-source inspection. WinUI and its graph were not accessed; local changes were preserved.

**Blockers:** first grant/registry/deployment artifacts absent; algorithm allowlist lacks an existing PQ-02 evidence mapping; no pin refs/custody or current revocation status; no Host/Studio source-boundary evidence; no same-session binding or signed receipt. D1–D6 remain `Proposed` / `Blocked`.

**Next pool:** Authority/schema + PQ-02 register owners resolve allowlist-to-existing-evidence traceability without minting an ID. Then obtain stage-0 grant/registry/deployment artifacts, stage-1 client/server refs/custody and pin-binding artifact, and separate stage-2 policy approvals/status. Review each before D1/D2, D3 and D6 can advance; keep all gates open pending owner evidence and independent disposition.
