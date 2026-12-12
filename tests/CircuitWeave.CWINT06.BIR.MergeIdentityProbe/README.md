# BIR weighted merge identity probe

This standalone SDK `11.0.101` diagnostic checks the exact eight-merge fixed-diamond profile through legacy `Build` and `BuildPureAssignmentCfg`. Each branch assigns a distinct byte expression to every local, and the return expression gives those locals distinct weights. The probe verifies each merge's predecessor keys and typed incoming values, validates both BIR graphs, compares an independent BIR interpreter with the compiled C# source over all `bool × byte × byte` inputs (131,072 vectors), and detects structurally valid same-typed swaps between adjacent merge identities in both graphs.

Run with restore, intermediate files, and outputs isolated under `TempEnv/bir-merge-identity-probe` using the pinned root `global.json`. This is `DiagnosticOnly/NotAdmitted`; it establishes only this pinned source/profile. It does not close the full legacy refusal profile, authorize migration of `Build`, change production admission, or imply HWIR/RTL/Studio evidence.

The immutable run receipt is `artifacts/csharp-hls/semantic-slices/20261212-bir-merge-identity-r1/receipt.json`.
