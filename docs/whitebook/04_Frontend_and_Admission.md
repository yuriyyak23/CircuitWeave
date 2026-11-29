# Fail-closed Roslyn frontend

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Use CSharpCompilation, IOperation, ControlFlowGraph and explicit owned source/metadata/body references. Resolve exact assembly, definition, overload, generic context, body and IL/source provenance; existing HybridCPU Roslyn companion and NoHeap can inform this work without importing the VLIW backend.

## Non-negotiable invariants

Source syntax alone does not grant hardware support. Unknown intrinsics, checked faults, helper effects, heap, reflection, pointer, async, exceptions or dynamic identity cause refusal unless an explicit proven lowering exists.

## Current boundary

The bounded frontend and independent binding-source verifier are present; consult [status](../current/STATUS.md) for the review SHA and qualification state. Capture identity and exact source inputs are prerequisites, not semantic proof. For a generator-bearing capture, request construction fails closed when required generated output or an explicit zero-output observation is missing (`CWHLS1017`); see the [producer contract](../csharp-hls-producer.md). A successful candidate for a particular root is not support for arbitrary C# or a verified binding.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
