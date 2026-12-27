# PQ-10 · OP-01…OP-12 evidence acceptance worksheet v1

**Worksheet ID:** `PQ-10-evidence-worksheet-v1`  
**Package:** `PQ-10-owner-decision-v1`  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`  
**Use:** bounded review preparation only. This worksheet does not sign, accept or promote any package and does not create an adapter or trace.

| OP | Exact input ID | Expected status before evidence | Refusal reason if absent/mismatch | Promotion gate |
|---|---|---|---|---|
| OP-01 | `contract.bytes.v1.1` + `contractSha256` | `Pending` | Contract bytes unavailable or digest mismatch | Required for any decision review |
| OP-02 | `owner.decision.canonical.v1` + `ownerSignature` | `Pending` | Signature absent, invalid, expired, revoked or wrong owner key | Required for `AcceptedForReaderRegistration` |
| OP-03 | `owner.scope.v1` + `policyVersion` | `Pending` | Owner role/scope unknown or expired | Required for `AcceptedForReaderRegistration` |
| OP-04 | `g1.deployment-controller-tuple.v1` + tuple digest/signatures | `Pending` | Tuple missing, unsigned, expired or scope/pin mismatch | Required for `AcceptedForReaderRegistration` |
| OP-05 | `g1.independent-expected-pins.v1` | `Pending` | Pins absent, producer-derived or inconsistent | Required for `AcceptedForReaderRegistration` |
| OP-06 | `observer.deployment-adapter-profile.v1` | `Pending` | Adapter/deployment identity or configuration digest unknown | Required for `AcceptedForReaderRegistration` |
| OP-07 | `observer.coverage-limits-taxonomy.v1` | `Pending` | Profile missing, incompatible or has unapproved exclusions | Required for `AcceptedForReaderRegistration` |
| OP-08 | `observer.owner-key-custody.v1` | `Pending` | Custody reference or public-key digest unresolved; private key exposed | Required for `AcceptedForReaderRegistration` |
| OP-09 | `observer.revocation-lookup.v1` | `Pending` | Lookup missing/stale/unverifiable or key/tuple revoked | Required for `AcceptedForReaderRegistration` |
| OP-10 | `expected-context.issuer-binding.v1` | `Pending` | Issuer absent or binding omits attempt/input/runtime identity | Required for `AcceptedForReaderRegistration` |
| OP-11 | `observer.same-attempt-trace-receipt.v1` | `PendingRuntimeTrace` | Receipt absent, wrong attempt, digest mismatch, loss/gap or unsigned closure | Required for `AcceptedForG2CrossCheck` |
| OP-12 | `owner-package.manifest.v1` | `Pending` | Artifact unlisted, duplicate, mutable or digest mismatch | Required for package handoff completeness |

## Worksheet rules

Each row must record exact byte length, SHA-256, source owner, retention location, observed-at time and reviewer. `Pending` is not pass. `Unavailable` is preserved as a refusal reason and cannot be promoted by a second attempt or producer claim. OP-11 remains `PendingRuntimeTrace` even after OP-01…OP-10 pass; reader registration does not imply G2 evidence.

Promotion is monotonic and fail-closed:

- `Proposed` → `ReaderReviewable` only when OP-01, OP-02, OP-03, OP-04, OP-05, OP-06, OP-07, OP-08, OP-09, OP-10 and OP-12 are `Pass`.
- `ReaderReviewable` → `AcceptedForReaderRegistration` requires the same rows plus verified owner signature and key/revocation checks; it still excludes trace acceptance and writer activation.
- `AcceptedForReaderRegistration` → `AcceptedForG2CrossCheck` requires OP-11 `Pass` on one original same-attempt trace and all identity/digest checks.
- Any required `Fail`, `Unavailable`, stale expiry or signature failure returns `Blocked`/`EvidenceUnavailable` and records the exact input ID and reason.

Current workspace state: all rows are `Pending` or `PendingRuntimeTrace`; no signed package, G1 tuple, independent pins, approved observer profile, key custody/revocation evidence, ExpectedContext issuer or trace receipt is present.

## Correction appendix · promotion, staleness and receipt binding

Review against `PQ-10-owner-decision-v1`, PQ-09 and G1/G2 requirements found these clarifications:

1. **Signature gate is singular.** OP-02 is the only owner-signature gate; `AcceptedForReaderRegistration` requires OP-02 `Pass` plus OP-01, OP-03…OP-10 and OP-12. The phrase “plus verified owner signature” is an assertion of OP-02, not an extra hidden gate.
2. **Stale evidence is terminal for that package.** Any artifact whose expiry, revocation lookup freshness, tuple lease, owner scope or profile validity is stale becomes `Fail/Stale`, even if its digest still matches. It requires a newly issued package or refreshed evidence with a new decision digest; a second attempt cannot repair it.
3. **Trace receipt binding is exact.** OP-11 must bind the same contract/package manifest digest, G1 tuple ID/digest, observer deployment/adapter version, invocation/challenge/attempt, compiler-input digest, SDK/root/HB/Core/runtime pins, ordered trace digest, raw length/SHA, zero loss/gap and authenticated closure. A receipt that binds only attempt ID is `Mismatched`.
4. **Promotion is separated.** `ReaderReviewable` is a document completeness state. `AcceptedForReaderRegistration` requires verified signature/key/revocation and all pre-trace rows, but never implies a live observer or G2. `AcceptedForG2CrossCheck` is possible only after OP-11 passes for the original attempt; otherwise status remains `PendingRuntimeTrace`/`Blocked`.
5. **Unavailable is preserved.** An unavailable required input is not converted to out-of-scope by later profile edits. Only an exclusion approved before the attempt and bound into G1 may be `OutOfScope`.

No package, signature, adapter or trace was created. These are document corrections only.
