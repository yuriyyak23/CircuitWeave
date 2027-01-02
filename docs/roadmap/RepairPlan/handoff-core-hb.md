# Передача Core / HB

Активный указатель. Записи по ID и версии сверять с [Studio](handoff-studio.md), [CURRENT](CURRENT.md), [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md), [PQ](../QualificationTrustPlan/README.md) и [очередью проверок](../../TEST_TODO.md). Полная история с командами, ревизиями и pins — [снимок Core/HB](archive/handoff-core-hb-snapshot-20270102-2954f203b796.md). Ищи ID и версию в снимке; относительные ссылки снимка рассчитаны от исходного каталога RepairPlan.

## CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · C2

Core Export — WriterReady в исходниках после reader HB и Studio Contracts. Core TryExportNopReaderReadyV1 получает результат ReadNopStepV1; сериализация публичного DTO сама по себе не подтверждает происхождение. HB NopReaderReadyExportReaderV1.TryRead и StudioNopReaderReadyExportBoundaryV1.TryRead проверяют canonical bytes, custody и независимые pins. JSON UTF-8 camelCase, глубина 16, до 96 МиБ, до 3 source pins по 1–16 МиБ, ordinal paths, SHA-256, оба capability false. Частичные pins отклоняются. Исторический Proposed и PascalCase не являются wire-контрактом.

Host поставляет независимые AttemptId, OwnerId, CustodyId, lease, canonical SHA и path→SHA с точными байтами. Deployment поставляет approved DLL/runtime и независимые pins. Фактический same-attempt обмен NotRun; Integrated, runtime и PQ не подтверждены. SHA исходников и команды сохранены в снимке по ID.

## FG и Whole CPU · открытые входы

| ID | Владелец и ближайший результат |
|---|---|
| T29/RW48 · C554 | Core CLI, CPU/Host и target: preview/inspect/reopen STA/NOP, сверка RAM response latch, календаря и pins. Независимые SEM, 64 КиБ image, accepted events и Host/Linux captures нужны для исполнения. [Очередь](../../TEST_TODO.md#t29rw48--response-latch-destination) |
| T36/RW54 | Core CLI, kernel и Host/Linux: guarded RAM bank Q и VCD header, четыре capture pins и утверждённая карта регистра. [Очередь](../../TEST_TODO.md#t36rw54--vcd-header-directives) |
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
