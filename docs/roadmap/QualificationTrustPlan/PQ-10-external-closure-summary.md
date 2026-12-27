# PQ-10 · external G1/G2 closure summary v1

**ID:** `PQ-10-external-closure-summary-v1`  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`  
**Scope:** reader-verifiable closure requirements for one original attempt. This summary creates no observer adapter, trace or signature.

## Reader-verifiable closure fields

The reader must receive exact bytes, lengths, SHA-256, owner and retention location for each field:

- G1 tuple ID/digest, protected revision, SDK/root, HB/Core/runtime pins, allowed paths, principals, signer, lease and expiry.
- Independent expected pins with audience, nonce, invocation/challenge/attempt, request and snapshot identity.
- Observer deployment ID, adapter ID/version, configuration digest, observer key ID, signature algorithm and revocation source.
- ExpectedContext issuer and binding digest covering invocation/challenge/attempt, compiler input, SDK/root/HB/Core/runtime and process identity.
- Ordered trace digest, canonicalization profile, first/last ordinal, event count, raw trace length/SHA-256 and closure state.
- Loss/gap counters, unavailable declarations, process lifecycle closure and child termination evidence.

## External observer deliverables

The independent observer must deliver a bounded ordered trace, signed closure receipt, process keys and lifecycle, resolver/environment and input reads, analyzer loads, generated output, callback Enter/Return or explicit unavailable records, cache reuse, negative probes, Update/Remove, signed package loads and responses. Observation starts before evaluator/Csc creation and closes only after all children terminate.

## Deployment/controller deliverables

Deployment/controller must deliver the signed G1 tuple, independent expected pins, lease/revocation status, approved coverage/limits/taxonomy profile, observer deployment and key custody references, and the independent ExpectedContext issuer. Changes to any pin, SDK/root, binary, scope, lease or observer identity require a new tuple and decision package.

## Exact closure and refusal

Closure passes only when ordinals are contiguous, loss is zero, no gap or truncation exists, process keys are unambiguous, all required events are matched or pre-approved out-of-scope, raw length/SHA and ordered digest agree, and the observer signature verifies against a non-revoked key. Missing, stale, unavailable-required, mismatched, unsigned or post-closure evidence is terminal `Blocked`/`EvidenceUnavailable`. A second attempt, producer output, local hash or later profile edit cannot repair the original attempt.

## Current state

No signed G1 tuple, independent pins, observer deliverables, ExpectedContext issuer or OP-11 receipt is present. The closure package remains `Proposed`/`Blocked`; the next checkable result is the external signed G1 package followed by one reader-verifiable same-attempt closure receipt.
