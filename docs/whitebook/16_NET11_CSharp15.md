# .NET 11 compiler host

**CircuitWeave Whitebook v0.2** · .NET 11 host · architecture/design, not implemented compiler.

## Contract

Target .NET 11 and C# 15 for compiler tooling and component authoring. Host may use modern language features, typed DTOs and STJ. Hardware source profile is a separately versioned restricted subset. Pin SDK/Roslyn tools, preserve Golden ISE SDK RC2 comparison lane.

## Non-negotiable invariants

Do not treat all C#15 constructs as hardware. Current repo SDK version is pinned to an explicit RC2 build; upgrading requires compatibility qualification. Build success not RTL equivalence.

## Initial work

Avoid external dependencies in scaffold until a compatible pinned NuGet package is approved.

## Related sources

- [HybridCPU-v2 frozen snapshot](https://github.com/yuriyyak23/HybridCPU-v2/tree/6946ccab9d888f7dae0a4d8e18480f436138acd9)
- [Microsoft.UI.Reactor](https://devblogs.microsoft.com/ifdef-windows/microsoft-ui-reactor-a-c-first-way-to-build-winui-apps/)
- [CIRCT](https://circt.llvm.org/docs/)
- [Project roadmap](../roadmap/circuitweave/README.md)
