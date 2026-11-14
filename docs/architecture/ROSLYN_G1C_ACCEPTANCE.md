# G1c exact Roslyn method selector — implementation and qualification

Base: `main` 1c3add6d753316483bf801750a826026d621162d. Reference: Whitebook v0.2 §15.2–15.7 and §18; ADR-0010; Roadmap BIND-002/003/004/006. This PR is independent of PR #6, and neither is yet an integrated Golden source-closure resolver.

| Method | Requirement | Implementation | Test | Acceptance boundary |
|---|---|---|---|---|
| `ResolveExactMethod` | BIND-002 exact overload including full parameter/return names and arity | Roslyn compilation, ordinary-method + non-generic signature filter | synthetic 2-overload positive / wrong parameter / return | exact method selector only |
| `ResolveWithEvidence` | BIND-003 wrong assembly refuses | explicitly requires compilation-primary assembly and source syntax | synthetic wrong assembly / path | no metadata-only body admitted |
| `ResolveWithEvidence` | BIND-004 missing owned body refuses | exactly one C# method declaration with body/expression-body | abstract method negative test | body exists, but transitive dependencies not yet proven |
| `ComputeSourceDigest` | BIND-006 source drift | SHA-256 of decoded Roslyn syntax-tree text | one-token mutation / mismatched digest | not raw Git blob SHA; normalization policy must be pinned |
| `ComputeSymbolDigest` | stable exact symbol ID | domain separated signature + compilation source text digest + declared repo/commit/path | wrong symbol digest refusal and replay | declared Git commit is a pin, not independently authenticated |
| `CanonicalType` | special types must match metadata (e.g. `System.UInt64`) | Roslyn SpecialType mapping independent from C# aliases | positive ulong overload | advanced generic/array/reference signatures still require qualification |
| `RoslynHardwareBodyInspector.AnalyzeBody` | IOperation/CFG effect and fault analysis | **Not implemented; fails closed** | Not run | No-Go |
| `HardwareBindingResolver.Resolve` | transitive owned method bodies and all references | **Not implemented; fails closed** | Not run | No-Go |
| `HardwareVerificationLadder` | independent Golden↔RTL equivalence | **Not implemented** | Not run | No-Go |

The executable `CircuitWeave.Roslyn.Identity.Smoke` compiles a **synthetic** C# file with two `AddWord` overloads. It does not compile or alter Golden HybridCPU-v2. No successful selector result grants authority for accepted RTL or verified binding status. Compiler parse options, referenced assemblies, generated files, exact commit checkout, external body dependencies and effects still require explicit provenance and proof. There is no silent fallback to dynamic dispatch or metadata-only methods.

Commands in GitHub CI: `dotnet restore CircuitWeave.slnx`, `dotnet build CircuitWeave.slnx --no-restore --configuration Release`, `dotnet run --no-restore --configuration Release --project tests/CircuitWeave.Roslyn.Identity.Smoke/CircuitWeave.Roslyn.Identity.Smoke.csproj`. Local .NET SDK / CIRCT / Verilator unavailable and `dotnet test` not executed. Consult live Actions status for the tested commit.

**Go:** exact-selector negative and replay smoke green. **No-Go:** body closure, HWIR, CIRCT, RTL equivalence, full CPU.
