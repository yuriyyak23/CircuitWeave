# PQ-02 · transport field gap review

**ID:** PQ-02-transport-field-gap-20261227-01
**Owner:** Deployment/Core document review; mapping decisions belong to PQ-02 schema/authority, Host/launcher and Studio reader owners.
**Status:** Proposed / Blocked
**Scope:** Reader-first document mapping of role/pin envelope fields to the documented CW-G3-SESSION/1 and Consume/ACK contract. No schema or register changes.

## Finding

The documents do not define a complete field-level binding from cw.qualification.role-pin/v1 to CW-G3-SESSION/1. The session wire list explicitly includes challenge, invocation, attempt, manifest/runtime-lock/supervisor/producer digests and nested request pins. It does not list audience, nonce, expiresAt, or correlation. ExpectedContext is independently caller-supplied and compared by the Studio reader, but the documents do not specify which omitted role/pin fields it carries, their source/expiry, or a deterministic binding rule from the role/pin envelope to the wire session.

No safe derivation of the omitted values is documented. Equality of some other field, a TLS session, or a matching challenge does not create audience/nonce/expiry/correlation authority. manifestSha256 can only stand in for a deployment revision if an approved mapping explicitly states that identity and binds it; the current documents do not make that equivalence. Durable ACK outcome is not represented in either the listed session fields or the existing PQ-02 register as a distinct immutable evidence object.

## Field mapping

| PQ-02 field or outcome | CW-G3-SESSION/1 mapping in current documents | Classification | Owner decision and fail-closed behavior |
|---|---|---|---|
| audience | Not a listed session field. The reader contract says receiver compares wire input with caller-supplied ExpectedContext, but does not state that audience is a member or how it binds to session/endpoint. | Absent on wire; no documented derivation. Out-of-band binding may be possible but is not specified. | PQ-02 schema/authority + Host/launcher + Studio decide whether audience is explicitly added in a versioned transport contract or carried in independently supplied ExpectedContext; define exact equality and endpoint scope. Until then refuse audience-sensitive admission as PQ02_SCOPE_MISMATCH / PQ02_EVIDENCE_INCOMPLETE. |
| nonce | Not a listed session field. No nonce reference, one-shot state lookup, or binding from grant nonce to session is documented in CW-G3-SESSION/1. | Absent; cannot derive from challenge. Fresh challenge is not defined as the PQ-02 nonce. | Issuer/Host + Studio define explicit nonce transport or independent context reference, atomic consume/replay check, and retention. Missing or reused value refuses (PQ02_NONCE_REPLAY / PQ02_EVIDENCE_INCOMPLETE). Do not copy secret nonce material into evidence without an approved representation. |
| issuedAt / expiresAt | Not listed in the session wire field set. Contract describes session expiry/refusal and a transport timeout ≤30 seconds, but does not bind that timeout to role/pin expiry. | Absent as role/pin values; timeout is not a derivation. | Authority/clock + Host + Studio define the signed expiry source, trusted-time check, context/session lifetime relation and revocation behavior. Until bound, stale/unknown expiry refuses (PQ02_EXPIRED / PQ02_REVOCATION_UNKNOWN, with unavailable state blocked). Never infer grant validity from TLS timeout. |
| challenge | Explicitly present in CW-G3-SESSION/1 and must match the applied frame together with invocation/attempt. | Direct wire field and frame echo. | Host/issuer + Studio define provenance, freshness, audience binding and whether challenge is cryptographically bound to the exact PQ-02 grant. Wire equality alone checks consistency, not issuer authority or freshness. Missing/mismatch refuses (PQ02_CONTEXT_OR_FRAME_INVALID / PQ02_CORRELATION_MISMATCH). |
| invocation, attempt | Explicit wire fields; canonical non-empty GUIDs; applied frame must match. ExpectedContext supplies comparison context. | Direct wire fields; equality rule documented. | Host creates original context; Studio compares. Require exact original attempt values, no substitution or retry after unknown consume outcome. Missing/mismatch refuses (PQ02_CONTEXT_OR_FRAME_INVALID / PQ02_CORRELATION_MISMATCH). |
| correlation | Not in the listed wire fields. PQ-02 requires it across grant, Host ExpectedContext, producer receipt, verifier receipt and Studio admission. | Absent on wire; not derived by invocation/attempt. | PQ-02 schema/authority + Host + Studio decide explicit versioned field vs independently supplied ExpectedContext binding and define which value each later receipt must carry. Until exact equality is established, refuse (PQ02_CORRELATION_MISMATCH). |
| Policy / audience / deploymentRevision | Wire lists manifest and runtime/supervisor/producer digests, but not a policy ID/version, audience, or explicit deploymentRevision. | Digest-to-revision mapping absent. A manifest digest is not automatically a revision identifier. | Deployment/schema owner supplies an approved mapping and exact revision/source reference, if intended; Host/Studio bind it to ExpectedContext and later receipt. Missing/mismatched mapping refuses (PQ02_SCOPE_MISMATCH / PQ02_EVIDENCE_INCOMPLETE). |
| Expected pins and request context | Wire includes a bounded requestPins set and outer producer image/source digests; crosswalk says Studio compares received frame/context to caller-supplied ExpectedContext. | Partial direct field mapping plus independent expected values. Wire values can be compared to expected values but do not establish independent pin custody. | Deployment/pin issuer provides independently sourced expected values; Studio checks exact length/digest/order and equality. Missing independent source remains EvidenceUnavailable (PQ02_PIN_CUSTODY_UNAVAILABLE / PQ02_PIN_MISMATCH). |
| Consume result / ACK | ACK is a one-byte local write after Consume and publication-reader validation. Static order permits later trailing-byte, shutdown, cancellation or I/O failure; normal receiver return is later. Neither the session field list nor register defines separate durable outcome bytes/reference. | Not a session field; durable outcome gap. ACK write completion is not peer receipt, receiver return, durable storage, publication or verdict. | Studio defines observable local events; Host defines delivery/reconciliation; a governance-named store owner defines immutable commit/readback; PQ-02 register owner assigns an evidence reference only after decision. Until exact durable evidence exists, keep original attempt and report PQ02_EVIDENCE_INCOMPLETE / EvidenceUnavailable; do not retry Consume or claim durable ACK. |

## Directly supported vs unresolved

Directly supported by the document contract:

- challenge, invocation, and attempt appear in the session context; the applied frame must match them.
- Invocation and attempt use canonical non-empty GUIDs.
- Studio compares received context/frame against caller-supplied ExpectedContext.
- Consume is one-shot. ACK follows Consume and publication-reader validation, but post-ACK failure can still occur before receiver return.
- PQ-02 v1 requires audience, policy, invocation, attempt, correlation, issuedAt, expiresAt, nonce and ordered expected pins. Its canonical envelope rejects unknown/duplicate fields, and schema additions require a new version or approved extension.

Not safely derivable from those facts:

- audience, nonce, expiresAt, correlation, or explicit deploymentRevision from challenge, invocation, attempt, manifest digest, TLS timeout, or ACK;
- trusted challenge issuer/freshness or binding of challenge to the signed role/pin envelope;
- durable persistence, peer receipt, successful receiver return, or publication from local ACK write/flush;
- independent expected-pin custody from HMAC, context equality, or same bytes.

PQ-02 base v1 must not be silently expanded. Owners may choose explicit transport fields, a separately supplied ExpectedContext mapping, a versioned extension, or a separate immutable receipt where applicable. Each choice needs a frozen identity/equality rule and compatibility/refusal behavior before reader readiness. The prior [Consume/ACK schema proposal](PQ-02-consume-ack-schema-proposal.md) compares receipt vs versioned-extension options; this report does not select either.

## Owner decisions and prerequisite order

1. **PQ-02 schema/authority + registry:** specify canonical source and field ownership for audience, nonce, expiry, correlation and deployment revision; decide which fields are wire-carried versus out-of-band. Freeze a versioned mapping and refusal table.
2. **Host/launcher + Studio:** map each independently supplied ExpectedContext value to exact signed grant/deployment source and session field or reference. Specify equality, lifetime, replay, unknown-result and recovery semantics; identify fields the receiver cannot observe.
3. **Deployment + independent pin issuer:** bind expected-pin records and source-role custody to the same deployment revision/audience/correlation. A transport match does not close custody.
4. **Studio + Host + named evidence-store owner:** specify Consume/ACK event vocabulary and immutable durable commit/readback boundary. Distinguish consume accepted, ACK write attempted/completed, receiver returned, and peer receipt if observable.
5. **PQ-02 register + PQ-17/20 verifier owners:** only after decisions, register exact external input/evidence identity and define how it is checked in the original same-attempt receipt. Do not equate ACK with a verifier receipt or verdict.

Any missing field, ambiguous derivation, unsupported version, mismatch, stale/unknown expiry, replay, or unknown durable outcome remains refused/blocked. No local value may be guessed to complete the tuple.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; working tree contains other tracked modifications and many untracked review documents, preserved. The current crosswalk and Consume/ACK proposal are untracked at this HEAD.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062. Fresh Studio handoff was read. No WinUI project or transitive graph was inspected.
- **Exact inputs:** QualificationTrustPlan/README.md; PQ-02-consume-ack-schema-proposal.md; PQ-02-role-pin-schema.md; PQ-02-external-input-register.md; PQ-07-08-context-crosswalk.md; PQ-07-08-reader-contract.md; current RepairPlan/handoff-core-hb.md and RepairPlan/handoff-studio.md.
- **Evidence links:** [PQ-02 schema](PQ-02-role-pin-schema.md), [PQ-07/08 context crosswalk](PQ-07-08-context-crosswalk.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), [Consume/ACK proposal](PQ-02-consume-ack-schema-proposal.md), [PQ-02 external register](PQ-02-external-input-register.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short, Get-Content, and scoped rg completed. No tests, restore, build, runtime qualification, or WinUI/graph operation was run.
- **Limits:** document-only mapping; no source inspection, live session, expected context, signed package, credentials, pins, durable ACK bytes, evidence ID, approval, digest, or verdict created or claimed.
- **Status/blocker:** Proposed / Blocked. Blocked by absent owner-approved mapping for audience/nonce/expiry/correlation/deployment revision; external exact grant/context/pin bytes and trusted freshness/revocation; and the durable Consume/ACK evidence owner, boundary, and register decision.
- **Next pool:** schema/authority and registry owners freeze the field mapping and compatibility/refusal rules; Host + Studio bind ExpectedContext to the exact grant/session; Deployment/pin issuer supply independent same-revision pin custody; then Studio/Host/store owner define and register the durable outcome before PQ-17/20 receipt mapping.
