# UI-RP-01…24 · readiness projection matrix

- **ID:** `UI-RP-readiness-matrix-20261227-01`
- **Owner:** Studio Integration/UIv2, with Host/Core reader inputs
- **Status:** `Proposed / ReaderReady (static) / Blocked (live)`
- **Scope:** document-only projection. No UI, provider, writer, capability or qualification authority is created.
- **Dependency:** [PQ-07/08 reader contract](PQ-07-08-reader-contract.md)

## Projection rules

The UI keeps five independent axes. `Requested` is the user-selected policy and is never evidence. `Applied` is populated only from a same-attempt typed receipt whose invocation, attempt, request, snapshot and policy pins match the Host context. `Readiness` reports the provider observation and missing inputs. `Evidence` reports `CandidateOnly`, `Incomplete`, `EvidenceUnavailable` or verified evidence without promoting it. `Capability` is enabled only when a real provider supplies the complete scope and independent pins; otherwise it is `Off` with a typed reason.

The PQ-07/08 transport reader contributes `ReaderReady (static)` only. It requires TLS 1.3 mTLS, independent client/server DER pin inputs, exact `ExpectedContext`, one-consume semantics and ACK-after-reader-success. It does not create `WriterReady`, `Integrated`, `Approved`, or `Qualified`. The current Studio receiver checks the client leaf DER pin; the independent server-leaf pin remains a deployment input.

## Status vocabulary

| State | Meaning in UIv2 | Capability effect |
|---|---|---|
| `ReaderReady (static)` | Reader/schema and refusal path are available by source review | None; provider is still required |
| `Ready (observed)` | A provider returned a current, scope-matching observation | Still off until the provider is approved for the requested mode |
| `Blocked (live)` | Required provider, credential, pin, lease or authority is absent | Off; preserve requested mode and reason |
| `EvidenceUnavailable` | Evidence was not supplied or cannot be independently checked | Off; never render as Passed |
| `Incomplete` | Candidate or verdict is structurally present but required rows/receipts are missing | Off; preserve missing-evidence details |
| `Refused` | Reader rejected schema, signature, scope, freshness or replay | Off; preserve the typed refusal and original bytes |
| `CandidateOnly` | Artifact/result is inspectable but not independently admitted | Keep visible as candidate; no qualification or capability |
| `NotRun` | No runtime attempt was performed | Keep separate from refusal and from success |

## Matrix

| ID | Requested projection | Applied projection | Readiness / missing evidence | CandidateOnly and capability rule |
|---|---|---|---|---|
| UI-RP-01 | Show selected profile and version | Show profile from the same run receipt, or `NotApplied` | `ReaderReady (static)`; live profile provider missing | Candidate artifacts may display profile metadata; capability off without provider |
| UI-RP-02 | Standard, Extended Local or Strict Independent | Show the mode actually applied; never infer it from request text | Strict provider/issuer absent ⇒ `Blocked (live)` | No automatic Strict→Standard downgrade |
| UI-RP-03 | Local authority and lease intent | Show authority type, lease and generation only when pinned | Live authority/lease input missing | Local history does not enable Strict capability |
| UI-RP-04 | Explicit strict request | Show refusal or exact applied strict mode | `AppliedRunAuthorityUnavailable` / missing provider | Preserve explicit refusal; no hidden fallback |
| UI-RP-05 | mTLS/TLS transport requirement | Show negotiated protocol only from the reader receipt | CA, credentials, client/server DER pins absent | PQ-07 contract is reader-only; capability off |
| UI-RP-06 | Credential reference and fingerprint metadata | Show reference/fingerprint, never secret bytes | Secret-store/OS-backed provider absent | Candidate payload cannot provide credentials |
| UI-RP-07 | CA roots, EKU, SAN and rotation policy | Show the approved generation and current/next pin pair | Approved CA and rotation document absent | Local certificate files are not approval |
| UI-RP-08 | Deployment manifest selector | Show selected manifest digest and validation state | Signed deployment and independent manifest pin absent | Unpinned manifest remains CandidateOnly |
| UI-RP-09 | Independent observer provider | Show observer identity, freshness and scope | Observer adapter, key and same-attempt trace absent | No observer evidence means capability off |
| UI-RP-10 | Runtime identity policy | Show observed runtime/image/tool pins and their source | Independent runtime pins and closure absent | Local hashes are diagnostic only |
| UI-RP-11 | Per-requirement readiness | Show each requirement as available/missing/expired/revoked/incompatible/unverified | Provider must return typed state per requirement | Aggregate readiness never invents missing rows |
| UI-RP-12 | Functional and qualification outcomes | Show compilation, verification, publication and qualification separately | Independent verdict absent | Functional success remains separate from qualification |
| UI-RP-13 | Requested/applied policy and correlation | Show both plus immutable invocation/attempt correlation | Same-attempt receipt/context absent | Candidate result cannot fill applied fields |
| UI-RP-14 | Engineering without certificates | Show functional checks and explicit trust scope | Qualification provider absent is allowed | Engineering result stays non-qualifying CandidateOnly where applicable |
| UI-RP-15 | Reopen without strict authority | Show integrity/compatibility and trust status | Reopen pins may be checked locally; strict authority remains absent | Historical workspace does not activate capability |
| UI-RP-16 | Local OpenROAD engineering profile | Show exact runtime capture and profile identity | Runtime lock/provider evidence absent | Local physical result remains Engineering/CandidateOnly |
| UI-RP-17 | Local DSE result | Show measurements, source and limitations | Independent measurement/verdict absent | Always CandidateOnly until independent evidence exists |
| UI-RP-18 | Unapproved candidate implementation | Show candidate identity and refusal reason | Admission authority absent | Preserve CandidateOnly; capability off |
| UI-RP-19 | Verification evidence inventory | Show bounded evidence IDs, pins, provenance and missing rows | Inventory/observer/verdict receipts absent | `EvidenceUnavailable` is distinct from Passed |
| UI-RP-20 | Credential references and protection | Show only provider ID, generation and fingerprint | Secret-store provider and ACL proof absent | Never serialize secrets into workspace/logs |
| UI-RP-21 | Cancellation and stale result | Show original attempt, applied policy and stale/cancel outcome | Live lease/ticket and same-attempt context absent | Stale result cannot replace last-good or enable capability |
| UI-RP-22 | Append-only attempt history | Show outcome, correlation and evidence links | Durable authority/history provider absent | History is diagnostic; no capability inference |
| UI-RP-23 | UIv2 smoke/acceptance | Show `NotRun` until approved inputs exist | Tests are intentionally not run in this scope | Never convert static review into runtime readiness |
| UI-RP-24 | Workspace migration | Preserve unknown policy/document and show compatibility state | Migration schema/provider decision absent | Unknown policy is view-only; no automatic run or downgrade |

## Required provider contract

Before a capability can leave `Off`, the provider must supply: policy schema/version; requested and applied mode; invocation/attempt/correlation; independent expected pins; current observation timestamp and expiry; deployment/CA/credential references; runtime and supervisor pins; lease/session identity; and a typed refusal or evidence inventory. For PQ-07/08 it must additionally supply the approved client/server DER pin pair, TLS/mTLS deployment credentials, exact `ExpectedContext`, fresh challenge and one-consume result. A passive equality or fresh timestamp is insufficient.

## Current result and next pool

Current result is `ReaderReady (static)` for the matrix and `Blocked (live)` for all protected capabilities. No production UI/code, WinUI, tests, restore or runtime was changed or run. Next owners are: Deployment/CA for credential and DER-pin package; Host/HB for provider, lease, supervisor and same-attempt `ExpectedContext`; Studio Integration/UIv2 for bounded reader/replay and projection once those inputs arrive; Core/independent verifier for signed evidence and verdict. `CandidateOnly`, `EvidenceUnavailable` and `NotRun` remain visible until then.

## Appendix · state transitions, precedence and capability-off refusal

### State transitions

The projection is monotonic for one `(invocation, attempt, correlation)` and never mutates a prior receipt:

```text
Requested
  └─ schema/provider preflight ──► ReaderReady (static)
                                  ├─ missing/invalid input ─► Blocked (live) + Capability Off
                                  └─ current passive observation ─► Ready (observed)
                                                                    ├─ no approved provider ─► Capability Off
                                                                    └─ approved provider + exact pins ─► Applied
                                                                                                          ├─ receipt mismatch ─► Refused + Capability Off
                                                                                                          └─ complete signed evidence ─► verdict reader
```

`Applied` is not a readiness shortcut. It requires the same-attempt tuple from PQ-02 (`invocation`, `attempt`, `correlation`, audience, policy, scope, nonce and ordered expected pins) and the PQ-07/08 `ExpectedContext`/one-consume result. A PQ-17/20 verdict may be `Active`, `Incomplete`, `Blocked`, `Refused`, `Expired` or `Revoked`; `Passed` is reachable only when every required G1–G5/COST row and signed receipt has the same subject, policy, scope and attempt tuple. `CandidateOnly` and `EvidenceUnavailable` never transition directly to `Passed` or capability on.

Cancellation, expiry, revocation, stale lease, lost ACK or unknown commit move the current view to a typed refusal/`Blocked` state and preserve the last-good workspace. They do not retry `Consume`, create a new claim, or rewrite an issued verdict. A new attempt starts again at `Requested` with a new invocation/attempt/correlation and fresh challenge.

Terminal `Refused`, `Expired`, `Revoked`, `Cancelled` and `CommitUnknown` outcomes are non-resurrectable for their original `(invocation, attempt, correlation, nonce)` tuple. A later passive observation, renewed wall-clock freshness or matching local hash cannot move that tuple back to `Ready (observed)`, `Applied` or capability-on. Recovery requires a new issuer-approved attempt with a new nonce/challenge; the old bytes and refusal remain historical. A PQ-17/20 verdict that is `Expired` or `Revoked` remains invalid even if the signer later becomes current, and may only be superseded by a new immutable verdict for a new approved scope/attempt.

### Missing-evidence precedence

When several conditions are present, UIv2 reports the first applicable security boundary and retains the remaining conditions as bounded missing-evidence details:

1. **Schema/shape/security refusal first.** Unknown or duplicate fields, non-canonical bytes, invalid signature, audience/scope mismatch, nonce replay or one-consume replay, malformed TLS context or HMAC failure ⇒ `Refused`/`Blocked`; replay/nonce reuse takes precedence even when the same input is also expired. Do not reinterpret a security refusal as `EvidenceUnavailable` or downgrade.
2. **Freshness and revocation next.** Expired/revoked credentials, expired challenge, unavailable or rolled-back trusted clock, stale lease or cancelled session ⇒ `Blocked` with `Expired`, `Revoked`, `Stale` or `Cancelled`; preserve the original attempt and do not retry.
3. **Independent custody next.** Missing provider, approved deployment, CA/mTLS references, client/server DER pins, observer, runtime closure, supervisor, lease or same-attempt `ExpectedContext` ⇒ `EvidenceUnavailable` plus `Blocked (live)`; producer bytes and local hashes cannot satisfy the row.
4. **Completeness next.** A bounded candidate with absent G1–G5/COST rows or unsigned/unbound receipts ⇒ `Incomplete`/`CandidateOnly`; it remains visible but cannot enable capability.
5. **Static reader state last.** If the reader contract and refusal mapping are available but no live inputs exist, show `ReaderReady (static)` separately from the live `Blocked` result.

The precedence does not hide details: the projection includes a bounded ordered list of missing evidence IDs, refusal code, source role, expected length/SHA reference when approved, observed time and owning provider. It never displays secret bytes or treats a producer-provided pin as an independent expected pin.

For `Incomplete`/`CandidateOnly`, this is a UI projection of a bounded artifact. It does not contradict PQ-17/20's reader rule that an incomplete required row refuses verdict issuance or use: the UI may retain the artifact for diagnosis, while the verdict reader returns refusal and capability remains Off.

### Capability-off refusal

Capability remains `Off` when any required provider, authority, pin, lease, credential, challenge, exact context, independent evidence or verdict condition is absent, stale, revoked, mismatched or unverified. The refusal carries the requested mode, applied mode if any, correlation, typed reason and `CandidateOnly`/`EvidenceUnavailable`/`NotRun` axes. `LegacyRouteOnly` may preserve the unconditional legacy route, but it does not satisfy an explicit Strict Independent request and cannot be rendered as an approved capability. No equality of passive observations, fresh timestamp, local authority, ordinary build success, historical receipt or UI selection can clear the refusal.

Capability-off is sticky for a terminal tuple: a later provider refresh may update diagnostics, but cannot clear `Refused`, `Expired`, `Revoked`, `Cancelled` or `CommitUnknown` without a new approved invocation/attempt/nonce. This prevents replay recovery and expiry bypass through readiness polling.

### Terminal-state transition checklist

| Terminal state | Persisted UI outcome | Recovery allowed | Required new inputs | Capability effect |
|---|---|---|---|---|
| `Refused` | Typed refusal code, original correlation and bounded evidence reference | Only a new approved attempt; never retry the rejected consume | New invocation/attempt/correlation, fresh issuer nonce/challenge and revalidated pins | Remains Off for the old tuple |
| `Expired` | Expiry time, clock/freshness reason and original receipt reference | New attempt after trusted clock and fresh grant validation | New expiry window, nonce/challenge and current credential/lease pins | Remains Off; old receipt cannot become Active |
| `Revoked` | Revocation source/reference, observed time and affected scope | New attempt only after issuer/CA/authority issues a non-revoked grant | Current revocation result, new grant and independently checked pins | Remains Off for revoked scope and tuple |
| `Cancelled` | Cancellation phase, owner and attempt identity | New attempt after cleanup/lifetime closure is confirmed | New lease/session, invocation/attempt and fresh challenge | Remains Off; no late ACK or callback may enable it |
| `CommitUnknown` | Unknown-commit marker, original claim/staging identity and recovery reference | Reconcile the original attempt once; if unresolved, start a new approved attempt without replaying CAS | Authenticated outcome read may establish only the original outcome; otherwise require a new authority-issued attempt. Never a second CAS for the old tuple | Remains Off until a new confirmed applied result |

Before any transition, the reader checklist is:

1. Freeze the old tuple and preserve its exact bytes, status, refusal code, timestamps and evidence references.
2. Check security precedence first: schema/signature/scope, nonce replay, one-consume replay and HMAC/context mismatch refuse before freshness or custody classification.
3. Check trusted clock, expiry, revocation, lease and cancellation; record the first applicable terminal reason and retain later missing evidence as details.
4. Confirm that no provider refresh, passive equality, local hash, historical receipt or UI selection can clear the terminal state.
5. For recovery, allocate a new invocation/attempt/correlation and issuer-approved nonce/challenge; rebind all PQ-02 role/pin records and PQ-07/08 `ExpectedContext` fields.
6. Require the new reader result and, for qualification, a new immutable PQ-17/20 verdict whose evidence rows bind to the new attempt, subject, policy and scope. An authenticated `CommitUnknown` read is outcome recovery only; it is not a new grant, verdict or capability admission.
7. Keep the prior terminal result in append-only history and leave capability Off until the new result passes the complete provider/evidence gate.
