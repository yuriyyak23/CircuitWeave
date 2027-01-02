# Фаза 06 · Числовая семантика и специализированные FU

## FG-10 · GAP-10 · fixed/floating/custom types и специализированные FU

Core Roslyn сохраняет знак, разрядность и продвижение встроенных целых. Checked-сужения, арифметика и обновления локалов требуют доказанного диапазона каждого промежуточного типа. Ограниченные static helpers проверяются в отдельных кадрах одной Compilation. При недоказанном диапазоне даётся отказ до HWIR.

## Проверка целочисленных профилей

- Сдвиги используют маску счётчика 5/6 бит, различают знаковое и логическое заполнение. Входной mux сохраняет тип данных и Int32 счётчика.
- При расширении со сменой знаковости сначала расширяются биты исходного типа, затем применяется bitcast. Checked unary minus требует исключить MinValue.
- Поддержанные постоянные делители сохраняют округление к нулю и знак остатка. Для −1 требуется исключить MinValue. Ноль отклоняется. Чистые условия с коротким замыканием допускают `/ 1` и `% 1`.
- Для RAM сначала доказывается допустимость промежуточной checked-операции, затем маска ограничивает адрес.

Core сопоставляет точный профиль умножения с типизированным BIR, операциями HWIR и расписанием ресурсов. Для каждого профиля проверяются масштаб, округление и переполнение. Для FP, SIMD и DSP требуются отдельные правила и ресурсы цели. [Фаза 03](03-cpu-schedule.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

## T19 · ROM с двоичным шагом

CIRCT может выбрать расширение basis + stride × unsigned index для ROM, если stride — степень двойки больше единицы. Выбор сравнивает фактическое число узлов с уже выбранным деревом диапазонов или битов. Умножение, константа шага и преобразования учитываются в стоимости. Преобразование допускается только после совпадения каждого слова в границах разрядности результата. Для неполной таблицы сохраняется исходная проверка `index < wordCount` и нулевой ответ вне ROM. Этот выбор описывает структуру HWIR и не подтверждает PPA.

SourceReviewed и Release CIRCT Backend BuildConfirmed. Адресное исполнение и PPA остаются NotRun. [Очередь](../../TEST_TODO.md#t19--rom--power-of-two-stride)

## FG-10/T06 · Fixed-point multiply v1

`csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile <bounded-profile> --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <sha> --stop-after rtl --clocked-rtl CandidateOnly` использует pinned request, workspace и producer pins. Поддержанные имена заданы в [контракте профилей](../../../src/CircuitWeave.Contracts/FixedPointMultiplyProfiles.cs). Signed16 допускает floor, toward-zero, nearest-ties-positive, nearest-ties-even и ceiling с wrap, а также floor и ceiling с saturate при F=1…15. Отдельный `signed16-q15-floor-saturate` допускает только F=15. Unsigned16 допускает floor, nearest-half-up, nearest-ties-even и ceiling с wrap, а также floor и ceiling с saturate при F=1…16.

Профили требуют ровно два 16-битных аргумента и сохраняют явный порядок стадий, ширину, signedness и режим overflow. Для signed wrap арифметический сдвиг округляет отрицательное значение вниз. Clamp-профили выполняют clamp до усечения. Floating point и DSP требуют отдельных правил и ресурсов. P00 MultiplyWord не задаёт Q-формат.

Core сверяет точный символ и typed BIR, последовательность операций, типы и константу, затем проверяет отображение на физические FU и forwarding в выданном HWIR. Отчёт `cw.fixed-point-mul-result/v1` содержит pins профиля, расписания и точных HWIR/SV, физические bindings и CandidateOnly. Несовпадение формы, масштаба или ресурса отклоняется.

SourceReviewed. Release CLI BuildConfirmed относится к ревизии в очереди. Независимые наблюдения и RTL исполнение NotRun. Kernel owner предоставляет точный C# и ожидаемые результаты, target owner — pinned schedule и target, Host/Linux — captures и tool pins. Путь приёмки описан в разделах MLIR, SV и pair ниже. FP/DSP и квалификация остаются открытыми. [Matcher](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-mul-v1).

## FG-10/T06 · Fixed-point HWIR replay v1

К штатному `fixed-point-mul-v1` добавить `--fixed-point-vectors <json> --fixed-point-vectors-sha256 <sha>`. Файл `cw.fixed-point-vectors/v1` связывает строки с request, snapshot, schedule input, profile, точными HWIR и RTL SHA. JSON ограничен 16 MiB и 1 100 000 tokens, число строк — 1..65 536.

Replay холодно открывает canonical pinned HWIR для поддержанных fixed-pipeline профилей: signed16/unsigned16 floor-wrap, signed toward-zero, unsigned nearest-half-up, signed nearest-ties-positive, signed nearest-ties-even, signed ceiling-wrap, signed Q15 floor-saturate, signed floor-saturate и signed ceiling-saturate. Бюджет проверки ограничен 16 777 216 произведением числа HWIR nodes на число строк. Каждая строка задаёт reset, enable, valid, два операнда и ожидаемые valid/result после фронта. Сброшенные транзакции учитываются как dropped; stall удерживает состояние. Независимый oracle вычисляет product как Int64, делит с остатком к нулю, затем применяет режим округления и signed clamp там, где он задан. Ties-even сравнивает удвоенный модуль остатка с делителем и корректирует частное только дальше половины или на точной половине с нечётным частным. Replay сопоставляет post-edge valid, результат HWIR, oracle и pinned vector, требует полного drain и conservation. Выход `cw.fixed-point-inspection/v1` остаётся CandidateOnly.

 Для проверки нужны pinned request, HWIR/SV, независимые vectors и schedule/target для штатного replay. Вектор обязан совпасть с HWIR, а HWIR — с независимой моделью. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-independent-oracle).

## FG-10/T06 · Signed16 toward-zero wrap v1

Профиль `signed16-toward-zero-wrap` принимает два Int16, вычисляет точное произведение Int32, делит на положительную степень двойки при F=1..15 и сужает результат до Int16 в unchecked. Деление округляет к нулю. BIR вычисляет знаковую маску, формирует поправку и прибавляет её к произведению перед последним сдвигом. Core проверяет типы, зависимости и привязку операций к физическим FU.

DivRem oracle проверяет округление отрицательного неполного произведения к нулю. Общие правила pins и статусы приёмки приведены в разделах replay и CIRCT. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--signed16-toward-zero-wrap).


## FG-10 · unsigned16 nearest-half-up wrap

<a id="fg-10--unsigned16-nearest-half-up-wrap"></a>

Профиль `unsigned16-nearest-half-up-wrap` принимает два UInt16 и F=1..16. BIR расширяет операнды до UInt32, умножает, прибавляет `1u << (F - 1)`, сдвигает вправо на F и сужает результат с wrap. Для всех входов промежуточное значение помещается в UInt32: 65535² + 2¹⁵ = 4,294,868,993, что меньше UInt32.MaxValue. Admission проверяет точный Add:uint, constant bias и порядок операций до и после физического размещения. Независимая модель replay вычисляет произведение и bias в UInt64.

SourceReviewed. Сборка этого профиля и функциональная приёмка остаются NotRun. Kernel owner предоставляет точный request, CLR oracle и ожидания, target owner — pinned schedule. Проверить half-up ties на raw (1,1) и (3,1) при F=1, F=16 maximum, wrap, stalls, reset и back-to-back. Неверный bias, пропущенный add и смешанные signedness должны отказать. [Очередь](../../TEST_TODO.md#fg-10--unsigned16-nearest-half-up-wrap)
## FG-10 · Retirement при инспекции

Штатная инспекция `fixed-point-mul-v1` выдаёт `Matched` после полного drain при наличии хотя бы одной завершённой транзакции. Векторы с одним сбросом, остановками или сбросом всех принятых транзакций отклоняются с `FG10-FIXED-REPLAY`. Обычный HWIR replay сохраняет подсчёт dropped и допускает такие последовательности для самостоятельного использования.

SourceReviewed, адресная проверка NotRun. Владелец kernel предоставляет независимые векторы, включая отрицательное неделимое произведение для проверки signed rounding. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10--fixed-point-replay-retirement).

## FG-10 · signed16 nearest ties positive wrap

Профиль `signed16-nearest-ties-positive-wrap` принимает два Int16 и F=1…15. Умножение и прибавление константы `1 << (F - 1)` выполняются в Int32. Максимальная сумма 2³⁰ + 2¹⁴ помещается в Int32. Затем следуют арифметический сдвиг на F и unchecked сужение до Int16. При равном расстоянии выбирается большее целое, например −1,5 даёт −1.

Независимый replay использует Int64 и деление с остатком. Для положительного остатка порог половины включён, для отрицательного требуется строгое превышение половины по модулю. Проверяются stall, reset и retirement.  Владелец kernel передаёт закреплённые request и CLR-векторы, владелец цели — расписание, Host/Linux — захват RTL. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10--signed16-nearest-ties-positive-wrap)

<a id="fg-10t06--signed16-nearest-ties-even-wrap"></a>

## FG-10/T06 · signed16 nearest ties even wrap

Профиль `signed16-nearest-ties-even-wrap` принимает два Int16 и F=1…15. Девять typed операций расширяют оба операнда до Int32, выполняют signed multiply, вычисляют floor quotient `q = product >> F`, извлекают `parity = q & 1`, прибавляют к продукту bias `(1 << (F−1)) − 1` и parity, затем выполняют финальный arithmetic shift на F и unchecked truncate до Int16. Точный HWIR matcher закрепляет обе widenings, multiply, wiring floor-q shift, parity AND с typed Int32 constant `1`, product+bias и последующее сложение parity, final shift и truncate. Он сверяет typed Int32 constants для обоих shift counts F, bias и parity mask, а также отсутствие дополнительных operands/constants. Bias и parity adjustment остаются в пределах Int32 для всего диапазона Int16.

Независимый Int64 oracle использует DivRem к нулю и сравнивает `2 * abs(remainder)` с `2^F`. При значении больше половины частное корректируется по знаку продукта, на точной половине — только если частное нечётное. Результат затем unchecked оборачивается в Int16. SourceReviewed, Release CLI BuildConfirmed, acceptance и RTL capture NotRun. Kernel owner передаёт pinned request и независимые CLR vectors, владелец цели — schedule, Host/Linux — captures. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Matcher](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--signed16-nearest-ties-even-wrap)

<a id="fg-10--signed16-ceiling-wrap"></a>

## FG-10 · signed16 ceiling wrap

`signed16-ceiling-wrap` принимает два Int16 и F=1…15. BIR расширяет операнды до Int32, вычисляет произведение, прибавляет `(1 << F) - 1`, выполняет арифметический сдвиг вправо на F и unchecked сужение до Int16. Максимальная сумма помещается в Int32. Admission сверяет типы, точный bias и порядок операций до и после размещения.

Независимый Int64 oracle использует DivRem и увеличивает частное только при положительном остатке. Для отрицательного остатка частное, округлённое к нулю, уже равно ceiling.  Kernel owner предоставляет pinned request и независимые CLR-векторы, владелец цели — schedule, Host/Linux — RTL captures. Проверить отрицательные и положительные остатки, точное деление, wrap, stall и reset. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10--signed16-ceiling-wrap)

<a id="fg-10--signed-q15-floor-saturate"></a>

## FG-10 · signed16 Q15 floor saturate

Профиль `signed16-q15-floor-saturate` допускает только F=15. Семь typed операций включают два расширения Int16 до Int32, multiply, arithmetic shift, сравнение частного с 32768, select 32767 или частного и truncate до Int16. HWIR admission проверяет точные eq/mux, типы и связи. Единственная пара, требующая saturation, — (−32768, −32768). CLI сообщает `Saturate`.

Int64 oracle проверяет floor через DivRem и clamp до Int16. Граничные случаи включают исключительную пару, соседние значения и отрицательные остатки. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10--signed-q15-floor-saturate)

<a id="fg-10--signed16-floor-saturate"></a>

## FG-10 · signed16 floor saturate

`signed16-floor-saturate` допускает F=1…15. Девять typed операций расширяют оба Int16 до Int32, вычисляют произведение и арифметический сдвиг на F, затем выполняют signed comparison и select для нижней границы, signed comparison и select для верхней границы и truncate до Int16. Границы берутся из объявленных Int32 constants −32768 и 32767. HWIR проверяет типы и связи, сравнивая значения битов даже при разных ID констант. Специализированный Q15 профиль сохраняется отдельно. CLI сообщает `Saturate`.

Int64 oracle проверяет floor через DivRem и clamp до Int16. Граничные случаи включают F=1…15, пределы clamp и отрицательные остатки. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10--signed16-floor-saturate)

<a id="fg-10--unsigned16-nearest-ties-even-wrap"></a>

## FG-10 · unsigned16 nearest ties even wrap

`unsigned16-nearest-ties-even-wrap` принимает два `ushort` и F=1…16. Девять typed операций в порядке SSA включают два расширения до `uint`, multiply, логический сдвиг произведения на F, выделение чётности частного через `& 1u`, прибавление к произведению bias `2^(F−1)−1`, прибавление чётности, логический сдвиг суммы на F и unchecked сужение до `ushort`. Максимальная сумма `65535² + 32768` помещается в UInt32. Admission сверяет точные типы, связи, обе константы сдвига, маску и bias в BIR и HWIR. Физическая проверка учитывает только подтверждённое forwarding. Другие формы и масштабы вне диапазона отклоняются.

Независимый Int64 replay использует DivRem, сравнивает удвоенный остаток с делителем и увеличивает частное при превышении половины или нечётном частном на точной половине. Результат сужается с wrap. Проверяются post-edge valid и данные, reset, enable, stall и завершение транзакций.  Kernel owner предоставляет pinned request и независимые CLR-векторы, target owner — расписание, Host/Linux — RTL captures. Проверить F=1 и F=16, точную половину с чётным и нечётным частным, соседние остатки и максимальные операнды. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10--unsigned16-nearest-ties-even-wrap)

<a id="fg-10--unsigned16-floor-saturate"></a>

## FG-10/T06 · unsigned16 floor saturate

`unsigned16-floor-saturate` допускает F=1…16. Семь typed операций выполняют два zext UInt16 до UInt32, точное произведение, логический сдвиг на F, unsigned comparison, select и truncate до UInt16. В HWIR сравнение с максимумом использует `lt_unsigned` с обратным порядком операндов, затем `mux` выбирает 65535 или сдвинутое значение. Проверяются точные типы, константы, связи и размещение FU. CLI сообщает `Saturate`.

Независимый Int64 oracle вычисляет произведение и частное через DivRem, ограничивает частное пределами UInt16 и только затем сужает его.  Kernel owner передаёт pinned request и независимые CLR-векторы, владелец цели — schedule, Host/Linux — захваты и pins. Проверить границу 65535, насыщение, F=1 и F=16, stall и reset. Подмена порядка сравнения, signedness или входа mux должна отказать. [Профиль](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10--unsigned16-floor-saturate)

<a id="fg-10--unsigned16-ceiling-wrap"></a>

## FG-10/T06 · unsigned16 ceiling wrap

`unsigned16-ceiling-wrap` допускает F=1…16 и exact source `unchecked((ushort)((((uint)a * (uint)b) + U32BiasLiteral) >> FInt32Literal))`, где bias равен `2^F−1`. В худшем случае при F=16 `65535² + 65535 = 4,294,901,760`, что ниже `UInt32.MaxValue`; UInt32 product и biased sum не переполняются. Профиль использует существующий exact six-operation matcher и physical check: zext, zext, mul, add, lshr, trunc с заданными типами, constants, SSA edges и FU reservations. CLI сообщает `Ceiling`/`Wrap`.

Независимый DivRem oracle увеличивает quotient только при положительном remainder, затем применяет UInt16 wrap.  Kernel owner предоставляет pinned request и CLR vectors, target owner — pinned schedule, Host/Linux — точные RTL captures и tool pins. Следующий результат — F=1…16, точная кратность и ненулевой остаток, максимум biased sum, wrap boundary, stall/reset/drain. [Profile](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Queue](../../TEST_TODO.md#fg-10--unsigned16-ceiling-wrap).

<a id="fg-10t06--unsigned16-ceiling-saturate"></a>

## FG-10/T06 · unsigned16 ceiling saturate

`unsigned16-ceiling-saturate` допускает F=1…16. Восемь typed BIR операций включают два UInt16→UInt32 zext, mul, UInt32 add с bias `2^F−1`, logical shift на F, unsigned comparison, select и truncate. Clamp выбирает 65535 при превышении UInt16.MaxValue. Промежуточная сумма не переполняет UInt32.

Независимый DivRem oracle увеличивает quotient при положительном остатке и ограничивает результат до 65535. Профиль использует обычные MLIR/SV/pair пути с отдельными pins. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-10t06--unsigned16-ceiling-saturate).

<a id="fg-10t06--signed16-ceiling-saturate"></a>

## FG-10/T06 · signed16 ceiling saturate

`signed16-ceiling-saturate` допускает F=1…15. Typed BIR сохраняет signed Int32 product, добавляет bias `2^F−1`, выполняет ASHR на F, затем применяет обе границы Int16 (`−32768` и `32767`) до truncate. Clamp до усечения обязателен: переполнение результата нельзя скрыть wrap-сужением. Форма, типы, bias, SSA-порядок и назначение FU проверяются штатным профилем.

Профиль проходит обычные fixed-point и CIRCT MLIR/SV/pair пути с их существующими pins и reader checks. SourceReviewed; acceptance NotRun. Следующий результат — независимые Int64/DivRem ожидания и точные captures от владельцев kernel, target и Host/Linux. [Очередь](../../TEST_TODO.md#fg-10t06--signed16-ceiling-saturate).

<a id="fg-10t06--fixed-point-circt-mlir-v1"></a>

## FG-10/T06 · Fixed-point CIRCT MLIR v1

`csharp-hls produce --result-format fixed-point-circt-mlir-v1` сохраняет те же bounded fixed-point profiles, pinned schedule и `CheckPhysical`, но требует пару independent vectors + raw SHA. Replay должен принять не менее одной транзакции до retirement; затем CLI строит CIRCT MLIR из exact validated HWIR. `CheckPhysical` сверяет data ports по exact имени, типу `Int16`/`UInt16` и направлению. `cw.fixed-point-circt-mlir/v1` содержит profile/vector pins, replay, canonical HWIR, native RTL и CIRCT MLIR с отдельными SHA. Неподдержанная форма MLIR получает `HWC0710`; CIRCT SV и RTL execution остаются `NotRun`.

 Kernel owner предоставляет pinned request и независимые vectors, target owner — pinned schedule; Host/Linux — дальнейшее CIRCT toolchain execution и captures. Следующий результат — cold inspection отчёта и mutation refusals на profile/vector/HWIR/RTL/MLIR pins. [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Matcher](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [Queue](../../TEST_TODO.md#fg-10t06--fixed-point-circt-mlir-v1).

<a id="fg-10t06--fixed-point-circt-sv-v1"></a>

## FG-10/T06 · Fixed-point CIRCT SV v1

`fixed-point-circt-sv-v1` adds an audited CIRCT SV export to the same fixed-point profile, pinned schedule and independent vector replay. It requires exact HWIR, MLIR and firtool pins. On Linux, Core issues through the pinned firtool bridge; cold reader uses `--fixed-point-check-sv <json> --fixed-point-check-sv-sha256 <sha>` and does not invoke firtool. The reader binds the receipt to exact request/snapshot/schedule/profile/vector/HWIR/native RTL/MLIR context and replay, then checks the SV module ABI and exact tool invocation audits. Output `cw.fixed-point-circt-sv/v1` remains `CandidateOnly`; runtime and cold execution are `NotRun`.

 Next observable result is cold reopen from the raw-pinned receipt with mutation refusals for context, SV bytes, ABI and tool audit. [Writer and reader](../../../src/CircuitWeave.Cli/FixedPointCirctSv.cs) · [CLI entry](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Queue](../../TEST_TODO.md#fg-10t06--fixed-point-circt-sv-v1).

<a id="fg-10t06--fixed-point-circt-pair-v1"></a>

## FG-10/T06 · Fixed-point CIRCT pair v1

`fixed-point-circt-pair-v1` requires the checked fixed-point CIRCT SV receipt and raw SHA. The pair export binds the exact profile, vectors, canonical HWIR, native RTL, MLIR, CIRCT SV and source replay context; the reader replays the numeric model and regenerates native RTL/MLIR before preparing standard `prepare-clocked-parity` inputs. The shared clocked contract requires 5…4096 rising edges, low sample output hold from previous Q, high sample expected output, and reset/enable/stall coverage. The approved Host SDK produces the standard audited paired receipt, and `reopen-clocked-parity` reopens it cold. Legacy `inspect-clocked-parity` refuses numeric pair exports.

 Runtime and cold execution remain NotRun. Next result is two independently captured native/CIRCT runs, audited receipt and cold reopen with mutations of profile/native/CIRCT/HWIR/MLIR pins. [Pair reader](../../../src/CircuitWeave.Cli/FixedPointParity.cs) · [Clocked commands](../../../src/CircuitWeave.Cli/ClockedParityCommand.cs) · [Queue](../../TEST_TODO.md#fg-10t06--fixed-point-circt-pair-v1).

<a id="fg-10--fixed-replay-stage-conservation"></a>

## FG-10/T06 · Fixed replay stage conservation

`FixedPointPipelineReplay` сверяет post-edge valid и операционные стадии с независимой моделью. Conservation требует `accepted = retired + dropped + inFlight`; выходная valid-стадия на входном edge уже считается retired. CLI выполняет `CheckPhysical` до replay. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10--fixed-replay-stage-conservation)

<a id="fg-10t06--fixed-replay-operand-lineage"></a>

### FG-10/T06 · Fixed replay operand lineage

Штатные produce и cold clocked-parity требуют один 32-bit mul с двумя точными 16→32 widening в порядке интерфейса. Проверка прослеживает forwarding registers до входных портов и trunc результата. Control inputs не допускаются как numeric data. Несовпадение даёт `FG10-FIXED-REPLAY`. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel и verification owners предоставляют независимые vectors, Host — закреплённые captures. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-replay-operand-lineage)

<a id="fg-10t06--fixed-replay-shift-scale"></a>

### FG-10/T06 · Fixed replay shift scale

Общий replay сверяет точные signed/unsigned hardware shift kinds и 32-bit shift constant до аппаратной маски: обычный профиль — `F`, ties-even — `F/F`, signed toward-zero — `F/31`. Финальный сдвиг на 31 должен брать widened product непосредственно через signedness adapter. Константа допускается как raw `UInt32` либо typed bitcast из `Int32`; forwarding проверяется по существующим правилам. Несовпадение даёт `FG10-FIXED-REPLAY`. SourceReviewed, Release CLI BuildConfirmed (3950 warnings, 0 errors), runtime/paired exchange NotRun. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-replay-shift-scale)

<a id="fg-10t06--fixed-pair-canonical-profile"></a>

### FG-10/T06 · Canonical fixed-point pair profile

Общий `TypedOperationCount` задаёт точное число typed BIR операций для каждого профиля. Admission и cold pair сверяют его с числом operation IDs. Для `signed16-ceiling-saturate` требуется 10 операций. SourceReviewed, acceptance NotRun. [Контракт](../../../src/CircuitWeave.Contracts/FixedPointMultiplyProfiles.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-pair-operation-count).

Cold pair reader проверяет полный canonical profile до открытия HWIR/RTL. Требуются поддержанные mode/fraction, exact symbol, SHA256 typed/behavioral digests и непрерывные operation IDs одного префикса. Неполная, неканоническая или неподдержанная форма отклоняется с `FG10-FIXED-PAIR`. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel и verification owners предоставляют pinned independent vectors, Host — captures для cold reopen. [Reader](../../../src/CircuitWeave.Cli/FixedPointParity.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-pair-canonical-profile).
