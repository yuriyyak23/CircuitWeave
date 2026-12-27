# PQ-07/08 reader contract · TLS/mTLS, ExpectedContext and readiness

- **ID:** `PQ-07-08-reader-contract-20261227-01`
- **Owner:** Host + Studio Integration/UIv2
- **Status:** `Proposed / ReaderReady (static) / Blocked (live)`
- **Writer:** inactive. This document grants no transport, supervisor, publication, qualification or capability authority.
- **Revision basis:** Core `fb14dc894e8575fa357df9a5c48bbfc1c842d126`, HB `add92ff373951a41771e220d9dcc04cf1c284b41`, Studio `5f5e585dc2e4df16150e2b675903fc32a79ad961`.

## Exact reader inputs

The contract is derived from these existing reader paths:

* HB `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/RemoteWorkspaceAuthority.cs` (`FromDeployment`, machine policy parsing, HTTPS server-leaf pinning and challenge-bound authority exchange).
* Studio `src/CircuitWeave.Studio.Integration/StudioG3TlsReceiver.cs` and `StudioG3AppliedPinSession.cs` (TLS receiver, context matching and one-use frame reader).
* Studio `src/CircuitWeave.Studio.Integration/CSharpHlsRunPolicyCapability.cs` (readiness projection).

No credential, private key, CA, deployment manifest, DER pin or approval was available to this preparation. Those are external inputs and remain blockers.

## PQ-07 transport reader

The versioned application protocol is `cw-g3-provision/1` over TLS 1.3. The Studio receiver requires a caller-owned stream, a server certificate with private key, an independently supplied SHA-256 of the client leaf DER, and an independently supplied `ExpectedContext`. It requires mutual authentication, TLS 1.3, the exact ALPN, online revocation checking, and a 30-second maximum session timeout. The client leaf pin is compared to the raw certificate DER hash; it is never derived from the handshake. The current receiver API does not accept a separate server-leaf pin; the server certificate therefore remains a deployment input and the independent server/client DER-pin pair is a live blocker until the deployment binding supplies both pins.

The receiver then accepts exactly one `CW-G3-SESSION/1` context and one bounded `CW-G3-PINS/1` frame. Context JSON has no duplicate or unknown fields and must contain:

`challenge`, `invocation`, `attempt`, `manifestSha256`, `runtimeLockSha256`, `supervisorApprovalSha256`, `producerExecutableSha256`, `producerImageSha256`, `producerSourceSnapshotSha256`, `requestPins`.

`requestPins` contains `requestSha256`, `snapshotSha256`, `producerImageSha256`, `producerSourceSnapshotSha256`, `semanticProfile`, and `sessionBytesSha256`. Invocation and attempt are canonical non-empty GUIDs. All digest pins are lower-case SHA-256 values; producer image/source values must agree between the outer context and request pins.

The applied frame is schema `circuitweave.g3-applied-pin-handoff/v1`. It is authenticated with the 32-byte session key using HMAC-SHA256, is limited to 16,384 payload bytes, and must match the original challenge, invocation, attempt, runtime/supervisor/producer pins and request pins. Applied policy requires a session lock for every mode except Prototype and an independent decision for Qualification. The receiver writes a one-byte ACK only after `Consume` and publication-reader validation succeed; ACK means consumed, not qualified or published.

## One-consume and failure semantics

`StudioG3AppliedPinSession.Consume` atomically marks the session consumed before parsing. A second call, a closed session, cancellation, expiry, malformed frame, HMAC mismatch, context mismatch or publication mismatch refuses. The session key is zeroed on disposal and the receiver rejects trailing bytes before orderly shutdown. Timeout or revocation does not permit retry or a second consume. Any uncertain delivery keeps the original session/staging state for an owner-controlled diagnostic read; it does not create a new claim.

**ACK ordering clarification (`PQ18-PQ07-ACK-20261227-01`):** static source at Studio `76ffca4459ac417b072cc06288601538a0dad062`, [`StudioG3TlsReceiver.cs` lines 64–74](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/StudioG3TlsReceiver.cs#L64), calls `Consume`, checks cancellation, writes and flushes ACK, then reads for trailing data, awaits TLS shutdown, checks cancellation again and returns. Trailing data, cancellation, I/O or shutdown failure can therefore surface after an ACK was written; successful `ReceiveAsync` return is later than ACK. ACK is evidence of consumption at that boundary, not proof of trailing-data validation, orderly shutdown, final delivery, publication or qualification. This clarification describes the inspected receiver only; caller recovery and durable delivery semantics remain an external Host/Studio contract, not established by this source review. No runtime outcome is claimed.

HB authority operations use a fresh random challenge per exchange and bind the signed request and response. `RemoteWorkspaceAuthority` accepts only an external HTTPS endpoint, a pinned server leaf (with an explicitly approved next pin for rotation), a protected secret file and a unique slot. This authority client currently authenticates with the protected signed secret rather than a client certificate; it is therefore not a substitute for the G3 mTLS transport. An ambiguous advance is reconciled by one authenticated read; it never repeats the compare-and-swap. This authority exchange is separate from the G3 applied-pin reader and cannot manufacture G3 credentials or pins.

## PQ-08 supervisor boundary

The reader accepts no claim that a WSL process, bubblewrap wrapper, intermediary PID or delivery claim is the final guest authority. A writer may be connected only after an approved deployment, pinned launcher/image/runtime, UID/GID/cgroup policy, exclusive IPC endpoint and live child lifetime are supplied and independently observed. Until then the protected supervisor capability is absent and the result is `Blocked / EvidenceUnavailable`.

## Readiness projection

`CSharpHlsRunPolicyCapability.Assess` is a pure, read-only projection. It may return `LegacyRouteOnly` for the unconditional legacy route or diagnostics such as `ExpectedPinsUnavailable`, `PassiveObservationUnavailable`, `RuntimePinsMismatch`, `ObservationNotCurrent` and `PassiveMatchUnapproved`. Even an exact fresh passive match has no `Approved` or `Available` branch. A requested explicit mode therefore stays unavailable unless a real provider supplies the full scope, independent pins and current observation. UIv2 must display requested mode, route status, diagnostic, missing inputs and `CandidateOnly` independently; it must not turn this projection into a capability or qualification verdict.

## Limits and refusal matrix

| Item | Bound / refusal |
|---|---|
| TLS | TLS 1.3, ALPN `cw-g3-provision/1`, mTLS required, online revocation, timeout ≤30 s |
| Context | JSON depth ≤8, exact field set, payload ≤16,384 bytes, no duplicate fields |
| Applied frame | HMAC-SHA256, 32-byte key/tag, one frame, no trailing data |
| Digest pins | 64 lower-case hex characters; independent DER bytes required |
| Authority | HTTPS only, non-loopback, protected secret, unique slot, pinned leaf/next leaf |
| Consumption | exactly one `Consume`; no retry after timeout, cancellation or unknown outcome |
| Capability | no provider or missing approved pins ⇒ unavailable; no implicit downgrade |

## Evidence and blockers

Static reader paths are linked above. No TLS session, signed deployment, approved credentials, independent DER pin package, protected guest supervisor, shutdown/revocation replay or UIv2 runtime replay was run. Tests and restore were intentionally not run under the task constraints. Status remains `Proposed / ReaderReady (static) / Blocked (live)`; writer activation and capability promotion require the external credential/pin and supervisor inputs.
