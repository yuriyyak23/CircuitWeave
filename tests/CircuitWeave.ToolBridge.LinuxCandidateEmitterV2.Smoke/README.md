# Linux CandidateOnly RTL ToolBridge v2 smoke

This focused smoke runs only in the pinned WSL Linux environment. It uses a
fake, hash-pinned emitter to test the cgroup-v2 + bubblewrap boundary. The fake
tool writes a constant fixture and is not RTL or firtool evidence.

The host request must explicitly set `requestedMode=Prototype`; the profile and
receipt must echo `effectiveMode=Prototype`. Tests cover a profile SHA refusal,
mode mismatch refusal, read-only input, network isolation, bounded host-mounted
tmpfs output, cgroup limits, cgroup cleanup, and receipt hashes.

The runner emits `CandidateOnly` under a Proposed profile. It does not activate
the production host or publisher and does not qualify any emitter.
