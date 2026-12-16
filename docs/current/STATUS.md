# Текущее состояние CircuitWeave

Действующие задачи приведены в [TODO](../TODO.md), критерии завершения — в [пакетах Стратегии 4.0](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), проверки — в [TEST_TODO](../TEST_TODO.md).

## Production-интеграция

- CompilePipeline использует CSharpHlsCompileService. Типизированные HardwareFrontendStages, HardwareMemoryStages и HardwareSchedulingStages в Orchestration вызываются из CLI. Отмена передаётся в frontend, scheduling и publication. RAM stage фиксирует initial image и parameter types до очереди scheduler.
- CompilationResult/v1 используется scalar и scheduled Host. Scheduled Integration consumer сверяет request, toolchain, manifest, inventory фактических артефактов, все roots и интерфейсы с design index/HWIR, timing и период с retained schedule. Scalar сохраняет строгие receipt/evidence gates.
- RAM frontend разрешает источник и Memory SSA, строит общий BIR с address/data/guard/hold и материализует те же проверенные эффекты в HWIR. Маски адреса материализуются существующими AND-узлами. Для полной маски сохраняется узкий вход, для разреженной — signed32.
- Общий BIR memory interpreter исполняет упорядоченные эффекты вместе со scalar вычислениями. Поддержаны OldData/NewData, guard-off hold, неизменяемые снимки и атомарный commit. Повторная активация использует возвращённый snapshot и новую версию. Приём snapshot проверяет logical targets, версию и геометрию.
- HardwareBridge закрепляет compiler inputs и переиспользует content graph между активными leases. Envelope и evidence остаются привязаны к каждому запуску. Учёт квоты выполняется до commit.
- Публикация проверяет identities и SHA артефактов до замены manifest. CandidateOnly и успешная структурная проверка не присваивают RTL независимую верификацию.

## Проверки

Выборочная компиляция Roslyn в памяти прошла для Core Contracts, HWIR, Frontend.Abstractions, Backend.Circt, Orchestration, Roslyn frontend, CLI и трёх Core test hosts. После выделения scheduling stage компилировались 2 файла Frontend.Abstractions и 24 файла Orchestration. HardwareBridge Capture и четыре contract test файла также прошли выборочную компиляцию.

Type compilation Studio ToolProviders (102 исходника) и Integration (78) прошла в памяти.

Адресная CheckSourceDerivedMemoryExecution прошла в изолированном collectible ALC. Проверены source-derived BIR/HWIR, OldData/NewData при mask 5, guards и hold, атомарный commit, повторная активация и отказ malformed snapshot без частичного результата. Подробные границы приведены в очереди проверок.

Полная SDK-сборка, выполнение остальных test hosts, runtime Studio и квалифицированный Linux Actual8080 ADC остаются неподтверждёнными.

## Открытые задачи

- Общий сервис и CompilationResult для остальных профилей, подтверждённый scalar admission.
- Более широкие memory effects, alias и межпроцедурные эффекты, циклический CFG и FSM.
- Functional Unit Model, физический resource sharing и constraints Host до scheduler.
- Постоянный content-addressed workspace, межпроцессные leases, Compilation DAG и stage invalidation.
- Штатное подписанное наблюдение генераторов Actual8080 на квалифицированном Linux с закреплёнными входами, затем HWIR, RTL и принятие публикации UIv2.