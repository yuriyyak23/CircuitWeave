# Independent verification ladder

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Separate syntax/schema checks, source-identity resolution, semantic admission, canonical HWIR, independent C# golden vectors, RTL simulation, bit-vector formal, sequential proof, retire/memory traces, synthesis and STA/PPA. Evidence references include exact hashes and commands.

## Non-negotiable invariants

EQY compares RTL designs, not arbitrary C# automatically. Passing lint is not C#↔RTL proof. Injected wrong sign extension must be detected. Verification code does not rewrite hardware semantics.

## Evidence availability and scope

Record the exact input, tool and artifact identities, method, commands, result and proof scope. Large logs, proofs and evidence may be held outside this repository; absence from Git alone does not establish failure or nonexistence. Without retrievable and validated evidence linked to the exact subject, its result is **unavailable or not independently assessed**, not verified. A structural candidate, schema pass or successful producer run is not independent C#↔RTL equivalence. See [status](../current/STATUS.md) for dated qualification and blockers.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
