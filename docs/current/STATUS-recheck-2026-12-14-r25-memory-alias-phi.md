# Core R25 — overlapping-view and independent-region memory phis

Date: 2026-12-14 (Europe/Moscow)

## Revision and scope

Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` (unchanged); SDK `11.0.101`, `rollForward=disable`. This extends R48's diagnostic model-level memory phi coverage. No public contract, schema, production admission, or frontend lowering path changed.

## R49 coverage

1. Fixture-supplied overlapping windows: `memory.left` covers `[0,3)`, `memory.right` covers `[1,4)`, with explicit `MayAlias`. One branch writes `left[1]` once (`v0→v1`); the other writes `right[0]` twice (`v0→v1→v2`). Shared backing phi merges predecessor versions `1/2→3`; post-phi reads through both views prove cross-view forwarding. Consistent initial overlapping bytes, both returned view images, input immutability and false `ProvenDisjoint` refusal are checked.
2. Fixture-supplied separate `ProvenDisjoint` regions: path returns are `(left,right)=(1,0)` and `(0,2)`; independent phis produce outputs 2 and 3. Ordered post-phi reads validate the versions and images without cross-region contamination. A post-phi out-of-bounds read returns a fault snapshot containing both merged versions.
3. Combined with R48's single-region fixture, 1,536 selected branch/value cases match independent byte-array oracles.
4. Refusals cover missing/duplicate/unknown phi regions, swapped shared-region edges, wrong phi output, false alias disposition, inconsistent shared-view return versions, inconsistent overlapping initial images, stale post-phi read, cross-region/wrong/incomplete/extra joined return versions. Geometry is explicit fixture input; no general alias inference or source-derived memory SSA is claimed.

## Verification

- `dotnet --version` — `11.0.101`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -v:q` — exit 0; 0 warnings, 0 errors. Log `TempEnv/r49-final-build.log`, 152 B, SHA-256 `BFC7BEA88C18037F92F83CB842C4D3CFACAC193A766BF77AED7635E2D022134A`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore -- --memory-join-only` — exit 0. Log `TempEnv/current-head-r49-targeted.log`, 129 B, SHA-256 `06E85B586F65D24587D1F3B5FA9F3FED5B07A184667B2314C8C2447905AAA7E3`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore` — exit 0. The full runner includes the R49 oracle/refusal line and existing behavioral, BIR/HWIR/MLIR suites. Log `TempEnv/current-head-r49-runner-final.log`, 15,261 B, SHA-256 `6B19794E03450DCA730E2724A9B5BF26A0D0D687E3C6E4FD9C4D048921CEC9A2`.
- `git diff --check` — passed; Git reports only existing LF→CRLF working-copy notices for tracked files.

## Admission and artefact status

`DiagnosticOnly`; production memory admission `Blocked` by ADR-0020; `HwMemoryNode` remains HWI0306; canonical HWIR/RTL `NotRun`; timing/clock/commit semantics `NotEstablished`. This fixture does not establish general alias inference, source-derived memory SSA, memory scheduling or physical implementation. ADR-0020 still requires an explicit read-result/wiring model and additional address, ordering, initialization, ownership and timing contracts before memory admission.

## Next dependency

Do not schedule effectful memory yet. The next safe scheduling experiment is source-pinned dependence extraction for supported pure/non-memory typed SSA and explicit `EffectOrder`, followed by an independent `ScheduleCertificate` cross-check. The existing certificate verifier checks a supplied feasibility certificate; it does not extract dependencies or choose schedules.

## HardwareBridge and qualification status

The independent current-HB recheck remains R18: HEAD `46c816984de3161f35cf8a5cfd95f104c7706d25`, seven dirty paths, SDK `11.0.101`; four evaluated entrypoint graphs, report SHA-256 `55d58f225a2d5afd0c27f0536c0c7d60f1e6008d227cbb4b5c5c4edb74acf8fd`. No independent production capture host was found within those graph scopes. Production capture writer/host `NotRun`, real Csc consumption `NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, qualification `NotEstablished`. ADR-0028 owner decisions and approved same-run observer/path-byte stability through Csc child exit remain required; strict `CWHLS1017` and `sdkClosureComplete=false` remain unchanged.
