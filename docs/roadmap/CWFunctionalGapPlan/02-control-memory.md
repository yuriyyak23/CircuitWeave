# P0 · Управление Cpu.Step и память процессора

### C234 · FG-04/06/07/11 · owned helper index bounds

Roslyn memory index analysis can use the existing numeric proof for a pure scalar helper bound to the exact symbol in the same Compilation. An interval with nonnegative lower bound and upper bound ≤16 supplies a dense possible-bit envelope, intersected with the existing mask. Other calls and unproved bounds retain the prior fallback.

For `static int Pick(int i) => (i&1)==0 ? (i&3) : ((i&3)|4);`, the bounded index is usable in `bank[Pick(i)]` at depth 8. This does not establish support for arbitrary CFG diamonds. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C234 QA](../../TEST_TODO.md#c234--fg-04060711--m11m13a17--syntheticnotrun).


### C229 · FG-04/06/07/11 · dynamic count bit bounds

`RoslynMemoryIndexDataflow.CountMust` tracks required low count bits through Int32 literal AND/OR/XOR with depth 8 and the existing analysis budget. It filters count residues together with May bits. The executable SSA transfer and `PossibleCells`/`MayOverlap` retain the conservative materializer path. For `(x&63)>>((x&1)|4)`, counts 4 and 5 give cells within depth 4. Bounds alone do not prove an exact cross-iteration distance.

On the retirement path, the same enabled clock holds live state, pending state, PC and `cw_done` during stalls. The forwarded image may be visible while a write is pending, and a fused exit PC may assert with capture. `cw_done` occurs on the return-to-idle edge. Physical commit may coincide with done and must not be inferred from the earlier exit PC. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C229 QA](../../TEST_TODO.md#c229--fg-04060711--m11--syntheticnotrun).


### C227 · FG-04/06/07/11 · dynamic address shifts

Executable address SSA enumerates up to 32 count residues allowed by the count Must/May bits. It transfers the shifted value's Must/May bits for each residue, including negative counts and signed right-shift sign replication, then intersects Must and unions May. The existing `PossibleCells`, `MayOverlap` and materializer ports consume the result. Inconclusive proofs retain baseline ordering.

`((x&7)<<(x&3))` has conservative Must=0, May=63. `((x&7)<<((x&1)|2))` has May=60. These bit bounds do not establish an exact modulo distance. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C227 QA](../../TEST_TODO.md#c227--fg-04060711--m11--syntheticnotrun).


### C225 · FG-03/07 · динамический логический сдвиг

Roslyn, BIR и проверка HWIR допускают `>>>` для двух выражений от одного формального входа `Int32`. При нулевом эффективном счётчике сохраняется исходный знаковый диапазон. При остальных остатках используются беззнаковые границы или консервативный диапазон для операнда, который может менять знак. Итоговый предел цикла по-прежнему должен укладываться в лимит. [Сценарии C225](../../TEST_TODO.md#c225--fg-0307--c06--syntheticnotrun)

### C223 · FG-03/07 · dynamic signed shifts

The source, BIR and HWIR loop-bound proofs accept signed Int32 left/right shifts whose value and count derive from the same formal. A direct signed Int32 count formal is also accepted. Check interval endpoints over at most 32 masked count residues. The resulting dynamic interval drops possible-bit precision. Left-shift overflow and mixed formals refuse. Dynamic unsigned right shift is outside this profile.

`(x&7)<<(x&3)` has conservative range [0,56]. `(x&7)>>x` has [0,7]. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [C223 QA](../../TEST_TODO.md#c223--fg-0307--c06--syntheticnotrun).


### C221 · FG-04/06/07/11 · signed literal right shift

Executable address analysis transfers Must and May independently through signed Int32 right shift with count masked by 31. Arithmetic shifting replicates the sign bit in each bound. Unknown counts retain conservative address analysis. The resulting possible cells and overlap proof continue through the existing materializer and required read orders. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C221 QA](../../TEST_TODO.md#c221--fg-04060711--m11m13a17--syntheticnotrun).


### C220 · FG-04/06/07/11 · literal left shifts

Executable address Must/May transfer handles literal ShiftLeft at width 32. Each count is masked with 31 before shifting both bit bounds. A missing constant retains conservative analysis. `TransactionBlockOrder.PossibleCells` and `MayOverlap` continue to feed the materializer's ports and required read orders. Unknown addresses retain baseline ordering. Full bank scheduling and visibility require separate evidence. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C220 QA](../../TEST_TODO.md#c220--fg-04060711--m11m13a17--syntheticnotrun).


### C219 · FG-04/06/11 · bounded address bit proofs

Executable SSA address analysis carries Must/May bits through nonnegative constant addition when signed Int32 wrap is excluded. It accounts for possible carries between the lower and upper input extremes. XOR transfers both guaranteed and possible bits. `TransactionBlockOrder.PossibleCells` and `MayOverlap` expose the proof to `TransactionFsmMaterializer.Ports` and `RequiredReadOrders`. Missing or inconclusive proofs retain baseline ordering. Full bank scheduling remains a separate proof.

`((i&3)+4)` has possible cells {4,5,6,7}; `((i&1)|4)^5` has {0,1}. `((i&3)+1)` yields a conservative bit mask, not an exact set or dependence distance. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [C219 QA](../../TEST_TODO.md#c219--fg-040611--m11m13--syntheticnotrun).


## FG-03 · GAP-03 — CFG, runtime control и sequencer

В чистом сравнении внутри `&&` или `||` допускается один уровень беззнакового деления или остатка на константу 2^k (T11). Проверка `IsPureScalarLeaf` сохраняет ограничения на делимое. Вызов с эффектами в этой позиции не допускается.

| Поле | План |
|---|---|
| Владелец и приоритет | Core владеет C# control semantics, CFG/BIR и synthesis; Studio Integration/UIv2 показывает FSM, transitions, bounds и refusal. P0. |
| Текущая → целевая поддержка | CFG/SSA и ограниченные FSM имеются, общий Cpu.Step lowering не доказан → clocked transition для bounded C# control subset. |
| Зависимости и точные входы | FG-02 межпроцедурный BIR; entry/clock/reset; state inputs/outputs; predicates; bounded runtime loops; FG-04 memory handshake; termination/timing bounds и профиль. |
| Ожидаемые результаты | State-transition/sequencer IR с точными control states, next-state logic, wait states, exits, reset, watchdog/bound diagnostics и source-to-state provenance; versioned Core capability/result для Studio. |
| Инварианты | За такт принимается только protocol-valid действие; при not-ready состояние удерживается; branch использует текущее значение; side effect случается ровно при semantic event; reset снимает pending requests согласно контракту; loop bound доказывается либо превращается в явный watchdog/refusal. |
| Ограничения и отказ | Bounded reducible CFG, конечные bounds, определённый reset и явные handshakes. C15 arbitrary CLR exception handling откладывается; неподдерживаемая fault boundary диагностируется. Неограниченная либо недоказуемая остановка не поддерживается. `break`, `continue`, ранний return принимаются при сохранении CFG/effect semantics. Отказ называет source span и стабильную причину. |
| Приёмка и evidence | В `docs/TEST_TODO.md` записать `NotRun`: конечный runtime loop; nested branch/loop; memory wait; reset во время ожидания; break/continue/return; watchdog timeout. Evidence `src/CircuitWeave.Orchestration/HardwareSchedulingStages.cs`, `src/CircuitWeave.Orchestration/ModuloScheduling.cs` подтверждает downstream mechanisms. Studio handoff указывает scalar zero-latency и отдельный bounded RAM root, не общую автоматику. |

## FG-04 · GAP-04 — массивы и память от C# до BIR/HWIR

### Частичный срез `Registers.ReadImmediate(Memory)` · FG-02/04

`BoundedRoslynHardwareFrontend.TryEvaluateReadImmediate` разрешает exact pinned symbol `emu8080.Core.Registers.ReadImmediate(Memory)` и строит BIR через `ImmediateReadProjection`. BIR получает PC как `UInt16`, один immutable byte-region размером 65536 и результат `UInt16`. Для PC=`0100h` ожидаются два упорядоченных memory read events по `0101h` и `0102h`, затем результат `2010h` для байтов `10h 20h`. Вход — снимок `Memory._bytes`; trace выдаётся по двум реально исполненным BIR read operations.

Расширение 65536 элементов ограничено `ProjectCore(..., immediate: true)` для единственного read-only региона и ровно двух безусловных reads. Обычная memory projection сохраняет лимит 4096. Для индекса `int` анализ переносит маску возможных единичных битов через `uint / 2^k` и `uint % 2^k` при 1 ≤ k ≤ 31. Для `ulong` такого доказательства нет. После `~` неконстантного значения возможны все биты результата. Этот путь Core не создаёт сохранённый RAM checkpoint и не подтверждает latency, handshake, stall, RTL или полный `Cpu.Step`. Root `Cpu.Step` пока не связан с этой точкой входа, а вход memory подаётся как снимок вызывающей стороны. Проверяемый вызов и отказные формы остаются `NotRun` в [очереди](../../TEST_TODO.md#cw-functional-gap-acceptance).

Допуск проверяет полные синтаксические формы трёх методов и их символы, включая `Utils.GetValue(byte, byte)` (Utils.cs SHA-256 `E2BE4D216FF9A1F2243A4993509D668EE544ABAFB0844C4CEF8477032948FA13`). Изменённый порядок аргументов или другая реализация отклоняются. Срез STA использует этот BIR как часть одного перехода.

**Точные входы:** исходный pinned `ReadImmediate(Memory)`, PC, ровно 65536 байт снимка и pinned `Memory.ReadAddress` implementation с двумя byte reads. **Инвариант:** read по `PC+1`, затем `PC+2` с C# `ushort` wrapping и результат `hi << 8 | lo`. **Отказ:** другая сигнатура/тело, неподходящая адресная арифметика, не два безусловных чтения, иной размер либо ширина image.

### Составной срез `Ops.STA(Memory, Cpu)` · FG-02/04

Добавлен локальный producer `TryEvaluateSta` и binder для pinned `Ops.STA`. Он соединяет BIR `ReadImmediate` с памятью и состоянием CPU, добавляет запись аккумулятора по вычисленному адресу, PC+3 и результат 13 T-states. Память и два регистра подаются как pre-instruction snapshot. Изменения собираются только после принятого полного BIR перехода. Ожидается при PC=`0100h`, A=`5Ah`, bytes `10h 20h` по `0101h/0102h`: два чтения по порядку, запись `5Ah` в `2010h`, PC=`0103h`, результат 13.

Этот вызов не включает fetch opcode в `Cpu.Step`, interrupt queue, dynamic dispatch, hardware scheduling или RTL. Текущий результат не имеет runtime evidence; acceptance остаётся `NotRun`. BuildConfirmed относится к сборке Roslyn, указанной в начале фазы. Точные закреплённые method bodies, включая setter индексатора памяти, обязательны. При отказе PC сохраняет входное значение, выходной образ и трасса пусты, запись отсутствует. При успехе оба чтения используют версию памяти 0, запись создаёт версию 1, затем фиксируется PC. Снимок вызывающей стороны не изменяется.

| Поле | План |
|---|---|
| Срез | Вход `HardwareBindingSource` для `Ops.STA(Memory,Cpu)`, PC, A и ровно 65536 байт снимка. Ожидаются два read, один write, PC+3, cycles=13. Это subset-only boundary без opcode fetch. |
| Владелец и приоритет | Core владеет behavioral memory semantics, Memory SSA, allocation и export contracts. HWBridge захватывает реальные входы/context. Studio предоставляет binding, diagnostics, visualization. P0. |
| Текущая → целевая поддержка | Bounded RAM и Memory SSA доступны в специализированных путях, unknown alias отклоняется → bounded array lowering для Cpu.Step с latency и явной physical strategy. |
| Точные входы | FG-01/02 identity и effects; array shape/element type/width; compile-time bounds; access CFG; alias facts; read/write ordering; target resource/port/latency limits; external memory range/handshake config. |
| Результаты | Typed memory operations in BIR, region/view/access graph, Memory SSA/phi, allocation plan, RAM/register/external-mapped strategy, port-conflict/arbitration plan, cycle latency contract и diagnostics. M15 CPU profile — простой внешний request/response bus для 16-bit address space: address, read/write, write data, byte enable, ready/valid, read data, reset и optional wait-state. Это простая плата/SoC memory port для 8080, а не утверждение о полном DRAM interface. Полная AXI4 не является входом CPU P0. |
| Семантические и интерфейсные инварианты | Bounds до адресной реализации; byte/word order и wrapping определены профилем; запрос держит address/data/control до handshake; read завершается лишь после accepted response; stall не дублирует effect; выбранная strategy соблюдает port count/latency; MayAlias упорядочивается консервативно; Unknown alias отказывает; reset/cancel не маскируют незавершённый effect. |
| Ограничения и отказ | Начальная поверхность — bounded one-dimensional arrays и Cpu.Step memory interface. Multidimensional/jagged arrays, `Array.Copy`, automatic external placement, dual-port guarantee, automatic block/cyclic reshape и dynamic heap требуют отдельного профиля. Указанные аудитом RAM depths 64 для поддерживаемых SDK profiles и 16 в CLI/publication — не глобальный предел аппаратуры. Полный DRAM controller, AXI/DMA и arbitrarily shared memory не требуются 8080. Отсутствие capacity/timing данных оставляет architecture unavailable. |
| Приёмка и evidence | `TEST_TODO.md`, `NotRun`: bounds/address wrap; aliases across views; conditional write plus join; one/two-port conflict; memory wait; ровно один write при stalls; reset/refusal; BIR-HWIR lineage/timing. Точечные файлы: `src/CircuitWeave.HWIR/MemoryRegionAnalysis.cs`, `src/CircuitWeave.Frontend.Abstractions/HardwareMemoryBir.cs`, `src/CircuitWeave.Frontend.Abstractions/RamAllocationPlan.cs`, `src/CircuitWeave.Frontend.Roslyn/Behavioral/RamAllocationPlanner.cs`, `src/CircuitWeave.Frontend.Abstractions/IRamTransactionState.cs`. Их наличие подтверждает компоненты и профиль, не общий C# lowering. |

**Проверка чисел из §3 аудита.** В циклическом профиле `RamAllocationPlan` требует размер банка — степень двойки от 2 до 64 элементов, с отдельным `MaximumPublishedBankElements = 16`. В другой ветви материализатора и в разборе одиночного initial image допускается степень двойки до 4096 байт при дополнительных ограничениях на форму метода и адресацию. Поэтому для конкретного входа фиксировать путь метода, профиль и лимит публикации. Ни один из этих входных лимитов сам по себе не предоставляет 64 КиБ памяти исходного 8080. [RamAllocationPlan](../../../src/CircuitWeave.Frontend.Abstractions/RamAllocationPlan.cs) · [RoslynBoundedRamMaterializer](../../../src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBoundedRamMaterializer.cs) · [CLI RAM transition reader](../../../src/CircuitWeave.Cli/CSharpHlsRamTransitionV1.cs)

### C159 · Диапазоны адресов и видимость записи в одной фазе · FG-04/06

`CheckTransactionAddresses` заново выводит из исполняемого SSA обязательные и возможные единичные биты 32-битного адреса. Если верхняя граница достигает глубины банка, `MatchesCounter` проверяет достижимость и копии phi. В теле цикла диапазон ограничен первым и последним значениями счётчика с учётом знака шага. На выходе это уточнение не действует.

`BankLayouts`, `RamScheduleProjection` и `TransactionFsmMaterializer.Ports` используют один предикат `MayOverlap`. При доказанном непересечении адресов в одной фазе чтение может начаться до готовности независимой записи. Иначе сохраняются ожидание операндов и передача данных от предыдущих записей в исходном порядке. Граф `RamMemorySchedule` остаётся консервативным. Проверки смешанных зависимостей, совпадения адресов и выхода из цикла переданы в [C159](../../TEST_TODO.md#c159--fg-02040610--syntheticnotrun).

### C160 · Адресные выражения и отрицательный шаг · FG-03/04

В корневом транзакционном цикле `SignedStride` учитывает знак константы для `+=` и `-=`. Нулевой шаг, превышение лимита и расхождение с направлением цикла приводят к отказу. Для `i+c`, `c+i` или `i-c` анализ проверяет одно смещение счётчика `int` без переполнения и выхода за границы представления памяти. Поддержка вложенных методов осталась прежней. [Сценарии C160](../../TEST_TODO.md#c160--fg-03040711--syntheticnotrun).

### C161 · Межитерационные адресные расстояния · FG-03/04/07/11

В полной проекции BIR без слияния заголовка `RamInductionAddress` восстанавливает одно смещение счётчика `int` из проверенных операций и переносов SSA. При шаге `+1` запись в `A[i+2]` может дать значение чтению `A[i]` через две итерации. [Сценарии C161](../../TEST_TODO.md#c161--fg-03040711--syntheticnotrun).

### C162 · Цепочки смещений · FG-03/04

Анализ Roslyn, проверка BIR и календарь принимают цепочки до 32 сложений или вычитаний констант от одного счётчика `int`. Каждый промежуточный результат проверяется на переполнение во всём диапазоне итераций. Итоговый индекс должен попасть в банк. При неполном доказательстве календарь сохраняет консервативные зависимости. [Сценарии C162](../../TEST_TODO.md#c162--fg-03040711--syntheticnotrun).

В C163 полная проекция BIR уточняет порядок внутри фазы по доказанным адресам. Например, после записей в `A[i]` и `A[i+1]` чтение `A[i]` сохраняет зависимость от первой записи. Равенство адресов в разных итерациях проверяется отдельно. [Сценарии C163](../../TEST_TODO.md#c163--fg-03040711--syntheticnotrun).

В C164 доказательство расстояния охватывает смешанные пары из постоянного адреса и индекса счётчика. Постоянное значение можно проследить через копии и проверенные передачи между фазами тела. При недостаточном доказательстве продолжает действовать порядок полного образа банка. [Сценарии C164](../../TEST_TODO.md#c164--fg-03040711--syntheticnotrun).

В C165 календарь полного BIR сопоставляет доказанные межитерационные зависимости физическим событиям банка. Перед объединением рёбер проверяется равенство тактов обращения BIR и соответствующего события. Порядок внутри фазы проверяется отдельно. [Сценарии C165](../../TEST_TODO.md#c165--fg-03040711--syntheticnotrun).

В C166 цепочка до 32 преобразований индекса `int` поддерживает умножение на ненулевую знаковую константу. Roslyn и BIR проверяют первый и последний индекс после каждой операции и границы банка после всей цепочки. В одной фазе два индекса одного счётчика сравниваются на одной итерации. [Сценарии C166](../../TEST_TODO.md#c166--fg-03040711--syntheticnotrun).

В C167 профиль неизменяемых таблиц принимает локальный одномерный массив скаляров с постоянной длиной от 1 до 256. Без инициализатора чтение даёт нулевое значение. `.Length` становится константой BIR для свежего массива или локального массива с доказанной идентичностью хранилища. Динамический индекс вычисляется один раз и требует доказанной границы. Для сдвигов вправо анализ использует маску счётчика C#. Ссылка на массив не может покинуть профиль таблицы или использоваться как псевдоним. [Сценарии C167](../../TEST_TODO.md#c167--fg-04--syntheticnotrun).

В C168 обе границы индекса выводятся из доказанной `.Length`, встроенной арифметики и побитовой маски. Арифметический диапазон применяется, если весь результат операции укладывается в её целочисленный тип. Допуск чтения проверяется по длине массива-получателя, в том числе когда длина в выражении взята из другой прослеженной таблицы. [Сценарии C168](../../TEST_TODO.md#c168--fg-04--syntheticnotrun).

### C169/C170/C171 · Ограниченный `Array.Copy` · FG-04 · M08

`TransactionArrayCopy.TryBind` связывает трёх- и пятиаргументные формы `System.Array.Copy` для `byte[]` с постоянной длиной от 0 до 16. C169 принимал постоянные смещения. C170 принимает динамические смещения, когда анализ масок доказывает, что вся копия укладывается в соответствующий банк. Аргументы вычисляются один раз в исходном порядке, включая именованные. В BIR каждое смещение байта отсчитывается от захваченного значения. Все чтения предшествуют записям. Проектор сверяет банк, порядок и диапазон с отчётом памяти. При недоказанной границе возвращается диагностика. [Сценарии C169](../../TEST_TODO.md#c169--fg-04--m08--syntheticnotrun) · [Сценарии C170](../../TEST_TODO.md#c170--fg-04--m08--syntheticnotrun).

C171 расширяет count до выражения `int &` с неотрицательной константной маской не больше 16: доказанный верхний предел определяет число lane, а обе backing extent обязаны вмещать весь worst-case диапазон. Count и индексы захватываются однократно в исходном порядке фактических аргументов. Каждому lane соответствует guard `lane < count`: неактивное чтение семантически возвращает ноль/пропускается, неактивная запись сохраняет байт. SSA версии и snapshot-порядок остаются статическими для всех выделенных lanes; отчёт помечает возможные диапазоны, а регистровый mux и консервативное резервирование портов RAM сохраняются. Недоказанный максимум/диапазон и несоответствие source report дают типизированный отказ. [Сценарии C171](../../TEST_TODO.md#c171--fg-04--m08--syntheticnotrun).

C172 прослеживает возможные биты длины через локальные присваивания и слияния ветвей. Две ветви со значениями 1 и 2 дают консервативную границу 3. Для значений 8 и 16 маска даёт 24, поэтому вызов отклоняется. Отчёты банков и проектор используют согласованную границу для точного вызова из одного CFG. Чтения предшествуют записям, а неактивные записи сохраняют прежние байты. Неизвестная или отрицательная длина, превышение лимита и расхождение отчётов дают диагностику. [Сценарии C172](../../TEST_TODO.md#c172--fg-04--m08--syntheticnotrun).

C173 хранит числовую верхнюю границу длины отдельно от маски возможных битов. После слияния ветвей со значениями 8 и 16 календарь эффектов использует максимум 16. Неизвестное или отрицательное значение на входящем пути снимает числовое доказательство. Проверка обоих банков и порядок условного копирования сохраняются. [Сценарии C173](../../TEST_TODO.md#c173--fg-04--m08--syntheticnotrun).

C174 расширяет числовое доказательство через встроенные identity/numeric conversions и unchecked `+`, `*`, `&` для однотипных `int`/`uint` выражений, а также compound `+=`, `*=`, `&=` при точном `int` local update и чистом RHS. Числовая граница от 0 до 16 хранится отдельно от маски возможных битов; joins используют максимум, затем чистые выражения вычисляются в исходной точке аргумента. Сложение и умножение принимаются только если вычисленная граница не больше 16; маска может уточнять выражение, когда numeric proof отсутствует. Checked, lifted, user-defined, неподдержанные типы, неизвестные/отрицательные пути и предел выше 16 сохраняют типизированный отказ. Банки проверяются по worst-case длине, исходный порядок захвата аргументов, чтение до записи, retirement и резервирование портов не меняются. [Сценарии C174](../../TEST_TODO.md#c174--fg-04--m08--syntheticnotrun).

C175 переносит числовую границу длины через сдвиги `int` и `uint` с маскированием счётчика по правилам C#. Для `uint` поддерживаются деление и остаток по постоянной степени двойки, включая допущенные локальные `/=` и `%=`. Сдвиг влево уточняет границу только при известном счётчике и результате до 16. [Сценарии C175](../../TEST_TODO.md#c175--fg-04--m08--syntheticnotrun).

C176 переносит доказательство длины через допущенную статическую функцию с одним возвращаемым выражением в той же `Compilation`. Границы чистых аргументов связываются с точными параметрами. Вложенные вызовы анализируются с отдельными наборами фактов и ограничением глубины. [Сценарии C176](../../TEST_TODO.md#c176--fg-04--m08--syntheticnotrun).

C177 переносит границу длины через прямолинейное тело допущенной исходной функции. Локальные объявления и простые присваивания обрабатываются последовательно в отдельном наборе фактов каждого вызова. Неизвестное новое значение снимает прежнюю границу. [Сценарии C177](../../TEST_TODO.md#c177--fg-04--m08--syntheticnotrun).

C178 использует существующий план `if` для анализа продолжающихся ветвей вспомогательной функции. Обе ветви начинают с одних входных фактов. Для внешнего локального значения сохраняется максимум, только если граница известна на обоих путях. Для поддержанного `?:` максимум вычисляется по обоим результатам. [Сценарии C178](../../TEST_TODO.md#c178--fg-04--m08--syntheticnotrun).

C179 проверяет простые ранние возвраты по штатному `PlanGuardSequence`. Для каждого выхода вычисляется граница по его собственному набору локальных фактов. Максимум сохраняется, только если ограничены все результаты. В продолжающуюся часть переносятся только внешние локальные значения её ветви. [Сценарии C179](../../TEST_TODO.md#c179--fg-04--m08--syntheticnotrun).

C180 анализирует вложенные ранние возвраты и общие продолжения, в том числе внутри лексических блоков. Результаты ранних выходов учитываются отдельно от локальных фактов продолжающихся путей. В общий суффикс переходят только внешние переменные, ограниченные на всех продолжающихся путях. [Сценарии C180](../../TEST_TODO.md#c180--fg-04--m08--syntheticnotrun).

C181 подключает `PlanSwitch` к числовому доказательству длины `Array.Copy`. Для каждого допустимого scalar case анализируются локальные префиксы, секции с `return` и `break`, условные выходы и лексические области. Продолжающиеся секции и путь без совпадения при отсутствии `default` объединяют только общие внешние границы. Возвращаемые значения секций отдельно включаются в максимум. Вложенный `switch` сохраняет раздельные возвращаемые результаты и продолжающиеся факты. Неизвестный результат или неподдержанная форма оставляют числовую границу недоказанной, после чего штатный вызов `Array.Copy` выдаёт `InvalidDataException`, если профилю требуется доказанный count до 16. [Сценарии C181](../../TEST_TODO.md#c181--fg-04--m08--syntheticnotrun).

### C199 · FG-04 · M08 · terminal `goto case/default`

Общий `OwnedScalarExpressions.SwitchSections` сопоставляет terminal `goto case` и `goto default` с точными bound `ILabelSymbol` этого же `switch`, затем рекурсивно раскрывает ациклическую цепь в последовательность уже поддержанных switch-section statements. Результат потребляют числовой анализ helper count, scalar switch lowering и behavioral preflight. Ожидаемый результат синтетического теста для pinned source-owned helper в той же Compilation: при `mode=0/1/other` значения 16/9/8 после цепи case0 → case1 → default; `Array.Copy` принимает maximum 16 и создаёт lane guards `lane < count`. Цикл переходов, неизвестная цель, переход из условного участка, pattern-label destination, локальные объявления в участвующих секциях и превышение бюджета раскрытия сохраняют типизированный отказ. Порядок вычисления выражений и snapshot чтение перед записью остаются в штатной проекции копирования. Статус `SourceReviewed`, Core QA vectors `Synthetic/NotRun`. [Сценарии C199](../../TEST_TODO.md#c199--fg-04--m08--syntheticnotrun).

Обычный путь по-прежнему проверяет оба банка по доказанной общей границе. Фактическое сохранение snapshot semantics, source order, видимости записи и retirement остаётся предметом Core QA. Build, restore, runtime и qualification для C181 не подтверждены.

### C183 · FG-03 · C07 · общая точка возврата

Для ограниченного транзакционного CFG обычные раздельные возвраты нормализуются в один синтетический эпилог после проверки исходных отчётов Memory SSA. `NormalizeReturns` соединяет результат и значения каждого persistent state slot по точным предшественникам. Для каждого банка сохраняется выходная версия каждого возврата. Совпадающие версии наследуются, различающиеся получают отдельный memory phi. Ограничение в 32 блока включает эпилог. Исходные эффекты остаются в исходных блоках.

`RoslynBoundedRamMaterializer` пересчитывает `EdgeCeiling` по числу блоков нормализованного тела для capture, отложенного FSM и прямого построения. Неподдержанные формы и несогласованные входы эпилога требуют отказа на границе проекции. Проверка видимости записи, сохранения состояния и retirement остаётся в очереди Core QA. [Сценарии C183](../../TEST_TODO.md#c183--fg-03--c07--syntheticnotrun).

### C184 · FG-03/04/07/11 · адреса при нескольких latch

Для одного невложенного цикла исходная проверка и BIR восстанавливают дополнительную s32 прогрессию по всем безусловным latch с одинаковым ненулевым шагом. Использование адреса должно предшествовать обновлению. Проверяются точные входы phi, отсутствие лишних записей и escape, граница последнего обновления. При неизвестном шаге или переполнении доказательство снимается. Портовый планировщик использует порядок чтений для передачи записанного значения. Фиксированная writeback-проекция сохраняет ограничение одного latch. [Сценарии C184](../../TEST_TODO.md#c184--fg-03040711--m13a17--syntheticnotrun).

### C185 · FG-04 · M08 · обновления локалов

Числовой анализ длины `Array.Copy` учитывает поддержанные обновления локалов исходной функции. Для встроенных unchecked операций Int32 используются Add, Multiply, And, Or, Xor и Subtract с нулевым правым операндом. Поддержанные сдвиги и беззнаковые деление и остаток на степень двойки используют существующие правила lowering. Инкремент сохраняет границу при доказанном исходном максимуме меньше 16. Декремент и неизвестное обновление снимают числовой факт. Битовый диапазон остаётся консервативным. [Сценарии C185](../../TEST_TODO.md#c185--fg-04--m08--syntheticnotrun).

Факт обновления вычисляется только при передаче результата мутации локала. Обычное выражение с вложенным или postfix-обновлением не получает повторного применения операции к новому значению. При неизвестном эффекте битовый и числовой факты снимаются.

### C200 · FG-04 · M08 · standalone Int32 increment на root CFG

`RoslynMemoryIndexDataflow` передаёт в numeric bound dataflow только отдельный unchecked builtin non-lifted `Int32` increment expression statement над однотипным local. Верхняя граница вычисляется от значения до обновления: `count ∈ [0,15]` после `count++` даёт `count ≤ 16` для следующего `Array.Copy`. Possible-bit факт после мутации остаётся консервативным. Checked increment, decrement, increment с наблюдаемым результатом внутри выражения, неизвестный incoming path, запись через alias и результат выше 16 не расширяют доказанную границу. Штатный binding `TransactionArrayCopy.TryBind` и guard каждого выделенного lane `lane < count` сохраняются. Проверяются source order аргументов, чтение всех source lanes до writes и удержание неактивных lanes. Статус `SourceReviewed`; Core QA vectors `Synthetic/NotRun`. [Сценарии C200](../../TEST_TODO.md#c200--fg-04--m08--syntheticnotrun).

### C186 · FG-03/07 · C06 · составной предел цикла

`TransactionFsmBir.SourceLimit` допускает один Add/Sub с константой над маской формального входа или расширенным byte/sbyte. Для Add допускается константа слева. Проверяются диапазон signed Int32 и предел числа проходов. `TransactionLoopBound.Derive` восстанавливает операнды, порядок и ordinal из BIR, а `RamControlBinding` сверяет форму операции и предел по HWIR. Для динамического убывающего цикла прежний отказ сохраняется. Схема BoundInput продолжает передавать ordinal единственного формального входа. [Сценарии C186](../../TEST_TODO.md#c186--fg-0307--c06--syntheticnotrun).

### C187 · FG-03/04/07/11 · составные адреса

Исходный CFG и BIR независимо доказывают signed Int32 прогрессии первичного и дополнительного phi одного заголовка. Сложение, вычитание, умножение на литерал и unary plus допускаются при проверке крайних значений каждого промежуточного узла. BIR учитывает порядок операций и ограничивает глубину и число узлов. Неоднозначный заголовок, переменный множитель и переполнение снимают составное доказательство. Масочный и прежний одноосновный пути сохраняются.

### C188 · FG-03/07 · C06 · цепочки пределов

Предел возрастающего цикла допускает цепочку до восьми unchecked Int32 Add/Sub/Mul с константой над одним маскированным или расширенным byte/sbyte входом. Проверка каждого промежуточного интервала предотвращает скрытое переполнение. BIR и комбинаторный HWIR сверяют форму, порядок и ordinal. Динамическое убывание и неподдержанные физические формы отклоняются. [Сценарии C188](../../TEST_TODO.md#c188--fg-0307--c06--syntheticnotrun).

### C190 · FG-03/07 · C06 · предел через локал

SourceLimit раскрывает ранее вычисленный уникальный standalone Int32 локал того же блока в поддержанную цепочку C188. Например, a=input&7; b=a*2+1; i<b даёт верхнюю границу 15. Изменения локала, ref escape, compound assignment, ветвление и переход между блоками сохраняют отказ. BIR и комбинаторный HWIR продолжают независимо сверять форму и ordinal. [Сценарии C190](../../TEST_TODO.md#c190--fg-0307--c06--syntheticnotrun).

### C192 · FG-03/07 · C06 · два выражения от одного входа

`SourceLimit` допускает сложение и вычитание двух ограниченных выражений от одного параметра. Для вычитания диапазон равен `[left.min − right.max, left.max − right.min]`. Оба конца каждого промежуточного интервала должны помещаться в Int32. Проверяются точный символ параметра, порядок определений и глубина до 8 при бюджете 256 посещений. Умножение требует константу. [Сценарии C192](../../TEST_TODO.md#c192--fg-0307--c06--syntheticnotrun).

### C194 · FG-03/07 · C06 · маска над ограниченным выражением

Исходный `SourceLimit`, BIR `TransactionLoopBound.Derive` и физический `RamControlBinding.ValidatePhysical` допускают внешнюю `& literal` над поддержанным выражением одного формального входа, например `((input & 15) + 1) & 7`. Перед применением внешней маски весь внутренний операнд должен пройти проверку формы и каждого signed Int32 промежуточного интервала; затем граница результата становится `[0, mask]`. Прямые маски остаются поддержаны. Несколько формальных входов, неподдержанная операция, overflow внутреннего узла или невалидный mask дают типизированный отказ. Внешняя маска не оправдывает переполнение внутри операнда. [Сценарии C194](../../TEST_TODO.md#c194--fg-0307--c06--syntheticnotrun).

### C196 · FG-03/07 · signed Int32 arithmetic shift

`BehavioralScalarExpressionLowerer` сохраняет signed Int32 shift-right как arithmetic `BehavioralOpcode.ShiftRight` и сворачивает отрицательный literal count в точную signed-константу. BIR `TransactionLoopBound.Derive` принимает shift только с доказанным literal count; физический `RamControlBinding.ValidatePhysical` повторно проверяет `ashr32_mask5`, где эффективный count равен младшим пяти битам, в том числе для отрицательного literal. Например, `(input & 255) >> 33` ограничен максимумом 127; `((input & 7) >> -1) + 1` — максимумом 1. Переменный count, неверная signedness или неподдержанная BIR/HWIR форма оставляют типизированный отказ. [Сценарии C196](../../TEST_TODO.md#c196--fg-0307--c06--syntheticnotrun).

### C198 · FG-03/07 · signed Int32 left shift

`TransactionFsmBir.SourceLimit`, `TransactionLoopBound.Derive` и `RamControlBinding.ValidatePhysical` независимо проверяют границу цикла от одного входа для `<<` с signed Int32 literal count. Младшие пять битов задают эффективное число сдвигов и в `checked`, и в `unchecked` контексте. В `((input & 7) << 33)` верхняя граница равна 14. Анализ использует Int64 для проверки обоих концов интервала и выдаёт типизированный отказ, если какой-либо конец выходит за Int32, count переменный или форма BIR/HWIR не совпадает. Backend уже выражает `shl32_mask5` в SystemVerilog со срезом `[4:0]`. Статус `SourceReviewed`, сценарии `Synthetic/NotRun`. [Сценарии C198](../../TEST_TODO.md#c198--fg-0307--c06--syntheticnotrun).

### C201 · FG-03/07 · C06 · signed Int32 OR/XOR с literal

`TransactionFsmBir.SourceLimit`, `TransactionLoopBound.Derive` и `RamControlBinding.ValidatePhysical` независимо допускают `Int32` OR/XOR с одной неотрицательной literal-константой, если рекурсивно доказанный range другого operand неотрицателен. Верхняя граница строится по возможным битам неотрицательной верхней границы и literal mask. Для `(input & 3) | 8` range равен `[8,11]`; для `(input & 7) ^ 4` — безопасная оболочка `[0,7]`. Проверяются один formal ordinal, source order, тип `Int32`, physical op operands и overall iteration cap. Отрицательный literal, variable второго operand, другое число формальных входов, отрицательный source range, overflow или превышение cap сохраняют typed refusal. Физический валидатор независимо проверяет свою форму и максимум, но не обещает распознать OR↔XOR замену с тем же консервативным максимумом без semantic digest. Backend lowering `or` и `xor` проверен по исходникам SystemVerilog emitter. Статус `SourceReviewed`, Core QA vectors `Synthetic/NotRun`. [Сценарии C201](../../TEST_TODO.md#c201--fg-0307--c06--syntheticnotrun).

### C202 · FG-04 · M08 · unchecked standalone Int32 decrement

CFG numeric analysis joins lower facts by minimum and upper facts by maximum. Root and source-owned helper paths accept a standalone unchecked built-in non-lifted signed Int32 decrement on a same-typed local only when the incoming lower bound is at least 1 and the upper bound is known and at most 16; `LowerLocalIncrement` performs the existing update lowering and the numeric transfer uses the old fact. Composed with `n=(input & 15)+1; --n`, the bound is `[0,15]`. The proof carries both sides through `if`/`switch` choices, helper call returns, early returns and lexical continuations; an early return of zero lowers the caller's minimum, while a helper whose returns are all at least one preserves that positive lower bound. Checked decrement, zero/unknown incoming lower fact, unknown or over-limit upper fact, ref/alias mutation and a decrement whose value is consumed retain typed refusal. A count without a proof remains rejected; this does not reject standalone signed arithmetic generally. The ordinary `Array.Copy` path keeps source snapshot/read-before-write behavior. Status `SourceReviewed`; QA `Synthetic/NotRun`; no runtime or qualification claim. [Сценарии C202](../../TEST_TODO.md#c202--fg-04--m08--syntheticnotrun).

### C204 · FG-03/07 · C06 · signed Int32 logical right shift

Для одного signed Int32 formal source analysis, ordered BIR bound analysis и physical HWIR validation независимо принимают только точную `>>>` форму с folded signed literal count и одним exact formal ordinal. Ненулевой эффективный count допускает полный signed formal range и ранее доказанный same-block local alias; count маскируется `& 31`. `input >>> 20` ограничен `[0,4095]`, `input >>> -1` — `[0,1]`, `(input & 255) >>> 33` — `[0,127]`. Эффективный count 0 сохраняет ранее доказанный signed interval; полный signed Int32 input при count 0 или 16 превышает loop cap и типизированно отказывает. BIR сохраняет ordered `Reinterpret` → `ShiftRight` → `Reinterpret`; HWIR требует physical signed bitcast → `lshr32_mask5` → unsigned bitcasts с совпадающими origin и formal ordinal. Неподдержанная форма, count или identity сохраняет typed refusal. Статус `SourceReviewed`; QA `Synthetic/NotRun`, production/runtime/qualification не подтверждены. [Сценарии C204](../../TEST_TODO.md#c204--fg-0307--c06--syntheticnotrun).

### C206 · FG-03/07 · C06 · signed Int32 complement and negate

Source CFG, BIR and physical validation preserve signed Int32 unary `~` and unary `-` as distinct operations. A bare exact signed formal may flow through `~` when a later supported bound operation proves the final loop cap: `(~input) & 7` has maximum 7. Bounded unary negate is accepted only when the operand's full signed interval excludes `Int32.MinValue`; `-((input & 7) - 8)` gives `[1,8]`. `12 - ~(input & 3)` gives `[13,16]`. Any possible `Int32.MinValue` at the negate input refuses before a following mask, e.g. `(-(((input & 1) - 2147483647) - 1)) & 7`. Physical lowering uses signed `not` for complement and existing signed `sub(0,x)` for negate; no general unchecked-overflow inference is made. Status `SourceReviewed`; QA `Synthetic/NotRun`, no runtime/qualification claim. [Сценарии C206](../../TEST_TODO.md#c206--fg-03-07--c06--syntheticnotrun).

### C208 · FG-03/07 · C06 · signed Int32 dynamic OR/XOR

Source CFG, BIR and HWIR independently support signed Int32 OR/XOR with two dynamic operands when both recursively resolve to nonnegative intervals from the same exact formal ordinal. The result uses a conservative mask envelope covering every bit through the highest plausible set bit; existing literal cases retain their tighter bound. `input & 3` combined with `((input & 3) << 3)` by either OR or XOR yields `[0,31]`. Mixed formals, an operand that may be negative, type/width/signedness mismatch or a maximum over the loop cap retain typed refusal. Status `SourceReviewed`; QA `Synthetic/NotRun`; no runtime/production admission claim. [Сценарии C208](../../TEST_TODO.md#c208--fg-03-07--c06--syntheticnotrun).

### C209 · FG-03/07 · C06 · possible-bit precision

The three independent analyzers `TransactionFsmBir`, `TransactionLoopBound` and `RamControlBinding` carry optional possible-bit positions from nonnegative literal `&` through certified signed Int32 shifts (`<<`, `>>`, `>>>`), including five-bit masked and zero counts. OR/XOR unions known positions; when positional information is absent it falls back to the contiguous mask envelope. Sign, evaluation order, intermediate overflow and the exact witness `Maximum` remain part of the proof. Thus `(input & 3) | ((input & 3) << 3)` and the corresponding XOR refine from `[0,31]` to `[0,27]` using positions `0b00011` and `0b11000`; `((input & 2) << 33) | 1` has upper bound 5. Arithmetic and complement discard positional information. If this precision changes a previously saved wider bound, regenerate its report/certificate under the applicable pins; no schema or admission relaxation is implied. Status `SourceReviewed`; QA `Synthetic/NotRun`, no runtime claim. [Сценарии C209](../../TEST_TODO.md#c209--fg-03-07--c06--syntheticnotrun).

### C210 · FG-03/07 · C06 · signed Int32 dynamic AND

Source CFG, BIR and HWIR independently support signed Int32 AND when both dynamic operands recursively prove nonnegative ranges from one exact formal. The result intersects MayBits (with the certified contiguous-mask fallback when positional evidence is missing), and its maximum is bounded by both operand maxima and the numeric value of the intersected bit mask; lower bound remains 0. `(input & 13) & ((input & 7) << 1)` intersects `0b01101` and `0b01110`, giving maximum 12. Both literal AND operand orders `(input & 13)` and `(13 & input)` retain the same binding and physical semantics. Composition `((input & 13) & ((input & 7) << 1)) | 2` gives maximum 14. A possibly negative operand, mixed formal, type/width/signedness mismatch or mismatched physical maximum retains typed refusal. Status `SourceReviewed`; QA `Synthetic/NotRun`; no schema change or runtime claim. [Сценарии C210](../../TEST_TODO.md#c210--fg-03-07--c06--syntheticnotrun).

### C211 · FG-03/07 · C06 · signed Int32 AND with a negative-capable operand

The AND profile extends to two dynamic operands independently bound to one exact formal when at least one operand is proven nonnegative. It intersects MayBits (using `uint.MaxValue` for an operand that may be negative and lacks positional precision); the result maximum is capped by the intersected mask and by the maxima of nonnegative operands, never by the signed maximum of a negative-capable operand. `(~input) & (input & 7)` yields `[0,7]`; `((input & 7) - 4) & ((input & 3) << 1)` yields `[0,6]`. Two possibly negative operands, mixed formal ordinals, intermediate overflow or a modified physical shape/maximum retain typed refusal. Literal AND and strict OR/XOR profiles remain unchanged. Status `SourceReviewed`; QA `Synthetic/NotRun`; no schema or runtime claim. [Сценарии C211](../../TEST_TODO.md#c211--fg-03-07--c06--syntheticnotrun).

### C217 · FG-03/07 · C06 · XOR of strictly negative signed Int32 operands

Source, BIR and physical validation accept dynamic XOR when both operands are strictly negative and resolve to the same exact formal. Complementing both operands preserves XOR. The proof combines possible bits from the complemented signed minima and returns a conservative nonnegative interval. `(~(x & 7)) ^ (~(x & 3))` and `(~(x & 3)) ^ (~((x & 1) << 2))` both yield `[0,7]`. Mixed signs, mixed formals, dynamic negative OR and mismatched physical shape or maximum retain typed refusal. Existing nonnegative and literal profiles remain in force. Status `SourceReviewed`, CLI Debug `BuildConfirmed` at the recorded tree, QA `Synthetic/NotRun`. [Сценарии C217](../../TEST_TODO.md#c217--fg-0307--c06--syntheticnotrun).

### C216 · FG-03/04/07/11 · control and memory proof

Source and executable SSA address analysis preserve a third exceptional visit before the affine tail. The ordered proof checks signed intermediate values and the final latch. `TransactionAddressRange` records `ThirdSeed` with the existing prefix and tail fields. The RAM calendar and short-horizon cases are described in [Ф04](04-loop-banking.md#c216--fg-03040711--m13a17--three-exceptional-visits). The named CLI Debug build passed at the recorded tree. Functional vectors remain `Synthetic/NotRun`. [Сценарии C216](../../TEST_TODO.md#c216--fg-03040711--m13a17--syntheticnotrun).

### C214 · FG-03/07 · C06 · signed Int32 dynamic multiplication

Source CFG, BIR and HWIR independently support multiplication of two proven signed Int32 expressions from one exact formal. The interval proof evaluates all four endpoint products in Int64 and rejects any result outside Int32 before an outer mask can apply. The result retains a conservative interval and drops positional bit information. `(x & 7) * (x & 3)` yields `[0,21]`. `((x & 7) - 4) * ((x & 3) - 2)` yields `[-6,8]`. `((x & 3) - 4) * ((x & 1) - 2)` yields `[1,8]`. Mixed formals, unsupported types, intermediate overflow and a mismatched physical maximum retain typed refusal. The final loop maximum must still satisfy the existing cap. Status `SourceReviewed`, QA `Synthetic/NotRun`. [Сценарии C214](../../TEST_TODO.md#c214--fg-03-07--c06--syntheticnotrun).

<a id="c236--fg-04--m11--conditional-index-composition"></a>

### C236 · FG-04 · M01 · conditional index composition

Pure conditional index values with matching arms and total predicates can participate in enclosing masks and scalar operations. Both arms contribute to the possible-bit join; existing helper, identity and effect gates remain. For `(condition ? (i & 3) : (i & 7)) & 3`, the result is bounded by 3. Ref or effectful arms retain refusal. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C236 vectors](../../TEST_TODO.md#c236--fg-04060711--m01m11m13a17--syntheticnotrun).

<a id="c237--fg-04--m11--nonnegative-signed-index-division"></a>

### C237 · FG-04 · M01 · nonnegative signed index division

A built-in Int32 AND with a nonnegative literal proves a nonnegative dividend. The source index bit and numeric-bound paths can use the existing power-of-two transfer for signed division and remainder. `(i & 31) / 4` is bounded by 7 and `(i & 31) % 4` by 3. Other signed dividends retain conservative index treatment. Final depth and ordinary address admission still apply. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C237 vectors](../../TEST_TODO.md#c237--fg-020410--t11m01--syntheticnotrun).

### C239 · FG-04 · M01 · arithmetic bit bounds

The source index analysis carries guaranteed and possible one-bits through bitwise joins, addition, subtraction and multiplication by a constant. Carry and borrow are tracked conservatively. The transaction address interpreter propagates corresponding SSA bounds and signed shift bits. Dynamic products without a constant retain conservative bounds. Analysis budgets and ordinary address admission remain in force. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C239 vectors](../../TEST_TODO.md#c239--fg-040711--m01a12m13a17--syntheticnotrun).

### C240 · FG-04 · M01 · dynamic product bits

The source ProductMask and transaction MultiplyBits propagate Must/May bits through signed Int32 products. The transaction proof accepts up to eight possible multiplier row bits for a dynamic operand. Each possible row contributes to May and only guaranteed rows contribute to Must. Carry propagation remains conservative. A wider dynamic multiplier returns unknown bounds. Constant products retain the existing path. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C240 vectors](../../TEST_TODO.md#c240--fg-040711--m01a12m13a17--syntheticnotrun).

### C242 · FG-04 · M01 · unary index bits

Built-in integral complement swaps and inverts Must/May. Unchecked signed Int32 negation uses wrapping two's-complement addition. The transaction interpreter and source index proof retain conservative bit bounds. Checked negation remains subject to existing proof or refusal. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C242 vectors](../../TEST_TODO.md#c242--fg-040711--m01a12m13a17--syntheticnotrun).

### C243 · FG-04 · M01 · negative power-of-two remainder

For a proven nonnegative Int32 masked dividend, remainder by a negative power of two has the same low-bit bound as the positive divisor. The quotient is negative and must not use that nonnegative transfer. Final depth checks remain. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C243 vectors](../../TEST_TODO.md#c243--fg-100204--t11m01--syntheticnotrun).

### C244 · FG-04 · M01 · secondary induction trees

Roslyn TrySecondaryInductionExtent and transaction TrySecondary accept up to four distinct sources per transform. Each expanded tree has a 256-call budget and depth below eight. Cycles, unsupported transforms and budget exhaustion retain conservative bounds or refusal. Signed Int32 intermediate and latch checks remain. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C244 vectors](../../TEST_TODO.md#c244--fg-040711--m01a12m13a17--syntheticnotrun).

### C245 · FG-04 · M01 · unary secondary transforms

Source dependent transforms and transaction SSA normalize `-x` to `0-x` and `~x` to `-1-x`. Each unary transform consumes an arithmetic stage. Signed Int32 intermediate bounds must remain representable. Existing secondary tree budgets and cycle rejection remain. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C245 vectors](../../TEST_TODO.md#c245--fg-040711--m01a12m13a17--syntheticnotrun).

### C247 · FG-03/04 · direct conditional index captures

The source index dataflow records Int32 capture bits at their definition point. Direct array index references use the captured snapshot. Region ancestry and all reachable predecessors must agree on availability. Writes and aliases invalidate captured facts. Unknown or unsafe captures retain conservative bounds. For `a[c ? (i&3) : (j&3)]` in a cyclic RAM path, both arms bound the index to 0..3. The final bank depth and SSA address must be proved separately. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C247 vectors](../../TEST_TODO.md#c247--fg-0304--syntheticnotrun).

### C251 · FG-04 · M01 · composed captured index

PureIndexValue admits captured Int32 references in pure array-index expressions only when BoundCapture identifies a safe region binding. Index uses may be nested inside arithmetic. Capture definitions must themselves pass the capture-free purity check. Other uses mark the capture unsafe. Mask joins the captured snapshots and carries an overapproximation through the enclosing operation. Missing predecessor facts, region exits and writes invalidate the proof.

For `a[(c ? (i & 3) : (j & 3)) + 4]`, both branches produce indices in [4,7] at depth 8. Check final SSA addresses and bank depth independently. Unknown captures retain conservative bounds. General CFG diamond writeback scheduling remains unsupported. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C251 vectors](../../TEST_TODO.md#c251--fg-04--m01--syntheticnotrun).

### C256 · FG-04 · M01 · nested pure captures

Nested capture definitions used by array indices are resolved from dependency leaves toward their roots. Every capture must be pure, in a known region and used only by an accepted pure index or capture definition. Cycles, missing dependencies and transitive users of unsafe captures remain unbound. The final Mask is an overapproximation and missing incoming values keep the conservative bound. This extends the direct captured receiver/index work in C247/C250/C251 without changing alias or region rules. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C256 vectors](../../TEST_TODO.md#c256--fg-04--m01--syntheticnotrun).

### C262 · FG-04 · M01 · captured values in by-value Int32 locals

A captured value may feed an Int32 local initializer or assignment when the reference is a pure expression, the destination is by-value Int32 and the value identity matches the assignment. The capture dependency is then discharged leaf-to-root and its mask propagates through the local. Other uses, writes, region escapes and unknown inputs invalidate the proof. Final index bounds remain conservative when any dependency is unresolved. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C262 vectors](../../TEST_TODO.md#c262--fg-04--m01--syntheticnotrun).

### C262 · уточнение захваченных локальных значений

Для захваченного значения проверяется точный узел присваивания или инициализатора переменной: значение ссылки должно совпасть с правой частью, цель должна быть by-value Int32, а целое выражение должно оставаться чистым. Это ограничивает допустимые uses; остальные сохраняют unsafe и conservative результат. [C262 сценарии](../../TEST_TODO.md#c262--fg-04--m01--syntheticnotrun).

### C264 · FG-04 · M08 · captured Array.Copy count facts

When Roslyn emits a CFG with pure Int32 captures and matching by-value local initialization, the index dataflow carries mask, upper and lower bounds from capture to local before invalidation. An upper bound of 8 or 16 can prove a copy count of 16 instead of the looser mask-derived 24. The existing Array.Copy TryResolveCount still decides admission. This profile is conditional on the actual CFG shape. Unknown captures or absent bounds keep the previous refusal. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C264 vectors](../../TEST_TODO.md#c264--fg-04--m08--syntheticnotrun).

### C265 · FG-04 · M08 · captured Array.Copy scalar arguments

For framework Array.Copy, pure scalar capture references may be preserved at their direct argument evaluation sites. OffsetRange first uses the exact argument's numeric upper bound when it is within 0..16, then intersects that bound with the possible-bit mask. A mask-only upper bound remains the fallback. Evaluate scalar arguments in source order, including a named length supplied first. Validate count before checking offset plus count against each extent. This path does not bind array receiver captures. Admission still requires resolved byte-array backings and separate count and backing extent checks. If the expected CFG is absent or facts are unknown, the previous refusal remains. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C265 vectors](../../TEST_TODO.md#c265--fg-04--m08--syntheticnotrun).

### C269 · FG-01/04 · M08 · captured Array.Copy receiver

TransactionArrayCopy retains the exact flow-capture reference for a direct framework Array.Copy receiver, including an implicit reference conversion to System.Array. TransactionLocalReceivers binds it to a by-value byte[] formal only when capture definitions and uses are proven in one declaring region, receiver uses are supported, and every incoming path reaches a definition. C271 extends the capture group to multiple definitions only when every definition has the same captured type and canonical backing and all incoming paths are covered. RoslynMemoryAccessAnalysis and TransactionBoundaryProjector use this same backing identity. Unknown identity, aliases, escape, unsupported uses or incomplete paths retain refusal. This is separate from C265 scalar offset/count capture bounds. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C269/C271 vectors](../../TEST_TODO.md#c269-c271--fg-0104--m01m08--syntheticnotrun).

### C270 · FG-01/04 · M01/M08 · immutable local view capture

An immutable local byte[] view of an admitted formal resolves through TransactionStorageIdentity to the same canonical backing. It does not create another logical bank or SSA version chain. C269/C271 receiver captures of that view preserve this backing. Mutable/reassigned views, escapes, ambiguous backing, unsupported receiver uses and non-byte-array storage remain refused. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C270 vectors](../../TEST_TODO.md#c269-c271--fg-0104--m01m08--syntheticnotrun).

### C276 · FG-03/04 · C03/C04/C06/M01 · promoted 16-bit loop bounds

The transaction FSM and loop bound proof preserve promoted short, ushort and char ranges through exact signed or zero extension. PromotedRange uses TryGetBuiltInConversion for 8-bit and 16-bit non-bool integer conversion to Int32, including checked explicit widening when the full source range fits. Helper for and while proofs share FormalRange and retain their separate expansion budget of 256. The hardware control binding independently checks the corresponding HWIR conversion and formal identity. Range arithmetic remains subject to the existing expression depth and work limits, the iteration ceiling of 65534 and EdgeCeiling. A raw ushort maximum of 65535 is outside the ceiling. A bound such as n & 15 can fit if the source and HWIR proofs agree. Unsupported conversions, ambiguous formals and out-of-range expressions retain refusal. Status SourceReviewed, QA Synthetic/NotRun. [C276 vectors](../../TEST_TODO.md#c276--fg-0304--c03c04c06m01--syntheticnotrun).

### C278/C280 · FG-03/04 · C03/C04/C06/M01 · dynamic descending floor and local operands

A descending counter can use a proved nonnegative dynamic floor from one formal input expression. The minimum floor bounds the longest run. Apply the strict or inclusive comparison adjustment once. The actual comparison remains dynamic and can execute zero trips. When both comparison operands are locals, latch direction proposes the counter and the independent carry proof checks its step and invariant bound. Nested affine operands may resolve through unique earlier standalone definitions in the same block. Escaping, reassigned or ambiguous locals and unproved incoming edges retain refusal. Bounds remain subject to IterationLimit 65534 and EdgeCeiling. Status SourceReviewed, QA Synthetic/NotRun. [C278/C280 vectors](../../TEST_TODO.md#c278c280--fg-0304--c03c04c06m01--syntheticnotrun).

### C282 · FG-03/04 · C03/C04/C06/M01 · nested mask bounds

Source, BIR and HWIR range proofs allow an intermediate nonnegative Int32 mask through int.MaxValue. The final proved extremum must still fit IterationLimit 65534 and the trip and edge ceilings. For example, i > (n & 65535) can use the minimum floor, and i < ((n & 65535) & 7) can use the outer bound. i < (n & 65535) remains outside the final ceiling. Unsupported operands and negative masks retain refusal. Status SourceReviewed, QA Synthetic/NotRun. [C282 vectors](../../TEST_TODO.md#c282--fg-0304--c03c04c06m01--syntheticnotrun).

### C284 · FG-03/04 · C03/C04/C06/M01 · signed input before shifts

The source, BIR and HWIR range proofs can start from the full signed Int32 formal before a proved shift. A later mask can bound the final expression. Examples include (n >> 8) & 255 and (n >> (n & 31)) & 7. Shift counts use their low five bits, so 0 and 32 both mean zero shift. Dynamic counts and values must retain the same formal identity. Left shift and arithmetic overflow checks, expression budgets, final extrema and trip and edge ceilings remain. Status SourceReviewed, QA Synthetic/NotRun. [C284 vectors](../../TEST_TODO.md#c284--fg-0304--c03c04c06m01--syntheticnotrun).

### C287 · FG-03/04 · C03/C04/C06/M01 · negative mask literals

Source, BIR and HWIR range proofs accept a negative Int32 mask only when the operand is already proved nonnegative. C290 preserves the unary literal mask as a signed constant in BIR. For (n & 255) & ~7 the inner mask establishes the range and the outer mask clears bits. Possible bits are intersected with the literal. A negative mask on an unproved signed source retains refusal. The same formal identity, proof budgets and final trip and edge ceilings remain. Status SourceReviewed, QA Synthetic/NotRun. [C287 vectors](../../TEST_TODO.md#c287--fg-0304--c03c04c06m01--syntheticnotrun).

### C290 · FG-03/04 · C03/C04/C06/M01 · signed literal masks in BIR

For built-in unchecked Int32 AND, the scalar lowerer emits an exact Roslyn constant value for a unary complement or minus applied to an Int32 literal. Both operand orders use the same path. This preserves the signed mask for the C287 nonnegative-source proof. Other unary expressions retain normal lowering. Status SourceReviewed, QA Synthetic/NotRun. [C290 vectors](../../TEST_TODO.md#c290--fg-0304--c03c04c06m01--syntheticnotrun).

### C293-C297 · FG-04/06 · C11/M11/A08 · guarded forwarding and address alternatives

TransactionBlockOrder.NeedsForwarding validates an ordered write/read pair in one bank and reads both guard IDs from the admitted Effects. A same-block proof of disjoint guards can omit that earlier write's producer dependency. C294 correlates exact SSA comparison pairs for ==, !=, <, <=, > and >=, both orientations and identical SSA operands. C295 decodes signed and unsigned 8/16/32/64-bit literals and correlates repeated thresholds on the same SSA value. C296 also compares signed Int32 Select address trees. Up to seven splits may establish disjoint leaves using constants or the comparison facts in C297. C297 reuses a guard's exact SSA comparison when proving address leaves differ, including x != y addresses and x < 8 against addresses x and 12. The shared resolver has a 64-visit limit and at most six opaque Boolean atoms. Unsupported definitions, unknown values and exhausted budgets preserve forwarding. Read hold semantics, physical port reservations and atomic write commit are unchanged. This does not prove cross-iteration dependencies or enable FG-06 replay. Status SourceReviewed, QA Synthetic/NotRun. [C293-C297 vectors](../../TEST_TODO.md#c292-c297--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C298 · FG-04/06 · C11/M11/A08 · bitwise address separation

TransactionBlockOrder supplies address definitions and typed literal decoding to the shared guard resolver. For a conditional same-block write/read pair, it can establish that addresses cannot match from their low six bits under every jointly active Boolean assignment. The proof covers bounded signed Int32 bit expressions including bitwise operations, Add/Subtract, Copy, UnaryPlus, OnesComplement, literal shifts and Select. It is limited to 256 bit evaluations and recursive depth below 32. Unknown input bits are correlated only for the same phase-local SSA value and bit. If the proof is unavailable or exceeds a bound, forwarding stays conservative. This does not change read hold behavior, port reservation, atomic commit or loop-carried dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C298 vectors](../../TEST_TODO.md#c298--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C299 · FG-04/06 · C11/M11/A08 · multiply and negate address bits

The shared low-bit address proof extends TryBit to signed Int32 Multiply for the six bank-relevant low bits. It computes truncated shifted rows under the same SSA assignment masks. Negate uses two's-complement carry propagation, and fixed-zero AND or fixed-one OR bits avoid expanding irrelevant operands. For ((i * 3) & 7) and ((i * 3 + 2) & 7), the proof establishes distinct addresses. Work remains bounded to 256 bit evaluations and depth below 32. Unknown or unsupported inputs keep forwarding conservative. Transaction admission, hold, port and commit rules do not change. Status SourceReviewed, QA Synthetic/NotRun. [C299 vectors](../../TEST_TODO.md#c299--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C301 · FG-04/06 · C11/M11/A08 · 32-bit reinterpret and dynamic shifts

TryBit now follows signed and unsigned 32-bit words through exact reinterpret conversions. Dynamic shift counts are partitioned by their five low bits using the same Boolean assignment atoms; negative counts therefore follow C# masking, and counts 0 and 32 both mean zero shift. Arithmetic right shift propagates the sign bit, while logical right shift zero-fills. This extends only the bounded same-phase address separation proof. Exceeded budgets and unsupported conversions retain conservative forwarding. No admission, port, commit or loop-carried dependency change. Status SourceReviewed, QA Synthetic/NotRun. [C301 vectors](../../TEST_TODO.md#c301--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C302 · FG-04/06 · C11/M11/A08 · guarded low-bit collision filtering

TryBit filters address collision candidates by the Boolean assignments already proved in the guards. For guard x == 2, addresses ((x + 1) & 7) and 2 have no jointly active equal low-bit assignment. A guard x == y can similarly constrain the low-bit comparison of x & 7 and (y + 1) & 7. The proof checks each of the six bank-relevant bits under shared assignments. Equal low six bits remain a possible collision and do not establish full Int32 address equality. If any candidate collision remains, or the proof is unsupported or over budget, forwarding remains conservative. No change to admission, hold, port, commit or loop-carried behavior. Status SourceReviewed, QA Synthetic/NotRun. [C302 vectors](../../TEST_TODO.md#c302--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C300/C304 · FG-04 · M01/C11 · finite transaction address sets

CheckTransactionAddresses resolves a bounded union of cells from same-block signed Int32 Select trees without first invoking TransactionLoopBound.Derive. Copy and UnaryPlus can forward the union; proven leaves must already fit the target bank. C304 propagates the possible sets through Add, Subtract and Multiply above Select. Both operand sets must contain only values 0..63, the per-access pair budget is 4096, and every pair result must fit the actual bank. Otherwise the selection proof falls through to the existing conservative path. For an eight-cell bank, flag ? 3 : 4 yields {3,4}; (flag ? 1 : 2) * 2 yields {2,4}, and (flag ? 3 : 4) - 2 yields {1,2}. Bank depths remain powers of two from 2 through 64; depth five is rejected. The executable BIR address check remains independent. Status SourceReviewed, QA Synthetic/NotRun. [C300/C303/C304 vectors](../../TEST_TODO.md#c300c303c304--fg-04--m01c11--syntheticnotrun).

### C303 · FG-04 · M01/C11 · composed helper slice ranges

RoslynMemoryAccessAnalysis.TrySliceRange adds a composed fallback for receiver helper slice indices. It forms an envelope across a conditional and nonnegative Int32 Add/Subtract/Multiply ranges, with recursion depth at most four, checked intermediate range bounds and final extent validation. The original expression and branch guards remain in executable BIR, which validates independently. For example, (i & 3) * 4 has range 0..12 and fits a 16-cell extent. Unknown, negative, overflowing, over-depth or out-of-extent ranges keep the existing refusal. Status SourceReviewed, QA Synthetic/NotRun. [C300/C303/C304 vectors](../../TEST_TODO.md#c300c303c304--fg-04--m01c11--syntheticnotrun).

### C305 · FG-04 · M01/C11 · narrow integer masks

TryMaskedAddress and IsPureIntExpression admit built-in unary plus, unchecked minus and bitwise complement, plus exact built-in promotion from 8/16-bit scalar locals or formals to Int32. Calls, mutable references, user-defined conversions and faulting expressions remain outside the proof. In TryBit, an admitted signed or unsigned widening preserves the low byte, which is sufficient for bank address bits. Source range envelopes and executable BIR validation remain separate. Status SourceReviewed, QA Synthetic/NotRun. [C305 vectors](../../TEST_TODO.md#c305--fg-04--m01c11--syntheticnotrun).

### C306 · FG-04 · M01/C11 · conditional and bitwise cell sets

The source mask range proof accepts a non-ref conditional whose condition is a Boolean local or formal by value and whose two Int32 branches are both pure. Transaction address analysis propagates the resulting possible cell sets through built-in bitwise AND, OR and XOR after Select, subject to the existing budgets and bank bounds. For a same-block helper and depth eight, ((flag ? 3 : 4) ^ 1) & 7 yields {2,5}. The source envelope is still validated independently against executable BIR. Unsupported conditions, impure branches, out-of-range results or exhausted work retain the existing fallback. Status SourceReviewed, QA Synthetic/NotRun. [C300/C303/C304/C305/C306 vectors](../../TEST_TODO.md#c306--fg-04--m01c11--syntheticnotrun).

### C307 · FG-04/06 · C11/M11/A08 · strict guard chains

The shared guard proof propagates strict ordering facts through comparisons on exact SSA operands. A strict chain such as x < y and y <= z excludes x == z and rules out the incompatible outcomes of a later comparison on that same pair. Two non-strict relations x <= y and y <= z still allow all three values to be equal, so they do not prove disjointness. These facts can filter same-block address-collision candidates and remove a forwarding producer only when no feasible collision remains. Unknown operands, unrelated pairs and exhausted budgets preserve forwarding. No changes to hold, ports, commit or loop-carried dependencies. Status SourceReviewed, QA Synthetic/NotRun. [C307 vectors](../../TEST_TODO.md#c307--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C308 · FG-04 · M01/C11 · typed address mask seeds

CheckTransactionAddresses seeds 32-bit May masks for ZeroExtend and SignExtend from 1/8/16-bit source values, so byte/ushort formals, locals and block arguments retain the bounds implied by their validated conversion. ZeroExtend uses the source-width mask; SignExtend conservatively permits the full word. Unsigned 32-bit state values are seeded as full-word possibilities. Narrow expressions masked with & 7 can use these facts through joins. A Select with an unsafe unmasked branch, such as flag ? (byteValue & 7) : 255 for an eight-cell bank, still fails the range proof. Status SourceReviewed, QA Synthetic/NotRun. [C308 vectors](../../TEST_TODO.md#c308--fg-04--m01c11--syntheticnotrun).

### C309 · FG-04/06 · C11/M11/A08 · paired forward-join address sets

For an immediate forward join with two to eight incoming predecessors, CheckTransactionAddresses can resolve a complete address cell set separately for each parent. TransactionAddressRange stores the join identity and parent-to-cell map. TransactionBlockOrder.IntersectsInPhase proves disjointness only when both accesses have complete maps for the same join and every corresponding parent pair is disjoint. A cross-parent union overlap therefore does not block a valid paired proof. Partial or unmatched partitions, backedges, unknown leaves and exhausted work use the existing conservative path. This feeds the existing NeedsForwarding decision and changes no admission or physical RAM behavior. Status SourceReviewed, QA Synthetic/NotRun. [C309/C311 vectors](../../TEST_TODO.md#c309c311--fg-04060711--c11m11a08a12m13--syntheticnotrun).

### C310 · FG-04 · M01 · finite local index sets

`RoslynMemoryIndexDataflow` now retains a bounded finite set of proven non-negative index values for pure Int32/UInt32 constants, locals, captures, conversions, unary plus and bounded arithmetic or bitwise operations. Conditional arms and all-path CFG joins union the sets, while unsupported, impure, negative or out-of-domain values clear the fact. `RoslynMemoryAccessAnalysis` uses the minimum-to-maximum hull only after the complete finite set is known and keeps the existing extent and offset checks. Values outside 0..63 and unknown inputs retain the prior mask, induction or refusal path. Status SourceReviewed, QA Synthetic/NotRun.

### C314 · FG-04 · M01 · unary index value sets

Finite index propagation accepts a built-in pure unary minus when every resulting value remains in the non-negative 0..63 profile. Any negative result, unsigned wrap, overloaded operator or unknown operand clears the finite set and retains the prior conservative analysis. Status SourceReviewed, QA Synthetic/NotRun.

### C315 · FG-04 · M01 · constant shift index sets

Finite index propagation accepts built-in left, arithmetic-right and unsigned-right shifts with a constant count from 0 through 31 when the pure left operand has a finite set and every result remains in 0..63. Overflow, wrapping, variable shift counts and unknown operands clear the fact. Status SourceReviewed, QA Synthetic/NotRun.

### C316 · FG-04 · M01 · finite shift-count sets

C315 now accepts a pure Int32 finite set as the shift count, provided every count is below 32. The cross-product of source values and counts is bounded by the existing finite-set work budget and each result must remain in 0..63. Unknown counts and out-of-range counts retain conservative analysis. Status SourceReviewed, QA Synthetic/NotRun.

### C317 · FG-04 · M01 · finite division and remainder index sets

Finite index propagation evaluates built-in Int32/UInt32 division and remainder over finite non-negative operand sets. A possible zero divisor, unsupported conversion, overflow form or unknown operand clears the proof. The purity gate admits only built-in unchecked Int32/UInt32 operands. Every quotient and remainder must remain in 0..63. Status SourceReviewed, QA Synthetic/NotRun.

### C318 · FG-04/07/11 · C11/M13 · bounded BIR division cells

The transaction address proof mirrors C317 for BehavioralOpcode.Divide after Select/phi reconstruction. Every operand pair is evaluated within the existing work budget, a zero divisor rejects the proof, and every quotient must fit the target bank. The ordinary mask and conservative ordering paths remain unchanged. Status SourceReviewed, QA Synthetic/NotRun.

### C319 · FG-04/07/11 · C11/M13 · bounded BIR shift cells

The BIR address-cell convolution now mirrors finite source shift proofs for `ShiftLeft` and arithmetic `ShiftRight`. Every shift count must be in 0..31 and every result must fit the bank. Unsupported, overflowing or unknown pairs preserve the existing mask and conservative scheduling paths. Status SourceReviewed, QA Synthetic/NotRun.

### C320 · FG-04 · M01 · finite increment/decrement CFG transfer

Pure unchecked local increment and decrement operations now preserve finite index sets across CFG updates. The purity gate admits only built-in unchecked local updates. State transfers use the post-update value, while postfix expressions preserve the old address value. Each prior value is shifted by one, and any negative or out-of-profile result clears the fact. Checked, lifted, overloaded and non-local forms retain the existing conservative behavior. Status SourceReviewed, QA Synthetic/NotRun.

### C321 · FG-04 · M01 · postfix index evaluation order

Array index scanning records a postfix increment/decrement read before the local update, while prefix forms record it after the update. The finite-set state transfer still commits the new local value. This preserves C# evaluation order and storage visibility without widening the accepted operation profile. Status SourceReviewed, QA Synthetic/NotRun.

### C322 · FG-04 · M01 · finite compound index updates

Pure unchecked local compound assignments preserve finite index sets for Add, Subtract, Multiply, Divide, Remainder and built-in bitwise operations. The old target set is combined with the finite RHS set, with zero divisors and out-of-profile results rejecting the proof. Checked, overloaded, lifted and non-local forms remain conservative. Status SourceReviewed, QA Synthetic/NotRun.

### C323 · FG-04 · M01 · UInt32 FlowCapture finite sets

FlowCapture registration, purity and by-value initializer tracking now preserve UInt32 captures alongside Int32 captures. Capture regions, alias invalidation and finite-cell joins remain unchanged, and signedness is retained by the existing normalization path. Unknown or impure capture uses remain conservative. Status SourceReviewed, QA Synthetic/NotRun.

### C324 · FG-04 · M01 · UInt32 array-index snapshots

The array-index scan now records pure UInt32 index expressions in the same read snapshot path as Int32, including capture-backed finite sets. This preserves range analysis and evaluation order without widening storage identity or accepting unknown UInt32 values. Status SourceReviewed, QA Synthetic/NotRun.

### C325 · FG-04 · M01 · UInt32 increment consumer path

The bounded memory visitor now admits pure unchecked UInt32 local increments alongside Int32 before invoking the existing Access proof. Decrement, checked and overloaded forms retain their prior guards. This completes the UInt32 index snapshot path without changing memory identity or region contracts. Status SourceReviewed, QA Synthetic/NotRun.

### C326 · FG-04 · M01 · UInt32 increment CFG transfer

The index dataflow scanner now classifies pure unchecked UInt32 standalone increments as local updates, so C323/C324 finite capture and snapshot facts survive the state transition. Other increment forms retain their existing handling. Status SourceReviewed, QA Synthetic/NotRun.

### C327 · FG-04 · M01 · finite compound shift updates

Pure unchecked local compound assignments `<<=`, `>>=` and `>>>=` now preserve finite index sets. The old target cells are crossed with shift-count cells, counts outside 0..31 reject the proof, and every result must remain in bank cells 0..63. Checked, lifted, overloaded and non-local forms retain conservative behavior. Status SourceReviewed, QA Synthetic/NotRun.

### C328 · FG-04 · M01 · compound shift boundary admission

The transaction boundary maps built-in unchecked shift updates to existing opcodes. The original mapping alone did not preserve the signed logical-right-shift envelope or Int32 count for UInt32 locals. C354 corrects the local and helper paths. Byte-bank shifts retain their separate admission gates. Status SourceReviewed, QA Synthetic/NotRun.

### C330 · FG-04 · M04 · constant-array length left-shift range

`OwnedConstantLookup.TryIndexRange` now proves a built-in left shift of a bounded nonnegative index expression when the effective C# count is folded with the source width mask and the maximum shifted value remains below the result-type limit. Negative inputs, unsupported counts and overflow retain the existing refusal. This extends the existing immutable 1..256 constant-array `.Length` path without changing array shape or storage identity. Status SourceReviewed, QA Synthetic/NotRun.

### C331 · FG-04 · M04 · constant-array length division range

`OwnedConstantLookup.TryIndexRange` now carries bounded nonnegative `/` and `%` expressions for immutable constant-array indexes when both operands have the same built-in type and the divisor range is strictly positive. Quotient and remainder extrema are checked against the signed or unsigned result limit. Zero, negative and overflowing divisor cases retain typed refusal. Status SourceReviewed, QA Synthetic/NotRun.


### C338 · FG-04 · M04 · conditional constant-array index range

`OwnedConstantLookup.TryIndexRange` now carries a non-ref conditional index when both arms have the exact result type, the predicate is a pure Boolean parameter/local/literal or identity conversion, and both arm ranges remain within the signed or unsigned result limit. The resulting range is the arm hull. Unsupported predicates, mismatched arm types, negative or overflowing arms retain typed refusal. Array shape and storage identity remain unchanged. Status SourceReviewed, QA Synthetic/NotRun.


### C339 · FG-04 · M04 · unary-plus constant-array index range

`OwnedConstantLookup.TryIndexRange` now preserves a proven index range through a built-in non-lifted unary plus with the same operand and result type. The existing signed or unsigned bounds remain authoritative, while overloaded, lifted, mismatched or out-of-range forms retain typed refusal. Array shape and storage identity remain unchanged. Status SourceReviewed, QA Synthetic/NotRun.


### C340 · FG-04 · M04 · checked bounded index arithmetic

`OwnedConstantLookup.TryIndexRange` now admits built-in checked `+`, `-` and `*` when the exact BigInteger candidate interval remains inside the signed or unsigned result type. Checked semantics therefore agree with the proven mathematical interval, while any possible overflow, lifted or overloaded operation retains typed refusal. Array shape and storage identity remain unchanged. Status SourceReviewed, QA Synthetic/NotRun.


### C341 · FG-04 · M04 · checked bounded division and remainder

`OwnedConstantLookup.TryIndexRange` now admits checked built-in `/` and `%` when the dividend is proven nonnegative, the divisor interval is strictly positive and the exact quotient or remainder remains inside the result type. The excluded checked overflow case therefore cannot occur. Zero, negative or lifted and overloaded forms retain typed refusal. Status SourceReviewed, QA Synthetic/NotRun.


### C342 · FG-04 · M04 · bounded constant bitwise index range

C342 introduced bounded bitwise index ranges. C352 replaces candidate enumeration with bit DP for two nonnegative intervals under the shared work budget. Status SourceReviewed, QA Synthetic/NotRun.


### C343 · FG-04 · M04 · exact constant bitwise-and range

C343 added exact ranges for constant bitwise AND. C352 supersedes enumeration with bounded bit DP for two nonnegative intervals. A single proven nonnegative operand still permits the conservative AND fallback. Status SourceReviewed, QA Synthetic/NotRun.


### C346 · FG-04/10 · M01/T13 · checked compound bitwise updates

`RoslynMemoryIndexDataflow.PureIndexValue` now admits checked built-in local `&=`, `|=` and `^=` updates. Existing finite-cell, mask and identity transfer paths consume these updates, while checked compound arithmetic with possible overflow remains conservative. Storage identity, evaluation order and state visibility are unchanged. Status SourceReviewed, QA Synthetic/NotRun.


### C347 · FG-02/04/10 · M01/T13 · checked compound bitwise lowering

`RoslynScalarOperationFacts` and `BehavioralScalarExpressionLowerer` now admit checked integral local `&=`, `|=` and `^=` when target, value and result types match exactly and both compound conversions are identity conversions. The existing binary BIR opcode path is reused, preserving local identity and update order. Other checked compound arithmetic remains unchanged. Status SourceReviewed, QA Synthetic/NotRun.


### C348 · FG-03/04/10 · M01/T13 · checked bitwise transaction locals

`TransactionBoundaryProjector.LocalUpdate` now admits the C347 checked integral `&=`, `|=` and `^=` profile for Int32/UInt32 local targets. The existing BIR update opcode and identity-conversion guards remain in force. Checked arithmetic and byte-bank updates keep their prior boundaries. Status SourceReviewed, QA Synthetic/NotRun.


### C349 · FG-04/10 · M01/T13 · checked constant byte-bank bitwise update

`TransactionBoundaryProjector.BankUpdate` admits checked byte-bank `&=`, `|=` and `^=` only when the promoted Int32 RHS is an integer constant in `0..255`. The zero-extended byte and constant therefore remain inside byte range before the existing truncate conversion. Dynamic or out-of-range RHS and other checked operators retain refusal. Status SourceReviewed, QA Synthetic/NotRun.


### C350 · FG-04/10 · M01/T13 · checked byte-bank identity arithmetic

The bounded checked byte-bank gate now also admits constant `+= 0`, `-= 0` and `*= 0/1`, whose results are provably inside byte range. The existing update path is reused. Other checked arithmetic, dynamic RHS and non-byte-safe constants retain refusal. Status SourceReviewed, QA Synthetic/NotRun.


### C351 · FG-04/10 · M01/T13 · finite index transfer

The index dataflow distinguishes pure expressions from direct local updates. Checked integral bitwise transfer uses the shared Roslyn predicate. Nested side effects cannot be replayed as pure values, and prefix and postfix reads retain their respective snapshots. Finite pair evaluation consumes the shared work budget. SourceReviewed, Synthetic/NotRun.

### C352 · FG-04 · M04 · bitwise interval bounds

Constant-array index proof computes exact extrema for independent nonnegative operand intervals using up to 16 tight-bound states per bit. Width is limited to 1–64 and visited states consume the shared 2048 budget. A single nonnegative operand permits the conservative AND bound. Unknown or over-budget cases retain refusal.

### C354 · FG-02/03/04/10 · C12/M01/T01 · transaction shifts

Int32/UInt32 local updates accept Int32 shift counts through the scalar shift lowerer. Signed logical right shift reinterprets the left operand as unsigned, shifts, then restores its type. Helper local and field updates and admitted return continuations preserve the bound operand and evaluation order. Byte-bank admission remains separate. SourceReviewed, Synthetic/NotRun.


### C356 · FG-04/06/07/11 · M01/C11/A08/M13 · finite shift addresses

Finite shift proofs use C# count masking with `count & 31` for 0..63 cells. Source dataflow and the independent BIR address interpreter check each result against the cell or bank bounds. Bounded Int32/UInt32 Select, phi and same-width reinterpret paths preserve proved cells. Unknown or over-budget values retain conservative behavior. RAM latency, forwarding and commit rules remain unchanged. SourceReviewed, Synthetic/NotRun.


### C357 · FG-04/07 · M01/C11 · constant shift counts

Direct Int32 constant shift counts are masked with 31 in source finite-cell transfer and independent BIR address proof. Negative, 64 and Int32.MinValue counts follow C# masking. Source captures do not guarantee retention of these facts. Ordinary address 64 remains outside the 0..63 cell profile and must never be treated as address 0. Unknown values retain conservative behavior. SourceReviewed, Synthetic/NotRun.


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


### C363 · FG-02/03/04/10 · C12/M01

WordUpdate shares the identity-conversion 32-bit update gate for locals and Int32 helper fields. Shift updates use the existing bound left operand and count lowering. Storage identity and evaluation order remain unchanged. Checked arithmetic without proof retains refusal. SourceReviewed, Synthetic/NotRun.


### C364 · FG-02/04/10 · T01/T13/M01

IsSafeCheckedNarrowUpdate proves checked 8/16-bit storage updates before scalar truncation or byte-bank commit. Arithmetic right shift is safe for any count. Unsigned right shift and AND admit dynamic Int32 RHS for unsigned storage. For signed logical right shift the masked constant must be zero or at least 25 for sbyte and 17 for short. Left shift permits only a zero masked count. Other accepted constants must preserve the storage range. SourceReviewed, Synthetic/NotRun.


### C365 · FG-02/03/10 · T01/T13

PackedStateExecutableGraph.LocalUpdateTarget admits standalone checked narrow updates through C364 and exact checked integral or Boolean bitwise updates. PackedStateSsaBuilder.LowerAssignedValue handles exact checked bitwise operations with identity conversions. Checked overflow, lifted and unsupported forms retain refusal. Packed storage identity and evaluation order remain unchanged. SourceReviewed, Synthetic/NotRun.


### C366 · FG-04 · M04

OwnedConstantLookup correlates arithmetic on paired conditionals with the same stable selector and pure arms. It combines matching arms within the proof budget. SourceReviewed, Synthetic/NotRun.


### C367 · FG-04/07 · M01/C11

RoslynMemoryIndexDataflow records bounded stable Boolean diamond captures. Loop handling admits only stable parameters. Unknown or unstable selectors retain the union. SourceReviewed, Synthetic/NotRun.


### C368 · FG-04/06/07/11 · M01/A08/M13/C11

BIR records immutable address partitions for one to three local predicate roots. Same-block compatible assignments are compared in IntersectsInPhase. Unknown or over-budget cases retain overlap. SourceReviewed, Synthetic/NotRun.


### C370 · FG-04/11 · M01/M13

Direct storage image materialization and VerifyStorage replay use the same proved sparse cells. Effect muxes remain explicit through preserveEffect. Invalid cell proofs are rejected. SourceReviewed, Synthetic/NotRun.


### C371 · FG-04/07/11 · M01/C11/M13

SelectorRoot normalizes typed Argument ordinals, Copy, LogicalNot and Boolean equality, inequality or XOR with constants. Other values retain exact SSA identity. Local SSA bindings remain block-scoped. C372 separately follows latched argument roots through complete forward diamonds. SourceReviewed, Synthetic/NotRun.


### C372 · FG-04/07/11 · C11/M01/M13

SelectorRoot and forward-diamond reconstruction carry latched argument identity across complete phi predecessors. Local SSA selectors remain block-scoped. Incomplete diamonds or exhausted budgets retain conservative proof. SourceReviewed, Synthetic/NotRun.


### C373 · FG-04/06/07/11 · A08/M01/M13

TransactionGuard flows through TransactionMemoryVersions to NeedsForwarding. Only simultaneously enabled write/read cells constrain same-phase overlap. Full ranges remain for storage. Canonical dependency graph and WAR/WAW remain unchanged. SourceReviewed, Synthetic/NotRun.


### C374 · FG-04 · M04 · paired bitwise conditionals

OwnedConstantLookup correlates paired AND, OR and XOR conditional operands for the same stable Boolean selector, including inversion. Pure arms and exact types are required. The shared proof budget is 2048. On exhaustion, one independent-operand pass gets a separate budget of 2048. Unproved bounds retain refusal. SourceReviewed, Synthetic/NotRun.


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

## C393–C431 · FG-02/04/06/07/11/14 · Core Roslyn, Scheduling и CIRCT

Редактор Codex Core. HEAD `949e20ea63d0d87d1cdc6c4c8f7032039a90ab54` содержит C393–C423, локальный diff C424–C431. Статус SourceReviewed. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Для full-BIR A12/A17 сохраняется CandidateOnly.

Для штатной транзакции `RamLoopBound.TripCapacity(phases)` ограничивает число итераций величиной `floor(65535 / phases) − 1`. При четырёх фазах это 16382 итерации. Предел 65536 относится к внутреннему анализу. Прежние сценарии с большими горизонтами проверяют только алгоритм на синтетических входах. Они не подтверждают допуск транзакции.

### C393 · FG-04/07/11 · C11/M13/A12/A17 · Периодические выражения

`TryGetPeriodicSamples` хранит первые три посещения и таблицу хвоста до 1024 слов. Для длинного составного периода или полного конечного хвоста возвращается функция номера итерации. `TryGetRing` сначала проверяет разбиение на ≤64 выровненных блока. На счётчики сдвига выделено 131072 посещения на выражение. C404 расширяет и сами рекуррентные состояния.

### C394 · FG-04 · M01/M04 · Индексы с левым сдвигом

`BehavioralScalarExpressionLowerer.LowerConstantLookup` вызывает `OwnedConstantLookup.TryBind`. `LeftShiftRange` учитывает усечение результата до 32 или 64 бит для знаковых и беззнаковых слов, включая `checked`. Для фиксированного сдвига границы определяются арифметически. Динамический счётчик требует до 32 или 64 остатков. Сохраняются однократное вычисление адреса, проверка длины и `BehavioralExpressionRefusalException` при недоказанном диапазоне.

### C395 · FG-04/07/11 · C11/M13/A12/A17 · Условия и границы сравнений

Периодические условия используют тот же вычислитель, что и адреса. `TryMixedWindows` сопоставляет периодическое слово с меняющейся аффинной величиной. После 2050 различных внутренних границ доказательство отклоняется. Для постоянной величины разбиение не требуется. Неизвестный предикат не исключает обращение.

### C400 · FG-04 · M01/M04 · Логический сдвиг отрицательного индекса

`OwnedConstantLookup.RightShiftRange` переносит границы знакового диапазона в беззнаковое представление перед `>>>`. Счётчик маскируется по ширине слова. При нулевом сдвиге сохраняется исходное значение. Фиксированный счётчик не расходует дополнительный бюджет. Для неизвестного операнда и ненулевого `>>>` сохраняется общая граница по числу оставшихся битов. `TryBind` требует доказанного попадания в таблицу.

### C404 · FG-04/07/11 · C11/M13/A12/A17 · Длинные рекуррентные последовательности

`TryPeriodicRecurrence` после первых 1027 посещений сохраняет до восьми слов состояния перед каждым блоком из 64 посещений. `Replay` восстанавливает один блок по снимку для произвольного порядка чтения. На поиск продолжения выделено до 65536 обновлений слов на выражение. Допустим повтор всех значимых битов состояния либо полностью просмотренный конечный горизонт. Без повтора экстраполяция запрещена.

Расчёт расстояний C396–C399 и C401–C403 описан в [фазе 04](04-loop-banking.md).

### C405–C408 · FG-04 · M01/M02/M04 · rectangular constant tables

`OwnedConstantLookup.TryReadShape` принимает scalar arrays ранга 1–4, а rectangular профиль C405 — ранга 2–4. Размер каждой оси должен быть известен и положителен, произведение не больше 256. Инициализатор обязан точно соответствовать форме и содержать только compile-time scalar leaves; отсутствие инициализатора даёт нулевую таблицу. Jagged, неподдержанные типы и форма вне лимитов сохраняют отказ.

C406 проверяет каждую координату отдельно по соответствующей extent до row-major свёртки. Для rank > 1 lowerer строит typed BIR `Multiply`/`Add`, затем `RomRead` либо ограниченный `Select`; ROM и Select используют один доказанный плоский диапазон. Координата, выходящая за свою ось, отвергается, даже если итоговый плоский номер попал бы в общую длину. Неизвестный или wrap-crossing диапазон не допускается.

C407 добавляет локальную таблицу только при одной by-value декларации в методе, точном типе и доказанном невытекании по всему блоку, с пределом сканирования 65536 operations и глубиной 256. Допустимы прямые read, shape intrinsics и передачи через признанные owned helper paths; запись, alias/ref/capture/escape и множественные декларации отвергаются. Scalar behavioral preflight и source projection получают тот же shape proof. Packed state сохраняет один creation identity и строит обычный BIR ROM read.

C408 связывает `Rank`, `Length` и `GetLength`/`GetLowerBound`/`GetUpperBound` только с принадлежащей таблицей. Метод измерения требует constant Int32 axis в диапазоне ранга. Bounds zero-based: lower 0, upper extent − 1. Свободный или изменяемый массив, неизвестная ось и неподдержанный вызов дают типизированный отказ.

### C409 · FG-02 · T01/T02 · unchecked integral conversion

C409 переносит диапазон через built-in unchecked integral conversion, если отображённый интервал остаётся внутри destination range. Исходный BIR `Convert` остаётся на месте. Для `unchecked((byte)(256 + (x & 3)))` доказан диапазон 0..3; `unchecked((int)(4294967296L + (x & 3)))` также даёт 0..3. `unchecked((byte)(254 + (x & 3)))` пересекает границу и для extent 4 отклоняется. Checked gates не расширены. Это числовое расширение FG-02 потребляется индексными proof путями FG-04.

### C410 · FG-04 · M01/M02 · локальные таблицы в scalar CFG

C410 допускает до 16 локальных таблиц в acyclic scalar CFG с `if` при совпадении creation по symbol, source tree/span и type с `cfg.OriginalOperation`, и при успехе `TryLocalTable`. Binding переживает join только если один `IArrayCreationOperation` доступен по `ReferenceEquals` с каждого predecessor. Для массива phi нет; scalar phi сохраняется по прежнему профилю. Линейные тела остаются на source projection. CFG вне ограничений, разные branch creations, циклы, превышение лимитов и таблицы с escape сохраняют отказ.

Для C405–C410 review был выполнен по исходникам Core на HEAD `755bfe426337c221aaf74ecb1955d09de6537384` с локальным diff. Входы Synthetic. Build, restore, tests, runtime и qualification — NotRun. Контрактов и межпроектных передач нет.

### C411–C412 · FG-04 · M03 · массивы скалярных строк

`OwnedConstantLookup.TryReadJagged` принимает свежий `T[][]` или его неизменяемую локальную привязку. Каждая строка создаётся отдельно, содержит скалярные константы либо заполняется нулями. Суммарная длина составляет 1–256 элементов. Пустые строки, `null`, общие ссылки и записи исключены. `TryJaggedRead` проверяет строку, затем столбец для каждой достижимой строки. `LowerJagged` вычисляет смещение строки, добавляет столбец и передаёт адрес в `RomRead` или дерево `Select`. За границей профиля сохраняются отказы `HWR0407`, `BIR0005` или `BIRCFG0001` в зависимости от точки входа. Транзакционная RAM остаётся на отдельном пути.

### C413–C416 · FG-04 · M03/M04 · запросы выбранной строки

C413 вычисляет `table[r].Length` и `Rank`. C416 поддерживает `GetLength(0)`, `GetLowerBound(0)` и `GetUpperBound(0)` для выбранной строки. Номер оси должен быть постоянным нулём. C414 сопоставляет ветви двух условных индексов по одному стабильному логическому символу с учётом отрицания. C415 допускает `table[x & 1][table[x & 1].Length - k]` при `1 ≤ k ≤ минимальная достижимая длина`. Для `GetUpperBound(0) - k` допустимо `0 ≤ k < минимальная достижимая длина`. Оба обращения сохраняют вычисление индекса. Доказательство требует эквивалентных чистых выражений и совпадения длин строк. При недостатке доказательств остаётся независимая проверка диапазонов.

### C417 · FG-04 · M03/M05 · вычисление смещений строк

Если все слова в доказанном интервале совпадают, `LowerJagged` возвращает `Constant`, сохраняя вычисление динамических индексов в исходном порядке. При постоянном шаге от нулевой до последней достижимой строки смещение равно индексу для шага 1, вычисляется через `ShiftLeft` для степени двойки и через `Multiply` в остальных случаях. Длина последней строки на её начало не влияет. При разных шагах используются `RomRead` или `Select`. Выбор физического ресурса по бюджету цели остаётся открытым.

Для C411–C417 просмотрены Core `OwnedConstantLookup.Jagged.cs`, `OwnedConstantLookup.Shape.cs`, `OwnedConstantLookup.cs`, `BehavioralScalarExpressionLowerer.cs` и потребители preflight, owned closure, packed projection/lowering. HEAD `4620abaf9ea7eb022c0dab6111505d30ec4bcbc0` содержит C393–C410; локальный diff включает проверки escape/null, C415–C416 и C417 lowering selection. Редактор Codex Core. Входы Synthetic; проверки поведения NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, просмотр исходного diff и `git diff --check HEAD`. Контрактов и межпроектных передач нет.

### C418–C421 · FG-04 · M05 и §7.04 · выбор реализации ROM в CIRCT

`RomDecisionPlan.Choose` объединяет соседние одинаковые слова в диапазоны. Для неполной таблицы после последнего ненулевого слова начинается нулевой диапазон. Если весь адресный домен даёт одно значение, достаточно константы. Иначе C419 сравнивает дерево диапазонов с двумя деревьями проверок битов, начиная со старшего или младшего бита. Одинаковые ветви и условия используются повторно. Незаполненные ячейки получают ноль. Проверка старших битов исключает возврат в начало таблицы при большом адресе.

C421 рассматривает `base + index`, `base - index` и `base XOR index` по модулю ширины результата. Вариант допускается только при совпадении всех слов и меньшем числе узлов. Для неполного образа граница проверяется по исходному беззнаковому адресу до сужения.

C420 учитывает все узлы модуля, включая преобразования типов и проверки границ. После раскрытия каждой ROM число добавленных узлов должно совпасть с расчётом. Предел скалярного экспорта равен 257 узлам (`HWC0702`), иерархического — 4096 узлам вместе с экземплярами (`HWC0712`). Это ограничение размера графа. Задержка, площадь и выбор физической RAM требуют данных конкретной цели.

### C422–C423 · FG-14 §8.01 и FG-04 M05 · экспорт чтений ROM

C422 сохраняет тактовое поведение при экспорте SystemVerilog. Все сигналы ROM объявляются до блоков чтения, поэтому адрес одной таблицы может поступать от другой. Одинаковые ненулевые слова объединяются в одну ветвь `case` с точными адресами. Нулевые слова покрывает `default`.

В комбинационном экспорте C423 обходит ROM по идентификаторам в порядке `Ordinal`. Для одного адресного сигнала, одинакового типа результата и полного совпадения образа повторное чтение ссылается на первое через `bitcast`. Каждый исходный идентификатор сохраняется. Расписание и канонический HWIR остаются прежними.

Редактор Codex Core проверил `RomDecisionPlan.cs`, `RomHwirExpansion.cs`, `ScalarCirctMlirLowerer.cs`, `HierarchicalCirctMlirLowerer.cs` и `ClockedRegisterSystemVerilogEmitter.cs` на ревизии `949e20ea63d0d87d1cdc6c4c8f7032039a90ab54`. SourceReviewed, входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Команды и границы проверки приведены в [журнале Core/HB](../RepairPlan/handoff-core-hb.md).

### C424–C427 · FG-04 · M01 и FG-11 · M13 · известные биты адреса

C424 извлекает известные биты слов `s32` и `u32` из проверенного BIR. Один запрос `KnownBits` ограничен 128 посещениями и глубиной 32. Кэш вмещает 4096 завершённых запросов. C425 переносит доказанные биты через `Select`, полные входы `phi`, сужение с расширением, арифметику и сдвиги. Начальное значение `phi` заголовка само по себе не доказывает инвариант цикла.

C426 учитывает младшие нулевые биты обоих множителей. Для промежуточного слова с неполной маской достаточно знать все биты, которые использует родительское выражение. C427 учитывает нули, определяющие результат AND, единицы для OR и все допустимые величины сдвига. При арифметическом сдвиге вправо сохраняется зависимость от знакового бита. Для итогового индекса проверяются все 32 бита и глубина банка.

### C428–C429 · FG-06 · M11 и FG-04/11 · M01/M13 · порядок обращений к банку

C428 различает доказанное отсутствие пересечения, точное минимальное положительное расстояние и недостаток данных. В последнем случае `AddCarriedBankOrders` проверяет физический порядок операций до добавления вычисленных зависимостей. Чтение предшествует захвату записи, захваченное значение доступно следующему чтению, а commit выполняется между текущим и следующим захватом. Если ребра не хватает, кандидат отклоняется.

C429 прослеживает до 32 определений одного слова SSA внутри фазы. Например, `x & 31` и `(x + 4) & 31` различаются в бите 2 для любого `x`. Для обоих индексов требуется доказанный диапазон. Между итерациями такое доказательство не действует. Зависимости от обязательных чтений сохраняются.

### C430 · FG-04 · M01 / FG-11 · M13 · множества остатков

C430 объединяет множества остатков по модулю 64 для ветвей `Select`, входов `phi` и возможных сдвигов. При сужении до 8 или 16 бит сохраняются шесть младших битов. `Combine` рассматривает до 64 пар остатков и возвращает общие биты в `KnownBits`. При превышении лимита остаётся оценка по битам. `PossibleCells` требует нулей в старших 26 битах и проверяет каждый остаток по глубине банка. Множество допустимых ячеек позволяет исключить пересечение, но не устанавливает период обращений.

### C431 · FG-04/06/11 · M01/M11/M13 · передача данных при общих условиях

В C431 `TransactionAddressPartition.Disjoint` сопоставляет строки двух таблиц из одного блока. В каждой таблице до трёх селекторов. Учитываются условия выполнения записи и чтения и одинаковые значения общих селекторов. Нераспознанное условие не исключает строки. При неполной таблице или отсутствии общего селектора остаются прежние проверки.

`TransactionMemoryVersions` передаёт сведения из `CheckTransactionAddresses` в `NeedsForwarding`. Результат используют `BehavioralStateSnapshotTransitionInterpreter.Transaction`, `RamScheduleProjection` и `TransactionFsmMaterializer`. Для проверки границ, выбора ячейки чтения и фиксации записи сохраняются полные таблицы адресов.

### C432–C433 · FG-04 · M01 · Условия адресации через CFG

В `CheckTransactionAddresses` C432 прослеживает каждую ветвь до первого слияния. Допускаются прямой переход и до 16 блоков с одним входом и безусловным выходом на каждой стороне. Обе ветви должны привести к одному слиянию с двумя различными предшественниками. В таблицу попадают фактические предшественники с учётом инверсии условия.

C433 восстанавливает параметр, зафиксированный на входе транзакции, если все входы логического phi сходятся на одном номере параметра и одной полярности. Для двух противоположных констант в доказанных ветвях полярность определяет значение на пути истинного параметра. Лимит составляет 32 посещения на запрос и 8 шагов в одном блоке. При обратном ребре, неполных входах или неоднозначности сохраняется локальная идентичность SSA. Статус SourceReviewed, входы Synthetic, проверки NotRun.

### C434–C436 · FG-04 · M01 · Вложенные условия адресов RAM

C434 в `CheckTransactionAddresses` сохраняет на ребре до восьми обязательных условий на логические параметры, зафиксированные при запуске транзакции. При слиянии наследуются только условия, общие для всех входов. У входного блока, при обратном ребре и при числе предшественников больше восьми анализ начинает с пустого набора. Пропущенное условие не исключает путь. Ограничение C432 в 16 блоков относится к `TraceArm`. Для передачи отдельных условий по рёбрам распознавать всю форму ветвления не требуется.

C435 добавляет различающие пути параметры после селекторов, уже найденных в адресе. `AllowsEdge` исключает вход phi лишь при противоречии с текущей строкой таблицы. Для каждой строки объединяются все оставшиеся варианты. Если таблицу построить полностью не удалось, анализ сокращает набор селекторов с трёх до двух, затем до одного. Без полной таблицы сохраняется прежняя консервативная оценка.

C436 распознаёт логический phi вида `a ? (b ? true : true) : false` как параметр `a`. Требуются обе константы, точные определения в непосредственных предшественниках и одинаковая связь значения с параметром на каждом ребре. Допускается общая инверсия. При несовпадении остаются проверки C433 и локальная идентичность SSA.

### C437–C440 · FG-04 · M01 · Составные логические условия

C437 в `SelectorRoot` строит таблицу истинности для проверенных логических операций BIR над максимум тремя зафиксированными входами. Допустимы константы, копии, отрицание, AND, OR, XOR, равенство, неравенство и `Select`. На выражение отведено 32 посещения. Кэш ограничен 4096 записями. Порядок вычисления исходного BIR и пропуск короткой ветви сохраняются.

В C438 `TransactionTruth.Normalize` исключает несущественные параметры, сортирует номера оставшихся и выносит инверсию отдельно. Условия `a & b` и `!b | !a` получают один селектор с разной полярностью. Перенос между блоками допускается только при доказанной зависимости от зафиксированных входов. У непрозрачного условия остаётся локальная идентичность SSA.

C439 сопоставляет строки адресов с условиями записи и чтения. C440 передаёт формулу логического phi следующему слиянию. Для каждого из 1–8 предшественников нужны точный тип и доказанное входное значение. Допустимые области должны покрывать все восемь строк. В пересечении областей значения обязаны совпадать. Недоказанные ограничения пути не отбрасывают строки. Если формулу вывести нельзя, сохраняются предыдущие проверки C433 и C436.

C441 применяет те же условия к единственной таблице адресов. Если запись разрешена при `a & b` и её адрес равен `a ? 1 : 0`, активная запись всегда адресована ячейке 1. Чтение из ячейки 0 не требует передачи этой записи. Для проверки границ и фиксации данных по-прежнему используется полный диапазон.

### C442–C445 · FG-04 · M01 · Числовые условия адресации

C442 в `SelectorRoot.CompareInput` разбирает шесть сравнений целого параметра с типизированной константой в обоих порядках. Проверяются точный тип операндов, номер параметра, блок и порядок определений. Для знакового слова инверсия старшего бита задаёт возрастающий порядок от минимума до максимума. Условия сводятся к равенству или строгой верхней границе с отдельным признаком инверсии. Максимум обрабатывается до прибавления единицы.

В C443 таблица имеет до трёх столбцов, каждый из которых соответствует логическому входу или сравнению. Для нескольких сравнений одного параметра `TransactionAtom.Feasible` рассматривает начало диапазона, пороги и следующее значение после каждой точки равенства, если оно существует. Между этими точками результат постоянен. C444 требует согласия входов логического phi и полного покрытия всех выполнимых строк. Для независимых логических входов по-прежнему проверяются все восемь строк.

C445 переносит порог через `Copy`, `UnaryPlus` и расширения без изменения числового значения. Допустимы знаковое расширение в знаковый тип и нулевое расширение в более широкий знаковый или беззнаковый тип. Если порог вне диапазона параметра, результат определяется без усечения. Для `Truncate`, `Reinterpret`, неподтверждённого порядка или превышения бюджета остаются прежние проверки SSA.

C446 в `ImpliedChoice` проверяет вложенный `Select`, если для него нет отдельного столбца. Если строка требует `x < 4`, то `x < 8` истинно для всех её значений. При `x >= 4` возможны оба ответа. Пропущенное ограничение расширяет множество возможных значений. Одну ветвь можно выбрать только при одинаковом ответе во всей непустой области, с учётом полярности.

### C447–C450 · FG-04 · M01 · Сравнение двух параметров

C447 в `CompareInput` связывает обе стороны сравнения с параметрами одной транзакции. У операндов сравнения должен совпадать тип BIR. Исходные параметры могут различаться по ширине и знаковости при доказанном расширении в этот тип. Для каждого параметра ранг отсчитывается от минимального значения его исходного типа. В сравнении сохраняется разность смещений двух рангов. Это позволяет отличить, например, знаковое расширение от нулевого.

C448 проверяет совместную выполнимость условий. C449 поддерживает прибавление константы с любой стороны и вычитание константы справа. На каждом шаге весь диапазон исходного параметра с учётом смещения должен помещаться в тип операции. Для `(int)b + 1` при `byte b` это верно. Для произвольного `int x` выражение `x + 1` не проходит проверку даже при последующем вычитании единицы. Правила переполнения исходного BIR сохраняются.

C450 прослеживает числовой аргумент блока через 1–8 предшественников по прямым рёбрам вне входного блока. Необходимы полный набор входов phi и совпадение номера параметра, исходного типа и смещения во всех ветвях. На разбор выражения отведено 32 посещения. При недостаточном доказательстве условие остаётся локальным для SSA.

### C451–C455 · FG-04 · M01 · Условные диапазоны индексов

C451 в `CheckTransactionAddresses` использует общий `NumericOperand` для сравнения и адреса. Совпадать должны номер параметра, исходная ширина и знаковость. Корректировки ранга учитываются отдельно для каждого выражения. C452 переносит нижние границы по прямым зависимостям, верхние по обратным. Для `!=` проверяются оба строгих порядка. Если хотя бы одна допустимая область выходит за границы банка, этот способ доказательства неприменим.

C453 в `TryBoundedSelection` проверяет 32-битное слово и последнее сложение или вычитание с константой в обоих порядках. В банке глубиной 8 выражения `x >= 4 && x < 12 ? x - 4 : 0` и `x >= 4 && x < 12 ? 11 - x : 0` дают индексы 0–7. При замене верхнего условия на `x <= 12` возникают 8 и −1 соответственно. Вычисления границ в `Int128` исключают допуск за счёт переполнения. Более ранние операции по-прежнему требуют доказательства C449.

C454 учитывает условия, обязательные для входа в блок определения и использования. Разрешение отдельного эффекта не сужает физический диапазон. C455 заполняет доказанно невозможные строки общим непустым объединением после успешного разбора всех возможных строк. Если возможную строку разобрать не удалось, сохраняются проверки более коротких таблиц, масок и циклов. При отсутствии доказательства границ действует прежний отказ.

C456 рассматривает индекс `x - y` для двух подтверждённых числовых операндов. Для расширенных байтов при `x >= y && x < y + 8` значение `x - y` укладывается в 0–7, даже когда оба параметра превышают 7. Верхняя граница `x <= y + 8` допускает 8 и уже не даёт такого доказательства.

### C457–C460 · FG-04 · M01 · Составной индекс с масштабированием

C457 в `TryBoundedSelection` разбирает дерево 32-битных сложений, вычитаний и умножений с константами и максимум двумя исходными числовыми параметрами. На разбор выделено 32 посещения. Повторные ссылки на параметр получают одно значение. Допускаются ранее доказанные расширения и переносы через phi.

C458 проверяет допустимые пары значений с учётом ограничений на их разность. C459 на каждом шаге сверяет математический результат в `Int128` с диапазоном типа BIR. Выход за диапазон, недоказанный источник или исчерпание бюджета исключают эту проекцию целиком. Сохраняются предыдущие проверки масок и циклов. Условие разрешения эффекта само по себе не доказывает границы индекса.

C460 в `CompareInput` переносит порог через умножение 32-битного слова на константу, когда произведение представимо на всём исходном диапазоне. Для расширенного байта `x` условие `3 * x < 12` сводится к `x < 4`, равенство `3 * x == 5` невозможно, а `-3 * x < -6` требует `x > 2`. Проверяются делимость, направление неравенства и нулевой множитель. Умножение произвольного `int` на 3 без доказательства отсутствия переполнения не даёт такого вывода.

### C461–C464 · SourceReviewed · Synthetic · NotRun

FG-04 M01. SelectorRoot → CompareInput проверяет 32-битные цепочки с одной константой на операцию (+, −, умножение), включая константу слева. Copy и UnaryPlus сохраняют значение. OnesComplement обращает порядок, а знаковый Negate требует исключить минимум int. На каждом шаге проверяются оба конца диапазона до сокращения. При возможном переполнении или исчерпании 32 посещений анализ оставляет выбор адреса консервативным.

### C465–C467 · SourceReviewed · Synthetic · NotRun

FG-04 M01. TryBoundedSelection → ProjectExpression вычисляет 32-битные AND, OR, XOR, дополнение и знаковое отрицание, сдвиги и частное на общей паре значений. Тип правого операнда сдвига проверяется отдельно. При достижимом делении на ноль, int.MinValue / -1, отрицании int.MinValue или выходе за банк частичная маска отбрасывается. Обычная проверка адреса и диагностика арифметики сохраняются.

### C468–C471 · SourceReviewed · Synthetic · NotRun

FG-04 M01. ProjectExpression.Build раскрывает вложенный Select по ImpliedChoice с учётом инверсии. За пределами блока нужен стабильный предикат. Для phi проверяются полный набор предшественников и прямое направление рёбер. Внешний выбор родителя действует только в своём блоке. При неоднозначности сохраняется прежняя проверка одинакового числового источника на всех входах либо отказ от уточнения.

### C472–C474 · SourceReviewed · Synthetic · NotRun

FG-04 M01. ProjectExpression.Build закрепляет за каждым источником позицию по номеру параметра, ширине и знаковости. Повторные вхождения, в том числе из разных выбранных phi, читают один ранг. Вместо двух источников доступны до шести вместе с параметрами условий. Сохраняются три атома условий и 32 посещения дерева. Седьмой источник исключает уточнение.

### C475–C477 · SourceReviewed · Synthetic · NotRun

FG-04 M01. Если NumericOperand не подтверждает общий источник неоднозначного phi, ProjectExpression повторно строит всё выражение для каждого допустимого родителя прямого слияния. Выбор общий для всех phi этого блока. Для Select ключом служит исходный предикат с отдельным учётом инверсии. Нестабильный предикат привязан к блоку. Например, (p ? 10 : 20) - (!p ? 17 : 7) даёт 3 на обеих ветвях.

### C478–C480 · SourceReviewed · Synthetic · NotRun

FG-04 M01. RamGuardExclusion.TryBit сравнивает биты адресов в общей области SSA. При делении 32-битного uint на константу 2^k используется логический сдвиг. Для int результат арифметического сдвига увеличивается на единицу только при отрицательном делимом и ненулевых отброшенных битах. Отрицательный делитель учитывается после этой поправки. Ноль, −1 и модули вне степеней двойки не получают такого доказательства. Проверка допустимости операции и границ банка остаётся отдельной.

### C481–C483 · SourceReviewed · Synthetic · NotRun

FG-04 M01. RamInductionAddress.TryDivision проверяет одинаковые типы s32 или u32, порядок определения и константность делителя до вычисления частного. Исключены ноль и знаковая −1. Беззнаковая 0xffffffff допустима. Для unsigned / 2^k достаточно битов числителя, соответствующих наблюдаемым битам частного. В остальных случаях нужен полный операнд. Расширение применяется к уже допущенному BIR.

### C484–C486 · SourceReviewed · Synthetic · NotRun

FG-04 M01. TryUnsignedOperand восстанавливает u32 из констант и переинтерпретации доказанных прогрессий s32. Для сложения, вычитания и умножения проверяются типы и порядок SSA. У умножения хотя бы один операнд постоянен после трёх начальных значений. На каждом узле требуется непрерывное знаковое представление линейного хвоста в пределах int. При отказе остаётся обычный анализ дерева.

### C487–C489 · SourceReviewed · Synthetic · NotRun

FG-04 M01. RamInductionAddress.TryComposedCells группирует непосредственные операнды корневых операций и условия двух обращений по двум периодам до 65536 каждый. Все значения одной группы берутся на одной итерации с учётом сдвига второго обращения. При построении маски банка проверяются в том числе адреса выключенных операций. Если допустимое разбиение не найдено, сохраняется прежняя консервативная оценка.

### C490–C492 · SourceReviewed · Synthetic · NotRun

FG-04 M01. TryComposedCells.Compile раскрывает поддерево при превышении лимита периода. Операции восстанавливаются в порядке исходных операндов через ApplyAddressOperation. Для Select с постоянным условием используется только выбранная ветвь до конца окна. Для переменного условия сохраняются фаза условия и значения обеих ветвей. Граница банка проверяется для итогового адреса. Правила допуска деления и типов не менялись.

### C493–C495 · SourceReviewed · Synthetic · NotRun

FG-04 M01. WindowEvents перечисляет активные смещения по периоду условия и заново вычисляет адрес на каждом таком смещении. Для короткой стороны хранится один доказанный период адреса вместе с условием. Для стороны с превышением лимита периода необходим полный список событий конечного окна. Проверка физического диапазона всех ячеек остаётся в Footprint.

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
