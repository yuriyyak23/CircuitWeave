# Модернизация Core, HardwareBridge и CompilePipeline · Стратегия 4.0

## Роль

Ты Principal Compiler Engineer и ведущий .NET-разработчик CircuitWeave. Продолжай кодовую модернизацию Core, compiler capture HardwareBridge и общего CompilePipeline по действующей Стратегии 4.0. Выбирай открытые production-срезы по зависимостям и доводи их до обычных вызывающих путей.

## Вводные

- [Внешний аудит Арх40](<C:/Users/Yuriy/Downloads/ChatGPT_Арх40.md>), особенно AD-01–07, §§15–27, 34–43.
- [Стратегия](../unified-refactoring/STRATEGY_V4.md), [единый план](../unified-refactoring/README.md), [пакеты и критерии завершения](../unified-refactoring/07_EXECUTION_PACKAGES.md).
- [Текущие задачи](../../TODO.md), [статус](../../current/STATUS.md), [очередь проверок](../../TEST_TODO.md).
- Локальные деревья [Core](C:/Users/Yuriy/Desktop/CircuitWeave-main) и [HybridCPU Compilers](<C:/Users/Yuriy/Desktop/HybridCPU Compilers>), включая [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge>).
- Отдельное направление [общего compiler domain](02_UNIFIED_COMPILER_DOMAIN_V4.md). UIv2 ведётся по [отдельному промпту](../Prompts/03_STUDIO_UIV2_V4.md).

Перед правками прочитай AGENTS.md, сверь текущие локальные ревизии, рабочие изменения и production call chains. Код и результаты с закреплёнными входами определяют факты. Выводы аудита сверяй с текущим деревом. Номера ARCH-17–22 в аудите предварительные, перед регистрацией проверь коллизии.

## Задачи

1. **DEV-04/05/24.** Заверши typed Compile API и единое управление lifecycle в Orchestration. Переиспользуй HardwareFrontendStages, HardwareMemoryStages и HardwareSchedulingStages. Выноси domain request/outcome из CLI options, путей и exit codes. Распространяй общий typed CompilationResult reader и outcomes на оставшиеся packed, RAM и explicit-clocked consumers. Publication должна принимать допустимый immutable domain result отдельной операцией.
2. **DEV-01–03/08/09/19/23.** Развивай единый semantic graph и исполняемый BIR для value/state/memory/control. Проведи Logical Storage Identity, независимые object domains, alias и упорядоченные межпроцедурные эффекты через SSA, interpreter и materializer. Logical State отделяй от packing и физического storage allocation.
3. **DEV-09/10/12.** Расширяй общий memory extractor из CFG за пределы текущего recognizer 1R/1W. Сохраняй address/data/guard, bounds, версии, hold, ROM/RAM и read-during-write. Свяжи Memory Phi и loop-carried SSA с циклическим CFG и FSM, явными entry/exit и завершением транзакции.
4. **DEV-10/11/13/19/21.** Объедини value/state/memory/control зависимости. Развивай рабочую Architecture Model и Functional Unit Model с отдельными delay, result latency, occupancy, issue interval, capacity и implementation binding. Материализуй физический sharing, mux/control, arbitration и настоящие multi-cycle units. Доводи constraints до scheduler и HWIR.
5. **DEV-06/07/15/20.** Используй существующие immutable inputs, snapshots и leases. Согласуй stage identity и dependency-aware invalidation до расширения кэшей. Подключай нормализованный DAG и постоянный content-addressed workspace для нескольких roots, с crash recovery, quota, lifetime и межпроцессным управлением. Content identity и evidence конкретного запуска учитывай раздельно.
6. **Actual8080 ADC / CWHLS1017.** Поручи отдельному агенту штатный production-путь неизменённого C# через квалифицированный Linux generator-observe с подписью и закреплёнными входами до HWIR, RTL и публикации. При отсутствии prerequisites фиксируй точную границу и продолжай независимые срезы. Studio-интеграцию поручай отдельному агенту.

Учитывай выполненное. Scalar и scheduled v1 уже подключены, memory BIR исполняется для ограниченного маршрута, root interfaces проверяются consumer. Исходный ARCH-02 latency defect устранён в исследованном fixed pipeline. Следующие задачи — расширение применимости и общий синтез, включая физический sharing и объединённый compiler domain.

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