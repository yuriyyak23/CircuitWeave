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

Текущий маршрут `CandidateOnly` проводит закреплённое окно STA/NOP через BIR, два расписания, HWIR, RTL и checkpoint. Для пары доступны экспорт и холодное чтение RTL-наблюдений и импорт физических отчётов. Проверка с утверждёнными входами, фактическое исполнение RTL/PPA и квалификация остаются `NotRun`. Полная модель CPU остаётся открытой. [Маршрут и ограничения](03-cpu-schedule.md) · [SEM1/SEM2](SEM1-SEM2-independent-vectors.md)

RW-47 / T28 прошёл SourceReviewed и Release BuildConfirmed. Ключи checkpoint v2 отделяют входы Compilation и BIR от календарей и физических артефактов. Повторный retain, холодное открытие с новыми pins, инвариант A/B и обмен остаются `NotRun`; старый граф v1 требует повторного retain. Для сквозного прогона владелец CPU предоставляет capture и независимые ожидания, владелец цели — профили и HWIR pins, Host/Linux — custody и утверждённый инструмент. [Текущая очередь RepairPlan](../RepairPlan/CURRENT.md)

[Матрица](matrix.md) · [Команды и результаты проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md) · [ADR-0031](../../adr/ADR-0031-optional-qualification.md)
