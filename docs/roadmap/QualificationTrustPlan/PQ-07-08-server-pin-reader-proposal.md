# PQ-07/08 · G3 server DER pin reader proposal

**ID:** `PQ-07-08-SERVER-PIN-READER-PROPOSAL-20261227-01`
**Owner:** Host TLS client/launcher + Studio Integration; CA/endpoint and independent pin owners supply trust inputs; Deployment binds endpoint/generation
**Status:** `Proposed` · reader path only; live server pin `EvidenceUnavailable`; writer inactive
**Authority:** no pin, credential, trust anchor, approval, schema field, writer, or verdict is created or activated.

## Revisions and exact inputs

- Core HEAD: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- HB HEAD: `9b71dd854d34f220998249558c5d5509a8cdf93c` (current Core/HB handoff).
- Studio HEAD: `76ffca4459ac417b072cc06288601538a0dad062` (current Studio handoff).
- [QualificationTrustPlan queue](README.md), [PQ-07/08 transport contract](PQ-07-08-reader-contract.md), [context crosswalk](PQ-07-08-context-crosswalk.md), [crosswalk review](../archive/QualificationTrustPlan/PQ-07-08-crosswalk-review.md), [PQ-02 role/pin proposal](PQ-02-role-pin-schema.md), [PQ-02 external-input register](PQ-02-external-input-register.md), [PQ-02 closure crosswalk](PQ-02-closure-crosswalk.md), and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs.
- Read-only related proposal: [PQ-02 transport field gap](PQ-02-transport-field-gap.md), which reports no complete binding from the approved role/pin envelope to the G3 session wire fields.

The PQ-07/08 contract's full revision header is older than the current handoff revisions; its ACK clarification cites Studio `76ffca4…`. This document proposes a mapping and does not independently confirm the actual Host-side G3 TLS client path. No Studio project source, WinUI project, or transitive graph was inspected.

## Boundary and gap classification

PQ-02 already has a separate expected evidence reference for independently supplied client/server DER references: `PQ02-EV-DER-PINS`. It also assigns pin provenance to `PQ02-EV-INDEPENDENT-PINS` and deployment/endpoint scope to `PQ02-EV-DEPLOYMENT-REVISION`. Therefore a new role/pin schema field is not proposed here.

The current PQ-07/08 contract documents Studio's receiver comparing the client leaf certificate's raw DER SHA-256 to an independently supplied client pin. It explicitly says that receiver has no separate server-leaf pin parameter. PQ-02 documents the expected server pin but the reviewed documents do not identify a Host-side G3 client reader that compares the actual Studio server certificate to that expected pin. The gap is the reader path and its evidence binding; the expected pin bytes and credentials are a separate absent-input blocker.

## Proposed reader path · not implemented or approved

1. **Resolve the approved pin binding before handshake.** A Host/launcher trust reader obtains the frozen, signed PQ-02 package/registry and approved Deployment/controller tuple. It validates schema/version, signer role/key chain, audience, scope, generation, trusted-clock validity and current revocation according to owner-approved policy. A TLS handshake, current certificate, producer receipt, local hash, or UI state cannot supply or repair the expected pin.
2. **Resolve the exact expected server pin independently.** Resolve the server endpoint's expected raw leaf DER SHA-256 through `PQ02-EV-DER-PINS`, and verify source role/custody/correlation through `PQ02-EV-INDEPENDENT-PINS`. Bind that reference to the exact endpoint, audience, generation and deployment revision in `PQ02-EV-DEPLOYMENT-REVISION`. Keep the expected value distinct from bytes observed in the handshake. No actual SHA or certificate is supplied here.
3. **Validate the certificate actually presented to the G3 client.** At the Host-side TLS client certificate-validation boundary, inspect the remote server leaf that belongs to the current `cw-g3-provision/1` TLS 1.3 handshake. Validate its CA chain, server identity/SAN, EKU, validity and current revocation as required by the approved CA policy; hash the exact leaf DER bytes and compare both the exact byte length and SHA-256 to the independently resolved server pin. Do not hash PEM text, a re-encoded certificate, or a leaf copied from another handshake. Refuse before accepting G3 application data if chain/identity, pin, freshness, endpoint or generation checks fail.
4. **Bind the accepted handshake to the original session.** The successful TLS session must use the same approved endpoint, audience, policy/scope, generation and pin-set reference as the original Host `ExpectedContext` for `invocation`, `attempt` and `challenge`. Keep the session's observed server-pin result attached to this handshake and context; do not match one handshake's server certificate to another session or generation. The Studio receiver separately validates the connecting client leaf against its independent client pin. Both directions must resolve to the same approved generation/scope pair before the session is usable. If current `ExpectedContext` or the Host client API cannot carry a verifiable reference to the signed pin binding, stop and request an owner-approved mapping/version decision; do not infer it from G3 wire fields.
5. **Keep the pin result separate from later outcomes.** A successful server pin check establishes only that this handshake's server leaf matched the approved pin under the applicable trust/revocation policy. It does not establish one-consume completion, peer ACK receipt, durable storage, publication, supervisor containment, or qualification. PQ-17/20 transfer requires its own same-attempt receipt and verifier join.

This is a reader-side proposal only. The exact Host file/API owner, whether an existing Host TLS client callback can consume the approved ExpectedContext pin reference, and the static source revision for that callback remain to be identified. No production edit is authorized by this document.

## Rotation, revocation and freshness boundary

- CA/endpoint owner supplies chain, server/client credential references, issuer/endpoint identity and current revocation source/result. Deployment/controller owner binds the approved endpoint and operation scope. Independent pin issuer supplies expected-pin provenance, exact source length/SHA and correlation.
- A reader selects only an owner-approved generation and server/client pin pair for the same endpoint, audience and scope. PQ-18 D1/D2 must define any old/new pair, eligible operations and explicit overlap interval. Until approved, no dual-generation acceptance or implicit fallback is allowed.
- Before use, the reader checks the selected pin package and certificate validity/revocation against trusted time and the owner-approved freshness window. Re-check points on recovery/rotation are subject to PQ-18 D3/D6. The current docs set no numeric stale threshold, clock tolerance, overlap duration or recovery timeout; this proposal chooses none.
- An unknown, stale, unavailable, contradictory, revoked, expired or untrusted status is not a good result. Preserve the original session/attempt state, refuse new protected use, and do not retry into a second consume or generation.

## Exact refusal mapping

These are existing proposed PQ-02 refusal names; this document does not assert that a deployed reader currently emits them or create a new code.

| Condition | Existing proposed refusal | Result/boundary |
|---|---|---|
| Required expected server pin or its source reference absent | `PQ02_PIN_MISSING` | `EvidenceUnavailable`; refuse the G3 handshake before application data. |
| Pin source/custody unavailable or sourced from the producer/current handshake | `PQ02_PIN_CUSTODY_UNAVAILABLE` / `PQ02_PIN_SOURCE_NOT_INDEPENDENT` | Refuse; do not derive the expected value from the presented certificate. |
| Actual leaf DER length/SHA differs from approved server pin | `PQ02_PIN_MISMATCH` | Refuse this handshake; no fallback to another pin unless an owner-approved generation selection independently matches. |
| CA/key chain, issuer/key reference, signature or revocation cannot be verified | `PQ02_SIGNATURE_INVALID` / `PQ02_REVOCATION_UNKNOWN` | Refuse; unknown revocation remains `EvidenceUnavailable`/`Blocked`. |
| Grant expired, generation stale/outside approved scope, or trusted clock unavailable | `PQ02_EXPIRED` / `PQ02_STALE_GENERATION` | Refuse; do not use TLS timeout as a substitute for grant expiry/freshness. |
| Endpoint, audience or context-to-pin binding differs | `PQ02_SCOPE_MISMATCH` / `PQ02_AUDIENCE_MISMATCH` / `PQ02_CORRELATION_MISMATCH` | Refuse before consuming the session. |

The documented codes do not name a dedicated server-certificate SAN/EKU failure. Until schema/refusal owners map those conditions to the existing typed contract, retain a typed refusal and do not invent a code or report pin success. Any future code mapping is an owner decision.

## Evidence dependencies and ownership

| Evidence / decision | Owner | Required exact input | Current state |
|---|---|---|---|
| `PQ02-EV-PACKAGE-BYTES`, `PQ02-EV-REGISTRY-REFS`, `PQ02-EV-SIGNER-REFERENCE` | Authority/schema registry owner | Frozen canonical signed package/registry bytes, length/SHA, signer role/key reference and trust chain, supported schema/version | Absent; `EvidenceUnavailable` |
| `PQ02-EV-DEPLOYMENT-REVISION` | Deployment/controller | Approved endpoint identity, audience/scope, deployment revision, selected server certificate reference and generation binding | Absent; `Blocked` |
| `PQ02-EV-DER-PINS` | CA/endpoint owner | Independently delivered client and server leaf DER references/bytes, exact length/SHA, endpoint, chain/EKU/SAN and generation mapping | Absent; `EvidenceUnavailable` |
| `PQ02-EV-INDEPENDENT-PINS` | Named pin issuer + independent verifier | Source role/custody, independent channel, exact pin-source length/SHA, correlation to approved deployment/generation; not a handshake-derived value | Absent; `EvidenceUnavailable` |
| `PQ02-EV-REVOCATION-FRESHNESS` | CA/revocation owner + Deployment | Authenticated source/result, credential and generation identity, `checkedAt`, trusted time and owner-approved freshness window | Absent; window unanswered; `EvidenceUnavailable` |
| `PQ02-EV-LIVE-CONTEXT` | Host/launcher; Studio reader receives/checks | Original invocation/attempt/challenge and approved audience/scope/generation/pin-set binding for the same live TLS session | Absent; `EvidenceUnavailable` |
| G3 client-side server pin reader | Host TLS client/launcher owner; Studio identifies server endpoint ownership | Named validation callback/path, current source revision, exact remote server leaf DER obtained from that handshake and equality/refusal trace against the approved expected pin | Path and evidence not identified; `NotRun` |
| G3 server-side client pin check | Studio Integration reader | Existing independently supplied expected client leaf DER pin and exact connecting client DER comparison | Static behavior documented; no live credential/pin package or handshake evidence |
| `PQ02-EV-SAME-ATTEMPT-RECEIPT` | Independent verifier; Host/Studio provide source receipt | Immutable original-attempt receipt binding deployment/generation, challenge, client/server pin references, outcomes and publication state under an approved receipt contract | Absent; durable Consume/ACK evidence ID is still unresolved |

## Status, limits and next pool

This proposal is `Proposed`; live pin acceptance is `Blocked` / `EvidenceUnavailable` / `NotRun`. It separates the missing Host-side reader mapping from absent external pin bytes, credentials and revocation evidence. The latest handoffs confirm that approved pins, credentials, live ExpectedContext and a same-attempt sample remain external dependencies; handoff text is contextual, not a pin source.

Read-only inputs were inspected with `git rev-parse HEAD`, `git status --short`, `Get-Content` and scoped `rg`. No tests, restore, build, runtime, live TLS session or source edit was performed. WinUI and its transitive graph were not inspected.

**Blockers:** name the Host TLS client/certificate-validation owner and exact current reader path; provide signed/frozen PQ-02 package and independently sourced server/client DER references; bind the actual server leaf and Studio client leaf to the same approved endpoint/generation/scope; approve trusted-clock and revocation freshness semantics; obtain permitted same-attempt handshake evidence. Keep writer disabled.

**Next pool:** Authority/schema and Deployment bind endpoint/audience/generation to the frozen package; CA/endpoint and independent pin issuer supply exact pin/custody/revocation evidence; Host + Studio identify and statically review both TLS certificate checks; then run only an owner-authorized same-attempt reader exercise after credentials/pins are approved and task permissions allow it. PQ-17/20 verifier maps receipts only after the reader outcome boundary is defined.
