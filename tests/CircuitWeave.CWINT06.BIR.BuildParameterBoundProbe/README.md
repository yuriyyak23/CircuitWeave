# Legacy/shared configured parameter-bound probe

This standalone SDK `11.0.101` fixture isolates the valid configured parameter-count boundary for the bounded single-diamond builders. Its exact source has three parameters and one direct byte merge.

With `maxParameters: 2`, legacy `Build` refuses with `BIRCFG0001` / `Method signature is outside the bounded scalar CFG experiment.` The shared `BuildPureAssignmentCfg` also refuses with `BIRCFG0001`, preserving its distinct reason `Method signature is outside the bounded pure assignment CFG experiment.` With `maxParameters: 3`, both paths accept and validate the same exact symbol; an independent compiled-C# oracle and BIR interpreter agree across all 131,072 `bool × byte × byte` inputs.

This checks one configurable signature-boundary case only. The full legacy refusal/reason profile remains open, `Build` remains unmigrated, and this result does not establish production admission or HWIR/RTL/Studio evidence.

Use the isolated `TempEnv/bir-build-parameter-bound-probe-r1` restore, intermediate and output paths. The immutable run receipt is `artifacts/csharp-hls/semantic-slices/20261212-bir-build-parameter-bound-r1/receipt.json`.
