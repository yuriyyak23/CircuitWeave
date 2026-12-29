# CWFunctionalGapPlan · текущий рабочий маршрут

Цель плана — расширять общее семантическое понижение чистого C# в один типизированный BIR с сохранением идентичности, порядка эффектов и числовой семантики. Переход к HWIR/RTL требует готовых читателей и контрактов. Actual8080 служит стресс-тестом и демонстрацией. Приоритет определяет покрытие конструкций языка. Контрольный сценарий `emu8080.Core.Cpu.Step(Memory)` — `STA 2010h`: opcode и два байта адреса читаются по порядку, выполняется запись `5Ah` в `2010h`, `PC` становится `0103h`, результат retirement содержит 13 T-states.

## Текущая граница доказательств

**C46 · SourceReviewed / Synthetic/NotRun.** [Маски индексов с умножением](matrix.md#c46) поддерживают ограниченный набор чистых unchecked integral products.

**C47 · SourceReviewed / Synthetic/NotRun.** [Обычный root candidate route](matrix.md#c47) проходит через BuildPureAssignmentCfgCore в пределах bounded CFG.

**C45 · SourceReviewed / Synthetic/NotRun.** [Standalone block с partial return](matrix.md#c45) продолжает через outer suffix с проекцией локальных версий.

**C44 · SourceReviewed / Synthetic/NotRun.** [Промотируемые narrow compound updates](matrix.md#c44) дают typed index masks после проверки семантики обновления.

**C42 · SourceReviewed / Synthetic/NotRun.** [Typed integral masks](matrix.md#c42) track unchecked casts, typed storage, and signed extension for memory index analysis.

**C43 · SourceReviewed / Synthetic/NotRun.** [Лексические блоки в scalar builder](matrix.md#c43) сохраняют локальные области и внешние версии через merge или финальный return.

**C41 · SourceReviewed / Synthetic/NotRun.** [Лексические блоки в частичных ветвях](matrix.md#c41) передают внешние версии общему продолжению.

**C40 · SourceReviewed / Synthetic/NotRun.** [Маски сдвигов индекса](matrix.md#c40) учитывают CLR-маску количества сдвигов Int32.

**C39 · SourceReviewed / Synthetic/NotRun.** [Маски индексов памяти](matrix.md#c39) учитывают перенос и заём при unchecked Int32 арифметике. Исполнение и границы не проверены.

**C38 · SourceReviewed / Synthetic/NotRun.** [Switch внутри обычного if](matrix.md#c38) передаёт возвращающие и продолжающиеся пути общему хвосту с учётом выбранной ветви.

**C37 · SourceReviewed / Synthetic/NotRun.** [Вложенный switch с return](matrix.md#c37) сохраняет отдельные выходы внутреннего switch и версии внешнего продолжения.

**C36 · SourceReviewed / Synthetic/NotRun.** [Лексические блоки в секции switch](matrix.md#c36) сохраняют собственную область объявлений и передают внешние версии по продолжающимся путям.

**C35 · SourceReviewed / Synthetic/NotRun.** [Завершающий return/break и полный return](matrix.md#c35) учитывают только реальные пути к общему продолжению. Проверочные векторы не запускались.

**C34 · SourceReviewed / Synthetic/NotRun.** [Завершающий if с break в обеих ветвях](matrix.md#c34) закрывает секцию без дополнительного break. Смешанный терминальный return/break остаётся вне профиля.

**C32 · SourceReviewed / Synthetic/NotRun.** [Условный break в switch](matrix.md#c32) сохраняет локальные версии при последовательных выходах, до конечного `break` или `return`, с проверкой обеих полярностей условия. Проверки не запускались.

**C33 · SourceReviewed / Synthetic/NotRun.** [Вложенный условный break](matrix.md#c33) расширяет профиль на ограниченные вложенные if/block с разными продолжающимися путями. Lowerer рекурсивно собирает версии и условия выхода.

**C31 · SourceReviewed.** [Образцы case и when](matrix.md#c31) сохраняют приоритет первого совпадения. Метка default может стоять в любой секции, включая общую с case.

**C30 · SourceReviewed.** [Условные выходы внутри switch](matrix.md#c30) учитывают метку секции и локальное условие перед break или return.

**C29 · SourceReviewed.** [Секции switch с return и break](matrix.md#c29) передают общему продолжению только версии из продолжающихся секций.

**C28 · SourceReviewed.** [Секции switch с break](matrix.md#c28) обновляют несколько локальных переменных и передают их значения общему продолжению.

**C27 · SourceReviewed.** [Составные switch-выражения](matrix.md#c27) в return и телах после => используют тот же профиль BIR, что локальный switch. Прежний одиночный switch с точными целыми константами остаётся на direct.

**C26 · SourceReviewed.** [Локальный switch в корневом методе](matrix.md#c26) использует scalar BIR и общее сравнение checkpoint. Для одиночного return со switch сохраняется direct.

**C25 · SourceReviewed.** [Скалярные switch-выражения](matrix.md#c25) в подставляемых методах и scalar builder сохраняют приоритет образцов и чистых when. Корневой CFG сохраняет direct-маршрут для switch.

**C24 · SourceReviewed.** [Слияние внутри ветви](matrix.md#c24) передаёт значения двух продолжающихся путей следующему оператору блока.

**C23 · SourceReviewed.** [Цепочки ранних выходов](matrix.md#c23) поддерживают вложенные блоки с локальными обновлениями до и после следующего условия.

**C22 · SourceReviewed.** [Сочетание полного и частичного выхода](matrix.md#c22) сохраняет версии внешних переменных на единственном продолжающемся пути.

**C21 · SourceReviewed.** [Вложенный if/else](matrix.md#c21) допускает ранний выход с любой стороны и сохраняет обновления продолжающейся стороны.

**C20 · SourceReviewed.** [Последовательные выходы внутри ветвей](matrix.md#c20) сохраняют приоритет первого результата и используют общую часть метода один раз.

**C19 · SourceReviewed.** [Частичные выходы](matrix.md#c19) объединяют значения продолжающихся путей перед общей частью метода.

**C18 · SourceReviewed.** [Выход из одной ветви](matrix.md#c18) сохраняет локальные обновления для продолжения метода в другой ветви.

**C17 · SourceReviewed.** [Вложенные ранние возвраты](matrix.md#c17) делят общий бюджет дерева и сохраняют локальные значения на каждом пути.

**C16 · SourceReviewed.** [Вычисления перед возвратом](matrix.md#c16) изолированы от соседней ветви и продолжения метода.

**C15 · SourceReviewed.** [Промежуточные обновления](matrix.md#c15) доступны следующим условиям и сохраняют прежние версии для ранних возвратов.

**C14 · SourceReviewed.** [Последовательные ранние возвраты](matrix.md#c14) сохраняют приоритет первого истинного условия и требуют результата на каждом пути.

**C13 · SourceReviewed.** [Завершающий условный возврат](matrix.md#c13) объединяет типизированные результаты обеих ветвей без дополнительной переменной.

**C12 · SourceReviewed.** [Переменные внутри ветвей](matrix.md#c12) доступны вложенным условиям и исключаются из слияния при выходе из своей области.

**C11 · SourceReviewed.** [Вложенные условия](matrix.md#c11) используют общий бюджет дерева и объединяют значения изнутри наружу.

**C10 · SourceReviewed.** [Условные обновления](matrix.md#c10) сохраняют прежнее значение при пропуске записи и объединяют несколько локальных значений после ветвления.

**C9 · SourceReviewed.** [Первая запись локальной переменной](matrix.md#c9) возможна после объявления или в обеих ветвях ограниченного if/else.

**C8 · SourceReviewed.** [Групповые объявления](matrix.md#c8) учитывают каждую переменную в бюджете подстановки. Линейный builder и helper используют общий обработчик локальных обновлений.

**C7 · SourceReviewed.** [Обновления локальных значений](matrix.md#c7) расширяют линейные статические методы. Сборщик зависимостей учитывает весь блок.

**C6 · SourceReviewed.** [Локальные значения в статических вызовах](matrix.md#c6) вычисляются последовательно в отдельной области каждого вызова.

**C5 · SourceReviewed.** [Статические вызовы](matrix.md#c5) расширяют проверку корня на чистые вспомогательные методы с одним возвращаемым выражением. При выборе direct восстанавливаются ограничения всего графа.

**C4 · SourceReviewed.** [Покрытие общего C#](matrix.md#c4) включает узкие составные операции, `>>>=`, шаблоны в условиях и локальные обновления в packed CFG. [Ф01](01-identity-calls.md#c4) уточняет границу независимой проверки исходников.

**C3 · SourceReviewed.** [Матрица](matrix.md#c3) выделяет операции над скалярами, предикаты и обновления SSA. [Ф00](00-capture-studio.md#c3) описывает проверку отдельно переданных ожиданий Host. Доверенный поставщик остаётся открытым входом.

**C2 · SourceReviewed.** [Профиль обмена Ф00](00-capture-studio.md#c2) связывает проверку NOP с экспортом `TryExportNopReaderReadyV1`. Читателям нужен camelCase JSON с base64 и парой полей отказа. HB дополнительно требует независимую карту путей и SHA. Старая локальная форма PascalCase с новым профилем несовместима. Сборку и обмен реальными байтами C2 не проверяли.

До C2 были зафиксированы следующие локальные срезы Core, HardwareBridge и Studio Integration.

- Core: `ReadNopStepV1`, `NopFetchOnlyBirV1`, `NopFetchOnlyAdmissionV1`, `TryReadAndAdmitNopFetchOnly`, `TryReadAndCreateNopReaderReadyV1`, `NopReaderReadyFacadeV1`, `NopReaderReadyExportV1` и строгий codec `cw.nop-reader-ready/v1`.
- Core checks: одна Roslyn `Compilation`, immutable source pins, canonical/source SHA, `AttemptId`, caller-owned `OwnerId`/`CustodyId`, typed refusals. Fetch-only capability сохраняет `CanScheduleSta=false` и `CanMaterializeHwir=false`.
- HardwareBridge: `NopReaderReadyExportReaderV1` принимает raw export bytes, проверяет schema, custody, AttemptId, точное множество source pins, canonical SHA и capability flags. Неполный CW-S2 capture возвращает `CAPTURE-INCOMPLETE`.
- Studio Integration: `NopReaderReadyExportBoundaryV1` и `CircuitWeaveReadOnlyBridge.ReadNopReaderReadyCandidate` сохраняют `CandidateOnly=true`, `CapabilityAvailable=false` и typed refusal.
- Scheduler: `PinnedStepSchedule` проверяет PC/PC+1/PC+2, opcode `0x32`, запись accumulator, порядок четырёх effects, AttemptId, image/canonical pins и resource rows для `step.next-pc`.
- HWIR: candidate и admitted digest domains разделены; строгий validator сохраняет `HWI0110`, неподдержанный профиль даёт `HWI0111`/typed refusal.

Исторические результаты до C2, требующие отдельной перепроверки на новом коде. Frontend/CWINT06 focused runner проходит valid STA и mutation guards; Studio boundary focused vectors проходят valid, context, source/canonical pin, malformed JSON и capability refusals; HWIR smoke покрывает codec/digest/refusal/structural vectors. Эти результаты не являются runtime, Host custody, qualification или Integrated evidence.

## Открытые блокеры

1. **Host/Deployment custody для целевой попытки.** Реальный CW-S2 capture содержит только `AttemptId`, `LeaseId`, deadline и local-store schema. Нужен same-AttemptId bundle с `OwnerId`, `CustodyId`, source snapshot, canonical BIR, pins, lease/deadline и доверенной authority цепочкой. LocalHost package с другим AttemptId или `CandidateOnly` не подменяет production evidence.
2. **Runtime admission.** До Host bundle нет accepted effectful stage, runtime retirement или положительного serial candidate. Synthetic fixture остаётся `Synthetic/NotRun`.
3. **Scheduler caller.** Нужны approved resource/capacity rows и effectful stage с единым AttemptId для положительного serial candidate.
4. **Pair identity.** Два CPU roots, раздельные Registers и root-qualified effect mapping остаются отдельным заблокированным scope.
5. **HWIR v0.2 profile.** Нужен согласованный versioned target/FU/resource profile с provenance и consumer contract; второй параллельный DTO не создаётся.

## Правила работы

- Core владеет семантикой, BIR/HWIR и экспортными контрактами; HardwareBridge — фактическими входами и custody; Studio Integration/UIv2 — consumer.
- Общие контракты меняются последовательно по Ф00: `Proposed → ReaderReady → WriterReady → Integrated`.
- `CandidateOnly`, `BuildConfirmed`, `Integrated`, runtime и qualification имеют отдельные границы. Не подменять runtime evidence source/build evidence.
- `CircuitWeave.Studio.WinUI` полностью исключён.
- Restore, тесты и selective production build выполняются только при явном разрешении и после preflight. Synthetic checks маркируются `Synthetic/NotRun`.
- Pair и production admission не расширять ради обхода блокеров; вести независимые пулы.

## Навигация

- [00 · Capture и Studio](00-capture-studio.md)
- [01 · Identity и calls](01-identity-calls.md)
- [02 · Control и memory](02-control-memory.md)
- [03 · CPU schedule](03-cpu-schedule.md)
- [04 · Loop и banking](04-loop-banking.md)
- [06 · Numerics](06-numerics.md)
- [07 · Interfaces](07-interfaces.md)
- [08 · PPA и backends](08-ppa-backends.md)
- [09 · Bounded runtime](09-bounded-runtime.md)
- [Матрица](matrix.md)
- [TEST_TODO](../../TEST_TODO.md#cw-functional-gap-acceptance)
- [Core/HB handoff](../RepairPlan/handoff-core-hb.md)
- [Studio handoff](../RepairPlan/handoff-studio.md)
- [Ф00 contracts](00-capture-studio.md#contracts)
- [ADR-0031](../../adr/ADR-0031-optional-qualification.md)

## Ритм реализации

Режим Turn 1/2 приостановлен. В одном рабочем чате сверяем реализацию, diff, ревизии, владельцев, readiness и TEST_TODO. Для независимых файлов пулы запускаются параллельно, общие DTO и контракты меняются последовательно одним владельцем.

**C48 · SourceReviewed / Synthetic/NotRun.** [Скалярный индекс через FlowCapture (matrix.md#c48) раскрывается только при единственном определении в том же CFG block. Межблочные или неоднозначные определения дают неизвестную маску.

**C49 · SourceReviewed / Synthetic/NotRun.** [Dominated FlowCapture index](matrix.md#c49) adds a CFG-dominance gate to C48. A unique capture definition can feed a read only when its block dominates the read block.

**C50 · SourceReviewed / Synthetic/NotRun.** [Capture pre-pass и dominance order](matrix.md#c50) устраняют зависимость C49 от порядка обхода CFG.

**C52 · SourceReviewed / Synthetic/NotRun.** [Capture alias invalidation](matrix.md#c52) conservatively drops all capture refinements when a ref/out alias write is present.

**C53 · SourceReviewed / Synthetic/NotRun.** [Dominated alias invalidation](matrix.md#c53) drops a capture only when a ref/out write block dominates the index read block.

**C54 · SourceReviewed / Synthetic/NotRun.** [Source-order alias invalidation](matrix.md#c54) keeps a capture read before a same-block ref/out write, while writes before or dominating the read invalidate it.

**C55 · SourceReviewed / Synthetic/NotRun.** [Capture region scope](matrix.md#c55) ограничивает раскрытие FlowCapture вложением `ControlFlowRegion` при сохранённых dominance и уникальности.

**C56 · SourceReviewed / Synthetic/NotRun.** [Reaching Capture definitions](matrix.md#c56) выбирает единственную latest-dominating definition, сохраняя refusal для sibling-branch ambiguity.

**C57 · SourceReviewed / Synthetic/NotRun.** [Pure short-circuit lowering](matrix.md#c57) подключает `&&` и `||` к общему typed Select после pure proof.

**C58 · SourceReviewed / Synthetic/NotRun.** [Safe constant division](matrix.md#c58) lowers only fault-free `x / 1`, `x % 1` and `x % -1` forms.

**C59 · SourceReviewed / Synthetic/NotRun.** [Safe compound division](matrix.md#c59) extends C58 to local `x /= 1`, `x %= 1` and `x %= -1`.

**C60 · SourceReviewed / Synthetic/NotRun.** [Safe checked identities](matrix.md#c60) extend common lowering only for mathematically fault-free constant identities.

**C61 · SourceReviewed / Synthetic/NotRun.** [Safe checked compound identities](matrix.md#c61) extend C60 through the shared local planner and CFG route.

**C62 · SourceReviewed / Synthetic/NotRun.** [Safe checked division](matrix.md#c62) closes exact `/ 1` and `% ±1` identities for expressions and local compound updates.

**C63 · SourceReviewed / Synthetic/NotRun.** [Safe checked unary lowering](matrix.md#c63) adds only `+x` and `~x` forms with no overflow fault.

**C64 · SourceReviewed / Synthetic/NotRun.** [Scalar shift expressions](matrix.md#c64) use the same typed shift semantics as compound updates.

**C65 · SourceReviewed / Synthetic/NotRun.** [Shift admission seam](matrix.md#c65) aligns memory analysis with ordinary shift lowering.

**C66 · SourceReviewed / Synthetic/NotRun.** [Checked unary admission seam](matrix.md#c66) aligns memory traversal with C63 lowering.

**C67 · SourceReviewed / Synthetic/NotRun.** [Unary memory index masks](matrix.md#c67) align C63 lowering with FG-04 dataflow.

**C68 · SourceReviewed / Synthetic/NotRun.** [Checked identity masks](matrix.md#c68) align FG-04 dataflow with C60/C62 lowering.

**C69 · SourceReviewed / Synthetic/NotRun.** [Checked compound identity masks](matrix.md#c69) extend C68 through local memory updates.

**C70 · SourceReviewed / Synthetic/NotRun.** [Safe checked conversion masks](matrix.md#c70) align memory dataflow with scalar conversion admission.

**C71 · SourceReviewed / Synthetic/NotRun.** [Lifted conversion refusal seam](matrix.md#c71) aligns memory consumer traversal with C70.

**C72 · SourceReviewed / Synthetic/NotRun.** [Central conversion refusal](matrix.md#c72) makes lifted numeric conversion rejection explicit for all callers.

**C73 · SourceReviewed / Synthetic/NotRun.** [Lifted identity conversion refusal](matrix.md#c73) closes direct identity branch bypasses.

**C74 · SourceReviewed / Synthetic/NotRun.** [Lifted identity bounds refusal](matrix.md#c74) closes remaining memory helper bypasses.

**C75 · SourceReviewed / Synthetic/NotRun.** [Lifted wrapped-address refusal](matrix.md#c75) closes the remaining ushort bounds wrapper.

**C76 · SourceReviewed / Synthetic/NotRun.** [Lifted return wrapper refusal](matrix.md#c76) aligns CFG and multi-result unwrappers with C73.

**C77 · SourceReviewed / Synthetic/NotRun.** [Boolean and lookup conversion refusal](matrix.md#c77) closes remaining lifted identity fact paths.

**C78 · SourceReviewed / Synthetic/NotRun.** [Transaction lifted conversion refusal](matrix.md#c78) aligns range, identity and span facts with central conversion policy.

**C79 · SourceReviewed / Synthetic/NotRun.** [Source-edge conversion refusal](matrix.md#c79) closes lifted wrappers in pinned Step and ProcessOp bindings.

**C80 · SourceReviewed / Synthetic/NotRun.** [Tuple and lookup conversion refusal](matrix.md#c80) closes remaining lifted shape filters.

**C81 · SourceReviewed / Synthetic/NotRun.** [ScalarWord evidence conversion refusal](matrix.md#c81) rejects lifted conversions before opcode shape matching.

**C82 · SourceReviewed / Synthetic/NotRun.** [Lifted unary refusal](matrix.md#c82) aligns Boolean admission and lookup facts with central policy.

**C83 · SourceReviewed / Synthetic/NotRun.** [CFG unary admission refusal](matrix.md#c83) aligns `FindStart` with C82 Boolean gates.

**C84 · SourceReviewed / Synthetic/NotRun.** [Lifted short-circuit refusal](matrix.md#c84) completes Boolean binary admission parity.

**C85 · SourceReviewed / Synthetic/NotRun.** [Memory unary refusal](matrix.md#c85) closes the lifted generic unary visitor bypass.

**C86 · SourceReviewed / Synthetic/NotRun.** [Short-circuit CFG start refusal](matrix.md#c86) closes the remaining direct recursion bypass.

**C87 · SourceReviewed / Synthetic/NotRun.** [Lifted binary shape refusal](matrix.md#c87) aligns comparison leaves and lookup parents with central policy.

**C88 · SourceReviewed / Synthetic/NotRun.** [Guarded division conversion refusal](matrix.md#c88) aligns low-word and sign-extension facts with central policy.

**C89 · SourceReviewed / Synthetic/NotRun.** [Strict BIR/HWIR admission](matrix.md#c89) closes missing argument coverage and duplicate ordinal gaps.

C90 · Core semantic operation admission. `IsExecutableInstruction` теперь fail-closed проверяет metadata shape для Argument, Constant и Convert, включая nonnegative Argument ordinal и constant width. SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

C91 · Core semantic operation admission. `IsExecutableInstruction` теперь прямо требует canonical result и operand scalar types. SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

C92 · Core HWIR opcode consistency. Source review confirms executable catalog entries and `EmitOperation` routes are aligned, while faultful Divide remains refused. SourceReviewed, Synthetic/NotRun.

C93 · Core memory index SSA. Source review confirms conservative unknown masks, path joins and pre-update compound semantics. No production change was needed. SourceReviewed, Synthetic/NotRun.

C94 · Core semantic lowering. Built-in checked shift expressions and compound shifts now lower through the existing shift routes. Memory traversal remains conservative for checked shift indices. SourceReviewed, Synthetic/NotRun.

C95 · Core memory-aware checked shifts. Checked built-in shifts now propagate through memory traversal and index masks while checked arithmetic remains refused. SourceReviewed, Synthetic/NotRun.

C96 · Core direct HWIR parity. Bounded direct lowering now admits checked non-lifted built-in shifts and continues to refuse lifted shifts. SourceReviewed, Synthetic/NotRun.

C97 · Core direct HWIR lifted-operation parity. Bounded direct conversion and unary lowering now refuse lifted forms consistently with common semantic lowering. SourceReviewed, Synthetic/NotRun.

C98 · Core lifted binary parity. Common scalar lowering and direct Bounded HWIR comparison/arithmetic routes now refuse lifted binary operations consistently. Checked non-lifted shifts retain their dedicated route. SourceReviewed, Synthetic/NotRun.

C99 · Core common lifted conversion/unary parity. Default conversions and general unary dispatch now require non-lifted operations while checked unary identities and checked shifts retain dedicated safe routes. SourceReviewed, Synthetic/NotRun.

C100 · Core packed-state shift parity. Packed state target discovery now uses `SupportsCompoundShift`, admitting checked non-lifted shifts while retaining checked arithmetic refusal. SourceReviewed, Synthetic/NotRun.

C101 · Core packed-state increment parity. Increment target discovery now requires built-in unchecked non-lifted operations, matching packed SSA and local lowering. SourceReviewed, Synthetic/NotRun.

C102 · Core direct conversion existence. Bounded direct conversion lowering now requires an existing built-in conversion before HWIR emission. SourceReviewed, Synthetic/NotRun.

C103 · Core central conversion admission. `TryGetBuiltInConversion` now requires an existing numeric conversion, preserving non-lifted scalar typing across lowering, lookup and memory analysis. SourceReviewed, Synthetic/NotRun.

C104 · Core implicit literal conversion parity. Implicit integer literal narrowing now requires non-lifted conversion across scalar lowering and memory analysis. SourceReviewed, Synthetic/NotRun.

C105 · Core guarded signed-word conversion parity. `IsSignExtendedInt32Return` now requires non-lifted outer and inner conversions. SourceReviewed, Synthetic/NotRun.

C106 · Core scalar dispatch evidence parity. Opcode-cast admission now rejects lifted conversions at the initial source-boundary gate. SourceReviewed, Synthetic/NotRun.

C107 · Core opcode conversion existence. Scalar dispatch evidence now rejects nonexistent opcode casts while preserving enum conversion semantics. SourceReviewed, Synthetic/NotRun.

C108 · Core tuple conversion admission. Implicit tuple lowering now requires an existing built-in non-lifted conversion. SourceReviewed, Synthetic/NotRun.

C109 · Core scalar effect preflight conversion parity. General preflight now refuses nonexistent or operator-backed conversions before semantic lowering. SourceReviewed, Synthetic/NotRun.

C110 · Core default conversion preflight parity. The special default-value early-return path now requires non-lifted conversion. SourceReviewed, Synthetic/NotRun.

C111 · Core scalar effect preflight unary parity. General unary preflight now refuses lifted operations while dedicated checked identity routes remain available. SourceReviewed, Synthetic/NotRun.

C112 · Core scalar effect preflight lifted binary parity. Comparison and arithmetic/bitwise preflight branches now refuse lifted binaries while dedicated shifts remain governed by their helper. SourceReviewed, Synthetic/NotRun.

C113 · Core STA ProgramCounter update admission. STA binding now refuses lifted or operator-backed PC compound updates. SourceReviewed, Synthetic/NotRun.

C114 · Core transaction bank conversion admission. Banked byte updates now require existing numeric in/out conversions before memory projection. SourceReviewed, Synthetic/NotRun.

C115 · Core wrapped memory address conversion admission. Wrapped ushort address bounds now require existing numeric conversions. SourceReviewed, Synthetic/NotRun.

C116 · Core memory index conversion existence. Pure-index and mask propagation now require existing conversions before deriving address facts. SourceReviewed, Synthetic/NotRun.

C117 · Core ProcessOp address conversion admission. ProcessOp source binding now requires an existing numeric implicit address conversion. SourceReviewed, Synthetic/NotRun.

C118 · Core Step address conversion admission. Step source binding now requires existing non-lifted built-in address conversion. SourceReviewed, Synthetic/NotRun.

C119 · Core transaction loop-bound conversion admission. Masked-bound and formal-range recognizers now require existing implicit conversions. SourceReviewed, Synthetic/NotRun.

C120 · Core memory traversal conversion existence. Generic memory operation traversal now requires existing conversion metadata. SourceReviewed, Synthetic/NotRun.

C121 · Core wrapped address built-in conversion parity. Wrapped memory widening now requires non-user-defined conversion metadata. SourceReviewed, Synthetic/NotRun.

C122 · Core constant lookup conversion admission. Immutable lookup parent filtering now requires existing non-user-defined numeric conversion. SourceReviewed, Synthetic/NotRun.

C123 · Core ProcessOp built-in address conversion parity. ProcessOp source binding now explicitly rejects operator-backed and user-defined address conversion. SourceReviewed, Synthetic/NotRun.

C124 · Core span framework conversion admission. Span views now require existing conversion metadata while preserving the exact framework intrinsic/operator exception. SourceReviewed, Synthetic/NotRun.

C125 · Core pure Boolean conversion admission. Pure Boolean identity recognition now requires existing conversion metadata. SourceReviewed, Synthetic/NotRun.

C126 · Core pure Boolean lifted parity. Pure Boolean unary, short-circuit, bitwise and comparison recognition now requires non-lifted operations. SourceReviewed, Synthetic/NotRun.

C127 · Core Boolean selector lifted parity. Pruned short-circuit and conditional selector recognition now requires non-lifted operations. SourceReviewed, Synthetic/NotRun.

C128 · Core scalar preflight conversion shape. General preflight now admits only identity, numeric or approved implicit literal conversions. SourceReviewed, Synthetic/NotRun.

## C129 · safe checked numeric conversion gate

Core preflight delegates checked numeric conversion safety to `TryGetBuiltInConversion`. The existing lowerer and memory path therefore share the same no-overflow admission boundary. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C130 · identity conversion lowerer parity

Common scalar lowering now refuses malformed or effectful identity conversion metadata before emitting Copy. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C131 · checked Boolean bitwise semantic slice

Common semantic lowering covers a bounded checked Boolean bitwise subset with no overflow semantics and shared refusal gates. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C132 · checked comparison semantic slice

Common semantic lowering covers a bounded checked comparison subset through existing BIR comparison opcodes. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C133 · checked Boolean logical-not semantic slice

Common semantic lowering covers a bounded checked Boolean logical-not subset with shared preflight and lowerer gates. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C134 · same-address RAM semantic slice

Common memory lowering now preserves validated same-address collision behavior instead of refusing solely because read and write address signals are identical. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C135 · direct scalar conversion semantic slice

The direct and behavioral scalar routes now use one no-overflow checked numeric conversion admission boundary. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C136 · direct route semantic parity slice

Direct HWIR lowering now follows the same bounded checked Boolean and safe-unary admission facts as common behavioral lowering. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C137 · memory semantic admission parity

Memory visitor and scalar lowerer now share the relevant checked conversion and Boolean operation boundaries. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C138 · memory index shift semantic slice

Memory source analysis now recognizes the same bounded shift subset already used by semantic lowering and index dataflow. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C139 · Memory SSA conversion semantic parity

Memory index discovery no longer admits checked identity conversions that common lowering would refuse. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C140 · comparison signature parity

The direct route now follows the scalar catalog boundary for Boolean comparisons and cannot emit an unsupported relational Boolean operator. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C141 · short-circuit semantic parity

The direct route now preserves the common lowering boundary for Boolean short-circuit operations by requiring an explicit purity proof. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C142 · checked Boolean compound semantic slice

The shared scalar path covers a bounded checked Boolean compound-update subset through one operation-facts predicate. SourceReviewed / Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C143 · Core-owned ReaderReady codec

The F00 Core side now has a strict explicit wire codec while preserving the existing CandidateOnly/refusal boundary. Downstream activation still requires HB/Studio reader agreement and same-attempt Host custody. SourceReviewed / Synthetic/NotRun.

## C144 · Core facade-to-wire path

F00 now has a Core-owned facade-to-wire path while retaining CandidateOnly/refusal boundaries. Same-attempt Host custody and downstream reader agreement remain required. SourceReviewed / Synthetic/NotRun.

## C145 · canonical ReaderReady wire

Core now enforces byte-stable ReaderReady serialization within its owned codec. Cross-project agreement and Host custody remain pending. SourceReviewed / Synthetic/NotRun.

## C146 · malformed ReaderReady refusal

Core codec malformed source-pin structures now stay inside typed refusal boundaries. SourceReviewed / Synthetic/NotRun.

## C147 · bounded ReaderReady parse

The Core codec now bounds source-pin count and encoded artifact size before object construction. SourceReviewed / Synthetic/NotRun.

## C148 · typed ReaderReady export

The Core facade-to-wire path now has a typed refusal entry point while preserving CandidateOnly capability boundaries. SourceReviewed / Synthetic/NotRun.

## C149 · typed ReaderReady import

Core export and import now have paired typed entry points while preserving CandidateOnly and refusal boundaries. SourceReviewed / Synthetic/NotRun.

## C150 · independent ReaderReady context

Core import can now consume caller-held expected context separately from candidate bytes while preserving refusal and CandidateOnly boundaries. SourceReviewed / Synthetic/NotRun.

## C151 · independent source-byte binding

Core ReaderReady import can now compare source bytes independently of candidate-advertised hashes. SourceReviewed / Synthetic/NotRun.

## C152 · independent canonical-byte binding

Core ReaderReady import can now compare canonical bytes independently of candidate-advertised digest metadata. SourceReviewed / Synthetic/NotRun.

## C153 · complete independent source context

Core expected-context import now requires complete path-map parity when independent source bytes are supplied. SourceReviewed / Synthetic/NotRun.

## C154 · ReaderReady text/path parity

Core codec now rejects text/path forms that the reviewed HB consumer would reject. SourceReviewed / Synthetic/NotRun.

## C155 · mandatory independent ReaderReady context

Core expected-context import no longer exposes an optional SHA-only path. SourceReviewed / Synthetic/NotRun.

## C156 · expected metadata parity

Core expected-context import now applies candidate-compatible metadata bounds to caller-held expectations. SourceReviewed / Synthetic/NotRun.

## C157 · expected context snapshot

Core import snapshots caller-held expected data before comparing candidate bytes. SourceReviewed / Synthetic/NotRun.
