## EXT03 and EXT10 workflow recheck

[CI receipt](../../current/CI-recheck-2026-12-16-ext03-ext10-yaml.md) records the corrected YAML and local checks. All 51 workflow files parse. EXT10 source-policy checks passed. EXT03 Linux-only and native checks remain unverified on this Windows host.

# План Core
Текущая реализация описана в [STATUS](../../current/STATUS.md), открытые ID в [TODO](../../TODO.md).

## Существующая основа
Общий typed BIR, state/value versions и joins, def-use, snapshot committer, interpreter, packed register materializer, fixed pipeline materializer и ROM/RAM primitives используются повторно.

Packed v3 поддерживает выбранный class receiver, NonNullSelectedPaths и optional returnPort. Getter/setter и exact owned instance helpers связываются с выбранными storage paths. Возвращаемый scalar и state outputs вычисляются из одного source graph и захватываются clocked registers.

## Осталось
- CW-AUD-37/50. Перейти с leaf IFieldSymbol к полному logical location key и доказательствам alias.
- CW-AUD-53/F02c. Расширить return CFG и используемые дополнительные object inputs.
- CW-AUD-47. Согласовывать legality, conversion, overflow, effects и faults между исполнением и materialization.
- CW-AUD-25/28/44. Scheduling typed dependencies, Memory SSA, bounded address/alias и immutable static storage.
- F06/F11. Versioned publication receipt и admission всех design profiles в Catalog.

[Production-входы](05_TRACEABILITY.md) · [Пакеты](07_EXECUTION_PACKAGES.md)

## CW-AUD-48/50 · logical storage recheck · 2026-12-16

Full bindings distinguish independent instances sharing a leaf field. PairStep exercises two Cell structs through two CFG joins, helper and return. Candidate only. Aliasing remains unsupported. See [packed interoperability receipt](../../current/PACKED-INTEROP-2026-12-16.md).

EXT03/10 and qualification recheck is recorded in [receipt](../../current/QUALIFICATION-recheck-2026-12-16-ext03-ext10.md). Native EDA NotRun; M0-Q Blocked, M6-Q/M8-Q NotRun, qualification NotEstablished.
