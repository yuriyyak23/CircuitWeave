# PQ-10 · owner-decision record template v1

**Record ID:** `PQ-10-owner-decision-v1`  
**Contract:** `PQ-10-observer-coverage-v1.1`  
**Purpose:** unsigned template for the owner decision package. This file is not an approval, credential, observer receipt, adapter, trace or G2 verdict.

## Decision envelope

```text
recordSchema=circuitweave.pq10.owner-decision/v1
recordId=<unique record identifier>
contractId=PQ-10-observer-coverage-v1.1
contractSha256=<SHA-256 of exact contract bytes>
ownerRole=HB-governance|deployment|independent-observer|Core-verifier
approvingOwnerId=<approved owner identity>
approvingOwnerDisplayName=<display name, if policy permits>
decision=Approved|Rejected|NeedsChange
issuedAtUtc=<UTC timestamp>
expiresAtUtc=<UTC timestamp or EMPTY>
policyVersion=<owner policy/version>
g1TupleId=<approved G1 tuple reference>
g1TupleSha256=<SHA-256 of exact tuple bytes>
coverageProfileVersion=<version>
coverageProfileSha256=<SHA-256 of exact coverage profile bytes>
limitsProfileVersion=<version>
limitsProfileSha256=<SHA-256 of exact limits profile bytes>
unavailableTaxonomyVersion=<version>
unavailableTaxonomySha256=<SHA-256 of exact taxonomy bytes>
observerDeploymentId=<approved observer deployment identity>
observerAdapterId=<approved adapter identity>
observerAdapterVersion=<approved adapter version>
observerKeyId=<approved signing key reference>
observerSignatureAlgorithm=<approved signature algorithm>
observerRevocationSource=<approved revocation/status source>
sameAttemptBindingVersion=<approved binding schema>
sameAttemptBindingSha256=<SHA-256 of exact binding schema bytes>
expectedContextIssuer=<independent issuer of ExpectedContext>
refusalPolicyVersion=<approved refusal/closure policy version>
refusalPolicySha256=<SHA-256 of exact refusal policy bytes>
signatureAlgorithm=<owner decision signature algorithm>
signature=<OWNER SIGNATURE OVER CANONICAL DECISION BYTES>
```

## Canonical decision bytes

The owner signs the canonical UTF-8 JSON projection of the envelope, excluding the `signature` field until signing. Property names are lexicographically sorted, arrays retain declared order, duplicate properties are refused, insignificant whitespace is omitted, and the canonicalization profile is included in `policyVersion`. The signature covers every identity, version, digest, expiry and decision field. A detached signature without the exact contract digest and referenced profile digests is invalid.

## Required approval assertions

The signed decision must explicitly assert all of the following:

1. `contractSha256` was computed over the exact reviewed `PQ-10-observer-coverage-v1.1` bytes.
2. The G1 tuple reference and independent expected pins are approved for the named scope and expiry.
3. Coverage and limits versions are approved together; any out-of-scope class is declared before an attempt.
4. The unavailable taxonomy maps every reason to `EvidenceUnavailable` or refusal and cannot upgrade missing observation.
5. The observer deployment/key identity and revocation source are independently verifiable.
6. Same-attempt binding covers invocation, challenge, attempt, compiler input, SDK/root, HB/Core/runtime pins and process identity.
7. Closure requires the observer-signed receipt and zero loss/gap for a complete G2 trace.

## Fail-closed validation

A reader must refuse the decision as `UnsignedOrInvalid` when `signature` is absent, empty, unverifiable, expired, revoked or made by an unapproved owner; when the contract digest differs; when any referenced profile/tuple/binding digest is absent, unreadable or mismatched; when the G1 tuple or owner scope is expired; when the observer key identity or algorithm is missing; or when canonical bytes cannot be reconstructed exactly. Refusal preserves the record and reason but grants no `ReaderReady`, `WriterReady`, authority, adapter activation or G2 status.

A syntactically valid unsigned template has status `Proposed` only. `Approved` is valid only after signature verification against the approved owner key and successful resolution of all referenced digests. `Rejected`, `NeedsChange`, `UnsignedOrInvalid` and `EvidenceUnavailable` remain blocked states.

## External dependency

This template requires an external signed owner decision package: approved owner key and revocation source, approved G1 deployment/controller tuple, independent expected pins, versioned coverage/limits/taxonomy profiles, observer deployment and key identity, and same-attempt binding/ExpectedContext issuer. None is supplied here; no signature is generated.

## Approved signature-package handoff checklist

This checklist is completed by the approving owner and package custodian before any reader registration. Every `Present` item must include exact bytes, byte length, SHA-256, source/owner and retention location. `Pending`, `Missing`, stale or unsigned evidence leaves the package `Blocked` and the decision `Proposed`.

| Item | Required handoff evidence | Verification | State |
|---|---|---|---|
| Contract | Exact reviewed contract bytes, length, `contractSha256`, schema/version | Re-read bytes and recompute digest | `Pending` |
| Decision | Canonical decision bytes, length, digest, owner signature and signature algorithm | Verify signature against approved owner key | `Pending` |
| Owner authority | Owner identity, role, approval scope and expiry | Match role to policy and tuple scope | `Pending` |
| Key custody | Key ID, custody/provider reference, public-key or certificate bytes and rotation owner; no private key in workspace | Resolve approved custody reference and public-key digest | `Pending` |
| Revocation | Revocation source/reference, lookup time, response bytes, response digest and status | Independently verify key and tuple were active at decision time | `Pending` |
| G1 tuple | Deployment/controller tuple bytes, ID, length, digest, expiry and signer references | Verify tuple signature and exact scope/pins | `Pending` |
| Expected pins | Independently issued SDK/root, HB/Core/runtime, request/input and scope pins | Compare to G1 tuple and binding schema | `Pending` |
| Observer identity | Deployment ID, adapter ID/version, configuration digest and process-collection method | Match approved coverage profile | `Pending` |
| Coverage profile | Versioned required classes, fields and pre-attempt out-of-scope declarations | Verify profile digest and owner approval | `Pending` |
| Limits profile | Versioned event/byte/process/artifact caps and overflow refusal policy | Verify profile digest and compatibility with coverage | `Pending` |
| Unavailable taxonomy | Versioned reason registry and `EvidenceUnavailable` mapping | Verify every reason has closure impact/refusal semantics | `Pending` |
| Same-attempt binding | Binding schema, `ExpectedContext` issuer, invocation/challenge/attempt and compiler-input fields | Verify binding digest and independent issuer | `Pending` |
| Trace receipt | Same-attempt observer receipt with ordered digest, raw length/SHA, loss/gap counters, closure state and observer signature | Verify receipt only after ReaderReady; no receipt may be fabricated here | `Pending` |

### Package handoff decision

The custodian records package manifest bytes, length and SHA-256, then signs a handoff acknowledgment over the manifest digest. The acknowledgment names the custodian, receiving verifier, transfer time, retention location, and every missing item. A package with no verified owner signature, unresolved key custody, failed revocation lookup, mismatched G1/pins, missing adapter identity, incomplete coverage/limits profile or absent same-attempt trace receipt remains `Proposed`/`Blocked`; it cannot become `ReaderReady` or authorize writer activation.

The trace receipt is a later runtime input. This template does not create, sign, inspect or claim a trace, observer adapter or G2 result.

## Bounded owner-package acceptance matrix v1

The verifier evaluates this matrix against one immutable package manifest. Each row is `Pass`, `Fail` or `Unavailable`; no inferred success is allowed. `Fail` or `Unavailable` on a required row yields `Blocked` and preserves the exact reason.

| ID | Required binding | Acceptance check | Refusal condition |
|---|---|---|---|
| OP-01 | Contract digest | Exact contract bytes re-read; length and SHA-256 equal `contractSha256`; schema is v1.1 | Missing/mismatched bytes or unsupported schema |
| OP-02 | Owner signature | Canonical decision bytes reconstructed; signature verifies under approved owner key and algorithm | Missing, invalid, expired, revoked or unapproved signature |
| OP-03 | Owner scope | Owner role, approval scope, issued/expiry times and policy version are valid for PQ-10 | Unknown role, expired scope or policy mismatch |
| OP-04 | G1 tuple | Exact tuple bytes/digest, signer, scope, lease and expiry verify independently | Missing/unsigned tuple, changed digest, expired lease or scope mismatch |
| OP-05 | Independent pins | Expected SDK/root, HB/Core/runtime, request/input and scope pins are independently issued and match G1 | Producer-only pins, absent pin or mismatch |
| OP-06 | Observer profile | Deployment ID, adapter ID/version, configuration digest and process collection method match approved profile | Unknown adapter/deployment or profile mismatch |
| OP-07 | Coverage/limits | Coverage, limits and unavailable-taxonomy digests resolve and are mutually compatible | Missing profile, incompatible versions or unapproved out-of-scope class |
| OP-08 | Key custody | Observer/owner key IDs resolve to approved custody references and public-key digests | Private-key material in package, unresolved custody or key mismatch |
| OP-09 | Revocation | Revocation source response is retained with lookup time and digest; key/tuple active at decision time | Missing, stale, unverifiable or revoked status |
| OP-10 | ExpectedContext issuer | Independent issuer and binding schema are identified; fields cover invocation/challenge/attempt, compiler input and runtime pins | Producer-derived context, absent issuer or incomplete binding |
| OP-11 | Trace receipt | Same-attempt receipt later binds all package IDs/pins and carries ordered digest, raw length/SHA, zero loss/gap, closure and observer signature | Absent receipt, wrong attempt, digest mismatch, loss/gap or unsigned closure |
| OP-12 | Package manifest | Manifest lists every artifact, exact length/SHA, owner, source and retention location | Unlisted artifact, duplicate identity, mutable location or digest mismatch |

### Bounded result

`AcceptedForReaderRegistration` is permitted only when OP-01 through OP-10 pass and OP-11 is explicitly marked `PendingRuntimeTrace`; this state does not claim G2 and does not activate a writer. `AcceptedForG2CrossCheck` additionally requires OP-11 pass on one original same-attempt trace. Any required `Fail` or `Unavailable` returns `Blocked`/`EvidenceUnavailable`. A second attempt, producer output, local hash or unsigned receipt cannot repair a failed row.

The current workspace has no signed owner package, approved key custody/revocation evidence, G1 tuple, independent ExpectedContext issuer or trace receipt. Therefore this matrix is a template only and remains `Proposed`/`Blocked`.
