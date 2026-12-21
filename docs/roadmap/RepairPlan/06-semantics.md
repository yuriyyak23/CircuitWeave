# 06 · Семантика и BIR

<a id="sem1"></a>
## SEM1 · Поддерживаемая семантика

Core исполняет поддерживаемые CFG и memory SSA через BIR, interpreter и materializer. Расширение helper loops, alias и state/effect ordering требует сопоставления конкретных переходов до lowering. Независимая эквивалентность unchanged MAC остаётся входом G5.

<a id="sem2"></a>
## SEM2 · Persist и exact replay

`MemoryBirPersistence.ReadMemoryBirEnvelope` и `MemoryBoundaryCheckpointCodec.Decode` проверяют границы, schema, digest, snapshot binding и происхождение до replay/materialization. Studio `InspectRamBir` проверяет согласованную форму envelope до декодирования вложенной boundary. Лимиты Core — 8 МиБ для envelope и 16 МиБ для boundary. Для текущих snapshot-bound маршрутов pin обязателен. Чтение поддерживаемых архивных форм сохраняется.

Следующие шаги Core semantics — зафиксировать поддерживаемые межпроцедурные CFG, alias/lifetime и порядок эффектов. Для replay v2/v3 нужны checkpoint исторического writer, source/metadata pins и ожидаемые canonical graphs. Этот replay — `NotRun`. [QA](../../TEST_TODO.md).

## Локальная сверка SEM2

`BoundedRoslynHardwareFrontend.ReadMemoryBirEnvelope` проверяет snapshot, provenance, receiver и RAM image при production replay. Сравнение большого образа проверяет cancellation каждые 4096 байт. `Implemented` и `ProductionConnected` для этой проверки. `CrossProjectIntegrated` для архивных fixtures остаётся `NotRun`.

`BuildConfirmed` для Core CLI Release net11.0, SDK 11.0.101, `--no-restore -p:TargetFramework=net11.0`, без bridge flags. Транзитивно включён Frontend.Roslyn. 5911 предупреждений, 0 ошибок. Native/Race `NotRun`. Для архивного replay v2/v3 владелец Core QA предоставляет historical writer checkpoints, source/metadata pins и ожидаемые canonical graphs. Независимое подтверждение семантики unchanged MAC остаётся `EvidenceUnavailable` до G5.
