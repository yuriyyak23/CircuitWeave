# R44 shared typed state-operation binding — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63` (uncommitted source/test/documentation changes).
- SDK: `11.0.101`; `global.json` pins that SDK with `rollForward=disable`.
- Scope: diagnostic-only typed binding shared by the `ReadState`/`WriteState` catalog and ordered state-transition validator, exercised on the source-derived non-8080 `TickStates` multi-target CFG→SSA join.
- This does not change public BIR/HWIR contracts, production admission, clock/commit semantics, or any reader/writer route.

## Slice

`BehavioralEffectStateOperationBinding` is the common typed descriptor for state reads and writes. It binds operation kind, exact target identity and target type, SSA value identity and value type, input version, and optional output version. The operation catalog selects its static ReadState or WriteState row from this descriptor. The ordered effect validator consumes the same descriptor while checking current-version sequencing and available SSA values; the catalog no longer repeats target/value/role binding logic.

The descriptor is exercised across `TickStates`' clear/enable/hold paths: two prelude state reads, six path writes, three value-phi inputs, and two state-phi chains. Oracle evaluation covers 1,152 compiled-source vectors. Each result checks exact read/write/join/phi event order, typed write values and target identities, return selector, and state versions. Refusal mutations include unknown write target, target/value width mismatch, wrong read SSA role, stale/skipped phi versions, malformed predecessors and branch bindings. The same-type wrong-value case remains an oracle check; static type binding alone cannot detect it.

This remains a fixture-bound diagnostic. The descriptor covers only ReadState and WriteState; no general operation catalogue or production BIR path is introduced. Alias disjointness and source parameter→state target mapping remain explicit fixture bindings. No clock, reset, enable, timing, commit, canonical HWIR, RTL, or admission claim follows.

## Commands and results

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet restore tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Exit codes: restore `0`, Release build `0` (0 warnings, 0 errors), complete target runner `0`. The runner reports 1,152 source/oracle comparisons and `sharedTypedStateOperationBinding=passed; exactReadWriteJoinOrder=passed`. Full captured output: `TempEnv/current-head-r44-runner.log`, 15,837 bytes, SHA-256 `7976132af4ceef54293206a1992649a1a9dff8de1f73cecb2c95a6765797a1f8`.

## Pins

- `BehavioralEffectTransitionPrototype.cs`: 69,729 bytes, SHA-256 `a305c03c9092a8b1573bd4e2e90ff14c5be5a25965ce9c0d8bbf4aa98286be89`.
- `BehavioralEffectOperationCompatibilityChecks.cs`: 6,815 bytes, SHA-256 `62b31c8ea1ec3fc05f79dff630d94844aefc5b8bf5176d0b18cfe349124a4353`.
- `BehavioralEffectMultiTargetJoinCfgChecks.cs`: 21,944 bytes, SHA-256 `8a64777979a2848689cdc3fb6570aea8f0d5594769fd5cbb3d4d7dd508fa862a`.
- Pinned fixture semantic SHA-256: `e721298d3fabb838674b25c9600ee965d7d8350e6f0caa21ad777a93ee09f923`.

The log is local ignored evidence. This receipt records the exact source/test bytes and bounded test outcome; no external acceptance or admission is implied.
