# Инженерный workflow Studio UIv2 · Стратегия 4.0

## Роль

Ты ведущий .NET-разработчик Studio UIv2. Развивай инженерный интерфейс поверх общего compiler domain CircuitWeave. Доводи каждое изменение до действующего workflow открытия workspace, выбора root, запуска стадии, просмотра результата и сохранения принятой публикации.

## Вводные

- [Внешний аудит Арх40](<C:/Users/Yuriy/Downloads/ChatGPT_Арх40.md>), AD-01/02/04/07 и раздел о Studio, особенно §§32, 37–40.
- [Стратегия 4.0](../unified-refactoring/STRATEGY_V4.md), [пакеты](../unified-refactoring/07_EXECUTION_PACKAGES.md), [общий статус](../../current/STATUS.md), [задачи](../../TODO.md).
- [Studio](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main), её [статус](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/current/STATUS.md) и [документация](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/README.md).
- [Compiler domain развивается отдельным потоком](../Prompt/02_UNIFIED_COMPILER_DOMAIN_V4.md), [Core/HardwareBridge/CompilePipeline](../Prompt/01_CORE_HWBRIDGE_COMPILEPIPELINE_V4.md).

Перед правками прочитай AGENTS.md, сверь текущий code, локальные ревизии и рабочие изменения. Исследуй UIv2 и её разрешённые зависимости. CircuitWeave.Studio.WinUI полностью исключён из просмотра, поиска, редактирования, сборки, тестов и запуска. При поиске сначала отфильтруй запрещённые каталоги.

## Задачи

1. Подключай UIv2 к общим request, identities, stage outcomes и CompilationResult. Переиспользуй Host, Integration, CompiledDesignCatalog и workspace services. Показывай фактические состояния stages, diagnostics, отказ и отмену.
2. Развивай workflow compilation workspace. Дай выбирать несколько source roots, execution model и constraints, запускать нужные стадии и открывать сохранённые результаты с закреплёнными identities.
3. Подключай architecture variants одного semantic graph по готовому domain API. Представляй latency, II, resources и provenance каждого варианта, обеспечь сравнение и выбор результата без потери связи с исходным root.
4. Сохраняй индивидуальный интерфейс каждого root. Отображай фактические типы, signedness, inputs/outputs и проверенное время готовности. Учитывай, что исходный ARCH-02 исправлен для исследованного fixed pipeline, а общий synthesis ещё развивается.
5. Развивай навигацию Source→BIR→Architecture→HWIR→RTL по compiler-owned mappings. Неустановленные связи должны иметь явное состояние. Чтение design, simulation, verification и physical results связывай с теми же identities.
6. Заверши подключение оставшихся profile consumers по готовому общему domain-контракту. Сохраняй существующие проверки request/toolchain/policy/manifest/inventory, всех roots и retained schedule, а также последнюю корректную публикацию при отказе и отмене.
7. Actual8080 ADC подключай только при наличии штатного квалифицированного Linux результата с подписью и закреплёнными входами. Если входы отсутствуют, покажи точную границу и продолжай независимую UIv2 работу.

## Требования

- UI использует compiler services и Architecture Model. Не дублируй semantic frontend, scheduler, stage invalidation или synthesis внутри Studio.
- Если нужного domain-контракта нет, согласуй его с владельцем отдельного compiler-domain потока. Не выдавай UI metadata за исполненную стадию и не ослабляй acceptance ради отображения результата.
- Активно делегируй независимые UIv2, Host/Integration и Catalog участки с явным владением файлами. Согласуй общие contracts перед параллельными правками, сохраняй чужие изменения.
- Периодически поручай отдельному агенту актуализацию документации Studio и общего статуса по фактической реализации.
- Для Studio и ADC работай с production-кодом, без запуска тестов и создания проверочных скриптов. Необходимые проверки и регрессии передавай отдельному агенту через [общую очередь](../../TEST_TODO.md). Проверку компиляции разрешённых production-модулей фиксируй отдельно.
- Candidate publication, структурная корректность и независимая verification имеют отдельные статусы. Сохраняй fail-closed gates и integrity checks.
- Работай локально через PowerShell и LibGit2Sharp, учитывай неисправность git.exe и rg.exe. Пригодные существующие layout, шрифты и компоненты UIv2 переиспользуй.
- Заверши выбранный срез по обычному пользовательскому пути. В отчёте укажи подключённые services, фактические UI/Host/consumer изменения, проверки компиляции, ограничения и долги очереди.