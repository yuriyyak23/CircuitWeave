# Direct branch alias refusal probe (goto)

Diagnostic fixture for the `BuildDirectBranchReturns` conditional-target alias guard. The source sends both arms of `if (condition)` to the same `Join` label. The pinned Roslyn CFG has two `Regular` successors from block 1, both referencing block 2.

With SDK `11.0.101` and the Core repository `global.json`, isolated restore, Release build and run each exited 0. Legacy `BuildDirectBranchReturns` refused with `BIRCFG0001` and the exact message `Conditional branch targets or predicate type are outside the scalar DAG profile.` Shared `BuildPureAssignmentCfg` also refused with `BIRCFG0001`, with the exact message `CFG contains a loop, exception/unsupported edge, effectful branch, or non-scalar return.` This records two refusal-profile observations only; it is not lowering equivalence or admission evidence.

- Receipt: [receipt.json](../../../artifacts/csharp-hls/semantic-slices/20261212-bir-direct-branch-alias-goto-probe-r1/receipt.json)
- Isolated restore/build/run outputs: `TempEnv/bir-direct-branch-alias-goto-probe/`
- `dotnet restore` and `dotnet build` use `MSBuildProjectExtensionsPath`, `BaseIntermediateOutputPath` and `BaseOutputPath` under that isolated directory.
