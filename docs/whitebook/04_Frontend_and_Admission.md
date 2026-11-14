# Fail-closed Roslyn frontend

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Use CSharpCompilation, IOperation, ControlFlowGraph and explicit owned source/metadata/body references. Resolve exact assembly, definition, overload, generic context, body and IL/source provenance; existing HybridCPU Roslyn companion and NoHeap can inform this work without importing the VLIW backend.

## Non-negotiable invariants

Source syntax alone does not grant hardware support. Unknown intrinsics, checked faults, helper effects, heap, reflection, pointer, async, exceptions or dynamic identity cause refusal unless an explicit proven lowering exists.

## Initial work

First admit AddWord, SignExtendWord, SubWord and negative cases.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
