# Фаза 00 · фактические входы, контракт и Studio

**Текущий статус C2.** [Контракт и ограничения C2](#c2) проверены по исходникам. Совместное исполнение не подтверждено. **Исходная граница Ф00.** Core имеет versioned export `cw.nop-reader-ready/v1`; HB имеет raw-byte reader и typed refusal; Studio Integration имеет CandidateOnly import boundary и read-only caller. F00 остаётся `Proposed/Blocked`: реальный Host custody bundle и approved external authority отсутствуют. LocalHost/CandidateOnly пакеты не являются production evidence. WinUI исключён.

Фаза 00 описывает reader-first переходы. Writer не активируется до ReaderReady и owner/version approval. Capture, authority, lease и digest pins проверяются по конкретному AttemptId; отсутствие capability даёт typed refusal.
## Условия входа и выхода

Вход: сверены три HEAD, локальные изменения, применимые `AGENTS.md`, архитектурные документы, RepairPlan `CURRENT.md`/`README.md`, оба handoff-журнала, QualificationTrustPlan и ADR-0031. Критерии относятся к конкретной версии и attempt. Новые схемы payload и authority в этой фазе не утверждаются.

Выход: существующий Core результат проходит через Integration с сохранённой идентичностью запроса, корня, semantic/BIR/HWIR стадий и доступного evidence; UIv2 показывает подтверждённые возможности и причину отказа. Недостающий artefact, незнакомая версия, неподдержанный язык или отсутствующая обязательная capability заканчиваются ограниченным отказом до потребления частичного результата. Успех Standard/ExtendedLocal фиксируется только в этом scope. Проверяемый runtime-результат и не выполненные сценарии — `NotRun`.

## Задачи

### FG-HB · capture фактической попытки

- Источник и ревизия: аудит §10 S01 и §§2–4, 9; historical baseline Core `64eca38a`/HB `9b71dd8`; current evidence is Core `917faf5e`, HB `c603dab`, свежие H1–H3 в Core/HB handoff (27.12.2026), очередь RepairPlan H1–H3.
- Владелец: HybridCPU Compilers, `Compilers/HybridCPU_Compiler/HardwareBridge`; Core владеет семантикой C# и экспортным контрактом. Приёмщик capture — Core/Host consumer, Studio Integration потребляет только принятый пакет.
- Приоритет: P0 для достоверной диагностики CPU; инфраструктура входов сама по себе не расширяет C# lowering.
- Текущее состояние: H1/H2/H3 имеют свежие аудиты с `Blocked/NotRun` на полноту или утверждённые внешние входы; локальная HB сборка в handoff отмечена `BuildConfirmed` только для default graph. Совпадающее имя F02/H1 RepairPlan не является аудиторским GAP-02.
- Целевое состояние: фактический same-attempt контекст проходит через существующее семейство capture bridge execution/reuse сообщений и выбранные Core stage/artifact outputs. Не вводить новый общий capture DTO или пакет ради будущих возможностей семантики. Путь/identity проекта, ordered Csc inputs, generated outputs, SourceLink/embedded files при их участии, producer/actor/SDK/runtime inventory, invocation/attempt/request, capture scope, raw lengths/SHA, gap/loss/refusal собираются только тем существующим producer, для которого подтверждён соответствующий scope. Наблюдённая полнота не доказывает ненаблюдавшиеся загрузки.
- Зависимости и точные входы: существующая версия сообщения из реестра `#contracts`; утверждённая Deployment binary tuple с canonical path, version, byte length, independently approved SHA и provenance нужна только для deployment/protected scope. Host same-attempt invocation, snapshot, lease/claim/deadline и policy нужны только там, где их требует Host-backed маршрут. Версия нового сообщения здесь не выдумывается: новые типы остаются Draft в своём owner specification и не считаются межрепозиторным контрактом. До поступления входов protected capture не активируется.
- Результат и инварианты: используемые существующие raw bytes связаны с их digest и длиной; порядок компиляционных входов сохраняется; неизвестная потеря наблюдения даёт `Incomplete`; mismatch, expired lease и неизвестная схема отклоняются. При отсутствии capability сохранить допустимый обычный локальный маршрут с предупреждением либо прекратить запрос, если capture обязателен для выбранной policy.
- Диагностика: причина refusal с attempt, отсутствующим полем/scope, версией и владельцем недостающего входа. Недостаток данных нельзя превращать в подтверждение исходного контекста.
- Приёмка: соответствующие existing readers проверяют границы до аллокаций, wire version, exact bytes/length/SHA и same-attempt fields там, где они определены; missing/mismatch/stale tuple отказывает. Любой новый transport сначала получает Draft owner spec, затем reader review и только после этого producer activation. Тестовые сценарии внесены в `docs/TEST_TODO.md` как `NotRun`.
- Evidence: [RepairPlan CURRENT](../RepairPlan/CURRENT.md), H1–H3 в [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md), [HB Capture handoff](../../current/HB_CAPTURE_HANDOFF.md), [capture adapter](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs>).
- Статус: `Blocked/NotRun` для H1–H3 complete capture. Блокеры: Deployment — approved binary/inventory tuple; Host — same-attempt authority и live lease; Host — same-attempt custody и approved authority. Ближайший результат 00-base — существующий локальный путь и consumer/refusal inventory по исходникам; он не требует живого cross-project runtime и не переводит H1–H3 в Integrated.

<a id="contracts"></a>
## Реестр межрепозиторных переходов

У каждой строки ровно один schema owner для конкретного сообщения. Producer и consumer не делят ownership схемы. Слова `Draft` и `Proposed` обозначают плановый идентификатор спецификации, а не готовый wire identifier. Если действующее сообщение перечислено с версией, это подтверждает только наличие reader/source в зафиксированной ревизии. `ReaderReady`, `WriterReady` или runtime `Integrated` этим фактом не присваиваются.

| Сообщение и версия | Producer → consumer | Единственный schema owner | Порядок | Capability отсутствует или версия не поддержана |
|---|---|---|---|---|
| `circuitweave.local-snapshot-request/v3` | Core CLI формирует request из HB manifest → Core compiler и Studio Integration проверяют материализованный request | Core CLI | Сначала readers для v3 и точных manifest/snapshot pins, затем producer | При расхождении поколения, companion или attempt отклонить. Существующий legacy request читать только по его версии. |
| `hardwarebridge/local-snapshot-input/v3` | HB LocalMsBuildCompiler → Core CLI request factory; Studio Integration проверяет тот же envelope для candidate | HB Capture | Core и Studio принимают версию и bounds → HB активирует согласованный writer | Неполная связка либо неизвестная версия дают отказ в данном маршруте. |
| `circuitweave.csharp-hls-sdk-project-capture/v1`…`/v11` (existing versions) | HB SDK project-capture producer → Core C# project context consumer | HB | Core reader-first для используемой версии → HB writer → same-attempt consumer | Неизвестная version, потеря scope или поля дают refusal/Incomplete. Не склеивать с независимой Host authority |
| `hardwarebridge/csc-job-usage/v1`, `scope=cscJobObjectTree` (existing execution observation) | HB Local Csc observer → Core request/execution consumer | HB | Согласовать точный execution consumer scope и default flags → reader → optional producer activation | отсутствие счётчиков остаётся отсутствием/null; это Csc tree, не Host workload. Без opt-in сохранить default route без метрики |
| `circuitweave.packed-transition/v3` | Caller предоставляет pinned object-state companion → Core CLI декодирует и связывает с выбранным методом; Studio Integration читает candidate | Core CLI | Сначала readers с явным v3, затем допуск producer по H1–H3 | Неподдержанная версия или недостающий companion дают refusal; чтение метаданных сохраняет CandidateOnly. |
| `circuitweave.local-packed-transition-prepared/v1`, `circuitweave.local-packed-transition-binding/v1`, `circuitweave.local-packed-transition-stage/v1` | Core CLI создаёт локальные receipts → HB LocalMsBuildCompiler и Studio Integration проверяют соответствующие шаги | Core CLI | Сначала сверить ожидаемые поля у HB и Studio, затем включать writer для исходного attempt и pinned companion | Нет обязательного receipt/совпадения attempt — отказ. Prepared не удостоверяет staging или publication. |
| `circuitweave.csharp-hls-applied-run-{name}/v2`, где name = policy, session, execution, result, manifest, commit | Host связывает комплект с original ExpectedContext, commit и шестью pins → Studio Integration проверяет → UIv2 получает проекцию | Host для admission/commit envelope | Сначала bounded reader и original Host tuple, затем writer и отдельно UI assignment receipt | Нет Host pins, authority, lease либо версия неизвестна — отказ. Local publication не подтверждает applied-run. |
| `cw-int09-hwir`, `hwir/v0.1`; journal ordered roles `cw-int07-hwir-after` и другие role IDs пока только owner proposal | Core publication producer → Studio Integration artifact/design readers | Core владеет HWIR bytes и Core publication artifact index; Studio не присваивает root association | Exact artifact pins/manifest → Studio reader → root join только после отдельного Host authoritative rootBinding receipt | Без selected-root binding показать candidate artifact, не утверждать Source→RTL lineage. Journal role mapping/codec `hwir/v0.1`, `CircuitWeave/HWIR/canonical/v1` согласованы только как Proposed fields; не writer-approved |
| Studio packed applied-run outer manifest v3 (proposed, `packed-applied-run/v3-draft`, local planning alias only) | Host same-attempt publisher → Studio Integration reader | Host — предлагаемый единственный owner outer schema; schema ещё не утверждена | Owner spec с roles/path/caps/lifetime → reader review → Host writer; не выводить из packed transition/v3 | До owner response/ReaderReady остаются current refusal/CandidateOnly; не называть proposed alias фактическим wire identifier |
| Physical raw report descriptor (ST07 current proposal; `physical-raw-report/v1-draft`, local planning alias only) | EDA/physical producer → Host intake → Studio Integration evidence reader | Physical/EDA evidence owner — единственный будущий owner descriptor schema; текущая запись AUD ещё не устанавливает утверждённого имени/version | Owner задаёт ordered chunk descriptor/raw length/SHA/budgets → readers принимают → producer writer после ReaderReady | Без owner-approved bounds, artifact identity и raw pins physical evidence `Blocked/NotRun`; stdout text не заменяет exact raw report |
| PQ `pq-scoped-verdict/v1` (existing schema proposal, issuance `Blocked`) | Independent verifier → Publishing/Studio Integration verdict reader → UIv2 | Independent verifier/schema governance владеет verdict schema; Publishing не меняет schema при выдаче | Schema owner/frozen pins → reader acceptance → signed issuance → Studio consumes same-scope artifact | Без signature/role/current authority/independent pins/scope остаётся `Incomplete/Blocked`; Local/CandidateOnly не проецируется в PQ verdict |
| COST diagnostic sink/correlation (owner inputs incomplete; `cost-observation/v1-draft`, local planning alias only) | HB observation producer → Host sink → Studio Integration diagnostics | Host/COST governance — будущий единственный владелец sink envelope; HB остаётся владельцем producer counter API | Approve exact frequency/range/scope and observation identity → reader → producer | Без согласованного schema/API tuple и approved cohort метрика `EvidenceUnavailable/NotRun`; не объявлять измеренный COST |

Проверяемые места создания и чтения локальных сообщений — [Core CLI request factory](../../../src/CircuitWeave.Cli/CSharpHlsLocalRequestFactory.cs), [Core packed companion codec](../../../src/CircuitWeave.Cli/CSharpHlsPackedTransitionV1.cs), [HB LocalMsBuildCompiler](<../../../../HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/LocalMsBuildCompiler.cs>) и [SDK capture reader](../../../src/CircuitWeave.Cli/CSharpHlsProjectCaptureV1.cs). Версия HWIR payload, версия outer manifest и версия PQ verdict сверяются по каждому сообщению отдельно.

Для результатов FG-01…16, которых ещё нет в согласованном обмене, версия проекта спецификации — **draft 1**. Владелец экспортного контракта — Core. По каждой возможности Core описывает отдельный тип результата, допустимые поля и лимиты: identity/call/effect для Ф01, CFG/regions для Ф02, calendar/binding для Ф03, II/banking, instance/channel, числовой профиль и интерфейсы для Ф04–07, измерения и форматы для Ф08, границы вызовов и памяти для Ф09. Integration сначала принимает версию, проверяет привязку к исходному root/attempt и узнаваемую capability. Затем Core активирует producer. До согласования wire ID читатель сообщает «формат недоступен» и не включает зависящую от него настройку. Для настроек обратного направления Studio передаёт Core только объявленные profile/target/limits в запросе согласованной версии. Core повторно проверяет значения и выдаёт причину отказа для недоступного binding. HWBridge сохраняет существующий capture контракт.

### Связь S01…S08 с семействами сообщений

| Studio стадия | Переиспользуемое семейство из этого реестра | Граница отображения |
|---|---|---|
| S01 Sources | local snapshot/capture input, applied-run exact source pins | Source spans и provenance только из producer evidence |
| S02 Bindings & IP | applied-run request/commit context и Core capability/configuration fields в versioned producer documents | UI не расширяет Core-accepted values |
| S03 HWIR | `cw-int09-hwir`, `hwir/v0.1`, ordered journal/artifact roles | Root association только с authoritative same-attempt rootBinding |
| S04 Optimization | Core schedule/allocation artifact family через pinned publication index | Не выдумывать latency, schedule certificate или ranking |
| S05 SystemVerilog | applied-run publication artifact family с exact output IDs/length/SHA | External backend outputs имеют отдельного producer/tool identity |
| S06 Simulation | Core execution/BIR observation family и applied-run context | События остаются producer-ordered и привязаны к attempt |
| S07 Verification | independent signed PQ verdict v1, plus exact source/artifact receipt families | Показывать scope и applicability G1–G5, не выводить verdict из локальных статусов |
| S08 Physical | physical raw-report proposed family, eventual Host receipt and PQ verdict | Raw measured report, external tool result и qualification показаны отдельно |

## Рабочие точки реализации

- [Studio Integration project](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj>) читает и проверяет producer документы. [Applied-run v2 reader](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CSharpHlsAppliedRunV2Reader.cs>), [packed candidate reader](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/StudioPackedTransitionCandidateV1Reader.cs>), [design index reader](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CSharpHlsDesignIndexReader.cs>) и [publication projection](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/CompiledDesignCatalog.cs>) задают текущие, ограниченные read surfaces.
- [UIv2 project](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj>) потребляет Integration projections. [Source snapshot view](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Source/SourceSnapshotComparison.cs>), [artifact explorer](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Panels/ArtifactExplorerProjection.cs>) и [physical workspace projection](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Physical/PhysicalWorkspaceProjection.cs>) относятся к разрешённым UIv2 компонентам.
- [HWBridge capture adapter](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs>) и [local compiler host](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/LocalCompilerHost.cs>) являются текущими producer-side точками. Их существующий contract scope не расширять плановым cross-project DTO. Studio получает результат через Core/Host consumer boundary, не прямым чтением внутренних HB объектов.

### FG-00-BASE и FG-00-RUNTIME · базовая проверка и отдельный live handoff

- FG-00-BASE проверяет статически версии/owners/refusals из реестра, существующие readers и разрешённые source paths по заданным ревизиям. Владелец — Studio Integration совместно с Core/HB owner своего сообщения. Приоритет P0. Входы — три recorded HEAD и task evidence. Результат — reviewable reader/consumer map, без runtime cross-project claim. Приёмка — все реально существующие identifiers ссылаются на исходник или handoff, новые aliases маркированы Draft, один owner на каждый message. Статус планирования `Proposed/NotRun`.
- FG-00-RUNTIME — будущая отдельная acceptance-задача для Standard/ExtendedLocal producer→consumer пути, после завершения static base. Она не подразумевается входом/выходом 00-base и не блокирует статическое закрытие фазы. Владелец — Host/HB runtime producer и Studio Integration reader; UIv2 присоединяется после verified read. Нужны один pinned same-attempt fixture, совместимые actual binaries/flags и reader-ready version. Проверить commit/refusal, expiry/mismatch, artifact lengths/SHA и отображение UI assignment. До исполнения `NotRun`. StrictIndependent, approved deployment tuple и physical/COST остаются отдельными QualificationTrustPlan/RepairPlan scopes со своими external blockers, не требования FG-00-RUNTIME.

### FG-S01 · C# sources и provenance

- Источник: аудит S01, GAP-01…04, 15–16; ревизии и handoff выше. Приоритет P0.
- Владелец: Studio Integration предоставляет диагностику; UIv2 визуализирует. Core Frontend/Roslyn остаётся producer семантических результатов, HB поставляет фактически захваченные inputs.
- Текущее состояние: ограниченные behavioral profiles; произвольная object identity, call graph и capture closure не гарантированы. Свежий Core/HB H1–H3 остаётся `Blocked/NotRun` для внешней полноты.
- Целевое состояние: после FG-01…04 и FG-15/16 по каждой возможности показать source location, вызов/root, специализацию, storage identity/alias summary и profile decision из producer evidence. Не вычислять семантику параллельно в Studio. Требуются same-attempt source pins, frontend diagnostics и поддерживаемая версия Core DTO.
- Результат и инварианты: source/call/storage graph связывает каждую строку с source span и core-produced IDs; неизвестный alias, неполное capture, unsupported syntax имеют раздельную причину. Нет silent fallback к другому root.
- Приёмка: для `Cpu.Step` граф и диагностики однозначно относятся к root и snapshot; одинаковый ID означает одну producer identity, отсутствующая evidence отображается `EvidenceUnavailable`/`Incomplete`.
- Evidence: аудит §10 S01, [COMPILER_DOMAIN](../../current/COMPILER_DOMAIN.md), `src/CircuitWeave.Studio.Integration/CompiledDesignCatalog.cs`.
- Статус: `Proposed/NotRun`. Блокер downstream: FG-01…04 semantic producer; HB capture для provenance. ID этой задачи FG-S01 не связан с RepairPlan ST01.

### FG-S02 · bindings и IP settings

- Источник: аудит S02, M01–18, A07–09, P04–16 и GAP-04/05/06/08…13; ревизии выше. P0 baseline; новые настройки только после producer capability.
- Владелец: Core владеет допустимыми архитектурными параметрами и экспортным контрактом; Integration валидирует и передаёт; UIv2 показывает их. HWBridge не выводит bindings из незафиксированного состояния IDE.
- Текущая поддержка: отдельные ограниченные RAM/FSM и architecture options, часть параметров структурная или CLI-only. UI parity не подтверждён для общего behavioral subset.
- Цель: schema-driven редактор выбора только реально поддержанных memory/FU/ports/channels/numeric formats/interfaces и параметров target. Ключ варианта содержит значения и версию producer contract.
- Зависимости и входы: FG producer capability descriptor, constraints/target pins, допустимые values и default от Core. Без них поле read-only/недоступно с причиной, а запрошенный неизвестный вариант отклоняется Core.
- Результат/инварианты и приёмка: UI не расширяет domain допустимых значений; roundtrip настроек точен, конфликт target/profile диагностируется до запуска; default и imported workspace совместимы с RepairPlan/ADR-0031.
- Evidence: [COMPILER_DOMAIN](../../current/COMPILER_DOMAIN.md), `src/CircuitWeave.Studio.Integration/CompiledDesignCatalog.cs`, `src/CircuitWeave.Studio.Integration/CSharpHlsAppliedRunPublication.cs`.
- Статус `Proposed/NotRun`; зависимость на FG-01…16 по функции. ID FG-S02 не совпадает по смыслу с RepairPlan ST02.

### FG-S03 · HWIR и архитектурная композиция

- Источник: аудит S03, §§6–8, аппаратные объекты, GAP-05…14; revision выше; P1 кроме CPU-минимума. Владелец UI: Studio Integration/UIv2; producer Core.
- Текущее состояние: каталог показывает существующие roots/artefacts и ограниченные RAM/schedule projections. Это не подтверждает automatic C# lowering для структурных примитивов. Отдельные свежие A1–A3 записи оставляют authority и Source→RTL lineage `Blocked/NotRun` без полного same-attempt tuple.
- Цель: отображать HWIR, memory banks/ports, FU/opcode binding, sequencer, roots, channels, protocol adapters и их provenance только когда producer экспортирует точную descriptor/schema/capability. Перекрёстные root связи именуются идентификаторами артефактов и версией контракта.
- Приёмка: каждое изображение связано с root, Core BIR/HWIR digest и attempt. Structural-only помечен structural-only, не automatic lowering. Отсутствующий companion или неизвестная версия не показывается как валидный единый дизайн.
- Статус `Proposed/NotRun`, зависит от задач-продюсеров FG и A1–A3 для квалифицированной lineage. Точные точки: `src/CircuitWeave.Studio.Integration/CompiledDesignCatalog.cs`, Core `docs/current/COMPILER_DOMAIN.md`.

### FG-S04 · scheduling, allocation и design-space variants

- Источник: S04, A01–A20, GAP-05…08/11/13. P0 отображение доступных CPU расписаний; затем P1.
- Владелец: Core architecture/scheduler производит schedule/allocation и ограничения. Studio Integration принимает их; UIv2 редактирует допустимые варианты.
- Текущее состояние: typed RAM/BIR/Architecture/HWIR checkpoint и bounded variants описаны в `COMPILER_DOMAIN.md`; общий multi-variant synthesis, общий UI редактор и memory latency schedule ограничены. Structural PPA estimate не равно измерению.
- Входы и зависимости: FG-05/06, затем FG-07/11/13; pinned target, memory latency/ports, resource capacities, schedule certificate или producer diagnostics. Не подменять отсутствие memory latency произвольным числом.
- Критерий: все варианты имеют уникальную identity и pins; зависимые потомки инвалидации согласуются с ADR-0031; scheduling invariants подтверждаются Core, Studio только рендерит. Ошибка или отсутствующий сертификат маркируется; не присваивать оптимальность.
- Результат: воспроизводимый список конфигураций с schedule/allocation facts и статусом подтверждения. `CandidateOnly` означает текущую локальную кандидатуру без глобальной квалификации.
- Evidence: `docs/current/COMPILER_DOMAIN.md`, Integration `CompiledDesignCatalog.cs`, `CSharpHlsAppliedRunPublication.cs`; свежие P1/P2 и COST handoff требуют owners/pins/receipts.
- Статус `Proposed/NotRun`; зависит от Core schedule artifacts и fg входов. S04 из аудита отличается от RP ID.

### FG-S05 · SystemVerilog и export

- Источник: S05, §8 backend formats, GAP-14 и 12, A20. P1 существующий SV export; P2 дополнительные форматы.
- Владелец: Core/backend producer и экспортные DTO; Integration принимает пакеты; UIv2 запускает экспорт и связывает результат с выбранным root/variant. HWBridge capture не producer RTL.
- Текущее состояние: SystemVerilog поддержан в обозначенных ограниченных путях; VHDL/SystemC/RTLIL/IP-XACT/AIG/C99 не установлены как общий нативный маршрут. FPGA/ASIC используют внешние инструменты в отдельных scopes.
- Цель: capability manifest на формат, backend/tool version, входную схему и scope; выбрать внешний адаптер либо Core emitter только после отдельного решения. Покрытие интерфейсных примитивов и ограничения пишутся явно.
- Приёмка: экспортированный набор байтов и manifest закреплены lengths/SHA, root/variant/target и producer; unsupported format даёт отказ с владельцем отсутствующего backend. Результат внешнего инструмента не приписывается Core как собственный emitter.
- Evidence: аудит §8; `src/CircuitWeave.Studio.Integration/CompiledDesignCatalog.cs`, [RepairPlan 07](../RepairPlan/07-architecture.md), [ADR-0031](../../adr/ADR-0031-optional-qualification.md). `BuildConfirmed` допустим только для реально выполненной выборочной Release сборки, пока `NotRun`.
- Статус `Proposed/NotRun`, downstream от FG producer.

### FG-S06 · multi-transaction simulation и наблюдение

- Источник: S06, M/P/A и GAP-01…13; P0 для Cpu.Step. Владелец runtime semantics Core; Integration подаёт same-attempt inputs; UIv2 визуализирует события.
- Текущее состояние: BIR interpreter и отдельные simulation mechanisms есть, но нельзя обобщать существующую bounded поддержку на новые семантики или недоказанную parity.
- Цель: трассы транзакций 8080 с состоянием CPU/памяти, BIR effects, scheduler stalls и позже backpressure/workers. Каждое событие содержит root, attempt и такт/ordinal из producer. UI не переупорядочивает эффекты.
- Зависимости: FG-01…06 и Core-produced execution trace. Поздние данные channels, loop pipelines, protocol adapters по FG-07…12. При отсутствии trace показывать причину и доступный лог, не симулировать другую модель незаметно.
- Приёмка: сохранён порядок observable effects; переходы памяти соответствуют той же модели и явно указанному latency; trace сопоставляет BIR и root; no claim RTL parity без отдельного verdict.
- Evidence: `docs/current/COMPILER_DOMAIN.md`, Core `docs/roadmap/RepairPlan/06-semantics.md`, Integration `CompiledDesignCatalog.cs`.
- Статус `Proposed/NotRun`, FG-01…06 блокируют полный CPU.

### FG-S07 · semantic и structural verification diagnostics

- Источник: S07, GAP-01…16 и T/O/M/C/A/P; P0. Владелец Core Verification для verdict; Studio представляет scope и evidence; независимый verifier владеет отдельным verdict.
- Цель: результаты source→BIR, identity/alias, ordered effects, memory, scheduling/resources, generated RTL и physical checks показываются отдельными стадиями со scope, exact pins, owner, attempt, verdict, refusal и status.
- Текущее состояние: независимый SEM1/SEM2 handoff сообщает, что без same-attempt независимого semantic oracle, provenance и fault/negative receipts runtime/RTL parity/qualification `NotRun`. Существующие локальные статусы не поднимать. Структурный primitive, HLS lowering, profile restriction и external tool показываются разными типами факта.
- Приёмка: G1–G5 applicability и expected pins независимы от candidate; receipt подписан нужной ролью и связан с исходной попыткой; verdict задаёт declared scope. `BuildConfirmed`, `Integrated`, `CandidateOnly` сохраняют значение. Protected/remote/physical/COST отображаются только в своих scope; нет выдуманного pass.
- Зависимости: FG producer evidence; для строгого qualification `QualificationTrustPlan` external pins, role schema, observer, signed receipts и verifier. При отсутствии оставить Standard/ExtendedLocal маршрут и показать строгий статус incomplete/blocked.
- Evidence: [RepairPlan 06](../RepairPlan/06-semantics.md), [QualificationTrustPlan](../QualificationTrustPlan/README.md), [ADR-0031](../../adr/ADR-0031-optional-qualification.md), SEM1/SEM2 и A1–A3 свежего Core/HB handoff.
- Статус `Proposed/NotRun`; independent verifier and external authority blockers явно сохраняются.

### FG-S08 · measured PPA/physical design view

- Источник: S08, A19–20, backend §8 и audit hardware list, GAP-13/14. P1 measurement plumbing, после FG-13; физическая квалификация separate scope.
- Владелец: Core формирует варианты/intent; физический/backend tool producer выдаёт report; independent observer/verifier подписывает применимый verdict; Studio Integration/UIv2 сопоставляет закреплённые baseline/follow-up и показывает.
- Текущее состояние: Structural estimates доступны в части Core. Это не measured PPA. Whole 8080 SKY130 demo — внешний эксперимент; доступные handoff записи указывают physical evidence and independent verdict blockers.
- Вход: target/PDK/tool binary tuple, constraints, source/BIR/HWIR/RTL intent pins, complete routed reports, raw length/SHA, paired cohort, machine/cache/warmup/repeats/correlation для COST, independent expected pins, receipt/scope. Невалидный/несопоставимый physical report исключается из сравнения с причиной.
- Приёмка: UI различает estimate, measured result, external tool output и independent qualification. Pareto ranking только для pinned compatible cohort. G1–G5 и receipt с заданным scope для StrictIndependent, без вывода физического pass из локального результата.
- Evidence: [RepairPlan CURRENT](../RepairPlan/CURRENT.md), [QualificationTrustPlan physical](../QualificationTrustPlan/05-physical.md), PQ-13…16 и COST1/COST2; `CompiledDesignCatalog.cs` для существующей candidate projection.
- Статус `Blocked/NotRun` для measured physical/strict; локальное структурное отображение `Proposed` до consumer verification. Ближайший результат — owners supplied approved tool/PDK tuple и paired baseline cohort.

## Политика маршрутов и межрепозиторный порядок

Standard/ExtendedLocal остаётся самостоятельным инженерным маршрутом по ADR-0031. В этой фазе Core producer публикует только поддержанные результаты, HB захватывает фактические входы в согласованном scope, Integration читает после reader-first согласования версии, UIv2 отражает scope и причину отказа. Прямой вызов читателя без capture/Host допустим только для штатной локальной компиляции, явно помеченной local и не выдающей Host/qualification утверждений. Отсутствие capability сохраняет совместимый предыдущий режим только когда ADR/профиль это разрешает, иначе отказ до исполнения.

StrictIndependent — отдельная ось Qualification. Кандидат не формирует собственные expected pins, не подписывает собственный receipt и не назначает себе verdict. G1–G5 подбираются по применимости к scope; каждый применимый gate связывается с независимым expected pin, исходной attempt correlation и signed receipt. Verdict — независимый и ограниченный указанным source, toolchain, target, artifact, policy и сроком. Без CA/issuer/observer/approved tool tuple, independent expected pins и same-attempt evidence StrictIndependent остаётся `Blocked/Incomplete/NotRun`. Local `BuildConfirmed`, `Integrated`, `CandidateOnly` значения не меняются.

Порядок handoff для будущих writers: (1) Core публикует versioned DTO и отказ на неизвестную capability; (2) Studio Integration reader подтверждает identity, limits и refusal; (3) HB producer и Core exporter активируются под эту версию с same-attempt context; (4) UIv2 после read-side интеграции включает соответствующие controls/visualization. Смена producer schema требует нового reader acceptance, не implicit reuse.

## История C1 до исправления формата · cw.nop-reader-ready/v1 · Turn 2

**Ревизии и редактор.** Проверка исходников выполнена при Core HEAD 917faf5e3c1f62ad3e3ad536e1898cc04d2197a2, HybridCPU Compilers HEAD 263d395c3fdb44eeff78cc4d0113f7331197fa54 и Studio HEAD ff83945b6e04d2b06ef5e2c5cefded4e07851c3e. Редактор записи — Turn 2 (/root/oracle). HB worktree содержит локальные правки в HostAuthorityTransportV1.cs и NopReaderReadyExportReaderV1.cs; Core worktree содержит локальную правку PinnedStep.cs; Studio worktree содержит локальную правку NopReaderReadyExportBoundaryV1.cs. SHA-256 текущих файлов: HB transport 194A29579CE055F7CCAD67F9A0FEB032C1034BF83FB7C688A063EA05B350AEE6, HB reader 3C14BEA5688AC1D005050F5F98F33332C25533490DF47C0CF10F591A82EBE90F, Core codec/DTO 432AFE5C68826DA54BCFF669430694B1B33D44D321EFF5D336919858F128F422, Studio boundary C73BE25F0947ECF5FB2102D1BF751404B7D24EA2ABC678FE952DC3FD1C55A9A1.

**Несовпадение wire блокирует общий reader.** Core NopReaderReadyExportCodecV1 использует JsonSerializer.SerializeToUtf8Bytes(value) без camelCase options или явных JsonPropertyName. Поэтому текущая сериализация имён полей остаётся PascalCase. HB NopReaderReadyExportReaderV1 требует camelCase и case-sensitive deserialization; Studio boundary обращается к camelCase именам через JsonDocument. Текущие потребители не читают Core bytes. Имена отказа тоже различаются: Core и Studio используют refusalReason, HB wire-модель ждёт refusalDetail. Core является владельцем экспортного wire; reader-first статус и общий round-trip не подтверждены.

**Разная проверка source pins.** HB reader требует оба capability flags явно равными false, отклоняет повторные JSON properties, требует независимо ожидаемое множество SHA, сверяет точное количество и отклоняет повторяющиеся digest. В parsed result HB оставляет лишь SHA values, игнорируя path и bytes после их наличия в wire. Studio проверяет path, bytes и SHA каждого переданного pin и требует непустой список, но expectation содержит только AttemptId/OwnerId/CustodyId. Поэтому Studio пока проверяет payload pins, но не сравнивает их с независимо удерживаемым ожидаемым набором. Core codec проверяет digest предоставленных source bytes и canonical serialization, но не задаёт matching policy для consumer-owned pins.

**Текущая граница HB authority transport.** HostAuthorityTransportV1 копирует Canonical BIR и approved export buffers до дальнейшей проверки, проверяет форму expected source SHA и ровно одно строковое поле attemptId в export. Эта функция не сверяет schema, OwnerId/CustodyId и canonical BIR pin внутри export с authority bundle. Она подтверждает только свой локальный transport gate и не доказывает external Host authority, custody, consumer acceptance или admission. Реальный same-AttemptId Host bundle всё ещё отсутствует.

**Статус и следующий проверяемый результат.** SourceReviewed / Proposed / Blocked. HB изменения не поднимают F00 до ReaderReady, WriterReady или Integrated. Следующий owner — Core export codec для точного wire naming/serialization; затем HB и Studio readers должны независимо сверить один зафиксированный export, source paths/pins, отказ и false capability flags. Требуемые внешние Host custody входы и runtime evidence остаются отдельными блокерами. Сборка, restore, тесты и runtime здесь не запускались.

## Плановые ограничения исполнения

В рамках Turn 2 production-код не редактировался; сверены указанные в этом разделе текущие локальные правки Core, HB и Studio. Тесты, сборки, restore, runtime simulation и qualification не запускались, их текущий статус `NotRun`. Для будущей реализации владельцы фиксируют сценарии в `docs/TEST_TODO.md` со статусом `NotRun`. Разрешённые выборочные `dotnet build <проект> -c Release --no-restore` допустимы только после проверки SDK, references, assets, RID и flags. `CircuitWeave.Studio.WinUI` полностью исключён и не входит в чтение или транзитивный граф.
## C2

**CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1.** Редактор Codex. Основание — рабочие ревизии в [журнале Core/HB](../RepairPlan/handoff-core-hb.md) и [журнале Studio](../RepairPlan/handoff-studio.md). Сверка с внешним аудитом от 29.12.2026 ограничена фактами, проверенными в исходниках. Прежняя запись C1 описывает состояние до правок.

| Риск | Что изменено | Что осталось проверить |
|---|---|---|
| RW-23, RW-29. Разные имена и кодирование | В трёх проектах совпадают обязательные свойства JSON, byte[] передаются как base64, поля отказа refusalCode и refusalReason идут парой. Проверяются размер, глубина, повторные и неизвестные имена. После сверки полей оба reader требуют точного канонического представления байтов. | Передать один реальный экспорт Core обоим читателям без пересериализации. Не переиспользовать прежние локальные PascalCase-байты. |
| RW-25. Потеря пути при сравнении SHA | Core сворачивает одинаковые вхождения Cpu.cs из Step и ProcessOp и сортирует пути ordinal. HB проверяет каждый путь, содержимое и независимый SHA. Разные пути с одинаковым SHA сохраняются. | Host предоставляет карту SourcePathPins и множество SourceSha256Pins той же попытки. Вход только с множеством SHA возвращает SOURCE. |
| RW-26. Контекст Studio | При передаче CanonicalSha256 и SourcePathPins сверяются оба ожидания. При передаче одного из них возникает F00-EXPECTED-PINS. Без обоих остаётся только проверка контекста и внутренней согласованности. | Независимые входы должен предоставить владелец импорта. Любой результат остаётся CandidateOnly. |
| RW-27. Подмена Compilation и admission | TryExportNopReaderReadyV1 использует компиляцию владельца из ReadNopStepV1. Фасад с явно переданной компиляцией требует идентичный объект. Публичный путь с готовым admission повторяет чтение и сравнивает результат. | Публичный DTO сам по себе не доказывает происхождение. SourceBytes и набор файлов трёх ролей ещё не подтверждают полное замыкание проекта. |

**RW-24 до [C3](#c3).** LocalPublicationScope.ValidateHostAuthorityBundle проверяет текущую попытку. HostAuthorityTransportV1 не устанавливает доверенный источник OwnerId, CustodyId и export digest. LocalProjectHost.RunForPublicationAsync передаёт retain контекст scope, без проверенной копии bundle. Следующий владелец Host/Deployment должен связать входы с живой арендой, передать именно проверенные байты и исключить публикацию при несовпадении. Raw reader и transport остаются разными границами.

Состояние C2 ограничено исходниками. Writer для публикации не включён, флаги STA/HWIR ложны, Integrated, runtime и qualification не подтверждены.

## C3

Редактор Codex HB · 3e2572de · C3-HB-01 / C2-06 / RW-24. ReaderReady по исходникам, Host/Deployment Blocked.

После допуска в store новый LocalProjectHost.RunForPublicationAsync сначала запрашивает ожидания для LocalAdmissionContext, затем комплект той же попытки. HostAuthorityTransportV1 проверяет invocation, claim, attempt, lease, UTC deadline, capture и local snapshot. Отдельно сверяет владельца, custody, source snapshot, SHA экспорта и BIR. Строгий читатель C2 использует внешние пары путь–SHA. Экспорт с отказом либо с другими байтами BIR отклоняется. LocalPublicationScope повторно читает admission после разбора. Перед retain также сверяется ревизия с исходной до запросов. В callback передаётся проверенная копия.

Прежний вход с двумя SHA возвращает AUTHORITY_EXPECTATIONS_REQUIRED. Старая Host-перегрузка выдаёт этот отказ до capture через InvalidDataException.Data["HostAuthorityRefusal"]. Обычный Local без HostAuthority и правила CAS не изменены. Владелец Host/Deployment должен предоставить независимый источник ожиданий и фактический комплект. Делегаты сами по себе не подтверждают происхождение ожиданий. SourceSnapshotSha256 сверяется с внешним pin и не выводится из экспорта. Никаких новых прав публикации, запуска или qualification.

## C143 · Core F00 wire codec

Core now owns an explicit strict codec for the existing `cw.nop-reader-ready/v1` envelope. It uses canonical camelCase property names and base64 byte arrays, validates source ordering and SHA-256 pins, bounds payloads, and rejects capability flags. No downstream reader or caller was changed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C144 · Core F00 facade export

The validated Core ReaderReady facade now has an explicit export entry into the canonical v1 codec. Export refuses capability escalation or AttemptId mismatch before serialization. No downstream reader or caller activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C145 · Core F00 canonical bytes

The Core ReaderReady codec now refuses semantically valid but noncanonical JSON after strict parse and digest checks. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C146 · Core F00 malformed input

ReaderReady codec parsing now refuses null source-pin structures before immutable conversion, retaining typed bounded refusal. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C147 · Core F00 streaming bounds

Core ReaderReady parsing now applies bounded streaming JSON checks before deserialization. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C148 · Core F00 typed export

Core now exposes a bool/out-refusal facade-to-wire export path consistent with existing reader APIs. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C149 · Core F00 typed import

Core now exposes a bool/out-refusal raw-byte import path for the strict ReaderReady codec. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C150 · Core F00 expected context

Core now offers a typed import overload that compares ReaderReady bytes with independently supplied attempt, ownership, custody, canonical and source path pins. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C151 · Core F00 expected source bytes

The Core expected-context import boundary can now bind candidate source pins to independently supplied source bytes and their digests. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C152 · Core F00 canonical expected bytes

Core expected-context import can now bind candidate canonical bytes to independently supplied bytes and digest. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C153 · Core F00 expected source-map completeness

The Core import boundary now refuses incomplete expected source-byte maps instead of silently checking only a subset. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C154 · Core/HB ReaderReady policy parity

Core export/import now shares bounded text and normalized path policy with the reviewed HB reader contract. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C155 · Core mandatory expected context

The Core independent expected-context overload now requires canonical and source bytes plus their digest maps as typed inputs. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C156 · Core expected metadata guards

Core expected-context import now rejects invalid caller-held metadata before candidate comparison. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.

## C157 · Core expected context snapshot

Core now copies expected maps and bytes before independent ReaderReady comparison. No downstream activation was performed. SourceReviewed / Synthetic/NotRun. No test, build or restore was run.
