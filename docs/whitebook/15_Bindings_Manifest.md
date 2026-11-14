# Manifest-first normative contract

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

A binding maps source symbol identity (repository/commit/assembly/type/member/exact signature, body digest) to hardware semantic contract, chosen implementation, policy and evidence. Separate authoring manifest, deterministic lockfile and proof evidence. Status proposed, blocked or verified.

## Non-negotiable invariants

proposed and blocked never produce accepted RTL. Status verified is not trusted if proof references are stale or incomplete. Manifest schema alone is not semantic admission. Unknown sources and mismatched overloads refuse.

## Initial work

Example AddWord proposed; scheduler and SRF blocked until temporal/memory proof.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
