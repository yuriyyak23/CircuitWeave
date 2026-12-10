# Linux candidate RTL verifier v1 smoke

This focused smoke exercises only the explicit Prototype/CandidateOnly RTL simulation boundary. It consumes externally pinned profile and tool hashes, exact RTL bytes, and never invokes Icarus or VVP outside the isolated ToolBridge runner. The deterministic oracle checks all 65,536 `ushort` values against their low byte. A `[7:0]` to `[6:0]` mutation must fail.

Run only on the approved root-owned Linux cgroup-v2 + bubblewrap host. Usage:

```text
CircuitWeave.ToolBridge.LinuxCandidateVerifierV1.Smoke <profile.json> <profile-sha256> <candidate.sv> <run-id> <request-sha256> <source-sha256> <symbol-sha256> <output-root> <output-name> <iverilog-sha256> <vvp-sha256>
```

The profile is read from its exact bytes and externally pinned SHA. The smoke first simulates and atomically records those exact RTL bytes, then changes `[7:0]` to `[6:0]` and requires simulation failure with no mutant publication while the previous successful evidence remains byte-identical. Keep generated evidence under `TempEnv`; do not overwrite an existing output directory. This smoke does not establish source-to-RTL mapping or qualification.
