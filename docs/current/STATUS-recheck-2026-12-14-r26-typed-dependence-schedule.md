# Core R50 — source-pinned typed dependence projection

Date: 2026-12-14 (Europe/Moscow)

## Revision and scope

Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` (unchanged); SDK `11.0.101`, `rollForward=disable`. This diagnostic slice projects typed dependencies for one exact straight-line Roslyn method and cross-checks a supplied feasibility certificate. No production contract, schema, scheduler selection, frontend admission, HWIR or RTL path changed.

The fixture is `Fixture.Accumulate(ref ushort state, byte delta)` with DocumentationCommentId `M:Fixture.Accumulate(System.UInt16@,System.Byte)`. The SHA-256 `0d8803a9b79e1ef71ef2ea84ac304a46e99799f5d95f775e6bd5d6b784bb2efd` covers Roslyn `MethodDeclarationSyntax.ToFullString()`. Eight typed operations express state read, numeric converts, Add, state write and a post-write read. Six SSA `Value` edges are extracted; two state `EffectOrder` edges and their one-cycle minimum separation are explicit fixture-profile inputs, not timing inferred from C#.

Source-scoped operation IDs and the problem digest bind the supplied certificate. The independent verifier checks feasibility; it does not extract dependencies or choose a schedule. Refusals cover dropped, reversed and extra edges, stale source/model/operation/profile identity, arithmetic and operand mutations, changed delay/latency, stale certificate digest, missing assignment and an invalid effect cycle. Memory and CFG scheduling are excluded.

## Verification

- `dotnet --version` — `11.0.101`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -v:q` — exit 0; 0 warnings, 0 errors. Log `TempEnv/r50-final-build.log`, 152 B, SHA-256 `3117540B75E63FF4399BBF0B148DAE46D29EC78D84BAB0E3D5DBE2DC395F1ACF`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore -- --typed-dependence-only` — exit 0. Log `TempEnv/current-head-r50-targeted.log`, 494 B, SHA-256 `8DAA29803AAB0497594845EDF8E148DCCFCFDFA8C334442E5A8CC4AA1177CC02`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore` — exit 0; the full runner includes R50 and existing behavioral suites. Log `TempEnv/current-head-r50-runner-final.log`, 15,755 B, SHA-256 `FF52861F448846007BAA5D22115AE10263BB925F3317C419AA9599B5F99BB13A`.
- `git diff --check` — passed; line-ending notices only.

## Status and next dependency

`DiagnosticOnly`; schedule certificate is `FeasibilityOnly`; scheduler selection and production admission `NotRun`; canonical HWIR/RTL `NotRun`. No memory or CFG scheduling is established. Continue exact source-bound dependence extraction for supported pure/non-memory typed SSA and independent certificate cross-checks. Keep memory and CFG scheduling out until their contracts are separately established. ADR-0020 still blocks production memory admission.

## HardwareBridge and qualification

The independent current-HardwareBridge recheck remains R18: HEAD `46c816984de3161f35cf8a5cfd95f104c7706d25`, seven dirty paths, SDK `11.0.101`; report SHA-256 `55d58f225a2d5afd0c27f0536c0c7d60f1e6008d227cbb4b5c5c4edb74acf8fd`. No independent production capture host was found within the evaluated entrypoint graphs. Production writer/host `NotRun`, real Csc consumption `NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, qualification `NotEstablished`. ADR-0028 owner decisions and approved same-run observer/path-byte stability through child exit remain required; strict `CWHLS1017` and `sdkClosureComplete=false` remain unchanged.
