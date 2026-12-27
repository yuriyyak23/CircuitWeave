# PQ-17/20 · fixture intake handoff template

**Status:** `Proposed` / `Blocked`. Blank handoff template for an independent verifier. Do not populate with invented identifiers, bytes, signatures, keys or verdicts.

## Handoff metadata

```text
handoffId: <external UUID>
owner: <named external owner>
verifier: <named independent verifier>
receivedAt: <RFC3339>
schema: pq-scoped-verdict/v1
bundleDigest: <external SHA-256>
bundleByteLength: <external integer>
inventoryVersion: <external version>
status: Proposed
```

## Immutable raw-byte inventory

Record one row for every supplied byte artifact before parsing. The verifier stores the original bytes read-only and compares the recorded length and SHA-256 before use.

| itemId | role | source/owner | path or transport ref | byteLength | sha256 | media/schema | receivedAt | verified |
|---|---|---|---|---:|---|---|---|---|
| `<external>` | `valid-receipt` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `Pending` |
| `<external>` | `invalid-receipt` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `Pending` |
| `<external>` | `verdict-envelope` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `Pending` |
| `<external>` | `scope-attempt-manifest` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `Pending` |
| `<external>` | `revocation-record` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `<external>` | `Pending` |

Missing, unreadable, length-mismatched or hash-mismatched rows are `EvidenceUnavailable`/`Blocked`; do not replace them silently.

## Immutable transfer manifest checklist

The transfer manifest is a separate immutable record over the inventory. It is accepted only when every required reference is present and the manifest digest is computed over the exact canonical manifest bytes.

```text
manifestId: <external UUID>
manifestVersion: <external version>
manifestDigest: <external SHA-256>
inventoryDigest: <must equal canonical inventory digest>
sourceOwner: <external>
receivingVerifier: <external>
transferStartedAt: <RFC3339 external>
transferCompletedAt: <RFC3339 external>
rawBytesReadOnly: <external attestation; do not infer>
allLengthsVerified: Pending
allDigestsVerified: Pending
allReferencesResolved: Pending
scopeAttemptTupleVerified: Pending
status: Blocked
```

Checklist before any reader call:

- [ ] Every inventory `itemId` is unique and appears exactly once in the transfer manifest.
- [ ] Valid and invalid receipt item references resolve to immutable inventory rows.
- [ ] Every negative case has a unique `mutationId`, parent receipt reference and one mutation category.
- [ ] Signer, verifier, trust-root and revocation references resolve to supplied inventory items or approved external references.
- [ ] The manifest records the exact `subjectDigest`, `policyDigest`, `scopeDigest`, `attemptId`, `invocationId`, `claimId` and `challenge` tuple.
- [ ] Valid receipt, invalid receipt parent, evidence rows and scope-attempt manifest agree on the tuple byte-for-byte.
- [ ] Expected refusal code is recorded before observation; `observedCode` remains `NotRun` until a real reader run.
- [ ] Any unresolved, substituted, regenerated or locally re-signed item sets the manifest to `Blocked`.

### Scope/attempt tuple

```text
subjectDigest: <external SHA-256>
candidateDigest: <external SHA-256>
manifestDigest: <external SHA-256>
snapshotDigest: <external SHA-256>
inputDigest: <external SHA-256>
policyDigest: <external SHA-256>
scopeDigest: <external SHA-256>
attemptId: <external UUID>
invocationId: <external UUID>
claimId: <external UUID>
challenge: <external nonce/challenge>
tupleStatus: Pending
```

The tuple is a join key, not a value the verifier may derive from a different attempt. A mismatch is `ScopeBindingMismatch` or `SameAttemptMismatch`; the transfer is rejected before evidence admission.

## Valid/invalid receipt pair

The pair must name the same subject and original attempt. The invalid receipt is a separately supplied byte artifact with one declared mutation and must not be re-signed locally.

```text
validReceiptItemId: <inventory item>
validReceiptId: <external>
validReceiptDigest: <external SHA-256>
invalidReceiptItemId: <inventory item>
invalidReceiptId: <external>
invalidReceiptDigest: <external SHA-256>
parentReceiptDigest: <must equal validReceiptDigest>
attemptId: <external>
invocationId: <external>
claimId: <external>
challenge: <external>
subjectDigest: <external SHA-256>
policyDigest: <external SHA-256>
scopeDigest: <external SHA-256>
pairRelation: <same-subject-one-declared-mutation>
```

## Mutation manifest

One mutation category is allowed per negative case. Record expected and observed values separately.

| mutationId | caseId | parentItemId | mutationCategory | changed field/bytes | expectedCode | observedCode | outcome |
|---|---|---|---|---|---|---|
| `<external>` | `<external>` | `<external>` | `MissingEvidence|Expiry|Revocation|ScopeMismatch|AttemptMismatch|NonceReplay|UnknownStatus|ReceiptMismatch|PinMismatch|Structural|Bounds` | `<external>` | `<external>` | `NotRun` | `Pending` |

Expected code vocabulary is defined by the verifier checklist and includes transfer-preflight codes `InventoryDigestMismatch`, `ReferenceClosureFailure`, `MutationIdDuplicate`, `MutationAttributionInvalid`, `RevocationUnavailable`, `RevocationStale`, `ExpectedCodeMissing`, and `UnknownReasonCode`, plus reader codes `MissingRequiredEvidence`, `IncompleteRequiredRow`, `ScopeExpired`, `SignerExpired`, `SignerRevoked`, `VerifierRevoked`, `ScopeBindingMismatch`, `SameAttemptMismatch`, `NonceReplay`, `UnknownStatus`, `UnknownOrDuplicateField`, `NonCanonicalBytes`, `UntrustedSigner`, `ReceiptBindingMismatch`, `AppliedPinMismatch`, and `BoundExceeded`.

## Trusted key and revocation references

```text
verifierIdentity: <external>
verifierKeyId: <external>
verifierKeyRef: <external inventory item or approved URI>
signerIdentity: <external>
signerKeyId: <external>
signerKeyRef: <external inventory item or approved URI>
algorithm: <approved external value>
trustRootRef: <external>
revocationSourceRef: <external>
revocationRecordId: <external>
lookupAt: <RFC3339 external>
freshnessLimit: <external duration>
lookupResult: NotRun
failClosedOnUnavailable: <approved external value>
```

The verifier must not accept a self-declared key, fabricate a trust root, or treat an unavailable revocation lookup as `Passed`.

## Handoff decision

```text
rawInventory: Pending
validReceipt: Pending
invalidReceipt: Pending
mutationManifest: Pending
trustedKeys: Pending
revocationLookup: NotRun
readerExecution: NotRun
writerActivation: NotRun
verdictIssuance: NotRun
status: Blocked
blocker: Missing externally supplied fixture bundle and trust inputs
nextInput: Complete independently sourced bundle with valid/invalid receipt pair
```

This template itself is not evidence. The current external blocker is the absence of the complete immutable inventory, receipt pair, trusted key references, revocation source and same-attempt subject. No fixture, signature, verdict, test, restore or runtime action was performed.


Transfer-manifest review must follow [PQ-17/20 transfer-manifest review checklist](PQ-17-20-transfer-manifest-review-checklist.md) and fail before receipt parsing or any writer/CAS action.

