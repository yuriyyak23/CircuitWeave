# Core R51 — Roslyn pure scalar SSA dependence extraction

Date: 2026-12-14 (Europe/Moscow)

## Revision and scope

Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` (unchanged); SDK `11.0.101`, `rollForward=disable`. This adds a second pure non-memory dependence shape using the existing Roslyn scalar SSA builder. It is an experiment in the behavioral prototype test project; no public contract, schema, production admission, canonical HWIR, RTL, or scheduler-selection path changed.

Exact method: `Fixture.Mix(int, int, int)`, documentation ID `M:Fixture.Mix(System.Int32,System.Int32,System.Int32)`. Its `MethodDeclarationSyntax.ToFullString()` SHA-256 is `0517d735cf1c09499466b1e4d813166e2a7bc18595aaeed5bf278b3399e009ed`. The pinned straight-line body performs independent `unchecked(a+b)` and `unchecked(b*c)` computations, then combines their values with `unchecked(left+right)`. Roslyn scalar BIR represents the three parameter reads as explicit `Argument` SSA nodes and emits three typed Int32 operations (`Add`, `Multiply`, `Add`). The projected schedule contains only those three operations and derives exactly two `Value` edges from the independent Add and Multiply into the final Add. Operation delay estimates and clock period are explicit diagnostic profile inputs; they are not inferred from source.

The source-pinned compiled method matched the independent unchecked C# expression on all 729 triples in `[-4,4]^3`. The digest-bound certificate was independently checked with `ScheduleCertificateVerifier` and passed feasibility. Arithmetic mutation changes the exact source pin; a helper-call form is refused by the existing scalar builder; changing the dependency manifest makes the prior certificate stale. No CFG, state ordering, memory, or loop-carried dependency is projected. Two source shapes are not a generalized grammar or held-out profile qualification.

## Verification

- `dotnet --version` — `11.0.101`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -v:q` — exit 0; 0 warnings, 0 errors. Log `TempEnv/r51-final-build.log`, 152 B, SHA-256 `4EBFE8D41A75E649FFC32238BF1EB7C3B39BEB7C98DAC74E51A8932E5F7C92D5`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore -- --typed-dependence-only` — exit 0; includes R50 and R51 source-pinned dependence checks. Log `TempEnv/current-head-r51-targeted.log`, 860 B, SHA-256 `481A9F8940EBCE617C52C3A514C2A3D5F038E55472B6213A28AE0AABC9E70254`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore` — exit 0; full existing behavioral, memory, CFG, BIR/HWIR/MLIR suites passed, including R51's 729 oracle cases. Log `TempEnv/current-head-r51-runner-final.log`, 16,121 B, SHA-256 `FDF8B3649A6D1A272BDE2BBE3F70253D49377EBCBACAA4A3BE6F4CF144B636BF`.
- `git diff --check` — passed; only Git LF→CRLF working-copy notices were reported.

## Status and next dependency

R51 is `DiagnosticOnly/FeasibilityOnly`; scheduler selection and production admission `NotRun`; HWIR/RTL `NotRun`. Continue with held-out pure source forms, checking source-to-SSA bindings and static operation properties across Add/Convert and other individually supported rows. Keep CFG and memory scheduling excluded until their dependencies and contracts are established; timing continues to come from an explicit profile. The pinned CIRCT SSP CLI versus library feasibility comparison remains open.

## HardwareBridge and qualification

Current HardwareBridge HEAD remains `46c816984de3161f35cf8a5cfd95f104c7706d25`, SDK `11.0.101`, seven dirty paths. The current R18 four-entrypoint graph report (`55d58f225a2d5afd0c27f0536c0c7d60f1e6008d227cbb4b5c5c4edb74acf8fd`) does not establish an independent production capture host. ADR-0028 remains Proposed/Pending with no recorded owner approval. R15 disposable direct-Csc evidence shows consumption in that invocation only; R37 demonstrates path retargeting and mutate/revert conditions that pre/post hashes or held file handles alone do not rule out. Production writer/host `NotRun`, real production Csc consumption `NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall qualification `NotEstablished`. Owners for retry: Core Project/Evidence and Contracts/Trust, Universal HardwareBridge Capture, Windows Host, and independent verifier; prerequisite is explicit ADR-0028 owner disposition plus an approved mechanism binding path resolution and exact bytes through the real child process exit. Do not infer missing artifact bytes from historical hashes.
