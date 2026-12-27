# PQ-07/08 · Studio Integration reader recheck

**ID:** PQ-07/08 Studio reader recheck; **owner:** Studio Integration + Host; **revision:** v1. **Status:** `Proposed` / `Blocked`; live evidence `EvidenceUnavailable`, execution `NotRun`.

Studio HEAD recorded for this review is `6ceb6e049b3174a174a54e1d95e06f241b94bcb7`; the Integration worktree has local modifications in the scoped project and they were preserved. The inspected allowed reader is `src/CircuitWeave.Studio.Integration/StudioG3TlsReceiver.cs`.

The static reader requires an approved client-leaf SHA argument and a server certificate, creates a TLS server callback that checks `SslPolicyErrors.None` and SHA-256 of the connecting certificate DER (lines 15–35), requires mutual TLS, TLS 1.3 and ALPN `cw-g3-provision/1` before reading session data (40–50), then matches the ExpectedContext and constructs a one-use `StudioG3AppliedPinSession` (51–64). This establishes a concrete Studio-side source path for the client-leaf comparison and shows the comparison precedes G3 payload admission.

The source does not establish independent custody or authority for `approvedClientLeafSha256`, nor does it produce a signed same-attempt receipt. The session's applied-pin checks and one-consume behavior are reader-local checks; ACK/Consume cannot be promoted to qualification evidence. Host's independent server-leaf input, the common session/attempt join, revocation freshness and an immutable receipt remain external. No live connection or positive/refusal execution is claimed.

Inputs: current queue, protected-host phase, Host recheck, current Studio Integration source and fresh handoff excerpts. Commands: read-only `git rev-parse`, scoped `git status`, `rg`, and `Get-Content`. No tests, build, restore or runtime; WinUI and its graph were not read or touched. No shared schema or production source was changed.

**Blockers:** independent client pin bytes/custody and approval, Host server-leaf counterpart, same-session/original-attempt binding, current revocation status and signed receipt mapping. **Next pool:** Studio/Host owners provide source-pinned deployment mapping and independent pin inputs; verifier reviews both observations against one tuple. Test owner retains the existing request and remains `NotRun`.
