# End-to-end pipeline

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

The binding/component path targets manifest validation, identity resolution and attribute consistency, source admission, component elaboration, HWIR validation, provider selection, lowering and independent verification. These are conceptual gates; not every route requires every stage or currently implements every gate. The separate captured C# HLS route explicitly creates a Core request and produces a candidate publication. See the [producer contract](../csharp-hls-producer.md) and [status](../current/STATUS.md) for actual interfaces and measured scope.

## Non-negotiable invariants

Diagnostics are actionable, refusal occurs before accepted RTL. Sources are bounded and owned; no framework filesystem discovery gives body admission. Component host execution requires trusted/isolated elaboration.

## Capture and publication

A capture preserves the selected project configuration and source/reference provenance. Generator observations must be attached where required before request creation. Core owns hardware admission and producer semantics; Studio initiates the workflow and consumes publication. Capture, a successful candidate publication, and independently verified RTL are distinct milestones; unavailable evidence does not promote one into another.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
