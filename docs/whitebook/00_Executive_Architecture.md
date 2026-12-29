# Architectural foundation

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`. This is a design reference and does not supersede current RepairPlan evidence.

## Contract

For HybridCPU-specific work, the pinned Golden ISE is the independent architectural reference. General C# hardware compilation is not limited to HybridCPU. Attributes express intent; bindings record inspectable relationships; component elaboration builds structure; HWIR represents hardware semantics; backend/provider details remain separate; independent verification gates acceptance.

## Non-negotiable invariants

Source code must remain unchanged; use explicit source/body ownership. Status proposed/blocked/verified is distinct from proof scope. No direct VLIW ISA IR to RTL emission. Isolate all target-dependent details behind backend/provider contracts.

## Implementation and evidence boundary

The repository contains bounded Roslyn, HWIR, pass, producer and publishing implementations. Their presence does not qualify an entire compiler or CPU. The [current status](../current/STATUS.md) records the scope and dated evidence; the [C# HLS producer contract](../csharp-hls-producer.md) documents the candidate route. Production native CIRCT and independently accepted RTL remain blocked in that status record.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Текущее состояние](../current/STATUS.md)
