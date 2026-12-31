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

C622 добавляет семантический preview STA/NOP/CMA. C623 доводит смешанное окно до preview двух HWIR-вариантов в `pipeline preview-cpu-window` с общими BIR pins, отдельным FU CMA и переносом A. Этот срез имеет статус `BuildConfirmed`. Retain, холодное чтение и импорт отчётов в действующем `CandidateOnly` маршруте охватывают STA/NOP. Полная модель CPU, runtime и квалификация остаются открытыми. [Фаза 03](03-cpu-schedule.md) · [SEM1/SEM2](SEM1-SEM2-independent-vectors.md)

RW-47 / T28 прошёл SourceReviewed и Release BuildConfirmed. В checkpoint graph v2 ключи Compilation/BIR отделены от календарей и физических артефактов; `compare-cpu-window` проверяет закреплённые пары, но не выполняет повторную компиляцию или retain. Повторный retain, cold-open с новыми pins, инвариант A/B и обмен остаются `NotRun`; граф v1 требует повторного retain. Сквозной прогон зависит от capture и независимых ожиданий владельца CPU, профилей и HWIR pins владельца цели, а также custody и утверждённого инструмента Host/Linux. [Текущая очередь RepairPlan](../RepairPlan/CURRENT.md)

## Ближайшие открытые пакеты

| Пакет | Владелец и следующий проверяемый результат |
|---|---|
| C624 · FG-00/12/13/14 | Core Orchestration и Verification. Закончить холодное чтение смешанного checkpoint прежде, чем включать retain. Свести RTL-сценарий, парсер и провайдер EXT03 на одном профиле портов. [Критерии фазы 03](03-cpu-schedule.md#c624-смешанный-checkpoint-и-rtl) |
| Сквозной прогон · FG-00/13/14/S01…08 | Владелец CPU передаёт независимые ожидания, владелец цели закрепляет параметры и pins, Host/Linux предоставляет custody и утверждённые инструменты. Core проверяет пару RTL и сопоставимость PPA. Studio Integration/UIv2 читает результат по согласованному handoff. [Фаза 00](00-capture-studio.md) · [Фаза 08](08-ppa-backends.md) |
| Независимые FG-07…12/15/16 | Брать строки матрицы с доступными входами, пока сквозной прогон ждёт владельцев. Для каждой строки определить штатного потребителя, наблюдаемый эффект и диагностический отказ. [Матрица](matrix.md) |

[Матрица](matrix.md) · [Команды и результаты проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md) · [ADR-0031](../../adr/ADR-0031-optional-qualification.md)
