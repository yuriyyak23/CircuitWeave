# Architectural foundation

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Golden HybridCPU ISE owns functional/architectural semantics; Attributes express intent; Bindings Manifest establishes exact, inspectable links; HwComponent builds structure; portable HWIR owns hardware meaning; CIRCT and IP providers are replaceable; verification independently gates acceptance.

## Non-negotiable invariants

Source code must remain unchanged; use explicit source/body ownership. Status proposed/blocked/verified is distinct from proof scope. No direct VLIW ISA IR to RTL emission. Isolate all target-dependent details behind backend/provider contracts.

## Initial work

Architecture-first repository skeleton. First demonstrator: AddWord signed 32→64 wrap semantics.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
