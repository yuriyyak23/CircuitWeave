# Матрица функционального покрытия

Срез по исходникам Core b5fe146. Столбец покрытия описывает границу реализации. «Ограничено» означает конкретный профиль, «Открыто» — отсутствующий общий механизм, «Уточнить» — требуется сверка. Следующий шаг задаёт критерий расширения. Проверки ведутся в [TEST_TODO](../../TEST_TODO.md).

| ID | Возможность | Покрытие | Следующий шаг | Задача | Фаза | Владелец |
|---|---|---|---|---|---|---|
| T01 | `bool`, целые 8/16/32 бит | Ограничено | Сохранить ширину и signedness в BIR | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| T02 | `long`, `ulong` | Ограничено | Проверить границы 64-битного профиля | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| T03 | Произвольная разрядность целых чисел | Ограничено Структурный API | Явная ширина и правила расширения | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T04 | `float` — IEEE 754 binary32 | Открыто HLS | FP32 и модель округления | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T05 | `double` — IEEE 754 binary64 | Открыто HLS | FP64 отдельной capability | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T06 | Fixed-point арифметика | Ограничено Целочисленная реализация | Масштаб и переполнение fixed-point | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T07 | Пользовательские числовые типы | Ограничено | Специализация конечного набора типов | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T08 | Перегруженные операторы | Ограничено | Связать выбранный Roslyn operator с телом BIR | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T09 | `enum` с оптимизацией разрядности | Ограничено Не общий механизм | Сужать при доказанном диапазоне | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T10 | `+`, `-`, `*` | Целые с wrap и доказуемые checked-формы | Сверять переполнение с исходным типом | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| T11 | `/`, `%` | `/1`, `%±1`, отдельные профили с защитными условиями. Для `uint` и `ulong` на 2^k доступны `/`, `%` и локальные `/=`, `%=` при 1 ≤ k < ширины типа. C237 добавляет те же операции для `int` и `long` при 1 ≤ k ≤ ширина − 2. C243 adds negative constant powers of two, including signed minima. | Проверить знаковые границы, ноль и MinValue/−1 | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T12 | Побитовые операции, сдвиги | Целые, Boolean, маска счётчика 5/6 бит | Сохранить маску сдвига C# | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| T13 | General checked arithmetic | Ограничено | Расширять по операциям и ширинам | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T14 | Runtime arithmetic fault contract | Ограничено | Привязать fault к операции и коммиту | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T15 | SIMD-подобные операции | Ограничено Нет общего lowering | Явные lane width/count и порядок | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| T16 | Специализированные DSP/FPU | Ограничено Ограниченная модель FU | Связать DSP/FPU с контрактом latency | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| O01 | Пользовательские `struct` | Ограничено В ограниченных профилях | Сохранить value-copy при присваивании | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O02 | Вложенные структуры и поля | Ограничено Поддерживаемые пути полей | Проверить вложенные value/reference пути | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O03 | Экземпляры `class` | Ограничено Ограниченные receivers | Назначать storage instance | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O04 | Несколько независимых экземпляров одного класса | Ограничено Не общий механизм | Развести две копии одного типа | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O05 | Передача объектов между методами | Ограничено Bounded helper calls | Передавать identity через вызов | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| O06 | Объекты, содержащие ссылки на другие объекты | Ограничено Ограниченные nested paths | Разрешать конечные графы ссылок | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O07 | Массивы объектов и структур | Открыто Общий HLS-механизм | Планировать layout структур и индексы объектов | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| O08 | Анализ идентичности объектов | Ограничено Ограниченный storage identity | Стабильный ID места хранения | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O09 | Анализ ссылок и aliasing | Ограничено Same-receiver / disjoint banks | Доказать alias либо упорядочить/отклонить | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O10 | `new` с определяемым при компиляции количеством объектов | Ограничено Специальные локальные формы | Развернуть конечные allocation sites | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O11 | Ограниченное динамическое выделение памяти | Открыто | Отложить до модели ограниченной кучи | FG-16 | [Ф09](09-bounded-runtime.md) | Core Memory SSA |
| O12 | Вызовы instance-методов | Ограничено Ограниченные случаи | Привязать фактический receiver | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| O13 | Статическая специализация типов и вызовов | Ограничено Не общий механизм | Специализировать закрытый набор | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| O14 | Динамический выбор вызываемого метода через делегат | Открыто Общий lowering | Конечный набор целей и tag | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| O15 | `Func<>`, `Action<>`, closures | Открыто Общий lowering | Конечная среда захвата и срок жизни | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| O16 | `ref`, `out` | Ограничено Отдельные допустимые формы | Сохранить link к месту записи | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| O17 | Перегруженные пользовательские операторы | Ограничено BIR ограничен встроенными операциями | Проверить эффекты пользовательского оператора | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| O18 | Рекурсия с ограниченной глубиной | Открыто Общий механизм | Явная верхняя граница стека | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| O19 | Пользовательские конструкторы | Ограничено Ограниченная инициализация | Проверить порядок инициализаторов | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic |
| O20 | Интерфейсные вызовы с конечным набором реализаций | Открыто Общий механизм | Закрытый набор реализаций | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| M01 | Одномерные массивы | Для индекса `int` учитываются маски `uint` после `/`, `%`, `/=`, `%=` на 2^k. Для RAM с циклами диапазон повторно выводится из SSA. C236 объединяет возможные биты чистых ветвей индекса. C237 учитывает деление и остаток после очистки знакового бита `int` маской. C239 preserves Must/May bits through arithmetic and constant products. C240 adds bounded dynamic product Must/May transfer. C242 transfers unary complement and unchecked signed negation. C243 supports masked remainder by negative powers of two. C244 aligns source and transaction secondary induction bounds with the four-source calendar proof. C245 normalizes unary negation and complement in dependent affine phi updates. | Проверить границы банка и пересечение адресов | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M02 | Многомерные массивы | Открыто Общий lowering | Плоский layout с проверкой размеров | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M03 | Jagged arrays | Открыто Общий lowering | Ограничить конечным набором подмассивов | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M04 | Размер массивов, вычисляемый при компиляции | Для неизменяемых локальных массивов длиной 1–256 доказанная `.Length` участвует в арифметике и масках индекса | Сверить диапазоны и перенос хранилища через CFG | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M05 | Автоматический выбор RAM или регистров | Ограничено Профильный | Зафиксировать выбор реализации по бюджету | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M06 | Автоматическое размещение во внешней DRAM | Открыто Общий механизм | Размещение за явно заданным контроллером | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| M07 | Массивы пользовательских структур | Открыто Общий lowering | Ввести stride и копирование значения | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M08 | `Array.Copy` | Циклическая RAM-транзакция копирует до 16 байтов. Граница длины учитывает ранние возвраты, ограниченные `switch`, ациклические terminal `goto case/default`, составные границы локалов в helper, а также отдельные unchecked Int32 `++`/`--` на root CFG и в принадлежащих исходнику helper | Расширить доказательство на общие случаи `switch` и проверить retirement | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M09 | Shared memory между исполнителями | Ограничено RAM banks | Арбитраж разделяемого региона | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M10 | Пересекающиеся представления памяти | Ограничено Неизвестный alias отклоняется | Учесть общий backing store | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M11 | Автоматическое распределение RAM-портов | Full-BIR loop writeback сохраняет сериализацию backing и добавляет distance edges только при точном offset; replay новых certificates ждёт FG-06 pins. C219 preserves bounded Must/May address bits through nonwrapping constant addition and XOR. Proven disjoint accesses can bypass same-phase ordering; unknown addresses retain baseline. C220 proves bounded literal left shifts in executable address bits. C221 carries signed literal right shifts through address Must/May bits. C222 uses bounded high-bit address projections in the finite calendar. C224 adds bounded aligned-block analysis for long-period address projections. C227 propagates dynamic shift count Must/May bits to possible cells and same-phase overlap. C229 refines dynamic count Must/May transfer for address cell proofs. C234 intersects bounded owned-helper index ranges with address masks. | Проверить calendar и консервативный fallback | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling |
| M12 | True dual-port RAM | Ограничено Не общий behavioral lowering | Описать столкновения двух портов | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation |
| M13 | Автоматическое partitioning и banking | C197/C207 profiles preserved. C216 allows three exceptional visits before the affine or periodic tail. C218 normalizes bounded constant AND/OR/XOR and outer nonnegative lane additions into masked ring layouts at bank depth ≤64. Runtime evidence pending. C219 improves address cell proofs through bounded carry and XOR bit transfer; full bank scheduling remains separate. C220 adds shifted masked rings with per-operation count masking. C221 admits bounded low-six-bit projections through arithmetic right shifts. C222 folds tail-invariant bits and supports periods ≤1024 or an entirely bounded finite tail. C224 extends long-period rings to at most 64 aligned blocks on a proved signed affine tail. C226 retains signed right-shift sign replication in bounded ring layouts. C228 proves bounded periodic dynamic shifts of signed affine operands. C230 projects only observed input bits for periodic dynamic shifts. C231 extends the resolver to literal arithmetic suffixes. C232 recursively proves nested shift values and counts within bounded work. C233 composes bounded periodic SSA operands through arithmetic and bitwise operations. C234 proves periodic Select conditions and both signed arms. C235 segments signed affine relational Select arms at the proved switch. C236 extends bounded nested Select and affine equality predicates in the RAM calendar. C238 supports bounded composed address operations around segmented selections with final depth validation. C239 projects demanded bits through composed addresses. C240 accepts bounded dynamic products of proved selections. C241 proves dependent affine header values through unique transfers. C242 composes unary address transforms. C244 aligns source and transaction secondary induction bounds with the four-source calendar proof. C245 normalizes unary negation and complement in dependent affine phi updates. C246 intersects affine and periodic guard windows for segmented Select. | Проверить ordered multi-phi and ring calendar bounds | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation |
| M14 | Block/cyclic reshaping массивов | Открыто Общий механизм | Проверить block/cyclic адресацию | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation |
| M15 | Автоматическая генерация интерфейса внешней памяти | Открыто Общий механизм | Сперва простой CPU memory port, затем FG-12 | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| M16 | FIFO и очереди с аппаратным состоянием | Ограничено Примитивы и IP, не общий lowering | Ограниченная очередь, reset и full/empty | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| M17 | Синтез ограниченной динамической кучи | Открыто | Эксперимент с фиксированным бюджетом | FG-16 | [Ф09](09-bounded-runtime.md) | Core Memory SSA |
| M18 | Аппаратная реализация стековых структур | Ограничено Можно описать вручную | Ограниченный стек и отказ переполнения | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| C01 | `if`, `else`, `switch` | Ветвления и слияние SSA. В чистых сравнениях для `&&` и `||` допустим один уровень `/` или `%` на 2^k без знака | Сохранить наблюдаемую ветвь и switch target | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C02 | `for` с константной границей | В ограниченном транзакционном профиле корневой цикл принимает отрицательный постоянный шаг | Сохранить принятую границу и проверять диапазон итераций | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C03 | Runtime `for` | Ограничено | Счётчик и условие в FSM | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C04 | Runtime `while` | Ограничено | Проверять условие на входе | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C05 | `do/while` | Ограничено Не общий профиль | Сохранить первый безусловный проход | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C06 | Вложенные runtime-циклы | Динамический предел допускает Add/Sub/Mul двух выражений от одного формального входа с проверкой signed Int32 интервалов каждого узла, ранее вычисленные локалы того же блока, вложенную маску после проверки внутреннего выражения, signed Int32 shifts с literal count mask5, OR/XOR с known possible-bit precision, XOR двух строго отрицательных signed операндов одного formal, AND динамических операндов одного formal при доказанной неотрицательности хотя бы одного, limited signed `>>>` и `~`; глубина до 8. C223/C225 допускают динамический счётчик для `<<`, `>>` и `>>>` в выражениях от одного формального входа. Проверяются до 32 остатков счётчика. | Согласовать v2 для нескольких входов | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C07 | `break`, `continue`, ранний `return` | Ограниченный транзакционный CFG сводит обычные раздельные возвраты в общий эпилог с результатом, состоянием и версиями памяти по предшественникам | Расширить профиль выходов и подтвердить retirement для раздельных ветвей | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C08 | Бесконечный управляющий цикл | Ограничено Явный clocked transition | Явный clocked service с reset | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C09 | Генерация FSM из программного CFG | Ограничено Bounded RAM/FSM | Построить состояния из допущенного CFG | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C10 | Loop-carried scalar dependencies | Ограничено | Phi по фактическим предшественникам | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C11 | Межитерационные зависимости памяти | Календарь полного BIR проверяет RAW/WAR/WAW для постоянных адресов и последовательностей с разными шагами от одного счётчика, включая проекцию со слиянием заголовка | Сверить границы итераций, переполнение индекса и видимость для обеих проекций | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| C12 | Произвольный межпроцедурный CFG | Встраивание скалярных выражений и локальных `/=`, `%=` на степени двойки в пределах одной Compilation | Расширять допустимые графы вызовов и возвратов | FG-02 | [Ф01](01-identity-calls.md) | Core BIR |
| C13 | Аппаратный watchdog для runtime-loop | Ограничено Ограниченные timing bounds | Явный счётчик и событие timeout | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| C14 | Runtime-рекурсия с заданной глубиной | Открыто | Ограничить глубину кадров | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic |
| C15 | Произвольные CLR-исключения | Открыто | Отсрочить общий CLR EH, диагностировать границу | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| A01 | Автоматический sequencer из последовательного кода | Ограничено | Вывести запуск, завершение и удержание | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM |
| A02 | Автоматический scheduling произвольного BIR | Чистый одноблочный BIR с одним результатом и явными параметрами FU для `BuildProblem` | Расширять класс допустимого BIR по сертификатам | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling |
| A03 | Dedicated functional units | В каталоге 8080 P0 раздельные `.shift` и `.logic_and` для `uint` и `ulong` | Оставить dedicated как исходное сравнение | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| A04 | Resource sharing между взаимоисключающими ветвями | Ограничено | Доказать взаимоисключение активаций | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| A05 | Temporal resource sharing | Ограничено | Проверить непересечение бронирований | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| A06 | Разные операции в одном физическом FU | Ограничено. `.logic_and` выделен отдельно от `.shift` | Назначить opcode и маршрутизацию operands | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| A07 | Multi-cycle functional units | Выбранному FU нужны latency, delay, occupancy, II и capacity | Задать latency, II и valid | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| A08 | Планирование с учётом RAM latency | `RamScheduleProjection` проверяет готовность данных для чтения и такт общей фиксации записей | Проверить отказ при преждевременном чтении и сдвиге фиксации | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling |
| A09 | Планирование с несколькими RAM-портами | Ограничено | Назначить независимые reservations портов | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling |
| A10 | Register colouring / переиспользование временных регистров | Уточнить Общий механизм | Сначала установить наличие общего алгоритма, затем проверить live ranges | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| A11 | Обычный fixed pipeline | Ограничено В поддерживаемом профиле | Сохранить профиль фиксированной задержки | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling |
| A12 | Modulo scheduling циклов | Проверка сертификата учитывает точные расстояния зависимостей RAM и нижнюю границу II по компонентам сильной связности. [C236](03-cpu-schedule.md#c236--fg-07--a12--conditional-address-distances) учитывает смену ветви при вычислении расстояний C238 supports bounded composed address operations around segmented selections with final depth validation. C239 extends address distance proof to masked affine and nested selection. C240 retains directed distances for proved composed products. C241 follows bounded dependent phi trees for address distances. C242 follows proved unary address transforms. C244 aligns source and transaction secondary induction bounds with the four-source calendar proof. C245 normalizes unary negation and complement in dependent affine phi updates. C246 intersects affine and periodic guard windows for segmented Select. | Сверить размещение и циклические зависимости | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling |
| A13 | Физический loop pipeline с несколькими активными итерациями | Открыто Общая реализация | Версии значений для активных итераций | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling |
| A14 | Автоматические elastic pipelines | Ограничено Fixed pipeline wrapper | Поддержать удержание токенов | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| A15 | Независимый backpressure отдельных стадий | Ограничено Не общий механизм | Проверить независимый stall стадий | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| A16 | Rate-driven DSP/dataflow scheduling | Открыто Общий механизм | P2, явные скорости и ёмкости | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| A17 | Scheduling с автоматическим размещением данных в памяти | C218 compares normalized masked, flipped and offset ring layouts in the finite calendar. Same-phase overlap and directed distances use up to 3 plus 2 periods of ≤64 samples for periodic tails. Unknown addresses retain baseline ordering. Visibility/retirement evidence pending. C220 compares shifted layouts in the finite calendar; unknown counts retain baseline. C221 compares proved shifted layouts; unknown counts and unsupported projections retain baseline. C222 compares signed right-shift projections using preserved prefix visits and bounded periods. C224 compares long-period layouts by block boundaries and directed distances; unknown profiles retain baseline. C226 handles sign-only projected bits in the finite or aligned-block calendar; unknown profiles retain baseline. C228 compares periodic dynamic-shift layouts with explicit prefix visits and conservative fallback. C230 compares bounded periodic dynamic shifts; C231 preserves wrapping arithmetic suffixes and final bank bounds. C232 compares recursively proved periodic shifts with exact prefix visits and conservative fallback. C233 compares composed periodic addresses with wrapping Int32 replay and final bank bounds. C234 compares bounded periodic Select layouts; unsupported CFG diamonds retain baseline. C235 checks directed ordering across the switch as well as within each segment. C236 extends directed calendar windows for nested affine Boolean predicates. C238 supports bounded composed address operations around segmented selections with final depth validation. C239 uses demanded low bits of wide affine operands in the calendar. C240 uses proved product addresses in calendar windows. C241 uses proved dependent phi progressions in calendar windows. C242 preserves unary address values in the calendar. C244 aligns source and transaction secondary induction bounds with the four-source calendar proof. C245 normalizes unary negation and complement in dependent affine phi updates. C246 intersects affine and periodic guard windows for segmented Select. | Проверить fixed-II границу, forwarding и commit/done retirement | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation |
| A18 | Target-dependent resource binding | Ограничено | Закрепить целевую библиотеку и binding | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling |
| A19 | Прогнозирование достижимой производительности | Ограничено Структурные оценки | Калибровать прогноз по наблюдениям | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical |
| A20 | Автоматический поиск по измеренным PPA | Ограничено Структурный DSE | Сравнить измерения вариантов, перспектива CW | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical |
| P01 | Синтез нескольких программных потоков исполнения | Открыто Общий lowering | Только статически известные workers | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P02 | Ограниченный TPL parallelism | Открыто | Отложить до ограниченного fixed fan-out/join | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P03 | Автоматическая генерация независимых аппаратных исполнителей | Ограничено | Проверить раздельность состояния исполнителей | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P04 | Межмодульные каналы | Ограничено HwChannel / специальные формы | Указать producer, consumer, ёмкость | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P05 | Blocking read/write → ready/valid | Открыто Общий lowering | Единичный transfer на ready && valid | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P06 | FIFO между асинхронными доменами | Ограничено IP-кандидаты | FIFO между доменами с контрактом reset | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P07 | Автоматический арбитраж общего ресурса | Ограничено Ограниченные планы | Фиксировать fairness и grant | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P08 | Параметрические аппаратные компоненты | Ограничено Структурный API | Сохранить structural parameters, ограничить специализации | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P09 | Иерархический синтез нескольких behavioral roots | Ограничено | Сохранить root → instance → module | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P10 | Несколько clock domains | Ограничено Модель и контракты | Явно объявлять clock/reset domains | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P11 | Генерация CDC компонентов | Ограничено Структурные/IP возможности | Выбрать подходящий CDC primitive для вида данных | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| P12 | AXI4 / AXI4-Stream | Ограничено Нет общего адаптера синтеза | Разделить memory-mapped и stream | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| P13 | Wishbone | Уточнить | Сначала проверить наличие backend и профиль | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| P14 | Автоматические интерфейсные адаптеры | Ограничено | Проверить ширину, байты и flow control | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| P15 | DMA с burst-транзакциями | Открыто Общий механизм не обнаружен | Ограничить burst, outstanding и ошибки | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| P16 | IP-XACT import/export для аппаратной композиции | Ограничено IP-контракты; сопоставимый полный поток не установлен | Версионированный subset import/export | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| §7.01 | ALU / Integer datapath | Ограничено | Проверить ALU и width при binding | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| §7.02 | Registers | Ограничено | Сохранение при stall и reset | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| §7.03 | Register File | Ограничено Ограниченные формы | Проверить порты и write visibility | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| §7.04 | ROM | Ограничено Ограниченные формы | Ограниченный ROM с pin содержимого | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| §7.05 | SRAM | Ограничено Bounded RAM | Профильный SRAM с timing | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA |
| §7.06 | BRAM inference | Ограничено Не подтверждён общий маршрут | Подтвердить конкретной target inference/report | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation |
| §7.07 | External DRAM interface | Открыто Общая генерация | За явно выбранным контроллером | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| §7.08 | Integer multiplier | Ограничено | Dedicated и shared реализация одного multiply | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| §7.09 | Multi-cycle arithmetic unit | Ограничено | Контракт ready/latency/II | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation |
| §7.10 | Floating-point unit | Открыто Общий HLS | Отдельные FP semantic и physical bindings | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| §7.11 | FIFO | Ограничено | Ёмкость, full и empty | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| §7.12 | Arbiter | Ограничено | Проверить выбор при конфликте | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| §7.13 | Skid buffer | Ограничено Elastic wrapper | Удержание payload при stall | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| §7.14 | AXI4 burst master | Открыто Общая генерация | Отложить до принятого burst profile | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| §7.15 | DSP pipeline | Ограничено | Типизированный datapath и rate contract | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| §7.16 | FIR filter | Ограничено Нет профильного planner | Профильный planner после rate/числовой семантики | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| §7.17 | FFT | Уточнить | Проверить наличие; кандидат radix-2 после layout/rate | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU |
| §7.18 | Stencil line buffer | Открыто Механизм не обнаружен | Отложить до схемы окон и портового бюджета | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation |
| §7.19 | CPU | Ограничено Intel 8080 | Исторический 8080 и общий Cpu.Step разделены | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling |
| §7.20 | SoC | Ограничено | Композиция после multi-root и интерфейсов | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| §7.21 | Multi-core hardware из нескольких программных workers | Открыто Общий lowering | Только статическая топология workers | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture |
| §8.01 | Verilog / SystemVerilog | Ограничено SystemVerilog | Проверять существующий SV по замороженному HWIR | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.02 | VHDL | Открыто Нативный общий emitter не обнаружен | Оценить адаптер и допустимый профиль | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.03 | SystemC behavioral model | Открыто | Отложить до верифицируемой behavioral модели | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.04 | SystemC RTL model | Открыто | Отдельный RTL-level scope и timing | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.05 | RTLIL | Открыто Нативный emitter не установлен | Оценить внешний путь из SV | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.06 | IP-XACT | Ограничено Отдельные IP-механизмы | Совместить экспорт с контрактом FG-12; витрина FG-14 | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces |
| §8.07 | AIG gate-level IR | Открыто Собственная общая генерация не установлена | Отложить до инструментальной цепочки и проверки эквивалентности | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.08 | C99 cycle-level model | Открыто Не установлен самостоятельный emitter | Отложить до cycle-accurate контракта | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.09 | FPGA bitstream pipeline | Ограничено Внешние инструменты и ограниченные профили | Закрепить внешние инструменты и part, проверить bitstream | FG-14 | [Ф08](08-ppa-backends.md) | Core Export |
| §8.10 | ASIC physical flow | Ограничено Внешний SKY130 эксперимент; Ограничено встроенный Studio workflow | Привязать внешний физический flow к exact candidate и PDK | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical |
| S01 | C\# Sources | Цель Studio | Граф объектов, call graph, storage identity, диагностика неподдерживаемых C\# конструкций | FG-S01 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S02 | Bindings &amp; IP | Цель Studio | Выбор моделей памяти, FU, портов, каналов, числовых форматов и интерфейсов | FG-S02 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S03 | HWIR | Цель Studio | Представление объектов, банков RAM, арбитров, циклических FSM, FU и межмодульных связей | FG-S03 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S04 | Optimization | Цель Studio | Универсальный resource allocation editor, scheduling, loop pipelining, общие DSE-варианты | FG-S04 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S05 | SystemVerilog | Цель Studio | Дополнительные backend-форматы, экспорт отдельных компонентов и интерфейсов | FG-S05 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S06 | Simulation | Цель Studio | Наблюдение нескольких транзакций, memory traffic, stalls, backpressure, независимые исполнители | FG-S06 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S07 | Verification | Цель Studio | Проверка семантики объектов, aliasing, memory ordering, scheduler и resource sharing | FG-S07 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |
| S08 | Physical Design | Цель Studio | Измеренный PPA сравнительных вариантов, автоматизированный выбор архитектуры | FG-S08 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 |

## Границы реализации по профилям

### Обмен

<a id="c1"></a><a id="c2"></a>Ф00. Кандидат fetch-only с отключёнными scheduling и HWIR. Для передачи нужны одинаковые байты и независимый контекст.

### Вызовы и локальные значения

<a id="c3"></a><a id="c4"></a><a id="c5"></a><a id="c6"></a><a id="c7"></a><a id="c8"></a><a id="c9"></a><a id="c10"></a><a id="c11"></a><a id="c12"></a><a id="c13"></a><a id="c14"></a><a id="c15"></a><a id="c16"></a><a id="c17"></a><a id="c18"></a><a id="c19"></a><a id="c20"></a><a id="c21"></a>FG-01/02. Точный receiver, привязка аргументов и локальных значений, ограниченные выражения и обновления. Проверять область видимости и порядок вычисления.

### Управление и память

<a id="c22"></a><a id="c23"></a><a id="c24"></a><a id="c25"></a><a id="c26"></a><a id="c27"></a><a id="c28"></a><a id="c29"></a><a id="c30"></a><a id="c31"></a><a id="c32"></a><a id="c33"></a><a id="c34"></a><a id="c35"></a><a id="c36"></a><a id="c37"></a><a id="c38"></a><a id="c39"></a><a id="c40"></a><a id="c41"></a><a id="c42"></a><a id="c43"></a><a id="c44"></a><a id="c45"></a>FG-03/04. Ветвления, вложенные switch, ранние выходы, локальные SSA-версии и маски индексов. Проверять продолжения и достижимость.

### Индексная SSA

<a id="c46"></a><a id="c47"></a><a id="c48"></a><a id="c49"></a><a id="c50"></a><a id="c51"></a><a id="c52"></a><a id="c53"></a><a id="c54"></a><a id="c55"></a><a id="c56"></a>FG-04. Маски произведений, определения FlowCapture, доминирование и влияние записи через alias. Неизвестный диапазон требует отдельного доказательства.

### Скалярные операции

<a id="c57"></a><a id="c58"></a><a id="c59"></a><a id="c60"></a><a id="c61"></a><a id="c62"></a><a id="c63"></a><a id="c64"></a><a id="c65"></a><a id="c66"></a><a id="c67"></a><a id="c68"></a><a id="c69"></a><a id="c70"></a><a id="c71"></a><a id="c72"></a><a id="c73"></a><a id="c74"></a><a id="c75"></a><a id="c76"></a><a id="c77"></a><a id="c78"></a><a id="c79"></a><a id="c80"></a><a id="c81"></a><a id="c82"></a><a id="c83"></a><a id="c84"></a><a id="c85"></a><a id="c86"></a><a id="c87"></a><a id="c88"></a>FG-02/04. Чистые короткие условия, безопасные частные случаи деления, checked-операций и сдвигов. Проверять типы, преобразования, порядок и отсутствие скрытых эффектов.

### Валидация и допуск

<a id="c89"></a><a id="c90"></a><a id="c91"></a><a id="c92"></a><a id="c93"></a><a id="c94"></a><a id="c95"></a><a id="c96"></a><a id="c97"></a><a id="c98"></a><a id="c99"></a><a id="c100"></a><a id="c101"></a><a id="c102"></a><a id="c103"></a><a id="c104"></a><a id="c105"></a><a id="c106"></a><a id="c107"></a><a id="c108"></a><a id="c109"></a><a id="c110"></a><a id="c111"></a><a id="c112"></a><a id="c113"></a><a id="c114"></a><a id="c115"></a><a id="c116"></a><a id="c117"></a><a id="c118"></a><a id="c119"></a><a id="c120"></a><a id="c121"></a><a id="c122"></a><a id="c123"></a><a id="c124"></a><a id="c125"></a><a id="c126"></a><a id="c127"></a><a id="c128"></a>FG-02/06. Проверка сигнатур, метаданных, аргументов и соответствия каталогу. Для преобразований проверять фактический тип и доступные свойства Roslyn.

### Скалярные выражения и RAM

<a id="c129"></a><a id="c130"></a><a id="c131"></a><a id="c132"></a><a id="c133"></a><a id="c134"></a><a id="c135"></a><a id="c136"></a><a id="c137"></a><a id="c138"></a><a id="c139"></a><a id="c140"></a><a id="c141"></a><a id="c142"></a>FG-02/04. Безопасное расширение чисел, битовые операции bool, сравнения, локальные обновления. Для 1R1W сверять порядок чтения и записи, адресные порты и режим коллизии.

### Кодек кандидата

<a id="c143"></a><a id="c144"></a><a id="c145"></a><a id="c146"></a><a id="c147"></a><a id="c148"></a><a id="c149"></a><a id="c150"></a><a id="c151"></a><a id="c152"></a><a id="c153"></a><a id="c154"></a><a id="c155"></a><a id="c156"></a><a id="c157"></a>Ф00. Канонический JSON, ограничения, типизированный отказ и сравнение с полным ожидаемым контекстом. Согласованность снимка при его создании обеспечивает владелец входов.

### C187 · FG-03/04/07/11 · составные адреса

В одном невложенном цикле исходный CFG доказывает первичный и дополнительный signed Int32 счётчики общего заголовка. Адрес может содержать их сложение, вычитание, умножение на литерал и unary plus. Каждый промежуточный узел проверяется по крайним значениям независимо, включая обновления счётчиков. Переполнение снимает доказательство. BIR заново разбирает упорядоченные операции и phi одного заголовка с ограничением глубины и числа узлов. Календарь восстанавливает прогрессию через `RamInductionAddress` и использует существующий анализ пересечений и минимального положительного расстояния. Для разных циклов и переменного множителя составное доказательство отсутствует, действует консервативный путь.

Обычный staged путь допускает несколько согласованных безусловных latch, fixed-II writeback требует один latch. Зависимости связывают точные физические события issue/capture и retirement, сохраняя порядок видимости и forwarding. [Сценарии C187](../../TEST_TODO.md#c187--fg-03040711--m13a17--syntheticnotrun).

### C188 · FG-03/07 · составной предел

Цепочка до восьми операций unchecked signed Int32 Add/Sub/Mul с константой допускает один маскированный или расширенный узкий формальный вход. Проверяются интервалы каждого узла и конечный предел. Исходный CFG, BIR и комбинаторный HWIR независимо восстанавливают форму и порядок операндов, включая константу слева. `BoundInput` сохраняет ordinal единственного входа. Динамическое убывание и неподдержанные физические формы сохраняют отказ. [Сценарии C188](../../TEST_TODO.md#c188--fg-0307--c06--syntheticnotrun).

### C195 · FG-03/04/07/11 · exceptional seed и календарь

Исходный анализ принимает отдельное значение trip 0 и affine tail при доказанном source alignment и упорядоченных latch одного CFG заголовка. BIR `TransactionBlockOrder` несёт `TailFirst` отдельно от `First`; календарь сравнивает точные пересечения календарных адресов и находит минимальную положительную дистанцию. Для `j0=2, j=i`, `i=0..3` ряд равен `2,0,1,2` и даёт self-conflict с `d=3`; для `j0=0` ряд `0,0,1,2` даёт `d=1`. Один trip сохраняет seed `3` при глубине 4, несмотря на latch `5`, и конфликтует только в cell 3. Cross example `j=3,5,6,7` и `k=2,3,4,5` пересекается на `j[0]=k[1]=3`, `d=1`. Out-of-bank seed, неверный latch-порядок, overflow либо отдельная recurrence без alignment proof оставляют консервативный отказ. Staged проверяет каждый latch, fixed-II принимает только одиночный latch. [Сценарии C195](../../TEST_TODO.md#c195--fg-03040711--m13a17--syntheticnotrun).

### C196 · FG-03/07 · C06 signed arithmetic shift

Для signed Int32 `>>` исходный lowerer сохраняет arithmetic shift и точное signed значение literal count; BIR и HWIR независимо проверяют форму, а физическая операция задаётся `ashr32_mask5` с младшими пятью битами счётчика, включая отрицательный literal. `(input & 255) >> 33` имеет максимум 127; `((input & 7) >> -1) + 1` имеет максимум 1. Переменный shift count и неподдержанная форма сохраняют типизированный отказ. [Сценарии C196](../../TEST_TODO.md#c196--fg-0307--c06--syntheticnotrun).

### C198 · FG-03/07 · C06 signed bounded left shift

Signed Int32 `<<` с literal count анализируется по эффективному count `count & 31`. Исходный CFG, BIR `TransactionLoopBound.Derive` и физический validator вычисляют крайние значения в widened арифметике и принимают результат только если весь интервал помещается в Int32. `(input & 7) << 2` даёт `[0,28]`; переполняющая bounded форма, переменный count и неверная форма BIR/HWIR сохраняют типизированный отказ. HWIR ожидает `shl32_mask5` в установленном bitcast/wrap envelope. [Сценарии C198](../../TEST_TODO.md#c198--fg-0307--c06--syntheticnotrun).

### C204 · FG-03/07 · C06 signed Int32 logical right shift

Для одного signed Int32 formal source analysis, ordered BIR bound analysis и physical HWIR validation независимо принимают только точную `>>>` форму с folded signed literal count и одним exact formal ordinal. Ненулевой эффективный count может начинаться с полного signed formal или ранее доказанного same-block local alias; count маскируется `& 31`. `input >>> 20` ограничен `[0,4095]`, `input >>> -1` — `[0,1]`, `(input & 255) >>> 33` — `[0,127]`. Эффективный count 0 сохраняет ранее доказанный signed interval; полный signed Int32 input при count 0 или 16 превышает loop cap и типизированно отказывает. BIR сохраняет ordered `Reinterpret` → `ShiftRight` → `Reinterpret`; HWIR требует точный physical signed bitcast → `lshr32_mask5` → unsigned bitcasts envelope. Статус `SourceReviewed`; QA `Synthetic/NotRun`, без production/runtime/qualification утверждений. [Сценарии C204](../../TEST_TODO.md#c204--fg-0307--c06--syntheticnotrun).
