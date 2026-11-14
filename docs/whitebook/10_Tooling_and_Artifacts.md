# Reproducible artifacts

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Store manifest authoring file, strict canonical bindings.lock, hwir.json, source maps, MLIR, RTL, IP lock, evidence reports and toolchain lock. Stable IDs and hashes distinguish source/semantic/IR/backend/provider/verification relationships.

## Non-negotiable invariants

No timestamp or absolute-path dependent digest. No transitive body import from metadata-only references. Never reuse unrelated cache keys. Toolchain upgrade invalidates unqualified evidence.

## Initial work

CLI verbs validate/resolve/analyze/elaborate/emit/verify.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
