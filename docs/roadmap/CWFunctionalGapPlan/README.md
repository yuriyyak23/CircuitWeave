# CWFunctionalGapPlan

Приоритет — сквозной маршрут Whole CPU от захваченного C# до проверяемого результата. Матрица связывает возможности языка, управления, памяти и аппаратных ресурсов с фазами и владельцами.

## Навигация

| Фаза | Задачи | Что расширять |
|---|---|---|
| [00](00-capture-studio.md) | FG-00, FG-HB, FG-S01…08 | Захват входов, обмен, импорт Studio |
| [01](01-identity-calls.md) | FG-01/02 | Объекты, хранилища, вызовы, копирование |
| [02](02-control-memory.md) | FG-03/04 | CFG, SSA, память, порядок эффектов |
| [03](03-cpu-schedule.md) | FG-05/06 | FU, ресурсы, расписание, retirement |
| [04](04-loop-banking.md) | FG-07/11 | Циклы, конвейер, банки памяти |
| [05](05-hierarchy-channels.md) | FG-08/09 | Иерархия, каналы, backpressure, CDC |
| [06](06-numerics.md) | FG-10 | Числовые профили, округление, переполнение |
| [07](07-interfaces.md) | FG-12 | Протоколы, порты, DMA |
| [08](08-ppa-backends.md) | FG-13/14 | Backend, измеряемые PPA |
| [09](09-bounded-runtime.md) | FG-15/16 | Ограниченные вызовы и динамическая память |

## Whole CPU

Семантический preview C622 принимает смешанное окно STA/NOP/CMA из одной закреплённой Compilation и сверяет кадры с независимыми ожиданиями; результат `PreviewOnly`, исполнение `NotRun`. Аппаратный маршрут остаётся `CandidateOnly` для STA/NOP: два расписания, HWIR, checkpoint, чтение RTL-наблюдений и импорт физических отчётов `ReportOnly`. Runtime и квалификация не подтверждены; полная модель CPU остаётся открытой. [Маршрут и ограничения](03-cpu-schedule.md) · [SEM1/SEM2](SEM1-SEM2-independent-vectors.md)

RW-47 / T28 прошёл SourceReviewed и Release BuildConfirmed. В checkpoint graph v2 ключи Compilation/BIR отделены от календарей и физических артефактов; `compare-cpu-window` проверяет закреплённые пары, но не выполняет повторную компиляцию или retain. Повторный retain, cold-open с новыми pins, инвариант A/B и обмен остаются `NotRun`; граф v1 требует повторного retain. Сквозной прогон зависит от capture и независимых ожиданий владельца CPU, профилей и HWIR pins владельца цели, а также custody и утверждённого инструмента Host/Linux. [Текущая очередь RepairPlan](../RepairPlan/CURRENT.md)

[Матрица](matrix.md) · [Команды и результаты проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md) · [ADR-0031](../../adr/ADR-0031-optional-qualification.md)
