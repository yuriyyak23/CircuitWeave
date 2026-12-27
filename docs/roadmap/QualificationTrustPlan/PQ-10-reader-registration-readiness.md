# PQ-10 · reader-registration readiness summary v1

**ID:** `PQ-10-reader-registration-readiness-v1`  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`  
**Scope:** static readiness review for OP-01…OP-12. No signed package, adapter, live trace or G2 verdict is created by this summary.

## Static contract checks

The following are document-level checks that can be reviewed before live qualification:

| Area | Required condition | Current result |
|---|---|---|
| Contract identity | PQ-10 v1.1 bytes, schema and digest are fixed | `Defined; owner approval missing` |
| Owner decision | Canonical decision shape and signature field are defined | `Unsigned` |
| Coverage | Required G2 classes and pre-attempt exclusions are listed | `Defined; profile approval missing` |
| Limits | Event, byte, process, analyzer, callback and artifact caps are bounded | `Defined; limits approval missing` |
| Unavailable taxonomy | Reasons map fail-closed to `EvidenceUnavailable`/refusal | `Defined; taxonomy approval missing` |
| Ordered digest | Canonical bytes, ordinal chain, raw length/SHA and closure fields are specified | `Defined; owner vector missing` |
| Key custody | Key ID, custody reference, public key and rotation owner are required | `Defined; custody evidence missing` |
| Revocation | Lookup source, response bytes/digest and lookup time are required | `Defined; lookup evidence missing` |
| Same-attempt binding | ExpectedContext issuer and full identity/pin fields are required | `Defined; issuer evidence missing` |
| Promotion states | ReaderReviewable, AcceptedForReaderRegistration and AcceptedForG2CrossCheck are distinct | `Defined` |

Static checks cannot authorize a live observer, prove G1, prove G2 or activate a writer.

## Live G1/G2 dependencies

The following remain external runtime inputs:

1. Signed owner decision over exact contract bytes and approved owner key.
2. Approved G1 deployment/controller tuple with lease, scope, expiry and independent expected pins.
3. Observer deployment and source-pinned adapter identity/version/configuration.
4. Independent key custody and current revocation lookup.
5. Independently issued ExpectedContext binding invocation/challenge/attempt, compiler input and SDK/root/HB/Core/runtime pins.
6. One original same-attempt observer trace, started before evaluator/Csc and closed after all child processes terminate.

## Terminal refusal rules

Any stale expiry, revoked key/tuple, missing or mismatched digest, absent signature, unresolved custody, late observer start, PID reuse, missing process key, unordered/truncated trace, unexplained gap, nonzero loss, unavailable required event, wrong attempt or unsigned closure is terminal for that package/attempt. It yields `Blocked`/`EvidenceUnavailable`; a second attempt, producer output, local hash or later profile edit cannot repair it. Only a pre-approved out-of-scope class bound into the G1 configuration may be excluded.

## OP-11 trace closure gate

OP-11 passes only when the receipt is observer-signed and binds the same contract/package manifest, G1 tuple, observer deployment/adapter, invocation/challenge/attempt, compiler-input digest, SDK/root/HB/Core/runtime pins, ordered trace digest, raw length/SHA, zero loss/gap and authenticated closure. `PendingRuntimeTrace` is not a pass and does not imply G2.

## Readiness conclusion

Current readiness is `Proposed`/`Blocked`: static contract artifacts are prepared, but owner signature, G1 tuple, independent pins, observer/key evidence, ExpectedContext issuer and OP-11 receipt are absent. The nearest checkable result is a signed owner package that passes OP-01…OP-10; only then may Core register the reader and await OP-11 for an original-attempt cross-check.
