# Действующий TODO Core / HardwareBridge / Studio
Обновлено 16.12.2026 по текущим проверкам. Статусы различают наличие механизма, подключение и подтверждённое исполнение.

## Действующая очередь стратегии 4.0

[Roadmap и решения AD-01–07](roadmap/unified-refactoring/STRATEGY_V4.md) · [Результаты и ограничения](current/STATUS.md) · [Очередь проверок и история ревизий](TEST_TODO.md)

**Параллельные потоки P0 Architecture Synthesis Engine.** Согласовать общие контракты между владельцами и развивать Semantic Core, memory/control и физический синтез как один связанный результат: одна stateful программа и общий semantic graph должны вести к нескольким архитектурным реализациям. Текущий variant compiler — ограниченная основа этого engine; не заводить конкурирующий UniversalVariantCompiler.

**DEV-10/11/13/21, stateful temporal.** Ограниченный вариант подключён через `ClockedCompilationRequest.TemporalUnit` и штатную Core CLI. Открыты общий выбор архитектуры из executable BIR, циклический CFG и Memory SSA в FSM, распределение по нескольким типам и экземплярам FU, многотактовая занятость, системные constraints и независимая проверка результатов по TEST_TODO.

Для bounded RAM появилось отдельное экспериментальное исключение: узкий source-derived `TransactionFsmBir`/`TransactionFsmMaterializer` маршрут уже подключён через стандартный RAM companion выбор и выдаёт CandidateOnly HWIR с persistent memory и `out_valid`. Это не закрывает общую задачу cyclic CFG/Memory SSA → FSM, широкие циклы и эффекты, либо независимую проверку. Проверки, сборка и package closure этой реализации остаются ожидающими; см. [текущее состояние](current/STATUS.md#bounded-ram-transaction-fsm--16122026) и [TEST_TODO](TEST_TODO.md).

**DEV-12A · multi-region bounded RAM.** Source companion задаёт отдельные initial images по formal ordinal; поддерживается 1–4 byte-array formals с power-of-two images 2–16 байт. Frontend строит отдельный Memory SSA report для каждого региона на одном exact CFG; BIR требует точные per-region guarded effects и phi inputs для всех предшественников. Materializer держит отдельное состояние каждого bank, поэтому guarded write обновляет только выбранный formal, а остальные сохраняют состояние. Ограничение в один bounded `for`-цикл и лимиты CFG/FSM сохраняются. Runtime verification, package closure и полная SDK-сборка этой multi-region версии ожидают выполнения; см. [DEV-12A status](current/STATUS.md#dev-12a-несколько-ram-регионов-в-bounded-transaction-fsm--16122026).

1. DEV-04/05/24. Выделить типизированные стадии Compile Service и подключить существующий Orchestration. Расширить потребление `CompilationResult/v1` на остальные профили и довести scalar до подтверждённого admission. Studio ToolProviders managed Host уже требует v1 без legacy fallback; UI handoff и independent verification остаются отдельными gates.
2. DEV-01/02/08/19. Объединить исполняемые операции value/state/memory и упорядоченные межпроцедурные эффекты. Расширить object identity за пределы уже поддержанного общего receiver path. DEV-03 (P1) развивает общую exit semantics.
3. DEV-09/10/12/23. Провести address/data/guard через Memory SSA, interpreter и materializer. Добавить loop-carried зависимости, циклический CFG, FSM и временную семантику транзакций.
4. DEV-10/11/19B/21. Развить Functional Unit Model и физическое распределение. `FixedPipelinePlan` уже выполняет CSE эквивалентных чистых операций одного цикла с общим `PhysicalNode`. Дополнительно `ConditionalUnitAllocation` при превышении capacity объединяет подходящие операции из приватных ветвей одного `Select` в один FU, вставляет один или два реальных input mux и перестраивает физическую ScheduleProblem до solver; второй mux требует собственной capacity. Эти локальные преобразования не заявляют runtime или temporal sharing между циклами. Связать constraints Host и результат scheduler с HWIR. Для ARCH-01/02 использовать интерфейсы каждого root и время готовности результата из проверенного назначения. DEV-13 (P1) развивает многотактовые блоки и переменный II.
5. DEV-06/07/15/20. Довести замыкание compiler inputs (DEV-06, P0), определить ключи стадий и инвалидацию (DEV-15A, P0). UIv2 подключает stage checkpoints и persistent schedule store/resume через штатные capture/project workflow. Остаются persisted workspace DAG/варианты и Catalog navigation, а также atomic project pin replacement HardwareBridge → Host → UI lifecycle.
6. DEV-14/18/22. Развивать hardware composition и mappings после базовых semantic и architecture models.
7. CWHLS1017 / Actual8080 ADC. Завершить квалифицированный штатный путь до canonical HWIR, RTL и принятой публикации UIv2. Для интеграционного подтверждения нужны qualified Linux run и закреплённое подписанное observation генератора.
**Следующие зависимости после выделения ClockedCandidate.** Перенести в общий API привязку packed и explicit clocked к исходным методам и контекст публикации. Провести один reader через оставшиеся Host/Studio consumers с сохранением всех проверок pins. Для DEV-09/10 обобщить установленную связь CFG и Memory SSA с двух выходов read/hold на несколько эффектов, merge версий и циклическое управление. Физический лимит 1R/1W проверять при выборе реализации.

**Оставшийся scope общего compiler domain и Architecture Synthesis Engine.** `HardwareCompiler` typed domain, SHA-addressed schedule store/resume и R4-F02 separation между schedule key и forwarding architecture identity реализованы. Segmented `ReadSnapshot` и project `PinProject` / `UnpinProject` также добавлены. Остаются полноценный persisted DAG stage results с arbitrary-stage resume, подтверждение crash/recovery и integrity сценариев, anti-rollback authority ledger, UI handoff/independent verification и миграция оставшихся profile consumers. Обобщить semantic graph и архитектурные variants за текущий straight-line fixed-pipeline маршрут. MemoryEffects projection уже общая для interpreter и materializer; Memory SSA на bounded reducible CFG распознаёт back edges, строит loop-header/merge phis и ограниченно распространяет reaching reads/writes. Нужны дальнейшие расширения effects и executable stateful BIR/FSM; статический анализ циклов сам по себе не означает runtime исполнения или их синтез. RAM NewData guarded load сохраняет точные версии store и bypass в phi. Projector допускает до 16 disjoint targets, исходная RAM realization остаётся bounded 1R/1W; RAM templates не заменяют развитие общей модели.

**Host integration follow-up.** `CSharpHlsProducerHost` готовит diagnostic v1 для direct packed/RAM/explicit и выполняет pin/inventory/provenance checks, однако результат остаётся CandidateOnly без admission. Подключить явную admission policy после доказательства профилей. Довести Host до snapshot-addressed transport с полным request pin вместо portable export и закрыть сохранение публикации на отказах стадий.

**CaptureWorkspace и scheduled forwarding follow-up.** Зафиксировать поведение lease expiry при исчерпанной локальной квоте, GC при активном reader и clock rollback после наблюдавшегося expiry. Добавить logical origin для shared aliases в lineage и проверять оба режима `--compare-forwarding` на retained HWIR/RTL.

## Проверки и связанные задачи

| Область | Открытый результат |
|---|---|
| Публикация и политика | DEV-04/05, CW-AUD-40/41/42, F06/F11 и RF6-F03. Проверить Host, тесты pin mutations, CAS и отмену при публикации. |
| Stateful Core | CW-AUD-37/50/53/55, F02c, DEV-09/19. Расширить alias и эффекты helpers, сохраняя различие CLR storage paths и порядок read/write/return. |
| Compiler capture | CW-AUD-38/39, DEV-06/07/20. Проверить capture и reusable lease для разных roots, целостность compiler inputs и отмену. |
| Studio UIv2 | CW-AUD-49/51/52, ARCH-01/02, F12. Согласовать scheduled контракт и admission, покрыть v1/v2/v3 и завершить путь ADC. |
| Воспроизводимость | RF6-F04, CW-INT-01, CW-INT-06, P15. Повторить актуальные SDK и hosted проверки с точными входами и ревизиями. |

