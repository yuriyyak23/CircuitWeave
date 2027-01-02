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

Профили требуют ровно два 16-битных аргумента и сохраняют явный порядок стадий, ширину, signedness и режим overflow. Специальный `signed16-q15-floor-saturate` при F=15 проверяет единственный выход за предел 32768 через eq/mux. Общие signed floor/ceiling saturate при F=1…15 проверяют обе границы Int16 через signed comparisons и mux. Unsigned floor/ceiling saturate при F=1…16 проверяют верхнюю границу 65535 через unsigned comparison и mux. Ограничение выполняется до trunc. Floating point и DSP требуют отдельных правил и ресурсов. P00 MultiplyWord не задаёт Q-формат.

Core сверяет точный символ и typed BIR, последовательность операций, типы и константу, затем проверяет отображение на физические FU и forwarding в выданном HWIR. Отчёт `cw.fixed-point-mul-result/v1` содержит pins профиля, расписания и точных HWIR/SV, физические bindings и CandidateOnly. Несовпадение формы, масштаба или ресурса отклоняется.

SourceReviewed. Release CLI BuildConfirmed относится к ревизии в очереди. Независимые наблюдения и RTL исполнение NotRun. Kernel owner предоставляет точный C# и ожидаемые результаты, target owner — pinned schedule и target, Host/Linux — captures и tool pins. Путь приёмки описан в разделах MLIR, SV и pair ниже. FP/DSP и квалификация остаются открытыми. [Matcher](../../../src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-mul-v1).

## FG-10/T06 · Fixed-point HWIR replay v1

К штатному `fixed-point-mul-v1` добавить `--fixed-point-vectors <json> --fixed-point-vectors-sha256 <sha>`. Файл `cw.fixed-point-vectors/v1` связывает строки с request, snapshot, schedule input, profile, точными HWIR и RTL SHA. JSON ограничен 16 MiB и 1 100 000 tokens, число строк — 1..65 536.

Replay холодно открывает canonical pinned HWIR для всех профилей из контракта FixedPointMultiplyProfiles, включая signed и unsigned saturate. Бюджет проверки ограничен 16 777 216 произведением числа HWIR nodes на число строк. Каждая строка задаёт reset, enable, valid, два операнда и ожидаемые valid/result после фронта. Сброшенные транзакции учитываются как dropped, stall удерживает состояние. Независимый oracle вычисляет product как Int64, делит с остатком к нулю, затем применяет режим округления и заданные границы Int16 или UInt16. Ties-even сравнивает удвоенный модуль остатка с делителем и корректирует частное только дальше половины или на точной половине с нечётным частным. Replay сопоставляет post-edge valid, результат HWIR, oracle и pinned vector, требует полного drain и conservation. Выход `cw.fixed-point-inspection/v1` остаётся CandidateOnly.

 Для проверки нужны pinned request, HWIR/SV, независимые vectors и schedule/target для штатного replay. Вектор обязан совпасть с HWIR, а HWIR — с независимой моделью. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-independent-oracle).

## FG-10/T06 · Формы округления и насыщения

<a id="fg-10--unsigned16-nearest-half-up-wrap"></a>
<a id="fg-10t06--signed16-nearest-ties-even-wrap"></a>
<a id="fg-10--signed16-ceiling-wrap"></a>
<a id="fg-10--signed-q15-floor-saturate"></a>
<a id="fg-10--signed16-floor-saturate"></a>
<a id="fg-10--unsigned16-nearest-ties-even-wrap"></a>
<a id="fg-10--unsigned16-floor-saturate"></a>
<a id="fg-10--unsigned16-ceiling-wrap"></a>
<a id="fg-10t06--unsigned16-ceiling-saturate"></a>
<a id="fg-10t06--signed16-ceiling-saturate"></a>
<a id="fg-10t06--signed16-toward-zero-wrap-v1"></a>
<a id="fg-10--signed16-nearest-ties-positive-wrap"></a>
<a id="fg-10--signed16-q15-floor-saturate"></a>
<a id="fg-10t06--unsigned16-floor-saturate"></a>
<a id="fg-10t06--unsigned16-ceiling-wrap"></a>

Все строки используют проверку exact typed BIR, SSA, HWIR и FU из общего профиля. Операнды расширяются до Int32 или UInt32 перед умножением. Независимый эталон вычисляет Int64 product и DivRem, применяет округление и проверяет wrap или clamp. Векторы должны охватывать крайние F, точную кратность, остатки по обе стороны порога, переполнение результата, stall, reset и drain.

| Профили | Аппаратная форма и различающий вектор |
|---|---|
| `signed16-toward-zero-wrap` | Перед ASHR на F прибавляется поправка `(product >> 31) & (2^F−1)`. Проверить отрицательное неделимое произведение. [Очередь](../../TEST_TODO.md#fg-10t06--signed16-toward-zero-wrap) |
| `unsigned16-nearest-half-up-wrap`, `signed16-nearest-ties-positive-wrap` | Bias `2^(F−1)` до сдвига, затем wrap. Проверить точную половину. Signed ties выбирают большее целое, например −1,5 → −1. [Unsigned](../../TEST_TODO.md#fg-10--unsigned16-nearest-half-up-wrap) · [Signed](../../TEST_TODO.md#fg-10--signed16-nearest-ties-positive-wrap) |
| `signed16-nearest-ties-even-wrap`, `unsigned16-nearest-ties-even-wrap` | Два сдвига на F, поправка `(product >> F) & 1` и bias `2^(F−1)−1`. Проверить половину с чётным и нечётным частным, соседние остатки и крайние операнды. [Signed](../../TEST_TODO.md#fg-10t06--signed16-nearest-ties-even-wrap) · [Unsigned](../../TEST_TODO.md#fg-10--unsigned16-nearest-ties-even-wrap) |
| `signed16-ceiling-wrap`, `unsigned16-ceiling-wrap` | Bias `2^F−1` до сдвига, затем wrap. Проверить ненулевой остаток, максимум biased sum и границу wrap. [Signed](../../TEST_TODO.md#fg-10--signed16-ceiling-wrap) · [Unsigned](../../TEST_TODO.md#fg-10--unsigned16-ceiling-wrap) |
| `signed16-floor-saturate`, `unsigned16-floor-saturate` | Сдвиг без bias и clamp до trunc. Signed проверяет обе границы Int16, unsigned — максимум UInt16. Проверить значения рядом с пределами, включая отрицательный остаток signed. [Signed](../../TEST_TODO.md#fg-10--signed16-floor-saturate) · [Unsigned](../../TEST_TODO.md#fg-10--unsigned16-floor-saturate) |
| `signed16-q15-floor-saturate` | F=15, eq/mux для единственного случая насыщения `(−32768, −32768)`. Проверить этот случай и соседние значения. [Очередь](../../TEST_TODO.md#fg-10--signed-q15-floor-saturate) |
| `signed16-ceiling-saturate`, `unsigned16-ceiling-saturate` | Bias `2^F−1`, сдвиг, signed clamp с обеих сторон или unsigned clamp сверху, затем trunc. Проверить точное частное и результат, выходящий за диапазон. [Signed](../../TEST_TODO.md#fg-10t06--signed16-ceiling-saturate) · [Unsigned](../../TEST_TODO.md#fg-10t06--unsigned16-ceiling-saturate) |

## FG-10 · Retirement при инспекции

`fixed-point-mul-v1` выдаёт `Matched` после полного drain с хотя бы одной завершённой транзакцией. Сценарий без retirement отклоняется с `FG10-FIXED-REPLAY`. Самостоятельный HWIR replay допускает такой сценарий для проверки dropped и conservation. [Очередь](../../TEST_TODO.md#fg-10--fixed-point-replay-retirement)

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

`fixed-point-circt-pair-v1` requires the checked fixed-point CIRCT SV receipt and raw SHA. The pair export binds the exact profile, vectors, canonical HWIR, native RTL, MLIR, CIRCT SV and source replay context; the reader replays the numeric model and regenerates native RTL/MLIR before preparing standard `prepare-clocked-parity` inputs. The shared clocked contract requires 5…4096 rising edges, low sample output hold from previous Q, high sample expected output, and reset/enable/stall coverage. The approved Host SDK produces the standard audited paired receipt for cold `reopen-clocked-parity`.

 Runtime and cold execution remain NotRun. Next result is two independently captured native/CIRCT runs, audited receipt and cold reopen with mutations of profile/native/CIRCT/HWIR/MLIR pins. [Pair reader](../../../src/CircuitWeave.Cli/FixedPointParity.cs) · [Clocked commands](../../../src/CircuitWeave.Cli/ClockedParityCommand.cs) · [Queue](../../TEST_TODO.md#fg-10t06--fixed-point-circt-pair-v1).

<a id="fg-10--fixed-replay-stage-conservation"></a>

## FG-10/T06 · Fixed replay stage conservation

`FixedPointPipelineReplay` сверяет post-edge valid и операционные стадии с независимой моделью. Conservation требует `accepted = retired + dropped + inFlight`; выходная valid-стадия на входном edge уже считается retired. CLI выполняет `CheckPhysical` до replay. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [CLI](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs) · [Очередь](../../TEST_TODO.md#fg-10--fixed-replay-stage-conservation)

<a id="fg-10t06--fixed-replay-operand-lineage"></a>

### FG-10/T06 · Fixed replay operand lineage

Штатные produce и cold clocked-parity требуют один 32-bit mul с двумя точными 16→32 widening в порядке интерфейса. Проверка прослеживает forwarding registers до входных портов и trunc результата. Control inputs не допускаются как numeric data. Несовпадение даёт `FG10-FIXED-REPLAY`. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel и verification owners предоставляют независимые vectors, Host — закреплённые captures. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-replay-operand-lineage)

<a id="fg-10t06--fixed-replay-shift-scale"></a>

### FG-10/T06 · Fixed replay shift scale

Общий replay сверяет точные signed/unsigned hardware shift kinds и 32-bit shift constant до аппаратной маски. Обычный профиль использует `F`, ties-even — `F/F`, signed toward-zero — `F/31`. Сдвиг извлечения знака на 31 берёт widened product непосредственно через signedness adapter. Константа допускается как raw `UInt32` либо typed bitcast из `Int32`, forwarding проверяется по существующим правилам.

Для floor проверяется прямой widened product. Для ceiling и nearest-half-up/ties-positive проверяется exact typed `product + bias` перед сдвигом, включая signed adapter. Bias равен `2^F−1` для ceiling и `2^(F−1)` для nearest. Несовпадение даёт `FG10-FIXED-REPLAY` до сравнения строк. SourceReviewed, Release CLI BuildConfirmed (3950 warnings, 0 errors), acceptance/cold/RTL NotRun. [Replay](../../../src/CircuitWeave.Verification/FixedPointPipelineReplay.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-replay-shift-scale) · [Product и bias](../../TEST_TODO.md#fg-10t06--fixed-replay-rounding-bias).

Профили toward-zero и ties-even проверяются от trunc через final shift `F`, typed adapter, sum и ordered AND correction. Toward-zero извлекает знак widened product сдвигом на 31, маскирует `2^F−1` и добавляет correction к product. Ties-even извлекает частное сдвигом product на `F`, использует mask 1 и добавляет parity к product с bias `2^(F−1)−1`. Signed adapters проверяются через forwarding. Несовпадение даёт `FG10-FIXED-REPLAY`. SourceReviewed, acceptance/cold/RTL NotRun. [Correction lineage](../../TEST_TODO.md#fg-10t06--fixed-replay-correction-lineage).

Clamp lineage проверяется от trunc. Q15 сравнивает shifted с 32768 и выбирает 32767 либо исходное значение. Общий signed clamp проверяет верхний mux по `32767 < lowerClamp`, затем нижний mux по `shifted < −32768`. Unsigned проверяет верхний mux по `65535 < shifted`. Signed отрицательная граница сверяется по raw bits. Wrap-профили связывают trunc непосредственно с final shift. Несовпадение даёт `FG10-FIXED-REPLAY` до сравнения строк. SourceReviewed, Release CLI BuildConfirmed (3950 warnings, 0 errors), acceptance/cold/RTL NotRun. [Clamp lineage](../../TEST_TODO.md#fg-10t06--fixed-replay-clamp-lineage).

<a id="fg-10t06--fixed-pair-canonical-profile"></a>

### FG-10/T06 · Canonical fixed-point pair profile

Общий `TypedOperationCount` задаёт точное число typed BIR операций для каждого профиля. Admission и cold pair сверяют его с числом operation IDs. Для `signed16-ceiling-saturate` требуется 10 операций. SourceReviewed, acceptance NotRun. [Контракт](../../../src/CircuitWeave.Contracts/FixedPointMultiplyProfiles.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-pair-operation-count).

Cold pair reader проверяет полный canonical profile до открытия HWIR/RTL. Требуются поддержанные mode/fraction, exact symbol, SHA256 typed/behavioral digests и непрерывные operation IDs одного префикса. Неполная, неканоническая или неподдержанная форма отклоняется с `FG10-FIXED-PAIR`. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel и verification owners предоставляют pinned independent vectors, Host — captures для cold reopen. [Reader](../../../src/CircuitWeave.Cli/FixedPointParity.cs) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-pair-canonical-profile).
