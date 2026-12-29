# P0 · Управление Cpu.Step и память процессора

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
