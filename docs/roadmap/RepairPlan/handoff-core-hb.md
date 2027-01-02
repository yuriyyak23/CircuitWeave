# Передача Core / HB

Активный указатель. Записи по ID и версии сверять с [Studio](handoff-studio.md), [CURRENT](CURRENT.md), [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md), [PQ](../QualificationTrustPlan/README.md) и [очередью проверок](../../TEST_TODO.md). Полная история с командами, ревизиями и pins — [снимок Core/HB](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md). Ищи ID и версию в снимке; относительные ссылки снимка рассчитаны от исходного каталога RepairPlan.

## CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · C2

Core Export — WriterReady в исходниках после reader HB и Studio Contracts. Core TryExportNopReaderReadyV1 получает результат ReadNopStepV1; сериализация публичного DTO сама по себе не подтверждает происхождение. HB NopReaderReadyExportReaderV1.TryRead и StudioNopReaderReadyExportBoundaryV1.TryRead проверяют canonical bytes, custody и независимые pins. JSON UTF-8 camelCase, глубина 16, до 96 МиБ, до 3 source pins по 1–16 МиБ, ordinal paths, SHA-256, оба capability false. Частичные pins отклоняются. Исторический Proposed и PascalCase не являются wire-контрактом.

Host поставляет независимые AttemptId, OwnerId, CustodyId, lease, canonical SHA и path→SHA с точными байтами. Deployment поставляет approved DLL/runtime и независимые pins. Фактический same-attempt обмен NotRun; Integrated, runtime и PQ не подтверждены. SHA исходников и команды сохранены в снимке по ID.

## FG и Whole CPU · открытые входы

| ID | Владелец и ближайший результат |
|---|---|
| T29/RW48 · C554 | Core CLI, CPU/Host и target: preview/inspect/reopen STA/NOP, сверка RAM response latch, календаря и pins. Независимые SEM, 64 КиБ image, accepted events и Host/Linux captures нужны для исполнения. [Очередь](../../TEST_TODO.md#t29rw48--response-latch-destination) |
| T36/RW54 | Kernel owner — независимые reset/commit vectors, Core RAM — два плана одного BIR, Host/Linux — четыре точных захвата и tool pins. Проверить полный HWIR reset-образ и выбранный банк в RTL при reset, hold и записи. [Reset](../../TEST_TODO.md#t36rw54--all-bank-reset-image) · [VCD](../../TEST_TODO.md#t36rw54--vcd-header-directives) |
| C593/RW47/T28 | Core CLI и target: сравнение осей с двумя утверждёнными RAM latency профилями и отдельными захватами. [Очередь](../../TEST_TODO.md#c593--target-ram-read-latency) |
| C624 | Core Orchestration/CLI, CPU/sample и target: cold CMA memory и PC/A checks; mixed STA→CMA→STA→NOP требует независимых SEM1/SEM2, календаря и RTL captures. [Очередь](../../TEST_TODO.md#c624--cold-cma-state-commit) |
| FG-08/09/14 · EXT03 | Core CLI и kernel/Host: dual-root summary opt-in и elastic pair custody; нужны pinned source/schedule, независимые ready/valid и Host captures. [Очередь](../../TEST_TODO.md#fg-080914--dual-root-summary-opt-in) |
| FG-10/T06 | Core CLI и Host/Linux: fixed-point CIRCT MLIR, SV и paired EXT03 — отдельные границы. Нужны pinned numeric vectors, target schedule, approved firtool и парные captures. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-circt-mlir-v1) |
| FG-15/16 | Core Roslyn, kernel и target: bounded shapes, masked local index и static delegate; нужны pinned requests, независимый CLR oracle и schedule. [План](../CWFunctionalGapPlan/09-bounded-runtime.md) |
| T34/RW52 · T31/RW50 | Core CLI/Orchestration и Host/Linux: deadline до локального commit и раздельность physical stage invocations. Нужны Host receipt/context и реальные mapped reports с общими target/tool pins. [Очередь](../../TEST_TODO.md#t34rw52--runtime-deadline-local-commit) |

Последние записи Core/HB относятся к Core HEAD `732119683cea9148eeb76f147ec76dc433c36e6e` с локальными изменениями; HB `4668d3c5d703f5174e45fc088645304fa18f500d`. CLI Release BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`; число warnings и рабочие blobs указаны в снимке по ID. HB frozen reader: та же конфигурация проекта HardwareBridge.CSharpCapture, 6 warnings и 0 errors. SourceReviewed и BuildConfirmed ограничены указанными рабочими файлами. Исполнение, обмен и cold reopen NotRun. PQ, protected и remote требуют отдельных независимых evidence. WinUI исключён.

## FG-04/C550 и FG-15/02 A05 · Bounded RAM address и static helper

Редактор Codex, владельцы Core Memory и Core Roslyn. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`. Рабочий diff `RoslynBoundedRamMaterializer.cs e37e0079ff1ae0201bd1335dbe37cfd0d42f093e` и `ImmediateStaticDelegate.cs 92350973fd5515777d495a86bbcfb7c393437674` (субагент delegates). Штатные пути `HardwareCompiler.Memory.ExtractBoundedRamAsync` → HWIR validation/RTL и `csharp-hls produce` → exact call binding/BIR. Схемы и внешние контракты прежние. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 0 ошибок). Исполнение и обмен NotRun. Владелец kernel передаёт pinned source и независимые CLR ожидания, Host/Linux — captures и pins. [C550](../../TEST_TODO.md#fg-04c550--same-address-mask-union) · [A05](../../TEST_TODO.md#fg-15--user-conversion-arguments)


## FG-10/T06 · Fixed-point replay operand lineage

Core Verification, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `FixedPointPipelineReplay.cs 2f7b971f14ec54129e9ce26df84ccd723bae6301`. При штатном produce и холодном чтении clocked parity replay сверяет точный порядок двух расширенных операндов, один promoted multiply, truncate выхода и отсутствие control inputs в графе данных. Отказ `FG10-FIXED-REPLAY`, схемы прежние. SourceReviewed, Release CLI BuildConfirmed (3949 предупреждений, 0 ошибок), acceptance NotRun. Kernel owner — pinned source и числовые векторы, target — pinned schedule, Host/Linux — firtool receipt и два RTL captures. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-replay-operand-lineage).


## FG-04/C550 · XOR масок одного RAM-адреса

Core Memory, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `RoslynBoundedRamMaterializer.cs 4e9d703b715baf1c7e1babdb7be5fdcbf2849b52`. Через `HardwareCompiler.Memory.ExtractBoundedRamAsync` два маскированных значения с одним exact Int32 formal и одним wrapping offset нормализуются в BIR по XOR масок. Unknown bits сохраняются до финального доказательства диапазона. Нормализованный адрес проходит штатный HWIR validator и доступен CIRCT SV emitter. Выход за профиль даёт `CW-RAM-FE-001`. SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Kernel owner — pinned C# и независимые CLR ожидания, Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-04c550--same-address-mask-xor).


## FG-15/02 A05 · Exact typed optional default

Core Roslyn, редактор Codex, исходники субагент delegates. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `ImmediateStaticDelegate.cs 546b98d674febf19dfc7e8d32c076a7efd92b126`. Через `csharp-hls produce` exact owned call принимает omitted scalar argument, представленный typed default operation с точными типом и constant value вызываемой сигнатуры. SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), фактическая Roslyn operation shape и acceptance NotRun. Kernel owner — pinned C# и CLR vectors, target/Host — schedule и captures. [Очередь](../../TEST_TODO.md#fg-15--typed-optional-default).


## T29/RW48 C554 · Architectural state outside retirement

Core CLI, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `LiveCpuStepMemoryObservation.cs d396c93915e17db991f09c2b7d6fdb7359d0c624`. Общий reader native/CIRCT сверяет, что вне reset или сертифицированного enabled retirement PC, A, ordinal и cycles остаются равны pre-edge Q. Удержание retired во время stall не даёт нового commit. Отказ `T29-LIVE-STEP-MEMORY`; схемы прежние. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. CPU/Host — запрос, capture, 64 КиБ и независимые SEM, target — календарь, Host/Linux — captures и журнал RAM. [Очередь](../../TEST_TODO.md#t29rw48--architectural-state-outside-retirement).


## FG-01/02 · Ref storage identity refusal

Core Roslyn, редактор Codex, исходники субагент delegates. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `CoreObjectIdentity.cs fcd0ca2c9570166c28d7b69cfef765b588125def`. STA source binding вызывает `RequireStaIdentity`, walker отклоняет ref local, ref reassignment и by-reference arguments как CWID032 с source span. SourceReviewed, Release CLI BuildConfirmed (2131 warnings, 0 errors), acceptance NotRun. CPU/Host — pinned STA source и независимые SEM. [Очередь](../../TEST_TODO.md#fg-0102--ref-storage-identity-refusal).


## T36/RW54 · VCD harness port bit order

Core CLI, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `GuardedRamBankVcd.cs c8a63deb1de4aa5cd215703c8af5f47bc13ec785`. Общий reader четырёх VCD проверяет целый logic/wire/reg и bit order объявленного диапазона всех наблюдаемых портов и RAM Q. Отказ `FG14-GUARDED-BANK-VCD`; схемы прежние. SourceReviewed, Release CLI BuildConfirmed (2091 warnings, 0 errors), acceptance NotRun. Kernel и Host/Linux — pinned планы, независимые векторы, captures и карта. [Очередь](../../TEST_TODO.md#t36rw54--vcd-harness-port-bit-order).

## C624 · Cold CMA result selectors

Core Orchestration, редактор Codex, исходники субагент delegates. HEAD и tree из предыдущей записи. `CpuWindowCheckpointReader.cs 9fb52b50c5960efcae6953db0705f63733cf3dac`. Store и `pipeline inspect-cpu-window` сверяют четыре CMA selectors по ordinal/block/value/effectOrder, включая null у cycles/opcode. SourceReviewed, Release CLI BuildConfirmed (1131 warnings, 0 errors), cold-open NotRun. CPU/sample — независимый SEM1/SEM2, target/Host — calendar и exact checkpoint/RTL pins. [Очередь](../../TEST_TODO.md#c624--cold-cma-result-selectors).


## C593/RW47/T28 · Изолированная ось RAM issue interval · Proposed

Core CLI, редактор Codex. HEAD f7937ebfcd82a902fb62d0ae038886025a83a244, tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4. В работе CpuWindowPhysicalAxes.cs и CLI help в Program.cs. Предшествующий локальный diff по C624/T29/T36 и FG сохраняется. Новый opt-in `pipeline compare-cpu-window --change target-ram-ii` использует два существующих cold checkpoint с независимыми manifest/pins, сравнение CandidateOnly v3. Лимиты serial II = read latency + 2…32, один memory resource, зависимые EffectOrder edges fetch→low→high→store. BIR, RAM latency и остальные target fields закреплены. Экспорт и внешние контракты прежние. Target owner предоставляет оба профиля, CPU/Host — запрос и независимые expectations.

### C593/RW47/T28 · RAM issue interval · Core CLI

Редактор Codex, точная ревизия из Proposed. `CpuWindowPhysicalAxes.cs c2e05100a5708b90184b7ca7102ebad24eb81356`, `Program.cs 9046277e08e7e345cfd1278cdd14058f771871a7`. Реализованы опция, нормализация трёх EffectOrder separations и II memory resource, отчёт до/после и typed refusal `FG-CPU-WINDOW-TARGET`. CLI Release BuildConfirmed, SourceReviewed, cold acceptance NotRun. [Очередь](../../TEST_TODO.md#c593--target-ram-ii).

## FG-08/09/14 · Distinct worker replay identity

Core Channels, редактор Codex, код субагент delegates. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `DualElasticTransferReplay.cs f82ed87b21c7d3e96c452ac8b5f46404e0b5f8eb`. Двухплановый reader требует разные invocation и четыре уникальных core/wrapper module names до replay; отдельный одноплановый SDK путь остаётся доступен. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel и Host/Linux — независимые vectors и exact captures. [Очередь](../../TEST_TODO.md#fg-080914--distinct-worker-replay-identity).


## FG-10/T06 · Canonical fixed-point profile in paired RTL

Core CLI, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `FixedPointParity.cs 7944dc0adabd54d0526545b8e0784bff80784fa0`. Штатная подготовка и холодное чтение пары проверяют exact JSON shape, supported profile/fraction, digest syntax, contiguous operation ordinals, canonical bytes до перепостроения HWIR/RTL. Отказ `FG10-FIXED-PAIR`, JSON producer и pins прежние. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Kernel и target — pinned C#/vectors/schedule, Host/Linux — receipts и два RTL captures. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-pair-canonical-profile).


## FG-16/M02 · Owned initialized table in extent proof

Core Roslyn, редактор Codex, исходники субагент delegates. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `OwnedConstantLookup.FreshBoundedArray.cs 8d7bc41452239d517f088582075fefab885fba04`. TryBoundedShapeRange для fresh и exact owned local допускает nonempty initializer через существующий constant-table shape validator. Штатный produce использует обычный typed BIR shape lowering, без изменения схем. SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Kernel owner — pinned C#/CLR oracle, target/Host — schedule/captures. [Очередь](../../TEST_TODO.md#fg-16m02--owned-initialized-table-shape-range).


## C624 · Cold CMA backing field

Core Orchestration, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `CpuWindowCheckpointReader.cs cf8e3aed7a0012f58991cff45824e79dabd3265b`. В mixed Store reader и `pipeline inspect-cpu-window` STA source region (field ID + source SHA) закреплён между STA кадрами; CMA backing сравнивается по field ID. Отказ CPU window checkpoint replay. Схемы прежние. SourceReviewed, Release CLI BuildConfirmed (3376 warnings, 0 errors), acceptance NotRun. CPU/sample и target/Host — pinned SEM, calendar, checkpoints. [Очередь](../../TEST_TODO.md#c624--cold-cma-backing-field).

## FG-07/03 · Bounded loop exact Compilation symbol

Core Roslyn, редактор Codex, код субагент delegates. HEAD/tree из предыдущей записи, `RoslynBehavioralLoopBuilder.cs 9fe0f78b73a31b44584dc290a15f436bdec4286c`. Стандартный frontend проверяет принадлежность дерева и exact declared symbol в заданной Compilation до чтения тела и unroll. Отказ BIRLOOP0001. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel owner — pinned C# и независимые CLR values. [Очередь](../../TEST_TODO.md#fg-0703--bounded-loop-compilation-symbol).


## FG-05/06 C552 · Narrow comparator operand routes

Core Scheduling, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `ConditionalUnitAllocation.cs 27c030da21e0a671c1dbe74c3bb7fb76eba41e2d`. Узкие typed pattern comparisons маршрутизируются под точный operand Select (sbyte/byte/short/ushort/char), с прежней сверкой профиля и net pool capacity. FixedPipelinePlan сверяет фактические operands/HWIR. SourceReviewed, Release CLI BuildConfirmed (3262 warnings, 0 errors), acceptance NotRun. Kernel и target — pinned C#/CLR и FU profiles, Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-0506c552--narrow-comparator-routes).

## FG-16 · Correlated index of a fresh bounded array

Core Roslyn, редактор Codex, исходники субагент delegates. HEAD/tree выше, `OwnedConstantLookup.FreshBoundedArray.cs cd194de95391bf8df8f7636837cede357502d633`. Exact by-value Int32 formal и одна mask 0…255 доказывают index < extent для mask+1 без подстановки текущих CFG операндов. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel — pinned CLR vectors, target/Host — schedule/captures. [Очередь](../../TEST_TODO.md#fg-16--correlated-fresh-mask-read).


## FG-05/06 C553 · Fixed binding certificate join

Core Orchestration, редактор Codex. HEAD `f7937ebfcd82a902fb62d0ae038886025a83a244`, tree `8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4`, `FixedPipelinePlan.cs 91084c0b12c6969d4e58ea10ddb5a37af33520f4`, `HardwareVariantCompiler.cs debf9af1dae43bf76d89c7243502ff78f3c630d7`. Fixed HWIR materialization сверяет report с admitted projection, cert, dependencies и actual FU reservation/ready; та же проверка после cache/checkpoint. Отказ InvalidDataException до RTL, wire прежний. SourceReviewed, Release CLI BuildConfirmed (3376 warnings, 0 errors), acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-0506c553--fixed-binding-certificate-join).

## FG-15/02 · Parenthesized user conversion

Core Roslyn, редактор Codex, исходники субагент delegates. HEAD/tree из предыдущей записи, `ImmediateStaticDelegate.cs 47dd72f582775041530f98aca6e72196c05a553f`. Exact argument guard проходит скобки и отклоняет пользовательское преобразование до получения owned body. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. [Очередь](../../TEST_TODO.md#fg-15--parenthesized-user-conversion).


## T36/RW54 · Покрытие guarded lane по каждому commit

Core CLI, редактор Codex. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`, `GuardedRamProbeCoverage.cs aa8cf378b5164f72264e7fc37175007d1e133b27`. Общий reader пары сверяет шаг и фазу каждого ожидаемого write с путём HWIR и ограничивает объявленную guarded lane одной записью на commit. Отказ `FG14-GUARDED-COVERAGE`. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-lane-per-commit).


## FG-10/T06 · UInt16 ceiling saturate · Proposed

Редактор Codex, владелец Core Numeric/Verification. HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e. В работе FixedPointMultiplyProfiles.cs, FixedPointMultiplyProfile.cs, FixedPointPipelineReplay.cs и CSharpHlsCompileService.FixedPoint.cs. Локальный T36 и правки документации сохраняются. Предлагаемый профиль unsigned16-ceiling-saturate расширяет значения существующего profile token, F=1…16. Штатный вход csharp-hls produce с pinned C# request и fixed schedule. Existing receipt/pair readers проверяют profile, vectors, HWIR, RTL и tool pins. Kernel owner поставляет независимые numeric vectors, target — schedule, Host/Linux — captures.

### FG-10/T06 · UInt16 ceiling saturate · Core

Редактор Codex, точный HEAD/tree из Proposed. Рабочие blobs `FixedPointMultiplyProfiles.cs dfdd437218f1e3d4fa5f69f8788b33e93075ff28`, `FixedPointMultiplyProfile.cs 387a425aa033aca26ecbe458c53eada7141d324e`, `FixedPointPipelineReplay.cs dbc6aed850288ff05a6f9bb6b0496b76efdf142f`, `CSharpHlsCompileService.FixedPoint.cs 7b4a53c3f9c3a879d65d22efd98f2dd779cab0d9`. SourceReviewed, Release CLI BuildConfirmed (6196 warnings, 0 errors), acceptance и внешний обмен NotRun. [Очередь](../../TEST_TODO.md#fg-10t06--unsigned16-ceiling-saturate).


## T29/RW48 C554 · Late low-byte response · Proposed

Редактор Codex, владелец Core CLI/Verification. HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e. В работе LiveCpuStepReplay.cs, LiveCpuStepMemoryObservation.cs, CpuStepCirctCommand.cs и usage в Program.cs. Локальные FG-10/T36 сохраняются. Opt-in late-low-response в preview-cpu-step и существующих native/CIRCT inspect/reopen. Один pinned STA-first запрос, SEM, serial calendar, exact 64 KiB и отдельно закреплённые RTL/capture/RAM inputs. На границе low transfer подавляется valid, байт предъявляется при повторном start, затем reset. Существующие схемы и лимиты. CPU/Host и target предоставляют независимые входы, Host/Linux — captures.

### T29/RW48 C554 · Late low-byte response · Core

Редактор Codex, точный HEAD/tree из Proposed. `LiveCpuStepReplay.cs af3f316342cf556ccb5f33e36a5e1573a4e8a1b1`, `LiveCpuStepMemoryObservation.cs c1aa8301e557fb448ffee0cabf2b7fadaa58df50`, `Program.cs d05f1f0fa4b16274a586812c5d1091a147613a35`. Штатная подготовка и общий RAM reader различают младший и старший ответы, проверяют exact due slot, byte, retry и reset. Отдельно справка FG-10 перечисляет unsigned16-ceiling-saturate, `CSharpHlsProduceCommand.cs 4d232b00cbe7696d43cffeaad0efd31e2c05b834`. SourceReviewed, Release CLI BuildConfirmed (1533 warnings, 0 errors), acceptance NotRun. [Очередь](../../TEST_TODO.md#t29rw48--late-low-byte-response).


### FG-08/09/14 · P07 · Dual EXT03 vector diagnostics

Редактор Codex Core, владельцы Core Channels/Verification. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`. Локальный diff этого этапа в `CSharpHlsCompileService.DualElasticExt03.cs` (blob `cf012f6f2baafafc5b7157d1ba312a91c5b23059`) локализует расхождение вектора с replay по фронту, фазе и порту. Сопутствующие локальные пакеты T29/RW48, T36/RW54 и FG-10/T06 сохранены. Штатные пути — `csharp-hls dual-root-inspect` и `csharp-hls produce --result-format elastic-dual-v1` с pinned EXT03 vectors. Контракт `cw.dual-elastic-vectors/v1` связывает векторы с trace SHA, 5…4096 фронтов. SourceReviewed и Release CLI BuildConfirmed, 960 предупреждений, 0 ошибок. Штатное исполнение, внешний capture и cold reopen NotRun. Kernel owner предоставляет два pinned roots и независимые expectations/phase vectors, target owner — retained schedules, Host/Linux — approved profile с pins Icarus и exact capture. [Очередь](../../TEST_TODO.md#fg-080914--dual-ext03-vector-diagnostics).


### T36/RW54 · FG-04/07/11/14 · Полный reset-образ банков

Редактор Codex Core, владельцы Core RAM/Verification. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`. Локальный diff `GuardedRamRtlInspectCommand.cs` (blob `4b57edf9b8b54397604e5128fc7d7a274334ef81`) и `GuardedRamProbeCoverage.cs` (blob `040d157a56700c1d8f05aca2ac0504e3145f02bd`) сверяет все HWIR RAM reset bytes shared/separate по физическому bank ordinal перед выдачей подготовленных запросов. Прежний локальный diff по exact write step и фазе включён. При расхождении `FG14-GUARDED-COVERAGE`. Путь от `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v3` до `prepare-guarded-ram-rtl` и `inspect-guarded-ram-circt-probe-parity`. Схемы и pins v1–v3 сохранены. SourceReviewed, Release CLI BuildConfirmed, 960 предупреждений, 0 ошибок. Исполнение, захваты и cold reopen NotRun. Владелец kernel передаёт независимые reset/commit expectations, Core RAM — два плана одного BIR, Host/Linux — четыре точных захвата. [Очередь](../../TEST_TODO.md#t36rw54--all-bank-reset-image).


### FG-16/M02 · A05 · Correlated rectangular zero read

Редактор Codex Core, владельцы Core Roslyn/Verification. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`. Локальный diff `OwnedConstantLookup.FreshBoundedArray.cs` (blob `311da33abab88e8e71a4561edeeb9cf9443888be`) допускает read свежего zero-initialized массива ранга 2…4. Для корреляции каждая ось должна быть точной парой Int32 mask+1 / mask от одного by-value formal либо постоянной парой длина/индекс. Верхняя граница произведения размерностей 256. Preflight и lowering используют общий proof; lowering обходит текущие CFG dimensions и indices и выдаёт typed default. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, дальше fixed HWIR с подходящим retained schedule. Не прошедшая оба способа доказательства форма сохраняет отказ preflight. SourceReviewed, Release CLI BuildConfirmed, 2131 предупреждение, 0 ошибок. Исполнение, cold reopen, acceptance NotRun. Kernel предоставляет C# и CLR oracle, target owner — расписание. [Очередь](../../TEST_TODO.md#fg-16m02--correlated-rectangular-zero-read).


### C593 · RW47/T28 · Связь selected Step с холодной парой

Редактор Codex Core, владельцы Core CLI/Verification. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`. Локальный diff `CpuWindowCompilationAxes.cs` (blob `9140c0874b5fac79bfa3f7ef160035b01d5f9e20`) и `CpuWindowInspectCommand.cs` (blob `feab39c0742cc44798c81dbfb3ad6db5aa4ca6dc`) связывает каждый request с уже открытым checkpoint в `pipeline compare-cpu-window --change source|reference|options`. В scope ordinary request без generator/framework authority проверяются сырые Step bytes, загруженная версия Roslyn, точное разрешение выбранного companion и symbol digest всех STA calendars dedicated/shared. Подмена даёт `RW47-COMPILATION-AXIS`. Входы и схема CandidateOnly v3 сохранены. SourceReviewed, Release CLI BuildConfirmed, 960 предупреждений, 0 ошибок. Исполнение, cold reopen и проверка ключей NotRun. CPU/Host передаёт независимые requests, companions, SEM и образ, владелец цели — один поддержанный профиль для compiler-осей. [Очередь](../../TEST_TODO.md#c593--compiler-axis-step-binding).


### C624 · T35/RW53 · Cold ProcessOp opcode-fetch origin

Редактор Codex Core, владельцы Core Orchestration/Roslyn/Verification. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`. Локальный diff `CpuWindowCheckpointReader.cs` (blob `d841dcbfc3c4a579a9faf0c5f01c5bf7a2986709`), `PinnedCpuWindowReplay.cs` (`037356a674989f17a2fa63a106e4a5d68cc1c92e`) и `CmaStepBir.cs` (`6330e64e862df5191fda90d5f8e62175f05957f1`). Путь `pipeline retain-cpu-window` → `pipeline inspect-cpu-window --include-retirement-state true` принимает выданный STA header v3 при связывании ProcessOp, сохраняет v1 для STA/NOP и сверяет exact path/span/raw SHA opcode fetch всех STA и CMA при mixed replay. Расхождение отклоняют Store checkpoint replay и typed CMA replay. Форматы checkpoint и inspection прежние. SourceReviewed, Release CLI BuildConfirmed, 3377 предупреждений, 0 ошибок. Исполнение, cold reopen, EXT03 и обмен NotRun. CPU/sample передаёт независимые SEM и approved source, Host/HB — same-attempt request/capture, владелец цели — календари. [Очередь](../../TEST_TODO.md#c624--cold-processop-fetch-origin).


### C624 · T35/RW53 · EXT03 invocation separation

Редактор Codex Core, владельцы Core CLI/Verification. HEAD `8725fc68acc7089a313d6858a6c0f5817999146e`, tree `0c05121ecc6309cc9ffd05026559400e4f29574e`. Локальный diff `CpuWindowRtlTraceReader.cs` (blob `cf842f3329d4d0ab8fcfc476a911c9782cd22d49`) и `CSharpHlsCompileService.CpuWindowRtl.cs` (blob `c34dd5df6a98869ab2ef015300dd4eac827b7bcb`). Штатные пути — `pipeline prepare-cpu-rtl`, Host `CaptureRetainedCpuWindowRtlAsync` и `pipeline inspect-cpu-rtl`. Reader требует четыре различные invocation SHA для каждой matched стороны; общий путь закрепляет коллекции matched observation и сверяет восемь invocation SHA, разные каталоги и transcript SHA пары. Отказы `HWV1044` и `FG-CPU-WINDOW-RTL-PAIR`. Capture/inspection схемы и CandidateOnly scope сохранены. SourceReviewed, Release CLI BuildConfirmed, 3950 предупреждений, 0 ошибок. Исполнение и обмен NotRun. CPU/sample предоставляет независимые SEM и retained input, target owner — календари, Host/Linux — exact captures, approved tool pins и custody. [Очередь](../../TEST_TODO.md#c624--distinct-ext03-tool-invocations).


### FG-10/T06 · A04 · Signed16 ceiling saturate

Редактор Codex Core. Владельцы Core Numeric/Verification. HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`. Локальные blobs: FixedPointMultiplyProfiles.cs `1dbc4fb44318d61b35a76a7e0ff0f17cc2f3c447`, FixedPointMultiplyProfile.cs `d3cd33e8baaa1f5e1adaefc64177af702087452e`, FixedPointPipelineReplay.cs `216a59c20967b8746abc002e1c5f12764063965c`, CSharpHlsProduceCommand.cs `9273e1efc32eb71c3b3c6f47b62c2efe3f09dc4a`. Включают прежний локальный UInt16 ceiling. Штатный вход `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-ceiling-saturate` с F=1…15, закреплёнными request/schedule, CandidateOnly. C#→BIR→HWIR проверяет bias, ASHR и обе границы до trunc. Int64 DivRem oracle считает retirement. Потребители MLIR/SV/pair используют общий каталог и replay. SourceReviewed, Release CLI `--no-restore` BuildConfirmed, повторная инкрементальная сборка дала 0 ошибок. Исполнение и cold reopen NotRun. Kernel и target предоставляют закреплённые исходник, векторы и schedule. Host/Linux предоставляет approved tool pins и захваты. [Очередь](../../TEST_TODO.md#fg-10t06--signed16-ceiling-saturate).



### FG-06/09/14 · A06 · Общий reader ожиданий EXT03

Редактор Codex Core. Владельцы Core Channels/Verification. HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`. Локальные blobs ElasticCoreCirctCapture.cs `eebe86ea78ff7172a1fa8a2d1dd69e9767dfa479` и ElasticCoreCirctScenario.cs `ad620f544144e0813f7ef618d9c9480df8b7df2a`. Путь `csharp-hls produce --result-format elastic-core-circt-mlir-v1 --elastic-core-prepare-pair true` → `CaptureElasticCoreCirctPairAsync` → cold produce использует строгий decoder expectations/v1 с пределами 8 MiB, 2 000 000 токенов и 5…4096 фронтов. Host сверяет trace/vector count до подготовки запросов. Опция compact сохраняет отдельные ожидания и используется повторно при cold import. SourceReviewed, Release CLI BuildConfirmed, 960 предупреждений, 0 ошибок. Исполнение и обмен NotRun. Kernel предоставляет закреплённые ожидания, Host/Linux — exact RTL и оба captures. [Очередь](../../TEST_TODO.md#fg-060914--elastic-pair-expectations-decoder).


### T29/RW48 · C554 · Ранний ответ младшего байта

Редактор Codex Core. Владельцы Core CLI/Verification. HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`. Локальные blobs LiveCpuStepReplay.cs `1a31ccc6f3e484a76f024b6a73b90d73b8303a1a`, LiveCpuStepMemoryObservation.cs `cb9b344454b9b8d57a9dbdd6a79b720cf00697d2`, CpuStepCirctCommand.cs `1a3abd0714d20d387b720d9b96be8f6d9745abcd`, Program.cs `96ea55aa0ce3a50a5b9018e9dc48c1d38f81005b`. `pipeline preview-cpu-step --step-bus-plan early-low-response` использует positive latency и сертифицированный слот low. Cold reader связывает ранний и штатный фронты с ordinal 1 и байтом принятого RAM read. Парное открытие требует внешних ожиданий. SourceReviewed, Release CLI BuildConfirmed, 1533 предупреждения и 0 ошибок. Исполнение, захваты и cold reopen NotRun. CPU/Host передаёт независимые SEM и request/capture, target owner — календарь, RAM/Host — события, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#t29rw48--early-low-byte-response).


### T36/RW54 · FG-04/07/11/14 · Выходы пробы на падающем слоте VCD

Редактор Codex Core. Владельцы Core CLI/Verification. HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`. Локальный blob GuardedRamBankVcd.cs `1212cb2676efc0845b4889a9ef67ee35c5e8438b`. Штатный путь `csharp-hls inspect-guarded-ram-circt-probe-parity --probe-vcd true` с планом v1–v3, закреплёнными map/VCD и четырьмя native/CIRCT captures. При падающем слоте наблюдаемые выходы пробы удерживаются на протяжении всего интервала, включая случаи изменения с восстановлением до отсчёта. Отказ `FG14-GUARDED-BANK-VCD` содержит сторону, порт и индекс стимула. SourceReviewed, Release CLI BuildConfirmed, 960 предупреждений, 0 ошибок. Исполнение и обмен NotRun. Kernel owner передаёт независимые векторы, Host/Linux — захваты и карту. Именованная проверка полного HWIR-образа описана в [vectors/v3](../../TEST_TODO.md#t36rw54--named-bank-history-v3). [Очередь](../../TEST_TODO.md#t36rw54--falling-slot-probe-output).


### T36/RW54 · FG-04/07/11/14 · Именованные банки, vectors/v3

WriterReady по исходникам Core после подключения reader. Редактор Codex Core. Владельцы Core RAM/CLI, kernel owner и Host/Linux. Core HEAD 5dd00ecc2403e3bb470846339869f151a1f558f8, tree 3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3. Локальный diff включает T36 VCD falling-slot, T29 early-low, A06 elastic и FG-10 ceiling. Заняты GuardedRamTrace.cs, GuardedRamProbeCoverage.cs и эта запись. Opt-in `circuitweave.ram-guarded-vectors/v3` до 256 KiB добавляет обязательные `bankTargets` из 1…4 уникальных имён по ordinal и `resetBanks` с точными байтами по именам. Порядок writes как v2. Producer добавляет `evidence.bankTargets` из закреплённой аллокации для v3 vectors. Cold reader сравнивает порядок с независимым vector pin, а reset и retirement images сверяет по именам и ordinals. Прежние планы и vectors v1/v2 используют существующий reader. Прямые вызовы `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v3` и `csharp-hls inspect-guarded-ram-circt-probe-parity`. Plan, vectors, allocation, timing и capture pins действуют в прежних границах. Kernel owner передаёт независимые имена и образы, Core RAM — два плана одного BIR, Host/Linux — захваты. SourceReviewed и Release CLI BuildConfirmed (960 предупреждений, 0 ошибок). GuardedRamTrace.cs blob 7053f4b7155eea470811a56f2dd5a7213d6e0b5d, GuardedRamProbeCoverage.cs blob aacd7be43ebb7b401024b83c73e533e21ec818ba. Фактический обмен и холодное исполнение NotRun. [Очередь](../../TEST_TODO.md#t36rw54--named-bank-history-v3).

### T36/RW54 · FG-04/07/11/14 · Начальный reset VCD

Редактор Codex Core. Core CLI/Verification владеет reader, Host/Linux поставляет четыре exact native/CIRCT VCD, capture receipts, карту и фактические tool pins. Kernel owner поставляет независимые reset bytes и векторы. HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`, VCD reader blob `e93b019b5a26f87c9f7e4db4f95c03c80d0d3e2c`. Локальный diff поверх falling-slot hold T36 и других параллельных изменений включает проверку полноты начального `$dumpvars` и переходов Q в первом reset-слоте. `csharp-hls inspect-guarded-ram-circt-probe-parity --probe-vcd true` использует map/v1 до 32 KiB, четыре VCD до 4 MiB каждый, существующие map/capture/VCD pins и отказ `FG14-GUARDED-BANK-VCD`. SourceReviewed, Release CLI BuildConfirmed (960 предупреждений, 0 ошибок). Исполнение и обмен NotRun. [Очередь](../../TEST_TODO.md#t36rw54--initial-reset-vcd).

### T29/RW48 · C554 · Стимул при hold и восстановлении после fault

Редактор Codex Core. Core CLI/Verification, HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`, RAM reader blob `af4fcf2ee2f956e834765ffccb7d3ea8d115d0ba`. Локальный diff дополняет параллельный early-low: общий native/CIRCT reader сверяет disabled offer с fault edge и входы recovery reset. Штатный вход `pipeline preview-cpu-step`, потребители `pipeline inspect-cpu-step-rtl` и `pipeline reopen-cpu-step-parity`. Действуют прежние схемы и pins CPU/expected/capture/RAM, отказ `T29-LIVE-STEP-MEMORY`. SourceReviewed, Release CLI BuildConfirmed (960 предупреждений, 0 ошибок). Исполнение и обмен NotRun. CPU/Host поставляет pinned request, capture, образ и SEM, владелец цели — календарь, RAM/Host — события и образ, Host/Linux — захваты и tool pins. [Очередь](../../TEST_TODO.md#t29rw48--disabled-fault-offer).

### FG-06/09/14 · A06 · Сверка pre-edge trace на Host

Редактор Codex Core. Владельцы Core Channels/Verification и Host/Linux. HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`. Локальные blobs `ElasticCoreCirctCapture.cs 1b401b270dd96276cd848419f19e1273090e2fd7` и `ElasticCoreCirctScenario.cs b50efae8acb32e037fdff7912e40ffdd59612737` дополняют общий decoder A06. Путь `csharp-hls produce --result-format elastic-core-circt-mlir-v1 --elastic-core-prepare-pair true` → `CaptureElasticCoreCirctPairAsync` → cold produce. Host для v1/v2 сверяет pinned transfer trace и vector inputs/outputs на pre-edge перед запуском. Producer и cold replay дополнительно сверяют post-edge Q по модели wrapper. Отказ `FG09-ELASTIC-CORE-PAIR`. Пределы и pins из expectations/v1 и pair plan v1/v2 сохранены, в том числе 5…4096 фронтов. SourceReviewed, Release CLI BuildConfirmed (960 предупреждений, 0 ошибок). Исполнение и обмен NotRun. Kernel owner передаёт независимые FIFO ожидания, Host/Linux — два exact captures, staged bytes и tool pins. [Очередь](../../TEST_TODO.md#fg-060914--elastic-pair-preedge-join).

### FG-10/T06 · A04 · Число типизированных операций в paired RTL

Редактор Codex Core. Владельцы Core Numeric/Verification, target owner и Host/Linux. Core HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`. Локальный diff дополняет signed ceiling/saturate и сохраняет параллельные T29, T36 и A06. Blobs `FixedPointMultiplyProfiles.cs ae219f62dc8bcee7294999dccd111381b0bc6ec6`, `FixedPointMultiplyProfile.cs e72d9d5e67d7ccef42c71266b7791b301c87d637`, `FixedPointParity.cs abded62ca4985c4a436a35b05a80a8340f91d61b`. Штатный producer и cold reader `fixed-point-circt-pair-v1` используют одно точное число typed BIR operations для выбранного профиля. `signed16-ceiling-saturate` допускает свои десять последовательных IDs. Подмена числа или порядка возвращает `FG10-FIXED-PAIR`. Format, canonical profile, pins, fraction bounds и путь `prepare-clocked-parity` → `reopen-clocked-parity` сохранены. SourceReviewed, Release CLI BuildConfirmed (6199 предупреждений, 0 ошибок). Исполнение и exchange NotRun. Kernel owner передаёт независимые векторы и C#, target owner — расписание, Host/Linux — проверенный SV receipt, exact captures и tool pins. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-pair-operation-count).

### C593/RW47/T28 · C624 · Native RTL при холодном открытии

Редактор Codex Core. Владельцы Core CLI/Verification, CPU/Host и target. Core HEAD `5dd00ecc2403e3bb470846339869f151a1f558f8`, tree `3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3`, локальный blob `CSharpHlsCompileService.CpuWindow.cs b8cfdaaab36dfd5a129313d63aca2b96fc7e38f0`. Diff дополняет параллельные T29/T36/A06/FG-10. Штатный retain → inspect/compare или EXT03 preparation проходит `OpenScheduledCpuWindowCheckpoint`: после BIR/HWIR replay сверяет native RTL с повторной эмиссией для dedicated/shared, восстанавливая ABI STA/NOP либо CMA. Принимаются исходные LF/CRLF при уже сверенном raw SHA, mixed endings и отличия текста дают `FG-CPU-WINDOW-CHECKPOINT`. Схемы и предел 8 MiB на RTL каждой стороны действуют в прежнем виде. SourceReviewed, Release CLI BuildConfirmed (6408 предупреждений, 0 ошибок). Исполнение и exchange NotRun. CPU/Host предоставляет pinned capture/image/SEM, target owner — календари, Host/Linux — захваты EXT03. [Очередь](../../TEST_TODO.md#c593--cold-native-rtl-lineage).

### FG-16/M01/M02 · A05 · Индекс с подмаской размера

Редактор Codex Core. Владельцы Core Roslyn/Verification, kernel и target. Core HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный blob `OwnedConstantLookup.FreshBoundedArray.cs 2f4a57fcebbef99473c999f933a489a6450d9823`. Локальный C593 diff сохранён. Штатный `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` принимает fresh zero SZ/rectangular access с `(n & extentMask) + 1` и `n & indexMask` при точном by-value Int32 formal и подмножестве indexMask. Общий объём до 256, proof не заменяет CFG operands, размеры вычисляются до индексов. За границей действует штатный unsupported C# refusal. Схемы и pins прежние. SourceReviewed, Release CLI BuildConfirmed (1172 предупреждения, 0 ошибок). Исполнение и exchange NotRun. Kernel owner поставляет pinned C# и независимые CLR vectors, target owner — eligible schedule для HWIR и retained replay, Host/Linux — captures отдельно. [Очередь](../../TEST_TODO.md#fg-16--correlated-submask-index).

### FG-15/02 · A05 · Checked narrowing результата immediate delegate

Редактор Codex Core. Владельцы Core Roslyn/Verification и kernel. Core HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный blob `RoslynScalarOperationFacts.cs 44b5841957e37179be97cb574dacb832f7e47654`. Локальные C593 и FG-16 diff сохранены. Штатный `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` для непосредственного exact static delegate передаёт диапазоны аргументов Invoke в exact target по ordinal. Проверка checked narrowing использует имеющийся bounded анализ тела и существующий отказ вне диапазона. Lowering сохраняет порядок вычислений и выдаёт typed conversion. Форматы и pins прежние. SourceReviewed, Release CLI BuildConfirmed (2132 предупреждения, 0 ошибок). Исполнение и exchange NotRun. Kernel owner предоставляет pinned C# и независимые CLR outcomes, target owner — расписание для HWIR и retained replay, Host/Linux — captures отдельно. [Очередь](../../TEST_TODO.md#fg-15--checked-immediate-delegate-result).

### C624 · T35/RW53 · Preflight двух staged EXT03 заявок

Редактор Codex Core. Владельцы Core CLI/Verification и Host/Linux. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальные blobs `CSharpHlsCompileService.CpuWindowRtl.cs 39992b8e47f7c1409179f353ba829fe3c24faa4c`, `IcarusVectorSimulationProvider.cs bb35f4f4f7cbb89126c6397b7266fa9bd361ea21`. Другие локальные пакеты C593 и A05 сохранены. Путь `pipeline prepare-cpu-rtl` → `CaptureRetainedCpuWindowRtlAsync` → `pipeline inspect-cpu-rtl`. Linux preflight проверяет обе staged заявки до вызова инструмента, включая paths, источник, RTL, plan/clock/tool pins и лимиты CPU plan 32 MiB / harness 16 MiB на сторону. При отказе `FG-CPU-WINDOW-RTL-PREPARE` указывает сторону и причину. Форматы capture и cold reader прежние. SourceReviewed, Release CLI BuildConfirmed (3950 предупреждений, 0 ошибок). Исполнение и обмен NotRun. CPU/Host предоставляет отдельный SEM-допуск mixed и pinned input, target owner — календари, Host/Linux — захваты и tool pins. [Очередь](../../TEST_TODO.md#c624--paired-ext03-preflight).

### T31/RW50 · FG-13/14 · Точные разности физических метрик

Редактор Codex Core. Владельцы Core CLI/Verification и Host/EDA. Core HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный blob `CSharpHlsCompileService.CpuWindowPhysical.cs 47601aaa45f4b4fca6422c43e41791c004ed47f8`. Параллельные C593, C624 и A05 diff сохранены. Штатный `pipeline inspect-cpu-physical` и SDK comparison вычисляют shared−dedicated площади, мощности, setup и hold slack. При точно представимых исходных метриках отказ `FG-CPU-WINDOW-PHYSICAL-PAIR` с именем метрики останавливает выдачу округлённой дельты. Схемы, pins и ReportOnly сохраняются. SourceReviewed, Release CLI BuildConfirmed (960 предупреждений, 0 ошибок). Исполнение и exchange NotRun. Host/Linux предоставляет оба mapped netlist и сырые отчёты с цепочками одной попытки, общие constraints/corner/Liberty/PDK/tool pins и независимое измерение. [Очередь](../../TEST_TODO.md#t31rw50--exact-physical-deltas).

### T34/RW52 · FG-00/S07 · Receipt admission до replay

Редактор Codex Core. Владельцы Core CLI/Orchestration, CPU/Host, Host/HB и Studio Integration на внешней границе. Core HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальные blobs `CpuWindowRuntimeInspect.cs dd5821cc03181e524f400f489d4833652535e13c`, `CpuWindowRuntimeEvidenceStore.cs 8bedc62b0153aeb3246f8aa3a08ccce5eb0f6343`. Локальные C593, C624, A05 и T31 сохранены. Штатный `pipeline inspect-cpu-runtime` сверяет receipt/context до cold-open, затем сверяет replayed checkpoint с исходным handle и повторно проверяет срок при retain/open и выводе. Прямой Bind без срока допускает построение ключа, но для retain и evidence reopen даёт `FG-CPU-WINDOW-RUNTIME-RECEIPT-CONTEXT`. Схемы v1–v4 и независимые pins прежние, scope CandidateOnly. SourceReviewed, Release CLI BuildConfirmed (2091 предупреждение, 0 ошибок). Исполнение и exchange NotRun. CPU/Host передаёт независимые SEM state/trace одной попытки, Host/Linux — захваты, Host/HB — receipt/context, custody и authority. [Очередь](../../TEST_TODO.md#t34rw52--runtime-receipt-admission).

### FG-05/06 · C553 · Интерфейс и регистры fixed pipeline

Редактор Codex Core. Владельцы Core Scheduling/Verification и target owner. Core HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальные blobs `FixedPipelinePlan.cs 387882192b1483836809b4b3897f36f55fc268a8`, `HardwareVariantCompiler.cs 0bd8c063041268ab2989e29ff966717709aefc98`. Параллельные C593, C624, A05, T31 и T34 сохранены. Путь `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir` и продолжение к RTL используют общий набор портов в эмиттере и проверке cached/reopened HWIR. Fixed binding проверяет точные типы и направления портов, clock/reset domain, список forwarding и число valid registers. Несовпадение даёт штатный invalid fixed-materialization refusal до RTL. Схемы и pins прежние. SourceReviewed, Release CLI BuildConfirmed (2205 предупреждений, 0 ошибок). Исполнение и exchange NotRun. Kernel owner поставляет pinned source/CLR vectors, target owner — расписание и FU profile, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#fg-0506c553--fixed-boundary-inventory).

### FG-04 · C550/M01 · Внутренняя маска адреса в HWIR и RTL

Редактор Codex Core. Владельцы Core HWIR/Backend и Verification. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`. Локальные blobs `HwBoundedRamAddress.cs 734450577f9decd6e38045ffc99e08cf1d2fa1b7`, `BoundedHwirSemanticValidator.cs d088ce8431cd86ae7e80eb166d2f6e9dbb48eca5`, `ClockedRegisterSystemVerilogEmitter.cs 00b984c8577859114bc8e32d45d9f8ec5e22123e`. Параллельные C553, C593, C624, A05, T31 и T34 сохранены. Штатный SDK `HardwareCompiler.Memory.ExtractBoundedRamAsync` и retained BIR materializer используют общий HWIR validator. Он допускает опциональный inner AND до signed ADD и внешнего AND отдельно для чтения и записи, с двумя полными цепочками до 14 узлов вместе с RAM и выходом. Обе маски меньше глубины, исходные биты offset проверяются в signed диапазоне. Typed отказ `HWI0306`. Штатный SV emitter восстанавливает выражение из того же decoder. Схемы HWIR/BIR и прежние pins действуют. SourceReviewed, Release CLI BuildConfirmed (5838 предупреждений, 0 ошибок). Исполнение и exchange NotRun. Kernel owner поставляет pinned C# и независимые CLR ожидания, Host/Linux — захваты и tool pins. [Очередь](../../TEST_TODO.md#fg-04c550--inner-mask-hwir-consumer).

### FG-04 · C550/M01 · CFG и hold retained RAM

Редактор Codex Core. Владелец Core RAM, проверка Core Verification. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный `PersistentStraightRamMaterializer.cs 256de3f99724ddffd182dde2c52657c314d85ae7`. Предыдущий C550 HWIR/SV diff и параллельные локальные изменения сохранены. `csharp-hls produce` со stage store и резюме BIR вызывает retained lowering, тот же материализатор вызывается прямым SDK для offset. До HWIR проверяются точный результат чтения и implicit prior-output hold, один блок с согласованной collision version либо store/bypass/join с условием физического write enable и phi v0/v1. Отказ `CW-RAM-BIR-001`. Формат и pins прежние. SourceReviewed, Release CLI BuildConfirmed (2132 предупреждения, 0 ошибок), execution/cold-open/RTL NotRun. Kernel owner поставляет pinned C#/image и CLR ожидания, Host/Linux — захват и tool pins. [Очередь](../../TEST_TODO.md#fg-04c550--retained-control-and-hold).

### FG-16/M01/M02 · A05 · Смещения свежего массива

Редактор Codex Core. Владелец Roslyn/Verification. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный `OwnedConstantLookup.FreshBoundedArray.cs 5574630f6b75d2e800badc86683f047e11af2a2c` включает прежнюю проверку подмаски. Штатный `csharp-hls produce` использует общий proof для preflight и typed BIR. На оси свежего массива разрешаются `(n & D) + d` и `(n & I) + i`, один exact by-value Int32 formal, `(I & D) == I`, `0 <= i < d`, `D + d <= 256`. Индекс без Add имеет i=0. В прямоугольном случае сохраняется лимит произведения 256 и проверяемый порядок вычисления всех размеров и координат. Lowering выдаёт typed zero. За областью доказательства действует штатный typed refusal. SourceReviewed, Release CLI BuildConfirmed (2132 предупреждения, 0 ошибок). Исполнение и cold replay NotRun. Kernel owner поставляет pinned C# и независимые CLR значения, target owner — расписание. [Очередь](../../TEST_TODO.md#fg-16--correlated-offset-submask-index).

### FG-05/06 · C553 · Точная valid-цепочка fixed pipeline

Редактор Codex Core. Владелец Core Scheduling/HWIR и Verification. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный `FixedPipelinePlan.cs 1fff83e8e569cbb08ea32046d0d14136399beb28` сохраняет прежний diff проверки интерфейса и инвентаря, потребитель `HardwareVariantCompiler.cs 0bd8c063041268ab2989e29ff966717709aefc98`. Штатная fixed materialization в `csharp-hls produce` сверяет конкретные valid-регистры и драйвер свежего/cached/reopened HWIR перед RTL. Свежая выдача и сверка используют один порядок и имена valid nodes с разрешением коллизий. Название и ID модуля связаны с clock intent, II закреплён как 1. Внутренний отказ InvalidDataException. Формат и pins прежние. SourceReviewed, Release CLI BuildConfirmed (2205 предупреждений, 0 ошибок), cold replay и execution NotRun. Kernel owner поставляет pinned C#/CLR oracle, target owner — schedule/FU profile, Host/Linux — capture. [Очередь](../../TEST_TODO.md#fg-0506c553--fixed-valid-chain).

<a id="cw-c552-operand-routes-v4"></a>

### CW-C552-OPERAND-ROUTES · FG-05/06 · fixed-bindings/v4 · Proposed

Редактор Codex Core. Writer Core Scheduling/Orchestration `FixedCompositionMapping.cs`, reader Studio Integration `CSharpHlsScalarMappingV3.cs`, штатный потребитель Studio ToolProviders live/reopen. Core HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, base writer blob `aa7297615e6886227fc492b8c629498b355c5aee`. Studio HEAD `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, tree `aa4bac7003e4d3c6e14aa0531b6f83c4ab65c5df`, base reader blob `fc747487be9d970501481dfe25cdb45bbd5b865d`, Integration и ToolProviders чисты при сверке. HB HEAD `4668d3c5d703f5174e45fc088645304fa18f500d`, tree `405f9cd125056ab4d6225f4f5928dcd1daf7caa2`, reader mapping внутри HardwareBridge не найден. Локальные Core C553, C550, A05 и CPU diff сохраняются.

Прямой вызов `csharp-hls produce --result-format scalar-mapping-v4 --architecture fixed --stop-after hwir`. Существующие fields, pins request/snapshot/BIR/schedule/certificate/HWIR/instance и предел 96 КиБ сохраняются. Root mappings описывают оригинальные C# операции и provenance. Дополнительный typed Select, созданный C552, учитывается как производная операция через существующие `conditionalUnits[].operands[].inputMux`, `bindings.operations` и `bindings.dependencies`. Операция должна однозначно соответствовать одному слоту одной conditional unit, иметь собственное точное назначение сертификата, подпись Select и value-dependence к результату этой unit. Она не имеет строки исходной операции. Все остальные назначения требуют прежнего покрытия. v3 сохраняет прежний допуск. Writer подключается после ReaderReady. Для Integrated необходимы pinned C# и расписание с реальным C552 routing от kernel/target, точные Core bytes и фактический live/cold обмен с согласованным Studio reader. [Очередь](../../TEST_TODO.md#fg-0506c552--v4-operand-route-coverage).

## Ссылки на исторические передачи

Старые ссылки ведут к исходным записям снимка.

<a id="c31--fg-0203--core-frontend"></a>[c31--fg-0203--core-frontend](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#c31--fg-0203--core-frontend)
<a id="c509--fg-03-c06--ramloopboundv2--proposed"></a>[c509--fg-03-c06--ramloopboundv2--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#c509--fg-03-c06--ramloopboundv2--proposed)
<a id="c510--fg-03-c06--ramloopboundv21--proposed"></a>[c510--fg-03-c06--ramloopboundv21--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#c510--fg-03-c06--ramloopboundv21--proposed)
<a id="c593--rw-47t28--fg-010615--сравнение-осей-cpu-checkpoint-v1--readerready"></a>[c593--rw-47t28--fg-010615--сравнение-осей-cpu-checkpoint-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#c593--rw-47t28--fg-010615--сравнение-осей-cpu-checkpoint-v1--readerready)
<a id="core-qa-build-evidence--cs0136c215--buildconfirmed-debug"></a>[core-qa-build-evidence--cs0136c215--buildconfirmed-debug](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#core-qa-build-evidence--cs0136c215--buildconfirmed-debug)
<a id="cw-c549-ram-addr--fg-04--proposed"></a>[cw-c549-ram-addr--fg-04--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c549-ram-addr--fg-04--proposed)
<a id="cw-c553-fu-route--fg-0506--proposed"></a>[cw-c553-fu-route--fg-0506--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c553-fu-route--fg-0506--proposed)
<a id="cw-c554-sta-lanes--fg-0506--proposed"></a>[cw-c554-sta-lanes--fg-0506--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c554-sta-lanes--fg-0506--proposed)
<a id="cw-c555-fg"></a>[cw-c555-fg](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c555-fg)
<a id="cw-c561-cmp--fg-0506-a06--proposed"></a>[cw-c561-cmp--fg-0506-a06--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c561-cmp--fg-0506-a06--proposed)
<a id="cw-c563-alloc--fg-0506-a18--proposed"></a>[cw-c563-alloc--fg-0506-a18--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c563-alloc--fg-0506-a18--proposed)
<a id="cw-c564-catalog-batch--fg-0506-a18--proposed"></a>[cw-c564-catalog-batch--fg-0506-a18--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cw-c564-catalog-batch--fg-0506-a18--proposed)
<a id="cwfg-c1--fg-010304-и-ф00--turn-2"></a>[cwfg-c1--fg-010304-и-ф00--turn-2](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-c1--fg-010304-и-ф00--turn-2)
<a id="cwfg-functional-c158--fg-020304050610"></a>[cwfg-functional-c158--fg-020304050610](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c158--fg-020304050610)
<a id="cwfg-functional-c159--fg-02040610"></a>[cwfg-functional-c159--fg-02040610](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c159--fg-02040610)
<a id="cwfg-functional-c160--fg-03040711"></a>[cwfg-functional-c160--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c160--fg-03040711)
<a id="cwfg-functional-c161--fg-03040711"></a>[cwfg-functional-c161--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c161--fg-03040711)
<a id="cwfg-functional-c162--fg-03040711"></a>[cwfg-functional-c162--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c162--fg-03040711)
<a id="cwfg-functional-c163--fg-03040711"></a>[cwfg-functional-c163--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c163--fg-03040711)
<a id="cwfg-functional-c164--fg-03040711"></a>[cwfg-functional-c164--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c164--fg-03040711)
<a id="cwfg-functional-c165--fg-03040711"></a>[cwfg-functional-c165--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c165--fg-03040711)
<a id="cwfg-functional-c166--fg-03040711"></a>[cwfg-functional-c166--fg-03040711](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c166--fg-03040711)
<a id="cwfg-functional-c167--fg-04--m04"></a>[cwfg-functional-c167--fg-04--m04](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c167--fg-04--m04)
<a id="cwfg-functional-c168--fg-04--m04"></a>[cwfg-functional-c168--fg-04--m04](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c168--fg-04--m04)
<a id="cwfg-functional-c169--fg-04--m08"></a>[cwfg-functional-c169--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c169--fg-04--m08)
<a id="cwfg-functional-c170--fg-04--m08"></a>[cwfg-functional-c170--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c170--fg-04--m08)
<a id="cwfg-functional-c171--fg-04--m08"></a>[cwfg-functional-c171--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c171--fg-04--m08)
<a id="cwfg-functional-c172--fg-04--m08"></a>[cwfg-functional-c172--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c172--fg-04--m08)
<a id="cwfg-functional-c173--fg-04--m08"></a>[cwfg-functional-c173--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c173--fg-04--m08)
<a id="cwfg-functional-c174--fg-04--m08"></a>[cwfg-functional-c174--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c174--fg-04--m08)
<a id="cwfg-functional-c175--fg-04--m08"></a>[cwfg-functional-c175--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c175--fg-04--m08)
<a id="cwfg-functional-c176--fg-04--m08"></a>[cwfg-functional-c176--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c176--fg-04--m08)
<a id="cwfg-functional-c177--fg-04--m08"></a>[cwfg-functional-c177--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c177--fg-04--m08)
<a id="cwfg-functional-c178--fg-04--m08"></a>[cwfg-functional-c178--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c178--fg-04--m08)
<a id="cwfg-functional-c179--fg-04--m08"></a>[cwfg-functional-c179--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c179--fg-04--m08)
<a id="cwfg-functional-c180--fg-04--m08"></a>[cwfg-functional-c180--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c180--fg-04--m08)
<a id="cwfg-functional-c181--fg-04--m08"></a>[cwfg-functional-c181--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c181--fg-04--m08)
<a id="cwfg-functional-c182--fg-030711--m13a17"></a>[cwfg-functional-c182--fg-030711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c182--fg-030711--m13a17)
<a id="cwfg-functional-c183--fg-03--c07"></a>[cwfg-functional-c183--fg-03--c07](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c183--fg-03--c07)
<a id="cwfg-functional-c184--fg-03040711--m13a17"></a>[cwfg-functional-c184--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c184--fg-03040711--m13a17)
<a id="cwfg-functional-c185--fg-04--m08"></a>[cwfg-functional-c185--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c185--fg-04--m08)
<a id="cwfg-functional-c186--fg-0307--c06"></a>[cwfg-functional-c186--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c186--fg-0307--c06)
<a id="cwfg-functional-c192--fg-0307--c06"></a>[cwfg-functional-c192--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c192--fg-0307--c06)
<a id="cwfg-functional-c193--fg-03040711--m13a17"></a>[cwfg-functional-c193--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c193--fg-03040711--m13a17)
<a id="cwfg-functional-c194--fg-0307--c06"></a>[cwfg-functional-c194--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c194--fg-0307--c06)
<a id="cwfg-functional-c195--fg-03040711--m13a17"></a>[cwfg-functional-c195--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c195--fg-03040711--m13a17)
<a id="cwfg-functional-c196--fg-0307--c06"></a>[cwfg-functional-c196--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c196--fg-0307--c06)
<a id="cwfg-functional-c197--fg-03040711--m13a17"></a>[cwfg-functional-c197--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c197--fg-03040711--m13a17)
<a id="cwfg-functional-c198--fg-0307--c06"></a>[cwfg-functional-c198--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c198--fg-0307--c06)
<a id="cwfg-functional-c199--fg-04--m08"></a>[cwfg-functional-c199--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c199--fg-04--m08)
<a id="cwfg-functional-c200--fg-04--m08"></a>[cwfg-functional-c200--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c200--fg-04--m08)
<a id="cwfg-functional-c201--fg-0307--c06"></a>[cwfg-functional-c201--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c201--fg-0307--c06)
<a id="cwfg-functional-c202--fg-04--m08"></a>[cwfg-functional-c202--fg-04--m08](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c202--fg-04--m08)
<a id="cwfg-functional-c203--fg-03-04-07-11--m13a17"></a>[cwfg-functional-c203--fg-03-04-07-11--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c203--fg-03040711--m13a17)
<a id="cwfg-functional-c204--fg-0307--c06"></a>[cwfg-functional-c204--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c204--fg-0307--c06)
<a id="cwfg-functional-c205--fg-03-04-07-11--m13a17"></a>[cwfg-functional-c205--fg-03-04-07-11--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c205--fg-03040711--m13a17)
<a id="cwfg-functional-c206--fg-03-07--c06"></a>[cwfg-functional-c206--fg-03-07--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c206--fg-0307--c06)
<a id="cwfg-functional-c207--fg-03-04-07-11--m13a17"></a>[cwfg-functional-c207--fg-03-04-07-11--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c207--fg-03040711--m13a17)
<a id="cwfg-functional-c208--fg-03-07--c06"></a>[cwfg-functional-c208--fg-03-07--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c208--fg-0307--c06)
<a id="cwfg-functional-c209--fg-03-07--c06"></a>[cwfg-functional-c209--fg-03-07--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c209--fg-0307--c06)
<a id="cwfg-functional-c210--fg-03-07--c06"></a>[cwfg-functional-c210--fg-03-07--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c210--fg-0307--c06)
<a id="cwfg-functional-c211--fg-03-07--c06"></a>[cwfg-functional-c211--fg-03-07--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c211--fg-0307--c06)
<a id="cwfg-functional-c212--fg-03-04-07-11--m13a17"></a>[cwfg-functional-c212--fg-03-04-07-11--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c212--fg-03040711--m13a17)
<a id="cwfg-functional-c213--fg-03040711--m13a17"></a>[cwfg-functional-c213--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c213--fg-03040711--m13a17)
<a id="cwfg-functional-c214--fg-03-07--c06"></a>[cwfg-functional-c214--fg-03-07--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c214--fg-0307--c06)
<a id="cwfg-functional-c215--fg-03040711--m13a17"></a>[cwfg-functional-c215--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c215--fg-03040711--m13a17)
<a id="cwfg-functional-c216--fg-03040711--m13a17"></a>[cwfg-functional-c216--fg-03040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c216--fg-03040711--m13a17)
<a id="cwfg-functional-c217--fg-0307--c06"></a>[cwfg-functional-c217--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c217--fg-0307--c06)
<a id="cwfg-functional-c218--fg-040711--m13a17"></a>[cwfg-functional-c218--fg-040711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c218--fg-040711--m13a17)
<a id="cwfg-functional-c219--fg-040611--m11m13"></a>[cwfg-functional-c219--fg-040611--m11m13](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c219--fg-040611--m11m13)
<a id="cwfg-functional-c220--fg-04060711--m11m13a17"></a>[cwfg-functional-c220--fg-04060711--m11m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c220--fg-04060711--m11m13a17)
<a id="cwfg-functional-c221--fg-04060711--m11m13a17"></a>[cwfg-functional-c221--fg-04060711--m11m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c221--fg-04060711--m11m13a17)
<a id="cwfg-functional-c222--fg-04060711--m11m13a17"></a>[cwfg-functional-c222--fg-04060711--m11m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c222--fg-04060711--m11m13a17)
<a id="cwfg-functional-c223--fg-0307--c06"></a>[cwfg-functional-c223--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c223--fg-0307--c06)
<a id="cwfg-functional-c224--fg-04060711--m11m13a17"></a>[cwfg-functional-c224--fg-04060711--m11m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c224--fg-04060711--m11m13a17)
<a id="cwfg-functional-c225--fg-0307--c06"></a>[cwfg-functional-c225--fg-0307--c06](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c225--fg-0307--c06)
<a id="cwfg-functional-c226--fg-04060711--m13a17"></a>[cwfg-functional-c226--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c226--fg-04060711--m13a17)
<a id="cwfg-functional-c227--fg-04060711--m11"></a>[cwfg-functional-c227--fg-04060711--m11](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c227--fg-04060711--m11)
<a id="cwfg-functional-c228--fg-04060711--m13a17"></a>[cwfg-functional-c228--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c228--fg-04060711--m13a17)
<a id="cwfg-functional-c229--fg-04060711--m11"></a>[cwfg-functional-c229--fg-04060711--m11](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c229--fg-04060711--m11)
<a id="cwfg-functional-c230--fg-04060711--m13a17"></a>[cwfg-functional-c230--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c230--fg-04060711--m13a17)
<a id="cwfg-functional-c231--fg-04060711--m13a17"></a>[cwfg-functional-c231--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c231--fg-04060711--m13a17)
<a id="cwfg-functional-c232--fg-04060711--m13a17"></a>[cwfg-functional-c232--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c232--fg-04060711--m13a17)
<a id="cwfg-functional-c233--fg-04060711--m13a17"></a>[cwfg-functional-c233--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c233--fg-04060711--m13a17)
<a id="cwfg-functional-c234--fg-04060711--m11m13a17"></a>[cwfg-functional-c234--fg-04060711--m11m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c234--fg-04060711--m11m13a17)
<a id="cwfg-functional-c235--fg-04060711--m13a17"></a>[cwfg-functional-c235--fg-04060711--m13a17](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#cwfg-functional-c235--fg-04060711--m13a17)
<a id="fg-060914--elastic-core-circt-sv-v1--proposed"></a>[fg-060914--elastic-core-circt-sv-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-060914--elastic-core-circt-sv-v1--proposed)
<a id="fg-0614--clocked-circt-sv-v2--writerready"></a>[fg-0614--clocked-circt-sv-v2--writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-0614--clocked-circt-sv-v2--writerready)
<a id="fg-0614--clocked-paired-execution-v1--readerready--writerready"></a>[fg-0614--clocked-paired-execution-v1--readerready--writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-0614--clocked-paired-execution-v1--readerready--writerready)
<a id="fg-0809--dual-elastic-coverage-v1--readerready"></a>[fg-0809--dual-elastic-coverage-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-0809--dual-elastic-coverage-v1--readerready)
<a id="fg-0809--dual-elastic-replay-v1--readerready"></a>[fg-0809--dual-elastic-replay-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-0809--dual-elastic-replay-v1--readerready)
<a id="fg-0809--dual-elastic-workers-v1--writerready-core-local"></a>[fg-0809--dual-elastic-workers-v1--writerready-core-local](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-0809--dual-elastic-workers-v1--writerready-core-local)
<a id="fg-080914--dual-elastic-ext03-post-edge-consistency--proposed"></a>[fg-080914--dual-elastic-ext03-post-edge-consistency--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-080914--dual-elastic-ext03-post-edge-consistency--proposed)
<a id="fg-080914--dual-elastic-ext03-post-edge-ready--proposed"></a>[fg-080914--dual-elastic-ext03-post-edge-ready--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-080914--dual-elastic-ext03-post-edge-ready--proposed)
<a id="fg-080914--dual-elastic-ext03-v1--host-writer-writerready"></a>[fg-080914--dual-elastic-ext03-v1--host-writer-writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-080914--dual-elastic-ext03-v1--host-writer-writerready)
<a id="fg-080914--dual-elastic-ext03-v1--readerready"></a>[fg-080914--dual-elastic-ext03-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-080914--dual-elastic-ext03-v1--readerready)
<a id="fg-080914--dual-root-ext03-v1--writerready"></a>[fg-080914--dual-root-ext03-v1--writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-080914--dual-root-ext03-v1--writerready)
<a id="fg-10t06--fixed-point-hwir-replay-v1--readerready"></a>[fg-10t06--fixed-point-hwir-replay-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-10t06--fixed-point-hwir-replay-v1--readerready)
<a id="fg-10t06--fixed-point-multiply-floor-wrap-v1--writerready-core-local"></a>[fg-10t06--fixed-point-multiply-floor-wrap-v1--writerready-core-local](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-10t06--fixed-point-multiply-floor-wrap-v1--writerready-core-local)
<a id="fg-10t06--signed16-nearest-ties-positive-wrap--writerready"></a>[fg-10t06--signed16-nearest-ties-positive-wrap--writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-10t06--signed16-nearest-ties-positive-wrap--writerready)
<a id="fg-10t06--signed16-toward-zero-wrap--proposed"></a>[fg-10t06--signed16-toward-zero-wrap--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-10t06--signed16-toward-zero-wrap--proposed)
<a id="fg-12t29--live-step-late-high-response--readerready--writerready-core-local"></a>[fg-12t29--live-step-late-high-response--readerready--writerready-core-local](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-12t29--live-step-late-high-response--readerready--writerready-core-local)
<a id="fg-12t29--live-step-post-store-response--readerready--writerready-core-local"></a>[fg-12t29--live-step-post-store-response--readerready--writerready-core-local](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-12t29--live-step-post-store-response--readerready--writerready-core-local)
<a id="fg-14--clocked-paired-receipt-v1--writerready"></a>[fg-14--clocked-paired-receipt-v1--writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-14--clocked-paired-receipt-v1--writerready)
<a id="fg-15--immediate-static-delegate-v1--sourcereviewed"></a>[fg-15--immediate-static-delegate-v1--sourcereviewed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-15--immediate-static-delegate-v1--sourcereviewed)
<a id="fg-15--immediate-static-local-delegate--proposed"></a>[fg-15--immediate-static-local-delegate--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-15--immediate-static-local-delegate--proposed)
<a id="fg-16--fresh-bounded-zero-array-v1--sourcereviewed"></a>[fg-16--fresh-bounded-zero-array-v1--sourcereviewed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-16--fresh-bounded-zero-array-v1--sourcereviewed)
<a id="fg-16--int64-shape-bounded-array--sourcereviewed"></a>[fg-16--int64-shape-bounded-array--sourcereviewed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-16--int64-shape-bounded-array--sourcereviewed)
<a id="fg-16--owned-local-bounded-zero-array-v1--sourcereviewed"></a>[fg-16--owned-local-bounded-zero-array-v1--sourcereviewed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-16--owned-local-bounded-zero-array-v1--sourcereviewed)
<a id="fg-16t19--запросы-формы-bounded-zero-array--proposed"></a>[fg-16t19--запросы-формы-bounded-zero-array--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#fg-16t19--запросы-формы-bounded-zero-array--proposed)
<a id="t29rw48--fg-03050614--live-step-bus-plan-v1--readerready"></a>[t29rw48--fg-03050614--live-step-bus-plan-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-03050614--live-step-bus-plan-v1--readerready)
<a id="t29rw48--fg-03050614--live-step-ext03-capture-v1--writerready"></a>[t29rw48--fg-03050614--live-step-ext03-capture-v1--writerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-03050614--live-step-ext03-capture-v1--writerready)
<a id="t29rw48--fg-03061214--live-step-busy-start--proposed"></a>[t29rw48--fg-03061214--live-step-busy-start--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-03061214--live-step-busy-start--proposed)
<a id="t29rw48--fg-03061214--live-step-paired-replay-v1--proposed"></a>[t29rw48--fg-03061214--live-step-paired-replay-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-03061214--live-step-paired-replay-v1--proposed)
<a id="t29rw48--fg-03061214--ram-retirement-v1--readerready"></a>[t29rw48--fg-03061214--ram-retirement-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-03061214--ram-retirement-v1--readerready)
<a id="t29rw48--fg-030614--live-step-circt-v1--proposed"></a>[t29rw48--fg-030614--live-step-circt-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-030614--live-step-circt-v1--proposed)
<a id="t29rw48--fg-031214--circt-ram-observation-v1--proposed"></a>[t29rw48--fg-031214--circt-ram-observation-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-031214--circt-ram-observation-v1--proposed)
<a id="t29rw48--fg-031214--ram-response-probes-v1--readerready"></a>[t29rw48--fg-031214--ram-response-probes-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t29rw48--fg-031214--ram-response-probes-v1--readerready)
<a id="t31rw50--fg-1314--cpu-mapped-input-capture-v1--readerready"></a>[t31rw50--fg-1314--cpu-mapped-input-capture-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t31rw50--fg-1314--cpu-mapped-input-capture-v1--readerready)
<a id="t34rw52--fg-00s07--cpu-runtime-receipt-v1--writerready-core-local"></a>[t34rw52--fg-00s07--cpu-runtime-receipt-v1--writerready-core-local](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t34rw52--fg-00s07--cpu-runtime-receipt-v1--writerready-core-local)
<a id="t36rw54--fg-04071114--guarded-pair-trace-v1--proposed"></a>[t36rw54--fg-04071114--guarded-pair-trace-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-04071114--guarded-pair-trace-v1--proposed)
<a id="t36rw54--fg-061114--guarded-ram-circt-sv-v1--proposed"></a>[t36rw54--fg-061114--guarded-ram-circt-sv-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-061114--guarded-ram-circt-sv-v1--proposed)
<a id="t36rw54--fg-061114--guarded-ram-circt-write-probe-mlir-v1--proposed"></a>[t36rw54--fg-061114--guarded-ram-circt-write-probe-mlir-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-061114--guarded-ram-circt-write-probe-mlir-v1--proposed)
<a id="t36rw54--fg-061114--guarded-ram-circt-write-probe-parity-v1--proposed"></a>[t36rw54--fg-061114--guarded-ram-circt-write-probe-parity-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-061114--guarded-ram-circt-write-probe-parity-v1--proposed)
<a id="t36rw54--fg-061114--guarded-ram-circt-write-probe-sv-v1--proposed"></a>[t36rw54--fg-061114--guarded-ram-circt-write-probe-sv-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-061114--guarded-ram-circt-write-probe-sv-v1--proposed)
<a id="t36rw54--fg-061114--guarded-ram-nativecirct-observation-v1--proposed"></a>[t36rw54--fg-061114--guarded-ram-nativecirct-observation-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-061114--guarded-ram-nativecirct-observation-v1--proposed)
<a id="t36rw54--fg-071114--guarded-ram-pair-replay-v1--readerready"></a>[t36rw54--fg-071114--guarded-ram-pair-replay-v1--readerready](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-071114--guarded-ram-pair-replay-v1--readerready)
<a id="t36rw54--fg-071114--guarded-ram-rtl-plan-v1--proposed"></a>[t36rw54--fg-071114--guarded-ram-rtl-plan-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-071114--guarded-ram-rtl-plan-v1--proposed)
<a id="t36rw54--fg-071114--guarded-ram-rtl-write-probe-v1--proposed"></a>[t36rw54--fg-071114--guarded-ram-rtl-write-probe-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-071114--guarded-ram-rtl-write-probe-v1--proposed)
<a id="t36rw54--fg-111314--guarded-ram-rtl-host-capture-v1--proposed"></a>[t36rw54--fg-111314--guarded-ram-rtl-host-capture-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-111314--guarded-ram-rtl-host-capture-v1--proposed)
<a id="t36rw54--fg-111314--guarded-ram-rtl-receipt-reader-v1--proposed"></a>[t36rw54--fg-111314--guarded-ram-rtl-receipt-reader-v1--proposed](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md#t36rw54--fg-111314--guarded-ram-rtl-receipt-reader-v1--proposed)
