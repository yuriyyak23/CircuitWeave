# Reactor-inspired declarative hardware authoring

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

HwComponent.Describe(context) constructs a static hierarchical hardware graph. Factories Module, Instance, Input, Output, Reg, Memory, Channel and Connect describe topology. Host C# elaboration is performed once, not each CPU tick. Components may be composed without linking Golden ISE.

## Non-negotiable invariants

Elaboration must be deterministic and finite; no hidden environment/filesystem/time/random effects. Seal, validate, normalize and freeze before backend. An instance is not a subroutine call; register updates require clock/edge/reset.

## Initial work

Sketch Counter, ALU cluster and CPU top components with all ports.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
