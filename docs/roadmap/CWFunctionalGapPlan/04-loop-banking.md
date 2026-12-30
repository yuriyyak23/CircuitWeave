# Фаза 04 · циклический scheduling и размещение массивов

### C356 · FG-04/06/07/11 · M01/C11/A08/M13 · bounded shift cells

The source index dataflow and BIR bounded selection use `ShiftAddressCell` for proved nonnegative 32-bit cells. Shift counts are masked with 31, including counts 32 and 63. Left shifts retain 32-bit wrapping. A result outside 0..63, an unsupported operand or exhausted proof budget preserves conservative ordering. Signed and unsigned right shifts agree for the proved nonnegative cells. The final bank bound and ordered BIR definitions remain independently checked. No loop-carried distance, port or commit rule changes. Status `SourceReviewed`, QA `Synthetic/NotRun`.

### C235 · FG-04/06/07/11 · segmented affine Select

A root signed Int32 Select may use a Boolean constant, copy, negation or signed affine relational comparison. The first three visits are explicit. A nonwrapping affine tail changes the relational result at most once; binary search finds the first switch. Both arms must independently pass the existing unsegmented proof over the horizon. Each segment may use a bounded periodic, moving affine or aligned-block layout. The calendar checks opening and final cycles across boundaries to preserve directed hazards. Equality extension and general CFG diamonds remain outside this profile.

For the owned helper `Pick(i) = i<2048 ? (i&3) : ((i&3)|4)`, compare its address with the opposite-lane selection over `i=0..4095`. There is no same-phase overlap. Both directed minimum positive distances are 4, including across the switch. Visibility and retirement need separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C235 QA](../../TEST_TODO.md#c235--fg-04060711--m13a17--syntheticnotrun).


### C234 · FG-04/06/07/11 · periodic Select

The periodic resolver supports Boolean constants, copies, negation and six signed Int32 comparisons. Both signed Select arms and the condition must have proved periods. It uses their maximum power-of-two period, with three exact prefix visits, the existing work budgets and the 1024-period/1027-horizon bounds. Final cells must fit depth ≤64. Unknown conditions, unsupported phases and general CFG diamonds retain baseline.

For `static int Pick(int i) => (i&1)==0 ? (i&3) : ((i&3)|4);`, `A=Pick(i)` at bank depth 8 visits [0,5,2,7] repeatedly. With `Q=(i+1)&3` over `i=0..7`, there is no same-phase overlap. A→Q has distance 3 and Q→A distance 1. Visibility and retirement remain separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C234 QA](../../TEST_TODO.md#c234--fg-04060711--m11m13a17--syntheticnotrun).


### C233 · FG-04/06/07/11 · composed periodic expressions

`TryGetPeriodicExpression` composes two proved signed SSA operands through Add/Subtract/Multiply and AND/OR/XOR. Replay preserves wrapping Int32 operations and subtraction order. Arithmetic expands observed bits down through the lowest bit to cover carries, borrows and partial products. The common tail period must fit 1024, or the complete finite horizon must fit 1027. Three prefix visits remain exact. Shared recursion and work limits apply. Only the final cell must fit bank depth ≤64. Unknown or over-budget proofs retain baseline.

For `i=0..7`, let `A=(i&3)<<(i&1)`, `B=(i&1)<<(i&1)`, `R=(A+B)&15` and `Q=(i+1)&3`. R visits [0,4,2,8,0,4,2,8] and has no same-phase overlap with Q. R→Q has distance 3 and Q→R distance 1. `(B-A)&15` repeats [0,0,14,12] and `(A*B)&15` repeats [0,4,0,12]. Explicit masks keep final addresses within the admitted bank. Visibility and retirement remain separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C233 QA](../../TEST_TODO.md#c233--fg-04060711--m13a17--syntheticnotrun).


### C232 · FG-04/06/07/11 · recursive periodic shifts

The periodic resolver recursively proves shift values and counts, up to four shift levels. Shared limits are 512 walk nodes and 32×(3+1024) samples. Each level keeps the first three visits exact and may mask only the tail. Signed inner values remain Int32. The common period must fit 1024 or the entire finite horizon must fit 1027. The final cell must fit bank depth ≤64. Unknown or over-budget proofs retain baseline ordering.

For `i=0..2047`, `((i >> ((i>>1)&3))&7)` has common period 64. For `i=0..7`, `((i>>(1<<(i&1)))&7)` visits [0,0,1,0,2,1,3,1] and has period 32 over the longer profile. `(((i-4) >>> ((i&1)|30)) << (i&1)) & 7` visits [3,2,3,2,0,0,0,0]. Visibility and retirement remain separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C232 QA](../../TEST_TODO.md#c232--fg-04060711--m13a17--syntheticnotrun).


### C230/C231 · FG-04/06/07/11 · observed shift bits and arithmetic suffixes

The periodic resolver first collects reachable count residues, then projects the observed result bits back onto the value. Arithmetic right shift needs the sign bit only when selected output bits replicate it. Logical right shift never sign-fills. Three prefix visits are replayed individually. The tail period must fit 1024, or the full finite horizon must fit 1027.

C231 walks literal addition and subtraction, including reverse subtraction, backwards through the suffix. Carry and borrow require the lower bits through the highest observed bit. Replay uses wrapping Int32 arithmetic and checks the final bank bounds. The underlying operand range proof remains required.

For `i=0..2047`, `A=((i>>(i&3))&7)` has count period 4, demand for the low six value bits and common period 64. Its self distance is 1. `A+8` is disjoint from A over this horizon at depth 16. For `i=0..7`, `((A+1)&2)` visits [0,0,0,0,0,2,2,0]. Unknown or out-of-bank profiles retain baseline. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C230/C231 QA](../../TEST_TODO.md#c230--fg-04060711--m13a17--syntheticnotrun).


### C228 · FG-04/06/07/11 · periodic dynamic shifts

`RamInductionAddress.PeriodicShift` resolves the value and count separately from ordered SSA. Signed left and arithmetic right shifts and logical right shifts through exact same-phase reinterpret nodes are supported, with optional outer literal AND/OR/XOR. The final cell must fit the bank at depth ≤64. Three prefix visits are explicit. The common power-of-two tail period must be ≤1024, or the full finite horizon must be ≤1027. Unresolved operands and unsupported layouts retain baseline ordering.

For `i=0..7`, `A=(i&3)<<(i&1)` visits [0,2,2,6,0,2,2,6], and `Q=i&3`. The minimum positive distance is 1 for A→Q, 3 for Q→A, and 1 for A→A. Full bank scheduling, visibility and retirement need separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C228 QA](../../TEST_TODO.md#c228--fg-04060711--m13a17--syntheticnotrun).


### C226 · FG-04/06/07/11 · replicated sign in ring layouts

A terminal arithmetic right shift can replicate the operand sign into selected address bits. The resolver retains these bits separately and folds the sign when it is constant over the affine tail. Otherwise bit 31 remains a dependency in the period or aligned-block proof. The C222/C224 horizon and block limits still apply. Unsupported inputs retain baseline ordering.

For `i=0..7`, `A=(((i-5)>>31)&3)` visits [3,3,3,3,3,0,0,0] and `B=A^3` has no same-phase overlap with A. Both directed minimum positive distances are 1 across the sign transition. Also check a sign-only projection over `i=0..4095` with threshold 2048. Visibility and retirement remain separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C226 QA](../../TEST_TODO.md#c226--fg-04060711--m13a17--syntheticnotrun).


### C224 · FG-04/06/07/11 · aligned blocks for long-period rings

For long periods, the resolver admits a proved monotone signed affine tail crossing at most 64 aligned blocks at the lowest selected source bit. `BlockEnd` finds the next boundary for ascending or descending values, including negative values. Three exceptional visits remain separate. `VisitDistance` checks block boundaries and the opening two partner periods and final partner period within each block. This preserves internal conflicts, earliest consumers and latest producers for directed distance.

For `i=0..4095`, `A=(i>>10)&3` and `B=A^2` never overlap in the same phase. The minimum positive distance in either direction is 1025 with at least 2049 visits. At 2048 visits there is no cross-access distance. Unknown or unsupported layouts retain baseline ordering. Full bank scheduling, visibility and retirement remain separate evidence. C222's 1024-period/finite-tail bound describes the earlier profile. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [C224 QA](../../TEST_TODO.md#c224--fg-04060711--m11m13a17--syntheticnotrun).


### C222 · FG-04/06/07/11 · high-bit projections

The ring resolver projects selected signed right-shift bits back to their source positions, rejecting sign replication beyond the supported projection. Three exceptional visits are mapped separately. The affine tail replays its low 32-bit slope and folds invariant high bits. A period up to 1024 is supported, or the whole finite tail must fit within 1024 visits. Unknown counts and out-of-profile projections retain baseline ordering.

For `i=0..1023`, `(i>>6)&3` and `(i>>8)&3` each have self distance 1. Their periods are 256 and 1024 respectively. Check the first and last visits and a horizon that exceeds the cap. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [C222 QA](../../TEST_TODO.md#c222--fg-04060711--m11m13a17--syntheticnotrun).


### C221 · FG-04/06/07/11 · bounded arithmetic right-shift rings

The ring resolver admits signed literal right shifts when the selected input projection fits bits 0..5 and the final address fits the bank. Counts are masked by 31. Unknown counts and unsupported projections retain baseline ordering. The resolver does not infer general signed shift layouts from low-bit residues alone.

For `i=0..7`, `(i>>1)&3` visits [0,0,1,1,2,2,3,3] with self distance 1. `((i>>1)&3)<<1` and `i&6` agree over this profile. Use explicit masks and sufficient bank depth for the corresponding source expressions. Negative input checks must preserve sign replication. Full bank scheduling, visibility and retirement remain separate evidence. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [C221 QA](../../TEST_TODO.md#c221--fg-04060711--m11m13a17--syntheticnotrun).


### C220 · FG-04/06/07/11 · shifted masked rings

The ring resolver walks literal signed Int32 left shifts through ordered SSA. Each shift count is masked with 31. Once cumulative shift reaches 32, no original bit survives; fixed bits from the suffix remain. Bank bounds and finite horizon still apply. Unknown counts retain baseline ordering.

For `i=0..7`, `(i&3)<<1` and `((i&3)<<1)|1` occupy even and odd cells respectively. Each repeats at distance 4 for at least 5 trips. `(i<<1)&6` has the same layout as `(i&3)<<1`. Counts 33 and -31 act as 1, and 32 acts as 0. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [C220 QA](../../TEST_TODO.md#c220--fg-04060711--m11m13a17--syntheticnotrun).


### C219 · FG-04/06/11 · address cell proofs

Bounded nonwrapping constant addition and XOR preserve Must/May address bits. `TransactionBlockOrder` consumes the resulting possible cells and same-phase overlap. Disjoint cells permit removal of the corresponding same-phase order only when proved. Unknown cells retain baseline. Complete bank scheduling, write visibility and retirement still require separate evidence. `((i&3)+4)` gives {4,5,6,7}, and `((i&1)|4)^5` gives {0,1}. `((i&3)+1)` has a conservative mask without an exact distance claim. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C219 QA](../../TEST_TODO.md#c219--fg-040611--m11m13--syntheticnotrun).


### C218 · FG-04/07/11 · M13/A17 · normalized ring layouts

`RamInductionAddress.TryGetRing` walks ordered signed SSA through copies and transfers. It normalizes supported constant AND/OR/XOR in either operand order into `((source & mask) ^ flip) + offset`. Nonnegative lane additions are allowed outside the bitwise expression when the layout fits the bank. The source progression must be proved and the layout must fit depth ≤64. Raw low-six-bit residues preserve carries into sparse masks. The periodic calendar checks at most 3 plus 2 periods, hence at most 131 samples. Moving affine tails use their proved finite horizon.

For `i=0..7`, `(i&3)+4` and `(i&3)|4` coincide in each phase and repeat at distance 4. `(i&3)^1` to `i&3` has minimum positive distance 1. `(i&3)|1` has self distance 1. Disjoint low and high lanes can be separated when the proof establishes disjointness. Unknown layouts retain baseline order. `RamWritebackSchedule` uses the overlap and distance results for phase and carried ordering. Source range analysis and BIR mask operations retain source evaluation order. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [Сценарии C218](../../TEST_TODO.md#c218--fg-040711--m13a17--syntheticnotrun).

### C216 · FG-03/04/07/11 · M13/A17 · three exceptional visits

Source and executable SSA proofs carry up to three exceptional address visits, followed by an affine tail from trip 3. `TransactionAddressRange` keeps `SecondSeed`, `ThirdSeed` and `TailFirst` separately. The source and BIR paths check ordered signed intermediate values and the final latch. The RAM calendar compares finite prefixes and affine or masked periodic tails through `VisitDistance`. For periodic tails, same-phase checks need at most 3 plus one period of samples and positive-distance checks at most 3 plus two periods, with each period ≤64. Moving affine tails use the proved finite horizon. Sparse masks preserve raw low-six-bit residues for carries.

For `i=0..5`, `k0=3`, `j0=1`, `z0=2`, read the old values before `z=j`, `j=2*k+i`, and `k=i`. Then `z=[2,1,6,1,4,7]` and `z&3=[2,1,2,1,0,3]` has self distance 2. One or two trips have no positive self distance. Three and four trips give 2. More than three exceptional visits, unsupported expressions or signed stage and final latch overflow preserve refusal or conservative ordering. Check unary and composite paths, including inputs with two exceptional visits. Visibility, forwarding and retirement remain QA requirements. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [Сценарии C216](../../TEST_TODO.md#c216--fg-03040711--m13a17--syntheticnotrun).

### C215 · FG-03/04/07/11 · M13/A17 · masked secondary induction

The common progression resolver now accepts a proven secondary signed Int32 phi under a literal mask, including two exceptional visits before a periodic tail. Ordered SSA resolution checks the first, second, third and last samples and signed intermediate bounds. Ring footprints retain the raw low-six-bit residue so carries into sparse mask bits remain visible. Same-phase overlap and directed positive distance use the finite horizon for ring pairs and mixed ring/affine accesses. `RamWritebackSchedule` consumes these proofs for phase and carried order. For `i=0..7`, `k0=3`, `k_next=i`, `j0=1`, `j_next=2*k+i` using old values, `r=j&3` gives `[1,2,1,0,3,2,1,0]`. Its self distance is 2. Two trips have no positive self distance and three give 2. C212's sparse-mask fallback describes its earlier scope. Unknown sources, unbound transfers, invalid masks and signed overflow retain conservative ordering. Status `SourceReviewed`, QA `Synthetic/NotRun`. [Сценарии C215](../../TEST_TODO.md#c215--fg-03040711--m13a17--syntheticnotrun).

## FG-07 · GAP-07 · cyclic loop pipeline

- **Владелец:** Core scheduling/HWIR. Studio Integration/UIv2 — визуализация и управление вариантами. HWBridge захватывает фактические входы существующего контракта.
- **Приоритет:** P1 после выхода FG-03 sequencer/effect order, FG-04 memory effects, FG-05 allocation/resource sharing и FG-06 latency-aware schedule.
- **Текущая → целевая поддержка:** есть modulo scheduling certificates и fixed pipeline в ограниченном профиле. Цель — законный физический pipeline для явно поддерживаемого loop subset, отдельно маркируя аналитический certificate и materialized hardware.
- **Входы:** loop-carried scalar/memory dependencies и iteration distance, FU latency/occupancy, RAM latency и число портов, clock constraints, overflow/exception policy и допустимая глубина pipeline. P0 Cpu.Step может оставаться sequential при сохранении semantics.
- **Результат и инварианты:** versioned schedule задаёт II, start time, resource reservations и доказуемое назначение зависимостей. Для каждой зависимости соблюдается `consumerStart - producerStart >= separation - distance * II`; occupancy и issue interval учитываются. Конфликт одного физического ресурса запрещён. Переполнение времени и невозможная latency дают отказ, не молчаливое упрощение.
- **Переход:** Core producer выдаёт schedule/intent и BIR identity. Core владеет контрактом. Studio Integration reader подключается до активации writer; Studio потребляет точные BIR, target и schedule pins. При неизвестной версии/capability UI показывает Unsupported/NotRun, Core сохраняет штатный отказ.
- **Приёмка:** независимая проверка certificate, dependence relations и resource calendar; все fixed placements проверяются перед возвратом результата; на допустимом subset RTL и cycle model совпадают. Certificate сам по себе не подтверждает physical throughput или timing closure.
- **Диагностика:** указывать зависимость, ресурс, порт, лимит и reason code. Не превращать analytical certificate в evidence физического результата.
- **Evidence:** [ModuloScheduling.cs](../../../src/CircuitWeave.Orchestration/ModuloScheduling.cs), [HardwareScheduleComposition.cs](../../../src/CircuitWeave.Orchestration/HardwareScheduleComposition.cs), [FixedPipelinePlan.cs](../../../src/CircuitWeave.Orchestration/FixedPipelinePlan.cs), [FixedPipelineValidator.cs](../../../src/CircuitWeave.HWIR/FixedPipelineValidator.cs). [RepairPlan F24/F25](../RepairPlan/07-architecture.md) фиксирует calendar audit: reservation duration — максимум occupancy и issue interval; межтиповое backing contention не специфицировано. [Core/HB F24](../RepairPlan/handoff-core-hb.md), [Studio F37 S03](../RepairPlan/handoff-studio.md) отмечают незакрытые lineage и same-attempt consumption.
- **Статус/блокер:** Proposed, runtime/qualification NotRun. Physical latency/clock constraints принадлежат target и physical owners; independent verifier/pins — Deployment и verifier. Ближайший проверяемый результат — legal source-level certificate по закреплённому BIR и resource calendar.
- **Qualification/RepairPlan:** Standard/ExtendedLocal — самостоятельный маршрут. StrictIndependent требует применимых G1–G5, независимых expected pins, корреляции исходной попытки, подписанных receipts и scoped verdict. Это отдельное PQ доказательство, сейчас Blocked/NotRun.

## FG-11 · GAP-11 · RAM partitioning, banking и reshaping

- **Владелец:** Core memory allocation/HWIR; Studio Integration/UIv2 — binding editor и traffic view; HWBridge предоставляет capture/context по существующему контракту.
- **Приоритет:** P1 после FG-03 sequencer/effect order и FG-04 memory model; реализация использует FG-05 resource-sharing и FG-06 port/latency-aware scheduling. Banking не является prerequisite P0 memory для Cpu.Step. Для 8080 учитывать иерархию памяти и ограниченность банков, не обещая общее DRAM lowering.
- **Сегодня → цель:** bounded RAM и ограниченные банки существуют; общий behavioral lowering partition/block/cyclic reshaping отсутствует либо профильный. Цель — proof-backed mapping логических регионов в banks, ports и адресные преобразования.
- **Точные входы:** BIR/Memory SSA с proven storage identity, статические размеры/shape и element layout, alias sets, concurrent accesses, read/write ordering, port mode/latency, target RAM inventory, conflict policy и address width. Неизвестный alias не разрешает оптимистичное banking.
- **Результат/инварианты:** versioned allocation plan содержит logical region → bank/port/address transform, число портов и доказательство отсутствия конфликтов либо явный arbiter/serialization. Сохраняются observable values и Memory SSA effects. Невозможный конфликт не теряется.
- **Допустимый subset:** начать с одномерных статических массивов, bounded constant dimensions и доказуемо независимых access. Затем block/cyclic partitioning при доказуемых индексах. Сложные multidimensional expressions, jagged arrays, external DRAM lowering и dynamic memory отложены.
- **Контракт:** Core производит immutable allocation plan и resource identity, контракт Core. Studio reader принимает schema/version перед активацией writer. Нет capability — UI показывает причину, Core отказывает при невозможном mapping. HWBridge не выводит memory semantics из неполного capture.
- **Диагностика/приёмка:** сообщать access pairs, невмещаемую глубину, отсутствующий порт, неоднозначный alias и unsupported reshape. Сверить адресные трансформации, количество/порядок effects с interpreter exact subset, проверить port calendar и полученный HWIR. Unknown metrics не выдаются за ноль, наличие BRAM-примитива не доказывает inference.
- **Evidence:** [RamArchitectureIntent.cs](../../../src/CircuitWeave.Orchestration/RamArchitectureIntent.cs), [RamExploration.cs](../../../src/CircuitWeave.Orchestration/RamExploration.cs), [RamArchitectureMetrics.cs](../../../src/CircuitWeave.Orchestration/RamArchitectureMetrics.cs), [PersistentMemoryBirFrontend.cs](../../../src/CircuitWeave.Frontend.Roslyn/PersistentMemoryBirFrontend.cs). Текущий F20 SEM/RAM срез не имеет независимого graph oracle и binding policy. [RepairPlan F20](../RepairPlan/06-semantics.md), [RepairPlan F24](../RepairPlan/07-architecture.md), [Core/HB F20/F24](../RepairPlan/handoff-core-hb.md), [Studio F37](../RepairPlan/handoff-studio.md).
- **Статус/владельцы блокеров:** Core Verification owns oracle; Core Orchestration allocation; Studio reader; Host original attempt pins. Ближайший результат — bounded 1D bank plan с conflict report по закреплённому BIR.
- **Qualification:** Standard/ExtendedLocal доступен отдельно. StrictIndependent применяет scoped G1–G5, independent expected pins, original-attempt correlation, signed receipts и verdict. Protected/remote/physical/COST claims требуют собственных владельцев и evidence. Неизмеренное остаётся NotRun.
- **C160 · Конфликты банков.** Для корневого цикла с доказанным шагом анализ различает `i+c`, `c+i` и `i-c` с одним смещением `int`. Разные смещения одного phi исключают совпадение адресов только в одной фазе одной итерации. Например, при шаге 1 запись в `A[i+1]` может быть видна чтению `A[i]` на следующей итерации. Мультиплексор каждого порта охватывает объединение возможных ячеек по фазам и итерациям в банке глубиной до 64. При неполных данных сохраняется возможный конфликт. Разбиение на банки и вывод BRAM не менялись.
- **C160 · Проверка расписания.** `RamWritebackSchedule` сверяет привязку банков к регионам, глубину, смещение и порядок обращений. Проверяются RAW/WAR/WAW, готовность адреса, условия и данных записи, а также цепочки phi от входа в цикл и по обратному ребру. `RecurrenceMinimumII` ищет циклы зависимостей внутри компонент сильной связности. Полученная нижняя граница интервала запуска не подтверждает физическую реализацию конвейера или достижимость частоты. [Сценарии C160](../../TEST_TODO.md#c160--fg-03040711--syntheticnotrun).
- **C161 · Межитерационные зависимости.** Полная проекция BIR без слияния заголовка добавляет в календарь RAW, WAR и WAW с доказанным расстоянием. Разность смещений должна делиться на знаковый шаг, а положительное частное должно быть меньше предельного числа итераций. Резервирование портов, чтение из захваченного образа и фиксация остаются обязательными. Для повторного прогона сертификатов с новыми рёбрами требуется пересчитать их digest pins. [Сценарии C161](../../TEST_TODO.md#c161--fg-03040711--syntheticnotrun).
- **C162 · Слияние заголовка.** Календарь проверяет точные расстояния RAW, WAR и WAW между обращениями в теле и при слиянии заголовка. Захват на такте `II−1` обеспечивает видимость данных в первой фазе следующей итерации. Фиксация на такте `II` предшествует следующей записи в последней фазе при `II ≥ 2`. Обращения в заголовке не получают доказательства по диапазону тела. Для сертификатов с новыми рёбрами требуется пересчитать digest pins. [Сценарии C162](../../TEST_TODO.md#c162--fg-03040711--syntheticnotrun).
- **C163 · Конфликты внутри фазы.** После проверки порядка BIR календарь исключает рёбра между доказанно непересекающимися адресами одного банка. Используются точные константы, смещения одного счётчика и множества достижимых ячеек. Если удаление ребра прервало путь к более раннему конфликтующему обращению, календарь восстанавливает порядок. Межитерационные рёбра, зависимости по значениям, резервирование портов, захват и фиксация образа сохраняются. [Сценарии C163](../../TEST_TODO.md#c163--fg-03040711--syntheticnotrun).
- **C164 · Смешанные адреса.** Если индекс счётчика достигает постоянного адреса, календарь проверяет наличие предыдущей или следующей итерации в зависимости от направления эффекта. При существующей паре соседних проходов расстояние 1 даёт самое сильное ограничение при фиксированном II. Для двух одинаковых постоянных адресов проверяется расстояние 1 при наличии как минимум двух проходов. Правила применяются к обращениям в теле цикла в обеих проекциях заголовка. Резервирование портов, захват и фиксация банка сохраняются. [Сценарии C164](../../TEST_TODO.md#c164--fg-03040711--syntheticnotrun).
- **C165 · Общие события банка.** Доказанные межитерационные RAW связывают захват и чтение образа, WAR связывают чтение образа и захват, WAW связывают фиксацию и следующий захват. Для одной направленной пары событий остаётся минимальное расстояние. При фиксированном положительном II и одном такте разделения оно задаёт самое строгое ограничение. Несовпадение тактов логического обращения и физического события приводит к отказу. Для изменившегося графа требуется новый digest pin. [Сценарии C165](../../TEST_TODO.md#c165--fg-03040711--syntheticnotrun).
- **C166 · Разные шаги адресов.** Для двух доказанных последовательностей адресов календарь сопоставляет номера проходов по общим ячейкам банка. Минимальная положительная разность задаёт ограничение на пару физических событий. Поиск ограничен глубиной банка до 64 ячеек. [Сценарии C166](../../TEST_TODO.md#c166--fg-03040711--syntheticnotrun).
- **C182 · Дополнительный signed phi адреса.** `RamInductionAddress` может вывести bounded progression дополнительного s32 header phi по одному константному preheader input и одному canonical latch update `Add`/`Subtract`. Пара должна иметь одинаковый non-null ordinal без другого phi на том же ordinal. Latch operand разрешается через проверенные phase transfers и ordered `Copy`/`UnaryPlus`. Проверяются все итерационные значения и последнее обновление за телом цикла на Int32 overflow. Полученный footprint проходит существующий анализ bank overlap и минимального положительного межитерационного расстояния. Неоднозначные transfers, несколько latch входов, цепная recurrence и overflow оставляют конфликт консервативным. Сверить same-cycle placement, capture/forwarding и retirement по физическим событиям. [Сценарии C182](../../TEST_TODO.md#c182--fg-030711--m13a17--syntheticnotrun).
- Вход C# проверяется в `TrySecondaryInductionExtent` через первичный CFG proof, две записи локальной переменной и отсутствие escape. Для BIR `CheckTransactionAddresses` заново восстанавливает signed progression из header phi и проверенного latch update. Обе проверки ограничены одним preheader и одним latch; неизвестные формы сохраняют существующий отказ допуска адреса. Корреляция адресов в одной итерации использует общий домен заголовка после проверки каждого phi.
- Проверка phi transfers также рассматривает цепочки phi без локального результата (ProducerOrder=null), входы из preheader и latch. Локальный producer без доказуемого порядка отклоняется. Hold value остаётся в исходном BIR/PhaseOperations и не переносится в `RamBankAccess`.
- **Проверки:** сценарии будущей приёмки записать в `docs/TEST_TODO.md` со статусом NotRun. В этом плановом проходе tests, builds и runtime не выполнялись.

- **C184 · Несколько latch.** Исходный CFG допускает дополнительный s32 счётчик одного невложенного цикла с одним начальным значением и одинаковым ненулевым unchecked шагом на всех безусловных latch. Проверяются отсутствие иных записей и escape, использование до обновления и отсутствие переполнения последнего шага. BIR независимо проверяет точный набор входов header phi и одинаковую прогрессию на каждом latch. Штатный портовый планировщик и FSM используют диапазоны адресов и `RequiredReadOrders` для порядка эффектов и forwarding. Фиксированная writeback-проекция по-прежнему требует один latch. [Сценарии C184](../../TEST_TODO.md#c184--fg-03040711--m13a17--syntheticnotrun).

- **C186 · Составной предел.** В ограниченной транзакции предел возрастающего цикла может содержать константный Add/Sub над одним формальным входом с маской или расширением byte/sbyte. Допуск исходного CFG, восстановление BIR и проверка физического контроллера сверяют signed Int32 диапазон и точную форму. Число проходов выводится через существующий `RamInductionRange`. [Сценарии C186](../../TEST_TODO.md#c186--fg-0307--c06--syntheticnotrun).

### C187 · FG-03/04/07/11 · составные адреса

Календарь восстанавливает адрес из проверенных phi общего заголовка, упорядоченных Copy/UnaryPlus, Add/Sub и умножения на константу. Для каждого узла проверяются signed Int32 границы. Совпадения ячеек дают минимальное положительное расстояние для направленных RAW/WAR/WAW. Для i=0..3, j=2 с шагом 2 адрес a=i+j равен 2,5,8,11. Пара a+3 → a даёт RAW с расстоянием 1, обратный порядок даёт WAR, записи дают WAW. При j=8−i адрес постоянен. Проверяются физические события захвата и retirement, forwarding и видимость записи. Разные циклы, переменное умножение и промежуточное переполнение без независимой маски сохраняют консервативный отказ.

Обычное staged планирование допускает несколько согласованных безусловных latch. Fixed-II writeback сохраняет один latch. Логический такт должен совпадать с физическим событием. [Сценарии C187](../../TEST_TODO.md#c187--fg-03040711--m13a17--syntheticnotrun).

### C188 · FG-03/07 · физический предел

`RamControlBinding` сверяет комбинаторную цепочку предела с доказательством BIR и ordinal входа. Проверяется каждый промежуточный signed Int32 интервал. Неподдержанная физическая форма сохраняет отказ. [Сценарии C188](../../TEST_TODO.md#c188--fg-0307--c06--syntheticnotrun).

### C189 · FG-03/04/07/11 · M13/A17 · связанные recurrence

Исходный CFG и BIR доказывают j_next из текущего i того же точного заголовка для i+c, i−c, c−i и i, включая коммутированное сложение. Начальное значение j0 должно совпасть с T(i0−stride). Порядок обновления первичного счётчика сохраняется. Проверяются signed Int32 границы и фактическое последнее обновление. Staged требует точного доказательства на всех latch, fixed-II остаётся ограничен одним latch.

Для i0=0, stride=1, j0=4 и j_next=i+5 получаем 4,5,6,7. Для j0=7 и j_next=6−i получаем 7,6,5,4. При j0=−1 и j_next=i адрес j+1 совпадает с текущим i. Календарь проверяет RAW/WAR/WAW с расстоянием 1, физические issue/capture, forwarding и retirement. Несогласованный seed, post-update, overflow, alias и преобразованный latch снимают доказательство. [Сценарии C189](../../TEST_TODO.md#c189--fg-03040711--m13a17--syntheticnotrun).

### C193 · FG-03/04/07/11 · M13/A17 · зависимая цепочка recurrence

Исходный CFG, BIR и календарь доказывают до восьми вторичных phi, зависящих от более ранних induction values, с точным заголовком, seed и порядком latch. Для `i=0..3`, `j0=4; j_next=i+5`, `k0=3; k_next=j` календарное обновление выполняет `k`, затем `j`, затем `i`, сохраняя зависимости от старых значений. Проверяются signed Int32 границы, циклы в доказательстве и однозначность latch; неверный seed, несовпадающий transfer или overflow снимают составное доказательство. Конфликты банков и межитерационные RAW/WAR/WAW учитывают положительное расстояние, физические issue/capture, forwarding, видимость записи и retirement. Неподдержанная или неоднозначная цепочка сохраняет консервативный отказ. [Сценарии C193](../../TEST_TODO.md#c193--fg-03040711--m13a17--syntheticnotrun).

### C195 · FG-03/04/07/11 · M13/A17 · exceptional seed и exact calendar

Исходный CFG и BIR различают trip-0 seed и affine tail, доказанный только от aligned source и точного упорядоченного latch. `TransactionBlockOrder` несёт `TailFirst` отдельно от `First`; адресный календарь сравнивает точные значения и вычисляет минимальную положительную дистанцию self- и cross-dependency. Для `j0=2, j=i`, `i=0..3` ряд `2,0,1,2` даёт self-distance 3; при `j0=0` ряд `0,0,1,2` даёт distance 1. Один trip с seed 3 и latch 5 при depth 4 оставляет только фактический cell 3. Cross example `j=3,5,6,7` и `k=2,3,4,5` проверяет совпадение внутри диапазона и `j[0]=k[1]=3` с cross-distance 1. Любой in-bank exceptional seed поддерживается при доказанном source alignment; out-of-bank seed, неверный latch порядок, signed overflow либо отдельная recurrence без alignment proof дают консервативный fallback. Staged проверяет все latch, fixed-II сохраняет ограничение одного latch. Проверяются bank conflicts, write visibility, forwarding и retirement. [Сценарии C195](../../TEST_TODO.md#c195--fg-03040711--m13a17--syntheticnotrun).

### C197 · FG-03/04/07/11 · M13/A17 · два exceptional prefix seed

SourceReviewed candidate на Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`. BIR `TransactionBlockOrder` хранит `SecondSeed` отдельно от `TailFirst`; proof ограничен aligned recurrence в одном loop header, двумя prefix seeds и signed Int32 проверкой фактических latch updates. Для `i=0..4; j0=4; k0=2; k=j; j=i` календарь получает `j=[4,0,1,2,3]`, `k=[2,4,0,1,2]`: within-phase совпадений нет; RAW `j→k` имеет `d=1`, self recurrence `k` имеет `d=4`, а `k→j` имеет `d=3`. До 8 dependent recurrence phi остаются прежней общей границей; staged допускает согласованные latch, fixed-II требует один latch. Source/CFG/BIR structural scope просмотрен; scheduling и timing не подтверждены. Неподдержанный order, unaligned source, out-of-bank addresses, более двух exceptional prefixes и actual latch overflow сохраняют typed refusal либо консервативный конфликт; stationary или reversed affine tail не исключается только из-за нулевого/отрицательного шага, если endpoints и точные шаги доказаны. QA остаётся `Synthetic/NotRun`; проверяются 0/1/2 actual trips, все адреса и final latch, staged против fixed-II, и pending → forwarding/commit → done на enabled edge. [Сценарии C197](../../TEST_TODO.md#c197--fg-03040711--m13a17--syntheticnotrun).

### C203 · FG-03/04/07/11 · M13/A17 · масштабированная recurrence

Source CFG, BIR and the RAM calendar admit one recurrence dependency multiplied by a nonzero signed Int32 literal, in either operand order, with an optional signed literal add/subtract (including literal minus product). Each raw multiply and final RHS is range-checked as signed Int32 against actual body source endpoints and the final latch value. The proof preserves exact predecessor and old-phi order. Staged schedules require equal transforms at every latch; fixed-II keeps the single-latch restriction. For `i=2..5`, `j0=1`, and `j_next=2*i-3` before `i++`, body addresses are `[1,1,3,5]`, footprint `{1,3,5}`, final latch 7 outside the footprint, and self dependence distance 1. Companion `q=2*i-3` has `[1,3,5,7]`; same-phase overlap is at `t=0`, `q→j` distance is 1, and there is no positive `j→q` dependence. One trip with `j_next=int.MaxValue*i+3` must refuse/conservatively conflict on raw product overflow even though unchecked wrap could produce 1. Negative multiplier, reversed subtraction, signed stage overflow, and C197 exceptional-source chains with scale and final latch remain refusal/conservative cases when exact signed proofs fail. Existing enabled-edge writeback visibility, forwarding and retirement checks remain required. Status `SourceReviewed`; QA `Synthetic/NotRun`, no runtime/scheduling qualification claim. [Сценарии C203](../../TEST_TODO.md#c203--fg-03-04-07-11--m13a17--syntheticnotrun).

### C205 · FG-03/04/07/11 · M13/A17 · ordered multi-stage recurrence

The ordered recurrence profile supports up to eight dependent stages: nonzero literal multiplication, constant add/subtract and reverse subtraction, with an exact old phi and signed Int32 proof after each stage. Source and BIR normalized stage sequences must match; calendar reconstruction keeps the exact latch order. For `i=0..4`, `j0=1`, and `j_next=((2*i+1)*3)-2`, body addresses are `[1,1,7,13,19]`, footprint `{1,7,13,19}`, final latch 25 outside the footprint and self dependence distance 1. Companion `q=6*i+1` overlaps `j` at `t=0`, with `q→j` distance 1 and no positive `j→q` dependence. The first overflowing intermediate multiply must refuse even if later unchecked stages wrap to an in-range result. More than eight stages, reordered old phi, unequal staged latch transform chains, variable or zero factors, and signed overflow refuse or retain conservative conflicts. Staged requires equal transforms at all latch points; fixed-II remains single-latch. Enabled-edge visibility and retirement remain QA requirements. Status `SourceReviewed`; `Synthetic/NotRun`, no runtime or qualification claim. [Сценарии C205](../../TEST_TODO.md#c205--fg-03-04-07-11--m13a17--syntheticnotrun).

### C207 · FG-03/04/07/11 · M13/A17 · two ordered old phi

The aligned bounded postfix admits at most two distinct signed Int32 old phi values from one header, connected by at most eight ordered Add/Sub/Mul stages total. Multiplication requires a nonzero literal; reverse subtraction is allowed. Each path is limited to recursion depth 8, and each slope stage is capped at ±`uint.MaxValue`. Intermediate signed Int32 checks cover actual first, second, penultimate and last input samples; the last input sample is the RHS for the final latch. The source may have at most one exceptional sample and the destination at most two. Exact source IDs and ordered expression identity must match across staged latch transforms; BIR also compares computed prefix samples across the staged latches. Fixed-II retains its existing one-latch rule. For `i=0..4`, initial `k=3`, `k_next=i`, initial `j=1`, and `j_next=2*k+i` before both updates, `k=[3,0,1,2,3]`, `j=[1,6,1,4,7]`; final j latch 10 is outside the footprint and j self distance is 2. `j_next=7-(2*k+i)` exercises reverse subtraction and sign. Companion `q=3*i+1` has `[1,4,7,10,13]`, overlaps `j` at `t=0`, has `q→j` minimum positive distance 2, and no positive `j→q` dependence. A third phi, variable multiplication, zero factor, two-prefix source, signed overflow, reordered old phi or reassociated expression refuses or retains a conservative conflict. Calendar write visibility and retirement remain QA requirements; no runtime claim. Status `SourceReviewed`, QA `Synthetic/NotRun`. [Сценарии C207](../../TEST_TODO.md#c207--fg-03-04-07-11--m13a17--syntheticnotrun).

### C212 · FG-03/04/07/11 · M13/A17 · finite low-mask induction rings

`RamInductionAddress` recognizes the exact signed primary s32 induction value masked by a low literal mask where `mask+1` is a power of two and no greater than bank depth (maximum depth 64). It follows certified SSA transfers and copy chains, then checks signed start, stride, last body value and next value. The ring period and footprint are derived over the finite `MaximumIterations` horizon. Same-phase overlap and directed positive distance are computed for ring pairs and for a ring paired with a proven constant or affine sequence, including up to two exceptional initial visits; `RamWritebackSchedule.RefinePhaseMemoryOrder` removes an order only for proven disjointness, and `AddCarriedBankOrders` adds effect-order edges only when an exact positive distance is returned. Unknown/sparse masks and other sources or headers preserve existing conservative ordering without an invented distance. For `i&3`, trips `t=0..7` repeat every 4, yielding self distance 4; with horizon 4 there is no positive self distance. For primary induction starting at 0 with stride 2, `i & 7` has period 4 and self distance 4 once the horizon exceeds four. With eight trips and depth 8, `q=i` and `r=i&3` overlap at `t=0`, `q→r` has minimum distance 4, and no positive `r→q` dependence. Status `SourceReviewed`; QA `Synthetic/NotRun`; no RTL/runtime claim. [Сценарии C212](../../TEST_TODO.md#c212--fg-03-04-07-11--m13a17--syntheticnotrun).

### C213 · FG-03/04/07/11 · M13/A17 · masked affine induction

`RamInductionAddress` resolves an ordered s32 SSA chain from the primary induction through copies, unary plus, literal Add/Sub/Multiply and a final nonnegative literal mask below bank depth. Both operand orders and reverse subtraction are supported. Resolution is limited to 32 nodes. Each affine stage checks signed first and last body endpoints, and the primary induction checks its next value. The enclosing low-bit cycle supports sparse masks as well as contiguous masks. The calendar uses the finite iteration horizon for same-phase overlap and directed positive distance. For `i=0..7`, `(2*i+1)&5` gives `[1,1,5,5,1,1,5,5]` and self distance 1. `(i+1)&3` to `i&3` has distance 1, with distance 3 in the reverse direction. Unsupported sources, unbound transfers, out-of-range masks or overflowing stages preserve conservative ordering. `RamWritebackSchedule` uses the overlap proof for phase order and the positive distance for carried effect edges. Visibility and retirement remain QA requirements. Status `SourceReviewed`, QA `Synthetic/NotRun`. [Сценарии C213](../../TEST_TODO.md#c213--fg-03-04-07-11--m13a17--syntheticnotrun).

### C192 · FG-03/07 · предел из двух выражений

`TransactionLoopBound.Derive` требует одинаковый ordinal обеих ветвей Add/Sub. `RamControlBinding.ValidatePhysical` проверяет каждую ветвь относительно единственного `BoundInput` и сверяет итоговый максимум с пределом контроллера. Разные входы, переполнение промежуточного узла и неподдержанные физические операции дают отказ. [Сценарии C192](../../TEST_TODO.md#c192--fg-0307--c06--syntheticnotrun).

<a id="c236--fg-04060711--m11m13a17--nested-affine-selection"></a>

### C236 · FG-04/07/11 · M01/M11/M13/A17 · nested affine selection

The standard RAM footprint path accepts up to seven segmented Select nodes. Each predicate permits up to 32 Boolean nodes, including pure Select, Boolean bitwise operations and signed affine comparisons. Equality can hit one visit even when both endpoints are unequal. The calendar partitions at predicate boundaries, checks both independently proved arms and preserves directed order across segments. Existing periodic expression proof handles supported masks around Select. General CFG diamonds and unproved arithmetic retain conservative ordering. FG-06 replay remains blocked on approved target and certificate pins.

For `i=0..7`, `i==4 ? 7 : (i<3 ? 0 : 1)` visits [0,0,0,1,7,1,1,1]. Compare against a constant 7 access to isolate the single hit. Check the reverse predicate, descending induction and boundary crossings independently. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C236 vectors](../../TEST_TODO.md#c236--fg-04060711--m01m11m13a17--syntheticnotrun).

### C238 · FG-07/11 · A12/M13/A17 · composed segmented addresses

The RAM footprint path composes signed Int32 Add, Subtract, Multiply, bitwise operations and masked shifts around independently proved Select arms. The shared proof budget permits 12 operations and 7 segmented Select nodes. Both operands and both arms are resolved in SSA order. Calendar windows intersect on both sides of each dependence. Final cells are checked against the actual bank depth before bit masks or calendar indexing. Unsupported operations and exhausted budgets preserve conservative ordering. FG-06 replay remains blocked on approved target and certificate pins.

For `i=0..7`, let `a=(i & 3) | (i<4 ? 0 : 4)` and `b=(a+1)&7`. At depth 8, `a` visits [0,1,2,3,4,5,6,7] and `b` visits [1,2,3,4,5,6,7,0]. They do not overlap in the same visit. With writes at a and reads at b, the minimum positive RAW distance is 7 and WAR distance is 1. With writes at both addresses, the directed WAW distances are 7 and 1. Check the reverse order, negative intermediates, shifts and invalid final depth independently. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C238 vectors](../../TEST_TODO.md#c238--fg-0711--a12m13a17--syntheticnotrun).

### C239 · FG-04/07/11 · M01/A12/M13/A17 · demanded affine bits

The footprint proof carries observed bits through composed operations and nested Select arms. An affine intermediate can exceed bank depth when the final masked address remains within it. Carry and borrow require a contiguous low-bit demand. Shift counts use five bits and signed right shifts retain the sign dependency. Periodic proof remains bounded and final cells must pass the actual depth check. Unproved shapes retain baseline ordering.

For `i=0..4095`, depth 8, use `n=i<1024 ? 1 : (i<2048 ? 3 : 5)` and `a=(i+n)&7`. The tail within each branch repeats every 8 visits while the unmasked induction spans the full horizon. Check both branch boundaries and compare with `b=(a+1)&7` in both dependence directions. Verify source bit bounds and calendar addresses independently. FG-06 replay still requires approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C239 vectors](../../TEST_TODO.md#c239--fg-040711--m01a12m13a17--syntheticnotrun).

### C240 · FG-04/07/11 · M01/A12/M13/A17 · dynamic product addresses

The existing composed footprint path resolves both operands of a signed Int32 multiply and validates final bank depth. Independent source and transaction bounds must still admit the expression. For `(i<4 ? 1 : 2) * (i==3 ? 3 : 1)` at depth 8 and `i=0..7`, the visits are [1,1,1,3,2,2,2,2]. Compare against a separately proved access to check same-phase overlap and directed dependencies. Unknown operands, exhausted budgets and out-of-depth final addresses retain conservative ordering. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C240 vectors](../../TEST_TODO.md#c240--fg-040711--m01a12m13a17--syntheticnotrun).

### C241 · FG-07/11 · M13/A12/A17 · dependent phi progressions

The RAM address proof follows ordered SSA through unique-predecessor transfers and copies. A dependent transform can use up to four distinct sources and eight arithmetic stages. Each expanded phi tree shares a budget of 256 calls, and each Peel traversal permits 32 steps. Active paths reject cycles and excessive depth. Multiplication requires a nonzero constant operand. Signed Int32 intermediates and the final latch must remain representable. Unsupported or ambiguous transfers retain baseline ordering.

For `i=0..5`, initialize `x=1, y=0` and update simultaneously from old values with `x'=2*i+1, y'=x+3`. Body values are x=[1,1,3,5,7,9], y=[0,4,4,6,8,10]. With depth 8, `y&7` visits [0,4,4,6,0,2]. Check against a second proved address in both directions. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C241 vectors](../../TEST_TODO.md#c241--fg-0711--m13a12a17--syntheticnotrun).

### C242 · FG-04/07/11 · M01/A12/M13/A17 · unary addresses

The composed RAM footprint handles signed Int32 negation and bitwise complement with wrapping scalar semantics. Source and transaction bounds must independently admit the value, and final addresses must fit the actual depth. For `a=(~(i & 7)) & 7` at depth 8 and `i=0..7`, visits are [7,6,5,4,3,2,1,0]. Compare with `b=i&7` in both directions. Unknown shapes and exhausted budgets retain baseline ordering. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C242 vectors](../../TEST_TODO.md#c242--fg-040711--m01a12m13a17--syntheticnotrun).

### C244 · FG-04/07/11 · M01/A12/M13/A17 · aligned secondary induction proof

Source and transaction proofs now share the four-source limit of the C241 RAM phi transform. Each tree is bounded by 256 calls and eight levels. The calendar retains ordered transfers, eight arithmetic stages and the 32-step Peel limit. Unique predecessors, no cycles and signed Int32 representability remain required.

For `i=0..5`, initialize `x=1,y=2,z=3,a=0` and update simultaneously `x'=i+1,y'=i+2,z'=i+3,a'=x+y+z+i`. Body `a` visits [0,6,7,11,15,19]; `a&7` visits [0,6,7,3,7,3] at depth 8. Check both directed distances with a second address. A fifth distinct source and cyclic dependencies retain conservative refusal. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C244 vectors](../../TEST_TODO.md#c244--fg-040711--m01a12m13a17--syntheticnotrun).

### C245 · FG-04/07/11 · M01/A12/M13/A17 · unary dependent phi

The RAM phi transform normalizes unary negation and complement into subtraction from 0 or -1. This includes a unary root. Each unary step consumes one of eight stages. Affine predicate progression evaluates the offset minus operand at all five signed points in Int64 and rejects nonrepresentable results. The existing four-source, 256-call and 32-step Peel limits remain. A negation overflowing at MinValue cannot establish a nonwrapping affine proof.

For `i=0..6`, initialize `y=7` and update `y'=7+(~i)`. The body visits are [7,6,5,4,3,2,1], with final latch 0. Check the addresses against a separately proved companion and both directed distances. Unsupported shapes retain baseline ordering. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C245 vectors](../../TEST_TODO.md#c245--fg-040711--m01a12m13a17--syntheticnotrun).

### C246 · FG-07/11 · A12/M13/A17 · mixed guard windows

The RAM footprint handles Boolean combinations of affine and periodic comparisons in Select guards. Each guard retains its period and affine switch boundaries in absolute trip coordinates. Calendar windows intersect both arms when the guard can alternate, and use the larger period to preserve directed dependencies. Each arm and the guard must have a bounded proof. Unknown operands retain conservative ordering. General CFG diamond writeback still refuses InitiationInterval.

For `i=0..7`, depth 8, `i<5 && (i&1)==0 ? (i&3) : 7` visits [0,7,2,7,0,7,7,7]. Check both sides of the switch at 5 and the alternating guard against a separately proved companion in both directions. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C246 vectors](../../TEST_TODO.md#c246--fg-0711--a12m13a17--syntheticnotrun).

### C249 · FG-07/11 · A12/M13/A17 · wide affine and narrow periodic comparisons

The Select guard proof can compare a signed affine progression with an independently bounded 0..63 address operand in either orientation. Outside the narrow envelope the comparison is constant until the affine value can enter it. Inside the envelope the calendar examines individual visits for a moving progression. A stationary progression uses the narrow operand's calendar window. Unsupported wide operands, out-of-range literals and missing proofs retain baseline ordering. General CFG diamond writeback continues to refuse InitiationInterval.

For `i=0..4095`, `i < ((i&3)+4) ? 0 : 1` selects 0 for the first four visits and 1 thereafter. Check the reversed comparison, descending progression and crossings of both 0 and 64 independently. Both Select arms still require proof and final depth validation. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C249 vectors](../../TEST_TODO.md#c249--fg-0711--a12m13a17--syntheticnotrun).

### C252/C253 · FG-06/07/11 · A12/M11/A17 · balanced paths and bank images

At C252 the earlier straight-line restriction applied to shared, fused and mapped profiles. C266 and C273-C275 extend the checked full-BIR mapping and folded profiles. C252 adds balanced paths for dedicated full-BIR writeback only. A conditional body must reach the unique latch at equal enabled-edge depth on every path. Both alternatives and their canonical phi transfers remain explicit. C253 coalesces mutually exclusive same-offset bank reads into one forwarded whole-bank image, with separate logical BIR accesses and guards.

For a header at offset 0, choice at 1, two arms at 2, join at 3 and latch at 4, the unfused interval is 5. Both arms may read the same bank image at offset 2. Check both branch values and join phi, pending writes, commit and retirement separately. Unequal path lengths, side entry or exit, noncanonical phi transfers and unsupported profiles retain refusal. This extends the C246–C249 address proof scope only at the dedicated writeback entry. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C252/C253 vectors](../../TEST_TODO.md#c252--fg-060711--a12m11a17--syntheticnotrun).

### C254 · FG-07/11 · M13/A17 · balanced body address proofs

The dedicated balanced writeback path passes its verified offsets to RamInductionAddress. Body phases are considered potentially active on every trip. A join phi can reuse an incoming value only when all predecessor edges resolve to the same SSA definition or the same signed Int32 literal. Copies and unique transfers are followed within the existing 32-step bound. The periodic resolver accepts proved body phases and excludes the loop header from the body trip envelope.

For a balanced diamond, let both incoming values of `p` resolve to the same induction `i` (or its copies). At depth 4, over `i=0..7`, write `a=p&3` and read `b=(p+1)&3` after the join. The minimum positive a→b distance is 3 and b→a is 1. Check both branch paths and same-phase disjointness. A join with different SSA origins or unequal constants retains conservative ordering. The proof does not infer path predicates or general CFG support. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C254 vectors](../../TEST_TODO.md#c254--fg-0711--m13a17--syntheticnotrun).

### C255/C257/C258 · FG-07/11 · A12/M13/A17 · bounded split writeback

Dedicated full-BIR writeback supports one direct balanced two-arm split with distinct address phi inputs when join transfers form a complete one-to-one mapping between ordinal and argument identity. C257 traces each linear arm synchronously for up to 32 phases. Unequal lengths and missing or duplicate inputs refuse placement. Nested splits may lack an exact address proof. C258 resolves Boolean phi and Select conditions using the branch witness; unknown conditions conservatively allow both arms. Shared binding, header fusion and mapping keep their prior restrictions.

For preheader 1, header 2, split 3, true arm phases 4→5, false arm phases 6→7, join 8 and latch 9, define address phi `p` from `i&3` on true and `(i+1)&3` on false. The split predicate selects the incoming value. A Boolean phi can guard a subsequent Select. Compare arm reads and the latch write for same-phase overlap and both directed distances. Check missing, duplicate and permuted ordinal mappings and branch conditions that differ from the witnessed split. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C255/C257/C258 vectors](../../TEST_TODO.md#c255c257c258--fg-0711--a12m13a17--syntheticnotrun).

### C259 · FG-06/07/11 · A12/M11/A17 · balanced shared resources

The initial C259 note described shared issue conflicts by ResourceId, instance and cycle. C267 narrows sharing: distinct phases coalesce only when they use the same retained `unit.Id` and equal offset in unfused full-BIR; existing shared allocation, PC one-hot, lane and unit are retained, and a different retained unit on that same lane/offset raises ProfileLimit. Missing exact bank address refinement still preserves conservative order and remains a separate condition. C266 candidate mapping covers balanced equal-length paths; at C267 linear-only restrictions remained on folded-header and older shared-only entry points. C273-C275 extend the checked folded full-BIR path. C268 ordinary v4/v5 paths run internal `BindIssues`; `Encode` runs only for optional mapping export, and the internal guard is not serialized in Row. FG-06 replay remains blocked pending approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C259 vectors](../../TEST_TODO.md#c259--fg-060711--a12m11a17--syntheticnotrun) and [C267/C268 vectors](../../TEST_TODO.md#c267c268--fg-060711--a12m11a17--syntheticnotrun).

### C260 · FG-07/11 · A12/M13/A17 · split-arm activity in memory distances

The RAM footprint records split-arm activity guards for traced linear arms. VisitDistance includes producer activity when recording a write and consumer activity when checking a read. It intersects local Select activity with the split activity and stops calendar windows at either guard boundary. This preserves unconditional and branch-specific same-phase ordering. Unknown activity retains conservative dependencies.

For `i=0..7`, let P write address 0 at the latch when `(i & 3)==0`. Let Q read address 0 in a split arm active when `(i&3)==1`. The nearest P→Q positive distance is 1 and Q→P is 3. Check both split-arm orientations, short horizons and boundary visits. Required common memory and control edges stay in the graph. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C260 vectors](../../TEST_TODO.md#c260--fg-0711--a12m13a17--syntheticnotrun).

### C261 · FG-07/11 · A12/M13/A17 · nested split phi activity

At a balanced join, the RAM proof intersects branch facts shared by every incoming path. A two-input phi may select different SSA origins only when predecessor paths prove opposite outcomes of the same split. Nested joins keep only common facts. The resulting activity predicate is intersected with local access guards and nested Select activity. Unknown path facts keep conservative overlap and dependence ordering. Required common memory and control edges stay in the schedule.

Check a nested balanced diamond where both inner arms feed a phi, and an outer arm feeds a later two-input join. Compare a latch write against a read active only on one inner path in both directions. Verify joins with same-origin values, missing edges, more than two inputs, unrelated branch facts and nested path merges. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C261 vectors](../../TEST_TODO.md#c261--fg-0711--a12m13a17--syntheticnotrun).

### C263 · FG-07/11 · A12/M13/A17 · multiway phi reconstruction

Balanced joins can reconstruct a phi from up to eight incoming edges. The resolver recursively partitions the current subset only when one shared branch decision separates every edge in that subset into nonempty true and false groups. Leaves retain their actual transfer. Address splits share the seven-Select budget with expression nodes. Each Boolean proof shares 32 steps across its recursive inputs. Phase activity intersects mandatory branch outcomes with proven local guards. Unbalanced paths or invalid phi slot mappings reject the schedule. Unknown decisions and over-budget trees keep conservative dependencies. Common-origin joins need no split tree.

Check a three-way join assembled from nested binary splits with distinct addresses on each leaf and a Boolean phi selecting the same tree. Verify all leaves, activity, cells and directed distances. A candidate split that divides only some current leaves must be skipped. Test the eight-edge limit, over-limit ninth edge, incomplete input set, mismatched ordinals and unknown leaf proofs. FG-06 replay remains blocked on approved target and certificate pins. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C263 vectors](../../TEST_TODO.md#c263--fg-0711--a12m13a17--syntheticnotrun).

### C266 v1 · FG-07/11 · A12/M13/A17 · Proposed candidate mapping

The dedicated full-BIR candidate mapping accepts a single latch with balanced equal-length paths and no staged ports. Dedicated rows use memory-mapping/v1. Combinational shared rows use /v2. Each logical BIR access keeps its own row. The schedule retains its guard. Each bank has one forwarded image per occupied enabled cycle. C267 allows same-unit issues from distinct phases to share that physical issue only for equal retained `unit.Id` and offset. C268 checks ordinary v4/v5 through internal `BindIssues` without adding CLI mapping fields; `Encode` runs only for optional mapping export, and its serialized Row does not contain the internal guard. The minimum phase for each bank/cycle owns the image ID, including when source-origin metadata is unavailable. Replay checks certificate, lowered HWIR and mapping hashes. At C266 folded-header behavior stayed as it was. C273-C275 extend the checked folded full-BIR profile. Target pins and external replay inputs are still missing, so status remains Proposed and no integration is claimed.

Check both dedicated/shared candidate formats, per-access identity, same-unit equal-offset coalescing, minimum-phase image ownership, unavailable source origin, request/snapshot/BIR/allocation pins and replay mismatch refusal. Unequal branches and staged ports refuse. [C266 v1/C267/C268](../../TEST_TODO.md#c266-v1--fg-0711--a12m11a17--proposed-syntheticnotrun).

### C272 · FG-07/11 · A12/M13/A17 · Boolean SSA equality predicates

`==` and `!=` now compare two independently proved Boolean SSA conditions. Inputs can resolve through nested Select and phi trees; polarity is preserved, predicate windows are intersected, and the shared condition proof remains bounded to 32 steps. Unknown or over-budget inputs keep conservative dependencies. Common required control and memory edges remain.

Check nested Select/phi Boolean values under both `==` and `!=`, with operand reversal and negation. Verify window ends and periods intersect from both operands, include exactly 32 proof steps and reject/retain conservative order beyond budget or for unknown leaves. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C272 vectors](../../TEST_TODO.md#c272--fg-0711--a12m13a17--syntheticnotrun).

### C273-C275 · FG-07/11 · A12/M11/M13/A17 · balanced folded paths

The earlier linear-only folded restriction is superseded for the checked full-BIR profile. C273 uses periodic offsets for equal-length balanced body paths and folds only the header into the latch edge. The unique latch, pure header, latch-only writes and no staged ports remain required. Shared issues at the same offset must retain the same unit.Id and physical lane. C274 checks complete HWIR phi mux chains against actual predecessor identities and maps banks using the same balanced offsets. C275 uses the same loop admission in folded search. Unequal paths, side entries, unsupported transfers and conflicting units retain refusal. Status SourceReviewed, QA Synthetic/NotRun. [C273-C275 vectors](../../TEST_TODO.md#c273-c275--fg-050711--a04a05a12m11m13a17--syntheticnotrun).

### C277 · FG-07/11 · A12/A17 · sampled folded header input

The folded header proof may use the exact BoundInput sampled into cw_arg_n at transaction entry. The HWIR translation checks the input register sample mux, type, clock, enable and reset against the latch control. Pure negate, ones complement, multiply and shifts join the existing scalar header operations within the 16-operation proof. The header must remain effect-free with a checked comparison and no shared header issue. Other inputs, live ports, unsupported register shapes and effects retain refusal. Status SourceReviewed, QA Synthetic/NotRun. [C277 vectors](../../TEST_TODO.md#c277--fg-0711--a12a17--syntheticnotrun).

### C279 · FG-07/11 · A12/M13 · periodic Boolean composition

The periodic guard proof now follows Boolean Select, bitwise AND/OR/XOR and equality or inequality of independently proved Boolean SSA operands. Both operands share the remaining node budget and preserve polarity and period. Numeric comparison proof remains separate. Unknown values or exhausted work retain conservative address dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C279 vectors](../../TEST_TODO.md#c279--fg-0711--a12m13--syntheticnotrun).

### C281 · FG-07/11 · A12/M13 · periodic SSA joins

The periodic resolver follows Boolean and signed Int32 phi joins with two to eight incoming values when the existing split proof partitions every current subset. Boolean conditions select the corresponding periodic values. Negation and complement propagate demanded bits through the suffix, including a masked suffix ending at the induction header. Shared node and period limits remain. Unknown conditions, incomplete joins and unsupported values retain conservative dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C281 vectors](../../TEST_TODO.md#c281--fg-0711--a12m13--syntheticnotrun).

### C283 · FG-07/11 · A12/M13 · periodic signed predicates

The periodic fallback samples a Boolean guard in its two-value domain. Its signed operands may lie outside the bank depth. This applies to local and arm activity, Select and phi conditions. For example, ((i & 255) ^ 128) < 100 is a signed comparison of a periodic value. The resulting address must still fit the bank depth. Shared node, sample and period limits remain. Boolean and phi recursion rejects depth 32 or greater. Unknown or over-budget proofs retain conservative dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C283 vectors](../../TEST_TODO.md#c283--fg-0711--a12m13--syntheticnotrun).

### C285 · FG-07/11 · A12/M13 · signed periodic and affine comparisons

The calendar compares a full signed periodic SSA value with a proved affine progression in either operand orientation. For example, ((i & 255) ^ 128) < i can be evaluated on a long loop without requiring the periodic operand to fit the bank depth. The exact prefix and periodic samples are retained. Threshold windows stop when the affine value can cross the sampled envelope, and conservatively use single-trip windows inside it. The comparison result still guards a separately bounded address. Unknown progressions, unsupported periods and exhausted budgets retain conservative dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C285 vectors](../../TEST_TODO.md#c285--fg-0711--a12m13--syntheticnotrun).

### C286/C288 · FG-07/11 · A12/M13 · bit demands and sampled comparison leaves

C286 propagates observed bits through bitwise operations and literal shifts. Shift counts need only their low five bits. Arithmetic right shifts retain sign replication, and negation retains lower borrow bits. For ((select ? x : y) >> 5) & 3 the selected source bits are 5 and 6. Dynamic shifts retain conservative demands.

C288 permits a sampled numeric comparison leaf inside a compound affine condition. For i < 3000 && ((i & 255) < ((i >> 2) & 255)), the affine threshold remains a separate window. The periodic comparison uses bounded samples and retains its polarity. Unknown operands and exhausted proof budgets retain conservative dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C286/C288 vectors](../../TEST_TODO.md#c286c288--fg-0711--a12m13--syntheticnotrun).

### C289 · FG-07/11 · A12/M13 · segmented logical right shift

The address proof recognizes a logical right shift only through the exact 32-bit reinterpret, unsigned shift and reinterpret back to signed Int32. The defining orders and count mask remain checked. Segmented inputs can then preserve logical shift semantics, including ((i < 3000 ? -1 : 0) >>> 30). The result still requires final bank bounds. Unsupported conversions, unknown counts or exhausted proof budgets retain conservative ordering. Status SourceReviewed, QA Synthetic/NotRun. [C289 vectors](../../TEST_TODO.md#c289--fg-0711--a12m13--syntheticnotrun).

### C291 · FG-07/11 · A12/M13 · segmented comparison operands

The calendar can compare segmented signed operands using their proved values and window boundaries. TryCompositeComparison shares PredicateBudget across numeric comparisons in one Boolean SSA tree, including nested Select and bitwise predicates. For example, ((i < 3000 ? -1 : 0) >>> 30) == 3 preserves the logical shift and threshold. All comparisons share seven selects, twelve operations and 32 Boolean steps. Internal arm predicates may use existing affine and periodic proofs without reopening segmented comparison recursively. The compared values must fit the supported tree proof. The final RAM address still requires bank bounds. Unknown operands, unsupported casts and exhausted budgets retain conservative dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C291 vectors](../../TEST_TODO.md#c291--fg-0711--a12m13--syntheticnotrun).

### C292/C294-C297 · FG-07/11 · A12/M13 · same-phase disjointness

RamInductionAddress.GuardsDisjoint refines same-phase overlap using validated Boolean SSA guards and signed s32 Select address trees. The shared resolver is limited to 64 SSA visits and six opaque Boolean atoms. C294 assigns consistent three-way outcomes to each exact comparison operand pair for ==, !=, <, <=, > and >=, including reversed operands and identical SSA operands. Different pairs remain independent. C295 decodes signed/unsigned 8/16/32/64-bit literals and correlates repeated thresholds for one SSA value. C296 splits address Selects under their proved Boolean conditions, with at most seven split visits. Each jointly active leaf pair must prove distinct addresses. One example uses constants, as in x ? 1 : 2 against x ? 2 : 1. C297 reuses exact SSA comparisons from the guard proof when proving leaves different, for example x != y for those address leaves, or x < 8 against x and 12. Unproved separation, unsupported shapes and exhausted budgets retain conservative overlap. The proof is phase-local and does not remove loop-carried edges or infer distances. Status SourceReviewed, QA Synthetic/NotRun. [C292-C297 vectors](../../TEST_TODO.md#c292-c297--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C298 · FG-07/11 · A12/M13 · low-bit address separation

The same-phase resolver compares up to the six low bits needed for a bank of at most 64 cells. For each bit, TryBit builds assignment masks from the shared phase-local SSA values, so repeated uses remain correlated. It handles signed s32 Copy, UnaryPlus, OnesComplement, Select, literal-count shifts, bitwise AND/OR/XOR, Add and Subtract, including carry/borrow propagation through lower bits. The shared bit proof allows 256 evaluations and recursive depth below 32. For i & 7 versus (i + 1) & 7, no jointly active assignment has equal low six bits. Unsupported shapes, unknown or over-budget proofs retain conservative overlap. This same-phase proof does not alter loop-carried ordering or establish distances. Status SourceReviewed, QA Synthetic/NotRun. [C298 vectors](../../TEST_TODO.md#c298--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C299 · FG-07/11 · A12/M13 · multiply and negation bits

TryBit now proves the low six bits of signed Int32 multiplication by adding shifted partial rows modulo the observed bit width. Negate follows two's-complement carry. AND and OR can prune a bit when one input fixes its result. For ((i * 3) & 7) and ((i * 3 + 2) & 7), every shared assignment differs in a bank-relevant bit. The shared 256-evaluation limit and recursion depth below 32 remain. Unknown, unsupported or over-budget expressions keep conservative overlap. This is same-phase only and does not infer distances. Status SourceReviewed, QA Synthetic/NotRun. [C299 vectors](../../TEST_TODO.md#c299--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C301 · FG-07/11 · A12/M13 · 32-bit reinterpret and dynamic shifts

Signed and unsigned 32-bit nodes are followed through reinterpret conversions. Dynamic shift counts use their five low bits, partitioned through the same shared Boolean atoms. Negative counts use the C# masked count; 0 and 32 are both zero. Arithmetic right shift retains sign propagation and logical right shift uses zero fill. The proof still compares only the six low address bits and remains limited to 256 evaluations and depth below 32. Unsupported or exhausted proofs keep conservative overlap. No inter-iteration dependency change. Status SourceReviewed, QA Synthetic/NotRun. [C301 vectors](../../TEST_TODO.md#c301--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C302 · FG-07/11 · A12/M13 · guard-filtered low-bit collisions

Address bit comparison now filters candidate equalities through the exact feasible assignments established by the guard resolver. Check x == 2 with ((x + 1) & 7) versus 2, and x == y with (x & 7) versus ((y + 1) & 7). The proof removes only assignments where a corresponding low bit differs. If the low six bits all agree on any feasible assignment, overlap remains possible. Matching low bits do not prove complete Int32 address equality. The proof stays within the 256 bit-evaluation and depth-below-32 limits and only refines same-phase overlap. Unsupported cases preserve conservative ordering. Status SourceReviewed, QA Synthetic/NotRun. [C302 vectors](../../TEST_TODO.md#c302--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C307 · FG-07/11 · A12/M13 · strict comparison chains

StrictChain propagates existing three-way comparison rows across a shared intermediate SSA value. For x < y and y <= z, the proof excludes x == z and disallows comparison outcomes inconsistent with the strict path. Two non-strict links, x <= y and y <= z, still permit x == y == z and therefore cannot establish disjointness. The resolver reuses existing relation atoms and budgets. Unknown, unsupported or over-budget chains keep conservative overlap. This remains a same-phase proof and does not infer distances. Status SourceReviewed, QA Synthetic/NotRun. [C307 vectors](../../TEST_TODO.md#c307--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C311 · FG-07/11 · A12/M13 · per-parent guard proofs

RamInductionAddress evaluates guard disjointness independently for every exact incoming parent of a balanced join with two to eight complete transfers. Each resolver can read signed/unsigned constants attached to that parent edge and applies the same phase-local Boolean proof. The result is disjoint only when every parent proves it. A missing edge, nonconstant unresolved incoming value or any parent with possible overlap preserves the conservative result. This proof applies only within the same phase and does not infer a cross-iteration distance. Status SourceReviewed, QA Synthetic/NotRun. [C309/C311 vectors](../../TEST_TODO.md#c309c311--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C312 · FG-07/11 · A12/M13 · secondary phi invariant and reset

RamInductionAddress and the Roslyn bounded progression proof handle identity-preserved secondary header phis and constant reseeds. The first body sample remains the pre-latch seed, while later samples use the reset value. Any incomplete or inconsistent latch path preserves conservative scheduling and distance checks. Status SourceReviewed, QA Synthetic/NotRun.

### C313 · FG-07/11 · A12/M13 · forwarded parent constants through identity copies

The per-parent guard resolver now follows a bounded chain of same-phase `Copy` and `UnaryPlus` values from an exact incoming edge to a typed constant. Any other operation, missing definition, order mismatch or chain longer than sixteen values remains opaque and preserves conservative overlap. This changes only same-phase guard exclusion and does not infer a loop-carried distance. Status SourceReviewed, QA Synthetic/NotRun.

### C318 · FG-07/11 · M13 · bounded BIR division cells

The calendar receives the same finite division cell set used by source analysis after the BIR address tree is reconstructed. It removes no loop-carried dependency and changes no port or commit rule. Unsupported or zero-divisor pairs preserve conservative scheduling. Status SourceReviewed, QA Synthetic/NotRun.

### C319 · FG-07/11 · M13 · bounded BIR shift cells

The calendar receives bounded shift-derived cells from the same reconstructed BIR expression tree. This refines address overlap only and does not change loop-carried edges, port reservations or commit timing. Status SourceReviewed, QA Synthetic/NotRun.


### C357 · FG-07 · C11 · finite shift counts

Direct Int32 constant shift counts are masked with 31 in source finite-cell transfer and independent BIR address proof. Negative, 64 and Int32.MinValue counts follow C# masking. Source captures do not guarantee retention of these facts. Ordinary address 64 remains outside the 0..63 cell profile and must never be treated as address 0. Unknown values retain conservative behavior. RAM bank and calendar timing remain unchanged. SourceReviewed, Synthetic/NotRun.


### C358 · FG-04/07 · M01/C11

CountCells tracks possible low-five-bit shift counts through locals, flow captures, conditional expressions and supported arithmetic. Unknown counts retain all residues. Ordinary address cells remain bounded separately. SourceReviewed, Synthetic/NotRun.


### C359 · FG-04 · M04

OwnedConstantLookup bounds dynamic shifts by enumerating masked count residues for 32/64-bit types within the shared budget. Left shift rejects wrap and out-of-bank intervals; right shift follows signed or logical semantics. SourceReviewed, Synthetic/NotRun.


### C360 · FG-04/07 · M01/C11

BIR TryBoundedSelection reduces only shift-count operands modulo 32 through supported operations. Address and data operands retain full bounds. Unsupported operations and exhausted budgets retain fallback. SourceReviewed, Synthetic/NotRun.


### C361 · FG-04/06/07/11 · M01/A08/M13/C11

BIR records per-arm cells for one exact local Select predicate and block. TransactionAddressRange.IntersectsInPhase feeds NeedsForwarding through the existing ordering path. Only disjoint matching arms remove same-phase intersections. Search and proof budgets are bounded; no binding crosses predecessor edges or loop recurrences. FG-06 target pins remain missing for qualification. SourceReviewed, Synthetic/NotRun.


### C362 · FG-04/07 · M01/C11

UpdatedCounts transfers low-five-bit residues after admitted local increments, decrements and compound updates. CombineCounts handles both pure binary expressions and compound assignments, including 32-bit left shifts. Addition, subtraction, multiplication, bitwise operations and left shift use bounded residue products. Unsupported updates retain unknown counts. Full address cells remain separate. SourceReviewed, Synthetic/NotRun.


### C364 · FG-02/04/10 · T01/T13/M01

IsSafeCheckedNarrowUpdate proves checked 8/16-bit storage updates before scalar truncation or byte-bank commit. Arithmetic right shift is safe for any count. Unsigned right shift and AND admit dynamic Int32 RHS for unsigned storage. For signed logical right shift the masked constant must be zero or at least 25 for sbyte and 17 for short. Left shift permits only a zero masked count. Other accepted constants must preserve the storage range. SourceReviewed, Synthetic/NotRun.


### C367 · FG-04/07 · M01/C11

RoslynMemoryIndexDataflow records bounded stable Boolean diamond captures. Loop handling admits only stable parameters. Unknown or unstable selectors retain the union. SourceReviewed, Synthetic/NotRun.


### C368 · FG-04/06/07/11 · M01/A08/M13/C11

BIR records immutable address partitions for one to three local predicate roots. Same-block compatible assignments are compared in IntersectsInPhase. Unknown or over-budget cases retain overlap. SourceReviewed, Synthetic/NotRun.


### C369 · FG-06/11 · A08/M13

Scheduled RAM ports use proved sparse cell unions for read defaults and fixed-cell lanes. Unknown ranges retain the full bank. Timing and guards remain unchanged. SourceReviewed, Synthetic/NotRun.


### C371 · FG-04/07/11 · M01/C11/M13

SelectorRoot normalizes typed Argument ordinals, Copy, LogicalNot and Boolean equality, inequality or XOR with constants. Other values retain exact SSA identity. Local SSA bindings remain block-scoped. C372 separately follows latched argument roots through complete forward diamonds. SourceReviewed, Synthetic/NotRun.


### C372 · FG-04/07/11 · C11/M01/M13

SelectorRoot and forward-diamond reconstruction carry latched argument identity across complete phi predecessors. Local SSA selectors remain block-scoped. Incomplete diamonds or exhausted budgets retain conservative proof. SourceReviewed, Synthetic/NotRun.


### C373 · FG-04/06/07/11 · A08/M01/M13

TransactionGuard flows through TransactionMemoryVersions to NeedsForwarding. Only simultaneously enabled write/read cells constrain same-phase overlap. Full ranges remain for storage. Canonical dependency graph and WAR/WAW remain unchanged. SourceReviewed, Synthetic/NotRun.


### C375 · FG-04/07/11 · C11/M13

Periodic address proofs retain UInt32 identity across supported shifts and composed operations. The path checks operand types, bounded SSA traversal, progression/sample limits and final bank depth. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C376 · FG-04/07/11 · C11/M13

Periodic comparisons distinguish s32 and u32 and use signed or unsigned comparison semantics. Mixed word types retain refusal. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C377 · FG-04/07/11 · C11/M13

WordType and TryReadWordConstant preserve exact 32-bit signed/unsigned identity through composed operations and reinterpretation. Footprint derivation validates the resulting tree and final depth. TryReadWordConstant is capped at 32 steps, WordType at 64 steps, and TryResolveProgression at 256 SSA resolution nodes. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C378 · FG-04/07/11 · C11/M13/A17

TryUnsignedWindows handles affine progressions reinterpreted as UInt32 by splitting at each operand zero crossing and the signed-difference crossing. TryOperand traversal is bounded to 32 steps. TryReadWordConstant has a separate 32-step bound, WordType has a 64-step bound, and TryResolveProgression is capped at 256 SSA resolution nodes. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C379 · FG-04/07/11 · C11/M13/A17

TryUnsignedWindows supports affine-versus-periodic comparisons in either operand order and affine-versus-affine comparisons. It splits at zero and at crossings against periodic tail samples, preserves the first three visits, and uses periods up to MaximumRingPeriod (1024). Unknown profiles fall back to bounded composite comparison or conservative refusal. Same-phase and carried scheduling remain candidate evidence only. SourceReviewed, Synthetic/NotRun.


### C380 · FG-04/07/11 · C11/M13/A17

TryNarrowWord traces ordered Copy/phase transfers to a typed 8/16-bit Truncate followed by matching SignExtend or ZeroExtend to 32 bits. It preserves low-bit demand and adds the narrow sign bit when observed high bits can depend on it. Traversal is bounded to 16 links and rejects order/type disagreement. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C381 · FG-04/07/11 · C11/M13/A17

ComparisonWindows and MixedWindows serve signed and unsigned mixed comparisons. The proof splits where the affine operand crosses zero or a periodic tail sample, then evaluates each residue within the resulting windows. Both operand orders are supported. Directed distance calculation keeps its existing semantics. Unknown comparisons retain bounded composite fallback or conservative refusal. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C382 · FG-04/07/11 · C11/M13/A12/A17

Periodic recurrence analysis closes over at most eight coupled header arguments and uses same-old-state latch updates. After three prefix visits it accepts a power-of-two period up to 1024 only if all relevant state bits repeat. A complete finite trace of at most 1027 visits also suffices. Compilation is bounded to 128 recurrence expression nodes, depth below 32, and caller sample budget. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C383 · FG-04 · M01/M04

OwnedConstantLookup correlates paired shift expressions under the same stable Boolean selector, aligns inverted branches, and proves both branch ranges with TryShiftRange. Widths are 32/64 bits with at most 32/64 count residues per range. Left-shift wrap and out-of-type-range results are rejected. Overall proof budget 2048, with one independent fallback pass of 2048 after correlated exhaustion. SourceReviewed, Synthetic/NotRun.


### C384 · FG-04/07/11 · C11/M13/A12/A17

Periodic recurrence compilation follows Select and PhiSplit only when predicates and branches resolve from the same recurrence snapshot. It requires pure typed branches and checks the full 32-bit recurrence state for cycle detection when predicates participate. Narrow truncation and matching extension remain supported. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C385 · FG-04/07/11 · C11/M13/A12/A17

Boolean header phi requires a direct Boolean constant seed 0 or 1. Its latch update resolves through a same-snapshot predicate. Boolean state can drive guards, Select, equality and updates but cannot be an address word. Predicate recurrences compare full 32-bit word state with Boolean state. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C386 · FG-04/07/11 · C11/M13/A12/A17

Signed or unsigned word recurrence seeds may be literals or closed preheader expressions compiled with the same type, order and 128-node budget. The seed is evaluated once before latch iteration. Missing preheader definitions or invalid types refuse. Boolean seeds remain direct constants. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C387 · FG-04/07/11 · C11/M13/A12/A17

Цикл из нескольких связанных `phi` может иметь любой период от 1 до 1024. Первые три посещения обрабатываются отдельно. Длинный хвост требует совпадения всех значимых битов состояния с началом хвоста. До 1027 посещений достаточно полной последовательности. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C388 · FG-04/07/11 · C11/M13/A12/A17

`SampleIndex` использует остаток от деления после префикса. `CombinePeriods` вычисляет НОК для ветвей `Select`, сдвига, сравнения и Boolean-выражений. Значение 1025 отмечает превышение лимита таблицы и не используется как период повторения. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C389 · FG-04/07/11 · C11/M13/A12/A17

`Footprint` проверяет границы итоговой ячейки и учитывает активность обращения. `TryVisitDistance` пересекает окна адресов и предикатов. Для одного обращения сверх лимита допустим полный просмотр окна до 1024 посещений. Без доказательства сохраняется консервативный порядок. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C390 · FG-04/07/11 · C11/M13/A12/A17

Для периодов p и q с НОК больше 1024 `WindowDistance` группирует активные ячейки по остаткам от деления на НОД. При длине окна больше p + 2q для совпадения достаточно полного общего цикла. Для положительного расстояния требуется ещё НОД посещений, иначе используется анализ неполного окна. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C391 · FG-04/07/11 · C11/M13/A12/A17

При большом НОК и неполном общем цикле `PartialWindowDistance` объединяет только достижимые повороты последовательности потребителя. Каждый сгруппированный блок из p посещений оставляет q посещений на поиск следующего потребителя. Прямой просмотр первых q и последних p + q посещений сохраняет зависимости между окнами. Окно длиной до p + 2q просматривается целиком. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C392 · FG-04/07/11 · C11/M13/A12/A17

`ObservablePeriod` сокращает период до наименьшего делителя, для которого совпадают наблюдаемые биты на всём доказанном цикле. После преобразований проверяются все слова готовой таблицы. Совпадения нескольких первых адресов недостаточно. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.

## C393–C404 · FG-04/07/11 · Core Roslyn и Scheduling

Редактор Codex Core. HEAD `755bfe426337c221aaf74ecb1955d09de6537384` и локальные C393–C404. SourceReviewed. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Для full-BIR A12/A17 сохраняется CandidateOnly.

Для штатной транзакции `RamLoopBound.TripCapacity(phases)` ограничивает число итераций величиной `floor(65535 / phases) − 1`. При четырёх фазах это 16382 итерации. Предел 65536 относится к внутреннему анализу. Прежние сценарии с большими горизонтами проверяют только алгоритм на синтетических входах. Они не подтверждают допуск транзакции.

Адреса, условия и восстановление состояния описаны в [фазе 02](02-control-memory.md).

### C396 · FG-04/07/11 · C11/M13/A12/A17 · Окна одного банка

`Footprint` проверяет итоговые ячейки и активность. `TryVisitDistance` вычисляет НОК в `Int64`. Для окон с периодом больше 1024 бюджет одного обращения равен 262144, пары — 524288. При исчерпании бюджета сохраняется возможное пересечение в той же итерации и базовый порядок между итерациями. Банк ограничен 64 ячейками.

### C397 · FG-04/07/11 · C11/M13/A12/A17 · Обратный просмотр неполного цикла

При неполном общем цикле с p ≤ 1024 и q > 1024 `PartialWindowDistance` меняет роли обращений и направление времени. Расстояние сохраняется. При длине больше q + 2p и НОК больше 1024 массивы поворотов используют p элементов. Первые q + p и последние p посещений просматриваются в прямом порядке для связей с соседними окнами.

### C398 · FG-04/07/11 · C11/M13/A12/A17 · Полные циклы с большим НОД

`WindowDistance` обходит классы остатков по НОД по очереди. Для каждой ячейки сохраняются последний производитель и первый потребитель в двух массивах по 64 позиции. При совпадении остатков положительное расстояние учитывает переход через границу. Условия полного цикла сохраняются, включая дополнительные НОД посещений для переноса.

### C399 · FG-04/07/11 · C11/M13/A12/A17 · Скользящее окно для двух длинных периодов

Для неполного общего цикла `PartialWindowDistance` использует меньший период q потребителя. При необходимости меняет роли обращений и обращает время, сохраняя положительное расстояние. Для каждого остатка по НОД маска хранит ячейки, достижимые за целые блоки производителя. Счётчик ячейки учитывает повторные обращения. Два рабочих массива `ulong` и `byte` растут до ближайшей степени двойки по меньшему периоду. Начало и конец окна проверяются отдельно для связей с соседними окнами.

### C401 · FG-04/07/11 · C11/M13/A12/A17 · Активные ячейки банка

Для окна после префикса `Footprint` сравнивает стоимость прямого просмотра с p + 2q, где p — период адреса, q — период активности. Если прямой просмотр требует больше 1024 посещений и дороже, `TryGuardedCells` проходит последовательность остатков с шагом −p по модулю q. Каждая ячейка проходит проверку глубины даже при выключенном доступе. В маску входят только ячейки с разрешённым посещением до конца окна.

### C402 · FG-04/07/11 · C11/M13/A12/A17 · Конфликт в одной итерации

В `TryVisitDistance` P обозначает НОК двух адресных периодов, Q — НОК двух периодов активности. Если длина окна и больший из периодов обращений превышают 1024, а P + 2Q меньше обоих значений, `TryGuardedCells` проверяет совпадение адресов при одновременной активности. Неизвестный предикат сам по себе не исключает обращение.

### C403 · FG-04/07/11 · C11/M13/A12/A17 · Минимальное положительное расстояние

При тех же условиях `TryShortGuardedDistance` один раз проверяет расстояния от 1 до 64 до уже найденного кандидата. Для каждого расстояния пересекаются окна производителя и сдвинутые окна потребителя по всему горизонту. Бюджет равен меньшему из числа итераций и половины оставшегося бюджета пары. Если поиск не доказал минимум, продолжается общий расчёт. Число 64 не подставляется как расстояние.

### C404 · FG-04/07/11 · C11/M13/A12/A17 · Повторное чтение

Для обратного просмотра и обхода по классам остатков календарь запрашивает посещения в произвольном порядке. Восстановление блока из полного снимка описано в [фазе 02](02-control-memory.md).

## C424–C431 · FG-04/06/07/11 · M01/M11/M13/A12/A17

C424–C427 ограничивают множество возможных ячеек по известным битам адреса. C430 сохраняет связь между шестью младшими битами при объединении ветвей. Например, для банка глубиной 4 множества `{1, 2}` и `{0, 3}` не пересекаются. При глубине 3 последнее множество содержит недопустимый индекс, поэтому доказательство неприменимо. При неизвестных старших битах или превышении бюджета сохраняется консервативная оценка. Подробности приведены в [фазе 02](02-control-memory.md).

C428 проверяет исходный порядок операций банка при неизвестном межитерационном расстоянии. C429 исключает совпадение двух адресов в одной фазе, если хотя бы один бит общего слова SSA копируется в один адрес и инвертируется в другом. Это сохраняет межитерационные зависимости, обязательные чтения и единственный образ банка с учётом ожидающей записи на каждом занятом смещении. Для FG-06 отсутствуют целевые pins, full-BIR остаётся CandidateOnly. [Сценарии QA](../../TEST_TODO.md#cw-functional-gap-acceptance).

C431 сопоставляет активные строки двух таблиц адресов внутри одного блока. Даже при совпадении множеств ячеек можно исключить передачу данных от записи к чтению, если при каждом общем наборе условий адреса различаются. Между итерациями значения условий могут измениться.

### C432–C433 · FG-11 · M13

При восстановлении условий `phi` длины двух ветвей могут отличаться. Сравнение адресов и решение о передаче данных остаются в одном блоке. Переход через границу блока допустим для идентификации зафиксированного логического входа. Межитерационные зависимости и физическое размещение банков сохраняются. [Границы анализа](02-control-memory.md).

### C434–C436 · FG-11 · M13

Для адресов `a ? (b ? 0 : 1) : 2` и `a ? (b ? 1 : 0) : 3` множества ячеек пересекаются. В одной фазе при общих зафиксированных параметрах каждая согласованная пара строк указывает на разные ячейки. Если второй адрес при `a && b` также равен нулю, такое исключение невозможно. Учитываются до трёх селекторов в таблице и до восьми входов слияния. Доказательство не переносится между итерациями. Статус SourceReviewed, примеры Synthetic, проверки NotRun.

### C437–C440 · FG-11 · M13

Пусть запись обращается к `(a & b) ? 1 : 0`, а чтение к `(a | b) ? 0 : 1`. При разных входах адреса совпадают. Если запись разрешена только при `a == b`, совместно активные обращения всегда различаются. Для этого вывода C439 сопоставляет разные формулы над общими входами. C440 позволяет получить те же условия через последовательные полные слияния CFG. Вывод действует в одном блоке и не ослабляет межитерационные зависимости. Пример Synthetic, проверки NotRun.

C441 использует общую проверку `FillModels` для одной и двух таблиц. Число физических портов и организация банков сохраняются. Набор ячеек сужается только при решении о передаче данных между конкретными обращениями в одном блоке.

### C442–C445 · FG-11 · M13

Проверка строк объединяет пороги только при совпадении номера исходного параметра, ширины и знаковости. В `AllowsEdge` условие пути может исключить вход адресного phi при доказанном противоречии с выполнимой строкой. Для невозможной строки сохраняется объединение входов, чтобы не выводить фиктивную ячейку. При нехватке места для четвёртого условия оно не исключает путь. Физическое размещение банков и межитерационный порядок не меняются. Статус SourceReviewed, примеры Synthetic, проверки NotRun.

C446 повторно использует `BindRow` для входов phi и вложенных `Select`. Если для внутреннего сравнения не хватило отдельного столбца, его результат может следовать из внешнего условия. Ограничения на размер таблицы, число физических портов и область действия доказательства сохраняются.

### C447–C450 · FG-11 · M13

При наличии парного сравнения `TransactionAtom.FeasibleRelations` разбирает до трёх условий над максимум шестью числовыми параметрами. Для каждого набора истинности ограничения разностей переводятся в нижние границы рангов. Строгое сравнение добавляет единицу, равенство задаёт две границы, неравенство допускает два порядка. Вычисления ведутся в `Int128`. Выход за верхнюю границу или цикл с положительной суммой исключает выбранный порядок. Для признания строки невозможной нужно исключить все допустимые порядки.

Например, `x < y`, `y < z` и `z <= x` одновременно невыполнимы. При независимом третьем сравнении такой вывод не следует. Непредставленные условия не исключают обращения. Профиль ограничен одной транзакцией и не добавляет физических банков. Статус SourceReviewed, примеры Synthetic, проверки NotRun.

### C451–C455 · FG-11 · M13

`TransactionAtom.ProjectCells` вычисляет множество ячеек по ограничениям на параметры. Для трёх условий `0 <= x`, `x < y`, `y <= 8` следует диапазон `x` от 0 до 7. Восходящий и обратный порядок адресации проверяются до построения 64-битной маски. При условии `x != 3` требуется объединить обе допустимые области. Пустая маска означает отсутствие доказательства. Из диапазона не выводятся период обращения, новые банки или доступность дополнительных портов. Статус SourceReviewed, примеры Synthetic, проверки NotRun.

C456 в `DifferenceLower` вычисляет нижнюю границу `x - y` по путям от `y` к `x` в графе ограничений. Обратный обход с перестановкой параметров даёт верхнюю границу. До формирования маски добавляется разность смещений исходных типов. Весь итоговый интервал каждого допустимого порядка должен лежать в пределах банка.

### C457–C460 · FG-11 · M13

При `x < 8 && y == x` для двух беззнаковых параметров индекс `x * y` выбирает квадраты от 0 до 49. C458 ограничивает второй параметр по обеим границам разности для каждого значения первого. Обрабатываются все допустимые порядки для `!=`. Если часть ограничений неизвестна, объединение ячеек может быть шире фактического.

Бюджет 4096 совместных назначений на обращение отделён от бюджета прежнего перебора отдельных операндов. Частичную маску использовать нельзя. Глубина банка остаётся в пределах 1–64. Число портов и межитерационный порядок не меняются. Статус SourceReviewed, примеры Synthetic, проверки NotRun.

### C461–C464 · SourceReviewed · Synthetic · NotRun

FG-11 M13. Для входов byte сравнение -3*x < -3*y означает x > y, а 3*x == 3*y+1 невозможно. Для одного источника 3*x+1 < 2*x+5 даёт x < 4. При нулевом множителе достаточно порога второго источника. Для независимых x и y условие 2*x < 3*y не снимает потенциальный конфликт банков. Вывод ограничен условиями транзакции и не доказывает межитерационную дистанцию.

### C465–C467 · SourceReviewed · Synthetic · NotRun

FG-11 M13. Для входов из условий выбора адреса ProjectCells перебирает до двух источников при общем бюджете 4096 назначений на обращение и 32 посещениях дерева. C465 сохраняет повторные вхождения в битовых выражениях. C466 использует младшие пять бит int-счётчика и знаковость левого слова для правого сдвига. C467 вычисляет частное с усечением к нулю. Например, при 1 ≤ x == y ≤ 16 выражение x / y даёт только 1. При недостаточном бюджете остаётся прежняя проверка.

### C468–C471 · SourceReviewed · Synthetic · NotRun

FG-11 M13. Если в условии x < 4 указан только byte x, для индекса (x << 1) | (y & 1) при byte y полное произведение содержит 1024 пары и даёт ячейки 0–7. FeasibleRelations выделяет отсутствующим в условии источникам свободные позиции из шести без добавления связей. Размер независимого произведения проверяется до перебора. Лимиты остаются равны двум источникам выражения и 4096 назначениям на обращение. Выбранное дерево констант проверяется один раз на строку. Неполная маска не используется.

### C472–C474 · SourceReviewed · Synthetic · NotRun

FG-11 M13. C472–C474 заменяют предел двух источников C471 общим лимитом шести числовых параметров. Для каждой ориентации неравенств TransactionCellExpression.Project вычисляет границы разностей между всеми парами, включая пути через параметры вне индекса. Visit пересекает диапазон следующего значения с ограничениями от каждого ранее выбранного значения. Независимые диапазоны проверяются делением остатка бюджета. На обращение допускается 4096 полных назначений и 24576 префиксов суммарно по всем попыткам. Не доказана общая межитерационная независимость.

### C475–C477 · SourceReviewed · Synthetic · NotRun

FG-11 M13. При нескольких слияниях выбор предшественника относится только к своему блоку. Каждая альтернатива получает копию таблицы условий и факты своего ребра. Пропускаются только доказанно невозможные варианты. На одно обращение отведено 64 попытки выбора суммарно по phi и Select, 4096 назначений и 24576 префиксов. За пределами профиля сохраняется прежний анализ диапазона и штатный отказ при отсутствии доказательства.

### C478–C480 · SourceReviewed · Synthetic · NotRun

FG-11 M13. Общий RamGuardExclusion используется в Roslyn и в RamInductionAddress.MayOverlapInPhase → RamWritebackSchedule. Для uint x сравнить адреса (x / 4) & 1 и ((x >> 2) ^ 1) & 1. Для int отдельно проверить −5 / 2 и −5 / −2, поскольку сдвиг −5 вправо на один даёт −3. Сохраняются пределы шести атомов и 256 посещений битов. Неполное доказательство не исключает пересечение. Межитерационные дистанции не изменены.

### C481–C483 · SourceReviewed · Synthetic · NotRun

FG-11 M13. C482 отделяет три начальных значения от монотонного знакового хвоста. При разности крайних частных по модулю меньше 1024 двоичный поиск находит конец каждого постоянного интервала с округлением к нулю. Период 1 действует только внутри интервала. C483 для перехода с делением требует совпадения всех 32 бит состояния при доказательстве цикла. Конечный просмотр без полного цикла действует только в пределах проверенных итераций.

### C484–C486 · SourceReviewed · Synthetic · NotRun

FG-11 M13. TryWordProgression вычисляет общий шаг для наблюдаемых битов составного индекса. Например, при шаге i = 1 выражение (6u * (uint)i + 3u) & 7u имеет период 4 на доказанном хвосте. Сверить композицию с независимым периодом второго операнда, различными начальными значениями и ограниченным числом итераций. Ограничения на итоговую ячейку, бюджет воспроизведения и CandidateOnly сохраняются.

### C487–C489 · SourceReviewed · Synthetic · NotRun

FG-11 M13. Для окна длины L и периодов p, q фаза i первой группы встречается L / p раз с целочисленным делением и ещё раз при i < L % p. Вторая группа проходит остатки i + k*p по модулю q. Скользящее окно хранит число повторений каждого набора значений до полного оборота q / НОД(p,q). Проверить p = 256, q = 257 при L = 65537 и 65792, а также периоды с общим делителем. При превышении бюджета частичная маска отбрасывается.

### C490–C492 · SourceReviewed · Synthetic · NotRun

FG-11 M13. C490–C492 снимают ограничение C487 на непосредственные операнды. До восьми меняющихся частей двух адресов и условий делятся на две группы с периодами до 65536. Константы окна не занимают позиции. Нулевой период отдельного операнда требует доказательства неизменности через BlockEnd. Проверить внешнюю маску, сдвиг, условие с периодом 2 и внутренние периоды 256 и 257. При нехватке позиций, бюджета или подходящего разбиения частичное множество ячеек отбрасывается.

### C493–C495 · SourceReviewed · Synthetic · NotRun

FG-11 M13. Для каждого события длинной стороны поиск в отсортированных смещениях второй стороны выбирает строго следующего потребителя либо строго предыдущего производителя. Последний неполный период ограничен концом окна. Отдельный бюджет на пару составляет 262144 единицы — по одной за просмотр фазы условия и по две за активное событие. Обе таблицы строятся до обновления межоконного состояния. При отказе остаются поиск коротких дистанций и консервативный порядок.

### C496 · SourceReviewed · Synthetic · NotRun

C496. Оптимизированное residue-сопоставление WindowDistance применяется только при равных периодах. Для p = 4 и q = 6 проверяется консервативный replay без пропуска окна. При p = q сверяются нулевая и положительная дистанции, граница полного цикла и latest.

### C497 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. TryComposedCells теперь публикует маску для одного изменяющегося листа после полного периода. Проверить периоды 1, 2, 64 и 1024, неполное окно, повторяющиеся ячейки и совпадение второго адреса. При пустой маске, выходе за глубину или неполном доказательстве сохраняется консервативный отказ.

### C498 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Для p != q и общего цикла до 65536 ExactWindowDistance проверяет один цикл и периодический хвост. Проверить sameIteration, carried latest, неполное окно, выход за depth и отказ при цикле больше лимита. Консервативный residue-путь сохраняется.

### C499 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. ExactWindowDistance принимает carried latest, использует относительные timestamps и обновляет последние активные записи только для carried. Проверить границы окон, пустые окна, sameIteration и строгую положительную дистанцию. При выходе за depth сохраняется консервативный отказ.

### C500 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. WindowEvents использует НОК адресного и guard-периода, а для AddressPeriodAt == 0 перебирает весь конечный span. Проверить guard period 1, составной период, последний event, пустую активность, бюджет и выход за depth. При отказе сохраняется консервативный порядок.

### C501 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Одноисточниковая маска списывает полный период до вычисления и публикации ячеек. Проверить бюджеты периодов 1, 2, 64 и 1024, пустую маску и выход за depth. При нехватке бюджета сохраняется консервативный отказ.

### C502 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Carried-проходы больше не используют skipAt/resumeAt, пока latest не обновлён на каждой итерации. SameIteration сохраняет оптимизированный skip. Проверить границы окна, пустые окна, latest и строгую положительную distance.

### C503 · SourceReviewed · Synthetic · NotRun

FG-04/06/11. Carried skip теперь допускается только после табличного replay skipped window: producer/consumer events переносят latest и nearest в следующий посещаемый trip, при нехватке бюджета сохраняется полный консервативный проход. Проверить расстояния до и после skipAt/resumeAt, одинаковые offsets, пустые окна и границы блока.
