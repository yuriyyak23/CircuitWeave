# PQ-18 · rotation/revocation reader recheck

**ID:** `PQ-18-READER-20261227-01`  
**Owner:** CA + Host + Studio trust owners; Core verifier cross-check  
**Status:** `Proposed / Blocked`; runtime evidence `NotRun`  
**Scope:** static review of named reader paths only, against [PQ-18 runbook](PQ-18-rotation-revocation-runbook.md). This is not a finding about uninspected callers, infrastructure, or deployed configuration.

## Revision and exact inputs

- Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`. Core had local TEST_TODO, both handoffs and two Verification source edits; HB and Studio tracked worktrees were clean in the status observed. Existing changes were preserved. Other untracked or parallel work cannot be excluded.
- HB `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/RemoteWorkspaceAuthority.cs`, SHA-256 `DF772986F19701E5AF064B64F2F54B85CFFC003875A08D13B910A60478F81F30`.
- Studio `src/CircuitWeave.Studio.Integration/StudioG3TlsReceiver.cs`, SHA-256 `9666890078C2C64B4551BE1AE967C7118984B8A1011E6A1C1E4B1C92A5E7C09D`; `StudioG3AppliedPinSession.cs`, SHA-256 `62340DCCD18A7B2B7910EF7B0A49D71C0B7F70EB3AC3C96D8B692356F9920B42`.
- Inputs also include [queue](README.md), [authority phase](02-authority.md), runbook and current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs. No credentials, expected pins, authority configuration or live session were inspected.

## Verified scoped findings

1. **Overlap window is external to HB reader.** `RemoteWorkspaceAuthority.IsPinned` accepts either primary or optional next server-leaf SHA while TLS reports `SslPolicyErrors.None`. The binding checks that next differs from primary, but the inspected class has no overlap start/end or generation-consumption record. Thus these checks alone cannot enforce the runbook's approved interval or prove which generation was used. This is a scope limitation, not proof that the deployment lacks an external gate. Owner: Host/Deployment and CA. Missing input: approved window, source and enforcement/audit contract.
2. **Studio G3 receiver has one client-leaf pin per invocation.** `StudioG3TlsReceiver.ReceiveAsync` requires one independently supplied lowercase 64-hex client DER pin, TLS 1.3, client authentication, `cw-g3-provision/1`, and sets online certificate revocation checking. Its signature has no next-client-pin or explicit generation/window parameter. Its server certificate is caller-supplied; this receiver does not accept a separate expected server-leaf pin. Rotation selection, both-side pin delivery and approved overlap are therefore caller/deployment responsibilities, not established by this reader. Platform chain/revocation behavior and unavailable-source refusal were not exercised. Owner: CA/Host/Studio.
3. **Session cancellation is supplied, not a revocation provider.** Receiver links caller `sessionLifetime` and cancellation with a timeout of at most 30 seconds; session checks those tokens and atomically spends its one-use state before parsing. It does not itself query revocation or revoke a Linux lease. Nothing in these inspected methods proves that a CA revocation event cancels the caller token, closes the corresponding lease, or rejects every later publication. Owner: Host/Studio/CA; missing live event-to-lease/session contract and evidence.
4. **Recovery is narrower than PQ-18.** HB `Read` rejects a head older than its observed generation; `Advance` reconciles an ambiguous IO/invalid-data response through an authenticated read without repeating the advance. The inspected authority client does not bind that read to the runbook's full invocation/challenge/attempt, audience, expiry and expected-pin lifecycle. An authority head generation is not a credential-generation revocation record. Owner: Host/Deployment; original-attempt recovery context and revocation input remain missing.
5. **ACK is consumption only, with a later failure boundary.** Studio calls `Consume`, checks cancellation, writes/flushes ACK, then reads for trailing data and shuts down. A later trailing-data, cancellation or shutdown failure may occur after ACK; therefore ACK alone cannot establish completed delivery, qualification or publication. One-use state is local to the session instance. Owner: Studio/Host; delivery outcome and lifecycle evidence remain external.

**Independent source recheck `PQ18-PQ07-ACK-20261227-01`:** Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062`, clean tracked Integration source, `StudioG3TlsReceiver.cs` SHA-256 `9666890078C2C64B4551BE1AE967C7118984B8A1011E6A1C1E4B1C92A5E7C09D`. Lines 64–67 call `Consume`, check cancellation, write and flush ACK; lines 69–74 validate trailing EOF, await shutdown, recheck cancellation and return. Lines 76–84 show cancellation-related exception translation and final cleanup. This confirms finding 5 as a static ordering and possible post-ACK failure boundary, not proof that the peer received ACK or that any failure occurred. The PQ-07/08 reader contract now states the boundary explicitly. Host caller/recovery, durable outcome and revocation-to-lifetime wiring were not inspected by this recheck. Tests, build, restore and runtime remain `NotRun`.

## Host/Studio durable delivery discussion · `PQ18-PQ07-DELIVERY-20261227-01`

**Owner:** Host + Studio; CA owns revocation input. **Status:** `Proposed / Blocked`; observations below are source-level possibilities, not runtime results or newly approved requirements. Baseline: Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, HB `9b71dd854d34f220998249558c5d5509a8cdf93c`, Studio `76ffca4459ac417b072cc06288601538a0dad062`. Studio receiver and session source hashes remain those recorded above; tracked Studio/HB worktrees were clean in the observed status. Core contained local TEST_TODO, PQ-02/PQ-07 documents, both handoffs and Verification source changes; these were preserved. Other chats were not independently enumerated.

| Source boundary | Observable local outcome if execution reaches it | What remains unknown |
|---|---|---|
| Before `Consume` (`StudioG3TlsReceiver.cs` 51–63) | Context/frame read or validation can fail before receiver invokes `Consume`; this path has not written ACK. | Whether the peer believes it sent a valid frame or can establish a delivery outcome. |
| `Consume` (`StudioG3AppliedPinSession.cs` 54–60, 144–154) | Cancellation checked before the lock can fail without spending the session; after the successful one-use exchange, parsing, authentication, `publication.TryRead`, cancellation or disclosure checks can fail with the instance already consumed. | A consumed instance is not a durable receipt and does not by itself establish externally visible publication or persistent state. |
| `Consume` returns, then cancellation/ACK write and flush (`StudioG3TlsReceiver.cs` 64–67) | Cancellation may stop progress before write; write or flush may fail after bytes have been attempted. On successful flush the local method proceeds. | Whether any ACK byte reached or was processed by the peer is not established by local write/flush alone. |
| After ACK flush (`StudioG3TlsReceiver.cs` 69–74) | Extra trailing byte raises `InvalidDataException`; read, shutdown or final cancellation may also fail. Only EOF, completed shutdown and final cancellation check lead to normal receiver return. | A peer that observed ACK may not know whether receiver later returned or failed; no durable resolution is shown in these methods. |
| Cleanup (`StudioG3TlsReceiver.cs` 76–84; `StudioG3AppliedPinSession.cs` 160–165) | Cancellation-related IO/disposal/authentication exceptions may be translated to cancellation; finally cancels linked lifetime and clears key, and session disposal clears its key. | Cleanup does not itself document a cross-process receipt, replay history or recovery result. |

### Open owner decisions — not approved contract

1. **Delivery identity and durable boundary (Host + Studio):** What exact invocation, attempt, challenge, manifest and receipt identifiers define this delivery, and which observed state—if any—becomes durable before or after ACK? Who owns the authoritative record and its lifecycle?
2. **Ambiguous ACK (Host + Studio):** When the peer times out or sees ACK but the receiver later fails, how is the original attempt queried or reconciled? What responses distinguish consumed, completed, failed and unknown, and which party may make each claim?
3. **Retry and one-use scope (Host + Studio):** Does recovery use the original session/claim, a new transport with the same attempt, or another mechanism? How is one-use state preserved across process restart and how are duplicate delivery and side effects handled? The inspected instance-local `consumed` flag alone does not answer this.
4. **Post-ACK validation and side effects (Studio + Host):** What is the approved treatment of trailing data, shutdown failure or cancellation after `publication.TryRead` and ACK? Does `TryRead` have side effects relevant to the durable boundary? This review makes no claim about its uninspected implementation.
5. **Revocation and lifetime (CA + Host + Studio):** Who supplies the revocation event, and how is it bound to the exact live lease/session and recovery observation? What evidence records inability to determine revocation or shutdown state?

**Exact inputs and limits:** read-only source slices above, [PQ-07/08 contract](PQ-07-08-reader-contract.md), queue, protected-host phase and fresh handoff tails; receiver payload limit 16,384 bytes, depth 8, timeout at most 30 seconds. Commands: `Get-Content`, `git rev-parse`, tracked `git status`, `Get-FileHash`; build, tests, restore and qualification runtime `NotRun`. No WinUI/graph access, production changes, writer activation, credentials, approvals, pins or verdict created. Next input is a versioned Host/Studio answer to these questions and CA revocation/lifetime ownership; preserve existing refusal until an agreed reader-first contract exists.

## Reader-first durable ACK option matrix · `PQ18-PQ07-OPTIONS-20261227-01`

**Owner:** Host + Studio; CA supplies revocation input. **Status:** all policy choices `Proposed`, awaiting owner decision. This matrix records source-bounded outcomes and decision points; it adds no mandatory policy.

| Outcome class | Source-bounded observation | Option A | Option B | Decision owner / evidence needed |
|---|---|---|---|---|
| Post-`Consume`, before ACK | `Consume` can spend its instance-local one-use state, then fail during validation/disclosure; receiver can also observe cancellation before ACK write. No ACK write occurs on these paths. | Treat the original attempt as consumed/failed and require a read-only outcome query. | Define a same-attempt recovery path that does not repeat `Consume` or publication side effects. | Host + Studio decide durable state and query shape; requires named attempt/claim and owner-owned outcome source. |
| ACK write/flush outcome | Local write/flush can return success or throw; source does not prove what the peer received. | On any uncertain write/flush, report delivery unknown and preserve original attempt for reconciliation. | Define a transport-level receipt/acknowledgement mechanism that can resolve partial delivery without replaying the applied frame. | Host + Studio decide whether such mechanism is in scope; requires transport owner and observable peer receipt. |
| Post-ACK failure | After successful local flush, trailing-data read, shutdown or final cancellation can fail before `ReceiveAsync` returns. | Treat ACK as “consumed” only; separately record receiver completion/failure. | Define ACK to mean a different milestone, with an explicit later completion signal or query. | Studio + Host decide ACK semantics and caller-visible outcome; requires source-owner review of `publication.TryRead` effects and caller contract. |
| Peer receipt unknown | Receiver cannot infer peer processing from local flush; peer may have observed ACK while receiver later fails. | Keep status `Unknown` until a read-only query of the original attempt resolves it. | Permit a new transport for the same attempt only if a separately approved idempotency/one-use rule exists. | Host owns reconciliation authority; Studio supplies local outcome; no automatic retry choice is implied. |
| Restart recovery | `consumed` is instance-local and key is cleared on disposal; these paths do not show durable consumed state across process restart. | Recover only from an external durable record bound to the original attempt. | Leave unresolved state blocked for owner-directed recovery without issuing a new consume. | Host + Studio + CA decide durable record, retention and revocation interaction; requires same-attempt recovery context. |

For every option, exact meanings of `Consumed`, `Completed`, `Failed` and `Unknown`, the authoritative owner, persistence point, retention, revocation interaction, and duplicate-side-effect handling remain open. No option is selected by this document. The existing source facts do not authorize a retry, second consume, second CAS, new claim or status promotion.

## Host/Studio durable delivery decision record template · `PQ18-PQ07-DECISION-20261227-01`

**Record status:** `Proposed / Unanswered`. This template captures owner decisions for the option matrix. Blank fields are unresolved; no approval is implied.

| Decision area | Proposed fields to answer | Owner(s) | Decision state |
|---|---|---|---|
| Durable ACK | `ackMeaning`; whether ACK confirms consume, local validation, durable persistence or another milestone; persistence point; authoritative outcome reader; peer-visible result; treatment of flush ambiguity | Host + Studio | `Proposed` |
| Restart recovery | `recoveryIdentity` (original invocation/attempt/challenge/claim); durable state source; allowed read-only reconciliation; retention; duplicate side-effect rule; unknown-outcome behavior | Host + Studio | `Proposed` |
| Revocation/session shutdown | revocation event source/version; mapping to exact lease/session; shutdown owner; behavior on unavailable/ambiguous revocation; evidence of close or unconfirmed close | CA + Host + Studio | `Proposed` |
| One-consume | scope of consumed state (session/process/attempt); persistence across restart; behavior after Consume failure, ACK failure and duplicate frame; any permitted same-attempt re-transport | Host + Studio | `Proposed` |

For each decision, owners should return: decision ID/version, exact source revision and caller scope, selected option or explicit `Defer`, rationale, observable outcome names (`Consumed`, `Completed`, `Failed`, `Unknown` or owner-defined), evidence source, limits, refusal mapping, expiry/revocation effect, and named approvers. These are requested response fields, not accepted policy requirements until owners approve them.

### Unanswered owner questions

1. Does a successful `Consume` have any durable effect beyond the session instance, and which component can read that effect after process restart?
2. Is the ACK the durable boundary, or only a transport consumption signal? If it is only a signal, what source resolves peer receipt and receiver completion independently?
3. If ACK flush succeeds and trailing-data validation or TLS shutdown fails, what exact result does the caller observe and how is the original attempt queried without repeating side effects?
4. Which owner turns a CA revocation result into cancellation of the matching `sessionLifetime` and closure of the matching Linux lease? What is returned when that propagation is unconfirmed?
5. Does any recovery path permit a new transport for the same attempt? If so, how does it preserve one-consume and idempotency across restart? If no, which durable state keeps the attempt blocked?
6. What retention and expiry rules apply to consumed, completed, failed and unknown outcomes, and which records remain available after key/session revocation?

Until Host, Studio and CA answer these questions against a named caller and revision, all decisions remain `Proposed`, unknown outcome remains unresolved, and the current reader refusal behavior remains in force. No writer activation or runtime claim follows from this template.

## Unresolved decision register · `PQ18-PQ07-UNRESOLVED-20261227-01`

This register condenses the decision template into the five outstanding owner choices. Each row remains unanswered; the options describe questions for owners and do not impose a new requirement.

| Decision | Owner | Unresolved choice / question | Evidence or input needed | State |
|---|---|---|---|---|
| ACK durable boundary | Host + Studio | Does ACK mean consumed, receiver completed, or some owner-defined state? Where, if anywhere, is that state persisted? | Named caller, persistence point and observable outcome source | `Proposed / Unanswered` |
| Recovery source | Host + Studio | Which source can resolve the original attempt after process restart or ambiguous delivery? | Original invocation/attempt/challenge/claim binding and source ownership | `Proposed / Unanswered` |
| Retry semantics | Host + Studio | Is same-attempt re-transport allowed, and how would one-consume and side effects be handled? Or must unresolved attempts remain blocked? | Owner decision on idempotency, duplicate handling and one-use scope | `Proposed / Unanswered` |
| Revocation shutdown | CA + Host + Studio | How does revocation reach the matching lease/session, and what outcome is exposed if shutdown cannot be confirmed? | Revocation source/version, event-to-session mapping and shutdown observation | `Proposed / Unanswered` |
| Receipt binding | Host + Studio; CA for credential state | Which receipt, if any, records `Consumed`/`Completed`/`Failed`/`Unknown`, and which exact identities and pins does it bind? | Receipt owner, byte identity, attempt/context binding, retention and revocation behavior | `Proposed / Unanswered` |

No row selects ACK meaning, recovery authority, retry, shutdown policy or receipt schema. Until owners answer against a named caller and revision, all outcomes remain unresolved; the source-level order and limits above remain observations only.

## Host/Studio decision worksheet · `PQ18-PQ07-DECISION-WORKSHEET-v1`

**Worksheet status:** `Proposed / Unanswered` · **Owners:** Host + Studio; CA for revocation source. Each row is a place for an owner decision, not a normative policy. `Defer` is an available answer and leaves the affected outcome unresolved.

### Shared outcome vocabulary (proposed)

| Outcome label | Meaning to be confirmed by owners |
|---|---|
| `Consumed` | The one-use `Consume` path returned or the implementation otherwise records that its local one-use state was spent. Whether this is durable is undecided. |
| `Completed` | Owner-defined completion point after the observed ACK/trailing-data/shutdown sequence. The current source only returns normally after these steps; durable meaning is undecided. |
| `Failed` | An owner-defined terminal failure for the original attempt, with a named source that can establish it. |
| `Unknown` | Available evidence cannot establish whether the peer received ACK or whether receiver completion followed. No retry implication is attached. |

Owners may replace these labels with a versioned vocabulary. They must define mappings from source outcomes to labels; no mapping is approved here.

### Decision worksheet

| Decision ID | Owner | Question to decide | Evidence/input needed | Retry/recovery boundary to decide | Revocation hook to decide | Answer |
|---|---|---|---|---|---|---|
| `ACK-BOUNDARY` | Host + Studio | Which observable point, if any, is the durable ACK boundary: `Consume` return, ACK flush, normal `ReceiveAsync` return, or another point? | Named caller/revision, ACK peer behavior, persistence/outcome source and selected vocabulary mapping | Whether post-ACK failure is `Failed` or `Unknown`; how original attempt is queried | Whether revocation before/after the chosen point changes recorded outcome | `Unanswered / Defer` |
| `RECOVERY-SOURCE` | Host + Studio | Which component/source resolves original-attempt state after disconnect or restart? | Exact invocation/attempt/challenge/claim identity, source owner, read semantics and retention | Read-only query vs blocked unresolved attempt; whether any recovery can alter state | Whether recovery rechecks current revocation and how historical state is preserved | `Unanswered / Defer` |
| `RETRY-SEMANTICS` | Host + Studio | Is same-attempt re-transport allowed, or must ambiguous delivery remain blocked? | One-use state scope, duplicate side-effect behavior, idempotency owner and original-attempt evidence | Whether retry means transport-only or another consume; define prohibition/permission boundary | Whether a revoked or expired session always prevents re-transport | `Unanswered / Defer` |
| `REVOCATION-SHUTDOWN` | CA + Host + Studio | How is a revocation result delivered to the matching lease/session, and who reports shutdown outcome? | CA source/version, event identity, lease/session mapping, cancellation and close observation | Recovery behavior when revocation or shutdown status is unknown | Event-to-`sessionLifetime`/Linux lease hook, propagation failure result and owner | `Unanswered / Defer` |
| `RECEIPT-BINDING` | Host + Studio; CA supplies credential state | Which receipt, if any, records `Consumed`/`Completed`/`Failed`/`Unknown`, and what does it bind? | Candidate receipt source, exact bytes/length/SHA, invocation/attempt/challenge/claim/manifest/pins and signer/source identity | Whether receipt supports read-only reconciliation and how duplicate receipts are handled | Credential generation, revocation status/time and session/lease close outcome, if owners choose to bind them | `Unanswered / Defer` |

### Owner response fields

For each row, owners may return a decision record with `decisionId`, version, selected answer or `Defer`, rationale, caller and source revisions, evidence references, applicable bounds, refusal behavior, vocabulary mapping, retry/recovery boundary, revocation hook, approver identities and decision time. These fields are a proposed response format; they do not add acceptance criteria until the owners adopt it.

Until Host/Studio/CA answer the worksheet, every answer remains `Unanswered / Defer`; no outcome vocabulary, durable boundary, receipt binding, retry rule or shutdown hook is approved. Existing source order remains the only verified behavior, and no new recovery or writer path is authorized.

## Outcome vocabulary review against Studio ACK flow and PQ-17/20 · `PQ18-PQ17-OUTCOME-20261227-01`

**Owner:** Host + Studio; Core verifier cross-check; CA for revocation. **Status:** `Proposed / Unresolved`. This is a mapping review only.

| Worksheet label | Actual Studio source observation | PQ-17/20 relation | Unresolved mapping |
|---|---|---|---|
| `Consumed` | `StudioG3AppliedPinSession.Consume` atomically sets instance-local `consumed` before frame authentication/parse and later checks. If `Consume` returns, `StudioG3TlsReceiver` next checks cancellation and attempts ACK write/flush. Exceptions after the atomic set can leave the instance spent without a returned result. | PQ-17/20 does not define `Consumed` as a verdict status or receipt outcome. G3 row covers one-consume completion; signed execution receipt has an `outcome` field but its value vocabulary is unspecified here. | Whether `Consumed` means flag spent, full `Consume` return, or another event; whether it is durable; and which receipt source can prove it. |
| `Completed` | Normal `ReceiveAsync` return occurs only after ACK flush, trailing EOF, TLS shutdown and final cancellation check. Source has no durable completion record in the reviewed methods. | PQ-17/20 artifact `status` is `Active/Expired/Revoked/Refused/Incomplete/Blocked`; `decision` is `Passed/Rejected/Incomplete/Blocked`. Neither is a transport completion label. | Whether normal return maps to a signed receipt outcome `Completed`, and who persists/attests that outcome. |
| `Failed` | Before ACK, `Consume` or transport operations can throw. After ACK flush, trailing data can throw `InvalidDataException`, and read/shutdown/cancellation can prevent normal return. A local exception does not by itself identify peer receipt state. | PQ-17/20 `Rejected` requires a verified failed check; `Refused` is lifecycle status. Neither should be inferred solely from a transport exception without an owner-defined binding. | Which failures are terminal for the original attempt, how they are recorded, and how `Failed` differs from `Unknown`. |
| `Unknown` | Local write/flush outcome does not prove peer receipt; post-ACK failure can leave peer and receiver observations different. Restart durability is not shown. | PQ-17/20 requires immutable, signed, same-attempt receipt bindings and says missing/stale/unavailable evidence yields `Incomplete` or `Blocked`; it does not define a transport `Unknown` value. | Whether unknown is a receipt outcome, absence of receipt, or a separate reconciliation state; who may resolve it and whether resolution is read-only. |

**Confirmed boundary:** these four labels must not be equated automatically with PQ-17/20 artifact `status`, verdict `decision`, evidence row `status`, or the signed receipt `outcome`. PQ-17/20 requires a receipt to bind its outcome to the same attempt, invocation, claim, challenge, subject, policy, scope, pins and publication state, but the inspected schema leaves the exact outcome vocabulary to the receipt contract. That is a contract gap for Host/Studio/verifier owners, not an approval to add values.

**Owner decisions still needed:** define receipt `outcome` vocabulary and mapping for all four labels; identify the authoritative receipt writer and reader; state whether `Consumed` or `Completed` is durable; define how a post-ACK exception is distinguished from peer receipt unknown; and decide whether reconciliation can resolve `Unknown` without retry. Each answer must name a caller/revision and evidence source. Until then all mappings remain `Proposed`, and no PQ-17/20 verdict status can be inferred from transport behavior.

## Transport vs verdict outcome register · `PQ18-PQ17-RECEIPT-20261227-01`

**Owner:** Host + Studio define transport and receipt contract; independent verifier/Publishing owns PQ-17/20 verdict interpretation; CA supplies credential/revocation state. **Status:** `Proposed / Unresolved` pending Host/Studio decision.

| Layer | Vocabulary/fields established by inspected source or schema | Exact ownership boundary | Required receipt binding if owners choose a durable receipt | Ambiguity handling pending decision |
|---|---|---|---|---|
| Studio transport | Source-observable events: `Consume` entered/returned/threw; ACK write/flush returned/threw; trailing-data read result; TLS shutdown result; `ReceiveAsync` returned/threw. No durable status vocabulary is defined in these methods. | Studio receiver can report its local call outcome. Host caller/peer is the only potential source for peer receipt. Which side persists a combined outcome is undecided. | Candidate fields to decide: `receiptId`, transport event/outcome, event time, receiver revision, peer-observation reference, invocation, attempt, challenge, manifest and session identity. | If local write/flush or later shutdown leaves peer receipt uncertain, current evidence cannot resolve it. Owners must decide whether to expose `Unknown`, keep the attempt unresolved, or define another read-only query. No retry follows automatically. |
| Host/Studio durable receipt | PQ-18 runbook calls for an immutable signed execution receipt with invocation/challenge, attempt, manifest, input/snapshot identity, applied pins, outcome and publication. | Receipt writer, durable store and authoritative reader are not identified in reviewed inputs. Host + Studio must name them and define custody/lifecycle. | PQ-17/20 receipt requirements include `receiptId`, evidence `kind`/`digest`, `attemptId`, `invocationId`, `claimId`, `challenge`, subject tuple (`subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, `inputDigest`), `policyDigest`, `scopeDigest`, applied pins, `outcome`, and publication state; evidence row repeats same-attempt bindings and has `receiptDigest`, independent signer/source and limits digest. | Missing, stale, mismatched or unverifiable receipt remains unavailable under PQ-17/20; exact transport outcome code and recovery query remain owner decisions. |
| PQ-17/20 verdict artifact | Artifact `status`: `Active`, `Expired`, `Revoked`, `Refused`, `Incomplete`, `Blocked`; `decision`: `Passed`, `Rejected`, `Incomplete`, `Blocked`; evidence/row status separately records evidence state. | Independent verifier validates evidence and issues immutable verdict; Publishing/Studio consume it under the named reader contract. This layer does not own Studio ACK delivery. | Verdict binds subject/policy/scope and required evidence rows; a transport receipt can contribute only as referenced evidence after its own same-attempt signed binding verifies. | Transport `Unknown` cannot be mapped to verdict `Rejected`, `Passed` or another verdict status by inference. Missing/unavailable evidence follows the schema's `Incomplete`/`Blocked` semantics pending verifier decision. |

### Unresolved ownership questions

1. Which component writes the durable receipt, and which component is authoritative to answer a query after restart?
2. Is the peer allowed to issue a receipt of ACK observation, and how is that receipt bound to the receiver's attempt without treating local flush as proof?
3. Which exact receipt `outcome` values, if any, represent `Consumed`, `Completed`, `Failed` and `Unknown`? Are exception codes and phase identifiers separate fields?
4. What evidence proves publication state when `publication.TryRead` returned but receiver later failed? The implementation of `TryRead` and its side effects were not inspected here.
5. Who resolves stale, duplicate, contradictory or missing receipts, and can that resolution only read the original attempt?

Until these questions are answered by Host/Studio and the receipt vocabulary is aligned with PQ-17/20, transport outcomes and verdict outcomes remain distinct. Any ambiguous or absent durable evidence stays unresolved; no verdict status is inferred, and retry/recovery policy remains `Proposed`.

## PQ-17/20 immutable field cross-check · `PQ18-PQ17-FIELDS-20261227-01`

**Owner:** Host + Studio for transport receipt source and outcome; Independent verifier/Publishing for PQ-17/20 verdict; CA for credential/revocation evidence. **Status:** `Proposed / Unresolved`.

| Record layer | Exact schema fields | Shared identity tuple | Layer-specific fields |
|---|---|---|---|
| Transport/execution receipt (PQ-18/PQ-12 contract text) | The runbook says immutable signed receipt fields cover invocation/challenge, attempt, manifest, input/snapshot identity, applied pins, outcome and publication. | `invocationId`, `challenge`, `attemptId`, `manifestDigest`, `snapshotDigest`, `inputDigest`, applied pins, `outcome`, publication state. | Receipt ID/schema, receipt digest, signer/source, exact transport event and durability source are not fully specified by the runbook. |
| PQ-17/20 evidence receipt | `receiptId`, evidence `kind` and `digest`, `attemptId`, `invocationId`, `claimId`, `challenge`, subject tuple (`subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, `inputDigest`), `policyDigest`, canonical `scopeDigest`, applied pins, `outcome`, publication state. | `attemptId`, `invocationId`, `claimId`, `challenge`, subject and manifest/snapshot/input digests, policy/scope digests, applied pins, outcome and publication state. | Evidence receipt identity/kind/digest, independent signer/source, immutable bytes and receipt digest. |
| PQ-17/20 evidence row | Repeats evidence ID/kind/digest/status and attempt/invocation/claim/subject/policy/scope bindings; references `receiptId` and `receiptDigest`, `independentSource`, `limitsDigest`. | Same subject/policy/scope and attempt tuple as the referenced receipt. | Row `status` and evidence-reference metadata; it is not the transport outcome. |
| PQ-17/20 verdict artifact | Subject and scope, policy, evidence list, rows, verifier and signer; artifact lifecycle `status` and verdict `decision`. | Binds required receipts to the same attempt, invocation, claim, subject, policy and scope. | `status` ∈ `Active/Expired/Revoked/Refused/Incomplete/Blocked`; `decision` ∈ `Passed/Rejected/Incomplete/Blocked`; signer/verifier identity, signature, validity and revocation. These are verdict fields, not transport states. |

**Exact shared tuple:** the overlap is `attemptId`, `invocationId`, `challenge`, `manifestDigest`, `snapshotDigest`, `inputDigest`, applied pins, `outcome`, and publication state. PQ-17/20 further requires `claimId`, `subjectDigest`/`candidateDigest`, `policyDigest` and `scopeDigest` on the signed receipt and repeats the binding on the evidence row. If a proposed transport receipt lacks any field needed to bind it to this tuple, owners must decide whether to extend its contract or provide an independently verified join; this review does not choose either path.

**Durability remains unresolved:** neither the Studio receiver methods nor the cited PQ-17/20 schema identifies where a transport receipt is durably stored, who writes it, who is authoritative to read it after restart, or how peer ACK observation is joined to receiver completion. PQ-17/20 requires immutable bytes and a signed receipt for evidence references, but that does not prove a durable transport receipt exists. Missing, contradictory or unverifiable receipt evidence cannot be mapped here to a transport `Failed` or `Unknown` without the Host/Studio owner decision. Verdict `Incomplete`/`Blocked` semantics remain the schema's evidence states and do not resolve transport state by themselves.

No shared schema was edited. This cross-check adds no receipt fields as mandatory requirements and grants no status. Inputs: PQ-18 runbook, PQ-17/20 schema v1, current PQ queue and previously recorded Studio ACK source slice at Studio `76ffca4459ac417b072cc06288601538a0dad062`. Limits/outcomes remain those already recorded; build, tests, restore and runtime `NotRun`. Blocker: Host/Studio must name receipt writer, durable source and exact transport-outcome mapping; Independent verifier/Publishing must confirm the join to PQ-17/20's signed receipt tuple.

## Shared identity tuple correction · `PQ18-PQ17-TUPLE-20261227-01`

**Owner:** Host + Studio (transport receipt contract); Independent verifier/Publishing (PQ-17/20 join). **Status:** `Proposed / Unresolved`.

| Classification | Fields established by PQ-17/20 v1 | Crosswalk finding |
|---|---|---|
| Common execution join candidates | `attemptId`, `invocationId`, `challenge`, `manifestDigest`, `snapshotDigest`, `inputDigest`, applied pins | PQ-18 runbook names these as receipt bindings. PQ-17/20 further requires matching `claimId`, complete subject binding, policy and scope. The common subset alone is insufficient to establish the PQ-17/20 receipt join. |
| PQ-17/20 identity/context bindings absent from PQ-18 field list | `claimId`; `subjectDigest`, `candidateDigest`; `policyDigest`; canonical `scopeDigest` | Concrete coverage gap: PQ-18's listed transport receipt fields do not enumerate these. Whether they are supplied directly or by a verified join is unresolved; this review does not require either design. |
| Receipt facts, not identity tuple | `outcome`, publication state; evidence `kind` and `digest`; `receiptId` and `receiptDigest` | The prior “exact shared tuple” grouped outcome/publication with identity. They are shared receipt bindings, but are state/evidence fields, not identity keys. Their vocabulary and source remain owner decisions. |
| Verdict-specific | Artifact `status` and `decision`; evidence/row status; verifier/signer identities, signature, validity/revocation; row `evidenceIds` and `limitsDigest` | These fields describe verdict lifecycle, evaluation and evidence provenance. They do not identify a Studio transport outcome and must not be copied into its vocabulary. |

**Byte digest vs semantic identifier:** schema v1 explicitly binds signature to canonical UTF-8 `unsignedBytes`, retains `unsignedSha256`, `signatureBytes` and final artifact SHA, and requires each evidence reference to resolve to immutable bytes with a signed receipt. `digest`/`receiptDigest` are SHA-256-shaped evidence/receipt digests; the schema excerpt does not specify the canonical byte serialization for a proposed PQ-18 transport receipt. `attemptId`, `invocationId`, `claimId`, `challenge`, `receiptId`, and `evidenceId` are identifiers (with `evidenceId` described as content-addressed), not interchangeable byte digests. Fields named `subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, `inputDigest`, `policyDigest`, `scopeDigest`, and `limitsDigest` are digest bindings, but the schema does not define each one's exact source-byte preimage here; do not infer that they are hashes of the receipt bytes or replace them with semantic IDs.

**Concrete unresolved conflicts/gaps:** (1) the earlier table calls `outcome` and publication part of the “exact shared tuple,” although these are shared receipt state bindings rather than identity; (2) PQ-18’s field list omits PQ-17/20 `claimId`, `subjectDigest`/`candidateDigest`, `policyDigest` and `scopeDigest`; (3) PQ-17/20’s immutable-byte requirement does not specify a canonical byte/digest rule for the proposed Host/Studio transport receipt. Host/Studio must decide direct binding or an independently verifiable join and identify the receipt byte contract; verifier/Publishing must confirm the accepted mapping. No schema or production source changed, and no authority or status was created.

## Reader-first join and fail-closed outcomes · `PQ18-PQ17-JOIN-20261227-01`

**Owner:** Host + Studio provide the original-attempt receipt and its source; Independent verifier/Publishing performs the PQ-17/20 reader join. **Status:** `Proposed / Unresolved`; no receipt or verdict was available for an actual join in this pass.

### Exact reader inputs

1. The original immutable signed receipt artifact bytes, its declared schema/version, byte length, SHA-256 over those exact bytes, signature/key reference, and the independently established signer trust/revocation result. The reader must not reconstruct bytes from parsed fields. PQ-17/20 schema v1 does not define the transport receipt's canonical encoding or the trust source; absent those contracts, byte/signature validation is unavailable.
2. The PQ-17/20 evidence row and referenced evidence item: `evidenceId`, `kind`, `digest`, `status`, `receiptId`, `receiptDigest`, `independentSource`, `limitsDigest`, and its repeated subject/policy/scope and attempt bindings.
3. The enclosing verdict subject, policy and scope values, applied pins, and the receipt's corresponding bindings. Compare the receipt against the row and enclosing verdict, not against a newly supplied or rerun attempt.

### Reader comparison order

| Check | Exact comparison | Fail-closed result if absent or inconsistent |
|---|---|---|
| Receipt reference and bytes | Row `receiptId` identifies the same receipt; row `receiptDigest` matches SHA-256 of exact receipt bytes under the approved receipt byte contract; evidence `kind`/`digest` match the immutable referenced evidence bytes. | Missing/unavailable bytes or undefined byte contract: required evidence `Incomplete` or verdict `Blocked` pending verifier classification. Digest mismatch, duplicate/replayed receipt, or unverifiable bytes: refuse the evidence join. |
| Original execution identity | Receipt equals row and enclosing subject on `attemptId`, `invocationId`, `claimId`, and `challenge`. | Missing required binding: `Incomplete`/`Blocked`; any cross-attempt or contradictory value: refuse. Never substitute a later attempt. |
| Complete subject binding | Receipt equals row and enclosing subject on `subjectDigest`, `candidateDigest`, `manifestDigest`, `snapshotDigest`, and `inputDigest`. | Missing required digest: `Incomplete`/`Blocked`; any mismatch or cross-subject join: refuse. A semantic identifier cannot stand in for a digest. |
| Policy and scope | Receipt `policyDigest` matches enclosing policy and row; receipt canonical `scopeDigest` matches the enclosing scope and row. | Missing value: `Incomplete`/`Blocked`; mismatch, expired scope, or noncanonical/invalid value per the approved reader: refuse. Do not derive a substitute from labels. |
| Pins and receipt state | Receipt applied pins, `outcome`, and publication state match the evidence row/approved receipt contract. | Missing pins or outcome/publication evidence: unavailable/incomplete; changed pins or contradictory signed values: refuse. Do not map transport `Unknown` to verdict `Rejected` or `Passed`. |
| Independent authority | Receipt signature verifies over its exact bytes and trusted key; signer is independent and valid for the required role/time; revocation and expiry checks succeed. | Missing trust/revocation source: `EvidenceUnavailable`/`Blocked`; bad signature, untrusted/expired/revoked signer or role collision: refuse. |

PQ-17/20 names `Refused` for mismatched attempt/scope/policy/subject, missing independent signer, receipt digest mismatch, replay, invalid role/key, expiry/revocation, changed pins and other listed invalid inputs. It assigns missing/stale/unavailable/unrecognized required evidence to verdict `Incomplete` or `Blocked`; it does not prescribe one universal choice between those two. The verifier must preserve the schema's reason code and original artifact bytes. No new refusal code is introduced here. A successful join establishes only that the referenced receipt is bound and verifies under the accepted contracts; it does not decide the transport outcome vocabulary or make the verdict `Passed` by itself.

**Unresolved input owners:** Host/Studio must provide the original receipt bytes, receipt schema/byte-digest contract, source ownership and durable lookup for the original attempt. CA/credential owner must provide trusted signer and current revocation evidence. Independent verifier/Publishing must specify the existing reason-code mapping for unavailable evidence and confirm receipt-to-row equality rules. Until supplied, no missing field is inferred, and the join remains `EvidenceUnavailable`/`NotRun`.

## Limits and outcome

Studio context/frame payloads are bounded to 16,384 bytes, JSON depth 8, and a single session consume; HB authority HTTP timeout is 8 seconds and response buffer 4096 bytes. These source facts do not prove actual revocation, online-source failure behavior, lease closure, overlap enforcement or race-free delivery.

Commands: read-only `Get-Content`, `rg`, `git rev-parse`, tracked `git status`, and `Get-FileHash` for the three source files. Build, tests, restore, runtime, Native/Race and qualification: `NotRun`; no graph traversal, WinUI access, activation or production changes. No current build claim. Parallel ownership was inferred only from the handoffs and working-tree status; other chats were not independently enumerated.

**Blockers / next owners:** CA supplies approved chain, credential references, DER pins, revocation source and availability/freshness policy; Host/Deployment supplies approved generation/window enforcement, live original-attempt lease/session and recovery mapping; Studio supplies caller-owned cancellation, generation selection and delivery outcome contract. Only then can owners perform reader-first validation of rotation, revocation, failure and recovery under the applicable test/runtime permissions. No `WriterReady`, `Integrated` or qualification verdict is asserted.
