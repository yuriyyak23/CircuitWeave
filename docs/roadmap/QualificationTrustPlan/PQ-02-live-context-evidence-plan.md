# PQ-02 · live ExpectedContext evidence plan

**ID:** PQ-02-live-context-evidence-plan-20261227-01
**Owner:** Deployment/Core evidence-plan review; external evidence owners are authority/issuer, Host/launcher, Studio reader, and CA/trust service.
**Status:** Proposed / Blocked
**Scope:** Specify what an independent evidence bundle must establish for the signed PQ-02 grant tuple to be the actual Host ExpectedContext and Studio admission tuple. This is a plan only.

## Evidence objective

PQ-02 role/pin schema v1 documents a canonical signed payload with issuer, verifier, audience, policy, invocation, attempt, correlation, issuedAt, expiresAt, nonce, scope, and ordered expectedPins. That schema is a proposed shape; it is not evidence that a grant exists, has a valid signature/authority, or was supplied to Host or Studio.

PQ-07/08 documents a caller-supplied ExpectedContext compared by Studio against one CW-G3-SESSION/1 context and the applied frame. The listed session context contains challenge, invocation, attempt, manifest/runtime-lock/supervisor/producer digests and nested requestPins. It does not list audience, nonce, expiresAt, or correlation. The missing fields therefore need an explicit, independently evidenced mapping into ExpectedContext or a versioned transport contract. Matching invocation/attempt/challenge or TLS state cannot fill that gap.

A future independent evidence set must establish, using exact retained bytes and a trusted source chain, that:
1. the authority-signed grant bytes and role/scope are authentic and current;
2. Host obtained that exact grant and constructed ExpectedContext from its authorized values under a documented field mapping;
3. Studio admission received that ExpectedContext and compared the exact live session/frame against the same tuple;
4. nonce/replay, expiry, trusted-time and revocation checks were performed for the same deployment revision and attempt at the relevant admission boundary; and
5. all objects join to one original invocation/attempt/correlation without replacement or retry.

No such bytes, source records, or live evidence were supplied in this task.

## Required evidence components

| Component | Independent evidence must establish | Minimum identity/join fields to decide and bind | Owner / refusal if absent or inconsistent |
|---|---|---|---|
| Frozen grant and schema authority | Exact canonical role-pin payload bytes, schema registry/version, signature input and signature, authorized issuer role/key reference, verifier/audience/scope and approved policy. Signature validity alone is not signer-role authorization. | schema ID/version; package/decision reference; issuer role and key reference; audience; policy ID/version; scope; exact byte length/digest reference supplied by the approved source | Authority/schema owner and registry. Unknown schema, missing bytes, invalid signature/role, or unapproved key → schema/signature refusal and EvidenceUnavailable/Blocked. No locally reconstructed grant. |
| Host acquisition and ExpectedContext construction | Host consumed the exact frozen grant reference from the approved channel, checked it under the owner-approved rules, and populated its immutable ExpectedContext using the approved field mapping. Record must distinguish source grant values from any Host-generated values. | grant byte reference; deploymentRevision; audience; policy/version; invocation; attempt; correlation; nonce reference; issuedAt/expiresAt; scope; ordered expected pin identities; mapping/version; Host instance/lease/session reference | Authority + Deployment/Host. Missing source-to-context mapping, different grant bytes, or unexplained transformation → PQ02_SCOPE_MISMATCH / PQ02_CORRELATION_MISMATCH; do not infer from matching pins. |
| Live session and applied frame | The exact CW-G3-SESSION/1 context and CW-G3-PINS/1 frame were received on the declared session, and all listed wire values and pins matched the Host ExpectedContext. HMAC demonstrates frame integrity under the session key; independent pin custody remains separately proved. | transport/session reference; challenge; invocation; attempt; manifest/runtime-lock/supervisor/producer pins; nested requestPins; exact frame/context byte references; expected-context reference; reader version | Host + Studio. Missing or malformed context/frame, wrong attempt, bad frame authentication or pin mismatch → refusal (PQ02_CONTEXT_OR_FRAME_INVALID, PQ02_CORRELATION_MISMATCH, PQ02_PIN_MISMATCH). No live session is claimed here. |
| Missing-field binding | Audience, nonce, expiresAt and correlation in the grant are the exact values used by Host and checked by Studio, despite not being explicit in the listed session wire fields. Evidence identifies whether each value is carried in a versioned wire field or in an independently supplied ExpectedContext reference. | explicit per-field mapping ID/version; source grant field; Host context field/reference; Studio expected value/reference; equality result; source and bytes for each hop. For nonce, use only the owner-approved value/reference representation. | PQ-02 schema/authority + Host + Studio. An absent mapping or unobservable field → PQ02_EVIDENCE_INCOMPLETE; mismatched value → PQ02_SCOPE_MISMATCH / PQ02_CORRELATION_MISMATCH. No deriving nonce from challenge or audience from endpoint. |
| Trusted time, expiry and revocation | A named trusted-time source and authenticated revocation/generation result were valid at grant acceptance and at Studio admission as required by approved policy. Record freshness window and clock/rollback handling are external policy values. A transport timeout is not grant expiry. | grant issuedAt/expiresAt; trusted time observation and source; checkedAt; revocation source/reference and generation; policy freshness bound; deploymentRevision; admission event/order; key/certificate generation; outcome | CA/authority trust owner + Host/Studio. Missing, stale, future, rolled-back, revoked or indeterminate state → refuse or EvidenceUnavailable; never treat unavailable as not revoked. No clock or revocation proof was obtained. |
| Single-attempt join and custody | Evidence is bound end-to-end to the original attempt and exact independently delivered expected pins, and source custody is independent of producer assertions. Preserve bytes and provenance for each link. | decision/package reference; deploymentRevision; audience; invocation; attempt; correlation; challenge; nonce reference; ordered pin sourceRole/length/digest/correlation; grant/context/frame/reader evidence references | Named independent pin issuer/verifier plus Host and Studio. Missing/mismatched tuple, duplicate/replayed attempt, producer-only pin source, or broken provenance → PQ02_CORRELATION_MISMATCH, PQ02_PIN_CUSTODY_UNAVAILABLE, or PQ02_ONE_CONSUME_VIOLATION. |
| Studio admission result | Studio reader version and exact decision boundary, including the ExpectedContext reference it used, compared tuple/result, refusal if any, and whether Consume occurred. An ACK is not sufficient to prove receiver return or durable outcome. | reader/schema version; session reference; expected-context reference; exact tuple; validation result/refusal; consume event; ACK write event separately; receiver-return event separately if observable; original attempt; event order/time reference | Studio reader owner, with Host delivery owner. Missing immutable result → PQ02_EVIDENCE_INCOMPLETE; ambiguous post-ACK result preserves original attempt and is not retried. Durable Consume/ACK requires a separately approved store/evidence mapping, not asserted by this plan. |

These are evidence-content requirements to be decided and approved by owners. They are not existing evidence IDs except for the already named PQ02-EV-LIVE-CONTEXT register reference; that register row has no supplied live bytes in this review. Do not assign new IDs here.

## Exact tuple and binding rule to approve

A proposed core tuple for owner review is:

(schema/version, decision/package reference, deploymentRevision, policy/version, audience, scope, invocation, attempt, correlation, nonce reference, issuedAt, expiresAt, ordered expected pins, challenge, manifest/runtime-lock/supervisor/producer pins, requestPins)

Owners must freeze which members are directly carried and signed, which are delivered through independent ExpectedContext, and how the exact grant bytes bind those channels. Every channel should refer to the same decision/package and deployment revision. A value must not be copied from producer output or inferred from another member. The applicable PQ-17/20 receipt later binds the original attempt and outcome; it does not retroactively prove Host construction or Studio comparison unless it references their independent evidence.

For each field, the evidence record should state:
- canonical source bytes/reference and owner;
- exact destination field/reference and receiving owner;
- transformation, if any, specified by a versioned rule;
- equality/validation result and event order;
- expiry/revocation observation governing use;
- refusal for absent, stale, mismatched, replayed or unverifiable data.

No field mapping is currently approved. In particular, challenge is an explicit transport field and frame echo, but the documents do not prove that the challenge is the PQ-02 nonce or that it is bound to the signed grant. Invocation and attempt are explicit on wire, but do not replace correlation.

## Ordered live grant acceptance checklist

Run these checks in order against one immutable original attempt. Each row states an acceptance condition for future evidence; it does not assert that the condition is currently met. A later check cannot repair a missing earlier source. Raw evidence means exact retained bytes or an authenticated reference to those bytes, not a locally reconstructed summary.

| Order / gate | Owner | Required raw evidence | Reader/verifier acceptance check | Refusal when absent, stale or mismatched | Prerequisite |
|---|---|---|---|---|---|
| 1. Freeze grant bytes and schema | PQ-02 authority/schema owner + registry owner | Exact canonical signedPayload bytes, signature bytes, registry record for schema/version, package/decision reference, and externally supplied exact length/digest reference | Resolve the named registry version; reject duplicate/unknown fields; check canonical encoding and signature coverage over the specified bytes. Confirm the schema is the approved version, with no silent promotion. | PQ02_SCHEMA_UNKNOWN, PQ02_SCHEMA_PROMOTION_UNVERSIONED, or PQ02_EVIDENCE_INCOMPLETE | None; this is the root object. |
| 2. Establish independent signer authority | Authority owner + independent trust verifier | Signer role/key reference, approved algorithm and trust-chain/reference bytes, role authorization and current key-generation status | Verify the signature over the exact frozen bytes and independently verify that this key is authorized for the stated issuer role, audience, policy and scope. Signature validity alone is insufficient. | PQ02_SIGNATURE_INVALID, PQ02_ROLE_COLLISION, or PQ02_EVIDENCE_INCOMPLETE | Gate 1 exact bytes and registry entry. |
| 3. Establish deployment and policy scope | Deployment/controller owner | Approved deploymentRevision, manifest/controller reference, policy/version, audience and scope records tied to the frozen package | Verify the exact grant scope is permitted for the exact deployment revision and receiver audience. Any manifest-to-revision mapping must be explicit, owner-approved and byte-bound; do not infer revision from a digest. | PQ02_SCOPE_MISMATCH or PQ02_EVIDENCE_INCOMPLETE | Gates 1–2. |
| 4. Check trusted time, expiry and revocation at grant acceptance | CA/authority trust owner + issuer | Authenticated trusted-time observation; grant issuedAt/expiresAt; revocation source/result, checkedAt, generation and approved freshness/rollback policy | Check time ordering and approved maximum lifetime; verify current key/controller generation and revocation status under the external freshness window. Preserve the observation used by the issuer; transport timeout is not a substitute. | PQ02_EXPIRED or PQ02_REVOCATION_UNKNOWN; unavailable/indeterminate remains EvidenceUnavailable | Gates 1–3 and externally approved clock/revocation policy. |
| 5. Bind nonce and replay state to the grant | Issuer/authority + Host/launcher | Exact signed nonce value or approved opaque reference; authenticated one-shot state transition/lookup for issuer + audience + policy; attempt/session reference | Verify the same grant nonce is the value/reference Host receives and that its state is valid and atomically consumed according to approved rules. Do not equate nonce with challenge absent an approved mapping. | PQ02_NONCE_REPLAY or PQ02_EVIDENCE_INCOMPLETE | Gates 1–4; nonce representation and state contract approved. |
| 6. Prove Host acquisition and ExpectedContext construction | Host/launcher + Deployment | Host-side immutable acquisition/construction record referring to the exact grant byte object, deploymentRevision, mapping version, Host instance/lease/session, and field-by-field source/destination values | Compare audience, policy/scope, invocation, attempt, correlation, nonce reference, issuedAt/expiresAt and ordered pins against the exact signed grant under the approved mapping. Distinguish grant-derived values from Host-generated challenge/session values. | PQ02_SCOPE_MISMATCH, PQ02_CORRELATION_MISMATCH, or PQ02_EVIDENCE_INCOMPLETE | Gates 1–5 plus a frozen grant-to-ExpectedContext mapping. |
| 7. Bind challenge and original attempt | Host/issuer + Studio reader | Challenge issuance/reference and session context bytes; original invocation, attempt, correlation and ExpectedContext reference | Verify challenge provenance/freshness under its approved rule and compare wire challenge, invocation and attempt to the original ExpectedContext. Also compare correlation through the approved out-of-band or versioned wire mapping; challenge is not automatically nonce. | PQ02_CONTEXT_OR_FRAME_INVALID, PQ02_CORRELATION_MISMATCH, or PQ02_EVIDENCE_INCOMPLETE | Gate 6 and an approved challenge/correlation binding. |
| 8. Prove Studio admission equality | Studio reader owner + independent reviewer | Exact received CW-G3-SESSION/1 and applied frame bytes/references; reader/schema version; ExpectedContext reference; immutable comparison result/refusal and event-order reference | Re-run or independently verify every documented field comparison, including request pins, and every separately mapped audience/nonce/expiry/correlation value. Bind the result to the same deploymentRevision, invocation, attempt and challenge. HMAC/frame equality does not prove pin custody. | PQ02_CONTEXT_OR_FRAME_INVALID, PQ02_PIN_MISMATCH, PQ02_CORRELATION_MISMATCH, or PQ02_EVIDENCE_INCOMPLETE | Gates 1–7; independently sourced expected pins and reader mapping available. |
| 9. Recheck time, expiry and revocation at admission | CA/authority trust owner + Host/Studio | Fresh authenticated time and revocation observation bound to admission event, signer/controller generation, deploymentRevision and policy freshness window | Verify grant has not expired; the required revocation observation is fresh, authenticated and non-rollback; generation remains authorized at admission. Record the exact result used by the reader. | PQ02_EXPIRED or PQ02_REVOCATION_UNKNOWN; unknown stays EvidenceUnavailable | Gates 4 and 8; approved admission freshness policy. |
| 10. Close same-attempt evidence join | Independent verifier + PQ-02 register owner | References to exact grant, Host context, Studio admission and time/revocation objects; source/provenance and ordered expected-pin references | Verify one tuple joins all objects: schema/package, deploymentRevision, policy, audience, invocation, attempt, correlation, nonce reference, challenge and pin identities. Reject duplicate/replayed or cross-attempt records and preserve exact bytes for each hop. | PQ02_CORRELATION_MISMATCH, PQ02_PIN_CUSTODY_UNAVAILABLE, or PQ02_EVIDENCE_INCOMPLETE | Gates 1–9. Only then can owners decide/register exact evidence identity; this plan creates none. |
| 11. Record Consume/ACK result separately | Studio reader + Host delivery owner + governance-named evidence-store owner | Immutable event/result bytes with approved schema, exact attempt/session reference, Consume result, ACK write attempted/completed, receiver return if observable, durable commit/readback reference | Distinguish local ACK write from peer receipt, receiver return and durable persistence. Preserve event order; require the approved immutable durable boundary. ACK is not publication, qualification or verdict. | PQ02_ONE_CONSUME_VIOLATION, PQ02_ACK_SCOPE_ERROR, or PQ02_EVIDENCE_INCOMPLETE; unknown result does not permit retry | Gate 8; separately approved receipt/schema, store boundary and register decision. |

The ordered checklist has no live pass result. Gate 11 is deliberately downstream of Studio admission and requires the separate Consume/ACK owner decision described in the linked transport gap; it cannot be folded into the grant or inferred from ACK alone.

## Reader-first refusal table

| Failure | Required disposition |
|---|---|
| Grant/schema bytes or registry reference unavailable, unknown or incompatible | refuse; PQ02_SCHEMA_UNKNOWN / PQ02_EVIDENCE_INCOMPLETE |
| Signature present but issuer role/key authorization or scope unavailable | refuse; PQ02_SIGNATURE_INVALID / PQ02_SCOPE_MISMATCH |
| Host ExpectedContext source grant differs from exact approved grant reference | refuse; PQ02_SCOPE_MISMATCH |
| Audience, nonce, expiry or correlation has no approved field mapping | refuse; PQ02_EVIDENCE_INCOMPLETE |
| Any grant → Host → Studio tuple member differs, or deployment revision cannot be joined | refuse; PQ02_CORRELATION_MISMATCH / PQ02_SCOPE_MISMATCH |
| Trusted time or revocation is stale, unavailable, rolled back, revoked or indeterminate | refuse; PQ02_REVOCATION_UNKNOWN with EvidenceUnavailable as applicable |
| Attempt is expired, duplicated, consumed, or retried after unknown outcome | refuse; PQ02_EXPIRED / PQ02_ONE_CONSUME_VIOLATION; retain original attempt state |
| Studio result/bytes or required independent source cannot be retrieved | PQ02_EVIDENCE_INCOMPLETE; no ReaderReady promotion |
| ACK exists but receiver return or durable outcome is unknown | record only the supported ACK boundary; outcome remains EvidenceUnavailable; no retry or claim of publication/qualification/verdict |

Codes are proposed document vocabulary; actual implementation mapping requires owner approval. Do not turn missing evidence into a positive or implicit default.

## Evidence status and next owners

**Documented:** PQ-02 v1 lists signed grant fields and canonicalization requirements; PQ-07/08 lists the wire fields, independent ExpectedContext comparison, one-consume behavior and ACK boundary.

**Not evidenced:** actual signed grant bytes/signature/authorized issuer; registry and deployment revision; Host acquisition and construction trace; approved mapping for audience/nonce/expiry/correlation; independent expected-pin bytes/custody; trusted clock/revocation observations; live Studio admission tuple/result; durable Consume/ACK record. All remain EvidenceUnavailable / Blocked; runtime remains NotRun.

Prerequisite sequence:
1. PQ-02 authority/schema/registry owners freeze the source grant, roles, exact field mapping, compatibility and refusal table.
2. Deployment/Host provide independently reviewable provenance for grant acquisition and ExpectedContext construction on one deployment revision and original attempt.
3. CA/authority trust owner defines and supplies trusted-time and fresh revocation evidence for grant issuance and admission boundaries.
4. Studio specifies its reader version, expected-context reference and immutable admission result; Host + Studio settle post-Consume/ACK unknown-outcome handling.
5. Independent pin issuer/verifier supplies expected-pin provenance bound to the same tuple.
6. Only after those inputs exist can PQ-02 register exact evidence identity/bytes and PQ-17/20 owners map the same-attempt evidence. Keep ReaderReady unclaimed until its required gates are present.

## Revisions, inputs, limits and result

- **Core HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4; other tracked edits and untracked documents exist and were preserved.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062; fresh Studio handoff was read. No WinUI project or graph inspected.
- **Exact inputs for this update:** QualificationTrustPlan/README.md; PQ-02-role-pin-schema.md; PQ-02-external-input-register.md; PQ-02-transport-field-gap.md; PQ-02-live-context-evidence-plan.md (prior version); PQ-07-08-context-crosswalk.md; PQ-07-08-reader-contract.md; current RepairPlan/handoff-core-hb.md; current RepairPlan/handoff-studio.md.
- **Evidence links:** [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [external-input register](PQ-02-external-input-register.md), [transport field gap](PQ-02-transport-field-gap.md), [PQ-07/08 context crosswalk](PQ-07-08-context-crosswalk.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short, Get-Content, and scoped rg completed; git diff --no-index --check against the untracked document completed with no whitespace errors (Git reports the expected LF-to-CRLF working-copy normalization warning). No tests, restore, build, runtime qualification, or WinUI/graph operation was run.
- **Limits:** document evidence plan only. No grant, signed bytes, ID, pin, clock proof, revocation result, ExpectedContext, live session, admission result, approval, digest, or verdict created or claimed.
- **Status/blocker:** Proposed / Blocked. Blocked by absent owner-approved mapping and authority/source bytes, Host construction provenance, trusted time/revocation evidence, independent pins, and live Studio admission evidence.
- **Next pool:** schema/authority + registry freeze the exact mapping; Host/Deployment produce same-revision grant-to-ExpectedContext provenance; CA/authority supplies current time/revocation basis; Studio supplies same-attempt admission evidence; then independent verifier/register owners map the exact evidence bytes.
