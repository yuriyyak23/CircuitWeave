# Core · Стратегия 4.0

Текущая последовательность следует [общему плану](README.md) и [DEV backlog](../../TODO.md). Production-вызовы и уровни подтверждения отражены в [STATUS](../../current/STATUS.md); проверки с receipts — в [очереди проверок](../../TEST_TODO.md).

## Основа и подтверждённая интеграция

Core содержит общий typed BIR с ordered results, CFG/phi, value/state versions, def-use, snapshot interpreter и packed/pipeline materializers. Packed v3 поддерживает выбранные class receiver paths, `NonNullSelectedPaths`, optional scalar `returnPort` и несколько register results.

`CSharpHlsCompileService.CompileAsync` вызывается на каждый CLI запрос и ожидает bounded request read, обе ветви pipeline, isolation и publisher. Scalar producer сохраняет v1 `producerReceipt`. Studio scalar Host запрашивает `compilation-v1`; Core возвращает `producerReceipt`, `atomicReceipt` v5 и `publicationEvidence` v3, Studio проверяет контракт. In-process Roslyn .NET 11 emit прошёл для 78 frontend и 84 CLI случаев; `CompilationReuseChecks` и `CompileServiceChecks` прошли. Проверки включали v1 pins и отмену до commit manifest на пробных данных. Это не `dotnet build` и не проверка ADC, Studio runtime или RTL.

## P0 · границы следующих изменений

| Поток | Действующий production путь | Следующая зависимость / критерий |
|---|---|---|
| M1 · Semantic/state | `PinnedPackedStateAnalysis → PackedStateLocation → typed SSA → PackedClockedTransition` | Расширить supported receiver identity и effects через вызовы; закрыть используемые object formals, multi-return state/result в общем BIR. Сохранять отказ при неизвестном alias. Packed helper checks подтвердили общий class receiver path для нескольких параметров `static void`, включая local alias и межпараметрическую видимость записи. Это in-process .NET 11 до auto layout и validated clocked HWIR; независимые объекты этим маршрутом не поддержаны. |
| M2 · Compile/publication | CLI `CSharpHlsCompileService.CompileAsync → pipeline branches → isolation → publisher`; scalar Studio Host → `compilation-v1` | Согласовать reusable Core service с Orchestration, подключить все Host/profile consumers к CompilationResult и единым admission/publication identity. |
| M3 · Memory/control | `MemoryRegionAnalysis → RoslynBoundedRamMaterializer`; Roslyn CFG, memory versions/phi и bounded RAM analysis | Поднять address/data/guard effects в общий executable BIR; сохранить RAW/WAR/WAW joins, alias, bounds и loop-carried dependencies через helper composition, scheduler и emission. Произвольные массивы остаются fail-closed вне доказанных профилей. |
| M4 · Scheduling/architecture | `PrepareSchedule → ScheduleProblemBuilder → certificate checker → ScheduledDatapath → ScheduledHardwareMaterializer` | Строить problem из общего value/state/memory dependency graph; провести constraints Host в admission и materialization. Затем Architecture Model и физическое resource sharing, cycles/FSM, stalls и multi-result readiness. |

### Зависимости и границы

M1 и M3 должны определить совместимые typed effects, identity и memory versions до расширения M4 schedule graph. M4 materializes только проверенное назначение; длинные операции, resource sharing, runtime loops/FSM и modulo scheduling требуют новых моделей ресурсов и управления. DEV-06/07/20 остаются отдельным слоем: постоянный content-addressed workspace и точная stage invalidation не следуют из in-memory reuse или compiler service.

DEV-21 сохраняет вход constraints и retained schedule отдельными артефактами, проверяет назначения существующим checker и допускает повторный запуск с готовым расписанием без solver. Это не закрывает автоматический UIv2 маршрут или schedule из общего многооперационного графа.

## Проверки и ограничения

`Implemented` означает наличие production API, `Integrated` — достижимость из обычной цепочки вызовов, `Passed` — запуск с привязанным receipt. Успешные in-process emit/checks выше не доказывают свежую SDK-сборку, ADC E2E, Studio runtime, native EDA или независимую функциональную/временную эквивалентность RTL.

## Первичные receipts

- [CompilationReuseChecks и CompileServiceChecks](../../current/TEST_TODO.md)
- [Packed interoperability receipt](../../current/PACKED-INTEROP-2026-12-16.md)
- [Qualification recheck](../../current/QUALIFICATION-recheck-2026-12-16-ext03-ext10.md)
- [Production-входы](05_TRACEABILITY.md) · [Пакеты](07_EXECUTION_PACKAGES.md)