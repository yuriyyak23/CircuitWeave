# CW-INT-06 name-independent scalar projections

This focused S1/U4 fixture checks the generic scalar lowering path with source methods whose names do not select a lowering rule.

## Semantic scope

- `LowA` and alpha-renamed `LowB`: `ushort` (`u16`) to `byte` (`u8`) via unchecked narrowing (`trunc`, wrap overflow).
- `High`: `ushort` to `byte` after C# integer promotion and logical right shift by eight.
- All three graphs must be two-state, combinational, and free of state/effect nodes. Their input/output width and signedness are checked.
- A separate Roslyn compilation of the same source is invoked as the C# oracle. A small HWIR evaluator compares the candidate graph with that oracle over all 65,536 `ushort` inputs for each positive method.
- The renamed methods must normalize to the same typed graph; the high-byte semantic variant must differ.
- Checked narrowing and a mutable static write must refuse the CandidateOnly pure profile. Wrong-opcode/arity and wrong-input-width HWIR mutations must fail candidate validation.

The result is a focused CandidateOnly semantic fixture. It does not establish source revision, strict HWIR admission, RTL, or publication.

## Current-tree result · 2026-12-10

On SDK `11.0.101`, Release build exited 0 with 0 warnings and 0 errors. The runner exited 0; `LowA`, `LowB`, and `High` each matched a separately compiled C# oracle for all 65,536 inputs. Checked narrowing, mutable static state, an invalid operator/arity mutation, and an input-width mutation were refused. All three positive extractions remained `CandidateOnly`.

- [Build log](../../../artifacts/csharp-hls/semantic-slices/20261210-name-independent-scalar-current-tree-r2/build.log): 1,270 B, SHA-256 `735564c1df921e48ac46b66d1bfe84ea8341418da20a9332ce55c4cfd70f03ec`.
- [Run log](../../../artifacts/csharp-hls/semantic-slices/20261210-name-independent-scalar-current-tree-r2/run.log): 303 B, SHA-256 `c3383c3b5dd581f6e688705c395689d3e6dac023f7ed4eaf1648946dfd427356`.
- Fixture source SHA-256: `602215dd6c921a60760f41fef8002fe1b8756bcccf9fc1610b8243e0b30e433b`.

## Run

```powershell
dotnet build tests\CircuitWeave.CWINT06.NameIndependentScalar\CircuitWeave.CWINT06.NameIndependentScalar.csproj -c Release --no-restore -v:minimal
dotnet run --project tests\CircuitWeave.CWINT06.NameIndependentScalar\CircuitWeave.CWINT06.NameIndependentScalar.csproj -c Release --no-build
```
