# PQ-07/08 · G3 server-pin receipt evidence proposal

**ID:** `PQ-07-08-SERVER-PIN-RECEIPT-PROPOSAL-20261227-01`
**Owner:** Host + Studio provide reader observations; CA/endpoint and independent pin issuer provide trust inputs; Independent verifier/Publishing owns receipt-to-verdict review
**Status:** `Proposed` / `Blocked`; no receipt, pin, schema or authority is issued

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c`.
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062`.
- [Pin-path review](../archive/QualificationTrustPlan/PQ-07-08-pin-path-review.md), [server-pin reader proposal](PQ-07-08-server-pin-reader-proposal.md), [PQ-02 external-input register](PQ-02-external-input-register.md), [PQ-02 closure crosswalk](PQ-02-closure-crosswalk.md), [PQ-17/20 scoped verdict schema](PQ-17-20-scoped-verdict-schema.md), [PQ-17/20 VI closure summary](PQ-17-20-vi-closure-summary.md), [PQ-17/20 final verifier preflight](PQ-17-20-final-verifier-preflight-summary.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.

PQ-07/08 and PQ-02 documents plus handoffs contain uncommitted working-tree content. Repo HEADs identify source revisions but do not freeze those document bytes. No production source, WinUI project or transitive graph was inspected. The TLS boundaries below are document-reported/proposed, not independently source-verified in this pass.

Fresh handoff context: Core/HB F18/ST07 leaves the approved transport tuple and producer receipt absent; Studio F16 assigns Host ownership of immutable ExpectedContext and says the actual Host-issued source and same-attempt authority are still needed. These are current owner handoff statements, not supplied pin or receipt evidence.

## Purpose and limits

The contract currently documents a Studio-side comparison of the connecting client leaf DER with an independently supplied client pin. It does not name a Host G3 TLS client path that compares the actual Studio server leaf with an independent server pin. This proposal describes evidence that could support that claim if Host/Studio, CA/Deployment and PQ-02/PQ-17/20 owners approve the reader mapping.

This document adds no field to `cw.qualification.role-pin/v1`, `CW-G3-SESSION/1`, `circuitweave.g3-applied-pin-handoff/v1`, or the PQ-17/20 verdict schema. It assigns no evidence ID: use the existing PQ-02 register references below. If existing receipt fields cannot bind the evidence, record that as an owner decision for a future versioned schema/extension; do not silently add fields or claim current closure.

## Proposed evidence content

For an accepted G3 TLS session, the existing `PQ02-EV-SAME-ATTEMPT-RECEIPT` would need to bind directly or through an independently verifiable reference at least the following content. These are proposed evidence semantics, not an approved wire shape or newly minted receipt.

| Evidence content | What the record/reference must establish | Source / owner |
|---|---|---|
| Exact receipt identity | Approved receipt schema/version; exact immutable bytes, byte length and SHA-256; signature/key reference; original reason/status; one evidence item resolves once. The bytes are retained and independently readable. | Independent verifier/Publishing defines/verifies the receipt contract; Host/Studio supply observation references. PQ-17/20 requires immutable bytes and signed receipt. |
| Original session identity | Same approved package/registry and deployment revision, endpoint/audience/scope, generation, `invocationId`, `attemptId`, `challenge` and correlation as the live Host `ExpectedContext` and Studio receiver session. Use the original attempt only. | Authority/schema and Deployment approve source tuple; Host constructs the live context; Studio binds receiver observation. Existing reference: `PQ02-EV-LIVE-CONTEXT`. |
| Independent expected pin pair | Separate expected **server-leaf** and **client-leaf** pin references with each pin's source role/custody, exact source byte length/SHA, correlation, endpoint and generation. Expected values are resolved before handshake from the approved source; neither is learned from the observed handshake. | CA/endpoint owner and named pin issuer/independent verifier. Existing references: `PQ02-EV-DER-PINS` and `PQ02-EV-INDEPENDENT-PINS`. |
| Host-side server check observation | Exact G3 TLS session/connection reference; the server leaf actually presented in that handshake; raw DER length/SHA-256; comparison to the approved server-pin reference; outcome and check boundary before G3 application data is accepted. Include the approved endpoint identity/SAN, chain/EKU result and no cross-handshake substitution. | Host/launcher TLS client owner must first identify and review the actual G3 certificate-validation path. The path is not named in the current static contract; this proposal does not claim it exists. |
| Studio-side client check counterpart | Same session/connection and generation reference; connecting client leaf raw DER length/SHA-256; comparison to the independently supplied client-pin reference; outcome. The static PQ-07/08 contract reports this check, but no live result or pin bytes are available. | Studio Integration reader owner; CA/endpoint and independent pin owners supply expected value. |
| Chain, revocation and time | Trust-chain and endpoint identity result for each side; credential/generation identity; authenticated revocation source/result, `checkedAt`, trusted-clock result and the owner-approved freshness policy reference. State which checks ran before handshake acceptance and how the session's expiry is bound to the approved grant. | CA/revocation owner plus Deployment; PQ-18 D1–D3. No freshness window or generation overlap value is approved. |
| Applied pin binding | Reference the approved deployment/pin-set identity and show that the observed server and client checks used the same approved endpoint, audience, scope and generation as the original session. PQ-17/20's `applied pins` is currently generic; side-specific DER semantics are not enumerated. | Host + Studio provide observations; Deployment binds endpoint/generation; Independent verifier/Publishing decides whether the existing receipt binding is sufficient or a versioned mapping is needed. |
| Reader outcome and provenance | Explicit accepted/refused result for each side, existing typed reason for refusal, reader/schema revision and independent source/signature. A success is only pin validation; it does not prove Consume completion, peer ACK receipt, durable storage, publication or qualification. | Host/Studio reader owners provide observation; approved independent receipt signer/verifier validates provenance. |

The receipt may refer to a separately registered pin package rather than duplicate pin material, provided the reference resolves to immutable bytes and the verifier can check exact role, endpoint, generation, length/SHA, custody and correlation. A field named `appliedPins` alone is not sufficient evidence until owners define whether it names both transport leaf pins and how that reference closes to `PQ02-EV-DER-PINS` and `PQ02-EV-INDEPENDENT-PINS`.

## Same-attempt join and refusal

The verifier should resolve the receipt's existing evidence row and compare the receipt against the approved package, deployment tuple, pin evidence, Host `ExpectedContext` and Studio session for one original attempt. Required PQ-17/20 bindings include `attemptId`, `invocationId`, `claimId`, `challenge`, subject tuple, `policyDigest`, canonical `scopeDigest`, applied pins, outcome and publication state. The pin receipt must not be joined to another attempt, generation, endpoint or pin package; a later successful handshake cannot repair a missing observation in the original attempt.

| Failure | Existing proposed refusal | Evidence disposition |
|---|---|---|
| Server/client expected pin or registered reference absent | `PQ02_PIN_MISSING` | `EvidenceUnavailable`; do not open/use protected G3 session. |
| Expected pin source/custody unavailable or derived from current handshake/producer | `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_PIN_SOURCE_NOT_INDEPENDENT` | Refuse; do not derive expected pin from observed leaf bytes. |
| Either observed leaf DER length/SHA differs from its approved side-specific pin | `PQ02_PIN_MISMATCH` | Refuse the session before application data; no implicit generation/pin fallback. |
| Chain, issuer/key trust, revocation or freshness is unknown/unverifiable | `PQ02_SIGNATURE_INVALID` / `PQ02_REVOCATION_UNKNOWN` | Refuse; unknown status remains `EvidenceUnavailable` / `Blocked`. |
| Pin source, endpoint, audience, generation, context or receipt binds another scope/attempt | `PQ02_SCOPE_MISMATCH` / `PQ02_AUDIENCE_MISMATCH` / `PQ02_CORRELATION_MISMATCH` | Refuse the join; preserve original bytes and attempt. |
| Grant expired, clock unavailable, or generation no longer valid | `PQ02_EXPIRED` / `PQ02_STALE_GENERATION` | Refuse use; do not treat transport timeout as grant validity. |
| Receipt bytes, signature/source, or required side observation unavailable | `PQ02_EVIDENCE_INCOMPLETE` | Keep evidence `EvidenceUnavailable` / verdict `Blocked` or `Incomplete` under verifier mapping; do not infer two-sided pin success. |

These are existing PQ-02 document labels, not confirmed implementation return codes. PQ-17/20 separately refuses digest mismatch, replay, invalid signer and scope/attempt mismatch. It does not define a dedicated name for every TLS certificate-chain/SAN/EKU failure. Until the schema/verifier owners map those conditions, return a typed refusal under the approved contract and do not invent a code.

## Distinguish the HB authority HTTPS pin

PQ-07/08 describes `RemoteWorkspaceAuthority` as a separate external HTTPS authority exchange with a pinned server leaf, protected secret and challenge-bound request/response. Its server-leaf pin proves only that distinct authority client's endpoint check. It does not prove that the G3 Host TLS client validated the Studio server leaf, nor that the Studio G3 receiver validated the connecting Host client leaf. Receipt evidence must label the channel/reader boundary and never reuse the HTTPS authority pin observation as G3 evidence.

## Evidence references and owner dependencies

| Existing reference / decision | Owner | Needed to close this proposal | Current state |
|---|---|---|---|
| `PQ02-EV-PACKAGE-BYTES`, `PQ02-EV-REGISTRY-REFS`, `PQ02-EV-SIGNER-REFERENCE` | Authority + schema registry | Frozen canonical signed package/registry bytes, version, supported algorithm, role/key trust and refusal mapping | Absent; `EvidenceUnavailable` |
| `PQ02-EV-DEPLOYMENT-REVISION` | Deployment/controller | Approved endpoint, audience/scope, explicit revision, generation and selected credential refs | Absent; `Blocked` |
| `PQ02-EV-DER-PINS` | CA/endpoint owner | Independently delivered client/server DER pin package and chain refs, exact lengths/SHA, endpoint/generation mapping | Absent; `EvidenceUnavailable` |
| `PQ02-EV-INDEPENDENT-PINS` | Named pin issuer + independent verifier | Pin source role/custody, independent channel and correlation bound to the same deployment/generation | Absent; `EvidenceUnavailable` |
| `PQ02-EV-REVOCATION-FRESHNESS` | CA/revocation + Deployment | Authenticated status/source, credential/generation, `checkedAt`, trusted time and approved freshness bound | Absent; threshold unanswered |
| `PQ02-EV-LIVE-CONTEXT` | Host/launcher + Studio reader | Exact original context and tuple used by the same TLS session, including grant-to-pin-set binding and attempt/correlation | Absent; mapping/evidence unavailable |
| `PQ02-EV-SAME-ATTEMPT-RECEIPT` | Independent verifier; Host/Studio provide observations | Signed immutable receipt that joins both side-specific observations and pin refs to the original attempt and complete PQ-17/20 tuple | Absent; receipt-side pin semantics remain unresolved |
| PQ-18 D1–D3 / PQ-17/20 VI-04, VI-07–VI-09 | CA + Deployment/Host/Studio; independent verifier | Approved generation/overlap, fresh revocation, trusted signer and exact same-attempt scope/pin pair checks | Proposed / Blocked; all relevant closure items pending |

## Revision, limits, and next pool

PQ-07/08's contract header is on older Core/HB/Studio revisions than the current handoff revisions, though the ACK note cites Studio `76ffca4…`. No current source review of the Host G3 TLS client callback or Studio server listener was performed; both reader owners must pin the exact source revisions before describing this proposal as implemented. PQ-17/20 closure is document-only with preflight items pending; no receipt or verdict is present.

**Status:** `Proposed` / `Blocked`; receipt bytes, actual leaf digests, independent pin custody, server/client credentials, revocation result and same-attempt observation are `EvidenceUnavailable` / `NotRun`. No schema/code change, fabricated credential/pin/receipt, writer activation or verdict.

**Commands/outcomes:** read-only `git rev-parse HEAD`, `git status --short`, `Get-Content` and scoped `rg`. No tests, restore, build, runtime or live TLS session. WinUI and graph were not inspected.

**Next pool:** Host + Studio identify and source-pin both TLS certificate-check paths; CA/endpoint + independent pin issuer provide exact client/server DER refs, custody and revocation evidence; Deployment binds endpoint/generation; PQ-02 register owner and PQ-17/20 verifier decide exact receipt mapping without assuming new fields. Only after these inputs can an authorized same-attempt reader exercise be planned. Keep writer disabled.
