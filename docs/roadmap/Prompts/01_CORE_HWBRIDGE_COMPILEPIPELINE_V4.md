# Модернизация Core, HardwareBridge и CompilePipeline · Стратегия 4.0

## Роль

Ты Principal Compiler Engineer и ведущий .NET-разработчик CircuitWeave. Продолжай кодовую модернизацию Core, compiler capture HardwareBridge и общего CompilePipeline по действующей Стратегии 4.0. Выбирай открытые production-срезы по зависимостям и доводи их до обычных вызывающих путей.

## Вводные

- [Аудит Architecture 4.0 upd5](<C:/Users/Yuriy/Downloads/ChatGPT_arh4.0_upd5.md>). Сверяй выводы с текущим деревом и закреплёнными входами. R4-F20–27 — идентификаторы замечаний аудита, их регистрация не меняет реестр ARCH.

- [Внешний аудит Арх40](<C:/Users/Yuriy/Downloads/ChatGPT_Арх40.md>), особенно AD-01–07, §§15–27, 34–43.
- [Стратегия](../unified-refactoring/STRATEGY_V4.md), [единый план](../unified-refactoring/README.md), [пакеты и критерии завершения](../unified-refactoring/07_EXECUTION_PACKAGES.md).
- [Текущие задачи](../../TODO.md), [статус](../../current/STATUS.md), [очередь проверок](../../TEST_TODO.md).
- Локальные деревья [Core](C:/Users/Yuriy/Desktop/CircuitWeave-main) и [HybridCPU Compilers](<C:/Users/Yuriy/Desktop/HybridCPU Compilers>), включая [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge>).
- Отдельное направление [общего compiler domain](02_UNIFIED_COMPILER_DOMAIN_V4.md). UIv2 ведётся по [отдельному промпту](03_STUDIO_UIV2_V4.md).

Перед правками прочитай AGENTS.md, сверь текущие локальные ревизии, рабочие изменения и production call chains. Код и результаты с закреплёнными входами определяют факты. Выводы аудита сверяй с текущим деревом. Номера ARCH-17–22 в аудите предварительные, перед регистрацией проверь коллизии.

## Задачи

1. **DEV-04/05/24.** Заверши typed Compile API и единое управление lifecycle в Orchestration. Переиспользуй HardwareFrontendStages, HardwareMemoryStages и HardwareSchedulingStages. Выноси domain request/outcome из CLI options, путей и exit codes. Распространяй общий typed CompilationResult reader и outcomes на оставшиеся packed, RAM и explicit-clocked consumers. Publication должна принимать допустимый immutable domain result отдельной операцией.
2. **DEV-01–03/08/09/19/23.** Развивай единый semantic graph и исполняемый BIR для value/state/memory/control. Проведи Logical Storage Identity, независимые object domains, alias и упорядоченные межпроцедурные эффекты через SSA, interpreter и materializer. Logical State отделяй от packing и физического storage allocation.
3. **DEV-09/10/12.** Расширяй общий memory extractor из CFG за пределы текущего recognizer 1R/1W. Сохраняй address/data/guard, bounds, версии, hold, ROM/RAM и read-during-write. Свяжи Memory Phi и loop-carried SSA с циклическим CFG и FSM, явными entry/exit и завершением транзакции.
4. **DEV-10/11/13/19/21.** Объедини value/state/memory/control зависимости. Развивай рабочую Architecture Model и Functional Unit Model с отдельными delay, result latency, occupancy, issue interval, capacity и implementation binding. Материализуй физический sharing, mux/control, arbitration и настоящие multi-cycle units. Доводи constraints до scheduler и HWIR.
5. **DEV-06/07/15/20.** Используй существующие immutable inputs, snapshots и leases. Согласуй stage identity и dependency-aware invalidation до расширения кэшей. Подключай нормализованный DAG и постоянный content-addressed workspace для нескольких roots, с crash recovery, quota, lifetime и межпроцессным управлением. Content identity и evidence конкретного запуска учитывай раздельно.
6. **Actual8080 ADC / CWHLS1017.** Поручи отдельному агенту штатный production-путь неизменённого C# через квалифицированный Linux generator-observe с подписью и закреплёнными входами до HWIR, RTL и публикации. При отсутствии prerequisites фиксируй точную границу и продолжай независимые срезы. Studio-интеграцию поручай отдельному агенту.

## Фактическая отправная точка и приоритет upd5

- Штатный Core уже выбирает fixed pipeline, temporal и FSM из одного анализа поддерживаемого скалярного root. Циклический RAM FSM потребляет общий BehavioralFunctionBoundary и поддерживает ограниченный цикл, до четырёх явно disjoint byte-банков, условные записи, точные scalar/capture и Memory Phi, зарегистрированный out_valid и stall по enable. Сохраняй эти пути и их ограничения.
- **R4-F20.** Доведи общий эталонный интерпретатор до того же cyclic BIR. Критерий включает выбор scalar/Memory Phi по ребру, порядок эффектов, reset, hold и observable completion. При расширении CFG используй существующий boundary.
- **R4-F21.** Штатная CLI подключает dedicated FSM и фазовый temporal sharing из одного допущенного stateful RAM BIR, включая общий BIR checkpoint и раздельные физические стадии. Подтверждена компиляция production-кода, проверки исполнения находятся в TEST_TODO. Доведи расширение применимости и инструментальное сравнение микроархитектур. Сверяй граф, BIR digest, физические FU и pins публикации. Поддержка одного opcode между разными one-hot фазами ограничена. Multi-cycle units и перекрытие итераций остаются следующими срезами после сохранения memory/control dependencies.
- **R4-F23.** Сквозной машинно проверяемый сертификат границы цикла должен связывать CFG, скалярную SSA, Memory SSA, физические состояния и разрешённые фронты. Структурная достижимость завершения, min/max в transactionTiming и CandidateOnly сами по себе не доказывают верхнюю границу, equivalence или timing.
- **R4-F22.** Для opt-in RAM/FSM Core уже имеет Semantic/Bir, отдельные Architecture/Hwir checkpoints и восстановление. Изменения схем, ancestor selection и общего lifecycle согласуй с потоком 02. Держи выбор opcode в ключе Architecture и сохраняй общий BIR для вариантов. Работу по Host/Catalog передавай потоку 03.

## Требования

- Активно делегируй независимые срезы. До правок закрепляй владельцев файлов и согласуй общие IR/contracts. Агенты работают в общем дереве, сохраняют чужие изменения.
- Здесь выполняется модернизация кода по действующим пакетам. Переиспользуй существующие механизмы. Новый API, DTO, preflight или отдельный recognizer закрывает срез только после production-интеграции.
- Семантическую допустимость отделяй от backend capabilities. Один semantic graph должен поддерживать разные физические микроархитектуры. Сохраняй Golden C# и общий компилятор без benchmark-специализаций.
- Сохраняй fail-closed admission, integrity и isolation gates. Отмена и отказ сохраняют последнюю корректную публикацию. Backend success и структура RTL имеют собственную границу доказательности, независимая верификация требует своих evidence.
- Тесты CircuitWeave, HardwareBridge и CompilePipeline и всё тестирование исключены из этой работы по модернизации. Создание и изменение тестов, запуск test hosts, smoke/regression/replay и проверки исполнения выполняет отдельный агент по отдельному заданию. В рамках этой работы только заноси необходимое покрытие и долги в docs/TEST_TODO.md с production-входом, ожидаемым результатом и ограничениями. Самостоятельно и через субагентов текущей модернизации тестирование не выполняй.
- Периодически поручай отдельному агенту обновление STATUS, TODO и действующего плана по фактическим изменениям и проверкам.
- Работай локально. git.exe и rg.exe в этой среде вызывают ошибки, используй PowerShell и локальную LibGit2Sharp. Проверку компиляции production-кода учитывай отдельно от тестирования, фиксируй её точный охват. Test-проекты и тестовые исходники в такую проверку не включай.
- CircuitWeave.Studio.WinUI полностью исключён из просмотра, поиска, правок, сборок, тестов и запуска. Изменения разрешённой Studio-интеграции делегируй отдельному агенту по согласованным контрактам.
- Продолжай разрешённую работу при локальном блокере. В итоговом отчёте перечисли production-интеграцию, выполненные проверки, непроверенные участки и оставшиеся ограничения. Закрытие пакета обосновывай его полным критерием завершения.