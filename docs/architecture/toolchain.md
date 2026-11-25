# .NET 11/C# 15 and RTL toolchain

Static review baseline: `66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c` (2026-11-26). See [current status](../current/STATUS.md).

| Layer | Declared identity / scope | Evidence |
|---|---|---|
| CW SDK host | 11.0.100 stable; rollForward=disable, allowPrerelease=false | [global.json](../../global.json) |
| Implementation | net11.0, LangVersion 15.0, deterministic build setting | [Directory.Build.props](../../Directory.Build.props) |
| NuGet Roslyn | Microsoft.CodeAnalysis 5.12.0 central version | [Directory.Packages.props](../../Directory.Packages.props) |
| SDK Roslyn | direct Microsoft.CodeAnalysis and CSharp references under MSBuildSDKsPath/../Roslyn/bincore, Private=true | [frontend csproj](../../src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj) |
| Hardware C# | bounded independently admitted source profile, not all C# 15 | [Roslyn verifier](../../src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs) |
| Golden reference | RC2 11.0.100-rc.2.26504.105 at [reference snapshot](https://github.com/yuriyyak23/HybridCPU-v2/blob/6946ccab9d888f7dae0a4d8e18480f436138acd9/global.json) | each lane needs independent approval |
| Studio host | stable 11.0.100 at [reviewed snapshot](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/6aaff761421b8c66e432d8618f5cfd5685e9fa1f/global.json) | not a CW dependency |

Mixed Roslyn declarations do not establish the resolved graph or an assembly conflict. Restore, ResolveAssemblyReference/binlog, runtime load identity and cross-repository compatibility are NOT RUN in this review. RC2 historical receipts retain their original SDK/runtime/command identity.

CIRCT is an interchangeable adapter; dialect/executable identities must be pinned. Production EmitAsync refuses HWC0709; MLIR.NET and native C API experimental adapters are unqualified. Candidate lowering is not accepted RTL. Build success is not synthesis or equivalence. Native simulation, formal, synthesis and STA require independently reviewed profiles and isolation. See [ToolBridge](ToolBridge_And_Orchestration.md) and [status](status-and-proof.md).
