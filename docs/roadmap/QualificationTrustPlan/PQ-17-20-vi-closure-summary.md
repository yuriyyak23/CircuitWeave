# PQ-17/20 · VI-01–VI-10 closure summary

**Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; execution `NotRun`. This is a document closure of the intake contract, not qualification evidence or a verdict.

## Reader-checkable preflight

| ID | Preflight assertion | Reader check | Required state |
|---|---|---|---|
| VI-01 | Manifest is canonical and includes inventory digest | Re-encode canonical bytes; compare length and SHA-256 | `Pending` |
| VI-02 | Raw inventory is immutable and read-only | Re-hash every original item and compare recorded length | `Pending` |
| VI-03 | All references close exactly once | Resolve receipts, mutation parents, keys and revocation refs | `Pending` |
| VI-04 | Valid receipt binds complete subject and attempt | Verify signature and full subject/policy/scope tuple | `Pending` |
| VI-05 | Invalid receipt is a separate one-mutation pair member | Verify parent digest and declared mutation | `Pending` |
| VI-06 | Mutation IDs and categories are unique | Reject duplicate IDs or multi-mutation attribution | `Pending` |
| VI-07 | Keys and trust root are approved | Resolve identity, algorithm and trusted key references | `Pending` |
| VI-08 | Revocation state is fresh and fail-closed | Verify source, digest, time and freshness bound | `Pending` |
| VI-09 | Scope/attempt tuple is byte-identical | Compare all subject, policy, scope and correlation fields | `Pending` |
| VI-10 | Refusal vocabulary is declared in advance | Match each case to one known expected code | `Pending` |

## Final refusal gate

If any VI-01–VI-10 assertion is missing, stale, unresolved, mismatched or unverifiable, the verifier must return `Blocked`/`EvidenceUnavailable` before receipt parsing or evidence admission. No writer, authority, CAS, retry or cleanup may start. The original bytes and the failed reason code remain retained. A preflight pass permits only bounded reader execution and cannot produce `Passed` without complete same-attempt evidence.

## Exact missing external artifacts

1. Canonical transfer manifest with `manifestDigest`, `inventoryDigest`, version and canonicalization rules.
2. Immutable raw-byte inventory with item IDs, roles, lengths, SHA-256 and read-only source bytes.
3. Reference-closure map for receipts, scope-attempt manifest, mutation parents, key references and revocation records.
4. Independently signed valid receipt and separately supplied invalid receipt pair for one subject/attempt.
5. Mutation artifacts with unique IDs, one category each, parent digest and expected refusal code.
6. Approved verifier/signer keys, algorithms and trust-root references.
7. Revocation source/record with lookup timestamp and freshness policy.
8. Complete same-attempt tuple: subject/candidate/manifest/snapshot/input, policy/scope, attempt/invocation/claim/challenge.
9. External mapping of every negative case to the expected refusal vocabulary.

No listed artifact is present in the current evidence scope. This closure summary does not fabricate any value or upgrade any status.

