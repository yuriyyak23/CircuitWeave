# Independent verification ladder

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Separate syntax/schema checks, source-identity resolution, semantic admission, canonical HWIR, independent C# golden vectors, RTL simulation, bit-vector formal, sequential proof, retire/memory traces, synthesis and STA/PPA. Evidence references include exact hashes and commands.

## Non-negotiable invariants

EQY compares RTL designs, not arbitrary C# automatically. Passing lint is not C#↔RTL proof. Injected wrong sign extension must be detected. Verification code does not rewrite hardware semantics.

## Initial work

Evidence/status promotion; verify toolchain and target separately.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
