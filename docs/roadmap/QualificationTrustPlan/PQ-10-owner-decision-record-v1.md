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
