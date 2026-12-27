# PQ-10 · owner-review packet v1.1

**Packet ID:** `PQ-10-owner-review-v1.1`  
**Contract under review:** `PQ-10-observer-coverage-v1.1`  
**Owner:** HB governance + named independent observer; Core reader/cross-check  
**Review status:** `Proposed` / `Blocked` / `EvidenceUnavailable`  
**Rule:** this packet records approval inputs only. It creates no observer adapter, trace, authority, credentials, signature or G2 verdict. Without an owner signature the contract remains `Proposed`.

## Approval checklist

The owner must mark each row `Approved`, `Rejected` or `NeedsChange`, identify the approving role, and bind the decision to the contract digest and G1 tuple. A blank or unsigned row is not approval.

| Gate | Decision required | Evidence to attach | Owner / signer | State |
|---|---|---|---|---|
| Contract identity | Confirm contract ID, v1.1 appendix, canonicalization profile and digest | Contract raw length/SHA-256 and schema ID | HB governance + independent observer | `NeedsChange` |
| Coverage | Approve required G2 classes: process lifecycle; resolver/environment; input reads; analyzer loads; generated output; callback Enter/Return; cache reuse; trace controls | Versioned coverage profile with per-class observable fields and out-of-scope declarations | HB governance | `NeedsChange` |
| Limits | Approve 1,000,000 events; 64 MiB raw stream; 1 MiB/event; 8,192 process keys; 65,536 input reads; 65,536 generated outputs; 16,384 analyzer loads; 1,024 callback families; 256 MiB referenced artifacts; receipt/pre-allocation bounds | Signed limits table and overflow/refusal policy | HB governance + deployment | `NeedsChange` |
| Unavailable taxonomy | Approve reason codes: `api-unavailable`, `adapter-not-loaded`, `permission-denied`, `unsupported-runtime`, `source-not-exposed`, `process-key-unavailable`, `budget-exhausted`, `observer-fault` | Reason-code registry, affected range and closure impact | Independent observer | `NeedsChange` |
| Out-of-scope boundary | Confirm exclusions are declared before the attempt and bound to G1 tuple/config; discovered unavailability remains `EvidenceUnavailable` | Signed coverage profile and exclusion list | HB governance + verifier | `NeedsChange` |
| Ordered digest | Approve sorted-property canonical JSON, preserved array order, no duplicates, `recordBytes || LF`, contiguous ordinals and chained `previousDigest` | Canonicalization test vector supplied by owner (not executed here) | Independent observer | `NeedsChange` |
| Loss/gap semantics | Approve zero-loss requirement, contiguous ordinal requirement, silent-drop refusal, truncation/late-start/PID-reuse refusal | Signed loss and closure policy | Independent observer | `NeedsChange` |
| Observer signing identity | Name deployment, key ID, signature algorithm, rotation/revocation source and independent verification path | Approved public key/certificate reference; private key is never placed in this packet | Deployment/security owner | `NeedsChange` |
| Same-attempt binding | Confirm binding of invocation/challenge/attempt, compiler input, SDK/root, HB/Core/runtime pins, process keys and G1 tuple | Independently issued ExpectedContext and binding schema | G1 controller + Core verifier | `NeedsChange` |
| Closure receipt | Confirm signed receipt fields: digest, raw length/SHA, loss/gap counters, closure state, IDs, adapter version, key ID and signature | Receipt schema and signer policy | Independent observer | `NeedsChange` |
| Refusal result | Confirm `Missing`, `Unavailable`, `Mismatched`, gap/loss or failed signature yields `EvidenceUnavailable`; only fully matched required classes can pass | Signed result vocabulary and refusal matrix | Core verifier + HB governance | `NeedsChange` |

## Required owner decision package

The approval package must contain, at minimum:

1. Contract raw bytes, SHA-256, schema/version and the signed decision over that exact digest.
2. The approved G1 deployment/controller tuple ID, expiry, signer identity and independent expected pins.
3. The versioned coverage/limits profile, including any pre-approved out-of-scope classes.
4. Observer deployment identity, adapter version, signing key ID, signature algorithm and revocation source.
5. Same-attempt binding schema and the owner of independently issued `ExpectedContext`.
6. Refusal and closure policy, including loss/gap accounting and receipt verification.

The package must not include a live trace or claim a G2 result. Those are subsequent inputs after `ReaderReady`.

## Approval record template

```text
packetId=PQ-10-owner-review-v1.1
contractId=PQ-10-observer-coverage-v1.1
contractSha256=<owner-computed digest>
g1TupleId=<approved tuple or EMPTY_PENDING>
coverageProfileSha256=<signed profile digest>
limitsProfileSha256=<signed limits digest>
unavailableTaxonomySha256=<signed taxonomy digest>
observerDeploymentId=<approved deployment identity>
observerAdapterVersion=<approved adapter/version>
observerKeyId=<approved key reference>
sameAttemptBindingVersion=<approved binding schema>
decision=Approved|Rejected|NeedsChange
signedBy=<owner identity>
signature=<signature over canonical decision bytes>
decisionTimeUtc=<timestamp>
```

`decision=Approved` is effective only when the signature verifies against the approved owner key and all required package references resolve. `Rejected`, `NeedsChange`, missing signature, unresolved key or expired tuple leaves the contract `Proposed`/`Blocked`; it cannot advance to `ReaderReady`.

## Current unresolved inputs and next result

No signed owner decision, approved G1 tuple, independent expected pins, observer signing identity, approved coverage profile or same-attempt binding is present in the reviewed workspace. No adapter or trace was created. The nearest checkable result is an owner-signed decision package whose digest matches this contract; after that, Core can perform reader registration review and only then consider a live same-attempt trace.
