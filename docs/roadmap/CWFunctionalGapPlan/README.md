# CW Functional GAP

Расширяем поддерживаемое подмножество C# и набор аппаратных архитектур CircuitWeave. Единица работы — возможность из [матрицы](matrix.md), которую можно проследить от исходного выражения до последнего поддерживаемого этапа. Actual8080 служит стресс-тестом и демонстрацией композиции возможностей.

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

## Текущая граница доказательств

Core HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd` содержит C393–C431. Локальные C432–C460 связывают адреса RAM с условиями вложенных ветвлений CFG, включая слияние логических и адресных phi и составные условия над тремя логическими входами или сравнениями целых параметров друг с другом и с константами. C451–C456 выводят диапазон индекса, включая разность двух параметров, из условий, обязательных при выборе адреса или входе в блок. C457–C460 учитывают масштабирование и повторные использования параметров в составном индексе. В `RamInductionAddress` исправлено преобразование nullable-порядка производителя (CS0266). Статус SourceReviewed, входы Synthetic, проверки NotRun. Для full-BIR действует CandidateOnly до получения целевых pins.

- [Скалярный lowering](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs) и [анализ индексов](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs) дают точки расширения общей семантики. Проверяй согласованность прямого пути, вызовов и индексов памяти.
- [Идентичность](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/CoreObjectIdentity.cs) и [проекция эффектов](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs) задают границы работы с состоянием. Сохраняй различие между ссылкой, местом хранения и копией значения.
- [Чистые функции](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs), [RAM](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/PersistentStraightRamMaterializer.cs) и [FSM](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmMaterializer.cs) имеют отдельные ограниченные пути. Для Step сверяй [расписание](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs) и [отказы HWIR](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/AdmittedStepHwirMaterializer.cs).

## Открытые блокеры

- Core и владельцы входов FG-02…04 должны связать исходники, символы, снимок и эффекты одной попытки. Ближайший результат — один типизированный BIR с проверяемым происхождением и отказом при расхождении.
- Владельцы target и validator FG-05/06 должны утвердить ресурсы, включая step.next-pc, и семантику переходов RAM. Ближайший результат — проверяемое последовательное расписание с корректным retirement.
- Для Ф00 Core согласует порядок source pins с кодеком. HB и Studio проверяют чтение одинаковых байтов. Host предоставляет независимый контекст и custody.
- [SEM1/SEM2](SEM1-SEM2-independent-vectors.md) задаёт ожидаемые наблюдения. Владелец модели и независимый проверяющий утверждают входы и результаты отдельно.

## Правила работы

Выбирай независимые расширения с прямым вызовом из штатного пути. При блокировке внешнего входа продолжай общую семантику и архитектурные профили. Обновляй строку матрицы и критерии фазы по фактическому diff. Состояние передачи веди в журналах, проверки — в TEST_TODO.

[Рабочий промпт](../Prompts/CWFunctionalGapPlan-iterative-engineering.md) · [RepairPlan](../RepairPlan/CURRENT.md) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md) · [TEST_TODO](../../TEST_TODO.md#cw-functional-gap-acceptance) · [ADR-0031](../../adr/ADR-0031-optional-qualification.md)
