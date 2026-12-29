# P0 · Идентичность объектов и межпроцедурный BIR

**Текущий статус:** FG-01/02 имеют Core source/build slices, one-Compilation reader guards, receiver/storage checks и typed refusal. `NopFetchOnlyBirV1`, `NopFetchOnlyAdmissionV1`, `NopReaderReadyFacadeV1`, export codec и caller существуют в узком scope. Pair/multi-root contract отсутствует; runtime, full Step lowering, HWIR и qualification остаются `NotRun`.
## Порядок

Cpu.Step хранит объектное состояние, вызывает методы и изменяет память. Сначала нужны устойчивые identity receiver/storage, finite instance model, межпроцедурные эффекты и alias facts. Затем можно безопасно назначить control flow и hardware resources. Gap анализа в §5 аудита не содержит оценок зрелости, поэтому здесь нет числовой шкалы или переноса непроверенных оценок. §11 не содержит собственно списка рекомендуемой последовательности. Приведённый здесь порядок является плановым выводом из зависимостей семантики и имеющихся evidence.

## FG-01 · GAP-01 — object identity, instances и aliasing

| Поле | План |
|---|---|
| Источник, ID, ревизия | GAP-01; O01/O02 (сохранение value-copy и nested field paths), O03, O04, O06, O08, O09, O10, O12; O16 как ограниченный внешний параметрический случай; RepairPlan `docs/roadmap/RepairPlan/README.md` и `CURRENT.md`; audit Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. |
| Владелец, приоритет | Core Semantic Core / Roslyn frontend; P0. Studio владеет только будущей визуализацией диагностики. |
| Текущая → целевая поддержка | Ограниченные receivers, same-receiver/disjoint-bank профили и отказ при неизвестном alias. Этот срез расширяет packed-state путь только для точного вызова instance-помощника на выбранном receiver и передачи scalar result в local assignment вызывающего метода, представленное как simple assignment в Roslyn CFG. До конечной compile-time heap и общей identity-модели для Cpu.Step путь не доведён. |
| Зависимости и точные входы | Roslyn typed symbols/CFG, constructor initialization, все достижимые методы, конечные allocation sites/counts, field paths, memory regions/views/accesses, entry point/target/semantic profile. FG-02 читает identities и alias proofs. |
| Ожидаемые результаты | Версионируемая Core-модель logical object identity и экземпляра; карта heap/storage, provenance allocation site, границы регионов; межпроцедурные `MustAlias`, `MayAlias`, `ProvenDisjoint`, Unknown summaries; source spans и диагностические reason codes. Schema/DTO меняется только владельцем контракта после согласования. |
| Инварианты и ограничения | Разные bounded instances не сливаются; identity транзитивна; отсутствие disjoint proof не трактуется как disjoint. Поля сохраняют layout, type и width. Разрешены только finite statically bounded objects. Reflection, GC, finalizers, неограниченный `new` и произвольная CLR heap semantics вне subset. Bounds/Unknown alias дают отказ до BIR/HWIR с точным местом причины. |
| Приёмка и evidence | Входной symbol для сквозной цели — `emu8080.Core.Cpu.Step(Memory)`; первая целевая инструкция — `Ops.STA(Memory,Cpu)`, выбранная dispatch-ветвью `0x32`. Исходник находится в `CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core/Cpu.cs` и `Ops.cs`. В `STA` результат `Registers.ReadImmediate(memory)` записывается в local `res`, затем выполняется запись памяти и сдвиг PC. Это показывает нужную связь receiver, результата и порядка эффектов, но FG-01 identity slice не включает эти методы целиком; отдельные FG-02/04 slices покрывают bounded reader/STA producer. Реализованные формы: точный pinned non-virtual instance helper на выбранном receiver; scalar value arguments; scalar return, сохранённый присваиванием в local, представленном как simple assignment в Roslyn CFG. Вызов внутри более крупного выражения, несовпадение типа local/result, неизвестный receiver и неполное или неоднозначное тело helper отклоняются. Для неподдержанного result назначения отказ содержит symbol метода, line span и source span; текст начинается с `Packed helper result requires a direct exact-type scalar local`. Порядок аргументов и CFG-эффектов сохраняется при клонировании helper SSA. Общая heap identity и alias summaries не добавлены. Выполнена сборка `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore` на SDK 11.0.101/net11.0: exit 0, 0 errors, 1024 warnings. Сценарии FG-01/02 в очереди остаются `NotRun`; runtime/equivalence/qualification NotRun. |
| Статус и блокер | Частичная реализация FG-01/02; BuildConfirmed только для указанной сборки Roslyn. Нет runtime или acceptance evidence. Следующий блокер для `Step` — конечное покрытие interrupt queue, выбранной ветви switch по opcode, RAM accesses и CPU/Memory receiver/storage в едином BIR с независимым semantic oracle. Для FG-01 внешний schema contract не менялся; FG-02/04 отдельно имеют ReaderReady export `cw.nop-reader-ready/v1`. |

## FG-02 · GAP-02 — instance calls, межпроцедурный BIR и порядок эффектов

| Поле | План |
|---|---|
| Источник, ID, ревизия | GAP-02; O05, O12, O16, O19, O20 (для finite target set как будущий subset); C12; T01/T02 (fixed widths и 64-bit bounds), T10 (overflow semantics для `+`, `-`, `*`), T12 (C# shift mask); audit Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. T07/T08 user numeric/operator specialization относится к FG-10. |
| Владелец, приоритет | Core Semantic Core, BIR и semantic verification; P0. Studio — consumer BIR и diagnostics. |
| Текущая → целевая поддержка | Bounded helper calls и ограниченный BIR. Реализован узкий шаг: receiver-bound packed helper возвращает built-in scalar в local assignment, представленное как simple assignment в CFG, после чего local участвует в дальнейшей SSA lowering. Это не lowering полного `Cpu.Step` и не общий call/result контракт. |
| Зависимости и точные входы | FG-01 object/storage identities и alias proofs; Roslyn CFG/symbol binding; constructor semantics; ref/out mode; call graph; memory state; diagnostics/source provenance для неподдерживаемых узлов. |
| Ожидаемые результаты | Typed BIR с межпроцедурным call/lowering, receiver identity, параметрами/результатами, control edges, effect tokens и source provenance; summaries чтений/записей storage, fault и termination boundary. Inlining допустим только при сохранении наблюдаемой семантики. |
| Семантические инварианты, границы | Допуск требует pinned exact non-virtual target, точного receiver binding и конечного helper expansion. Ссылочный receiver должен удовлетворять выбранному non-null profile; mutable struct helper на readonly struct root отвергается. Результат допустим только при присваивании local точного возвращаемого типа, которое Roslyn CFG представляет как simple assignment. Helper SSA клонируется с remap входного state и value arguments; выходные state writes коммитятся в порядке вызова. Общие ref/out, call graph summaries, fault/termination boundary и доказательства alias между произвольными receiver не реализованы. Неизвестный target/effect получает отказ. Делегаты, Func/Action/closures и interface calls ограниченного конечного набора остаются GAP-15. |
| Приёмка и evidence | Production diff: `PackedInstanceHelperBinder.cs` разрешает scalar-return helper; `RoslynPackedStateProjection.cs` связывает exact helper и требует точный scalar local destination; `PackedStateExecutableGraph.cs` сопоставляет результат SSA и записи состояния в одном месте вызова. Release/no-restore сборка проекта Roslyn прошла (SDK 11.0.101, net11.0; 0 ошибок, 1024 предупреждения). В `docs/TEST_TODO.md` acceptance scenarios имеют статус `NotRun`; тесты не запускались. Не подтверждены выполнение выбранного call subset, результат `STA 2010h`, полный BIR для `Step`, HWIR/RTL, equivalence и qualification. |
| Статус и блокер | Частичный Core slice реализован; BuildConfirmed только в границе сборки Roslyn. Runtime/equivalence/qualification NotRun. Следующая зависимая работа — представление и безопасное lowering RAM read/write плюс finite dispatch и receiver/storage graph для `ProcessOp → Ops.STA → Registers.ReadImmediate`. |

## Граница реализации FG-01/02

Штатный путь `BoundedRoslynHardwareFrontend.ExtractPackedClockedTransition` → `AnalyzePackedState` → `RoslynPackedStateProjection` → `PackedStateSsaBuilder` → `PackedStateExecutableGraph` начинается со статического метода по `PackedStateSelectionV1.MethodDocumentationId`. Корень состояния — один параметр структуры с модификатором `ref` либо объект профиля `NonNullSelectedPaths`. Для точного instance-вызова сохраняется привязка пути к полю вызывающего метода. Статический помощник также может вернуть скаляр при передаче структуры по ссылке или одного доказанно общего объекта через несколько параметров. Два разных объекта `Cpu` и `Memory` такой проверке общего пути не удовлетворяют.

Формы `var v = receiver.F(x)` и `v = receiver.F(x)` требуют прямого присваивания в CFG. Возвращённое значение сохраняет свой SSA-идентификатор после следующей записи в поле. При неподдерживаемом назначении результата проекция передаёт текст отказа через `HWI0304`. Проверка формы CFG и семантики обеих записей остаётся в [очереди](../../TEST_TODO.md#cw-functional-gap-acceptance).

Для полной приёмки FG-01 остаются два экземпляра CPU с независимыми PC и регистрами, вложенные пути, ограниченные размещения, ширины и отказ при неизвестном alias. Для FG-02 остаются вложенные вызовы, запись через доказанные ref/out, порядок эффектов на ветвях, memory phi, ранний выход и отказ, сравнение интерпретатора с BIR. Сохраняются требования к signedness, overflow и маске сдвига. Рекурсия и произвольная динамическая диспетчеризация исключены.

## Переходы и RepairPlan

FG-01 производит typed identity/alias facts; FG-02 читает их и производит межпроцедурный BIR. Оба контракта принадлежат Core. Ввести один versioned schema после согласования bounds, diagnostics, refusal и pins; consumer reader должен быть готов до активации writer. Studio Integration/UIv2 потребляет capability и diagnostics, не выводя автоматическое lowering из наличия структурных HWIR primitives. HWBridge передаёт фактические захваченные inputs/context в существующем capture contract и не выводит semantic capability.

Связанные RepairPlan направления: SEM1/SEM2 (BIR, replay, независимый oracle и stage gates), A1–A3 (lineage/receipt), H1–H3 (capture inputs). Совпадающие буквенно-цифровые обозначения остаются в разных ID namespaces. QualificationTrustPlan применяется после функциональной проверки. ADR-0031 Standard/ExtendedLocal — самостоятельный маршрут. StrictIndependent требует применимые G1–G5, независимые expected pins, корреляцию исходной попытки, подписанные receipts и verdict с заданным scope. `CandidateOnly`, `BuildConfirmed` и `Integrated` сохраняют исходный scope. Protected, remote, physical и COST оцениваются отдельно в собственных scope.

**Вход:** закреплённые Roslyn inputs/CFG, конечные symbols и Core oracle. Этот этап дал только scalar-result helper slice в существующем packed-state BIR. **Выход следующего этапа:** выбранный `Cpu.Step` subset lowerable в межпроцедурный BIR или получает объяснимую диагностику. Runtime и qualification остаются NotRun.


### FG-01 · проверка CWID025 · 2026-12-28

`fg01-cwid025-isolated-20261228-01` — Pass на Core `66026e17ac1e0ed0f491feb54207eff62711ebeb` с зафиксированной параллельной правкой `PinnedProcessOp.cs`. Test owner проверил typed Roslyn operations через существующий friend assembly: допустимые `this` и Memory приняты, подмены CPU/Memory, ref-параметры, struct receiver и static caller отклонены с CWID025 и span. Публичная мутация receiver отдельно отклонена до identity analyzer. Это локальная проверка выбранных случаев; независимый CPU oracle, полная матрица shared-boundary mutations и HWIR/RTL equivalence остаются NotRun. Команда и результат приведены в очереди `fg01-cwid025-isolated-20261228-01`.

FG-01 follow-up `fg01-sta-alias-value-copy-20261228-02` is queued for getter, receiver, explicit layout and value-copy refusal through normal Step and candidate. The two-CPU/shared-Memory scenario requires a finite multi-instance entry and independent expected trace. Status NotRun. Current source review found no confirmed identity defect; isolated CWID025 pass remains limited to its recorded synthetic vectors.

Multi-instance proposal `fg01-multi-instance-contract-20261228-01` defines a static two-Cpu, one-Memory sequential root with distinct CPU/Register identities, shared backing, pinned source and independent ordered trace. The current single-snapshot Step entry and one-root packed selection do not establish this graph. Core Semantic/BIR owns the finite root and alias contract; CPU/sample owns expected state and trace. Test status Blocked for that graph; independent single-instance refusal cases remain queued.

FG-01 `fg01-multi-root-refusal-20261228-02` queues a pinned two-Cpu, shared-Memory root for observing the existing packed frontend refusal, plus isolated formal-alias facts. Source review at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef` shows one selected state and exact shared receiver bindings in the helper path; it does not establish a runnable multi-instance BIR. Actual diagnostic and runtime remain NotRun. The semantic contract and independent trace remain required for acceptance.

### FG-01 multi-root source boundary recheck · `fg01-multi-root-refusal-20261228-02`

Core HEAD `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef`; worktree contains concurrent documentation edits, preserved. Reviewed only identity and packed-state admission source. The root shape `Pair(Cpu first, Cpu second, Memory shared)` with ordered `first.Step(shared)` and `second.Step(shared)` is outside the present one-selected-root/`this` Step binding. `TryEvaluateStep` consumes one PC/A and a materialized image, and does not provide a joint two-CPU memory chain. This is a source-level predicted refusal, not an observed public diagnostic or runtime result. No identity production defect was confirmed and no code was changed. The test queue now specifies the exact root, earliest diagnostic/span, friend-only formal alias facts and evidence boundary. Acceptance still needs a Core Semantic/BIR finite graph and shared version contract plus CPU/sample-pinned independent ordered trace.

FG-01 Pair contract v1 (`fg01-multi-instance-contract-20261228-01`) proposes a pinned static root with two sequential direct Step calls, distinct CPU and Registers proofs, one shared Memory backing and ordered m0→m1→m2 effects. Formal symbols alone leave CPU alias as MayAlias; distinct CPU references alone do not prove distinct Registers. Core Semantic/BIR approval and CPU/sample oracle remain missing. This is Proposed/Blocked, not an implemented multi-root entry; actual refusal remains queued and NotRun.

Pair v1 remains Proposed/Blocked pending Core Semantic/BIR owner decision on proof inputs, ordered versions and fault/partial-effect policy. The existing public single-CPU entry does not accept a Pair root; the precise earliest refusal and output state remain unobserved and queued under `fg01-multi-root-refusal-20261228-02`. No identity-only consumer was activated.

FG-01 identity recheck at Core `5ed4a84d06cde459eebcbb71c4ab2f02ca0ae3ef`: same-type formals remain MayAlias, and per-CPU Registers identities alone do not prove disjoint backing. Pair version chain is a proposal awaiting Core Semantic/BIR approval; the public packed diagnostic remains NotRun in `fg01-multi-root-refusal-20261228-02`. Source review only.

Source review identifies an explicit `AnalyzePackedState` rejection for any referenced non-selected class formal: `An additional object input requires a proven unused formal.` For Pair this branch is conditional on earlier pinned source and layout admission; actual earliest diagnostic remains NotRun under `fg01-multi-root-refusal-20261228-02`.

At Core `5fe38c9219f98670bd257fe7de56176127dfaca8`, the exact штатный frontend entry is `PinnedPackedStateAnalysis.AnalyzePackedState(PackedStateSelectionV1)`. It validates one selected state parameter and scans class-formal references. Pair is expected to reach the conditional `An additional object input requires a proven unused formal.` branch only after earlier source/layout/pin checks pass; no observed diagnostic is claimed. Identity remains MayAlias for distinct same-type formals, with no proof of separate Registers backing.

### FG-01 single-root one-BIR reader join

For the current STA path, the reader contract requires exact selected Cpu root identity, field-backed Registers identity, ProvenDisjoint accumulator/PC storage, exact shared Memory backing for read/write, and preserved source spans plus ordered BIR memory versions. Names, SourceEffectId or inferred formals cannot substitute for these facts; MayAlias/Unknown refuses before output. This is separate from blocked Pair/m0→m1→m2 work.

### FG-01 single-root seam implementation · `fg01-sta-reader-identity-20261229-01`

At Core HEAD `3a4a072abf2baed3135304d4b9c4a7eeff52d0a5`, `CoreObjectIdentityAnalyzer.RequireStaIdentity` now calls the private `RequireSingleRootIdentityJoin` seam before the existing CWID022 checks. The seam consumes `CoreObjectIdentityAnalysis`, requires exact finite Cpu/Registers/Memory kinds, MustAlias receiver storage, ProvenDisjoint accumulator/PC storage, one Memory parameter identity, non-empty source spans and no remaining MayAlias/Unknown proof. It emits `CWID026` on failure. SSA IDs and ordered memory versions remain boundary/projector responsibilities and were intentionally not added to identity DTOs. Release Core Roslyn build with `--no-restore` passed with 0 errors and 3069 warnings. Tests, runtime and qualification remain NotRun.

The single-BIR order is now documented. `InspectStepMemoryBir` performs `StaSourceBinding.Bind`, which runs `RequireSingleRootIdentityJoin` and may return CWID026 before `StepMemoryBirProjection` is produced. `ReadSemanticStepMemory` consumes only the resulting projection and checks source spans, ordered effects, SSA IDs and mem_v0→mem_v1. Pair remains separate. Current evidence is source and build evidence. Focused refusal and success runtime vectors remain NotRun.

FG-01 recheck at Core `4fa89154dca9f78d023a32f659d4f21845808c21` confirms the same single-BIR ordering from `InspectStepMemoryBir` through `RequireSingleRootIdentityJoin` to `ReadSemanticStepMemory`. CWID026 is upstream of projection. Valid identity reaches source, effect, SSA and memory-version checks. This is source/build evidence only. Runtime and focused refusal/success vectors remain NotRun.

FG-01 review at Core `4fa89154dca9f78d023a32f659d4f21845808c21` found no missing identity invariant. CWID026 remains upstream of projection, while source and canonical-BIR gates run after a valid identity boundary. Pair remains separate and blocked. Source/build evidence only. Tests and runtime qualification remain NotRun.

FG-01 identity admission review at Core `4fa89154dca9f78d023a32f659d4f21845808c21` found no missing invariant. CWID026 is upstream of projection. Source and canonical-BIR gates run only after valid identity admission. Pair remains blocked. Source review and existing build evidence only. Tests and runtime qualification remain NotRun.

FG-01 review after the separate `CanonicalBirSha256` pin confirms no change to identity ordering. CWID026 remains before projection. Boundary and canonical artifact pins are checked after valid identity admission. Pair remains separate and blocked. Source review and existing build evidence only. Tests and runtime qualification remain NotRun.

Future one-BIR helpers must call `StaSourceBinding.Bind` before creating a projection or invoking semantic reader admission. Existing `InspectStepMemoryBir` and `PinnedSta` already follow this rule through `RequireStaIdentity` and `RequireSingleRootIdentityJoin`. Reader calls over externally constructed projections do not establish identity admission. Pair remains blocked.

Review found that `SemanticBirAdmission` consumes prebuilt boundary and projection objects and calls the semantic reader without invoking `StaSourceBinding.Bind`. Its caller must establish the identity precondition through `InspectStepMemoryBir` or an equivalent STA binding path before invoking the helper. The helper itself does not claim identity admission. Pair remains blocked. Tests and runtime qualification remain NotRun.

The smallest identity overload cannot be connected to `SemanticBirAdmission` with current inputs. The helper lacks `Compilation`, STA symbol, Registers property, accumulator/PC operations and Memory parameter operation. Existing `RequireStaIdentity` remains the production seam. The required caller contract must supply either those already-bound inputs or an identity admission result. No production change was made.

Added the identity-owned `CoreIdentityAdmission` context. `RequireStaIdentity` returns the accepted analysis and identity IDs after CWID026/CWID022 checks. Existing callers remain source-compatible while a future boundary/projection helper can carry the proof without duplicate Roslyn binding. `SemanticBirAdmission` still needs an owner-approved consumer handoff for this context. Build passed with 0 errors and 1085 warnings. Tests and runtime remain NotRun.

Two-hop review confirms the current source-aware `SemanticBirAdmission` overload now builds `IdentityBoundStepMemoryContext` through `BuildIdentityBoundStepMemoryContext`. That builder runs `StaSourceBinding.Bind` before `ProjectStepMemoryBir`, preserving CWID026/CWID022 ordering. The identity-owned `CoreIdentityAdmission` remains available for proof-carrying consumers. Pair remains blocked. Tests and runtime qualification remain NotRun.

`StaSourceBinding.Bind` now carries `CoreIdentityAdmission` into `IdentityBoundStepMemoryContext` beside the admitted boundary and projection. This lets the source-aware semantic admission path carry the identity proof without rebinding. CWID026/CWID022 remain before projection. Build passed with 0 errors and 1085 warnings. Tests and runtime remain NotRun.

Two-hop review confirms proof propagation. `RequireStaIdentity` runs CWID026/CWID022, returns `CoreIdentityAdmission`, and `StaSourceBinding.Bind` carries it into `IdentityBoundStepMemoryContext` with boundary/projection. `SemanticBirAdmission` builds this context before reader gates. The production files are [CoreObjectIdentity.cs](C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/CoreObjectIdentity.cs), [StaSourceBinding.cs](C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StaSourceBinding.cs) and [StepMemoryBirProjection.cs](C:/Users/Yuriy/Desktop/CircuitWeave-main/src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs). Pair remains blocked. Tests and runtime qualification remain NotRun.

Verified source-based proof propagation. `BuildIdentityBoundStepMemoryContext` constructs `IdentityBoundStepMemoryContext(..., staBinding.Identity)`, and `SemanticBirAdmission` uses that context before artifact reader gates. The proof is carried internally with boundary/projection. No production change was needed in this review. Pair remains blocked and tests/runtime remain NotRun.

FG-01 identity second-hop audit · `fg01-proof-carrying-identity-20261229-02` · SourceReviewed / Build evidence inherited

Editor Codex /root. Current Core revision `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs) and the source-aware entry in [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). `RequireStaIdentity` performs `RequireSingleRootIdentityJoin` before CWID022 and returns `CoreIdentityAdmission`. `StaSourceBinding.Bind` carries that value in its tuple. `BuildIdentityBoundStepMemoryContext` stores `staBinding.Identity` beside boundary and projection, and the source-aware overload consumes that context before artifact and reader gates. CWID026 therefore precedes projection and CWID022, with proof propagation through the actual builder path. No production defect or ordering gap was found. Pair remains a separate blocked scope.

No production, test or restore change was made. Existing selective Release `--no-restore` build evidence remains 0 errors and 1085 warnings at the earlier Core revision; this audit did not rerun it. Runtime qualification and acceptance remain NotRun. Next owner is Core Semantic/FG-04 for the decision whether `CoreIdentityAdmission` stays internal context or is exposed in `SemanticBirAdmissionResult`; Host still owes same-attempt artifact custody/pins and CPU/sample owes the independent oracle. Nearest result is a source-aware single-BIR fixture that observes populated `context.Identity` before canonical/source reader gates.

FG-01 identity propagation recheck · `fg01-proof-carrying-identity-20261229-03` · SourceReviewed / Build evidence inherited

Editor Codex /root. Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Rechecked [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs) and [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). The source overload calls `BuildIdentityBoundStepMemoryContext`; that builder calls `StaSourceBinding.Bind`, whose result contains `CoreIdentityAdmission`. The context stores this proof with the boundary and projection before the artifact overload is entered. `RequireStaIdentity` invokes `RequireSingleRootIdentityJoin` before CWID022 and before projection construction. No compile or ordering defect was found in the identity-owned files. No production edit was made. Pair remains blocked and separate.

The current unrelated adapter `.Length` issue remains recorded under the FU owner and was not touched. Existing selective Release `--no-restore` evidence remains 0 errors and 1085 warnings from the prior permitted build. This review ran source inspection and `git diff --check`; tests, restore and runtime qualification remain NotRun. Next owner is Core Semantic/FG-04 for the public result exposure decision, with Host pins/custody and CPU/sample oracle still required. Nearest result is a source-aware single-BIR fixture showing populated identity context before digest and reader admission.

FG-01 second-hop identity handoff · `fg01-proof-carrying-identity-20261229-04` · SourceReviewed / Build status unresolved

Editor Codex /root. Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend\Roslyn\Behavioral\StepMemoryBirProjection.cs) and [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). `RequireStaIdentity` performs CWID026 through `RequireSingleRootIdentityJoin` before CWID022. Its `CoreIdentityAdmission` is returned by `StaSourceBinding.Bind`, stored in `IdentityBoundStepMemoryContext`, and carried by the source-aware admission path before projection reader gates. Pair remains blocked.

No production edit was needed. Existing build records are contradictory because concurrent edits and a collection-count compile lock were reported at different points. This handoff therefore does not assign BuildConfirmed. Current evidence is source review plus `git diff --check`; tests, restore and runtime qualification remain NotRun. The nearest result is a clean selected Core build after the concurrent adapter lock is resolved, followed by one identity-admitted single-BIR fixture.

Owner: Core Semantic/FG-04 decides whether the proof enters `SemanticBirAdmissionResult`; Host owns same-attempt pins/custody and CPU/sample owns the oracle.

FG-01 identity second-hop handoff · `fg01-proof-carrying-identity-20261229-05` · SourceReviewed / BuildConfirmed

Editor Codex /root. Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs) and [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). `RequireStaIdentity` invokes the single-root join and emits CWID026 before CWID022. `CoreIdentityAdmission` returns through `StaSourceBinding.Bind`, is stored in `IdentityBoundStepMemoryContext`, and reaches the source-aware admission path before projection reader gates. No production defect was found and no production file changed.

The selected Core Release build used `--no-restore -m:1 -p:UseSharedCompilation=false` and completed with 0 errors and 0 warnings on this HEAD. Tests, restore and runtime qualification remain NotRun. Pair remains a separate blocked scope. The next input is an owner-approved decision from Core Semantic/FG-04 on public result exposure, plus Host same-attempt pins/custody and CPU/sample oracle. Nearest result is one accepted single-BIR fixture proving context identity before digest and reader admission.

FG-01 identity ordering review · `fg01-proof-carrying-identity-20261229-06` · SourceReviewed / BuildConfirmed

Editor Codex /root. Core HEAD `dfbeb2e783fdfe3780fd845c8cc6a7b689e9995a`. Reviewed [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs) and [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). The source path calls `BuildIdentityBoundStepMemoryContext`, which invokes `StaSourceBinding.Bind`; that binding runs `RequireStaIdentity`, including CWID026 through `RequireSingleRootIdentityJoin`, before CWID022. The returned `CoreIdentityAdmission` is carried in `IdentityBoundStepMemoryContext` before projection, canonical digest and reader gates. No production defect was found and no production file changed.

Core Release build on this revision completed with 0 errors and 0 warnings using `--no-restore -m:1 -p:UseSharedCompilation=false`. Tests, restore and runtime qualification remain NotRun. Pair remains blocked. The next owner is Core Semantic/FG-04 for the public admission result decision, with Host pins/custody and CPU/sample oracle still required. Nearest result is one accepted source-aware single-BIR fixture proving identity context before digest admission.

FG-01 identity review · `fg01-proof-carrying-identity-20261229-07` · SourceReviewed / BuildConfirmed

Editor Codex /root. Core HEAD `044f639308f7739088d0f5381fd4d5601baa1a18`. Reviewed [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend\Roslyn\Behavioral\StepMemoryBirProjection.cs) and [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). The source path invokes `BuildIdentityBoundStepMemoryContext`, which invokes `StaSourceBinding.Bind`. That binding runs `RequireStaIdentity`, including CWID026 through `RequireSingleRootIdentityJoin`, before CWID022. `CoreIdentityAdmission` is carried in `IdentityBoundStepMemoryContext` before projection, canonical digest and reader gates. No production defect was found and no production file changed.

Core Release build evidence on this revision is 0 errors and 3075 warnings with `--no-restore -m:1 -p:UseSharedCompilation=false`. Tests, restore and runtime qualification remain NotRun. Pair remains blocked. Core Semantic/FG-04 owns the public result decision; Host owns pins/custody and CPU/sample owns the oracle. Nearest result is one accepted source-aware single-BIR fixture proving identity context before digest admission.

FG-01 identity handoff · `fg01-proof-carrying-identity-20261229-08` · SourceReviewed / BuildConfirmed

Editor Codex /root. Core HEAD `17eb9964f97a3107f9c44ea5a0f1ed4a77e09397`. Reviewed [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), [StaSourceBinding.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StaSourceBinding.cs), [StepMemoryBirProjection.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\StepMemoryBirProjection.cs) and [SemanticBirAdmission.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\SemanticBirAdmission.cs). The source path invokes `BuildIdentityBoundStepMemoryContext`, which invokes `StaSourceBinding.Bind`. That binding runs `RequireStaIdentity`, including CWID026 through `RequireSingleRootIdentityJoin`, before CWID022. `CoreIdentityAdmission` is carried in `IdentityBoundStepMemoryContext` before projection and digest gates. No production change was needed.

Core Release build evidence is 0 errors and 3075 warnings with `--no-restore -m:1 -p:UseSharedCompilation=false`. Tests, restore and runtime qualification remain NotRun. Pair remains blocked. Core Semantic/FG-04 owns the public result decision. Host owns pins/custody and CPU/sample owns the oracle. Nearest result is one accepted source-aware single-BIR fixture proving identity context before digest admission.

FG-AUD-30 identity ambiguity gate · `fg-aud-30-20261229-01` · SourceReviewed / NotRun

Editor Codex /root. Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. In [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs), `RequireStaIdentity` now requires exactly one Memory object, one Registers object, one accumulator storage identity and one ProgramCounter storage identity before continuing. It also requires exactly one Cpu object whose provenance names the actual CPU parameter and whose Registers provenance matches that CPU ID. Any ambiguity returns CWID026 before CWID022 and before projection. The single-root accepted path retains the existing identity IDs and alias checks.

This review changed only CoreObjectIdentity.cs. Build, tests, restore and runtime qualification remain NotRun. Pair remains outside this scope. Next open pool: FG-AUD-30 build and bounded single-root acceptance/refusal verification, owned by FG-04.

FG-AUD-30 build evidence · `fg-aud-30-20261229-02` · BuildConfirmed / Runtime NotRun

Editor Codex /root. Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. The permitted Frontend.Roslyn Release build with `--no-restore` completed with 0 errors and 1085 warnings. This evidence covers compilation of the Core production slice containing the finite CPU, Registers and Memory ambiguity gate in [CoreObjectIdentity.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\CoreObjectIdentity.cs). Runtime acceptance, focused ambiguity refusal and valid single-root execution remain NotRun. Pair remains blocked.

Next open pool: FG-AUD-30 runtime and acceptance verification, owned by FG-04, requiring bounded single-root success and ambiguous identity refusal inputs.

FG-01 Step edge RefKind review · `fg01-step-pc-refkind-20261229-02` · SourceReviewed / NotRun

Editor Codex /root. Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. The current `RequireStepEdge` diff checks the second invocation argument is bound to parameter ordinal 1 with `RefKind.None`. It therefore admits the ordinary by-value PC argument and rejects ref/out/in bindings at the existing CWID024 gate. No production change was made in this analytical turn. `git diff --check` reports pre-existing trailing whitespace in unrelated concurrent documentation and the queue, while the owned source diff has no whitespace error. Tests, build, restore and runtime remain NotRun.

Next open pool: FG-01 call-edge acceptance over by-value PC and ref-kind refusal, owned by the frontend acceptance coordinator.

FG-01 identity bridge review at Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. `RequireProcessEdge` proves that ProcessOp passes its exact by-value Memory parameter to STA. `StaSourceBinding` proves the STA read and write resolve to the same `Memory._bytes` backing field. The composed `BehavioralFunctionBoundary` still does not expose a proof linking that field symbol to its memory region identity. The next code pool is Core identity and ProcessOp composition, owned jointly by CoreObjectIdentity/FG-01 and PinnedProcessOp, to carry the proven storage identity into the region or refuse before alias merge.

FG-01 identity join review at Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. `StaSourceBinding.Bind` returns `CoreIdentityAdmission`, but `BuildSta` in `PinnedSta.cs` consumes only the binding’s Immediate, Store, Update, Return and Digest fields. It calls `ImmediateReadProjection.Build`, then creates write operations and memory version identities from the returned region without consulting `Identity.MemoryId`. The missing join is therefore in `PinnedSta.cs`, owned by the PinnedSta/STA projection owner. That owner must map the symbol-proven MemoryId and exact readonly `_bytes` field proof into the region and its operations/version identities, or refuse before composition. Source review only. Runtime, tests, build and restore remain NotRun. WinUI excluded.

FG-01/02 identity join clarification at Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da`. `ImmediateReadProjection` verifies that each `ReadAddress` array reference is an instance readonly Memory field, but does not compare the two `IFieldSymbol` values with each other or with the setter backing field using `SymbolEqualityComparer.Default`. The next code change must first prove those symbols equal, then carry the symbol-derived `CoreIdentityAdmission.MemoryId` into the memory region, all read/store operations and version identities. Source-only review. Tests, build, restore and runtime remain NotRun. WinUI excluded.

FG-01/02 memory identity join source review at Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da`. `StaSourceBinding.Bind` returns the exact setter `IFieldSymbol`. `ImmediateReadProjection.Build` compares both ReadAddress field symbols to each other and to that setter symbol with `SymbolEqualityComparer.Default` before creating the region. On the pinned STA path, region and backing IDs derive from `CoreIdentityAdmission.MemoryId` plus the verified field documentation ID. Reads, store and version identities use that region ID. This is source-level proof only. No tests, build, restore or runtime check was performed. Arbitrary multi-instance execution, alias behavior and by-value copy distinctness still need acceptance.

FG-02 ProcessOp provenance envelope review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · SourceReviewed / NotRun. `TryProducePreparedProcessOpReaderResult` copies four ordered `(OperationId, Order, Path, Start, Length, SourceSha256, Role)` records from the exact interpreted boundary operations (fetch, read-low, read-high, write-accumulator); it checks shape, order, duplicate spans, path form, digest syntax and positive non-overflowing span lengths. The public direct producer leaves `SourceEffects` default, so it cannot establish source provenance. The producer does not know pinned source byte lengths and does not itself prove `Start + Length` is within those bytes. Current `ReadSemanticStepMemory(ProcessOpReaderSuccess, ...)` does consume the four records and compares them with the boundary projection; `SemanticBirAdmission` calls this overload after the prepared producer. This is structural matching, not yet proof that each path pin is a tree in the same compilation or that each origin resolves through that tree's SemanticModel to the correct receiver/backing field. No build, test, restore or runtime check in this review.

Next open pool: FG-04 compilation-bound source/symbol proof, owner Core Semantic/FG-04. Required input: exact same-attempt `Compilation`, immutable path/bytes/SHA snapshot, and the prepared success with four SourceEffects; bind every source tree and span through SemanticModel, prove the receiver/backing field and MemoryId, then pass that closed proof through `SemanticBirAdmission`. Nearest result: positive one-BIR semantic admission or bounded refusal for missing/mismatched tree, span, role or symbol. FG-01/ProcessOp consumer compatibility review follows that exact reader signature.


FG-01/02 STA evidence handoff · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / NotRun. `BuildStaWithEvidence(Compilation, IMethodSymbol, IReadOnlyDictionary<string,string>, ImmutableArray<ulong>, CancellationToken)` calls `StaSourceBinding.Bind` once and `ImmediateReadProjection.BuildWithEvidence` once, composes the final STA boundary from that returned boundary, and returns it with same-pass `ImmediateReadSemanticEvidence`. Existing `BuildSta` delegates to this method. The evidence is available for FG-04 but no positive semantic admission is established. Tests, build and runtime remain NotRun.

Next open pool: FG-04 must consume this tuple, raw pinned source bytes and the four ProcessOp `SourceEffects` through the same compilation's SemanticModel, then pass the closed proof through `SemanticBirAdmission`.

FG-01 virtual-dispatch identity guard review · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Runtime NotRun. The exact `CoreObjectIdentity.cs` diff broadens the walker check from abstract-only virtual calls to `operation.IsVirtual`, abstract targets and interface-containing targets, and emits CWID031 before walking invocation children. `RequireStaIdentity` consumes the walker's refusals, so an invocation with unresolved virtual dispatch is rejected on this static identity path. This is a fail-closed source-level guard; it does not establish concrete receiver instance identity or multi-instance admission. No production change was made in this review. Tests, build, restore and runtime were not run here. The multi-instance pool remains open pending a callable multi-instance root and a BIR effect identity contract.

Next open pool: FG-01 multi-instance identity admission, owner CoreObjectIdentity/FG-01 with Core Semantic for the BIR effect identity contract. Missing inputs: a reachable production root that binds multiple object instances and an agreed mapping from each BIR effect to its instance identity. Nearest verifiable result: source-bound two-instance fixture showing distinct CPU/Registers identities, shared or distinct Memory as declared, and ordered effects retaining the correct identity, or a bounded CWID refusal.

FG-03 Step source binder review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / CandidateOnly / NotRun

`StepSourceBinding.Bind` accepts the exact `Cpu.Step(Memory)` syntax, its unchanged `ProcessOp(memory, Registers.ProgramCounter)` return path, and the opcode `0x32` dispatch to the selected `Ops.STA(Memory,Cpu)` symbol. Its new `StepSourceCandidateEvidence` records symbol documentation IDs, Step call path and span. No production call site consumes this return value; existing callers invoke `Bind` as a validation-only method. It carries no raw source bytes or verified pin, coherent CPU snapshot, BIR, admission result or retirement. Separately, `PinnedStep.TryEvaluateStep` refuses interrupt delivery, halted state, nonzero interrupt-enable delay and non-65536-byte images, then evaluates the caller-supplied snapshot and applies retirement postconditions. This does not upgrade the binder evidence to semantic admission or prove coherent live runtime state. No build, test, restore or qualification was run.

Next Turn 1: FG-04/Core Semantic and Step owner should connect the source candidate to the same pinned compilation/source snapshot and one admitted canonical artifact, preserving refusal on identity or byte mismatch and avoiding shared DTO changes until the reader contract consumes it.

FG-03 source candidate consumption review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / CandidateOnly / NotRun

`PinnedStep.TryEvaluateStep` now consumes `StepSourceCandidateEvidence` from `StepSourceBinding.Bind` using `context.CallEvidence.Compilation`, `ProcessOp` and `STA`; it does not recapture source inputs. It requires one matching source pin and syntax tree, checks raw SHA-256, strict UTF-8 after optional leading BOM removal, decoded text equality and UTF-16 call-span bounds before interpreting or publishing retirement. Existing refusal gates remain for pending interrupt, halted state, nonzero delay and wrong image length. Retirement still checks opcode `0x32`, three image-matching reads, wrapped PC+3, 13 T-states, and one accumulator write to the little-endian operand address. This is source-level consumption only: no canonical BIR admission result or coherent live runtime snapshot is established. Build, tests, restore and qualification remain NotRun.

Next Turn 1: FG-04/Core Semantic and Step owner should join this same-context source evidence to one admitted canonical BIR artifact and make refusal precede retirement publication, without widening the shared DTO before its reader consumes the join.

FG-02 ProcessOp typed-refusal review · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / CandidateOnly / NotRun

`ProcessOpSourceBinding.TryBindEvidence` classifies the exact `0x32` branch in this order: invalid/missing declaration or tree as `InvalidInput`; non-expression method body as `UnsupportedBody`; absent switch as `MissingSwitch`; zero or multiple `0x32` branches as `MissingOpcode32Branch` or `AmbiguousOpcode32Branch`; non-invocation as `UnsupportedArgumentsOrReceiver`; then target comparison as `WrongTarget`, before argument/receiver validation. A matching STA target with guarded call, wrong receiver, argument mapping, ref-kind, parameter count or shape returns `UnsupportedArgumentsOrReceiver`. Missing path pin and malformed SHA return `MissingSourcePin` and `InvalidSourcePin`. Full `ProcessOpCallEdgeEvidence.Create` failures map to `SemanticValidationFailed`; cancellation propagates because `OperationCanceledException` is not caught. The compatibility `BindEvidence` wrapper remains and converts every typed refusal to bounded `InvalidDataException`. `PinnedProcessOp` still calls that wrapper; `StepMemoryBirProjection` has a separate `TryBindEvidence` caller.

This is source review only. The evidence still reports `RawSourceVerified == false`; digest syntax and tree/path checks do not prove captured raw bytes, and typed refusal is not yet demonstrated as preserved through one same-snapshot semantic admission. No BIR admission, build, tests, restore or runtime result is claimed. Some pre-bind failures (including absent declaration or a tree outside the compilation) remain grouped as `InvalidInput`; a failed full `Create` is intentionally grouped as `SemanticValidationFailed` rather than a more specific semantic predicate.

Next open pool: FG-04 admission owner should pass the typed refusal and producer evidence through the same immutable source snapshot, keeping success/refusal exclusive; the compiler-derived artifact exporter/caller connection remains to be established. Nearest result: source-bound `0x32` call accepted or one deterministic typed refusal reaches the admission boundary, with raw-byte proof and runtime still NotRun.

FG-02 producer refusal contract · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · source SHA-256 `7f058d6534427ca768025b1861e3a8a9b6ef2b0eb98db81bdb862994dd9453ba` · SourceReviewed / NotRun

`ProcessOpReaderRefusal` retains its existing `Diagnostic` constructor and adds `Code`, defaulting to `Unspecified`. Explicit producer refusals assign stable codes for missing canonical BIR, digest mismatch, incomplete envelope, image mismatch, invalid effects/source origin, and evaluation refusal. Interpreter failures use the generic `EvaluationRefused` code without parsing exception text; cancellation propagates. This additive contract has no version change. Build, tests and runtime remain NotRun; this is source-level review only.

FG-02/03 NOP source-binding review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · `ProcessOpSourceBinding.cs` SHA-256 `6c2e1dfb03ffd15537bba50b22ae54d53917a627d33b146075e01c42f437530e` · SourceReviewed / BuildNotRun / Runtime NotRun. `BindNopCandidate` uses the common ProcessOp switch validator, requires exactly one unguarded `0x00` arm, the exact in-compilation `Ops.NOP(Memory,Cpu)` documentation symbol, by-value Memory and containing-type receiver mapping, unique normalized source trees and 64-hex pins. The target body is limited to two syntax statements, an expression statement followed by a return statement. The STA `0x32` branch remains separately guarded by the exact `Ops.STA(Memory,Cpu)` edge and unchanged ProcessOp fetch validation. This proves symbol/shape/pin constraints only. Raw source bytes, semantic body meaning, BIR lowering, execution, retirement and runtime behavior remain unproven. NOP refusal is bounded by `InvalidDataException` in this candidate path, while the typed refusal enum applies to the STA evidence path.

FG-02 ProcessOp refusal preservation review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · source SHA-256 `06AED3DC1EF6EE78283F11792F601406CB4FF5415EA55853399E7064A0278BC6` · SourceReviewed / BuildNotRun / Runtime NotRun. The ProcessOp call-edge catch now preserves `SemanticValidationFailed` when `ProcessOpCallEdgeEvidence.Create` rejects after earlier shape and pin checks. STA `0x32` target, receiver, Memory mapping, fetch and source-pin guards remain unchanged. The change improves refusal specificity only. It does not prove raw bytes, BIR lowering, execution or retirement.

FG-02 source snapshot seam review · Core HEAD `a1f17d62c2f26227b9a79a20341f02dbf953eef2` · `ProcessOpSourceBinding.cs` SHA-256 `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418` · SourceReviewed / BuildNotRun / Runtime NotRun. `ProcessOpCallEdgeEvidence.Create` now rejects duplicate normalized syntax-tree paths before accepting the source pin, matching `TryBindEvidence`. Exact `Cpu.ProcessOp` to `Ops.STA` target, receiver and Memory mapping, source pin checks and `SemanticValidationFailed` propagation remain intact. Raw source bytes, BIR, execution and retirement remain open.

FG-02 same-Compilation reader review · Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070` · `ProcessOpSourceBinding.cs` SHA-256 `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418` · SourceReviewed / BuildNotRun / Runtime NotRun. `StepMemoryBirProjection` rejects call evidence when its Compilation differs from immediate evidence, then checks the selected invocation tree, source digest, text and span. No production change was required in this review. The semantic admission call and runtime result remain unverified.
FG-01 identity FieldPath review · Core HEAD `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2` · editor Turn 2 · SourceReviewed. `CoreObjectIdentityAnalyzer.StoragePath` now forms a field path from the fully qualified containing type and metadata field name. Storage recording and the accumulator/PC join use the same path; the storage identity ID also retains its owning object ID. Scoped production search found the join in `RequireStaIdentity` as the consumer and no separate FieldPath export or consumer contract. Same-named fields declared by different types therefore no longer collide by field name alone. Alias/refusal rules are unchanged. CoreObjectIdentity.cs SHA-256 `207D63BF0A34281073214F59A81685910CF841EFB00072F03675772EA13E9D42`. Source review only; compile, focused identity vectors and runtime are NotRun.

FG-02 C3 shared scalar lowering · SourceReviewed / BuildNotRun

Editor Codex /root/requirements. Source review at Core HEAD 30a0e658f172c23c8c2017a2dd99a4161f1970b5, with the combined C3 work committed in Core HEAD 9e18755ebe27a765fc617e70087c390db0d43884. The shared scalar lowerer supports scalar defaults, constant/relational patterns combined with not, and and or, standalone unchecked ++/-- on initialized by-value integral locals, and supported compound shifts on locals and packed-state assignment paths. Lowering uses existing Constant, comparison, bitwise, logical-not, Add/Subtract, Convert and Shift opcodes. Pattern selectors are lowered once; pattern operands must be same-type constants. Updates reject checked, lifted, overloaded, const or by-reference operations and unsupported type/conversion shapes.

The behavioral path is reachable for pattern and local-update forms because RequiresDirectLowering does not divert them from behavioral admission. RoslynScalarEffectPreflight.AnalyzeCore recognizes those forms only when requireBehavioralCfg is set and checks the same lowerer predicates for patterns and shifts. The default-literal conversion check recognizes Roslyn's typeless IDefaultValueOperation beneath a built-in unchecked conversion to a supported scalar. The packed-state path delegates compound-shift semantics to the same helper after state target resolution. No public API or wire contract changed.

This is a source review only. No tests, build, restore, runtime, RTL or qualification checks were performed in this review. CircuitWeave.Studio.WinUI was excluded. C4 traced packed state through a separate public entry point, documented below. The scalar field restriction remains in place.
## C4

Редактор Codex Core · 9e18755 · FG-02 · SourceReviewed. В `RoslynIndependentBindingSourceVerifier.Capture` исходный preflight остаётся достаточным для прежнего профиля проверки исходников. При отказе только корневой метод может пройти расширенную проверку. Для него из той же Compilation берётся полное тело, включая неявный return в expression body. Нужны одновременно Admitted от AnalyzeOwnedBody и непустой BehavioralFunctionBoundary. При переходе на direct такого результата нет. Для helpers сохранён прежний фильтр. Сверки PE/PDB, путей и замыкания по-прежнему обязательны. Эта проверка не заменяет последующий admission и не экспортирует новый BIR.

Публичный `BoundedRoslynHardwareFrontend.AnalyzePackedState` входит в RoslynPackedStateProjection.Analyze, затем PackedStateSsaBuilder.Build → PackedStateExecutableGraph.Build → LowerAssignedValue. Правило RequiresDirectLowering для поля в scalar admission этот путь не выбирает. Для локальной переменной в packed CFG проверяются владелец метода, наличие SSA-версии и отсутствие ref/const. Обновление локальной версии не создаёт запись поля. Для составного обновления поля сначала читается старое значение, затем RHS, затем выполняется запись.

Для узких операндов общий LowerNarrowCompoundAssignment обрабатывает числовые преобразования Roslyn с правой частью, уже приведённой к int. Перед операцией значение расширяется по знаку, после неё усекается. У `>>>=` знаковый узкий тип сначала расширяется до int. Затем BIR меняет интерпретацию битов на беззнаковую для ShiftRight и восстанавливает тип хранилища. Обычное выражение `>>>` остаётся в прежнем direct-профиле. См. [правила составного присваивания C#](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/language-specification/expressions#12245-compound-assignment).

## C5

Редактор Codex Core · 9e18755 · FG-02 · SourceReviewed. В AnalyzeOwnedBody расширенная проверка вспомогательного метода доступна только при включённом behavioral lowering и уже найденном единственном выражении из той же Compilation. Для такого метода сохраняются диагностики обычного preflight. Если последующая зависимость переключает граф на direct, эти отказы возвращаются вместе с повторной проверкой корня. Если direct выбран раньше, расширение не активируется. Бюджет обхода 16 методов, глубина подстановки 8 и привязка явных аргументов по символам не менялись.

В Capture при отказе узкого профиля у helper дополнительно проверяется полное тело с одним типизированным return. После обхода всех вызовов для расширенного графа обязателен Admitted с непустым BehavioralFunctionBoundary корня. Отдельная успешная проверка helper не выдаёт admission. Подстановка использует LowerOwnedCall с отдельными таблицами параметров и локальных значений. [Матрица C5](matrix.md#c5).

## C6

Редактор Codex Core · 9e18755 · FG-02 · SourceReviewed. OwnedScalarExpressions.SubstitutionBody выделяет единичное выражение или ограниченный линейный блок. Для блока предельные 16 локальных объявлений выбраны как локальный бюджет расширения. Проверяются точный символ метода, тип каждого инициализатора после преобразования Roslyn и тип результата. RoslynHardwareBodyInspector сохраняет блок целиком для подстановки. LowerOwnedCall создаёт отдельную таблицу на каждое раскрытие вызова, вычисляет инициализатор до добавления символа и возвращает значение последнего return. Символы родителя не переносятся. Проверка Capture использует тот же отбор при расширенном допуске. Область — scalar behavioral. Отдельный сборщик packed helpers не расширялся. Неподдерживаемый блок остаётся на прежней проверке direct либо получает отказ. См. [матрицу](matrix.md#c6).

## C7

Редактор Codex Core · 9e18755 · FG-02/03 · SourceReviewed. В SubstitutionBody набор defined пополняется символами объявленных локальных переменных. UpdateTarget разрешает отдельное присваивание точного типа и встроенные unchecked обновления. LowerHelperUpdate вычисляет RHS до замены значения в таблице текущего вызова. Для составных операций повторно используются проверки и преобразования узких целых и сдвигов. Предел C6 в 16 позиций теперь общий для объявлений и обновлений. Вложенное присваивание не получает отдельного разрешения.

OwnedScalarExpressions.Collect для RoslynPackedStateProjection и RoslynBoundedRamMaterializer проверяет новый блок через AnalyzeCore и ставит весь блок в очередь обхода. Сохраняются исходные pins, лимиты обхода и ограничения владельца метода. Это проверка подключения в исходниках. Допуск конкретного RAM или packed графа и его исполнение не подтверждены. См. [матрицу](matrix.md#c7).

## C8

Редактор Codex Core · 9e18755 · FG-02/03 · SourceReviewed. В C8 бюджет C7 уточнён до 16 отдельных переменных и обновлений перед return. SubstitutionBody проверяет группу с одним объявлением и непустым списком переменных. Для каждой требуются инициализатор точного типа, принадлежность методу, уникальный символ и отсутствие ref/const. LowerOwnedCall вычисляет каждый initializer до размещения значения в таблице текущего вызова. Последующее объявление видит предыдущие значения. При отсутствии значения в таблице чтение не получает фиктивного нуля.

Линейный RoslynBehavioralScalarBuilder уже обходил группы. Теперь проверяет символ владельца, тип и ref и использует общий LowerLocalUpdate вместо отдельных ветвей для присваивания, сдвигов и инкрементов. Для этого builder сохраняется собственный бюджет инструкций. Предел 16 относится к подстановке helper. Внешние DTO, CFG и правила direct не менялись. [Матрица C8](matrix.md#c8).

## C9

Редактор Codex Core · 9e18755 · FG-02/03 · SourceReviewed. В линейном builder и при подстановке статического метода DeclareLocal отделяет множество объявленных символов от таблицы значений. Объявление без инициализации разрешено и в группе. Объявленный символ ещё не имеет SSA-версии. LowerLocalUpdate для простого присваивания сначала понижает правую часть. Чтение отсутствующего значения, ++/-- и составное присваивание до определения приводят к BehavioralExpressionRefusalException. Обычная диагностика компилятора может возникнуть раньше. Ограничения ref и const для подстановки сохранены. Самостоятельный CFG использует свою входную таблицу. См. [матрицу](matrix.md#c9).

## C10

Редактор Codex Core · 9e18755 · FG-02/03 · SourceReviewed. В подставляемом статическом методе и линейном builder TryLocalChoice собирает уникальные ILocalSymbol в порядке первого обновления, сначала в true, затем в false. Каждая цель должна быть объявлена до if. Разрешены только отдельные обновления по правилам UpdateTarget и LowerLocalUpdate. Ветви используют собственные таблицы значений и общие входные параметры метода. Отсутствие значения у цели на одном пути даёт явный отказ. См. [Ф02](02-control-memory.md#c10).

## C11

Редактор Codex Core · 9e18755 · FG-02/03 · SourceReviewed. PlanChoice переносит символы целей вложенного выбора в список целей родителя без повторов в порядке первого появления. LowerLocalChoice применяет дочерний выбор к текущим значениям конкретной ветви. Например, после `if (p) { if (q) x++; y = x; }` присваивание y получает уже объединённое значение x. При p=false сохраняются исходные версии обеих переменных. Для каждого слияния нужны значения на обоих путях. Объявления внутри ветвей пока не допускаются. [Матрица C11](matrix.md#c11).

## C12

Редактор Codex Core · 9e18755 · FG-02 · SourceReviewed. Объявления в ветвях линейного builder и статического helper проверяет DeclareGroup. Владелец передаётся от точного IMethodSymbol до каждого вложенного выбора. Внутри ветви разрешена группа с последовательной инициализацией, включая чтение ранее определённой переменной группы. Возможна первая запись после объявления. Чтение до неё отклоняется. Одноимённые локальные переменные соседних ветвей различаются по ILocalSymbol. Инициализаторы в ветвях проходят тот же фильтр безопасности, что и RHS обновления. Вызовы, обращения к полям, свойствам и массивам, запись, деление и остаток этим путём не допускаются. [Матрица C12](matrix.md#c12).

## C13

Редактор Codex Core · 9e18755 · FG-02 · SourceReviewed. SubstitutionBody проверяет тип простого return или всех листьев завершающего выбора. В RoslynAdmission, RoslynIndependentBindingSourceVerifier и Collect больше нет приведения последнего оператора блока к единственному IReturnOperation. Для подстановки сохраняются полное тело, проверка принадлежности Compilation и ограничения вызова. LowerOwnedCall повторно проверяет форму блока и совместимость типа результата с местом вызова. Обычная проверка исходников без расширенного допуска не гарантирует проекцию BIR. [Матрица C13](matrix.md#c13).

## C14

Редактор Codex Core · d760d1f · FG-02/03 · SourceReviewed. SubstitutionBody при первом раннем return проверяет все оставшиеся операторы до конца метода. Нижняя граница допуска — один if без else с единственным return и завершающее значение. Для helper ранее объявленные и обновлённые локальные переменные остаются доступны. LowerOwnedCall и самостоятельный RoslynBehavioralScalarBuilder используют общий LowerReturnChoice с индексом начала последовательности. При неподдерживаемой форме сохраняется отказ данного пути или отдельная проверка direct. [Матрица C14](matrix.md#c14).

## C15

Редактор Codex Core · d760d1f · FG-02 · SourceReviewed. Для продолжения после раннего возврата ForkAndApply копирует текущие объявления и SSA-значения, включая случай без предшествующих локальных переменных. Список объявлений для планирования отделён от фактических значений. Новая группа связывается в порядке исходника. Чтение до первого определения остаётся отказом. Параметры используются по исходным символам. Для обычных ветвей и продолжения применяется один механизм копирования. [Матрица C15](matrix.md#c15).

## C16

Редактор Codex Core · d760d1f · FG-02 · SourceReviewed. При разборе возвращающего блока PlanReturn создаёт копию множества объявленных символов. PlanSteps проверяет группы объявлений, отдельные обновления и вложенные условные обновления. Перед вычислением результата LowerReturnChoice применяет ReturnTree.Prefix через ForkAndApply к отдельным таблицам значений и объявлений. Временный символ не виден соседней ветви. Запись во внешнюю локальную переменную меняет только возвращаемое значение данного пути. Новые права на запись в поле или память не выдаются. [Матрица C16](matrix.md#c16).

## C17

Редактор Codex Core · a028191 · FG-02/03 · SourceReviewed. Внутри возвращающего блока PlanSteps останавливается перед первым ранним выходом и передаёт остаток блока PlanSuffix с локальной копией объявлений. Prefix применяется до вложенной проверки, OnFalse действует только на пути продолжения. Например, в `if (p) { int t = x; if (q) return t; t++; return t; } return x;` при p=false возвращается исходный x. При p=true значение t зависит от q. Существующий ForkAndApply не переносит символ t за границу блока. [Матрица C17](matrix.md#c17).

## C18

Редактор Codex Core · a028191 · FG-02 · SourceReviewed. В `int x; if (p) return a; else { int t = b; x = t; } return x;` значение x требуется только для пути p=false. Планирование продолжающейся ветви ведётся на копии объявлений. ForkAndApply при закрытии области удаляет символы этой ветви из таблиц объявлений и значений. Версия x сохраняется по символу внешнего объявления, даже если на входе значения ещё не было. При отсутствии определения чтение отклоняется. Для вложенных обновлений действуют правила C12. [Матрица C18](matrix.md#c18).

## C19

Редактор Codex Core · a028191 · FG-02/03 · SourceReviewed. В обеих ветвях PartialJoin локальные шаги до внутреннего if видны условию и возвращаемому выражению. Последующие шаги используют отдельную таблицу значений. Слияние переносит только символы, объявленные до внешнего выбора и определённые на обоих продолжающихся путях. Совпадающие SSA-версии используются напрямую. Для разных версий создаётся типизированный Select по внешнему условию. Локальные имена ветвей не экспортируются. При отсутствии определения на одном пути первое чтение отклоняется. [Матрица C19](matrix.md#c19).

## C20

Редактор Codex Core · c913997 · FG-02/03 · SourceReviewed. Каждый PartialExit хранит операции до очередного условия, само условие и план результата. При понижении шаги применяются к версии предыдущего пути продолжения. Результат выхода фиксируется до обработки последующих записей. Операции после последней проверки хранятся отдельно в Tail. Для внешнего слияния используются только конечные значения продолжающихся путей. [Матрица C20](matrix.md#c20).

## C21

Редактор Codex Core · c913997 · FG-02 · SourceReviewed. PlanContinuingArm проверяет локальные шаги на копии объявлений для внешнего и внутреннего if/else. В PartialExit сохраняются отдельно шаги перед проверкой и действия стороны, которая продолжает выполнение. После фиксации результата выхода ForkAndApply применяет эти действия к отдельной таблице и закрывает область временных символов. Следующее условие видит обновлённую версию внешней переменной, включая первую запись. [Матрица C21](matrix.md#c21).

## C22

Редактор Codex Core · c913997 · FG-02 · SourceReviewed. Если одна сторона внешнего if полностью возвращает результат, Visit использует только таблицу другой стороны для продолжения. Значения отбираются по входному множеству объявленных ILocalSymbol. В `int x; if (p) return a; else { int t = b; if (q) return t; x = t + 1; } return x;` продолжение получает первую версию x. Локальный t остаётся в блоке. На пути p=true значение x не требуется. [Матрица C22](matrix.md#c22).

## C23

Редактор Codex Core · 1933fc38 · SourceReviewed. FG-02. В примере ниже t доступна при проверке r и после неё внутри блока. Project переносит первое присваивание x из внутреннего блока в родительский по ILocalSymbol. При выходе из else переменная t исчезает.

```csharp
int x;
if (p) return 30;
else if (q) return 20;
else {
    int t = a + 1;
    if (r) return t;
    else { x = t + 2; }
    x++;
}
return x;
```

[Матрица C23](matrix.md#c23).

## C24

Редактор Codex Core · 1933fc38 + C23 · SourceReviewed. FG-02. Обе стороны q впервые присваивают x на продолжающихся путях. Merge сопоставляет внешние ILocalSymbol и формирует типизированный Select для разных значений. Объявления t в соседних областях остаются разными. После слияния x++ использует выбранную версию.

```csharp
int x;
if (p) return 50;
else {
    if (q) { int t = 10; if (r) return 30; x = t; }
    else   { int t = 20; if (s) return 40; x = t; }
    x++;
}
return x;
```

[Матрица C24](matrix.md#c24).

## C25

Редактор Codex Core · 142de2ed · SourceReviewed. FG-02. В RequiresDirectLowering исключение для SupportsScalarSwitch действует только при подстановке исходного дерева helper той же Compilation. Анализ корня с собственным switch сохраняет direct. Селектор берёт версию локальной переменной из текущего вызова. Внутренние привязки образцов запрещены. Пример входа для [C25](matrix.md#c25) с результатом switch другого типа, чем у метода.

```csharp
static int Classify(int a, bool enabled)
{
    int x = a + 1;
    bool hit = x switch {
        >= 0 and < 10 when enabled => true,
        5 => false,
        < 0 or 10 => true,
        _ => false
    };
    return hit ? 1 : 0;
}
```

## C26

Редактор Codex Core · 142de2ed + C25 · SourceReviewed. FG-02. Корневым входом служит [Classify из C25](#c25). HasLocalSwitch распознаёт switch внутри инициализатора или простого присваивания локальной переменной. Проверка полного тела и замыкания предшествует построению. RoslynIndependentBindingSourceVerifier требует behavioral boundary для такого корня даже при успешном старом preflight. RoslynBehavioralScalarBuilder получает таблицу подстановок по IMethodSymbol и общий счётчик раскрытий. Origin использует путь дерева операции вместе с её span, включая helper из другого файла той же Compilation.

ScalarExportSymbol вычисляет documentation ID с резервным CSharpErrorMessageFormat для декодирования, экспорта и повторной проекции. Раньше повторная проекция кодировала FullyQualifiedFormat самого builder. Изменение касается общего scalar checkpoint. Значение для сравнения выводится из выбранного метода независимо от полученных байтов. [Матрица C26](matrix.md#c26).

## C27

Редактор Codex Core · 8e4c673 · SourceReviewed. FG-02. В admission и независимом verifier RequiresSourceSwitch получает полный блок метода. Для тела после => verifier использует ExpressionBody с неявным return и преобразованием к типу результата. Если единственный switch совпадает с возвращаемой операцией и проходит TryGetBoundedIntegralConstantSwitch, сохраняется прежняя маршрутизация direct. Вложенный switch, внешнее вычисление, локальные операторы и новые образцы требуют проекции исходного дерева при выполнении остальных условий C25–26.

```csharp
static int Score(int x, int y) =>
    2 + (x switch { < 0 => -1, 0 => y switch { 1 => 4, _ => 5 }, _ => 6 });

static bool Accept(bool enabled, int x) =>
    enabled && (x switch { < 0 => false, 5 => false, _ => true });
```

[Матрица C27](matrix.md#c27).

## C28

Редактор Codex Core · 8fa4030 · SourceReviewed. FG-02. В примере метки 0 и 1 выбирают одну секцию. Присваивание y читает обновлённый x. Секция 2 читает исходный x. При отсутствии совпадения сохраняются оба входных значения. Переменная t не переносится в продолжение.

```csharp
static int Mix(int key, int a)
{
    int x = a, y = 2;
    switch (key) {
        case 0:
        case 1: { int t = y; x += t; y = x; break; }
        case 2: { y = x; x++; } break;
    }
    return x * 10 + y;
}
```

PlanSwitch копирует множество объявленных ILocalSymbol для каждой секции. LowerLocalSwitch переносит только ранее объявленные символы, для которых есть версия на каждом пути. При первом присваивании без входного значения требуется покрытие всех продолжающихся путей, включая default. [Матрица C28](matrix.md#c28).

## C29

Редактор Codex Core · e020bf8 · SourceReviewed. FG-02. В примере запись x в секции 0 видна её return, но не участвует в слиянии. Только секции 1 и 2 доходят до x + 1. При возвращающем default для слияния нужны именно эти два первых присваивания.

```csharp
static int Route(int key, int a)
{
    int x;
    switch (key) {
        case 0: { x = a + 10; return x; }
        case 1: x = a; break;
        case 2: x = a + 2; break;
        default: return -1;
    }
    return x + 1;
}
```

При отсутствии default путь без совпадения сохраняет входные версии C28. LowerLocalSwitch получает отдельный кадр, поэтому записи не попадают в соседнюю ветвь внешнего if. [Матрица C29](matrix.md#c29).

## C30

Редактор Codex Core · e020bf8 + C29 · SourceReviewed. FG-02. В примере t существует только в секции 0. Её ранний результат использует версию до x++, а общий хвост получает x только из продолжающихся путей секции 0 и default. В секции 1 оба исхода завершают метод.

```csharp
static int Choose(int key, int a, bool p, bool q)
{
    int x;
    switch (key) {
        case 0: {
            int t = a + 1;
            if (p) return t;
            x = t;
            x++;
            break;
        }
        case 1:
            if (q) return 30;
            return 31;
        default:
            if (p) return 40;
            x = a;
            break;
    }
    return x * 2;
}
```

LoweredArm сохраняет кадр секции до её последней операции. Для завершающего return используется этот кадр. В общее SSA-слияние попадают только доступные снаружи символы с версиями на всех путях break и пути без совпадения, если он существует. [Матрица C30](matrix.md#c30).

## C31

Редактор Codex Core · e020bf8 + C30 → a3aebbe и рабочие правки · SourceReviewed. FG-02. Все метки проверяются на исходном значении key и входных версиях локальных переменных. Для key=5 при enabled выбирается первая секция. Иначе явная метка 5 имеет приоритет перед следующим диапазоном. При key=11 подходит диапазон, хотя default расположен раньше. Условный выход stop влияет только на общую секцию 5 и default.

```csharp
static int ClassifyKey(int key, bool enabled, bool stop)
{
    int x;
    switch (key) {
        case >= 0 and < 10 when enabled: x = 1; break;
        default:
        case 5: if (stop) return 70; x = 2; break;
        case >= 3 and <= 12: x = 3; break;
        case < 0: return 40;
    }
    return x + 10;
}
```

Секция с двумя способами входа понижается один раз. При полном отсутствии совпадений используется тот же SectionResult, что для её явной метки. [Матрица C31](matrix.md#c31).

## C32

Рабочий diff от Core HEAD `73de4af` · SourceReviewed / Synthetic/NotRun. LowerLocalSwitch теперь делит тело секции на префиксы до условных break, выходящую ветвь, продолжающуюся ветвь и хвост до конечного `break` или `return`. Guard вычисляется после префикса. Если плечо break содержит присваивания перед переходом, они входят в версию выходящего пути. Изменения продолжающегося плеча становятся входом следующего guard или хвоста.

Для каждого guard версии внешних локальных переменных выбираются через `Select` между выходящим и продолжающимся путями. Несколько последовательных conditional break объединяются с конца к началу, поэтому первый достигнутый guard сохраняет приоритет. В общий switch join входят только объявленные снаружи локальные символы, доступные на всех требуемых путях. Частные объявления секции через join не проходят. Проверять true-ветвь с `break` и false-ветвь с `break`; обе полярности должны сохранить правильные версии и значения после общего продолжения.

Проверки, BIR-векторы и runtime не запускались. [Матрица C32](matrix.md#c32).

## C33

Рабочий planner diff от Core HEAD `73de4af` · SourceReviewed / Synthetic/NotRun. SectionBody теперь описывает упорядоченные точки секции базовым SectionPoint с вариантами прямого BreakPoint и NestedBreakPoint. Вложенная ветвь хранит собственные yes/no SectionBody, а каждый уровень также хранит Tail и признак завершающего break. Входные версии ветвей должны оставаться раздельными до join nested if, после чего общий хвост применяется один раз.

Целевой `Route` начинает с `x=1`. Для `case 0`, `if(p) { if(q) break; x=10; } else x=20; x++; break;` проверить результаты `p,q → 1`, `p,!q → 11`, `!p → 21`. Для `key != 0` default присваивает `x=0` и возвращает `0`. Дополнительный вариант добавляет во второй outer branch `if(r) { x=2; break; } x=20;`; ожидаются `p,q → 1`, `p,!q → 11`, `!p,r → 2`, `!p,!r → 21`. Он проверяет изоляцию sibling-path и отсутствие утечки nested break.

LowerBody собирает версии продолжающихся ветвей перед единым хвостом и снимки выхода отдельно. Результаты примеров требуют исполнения. [Матрица C33](matrix.md#c33).

## C34

Рабочий diff от Core HEAD `73de4af` · SourceReviewed / Synthetic/NotRun. Для завершающего if с break в обеих ветвях LowerBody собирает снимки настоящих выходов. `CanContinue` исключает закрытые пути из SSA join. При первом присваивании внешней переменной в обеих ветвях её версия появляется в слиянии из снимков выходов. Локальные объявления внутри ветви остаются в её кадре.

Проверочный пример начинает с `int x;`. В `case 0` выполняется `if(p) { int t=10; x=t; break; } else { int u=20; x=u; break; }` без последующего break. При default выполняется `return -1;`, после switch — `return x+1;`. Ожидаемые результаты для `p=true/false` равны `11/21`, для default — `-1`. Проверить отдельные версии `x` и отсутствие `t/u` за пределами ветвей.

Смешанный терминальный return/break остаётся вне профиля C34. Результаты и checkpoint требуют исполнения векторов. [Матрица C34](matrix.md#c34).

## C35

Рабочий diff от Core HEAD 73de4af · SourceReviewed / Synthetic/NotRun. LowerBody обрабатывает ReturnedValue в кадре соответствующей ветви. Возврат не создаёт снимок break и не участвует в SSA-слиянии общего продолжения. Реальные break сохраняют свои версии. Результат выбирается по исходному порядку условий, включая ранние return до терминального if.

Для int x; в case 0 проверить if(p) return 7; else { x=10; break; }, default: return -1;, после switch return x+1;. Ожидания 7, 11, -1. Только break-путь впервые присваивает x. Для полностью возвращающего switch проверить case 0: if(p) return 1; else return 2; default: return 3; без общего хвоста. Ожидания 1, 2, 3.

Проверки значений и повторной проекции checkpoint остаются Synthetic/NotRun. [Матрица C35](matrix.md#c35).
Проверить также возвращающий default с вложенным if и без общего хвоста. Если другая секция впервые присваивает x перед break, только она передаёт версию x общему продолжению. Возвращаемое выражение должно видеть локальные обновления своей ветви.

## C36

Рабочий diff от Core HEAD b7bf4e3 поверх C32–C35 · SourceReviewed / Synthetic/NotRun. LowerBody обрабатывает ScopedSectionPoint в отдельном кадре. Prefix сохраняет ранние выходы, дочерний блок получает условие достижимости. Снимки реальных break и результат return сохраняются при выходе из блока. Для продолжения наружу проецируются только символы, объявленные во внешней области.

Проверить x=1 и блок с int t=10. При p=true присвоить x=t и выйти по break. При p=false присвоить x=t+1 и продолжить после блока с x++. Для возврата x ожидаются 10 и 12. При двух соседних блоках с отдельными t проверить, что имя из первого блока не влияет на второй. Вложенный terminal return/break использует версию своей ветви.

Результаты требуют исполнения векторов. [Матрица C36](matrix.md#c36).

## C37

Рабочий diff от Core HEAD 47d8713 · SourceReviewed / Synthetic/NotRun. LowerBody обрабатывает NestedSwitchPoint в кадре префикса. LowerLocalSwitch собирает версии внешних локальных переменных по реальным break внутреннего switch. Эти пути продолжают внешнюю секцию. Return завершает метод и не участвует в SSA общего хвоста. Условия достижимости учитывают порядок меток и unmatched путь.

Для x=1 и внешнего case 0 проверить внутренний switch с case 0, который при p возвращает 7, иначе присваивает x=10 и выполняет break. Case 1 присваивает x=20 и выполняет break. Без default несовпадение сохраняет x=1. После внутреннего switch выполнить x++, затем break внешнего switch. Внешний default возвращает -1, общий хвост возвращает x+1. Ожидания для внутреннего case 0 равны 7/12, для case 1 — 22, для несовпадения — 3.

Проверить также первое присваивание x только на внутренних break-путях и возвращающий default. Полностью возвращающий внутренний switch с default не требует продолжения внешней секции. Проверки остаются Synthetic/NotRun. [Матрица C37](matrix.md#c37).
При вложенном switch в одной ветви if соседняя ветвь сохраняет собственную достижимость. Общая секция case/default проверяется по первому совпадению, чтобы возвращающий путь не попал в SSA общего хвоста.

## C38

Рабочий diff от Core HEAD 47d8713 · SourceReviewed / Synthetic/NotRun. PartialSwitch в PartialArm использует PrepareNestedSwitch. LoweredArm сохраняет условие продолжения, а Resolve применяет возвращающие пути перед единственным общим хвостом. Fork внутреннего switch передаёт внешние SSA-версии продолжающейся ветви if. Соседняя ветвь получает собственный входной кадр.

Целевой пример начинает с x=1. При p=true внутренний switch по y возвращает 7 для case 0 при q=true. Иначе case 0 присваивает x=10 и выполняет break, case 1 присваивает x=20 и выполняет break. При отсутствии default несовпадение сохраняет x=1. При p=false внешний else присваивает x=30. Общий return x+1 даёт 7/11 для case 0, 21 для case 1, 2 при несовпадении и 31 для p=false. В варианте с default без else проверять его возврат отдельно.

Первое присваивание x проверяется только на путях, достигающих общего хвоста. Полностью возвращающий switch и частично возвращающий switch требуют отдельных векторов. Проверки остаются Synthetic/NotRun. [Матрица C38](matrix.md#c38).

## C41

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. PlanPartialStatements распознаёт IBlockOperation как PartialScope. При спуске копируется область объявлений, расходуется шаг и проверяется предел глубины. Guards и шаги используют общий бюджет. Глубина следующего соседа увеличивается только на GuardCount дочернего блока.

LoweredArm обрабатывает блок в отдельном кадре. Выходы добавляются по порядку, условие продолжения объединяется при необходимости, Project сохраняет только внешние символы. Общий хвост разрешается один раз. Безусловно возвращающий блок в частичном маршруте остаётся отклонённым; терминальные ветви используют существующий PlanReturn.

Проверить if(p) с вложенным блоком, где локальная t задаёт внешнюю x, а if(q) возвращает значение до изменения x. Проверить соседний блок с отдельной t и общий return x. Повторить с partial switch и подставляемым helper. Корень с обычным CFG может использовать прежний маршрут. Векторы остаются Synthetic/NotRun. [Матрица C41](matrix.md#c41).

## C43

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. LocalStep.Scope планирует самостоятельный лексический блок с копией объявленных символов. Lower шагов обрабатывает дочерний блок в fork кадре, а за пределы выносит только значения внешних символов. Соседние блоки сохраняют независимость одинаковых имён. PlanReturn поддерживает финальный вложенный блок через ReturnTree.ScopedReturn, продолжая видимость prefix locals. Глубина спуска и общий лимит шагов остаются ограниченными.

Проверить local conditional с несколькими соседними блоками и одинаковыми именами локальных переменных. Обновления внешних переменных на разных ветвях должны объединяться после условного выражения. Проверить финальный вложенный блок с return внутри полностью возвращающей if-ветви, где return читает локал, объявленный в prefix. Убедиться, что private locals не выходят наружу и обновление одной ветви не просачивается в другую. Повторить через substituted helper. Это покрытие source scalar builder, оно не добавляет отдельный маршрут для root без существующего триггера. Векторы не запускались. [Матрица C43](matrix.md#c43).

## C45

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. PlanSuffix распознаёт standalone IBlockOperation с return как ScopedContinuation, если у блока есть продолжающийся путь и за ним расположен общий suffix. Дочерний PartialArm планируется в копии области. LowerReturnChoice понижает блок в fork кадре, проецирует внешние значения, применяет AfterBlock и вычисляет suffix один раз. Реальные exits блока возобновляются вокруг результата suffix. Prefix и AfterBranch остаются перед AfterBlock в исходном порядке. Scope расходует один local step и увеличивает только предел глубины спуска; continuation depth суммирует фактические guards тела без lexical wrapper.

Проверить { if (p) return 7; } return 9; с результатами 7 и 9. Проверить блоки с локальной переменной и первым присваиванием внешнего local только на продолжающемся пути, два соседних standalone returning block, а также Prefix/AfterBranch/AfterBlock порядок и отсутствие утечки private locals. Повторить через substituted helper и source scalar builder. Новый root route вне заявленного покрытия. Векторы остаются Synthetic/NotRun. [Матрица C45](matrix.md#c45).

## C47

Рабочий source review Core · SourceReviewed / Synthetic/NotRun. Обычный root candidate route проходит через BuildPureAssignmentCfgCore. Проверенная форма принимает непустые block operations, соединяет control-flow joins и returns в ограниченном CFG. Допускаются чистые скалярные объявления и присваивания. Граф должен быть достижимым DAG и завершаться прямыми return. Границы маршрута: до 64 CFG-блоков и до 128 рёбер. Production reroute не добавлялся.

Проверить одну и ту же pinned input compilation через обычный root candidate route и сравнить checkpoint с ранее записанным результатом. Покрыть join, ранний return и пределы CFG. Это аудит маршрута и checkpoint, он не подтверждает execution, runtime или qualification. [Матрица C47](matrix.md#c47).

## C57

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `BehavioralScalarExpressionLowerer` больше не ограничивает pure built-in `&&` и `||` только source/helper contexts. `RoslynScalarOperationFacts.IsPureShortCircuitBoolean(..., behavioral: true)` доказывает отсутствие effects, overloaded operators, lifted forms и неподдержанных leaves. После этого lowerer строит typed `Select`, используя нулевую или единичную skipped-ветвь для сохранения Boolean short-circuit truth table. CFG, helper и transaction callers используют общий маршрут. Непрошедшие pure proof формы получают штатный refusal. [Матрица C57](matrix.md#c57).

## C58

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. Добавлен общий `IsSafeConstantDivisionOrRemainder` gate. Он принимает только unchecked built-in integer operations с exact same-type constant divisor. `x / 1` возвращает lowered dividend, `x % 1` и `x % -1` эмитят typed zero. `x / -1` не принимается из-за signed minimum overflow, а неизвестный divisor, zero, checked и lifted forms сохраняют refusal. `OwnedScalarExpressions.Total`, preflight и `BehavioralScalarExpressionLowerer` используют один gate. [Матрица C58](matrix.md#c58).

## C59

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. C58 safe constant gate расширен на exact by-value local compound updates. `x /= 1` сохраняет текущую SSA value, `x %= 1` и `x %= -1` создают typed zero. Preflight, CFG builder и `LowerLocalUpdate` требуют один и тот же gate, local target, unchecked non-lifted operation, exact type и identity conversions. Property/state targets и неизвестные divisors остаются refusal. [Матрица C59](matrix.md#c59).

## C60

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `TryGetSafeCheckedArithmeticIdentity` разрешает checked built-in integer identities с exact same-type constant RHS. `x + 0`, `x - 0`, `x * 1`, `x | 0` и `x ^ 0` возвращают lowered left value. `x * 0` и `x & 0` эмитят typed zero. Остальные checked arithmetic forms сохраняют refusal. Preflight и common lowerer используют один gate. [Матрица C60](matrix.md#c60).

## C61

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `TryGetSafeCheckedCompoundArithmeticIdentity` подключён к preflight, `UpdateTarget`, CFG builder и `LowerLocalUpdate`. Для exact by-value local checked updates identity forms сохраняют SSA value, а `*= 0` и `&= 0` создают typed zero. Unknown RHS, non-local targets, overflow-capable constants, lifted и user-defined operators остаются refusal. [Матрица C61](matrix.md#c61).

## C62

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. Добавлены checked counterparts для safe constant division/remainder. `x / 1` сохраняет lowered dividend, `x % 1` и `x % -1` создают typed zero. Compound local forms `/= 1`, `%= 1` и `%= -1` используют planner, preflight, CFG builder и local lowerer. `x / -1`, zero/variable divisor, lifted, overloaded и width-changing forms остаются refusal. [Матрица C62](matrix.md#c62).

## C63

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `IsSafeCheckedUnaryIdentity` подключён к preflight и common lowerer. Checked unary plus возвращает lowered operand, checked bitwise complement emits `OnesComplement`. Checked unary minus остаётся refusal из-за signed minimum overflow, а lifted, overloaded и width-changing forms не проходят gate. [Матрица C63](matrix.md#c63).

## C64

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `SupportsShiftExpression` и `LowerShiftExpression` подключают обычные `<<`, `>>` и `>>>` expressions к BIR. Shift count должен быть Int32, left operand exact 32/64-bit scalar, operation built-in unchecked non-lifted. Signed `>>>` использует unsigned reinterpret перед shift и обратный reinterpret после него. Compound shift route не менялся. [Матрица C64](matrix.md#c64).

## C65

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynMemoryAccessAnalysis` теперь принимает ordinary shift expressions через `SupportsShiftExpression` вместе с прежним opcode map. Это устраняет stale visitor refusal для `>>>` после C64. Shared type, count, checked, lifted and overload gates остаются единственным admission route. [Матрица C65](matrix.md#c65).

## C66

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynMemoryAccessAnalysis` теперь принимает checked unary `+x` и `~x` через `IsSafeCheckedUnaryIdentity` вместе с прежним unchecked opcode map. Unary minus, lifted, overloaded, Boolean and unsupported forms остаются отказными. [Матрица C66](matrix.md#c66).

## C73

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `BehavioralScalarExpressionLowerer` identity conversion branch теперь требует `IsLifted:false`, а `RoslynScalarEffectPreflight` отказывает lifted conversions до admission. Это выравнивает direct identity, numeric conversion helper and preflight routes. [Матрица C73](matrix.md#c73).

## C76

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynBehavioralScalarControlFlowBuilder` и `RoslynBehavioralMultiResultBuilder` теперь снимают identity wrappers только при `IsLifted:false`. Lifted wrappers остаются видимыми для downstream shape/type refusal. [Матрица C76](matrix.md#c76).

## C77

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `IsPureShortCircuitBoolean` и `OwnedConstantLookup.TryUpperBound` теперь требуют `IsLifted:false` для identity conversion wrappers. Boolean and constant-table facts follow C73/C74 refusal parity. [Матрица C77](matrix.md#c77).

## C78

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `TransactionFsmBir`, `TransactionStorageIdentity` и `TransactionLocalReceivers.Spans` теперь требуют `IsLifted:false` для conversion wrappers in range, identity and span facts. [Матрица C78](matrix.md#c78).

## C79

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `StepSourceBinding` и `ProcessOpSourceBinding` теперь требуют `IsLifted:false` в address conversion patterns. Pinned source edges follow the central conversion refusal policy. [Матрица C79](matrix.md#c79).

## C80

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. Tuple substitution facts и `OwnedConstantLookup` numeric shape filters теперь требуют `IsLifted:false`. [Матрица C80](matrix.md#c80).

## C81

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `ScalarWordDispatchEvidence` теперь отказывает выбранному ALU operation tree при наличии любого lifted conversion до opcode shape matching. [Матрица C81](matrix.md#c81).

## C82

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynAdmission` Boolean shape recognizers и `OwnedConstantLookup` unary shape filter теперь требуют `IsLifted:false`. [Матрица C82](matrix.md#c82).

## C83

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynAdmission.FindStart` теперь требует `OperatorMethod:null`, `IsLifted:false` и `IsChecked:false` для unary Boolean `!`. [Матрица C83](matrix.md#c83).

## C84

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynAdmission` CFG and bounded Boolean `&&`/`||` shape recognizers now require `IsLifted:false`. [Матрица C84](matrix.md#c84).

## C86

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynAdmission.FindStart` short-circuit recursion now requires `OperatorMethod:null`, `IsChecked:false` and `IsLifted:false`. [Матрица C86](matrix.md#c86).

## C87

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. `RoslynAdmission` Boolean leaf comparisons и `OwnedConstantLookup` binary parent filters теперь требуют built-in unchecked non-lifted binary operations. [Матрица C87](matrix.md#c87).

## C88

Рабочий diff Core · SourceReviewed / Synthetic/NotRun. Guarded division/remainder helpers теперь требуют `IsLifted:false` для low-word parameter and sign-extension conversion wrappers. [Матрица C88](matrix.md#c88).

### C99 · common scalar lifted conversion and unary parity

Редактор Core `/root`, reviewer Core/FU. `BehavioralScalarExpressionLowerer` default-value conversion теперь требует `IsChecked:false`, `IsLifted:false`, built-in conversion и existing conversion. General unchecked unary dispatch также требует `IsLifted:false`. Checked unary plus/ones-complement остаются в dedicated safe identity route, checked shifts — в masked shift route. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs EA86EB4FC75F5ADE1C72595A136F44ABB31A8E8CE2238FBB73EF57E16632FB9E
```

### C103 · central built-in conversion existence admission

Редактор Core `/root`, reviewer Core/FU. `BehavioralScalarOperationRules.TryGetBuiltInConversion` теперь требует `Conversion.Exists` и `IsNumeric` вместе с existing non-lifted scalar source/destination gates. Common lowerer, constant lookup и memory analysis сохраняют согласованный refusal malformed conversions. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 2F705C0B8F7A4ABA1337E7272F5B0E7F052A0685B4C8A025AAD30E4F9F4C5DBE
```

### C104 · implicit integer literal lifted parity

Редактор Core `/root`. `BehavioralScalarOperationRules.IsImplicitIntegerLiteral` теперь требует `IsLifted:false` вместе с existing implicit, unchecked, built-in and `Conversion.Exists` gates. Common scalar lowerer и memory access analysis используют этот helper, поэтому lifted literal narrowing получает единый refusal. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs B0E74A6270C5F00122F4891BF88538B6082A9B06F93CF1A00647E78151711FF2
```

### C105 · guarded signed-word conversion parity

Редактор Core `/root`. `RoslynScalarOperationFacts.IsSignExtendedInt32Return` теперь требует `IsLifted:false` для outer `ulong` conversion и inner `long` conversion. Guarded division/remainder recognition сохраняет non-lifted conversion policy и refuses lifted wrappers. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 6685C3040ACDC8DE5EF9631CA39C0C948196B7E3CB21C93D073A3A3517891340
```

### C106 · scalar dispatch evidence lifted-cast parity

Редактор Core `/root`. `ScalarWordDispatchReader` initial opcode-cast validation теперь требует `IsLifted:false`, matching its existing inline expression conversion refusal. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/ScalarWordDispatchEvidence.cs 94439BD7189CEC4941B3A66DDF2442D3C34BDF9D434D38EA303312C205B86C70
```

### C107 · opcode conversion existence parity

Редактор Core `/root`. Initial `ScalarWordDispatchReader` opcode cast теперь требует `Conversion.Exists` вместе с unchecked/non-lifted/no-operator gates. Numeric classification не навязывается, поскольку target — enum conversion. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/ScalarWordDispatchEvidence.cs 733C4836F74F33D311C4ACA92E57A4676CFA54C0007027471363ECDB22EB05B6
```

### C108 · tuple conversion admission parity

Редактор Core `/root`. `RoslynScalarOperationFacts.TryGetTupleValue` теперь требует `Conversion.Exists`, `OperatorMethod:null`, `IsLifted:false`, unchecked implicit conversion и non-user-defined conversion before ValueTuple binding. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 424A2D73D665529239CBE6856B48B9C1156C24980B5541A2206AC319FCAB59E4
```

### C117 · ProcessOp address conversion existence

Редактор Core `/root`. `ProcessOpSourceBinding` memory index pattern now requires `Conversion.Exists` for the implicit numeric address conversion, preserving non-lifted source binding before pinned memory admission. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs 0BE5A2707CB2B9CF524A9667A88C3176CDD87BE708BB90EAB62624CF2A5A5FE0
```

### C118 · Step address conversion admission

Редактор Core `/root`. `StepSourceBinding` index pattern теперь требует `Conversion.Exists:true`, `OperatorMethod:null` и `IsLifted:false` для address conversion before pinned Step binding. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs A855334DD08E5BD90DD9918273F79D6DDC30FD49463F22C5253333209ED51069
```

### C123 · ProcessOp built-in address conversion parity

Редактор Core `/root`. ProcessOp memory index conversion now requires `OperatorMethod:null`, `Conversion.IsUserDefined:false`, `Exists:true`, numeric and non-lifted metadata before binding. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs A0043DC05FF9E0227CE90980976DC7D44F070113F5FC2C8ACE92313DE04D989C
```

### C125 · pure Boolean identity conversion admission

Редактор Core `/root`. `RoslynScalarOperationFacts.IsPureBooleanValue` identity conversion pattern теперь требует `Conversion.Exists:true`, `IsUserDefined:false`, `IsIdentity:true`, no operator method and non-lifted unchecked semantics. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 1FDB054E7333F783B11C0164D4FFA74BE00BF8A548C55A4F1DC9356D3C29F68C
```

### C126 · pure Boolean operation lifted parity

Редактор Core `/root`. `IsPureBooleanValue` unary-not, conditional/bitwise binary and comparison patterns теперь требуют `IsLifted:false`, matching Boolean lowering admission. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 9F0F8E514CE3A29B4965FBB19828002FD612BA8F6ADF4D899F806076D9D08534
```

### C127 · Boolean selector lifted parity

Редактор Core `/root`. `TryGetPrunedConstantShortCircuit` и `IsConditionalSelector` теперь fail-closed для lifted binaries and unary logical-not before Boolean shape admission. SourceReviewed, Synthetic/NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs B4F864EDC1DB16FB8CED5084D1D49DA8AC8BE4FCF7A3FB3EFF006032B2940EE9
```
