# 06 · Семантика и BIR

<a id="sem1"></a>
## SEM1 · Поддерживаемая семантика

Core исполняет поддерживаемые CFG и memory SSA через BIR, interpreter и materializer. Расширение helper loops, alias и state/effect ordering требует сопоставления конкретных переходов до lowering. Независимая эквивалентность unchanged MAC остаётся входом G5.

<a id="sem2"></a>
## SEM2 · Persist и exact replay

`MemoryBirPersistence.ReadMemoryBirEnvelope` и `MemoryBoundaryCheckpointCodec.Decode` проверяют границы, schema, digest, snapshot binding и происхождение до replay/materialization. Studio `InspectRamBir` проверяет согласованную форму envelope до декодирования вложенной boundary. Лимиты Core — 8 МиБ для envelope и 16 МиБ для boundary. Для текущих snapshot-bound маршрутов pin обязателен. Чтение поддерживаемых архивных форм сохраняется.

Следующие шаги Core semantics — зафиксировать поддерживаемые межпроцедурные CFG, alias/lifetime и порядок эффектов. Для replay v2/v3 нужны checkpoint исторического writer, source/metadata pins и ожидаемые canonical graphs. Этот replay — `NotRun`. [QA](../../TEST_TODO.md).
