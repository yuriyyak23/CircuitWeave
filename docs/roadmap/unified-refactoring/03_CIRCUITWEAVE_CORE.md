# Core · [Стратегия 4.0](STRATEGY_V4.md)

Текущая очередь следует AD-01–07 и общему [плану](README.md). Пакетные номера v3 и исторические recheck receipts хранятся по ссылкам в конце.

| Поток | Действующий маршрут | Следующая граница |
|---|---|---|
| A · M1 | PinnedPackedStateAnalysis → PackedStateLocation → typed SSA → PackedClockedTransition | Согласовать receiver paths, эффекты нескольких объектов и возвращаемые значения в общем BIR. |
| B · M3 | MemoryRegionAnalysis → RoslynBoundedRamMaterializer | Сохранить зависимости на join до выполнения перекрывающей записи. Вывести операции адреса, данных и разрешения в исполняемый граф вместе с loop-carried SSA. |
| C · M4 | PrepareSchedule → ScheduleProblemBuilder → проверка сертификата → ScheduledDatapath → ScheduledHardwareMaterializer | Проверять тип и reset каждого выхода. Вывести варианты ресурсов в Architecture IR, затем материализовать выбранные блоки, занятость, арбитраж и II. |
| D · M2 | CSharpHlsProduceCommand и PublishTransition | Свести различия профилей к входам одного Core Compile Service и CompilationResult, сохранив диагностику и отказ до атомарной публикации. |

## EXT03 and EXT10 workflow recheck

[CI receipt](../../current/CI-recheck-2026-12-16-ext03-ext10-yaml.md) records the corrected YAML and local checks. All 51 workflow files parse. EXT10 source-policy checks passed. EXT03 Linux-only and native checks remain unverified on this Windows host.

# План Core
Текущая реализация описана в [STATUS](../../current/STATUS.md), открытые ID в [TODO](../../TODO.md).

## Существующая основа
Общий typed BIR, state/value versions и joins, def-use, snapshot committer, interpreter, packed register materializer, fixed pipeline materializer и ROM/RAM primitives используются повторно.

Packed v3 поддерживает выбранный class receiver, NonNullSelectedPaths и optional returnPort. Getter/setter и exact owned instance helpers связываются с выбранными storage paths. Возвращаемый scalar и state outputs вычисляются из одного source graph и захватываются clocked registers.

## Сверка стратегии 16.12.2026

Локальный стратегический аудит проверен по текущим production границам. Ревизия Core в локальном roadmap recheck указана как cd4fddb. Runtime результаты требуют привязки к конкретному producer build и run.

### Typed BIR и состояние

Существуют ordered BIR results, CFG, phi, typed state commits, snapshot interpreter и clocked HWIR materialization. Packed v3 задаёт выбранные object storage paths, scalar return port и несколько register results.

CW-AUD-37/50. PackedStateSsaBuilder и PackedStateExecutableGraph используют PackedStateFieldBindingV1 с полным путём. Для DEV-02 остаются используемые объектные параметры и доказательство независимости ссылочных путей, включая перенос эффектов через вызовы. При неизвестном alias сохраняется отказ.

CW-AUD-53 / DEV-03. В ациклическом packed CFG каждый предшественник выхода возвращает типизированное значение. В выходном блоке PackedStateExecutableGraph выбирает его по тем же предикатам, что и версии полей. PackedClockedTransition передаёт один скалярный результат и набор state results в общий BIR. Граница пока исключает возвраты через обработчики исключений и циклические CFG. Исполнение нескольких return sites имеет статус NotRun.

F02c покрывается только доказуемо неиспользуемыми object formals с сохранением ordinal, либо использованными formal при поддержанной instance identity. Другие используемые object parameters остаются открытыми.

### Memory и control flow

HWIR memory-region анализатор имеет regions, views, alias kinds, ordered accesses и memory phi. В Roslyn существуют source-derived memory analysis, immutable lookup lowering, ROM read node, bounded RAM profile и memory scheduling nodes. Это не доказывает общий executable Memory SSA путь для C# массивов через helper composition, CFG, scheduler и emission.

CW-AUD-28/44 требуют memory versions общего BIR, RAW/WAR/WAW joins, консервативный alias анализ и proof immutable storage. Bounds, loop-carried dependencies и physical mapping должны оставаться fail-closed до поддержки.

Conditional CFG, path predicates и typed phi работают в ограниченном packed маршруте. General switch, loops с runtime termination, FSM synthesis, loop-carried SSA и modulo scheduling остаются открытыми.

### Scheduling и аппаратная реализация

Подтверждённое узкое место сохраняется. BehavioralScheduleProblemBuilder принимает один straight-line block, один return result и ограниченное число инструкций. Следующий CW-AUD-25 milestone — строить schedule problem из общего value/state/memory dependency graph и использовать проверенный schedule через существующий pipeline materializer.

ScheduledDatapath и ScheduledHardwareMaterializer поддерживают выделенные ресурсы, II=1 и до 64 стадий. В рабочем дереве проверяется готовность зарегистрированного результата к использованию и commit. Вычислительная часть должна укладываться в период. Внутреннее разбиение длинного оператора и разделение ресурсов остаются открытыми.

DEV-21. Для запуска CIRCT в Linux CLI принимает явный `--schedule-circt` с каталогом закреплённого инструмента вместе с `--schedule` и `--schedule-sha256`. Вход `circuitweave.schedule-constraints/v1` содержит поля retained schedule без готового сертификата. Core получает назначения через CirctSspRunner, проверяет их существующим checker и сохраняет ограничения и retained schedule как отдельные артефакты. Повторный запуск с готовым расписанием не требует вызова solver. Автоматический маршрут из UIv2 и планирование нескольких результатов пока открыты.

DEV-09. AnalyzeResolvedMemory получает уже разрешённый символ и compilation. Ветви и join берутся из Roslyn CFG. Для индекса `int & mask` анализ хранит возможный диапазон. Чтение сохраняет идентификатор версии, включая phi, и отдельное множество достигающих записей. ExtractBoundedRam использует его для выбора OldData/NewData и отклоняет расхождение с порядком C#. Полная поддержка произвольных массивов и FSM остаётся открытой.

### Статусы проверок и долги

Implemented означает наличие production API. Integrated означает достижимость из ordinary production call chain. Passed требует запуска и связанного receipt. Native EDA, full fresh project E2E и независимая functional/temporal verification не выводятся из сборки Core.

Сборка CircuitWeave.Cli после изменения DEV-03 завершена без ошибок, с 4780 предупреждениями. Исполнение нескольких путей возврата и сверка результатов переданы в [очередь проверок T01–T03 и T08](../../TEST_TODO.md).

## Осталось
- CW-AUD-37/50. Перевести state/def-use/phi/materialization accesses на полный logical location identity и доказательства alias.
- CW-AUD-53/F02c. Закрыть multi-return mixed state/result и используемые object formals с identity.
- CW-AUD-47. Согласовывать legality, conversion, overflow, effects и faults между исполнением и materialization.
- CW-AUD-25. Подключить общий scheduler к typed value/state/memory dependency graph и materializer.
- CW-AUD-28/44. Замкнуть Memory SSA, bounds, alias, effects и immutable static storage.
- Multi-stage execution. Canonical HWIR, register insertion, forwarding и temporal/valid semantics.
- F06/F11. Versioned publication receipt и приём соответствующих design profiles в Catalog.

[Production-входы](05_TRACEABILITY.md) · [Пакеты](07_EXECUTION_PACKAGES.md)

## CW-AUD-48/50 · logical storage recheck · 2026-12-16

Source review on local Core ref `cd4fddb` confirms full packed bindings carry exact receiver paths and `PackedStateLocation.Storage(IOperation)` callers are within the Core frontend assembly. Historical PairStep compile/oracle evidence on Core `f67478d` exercises two Cell structs through two CFG joins, helper and return; current-ref build/test remains `NotRun` because Git/.NET cannot start under process-resource pressure. Candidate only; general class aliasing remains unsupported. See [historical packed interoperability receipt](../../current/PACKED-INTEROP-2026-12-16.md).

EXT03/10 and qualification recheck is recorded in [receipt](../../current/QUALIFICATION-recheck-2026-12-16-ext03-ext10.md). Native EDA NotRun; M0-Q Blocked, M6-Q/M8-Q NotRun, qualification NotEstablished.
