# Linux CandidateOnly RTL ToolBridge v2 smoke

This focused smoke runs only in the pinned WSL Linux environment. It uses a
fake, hash-pinned emitter to test the cgroup-v2 + bubblewrap boundary. The fake
tool writes a constant fixture and is not RTL or firtool evidence.

The host request must explicitly set `requestedMode=Prototype`; the profile and
receipt must echo `effectiveMode=Prototype`. The public runner accepts exact
profile bytes and an external SHA pin, with no overload that accepts a directly
constructed profile object. Every temporary, output, cgroup, and toolchain
directory must be root-owned and not group/other writable. The upstream
`requestSha256` is preserved byte-for-byte in the receipt. A separate
`invocationSha256` is SHA-256 over
`circuitweave.linux-rtl-tool-invocation/v2\n` followed by canonical UTF-8 JSON
for schema, requested mode, run ID, upstream request digest, source and symbol
digests, exact MLIR digest and byte length, and candidate output directory.

Tests cover profile byte binding, direct/mutated profile refusal, request digest
mismatch, mode mismatch, read-only input, network isolation, bounded host-mounted
tmpfs output, cgroup limits, cleanup failure, cancellation, no publication on
failure, last-good sentinel preservation, and receipt hashes. Cgroup removal,
output unmount, and temporary directory removal must finish before the candidate
directory is atomically published.

The runner emits `CandidateOnly` under a Proposed profile. It does not activate
the production host or publisher and does not qualify any emitter.
