# G1d: bounded Roslyn source-owned call-graph preflight

Base `main`: `fedad52b3bff56fc2beac06d152b38c2f9eddd88`, after merged PR #7.

**Scope:** narrow dependency-inventory preflight. It is not yet exact Git commit/PE provenance, `IOperation` effect admission, canonical `bindings.lock` promotion, or C#→RTL equivalence.

| Method | Requirement | Implementation | Test | Go/No-Go |
|---|---|---|---|---|
| `RoslynOwnedBodyClosureAnalyzer.Analyze` | Deterministically enumerate helpers and source body references | Roslyn symbol resolution for every invoked method; sorted method/edge graph | synthetic `AddWord→SignExtendWord` (2 methods) | Go for call-graph *inventory* |
| `Analyze` | Fail closed on unowned bodies | Check primary assembly, exactly one method declaration with body, compilation tree membership and SHA-256 tree pins | external `Math.Abs`, missing pin, source mutation | Refuse `HWC0301–0303` |
| `Analyze` | Prohibit recursive/dynamic unresolved call graph | Reject virtual, abstract, generic, delegate dispatch and recursive references | virtual method, recursion | Refuse `HWC0304/HWC0306` |
| `Analyze` | Resource boundedness and reliable semantic model | Max 1..4096 methods, compilation error refusal, cancellation | method-budget and invalid C# | Refuse `HWC0305/HWC0307` |
| `RoslynOwnedBodyClosure.CanonicalDigest` | Stable replay | SHA-256 domain separated, sorted inventory, body fingerprints | repeated analysis same digest | Go for deterministic data only |
| Golden compile, source provenance, transitive effects | Real frozen `ScalarAluOps.AddWord` | **Not implemented** | **Not run** | No-Go for admitted Golden |
| `IHardwareFrontend.Extract` | `IOperation`/CFG lowering | **Not implemented** | **Not run** | No-Go for RTL |

The smoke deliberately uses a **synthetic C# class** matching the two-function AddWord call shape, not the Golden ISE. Full `Compilation` ownership must later be anchored to actual checkout commit, deterministic Roslyn options and exact metadata file hashes. Any unsupported software semantics inside a syntactically owned body still needs explicit IOperation/effect analysis and cannot become HWIR by virtue of this preflight.

Expected CI:
```sh
dotnet restore CircuitWeave.slnx
dotnet build CircuitWeave.slnx --no-restore --configuration Release
dotnet run --no-restore --configuration Release --project tests/CircuitWeave.Roslyn.Closure.Smoke
```

Go only for a bounded deterministic call-graph inventory after successful CI and negatives. No-Go for verified binding, accepted RTL or synthesizable CPU.
