# End-to-end pipeline

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Manifest parse/validate → exact identity resolution → attribute consistency → source semantic proof → independent component elaboration → HWIR type/temporal validator → IP contract/lock → CIRCT lowering → independent verification. Each phase emits immutable diagnostics and digests.

## Non-negotiable invariants

Diagnostics are actionable, refusal occurs before accepted RTL. Sources are bounded and owned; no framework filesystem discovery gives body admission. Component host execution requires trusted/isolated elaboration.

## Initial work

CLI surface and staged CI gates P0-P10.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
