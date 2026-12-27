# PQ-02 · Consume/ACK schema decision proposal

**ID:** PQ-02-consume-ack-schema-proposal-20261227-01
**Owner:** Deployment/Core coordination; decision owners are PQ-02 schema/authority, Studio reader, Host caller/delivery, and PQ-17/20 verifier interface.
**Status:** Proposed / Blocked
**Decision state:** open. This proposal compares alternatives and assigns no schema version, evidence ID, approval, signer, or authority.

## Decision to be made

PQ-07/08 defines one Consume per live session followed by a one-byte ACK. The contract says ACK means consumed, not qualified or published. Its static ordering clarification also records that trailing-byte validation, TLS shutdown, cancellation, I/O, or shutdown failure can occur after ACK write; successful receiver return is later. The current PQ-02 register reuses PQ02-EV-LIVE-CONTEXT for context/one-consume state and has no separate immutable Consume/ACK outcome evidence ID.

Schema owners must choose whether a durable outcome is represented by a separately versioned receipt, or by an explicit versioned extension to the role/pin envelope. Neither choice makes an ACK itself durable evidence, proves peer receipt, or substitutes for the PQ-17/20 signed same-attempt receipt and decision. The selection, exact wire bytes and compatibility contract remain external owner decisions.

## Alternatives

| Concern | A. Separate outcome receipt | B. Versioned envelope extension |
|---|---|---|
| Shape | Keep cw.qualification.role-pin/v1 as the grant/context envelope. Define a distinct, immutable, bounded Consume/ACK receipt with its own owner-approved schema and registry reference. Its evidence ID and exact byte reference must be assigned in the register by its owners; none is assigned here. | Define a new role/pin schema version or explicitly registered extension version. Bind the outcome fields into the new version's canonical bytes and signature coverage. Do not silently add fields to v1. |
| Compatibility | Existing v1 readers can continue parsing their frozen envelope. Outcome-aware readers require the receipt schema and refuse when it is unknown, missing, stale or not bound to the active context. PQ-07/08 frame and transport remain separately versioned. | Requires a new schema lookup and reader support. Existing v1 readers must refuse the new version unless an explicit compatibility route is approved. No downgrade or interpretation of v2 bytes as v1. PQ-07/08 transport/frame compatibility still needs a separate owner decision. |
| What the bytes can assert | A receipt can bind the original attempt to observed consume and ACK-write events, plus a durable record reference. It must distinguish local ACK write completion from receiver return and any peer receipt. | The extension can bind declared outcome fields to the envelope. By itself, embedding a claim in a grant/envelope does not establish that the consume event occurred or that a durable observation was committed. A separately defined observation and durable boundary may still be needed. |
| Main refusal implications | Unknown receipt schema, missing exact bytes, missing durable reference, bad signature/source, stale/revoked authority, duplicate outcome, wrong original-attempt tuple, or ambiguous ordering → refuse / EvidenceUnavailable as applicable. Never retry as a new attempt to resolve an unknown outcome. | Unknown/incompatible version, unregistered extension, missing signed field, canonicalization/signature coverage mismatch, downgrade, wrong tuple, duplicate consume, stale/revoked authority, or unsupported reader → refuse. Missing observation remains incomplete even if envelope signature is valid. |
| Open owner work | Name receipt issuer/observer and verifier, registry entry, byte/retention bounds, immutable storage and readback rule, evidence-ID/register mapping, signature/authority and revocation policy. | Approve version, exact canonical bytes and signed field set, registry compatibility, version transition, issuer/reader support, evidence-ID/register mapping, and determine whether the envelope is an observation source or only a binding. |

No option is selected in this document. The document-only comparison does not imply either option is approved or implementable against the current reader.

## Proposed identity and ordering requirements (for owner review)

Whichever option is selected, owners should decide whether the bounded canonical record carries or unambiguously references each item below. Absence or ambiguity must refuse; do not infer values from adjacent records.

| Field group | Minimum proposed binding | Reader-side check once an approved schema/source exists |
|---|---|---|
| Record identity | schema ID/version; unique outcome-record or decision/session reference; exact byte length and digest of the record | registry/version supported; canonical bytes, length and digest match the resolved immutable bytes; no duplicate record for the same consume boundary |
| Original context | deploymentRevision, policy/version, audience, invocation, attempt, correlation, challenge, and nonce reference (reference only if nonce material is secret) | all values equal the original independently supplied PQ02-EV-LIVE-CONTEXT / approved ExpectedContext; no cross-attempt or cross-generation substitution |
| Consume outcome | explicit result and the event/order reference at which the atomic one-consume boundary was crossed | exactly one consume for the original session; second consume/retry is refused; distinguish refusal-before-consume from unknown outcome after consume |
| ACK outcome | separate ackWriteAttempted and ackWriteCompleted (or owner-defined equivalent), bound to the same attempt and ordered after consume | ACK indicates only the observed local write boundary. It does not imply peer receipt, receiver return, trailing-data validation, publication, qualification, or verdict |
| Completion and durability | receiver-return outcome separately if observable; monotonic event ordinal and trusted time reference; durable store/commit reference and readback rule chosen by owners | event order and uniqueness validate against the approved clock/sequence semantics; record is retrievable as exact immutable bytes after the named commit boundary. Missing/indeterminate commit or readback is incomplete |
| Provenance and lifecycle | authorized source/signer reference, expiry, revocation generation/freshness reference, and retention/reference rules defined by owners | signer/source is independently authorized for this role and scope; freshness/expiry and revocation are current; producer assertions alone cannot establish custody |

The exact field names, optionality, bounds, canonical serialization, signature coverage, trusted clock/ordinal semantics, and whether nonce is represented by value or reference all require owner decision. No payload, digest, timestamp, pin, signature, credential, or evidence ID is supplied by this proposal.

## Durable boundary and refusal behavior

The boundary that can support an evidence claim is not yet defined. Owners must specify a named writer/store, the event that makes the record durable, exact immutable bytes, retention, and a readback or independently verifiable commitment rule. A local WriteAsync/flush completion cannot be treated as durable storage unless that storage contract says so. Likewise, local ACK write completion is not proof of peer receipt, successful ReceiveAsync return, or later publication.

Until that boundary and its evidence reference are approved and supplied, the reader may validate the live context and enforce one-consume semantics, but it must not claim durable Consume/ACK evidence. Keep the existing refusal intent:

| Condition | Reader disposition |
|---|---|
| Unknown/unregistered version, unsupported extension, or silent promotion attempt | PQ02_SCHEMA_UNKNOWN or PQ02_SCHEMA_PROMOTION_UNVERSIONED |
| Context tuple, deployment revision, challenge, nonce reference, or correlation mismatch | PQ02_CORRELATION_MISMATCH / PQ02_SCOPE_MISMATCH |
| Second consume or retry after timeout/cancel/unknown result | PQ02_ONE_CONSUME_VIOLATION; retain original attempt state |
| Consume/ACK ordering contradiction, duplicate outcome, or ACK interpreted as verdict/publication | PQ02_ACK_SCOPE_ERROR or PQ02_ONE_CONSUME_VIOLATION |
| Required outcome bytes, durable reference, signer, or independent source unavailable | PQ02_EVIDENCE_INCOMPLETE with EvidenceUnavailable / Blocked |
| Expired, revoked, stale, unverifiable, or mismatched provenance | applicable expiry/revocation refusal; unknown status remains EvidenceUnavailable |

Final code mapping and precedence are subject to schema/verifier-owner agreement. A Consume/ACK outcome remains an input to, not a replacement for, the independent PQ-17/20 receipt and verdict gate.

## Ownership and prerequisite order

1. **PQ-02 schema/authority and registry owners:** decide receipt vs versioned extension; freeze schema ID/version, canonical bytes, signature coverage, compatibility and refusal precedence. Supply the approved registry/decision references externally.
2. **Studio reader owner:** define the observable Consume, ACK-write and receiver-return boundaries; state exactly which events the reader can capture and which it cannot attest.
3. **Host caller/delivery owner with Studio:** define recovery for an unknown result, correlation propagation, event ordering, retention and whether any peer-level ACK exists. No new attempt may erase an unknown original outcome.
4. **Evidence/store owner, named by governance:** define immutable durable commit and readback semantics, limits and lifecycle. If no owner/source is named, the durable evidence row remains unavailable.
5. **PQ-02 register owner:** only after the above decisions, register exact input/evidence identity, owner, byte limits, expiry/revocation and refusal mapping. This proposal does not preassign that ID.
6. **PQ-17/20 independent verifier and publisher:** decide how the approved outcome object is referenced and checked within same-attempt evidence, without upgrading ACK to a verdict.

These are dependencies, not assignments of authority. Owner responses, exact external bytes and independent references are still absent.

## Inputs, revisions, limits and result

- **Core repository HEAD:** 64eca38a541f6b1f2e9ea0c30eacc3da583309a4. The working tree has concurrent tracked edits and untracked review documents, including edits to PQ-02 schema and PQ-07/08 contract; preserved untouched.
- **HybridCPU Compilers HEAD:** 9b71dd854d34f220998249558c5d5509a8cdf93c.
- **Studio repository HEAD only:** 76ffca4459ac417b072cc06288601538a0dad062. Studio handoff was read; the WinUI project and its graph were not inspected, built, tested, or launched.
- **Exact document inputs:** docs/roadmap/QualificationTrustPlan/README.md; PQ-02-role-pin-schema.md; PQ-02-external-input-register.md; PQ-02-closure-crosswalk.md; PQ-07-08-reader-contract.md; PQ-17-20-scoped-verdict-schema.md; docs/roadmap/RepairPlan/handoff-core-hb.md; docs/roadmap/RepairPlan/handoff-studio.md.
- **Evidence links:** [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [external-input register](PQ-02-external-input-register.md), [closure crosswalk](PQ-02-closure-crosswalk.md), [PQ-07/08 reader contract](PQ-07-08-reader-contract.md), [PQ-17/20 verdict schema](PQ-17-20-scoped-verdict-schema.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md).
- **Commands/outcomes:** read-only git rev-parse HEAD, git status --short, Get-Content, and scoped rg completed. No tests, restore, build, runtime qualification, or WinUI/transitive graph operation was run.
- **Limits:** document proposal only. No live session, outcome bytes, durable store/readback, signed approval, trusted revocation result, external credential, pin, digest, or verdict was available or created.
- **Status/blocker:** Proposed / Blocked. Blocked on schema/registry owner choice and exact compatibility contract; Studio/Host event and recovery semantics; named durable evidence owner and boundary; register identity/limits; and independent PQ-17/20 mapping plus external bytes.
- **Next pool:** schema/authority and registry owners decide option and freeze the version contract; Studio + Host define observable event and unknown-outcome behavior; the named store owner defines durable commit/readback. Then PQ-02 register and PQ-17/20 owners can map the approved exact evidence object. Until these inputs arrive, do not claim ReaderReady or close PQ-02.
