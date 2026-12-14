# Core R24 — diagnostic typed memory phi

Date: 2026-12-14 (Europe/Moscow)

## Revision and scope

Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` (unchanged). SDK pin: `11.0.101`, `rollForward=disable`. This is a diagnostic prototype slice and does not change public BIR/HWIR, admission, schema, or production compiler routes.

## Change

Added `BehavioralEffectMemoryJoin`/`BehavioralEffectMemoryArgument`, keyed by memory backing-region version identity. Validation requires one phi per backing region, exact path predecessor sets, exact incoming path memory versions, consistent versions across views, output `max(incoming)+1`, and exact target-to-region joined return versions. Ordered join operations validate against post-phi memory versions. The evaluator selects the matching incoming edge, updates the region version, records `MemoryPhi` trace, and checks final joined memory returns. Without a CFG join, memory phi refuses; ordinary single-path memory returns remain supported.

The manual non-8080 fixture performs a path-dependent write, phi, ordered join write/read, and compares results and memory against a byte-array oracle for 512 branch/value cases. It refuses missing phi, bad output version, stale joined memory return and incomplete predecessor edges.

## Commands and outcomes

- `dotnet --version` — `11.0.101`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -v:q` — final targeted build passed, 0 warnings/errors, exit 0.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore` — exit 0; full runner passed. Log `TempEnv/current-head-r48-runner.log`, 15,226 bytes, SHA-256 `845108246C843126504E15D9A7F1244D2CD7FB4224448A1801EEEAD877020DFE`. The log includes the 512-case R48 oracle and existing full runner suites.

## Admission and artefact status

`DiagnosticOnly`; production memory admission `Blocked` by ADR-0020; `HwMemoryNode` remains HWI0306; canonical HWIR/RTL `NotRun`; temporal/clock/commit semantics `NotEstablished`. This fixture does not establish a general Roslyn source-to-memory-SSA builder, alias inference, arbitrary memory effects, scheduling, ports, or physical implementation.

## HardwareBridge independent audit

Read-only R18/current graph review at HB HEAD `46c816984de3161f35cf8a5cfd95f104c7706d25`, SDK `11.0.101`, seven dirty paths. The four evaluated MSBuild graphs contain no independent universal-capture host within tested scope; scoped replay report SHA-256 `55d58f225a2d5afd0c27f0536c0c7d60f1e6008d227cbb4b5c5c4edb74acf8fd`. Production capture writer/host `NotRun`, real Csc consumption `NotEstablished`; synthetic identity and direct Csc analyzer-config fixtures do not establish production request binding or path/byte stability through child exit. ADR-0028 owner decisions remain the blocking condition. Strict `CWHLS1017` and `sdkClosureComplete=false` remain unchanged; M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, overall qualification `NotEstablished`.


