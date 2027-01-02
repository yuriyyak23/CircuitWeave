# PQ-07/08 two-sided pin → PQ-17/20 verdict join review

**Review ID:** `PQ-07-08-PIN-VERDICT-JOIN-20261227-01`
**Owner:** Host + Studio provide reader evidence; Independent verifier/Publishing owns receipt/verdict join; CA/Deployment and independent pin issuer own trust inputs
**Status:** `Proposed` · live G3 pin evidence and PQ-17/20 issuance `Blocked` / `EvidenceUnavailable` / `NotRun`
**Core HEAD:** `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`
**HB HEAD:** `9b71dd854d34f220998249558c5d5509a8cdf93c`
**Studio HEAD:** `76ffca4459ac417b072cc06288601538a0dad062`

## Exact inputs

- [QualificationTrustPlan queue](README.md).
- [PQ-07/08 pin-path review](../archive/QualificationTrustPlan/PQ-07-08-pin-path-review.md), [server-pin reader proposal](PQ-07-08-server-pin-reader-proposal.md), [server-pin receipt proposal](PQ-07-08-server-pin-receipt-proposal.md), and [PQ-07/08 reader contract](PQ-07-08-reader-contract.md).
- [PQ-02 external-input register](PQ-02-external-input-register.md), [PQ-02 closure crosswalk](PQ-02-closure-crosswalk.md), and [PQ-02 transport field gap](PQ-02-transport-field-gap.md).
- [PQ-17/20 scoped verdict schema v1](PQ-17-20-scoped-verdict-schema.md), [verdict completeness review](../archive/QualificationTrustPlan/PQ-17-20-verdict-review.md), [VI closure summary](PQ-17-20-vi-closure-summary.md), [final verifier preflight](PQ-17-20-final-verifier-preflight-summary.md), and [negative/refusal review](../archive/QualificationTrustPlan/PQ-17-20-negative-refusal-review.md).
- Current [Core/HB handoff](../RepairPlan/handoff-core-hb.md) and [Studio handoff](../RepairPlan/handoff-studio.md), including current F18/ST07 and F16 context ownership entries.

Documents and handoffs contain uncommitted changes. The HEADs above identify repository source revisions but do not freeze those document bytes. PQ-07/08 contract's full revision header is older than these current handoff revisions; its ACK note cites Studio `76ffca4…`. No production source, WinUI project or transitive graph was inspected. This review maps declared contracts and does not revalidate TLS code.

## Exact PQ-17/20 v1 surface

The v1 signed receipt requirement binds:

`receiptId`; evidence `kind` and `digest`; `attemptId`, `invocationId`, `claimId`, `challenge`; complete subject tuple (`subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, `inputDigest`); `policyDigest`; canonical `scopeDigest`; `applied pins`; `outcome`; and publication state.

The verdict evidence row contains `evidenceId`, `kind`, `digest`, `status`, same-attempt bindings, `receiptId`, `receiptDigest`, `independentSource` and `limitsDigest`. A G3 row is an allowed evidence kind and broadly covers protected Host containment, lease/session, deadline, mTLS/guest checks and one-consume completion. PQ-17/20 requires immutable evidence bytes and a signed receipt; verdict `status`, `decision`, row status and transport outcome are separate values.

The v1 surface does **not** explicitly name or define the semantics of: G3 TLS connection/session identity; which TLS peer side a pin belongs to; raw observed server/client leaf DER digests; expected pin package reference/custody; certificate chain/SAN/EKU result; credential generation; revocation source/`checkedAt`/freshness; or the relation between these details and generic `applied pins`. The referenced G3 evidence bytes could only carry them if a frozen external G3 evidence contract explicitly defines and binds them. No such approved contract or bytes are present in reviewed inputs. Do not equate evidence `digest` or `receiptDigest` with an observed leaf DER digest.

## Side-by-side mapping

| Observation | Existing PQ-02 source/ref | Candidate PQ-17/20 v1 location | Supported join / missing rule |
|---|---|---|---|
| Host validates Studio server leaf on actual G3 client handshake | Expected server reference under `PQ02-EV-DER-PINS`; provenance/correlation under `PQ02-EV-INDEPENDENT-PINS`; endpoint/revision under `PQ02-EV-DEPLOYMENT-REVISION` | G3 evidence bytes (`kind=G3`, `digest`) and signed receipt `applied pins`; evidence row `evidenceId`/`receiptId`/`receiptDigest`/`independentSource` | **Not directly specified in v1.** No server-side label, TLS session binding or leaf digest field is defined. A G3 evidence artifact plus existing generic bindings is a possible versioned external-contract route only if it names exact server observation, pin reference, custody and handshake association. That mapping is not approved or supplied. |
| Studio validates Host client leaf on same TLS handshake | Expected client reference under `PQ02-EV-DER-PINS`; pin provenance under `PQ02-EV-INDEPENDENT-PINS` | Same candidate G3 evidence bytes/receipt `applied pins` and evidence row | PQ-07/08 contract documents the client-pin check statically; no live observation exists. v1 does not define a side-specific client result or prove it is paired with the Host server-leaf check on the same connection. No separate successful client check may be inferred from mTLS negotiation alone. |
| Both checks share endpoint, TLS session, generation and scope | `PQ02-EV-DEPLOYMENT-REVISION`, `PQ02-EV-LIVE-CONTEXT`, and `PQ02-EV-DER-PINS`; PQ-18 D1/D2/D3 own generation/overlap/cutover/freshness | v1 directly compares attempt/invocation/claim/challenge, subject, policy, scope and applied pins | **Partial only.** The original-attempt tuple is explicit; a unique TLS session/connection reference and generation are not. `scopeDigest`, `manifestDigest`, challenge or pin digest cannot be treated as a TLS-session ID or generation without a versioned owner-approved mapping. Pair same-session/same-generation join is unsupported until defined. |
| Independent pin custody | `PQ02-EV-DER-PINS` (CA/endpoint package) and `PQ02-EV-INDEPENDENT-PINS` (named issuer/verifier source/custody) | Receipt `applied pins`; row `independentSource`; immutable evidence/receipt digests | **Owner slots exist; evidence absent.** `independentSource` must resolve to the approved source and pin package. `applied pins` has no specified meaning that proves separate server and client pin references/custody. A local hash or handshake value cannot fill the provenance link. |
| Chain, revocation and freshness for both TLS identities | `PQ02-EV-REVOCATION-FRESHNESS`; PQ-18 D1–D3 | Possibly referenced G3 evidence bytes and receipt outcome; signer revocation is separately present in verdict signer lifecycle | **No direct transport credential freshness mapping in v1.** Verdict signer `revocationRef` is not CA/endpoint revocation. Need external G3 evidence contract/reference for each side's chain, revocation source/result, `checkedAt`, generation and approved freshness rule. None is supplied; PQ-18 values remain Proposed. |
| Same-attempt verdict decision | `PQ02-EV-SAME-ATTEMPT-RECEIPT` plus resolved pin/context/deployment inputs | Receipt tuple and evidence row bindings listed above; G3 row references evidence IDs | Join is possible only after the referenced receipt resolves to immutable bytes, signer/source is trusted, complete original-attempt tuple matches, and the G3 evidence contract proves both checks. A successful pin check is not itself `decision=Passed`; missing evidence yields `Incomplete`/`Blocked`, and only a verified failed check can support authenticated `Rejected`. |

## Unsupported joins and exact refusal outcomes

The following inferences are unsupported by the current v1 docs:

- Joining one server-leaf check and one client-leaf check merely because both mention the same `attemptId`, challenge or `applied pins`; no explicit TLS connection/session or two-sided pair relation is defined.
- Inferring a generation from a pin digest, manifest digest, endpoint name or certificate itself; PQ-18 generation/overlap mapping remains an owner decision.
- Treating `independentSource` as proof of server/client DER custody without resolving its exact source bytes, owner role and correlation to `PQ02-EV-DER-PINS` and `PQ02-EV-INDEPENDENT-PINS`.
- Treating v1 evidence `digest`/`receiptDigest` as the raw server/client leaf DER digest, or treating signed-verdict bytes as the G3 execution receipt.
- Treating successful TLS/mTLS, ACK, one-consume, a local TLS pin result, or a later handshake as a durable same-attempt G3 receipt or PQ verdict.

Use only already documented refusal vocabulary; these are expected mappings in planning documents, not observed implementation results:

| Condition | Existing refusal/status mapping | Distinction |
|---|---|---|
| Missing expected pin/package, pin custody or independent source | `PQ02_PIN_MISSING`, `PQ02_PIN_CUSTODY_UNAVAILABLE`, `PQ02_PIN_SOURCE_NOT_INDEPENDENT` | Refuse protected use / `EvidenceUnavailable`; do not derive expected pin from handshake. |
| Either observed leaf fails exact expected length/SHA comparison | `PQ02_PIN_MISMATCH` | Reader-level refusal; not automatically a signed verdict `Rejected`. |
| Unknown/stale/unverifiable credential revocation or generation freshness | `PQ02_REVOCATION_UNKNOWN`, `PQ02_EXPIRED`, `PQ02_STALE_GENERATION` | `EvidenceUnavailable` / `Blocked` where state is unknown; no positive use. |
| Endpoint/audience/scope/context/attempt binding differs | `PQ02_SCOPE_MISMATCH`, `PQ02_AUDIENCE_MISMATCH`, `PQ02_CORRELATION_MISMATCH` | Refuse join and retain original bytes/attempt. |
| Receipt mismatch, replay, invalid/untrusted signer or changed pin | PQ-17/20 reader `Refused` under its declared reason code | Preserve original artifact and reason; no cross-attempt repair. |
| Required G3 bytes, trusted source, revocation result or exact join unavailable | PQ-17/20 evidence `Incomplete` or verdict `Blocked` / `EvidenceUnavailable` | Do not infer either side Passed. VI closure requires preflight Blocked/EvidenceUnavailable before receipt/evidence admission if required assertions are missing/stale/unresolved. |
| Valid authenticated receipt reports a verified failed check | PQ-17/20 `decision=Rejected` when verifier contract supports that check | Keep authenticated negative verdict separate from reader-level `Refused`; do not map refusal to Rejected automatically. |

No new field, ID, refusal code, receipt, pin or schema version is introduced. If a G3 evidence artifact cannot express both side observations and custody under an existing approved contract, the owner decision is to leave the join unsupported/blocked or propose a separately versioned change; this review does not choose or implement one.

## Fresh handoffs and revision hazards

Core/HB F18/ST07 records the approved transport tuple and producer receipt as absent and leaves the transport mapping open. Studio F16 assigns Host ownership of immutable ExpectedContext and says the Host-issued source and same-attempt authority are still required. These are current owner statements, not supplied G3 pin evidence.

The PQ-07/08 contract header retains older Core/HB/Studio revisions (`fb14dc8…` / `add92ff…` / `5f5e585…`), while current handoffs list `64eca38…` / `9b71dd8…` / `76ffca4…`; the ACK clarification cites the current Studio revision but not the full two-sided TLS source set. PQ-17/20 verdict review also records old embedded cross-reference bases and unresolved exact evidence/cardinality/source pin semantics. Therefore source-wide static `ReaderReady` cannot be refreshed by this document review. The schema/review closure remains `Proposed` / `Blocked`, with VI preflights pending and no receipt/verdict bytes.

## Limits, outcome and next pool

Inputs are static planning documents and handoff fragments only. No Host/Studio source path, certificate, pin package, revocation result, handshake, same-attempt receipt or verifier outcome was inspected or supplied. Tests, restore, build, runtime and live TLS were not run; WinUI/graph was not inspected. Working-tree changes in other files were preserved.

**Status:** `Proposed` / `Blocked`; G3 pin evidence and PQ-17/20 issuance `EvidenceUnavailable` / `NotRun`. Blockers are an approved G3 evidence-to-receipt mapping for both sides, actual independent pin/custody bytes, named Host server-pin and Studio client-pin source revisions, same-session/generation binding, current revocation/freshness and a complete signed original-attempt receipt.

**Next pool:** Host + Studio owners identify and source-pin both TLS checks; CA/Deployment/pin issuer provide exact expected pair and freshness evidence; PQ-02 register owners freeze the pin/context references; Independent verifier/Publishing decide whether existing G3 evidence bytes plus generic `applied pins` can carry the full side-specific binding. Only then can a reader-only conformance plan verify the tuple and existing refusal outcomes. Keep writer disabled.
