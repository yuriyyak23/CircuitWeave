# Reproducible artifacts

**CircuitWeave Whitebook v0.2 adaptation** · Design intent; implementation and qualification are tracked separately in [current status](../current/STATUS.md). Original-source parity remains `UNVERIFIED_MISSING_SOURCE`.

## Contract

Store manifest authoring file, strict canonical bindings.lock, hwir.json, source maps, MLIR, RTL, IP lock, evidence reports and toolchain lock. Stable IDs and hashes distinguish source/semantic/IR/backend/provider/verification relationships.

## Non-negotiable invariants

No timestamp or absolute-path dependent digest. No transitive body import from metadata-only references. Never reuse unrelated cache keys. Toolchain upgrade invalidates unqualified evidence.

## Handoff and availability

The candidate HLS workflow uses capture, generator observations where required, an explicit Core producer request and publication; see the [producer contract](../csharp-hls-producer.md). Exact CLI commands and formats must be taken from that contract and the implementation, not inferred from this design chapter. Large logs/proofs may live outside Git; retain resolvable evidence references and digests, and mark an unavailable artifact as unassessed rather than silently accepting its claim.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
