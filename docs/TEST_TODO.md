# TEST TODO · active verification queue

Last cleanup: 2026-12-29. Historical queue and superseded entries are archived under `docs/archive/`.

## Rules

- Test chat may edit and run focused tests. Do not modify production code for a test.
- `CircuitWeave.Studio.WinUI` is excluded completely.
- Restore is prohibited. Use existing assets and `--no-restore`.
- Record exact revision, input hashes, command, result, and evidence boundary here.

## Current verified baseline

- Repository HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`
- SDK `11.0.101`
- CWINT06 graph uses existing assets, no WinUI edge, RID unset
- Latest CWINT06 DLL `DFA7F2EDA24A06F2122127D446BFA6170758C3CC473A24F25FDD846A9D83A265`
- Latest HWIR smoke DLL `C9E69E6FCB4A235E8AD0DCC32D79388601991CA81BBEB6C2D2519DBC7D967555`

## Completed current checks

| ID | Status | Evidence boundary |
|---|---|---|
| FG01 multi-root alias and refusal | Pass | Formal identity and typed refusal only |
| CWID025 receiver/memory | Pass | Isolated local checks |
| FG02 ProcessOp canonical SHA | Pass | Local 1,254,114-byte checkpoint, SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511`, no independent approval |
| FG03 StepSourceBinding edge/mutation | Pass | Actual8080 source binding and fail-closed mutation |
| FG03 wrap/self-overwrite | Pass | Local sample and pre-cancel, no mid-operation cancellation seam |
| FG03 oracle bridge refusal | Pass | Local typed bridge, no independent expected-value provenance |
| FG03 snapshot capability | Pass | Local bridge and refusal behavior, no snapshot provider |
| FG04 null pins | Pass | Typed `FG04-ADMISSION-PIN` refusal |
| FG04 prepared identity stage | Pass | Four local effects, canonical SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511` |
| FG04 source syntax and SourceEffectId collision | Pass | Per-path syntax evidence, consumer admission not exercised |
| FG05 scheduler diagnostic | Pass | Unknown `step.next-pc` refused, no candidate |
| FG05/06 SEM1/SEM2 | Pass | Local candidate behavior only |
| FG06 HWIR codec/refusal smoke | Pass | Syntax, digest/refusal, image and structural smoke |
| NOP reader guards | Pass | Typed input/source/body refusals, no Success |
| NOP ProcessOp call edge | Pass | Current bounded NOP fixture, positive and negative binding vectors |

## Open blockers and next inputs

1. Validator owner must provide the accepted v0.2 banked-RAM transition, read-enable, collision, initialization and NoChange contract, plus digest/serializer-consumer semantics.
2. Scheduler owner or caller must provide approved `step.next-pc` resource ID and capacity rows.
3. NOP reader owner must provide an accepted semantic admission path beyond current typed refusals.
4. Host must provide independently held same-AttemptId CPU/image expected pins and custody evidence.
5. Runtime BIR, RTL, independent oracle approval and qualification remain NotRun.
6. `ImmediateReadSourceEvidence` multi-declaration `BackingMismatch` remains NotRun because no identity-preserving Roslyn field-symbol seam is available.

Do not mark an open item complete from synthetic or source-only evidence.

## FG05 scheduler guard mutation matrix · `fg05-schedule-guard-mutations-current` · Pass

At repository HEAD `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, with production `PinnedStepSchedule.cs` SHA `9EB7EC0BC8F7773C61296FD475BF6605E68EA9F48E0B967408306002E7601E08`, the focused CWINT06 project built Release with `--no-restore` and zero warnings/errors. Runner command `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-schedule-guard-mutations` exited 0. Test-only hashes were `Program.cs` `4CB61CBBEA674B33A4544AAA4EBBC1189D2F23481D7404F71D85E5B84201B6CD`, `Fg05_06SemCurrentChecks.cs` `58743CFCA20DEA9A09DCEBE2A8BF34618BDDA70F8404118CDB034D1DFF012C34`, DLL `AAF8F798B2251FE18CE729F8C4228952C0ED9BE5120E7C89C32D63BB415D2CC2`. A valid admitted stage and six fail-closed mutations passed for first, second and third read address, opcode, accumulator write and effect order. This exercises the internal scheduler guard only. It does not provide Pair, approved resource rows, runtime BIR, Host custody, RTL or Integrated evidence.

## Synthetic Studio Integration ReaderReady boundary pool

Focused project restore succeeded, but the production Contracts build failed before the runner at `NopReaderReadyExportBoundaryV1.cs:36` with CS1503 because `JsonDocument.Parse(bytes.Span)` does not match the available API. No production or WinUI edits were made. Valid, context, source/canonical pin, malformed JSON and capability checks remain Synthetic/NotRun. Runtime and Integrated are not claimed.
## Latest baseline rerun

At source-linked Core revision `a1f17d62c2f26227b9a79a20341f02dbf953eef2`, CWINT06 Release --no-restore build passed with 0 warnings and 0 errors. --fg05-06-sem-current exited 0. DLL SHA DFA7F2EDA24A06F2122127D446BFA6170758C3CC473A24F25FDD846A9D83A265. Local SEM1/SEM2 candidate behavior passed. Independent approval, runtime BIR, Host custody and qualification remain NotRun.

## FG06 HWIR smoke latest rerun

At source-linked Core revision `a1f17d62c2f26227b9a79a20341f02dbf953eef2`, HWIR Smoke Release `--no-restore` build passed with 38 warnings and 0 errors. Runner exited 0. `BankedRamDesignCodecV2.cs` SHA `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`; DLL SHA `E6AB2D9FB36C6781538D08A6BCC8D415174B74A03475EBEDE2D26AD6BEC5447F`. Image reader, v0.2 digest/refusal, codec syntax and structural smoke passed. Semantic admission, synthesis, equivalence and qualification remain NotRun.

## NOP production caller source review

At source-linked Core revision `a1f17d62c2f26227b9a79a20341f02dbf953eef2`, source search found `TryReadAndAdmitNopFetchOnly` and `NopStepReaderRequestV1` only in `PinnedStep.cs` and focused test fixtures. No Core, Frontend or CLI production caller supplies NOP source pins, canonical bytes and one AttemptId. Caller integration, runtime, retirement and scheduling remain NotRun.

#### FG-03/04 ReaderReady caller audit · `fg03-readerready-caller-audit-current` · NotRun

No production caller was found for `TryCreateNopReaderReadyFacadeV1` with approved OwnerId, CustodyId and the same AttemptId. Future verification requires that Core/CLI input set and must preserve the fetch-only capability boundary. Runtime, retirement and Host custody remain NotRun.

### fg06-banked-preflight-hardening-20261229-02 · NotRun

Source SHA 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56 at Core HEAD ef42f6d81635301e411a8a00da7bec7e38c02070. Review only. Build, tests and runtime remain NotRun. Acceptance still requires strict semantic profile and accepted-design digest binding.

FG-03 ReaderReady facade review g03-reader-ready-facade-review-current — NotRun. SourceReviewed at Core HEAD ef42f6d81635301e411a8a00da7bec7e38c02070, PinnedStep SHA 018A6819ED2C94711548FE5E1DF2AA9F2E82F434B24F466DAACB83D616BDE0AC. Next input is a real Core reader consumer caller and execution AttemptId.

#### FG-03/04 ReaderReady facade re-audit · `fg03-readerready-facade-reaudit-current` · NotRun

Only `PinnedStep.cs` creates `NopReaderReadyFacadeV1`. No Core, Frontend or CLI caller supplies approved OwnerId, CustodyId, one Compilation and the same AttemptId. Future verification requires that caller and preserves typed refusals and the fetch-only capability flags. Runtime, retirement and Host custody remain NotRun.

## Current HEAD targeted refresh

Repository HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`. `PinnedStep.cs` SHA `D588CC7A5232B8675F4EC717B286ACE4DA310B0B2050DAA002690948C7395BD7`; `HardwareIrStructuralPreflight.cs` SHA `855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56`. CWINT06 Release no-restore build passed with 1119 warnings/0 errors. HWIR Smoke Release no-restore build passed with 38 warnings/0 errors and runner exited 0, DLL `F081B9A8F96721741B9D577B4BFCE84D7EDF68F05A7DA1A4CC21987BBFA66B57`. Current `--fg-nop-reader-input-guards` runner exited 0 on DLL `E7F37933F06254DA38E4FB8FD01D3475F231EB35124F153BAF2E6EB83BC3E49`. NOP vectors and HWIR refusal/structural smoke passed. Semantic admission, runtime, Host custody, RTL and qualification remain NotRun.


FG-03 ReaderReady export codec review · Core HEAD f42f6d81635301e411a8a00da7bec7e38c02070 · SourceReviewed / BuildConfirmed / Runtime NotRun. NopReaderReadyExportV1 and NopReaderReadyExportCodecV1 use schema cw.nop-reader-ready/v1, carry AttemptId, OwnerId, CustodyId, source pins with bytes/SHA, canonical bytes/SHA, refusal metadata and false STA/HWIR flags. Compilation is excluded. Codec validates schema, custody, AttemptId, digests and canonical reserialization. PinnedStep SHA 7DD95FAE4F04898095F1D91B9D4F237D08B8BC03C9D8D424EAAED8E184738BB4. Release no-restore build passed with 0 errors and 3163 warnings. Next pool is an HB adapter consuming export bytes with owner-held source snapshot and the same AttemptId.

## Synthetic CW-S2 rerun confirmation
Focused test-only build NopReaderReadyExportReaderV1.Smoke.csproj -c Release --no-restore passed with 0 warnings/errors. Runner exited 0 with positive normalized ReaderReady validation, CUSTODY mismatch, missing/extra SOURCE pin and CAPABILITY refusal checks. Program SHA 9BB9F44BC992D7538D97E7E4FD5CF5C100524693004F135C2B7FB6DC23781B11; DLL SHA 53449023488B5789ABBB5C654AB014E54BFE5B3D1300E8B1A92A686F6BD9CE57. Synthetic/NotRun only, no runtime/Integrated/WinUI claim.
Synthetic Studio Integration ReaderReady boundary rerun: Core-workspace test project restore/build --no-restore passed with 0 errors. Runner passed valid CandidateOnly/CapabilityAvailable=false, context mismatch, source pin mismatch, canonical pin mismatch, malformed JSON and capability refusal. Program SHA ABBF8A5AECBCA9F1E0D2032C952CEFA35C85617EAC256577C1BE92893CB4F9EA; DLL DEAEFC6268881A426458240F8023634436334A9D09CD5922950EED08BD8575FF. Synthetic normalized payload recomputed canonical SHA because raw HB fixture digest convention does not match Studio boundary. No runtime/Integrated/WinUI claim.
Synthetic Studio boundary canonical audit rerun passed. Build --no-restore and runner exit 0. Valid HB-derived canonical digest, modified canonical bytes, modified source pin, uppercase digest handling, malformed JSON, context mismatch and capability refusal were exercised through ReadNopReaderReadyCandidate. Program CBFEF2759BB7E84F47B9CFF3EB0044A150336D78A03A0513FBBEE5205C05C8DD; DLL C90443B1B8B47B9A56F1D163850C5561056198B0286FF669F360294A419E53C7. CandidateOnly=true and CapabilityAvailable=false preserved. Synthetic/NotRun only.
PinnedStepSchedule focused pool: no standalone mutation runner exists. Existing `--fg05-06-sem-current` was run on current source. Build --no-restore passed with 2259 warnings/0 errors, runner exited 0, local SEM1/SEM2 checks passed. `PinnedStepSchedule.cs` SHA `9EB7EC0BC8F7773C61296FD475BF6605E68EA9F48E0B967408306002E7601E08`; DLL `D9D081FBDD9614B8BE5E500FB89EABC456472101CD4D793A4BF06A175F86F8FC`. Existing runner covers valid STA retirement/effect order, but requested wrong address/opcode/accumulator/effect-order mutation matrix remains NotRun. No runtime/Integrated claim.


## CW Functional GAP acceptance

### CWFG-C1 · FG-01/03/04 и Ф00 · Synthetic/NotRun

Редактор Codex Turn 2. Запрос владельцу проверок. Ревизии и входные SHA-256 см. [Core/HB, CWFG-C1](roadmap/RepairPlan/handoff-core-hb.md#cwfg-c1--fg-010304-и-ф00--turn-2). Этот цикл не создавал и не запускал тесты.

- Core Identity. Различить одноимённые поля базового и производного типов, повтор одного поля и двух разных владельцев. Сохранить отказ для неподдержанного Pair.
- Core Semantic. Для AdmitSemanticBir передать самосогласованные байты и SHA чужого Step при исходной Compilation. Ожидать FG04-ADMISSION-STEP-SOURCE. Сравнить подготовленный и явный входы STA, проверить чтения opcode/10h/20h, запись 5Ah в 2010h, PC 0103h, 13 T-states. Проверить перенос PC через FFFFh, запись поверх операнда, лишнее изменение памяти и отказ FG04-ADMISSION-RETIREMENT до публикации stage.
- HB. Повторно использовать буферы после Validate, проверить сохранность снимка. Отклонить неверный SHA снимка, повторный или нестроковый attemptId. Для TryRead проверить отсутствие внешних pins, повторы SHA, пропуск или null capability, неполную пару refusal.
- Studio. Отклонить пустые canonicalBytes, sourcePins и bytes отдельного pin даже с совпадающим SHA. Сохранить CandidateOnly без capability.
- После согласования CWFG-C1-F00-WIRE проверить одни и те же bytes Core в обоих reader, имена полей и кодирование bytes. Реальный Host-вход и runtime проверять отдельно.

### CWFG-C1-F00-WIRE · C2 · Synthetic/NotRun

Редактор Codex. Запрос владельцам Core, HB и Studio. Ревизии и SHA см. в [журнале Core/HB](roadmap/RepairPlan/handoff-core-hb.md). При наличии разрешения проверить следующие границы.

1. C2-01/02. Actual8080 с NOP по PC, общая Compilation и одноимённая чужая Compilation. Проверить инкремент поля PC, декремент, другой получатель, чужую подпись/операцию, opcode 32h и отмену. Вызвать TryExportNopReaderReadyV1 через проверенный reader.
2. C2-03/04/05. Одни байты Core без повторной сериализации передать NopReaderReadyExportReaderV1.TryRead и CircuitWeaveReadOnlyBridge.ReadNopReaderReadyCandidate. Ожидания задать независимо. Сверить путь, bytes, SHA, поля отказа и обе выключенные возможности. Проверить один Cpu.cs для двух ролей, разные пути с одинаковым содержимым, конфликт по пути, смену path, подмену bytes, частичные ожидания и отсутствующий источник.
3. Проверить перестановку полей и лишние пробелы (NONCANONICAL и F00-NONCANONICAL), старый PascalCase, refusalDetail, неверное кодирование, пропущенные/дублированные/лишние поля, null и true для flags, непарный отказ, границы 3 файлов, 16 МиБ на payload, 96 МиБ на JSON и глубину 16. Неполный CW-S2 остаётся CAPTURE-INCOMPLETE.
4. C2-06 вести отдельно. Только реальная попытка со стороны Host и проверенная передача тех же bytes в retain могут подтвердить custody. Результаты синтетических проверок не повышают статус этой строки.

## CW Functional GAP · C3 · Synthetic/NotRun

Редактор Codex · Core 30a0e658 · HB 3e2572de · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c3). Только заявки на проверки.

- [ ] Core FG-02/03. Сопоставить тип и нулевые биты `default`, `default(bool)`, `default(ulong)`. Проверить отдельные prefix/postfix ++/-- на границах, чтение следующей версии и phi после if/else. Отказ для ref, checked, lifted, перегрузки, `return x++`.
- [ ] Core CFG. Один вход для `x is >= 0 and < 16`, `not`, `or`, bool, signed/unsigned границ. Проверить глубину 16/17, отказ при привязке, несовпадении типа или эффекте в селекторе вне разрешённого профиля. Сравнить behavioral, direct и независимую проверку источника.
- [ ] Core T12. Сопоставить локальные и packed поля для <<= и >>= на signed/unsigned 8/16/32/64 при int count −1, 0, 31, 32, 63, 64. Проверить расширение, маску после promotion, знак, усечение и соседние поля.
- [ ] HB RW-24. Варьировать invocation, attempt, lease, claim, срок, отзыв и ревизию во время запросов и разбора. Подменить owner/custody, путь, source/capture/local pins, BIR, экспорт, отказ и флаги. Проверить неполный JSON, лимиты, изменение исходных массивов после проверки и точные байты в retain. При отказе retain не вызывается. Старый вход с двумя SHA отказывает, обычный Local сохраняет поведение.
- [ ] Host/Deployment отдельно предоставляет реальный источник ожиданий и same-attempt bundle. Синтетические проверки не подтверждают custody или публикацию.

## CW Functional GAP · C4 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c4).

- [ ] C4-01. Независимая реконструкция полностью захваченного hwp-scalar-v1 с блочным и expression-bodied корнем. При отказе обычного preflight требуется Admitted с boundary. Проверить возврат к direct, helper вне профиля, несовпадение PE/PDB, пути или semantic ID и отсутствие подмены происхождения.
- [ ] C4-02/05. Сравнить отдельные операции +=, -=, *=, &=, |=, ^= на byte/sbyte/short/ushort с допустимыми в C# операндами, включая overflow в unchecked, ветви с phi и чтение поля справа. Сопоставить локальные SSA, локальные внутри AnalyzePackedState и поля. Проверить отсутствие ложной записи поля, отказ для ref, checked, вложенного присваивания и перегруженного оператора.
- [ ] C4-03. Сопоставить `>>>=` и `>>=` на отрицательных значениях, включая sbyte −1 при count 31, int.MinValue и long.MinValue при count 1. Проверить 0/31/32/63/64/−1, тип после усечения и сохранность соседних битов.
- [ ] C4-04. Проверить шаблоны под отрицанием, в ?: и в обеих позициях &&/||. Сопоставить выбор ветви, число чтений, отказ при binding pattern и неприемлемых эффектах. Direct сохраняет исходные ограничения.

## CW Functional GAP · C5 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c5).

- [ ] C5-01/02. Проверить expression body и блок с одним return, вложенный вызов с default или шаблоном, разные именованные аргументы и две подстановки с разными значениями. Сверить диагностику для обоих порядков обхода при соседнем helper, вынуждающем direct. Проверить отказ без boundary, при изменении захваченного helper, несовпадении Compilation, рекурсии и превышении лимитов.
- [ ] C5-03. Сопоставить таблицы истинности &&/|| в статическом helper, отрицание, диапазон и точные типы в Select. Убедиться, что условный вызов, чтение состояния, деление и запись справа не получают безусловного вычисления через этот путь.

## CW Functional GAP · C6 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c6).

- [ ] FG-02. Сопоставить результат двух вызовов одного helper с разными аргументами, одинаковыми именами локальных переменных у вызывающего метода и вложенного helper. Проверить чтение предыдущего объявления, отдельный initializer с default, шаблон в return и обязательную проверку неиспользуемого initializer.
- [ ] Проверить границы 1/16/17 объявлений, ref, const, несколько declarators, отсутствующую инициализацию и повторное присваивание. Различать отказ подстановки и отдельно допустимый direct. Сверить Capture при необходимости расширенного preflight и поздней смене маршрута.

## CW Functional GAP · C7 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c7). Уточняет ожидание C6 для повторного присваивания.

- [ ] Сверить два вызова с разными параметрами, x = x + 1, x += x, ++/--, узкие обновления и >>>=. Проверить старую копию в другой локальной переменной, чтение после обновления и отсутствие утечки символов.
- [ ] Проверить 16/17 смешанных операторов, отказы подстановки для ref, checked арифметики, поля, параметра, вложенной записи и перегрузки. Отдельно проверить возможный direct.
- [ ] В packed и bounded RAM проверить зависимость, вызванную только из RHS, отсутствующий pin этой зависимости, чистоту блока и лимит обхода. Проверить сохранение порядка эффектов вызывающего метода.

## CW Functional GAP · C8 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c8). Уточняет ожидание C6 для нескольких переменных.

- [ ] Сопоставить последовательные объявления и группу `int a = x, b = a + 1, c = b + a;` при двух вызовах с разными аргументами. Проверить чтение старой копии после изменения a, вызов из второго initializer и отсутствие пропуска неиспользуемого initializer.
- [ ] Проверить 16/17 переменных, 15 переменных с одним и двумя обновлениями, отсутствие инициализации в середине, ref, самоссылку и чтение вперёд. Отличить ошибку компиляции C# от отказа подстановки.
- [ ] Сопоставить точные составные арифметические и побитовые обновления в линейном builder, helper и CFG. Проверить checked, ref, перегрузку и отказ для отсутствующей SSA-версии.

## Core selective pools · current worktree · 2026-12-30 · NotRun

### Current targeted run · HEAD `142de2ed45e181c841cddc1c5acf6b4b24d1bbef` · mixed results

CWINT06 Release build with `--no-restore` completed at this HEAD with 0 errors and 4276 warnings. Existing DLL then ran the following commands:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-06-sem-current
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-scheduler-diagnostic
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg-nop-reader-input-guards
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-step-source-edge
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg02-processop-canonical-sha
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-prepared-identity-stage
```

Results: `--fg05-06-sem-current` exited 0 (local SEM1/SEM2 candidate behavior); `--fg05-scheduler-diagnostic` failed because its fixture passes an approved `step.next-pc` row with resource ID `pc` but omits a corresponding approved `pc` resource row, so production returns “requires exactly one approved resource row” before the intended unknown-resource check. This is a stale/malformed test fixture relative to the current contract; do not treat it as a production regression or pass. `--fg-nop-reader-input-guards` failed because the actual sample refusal is `FG03-NOP-BIR-PIN`, while the test expects `FG03-NOP-BODY`; inspect the full request/BIR pins before classifying this as a source defect. `--fg03-step-source-edge`, `--fg02-processop-canonical-sha`, and `--fg04-prepared-identity-stage` exited 0. The latter confirmed a local checkpoint of 1,254,114 bytes with SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511`, and a local identity-bound stage with four effects. These are runner-level local vectors only; no external approval, Host custody, production caller, runtime, RTL or qualification is established. Current hashes for relevant sources remain the values in the pool entries below; scheduler `PinnedStepSchedule.cs` is `F7DF7D9212133960024ADE409277D1F33E7C2F922E4DD4404BA603B1D2C65615`, `PinnedStep.cs` is `FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65`, and `NopReaderReadyExportCodecV1.cs` is `0F0B0764E91CEFE8B20C64536A0031C59B9341CEAC1437495F2CC85F687FBBE2`. No tests or production files were changed.

Further targeted runs at the same HEAD: `--fg04-admission-null-pins`, `--fg04-source-id-collision`, and `--fg03-snapshot-capability` each exited 0. Scope is typed null-pin refusal, local cross-path SourceEffectId collision detection (consumer admission not exercised), and snapshot-unavailable/local bridge behavior respectively. The NOP failure fixture was traced in `FgNopReaderGuardChecks.CreateActualRequest`: it pins the literal placeholder `synthetic-canonical-bir-placeholder` as canonical BIR, while `PinnedStep.cs` compares those bytes with the actual serialized fetch-only semantic result and returns `FG03-NOP-BIR-PIN` before the expected body refusal. This runner does not currently establish the body vector. Updating its fixture is test-project work and remains with the test owner; no fixture or production code was changed here.

Additional current runs: `--fg04-source-syntax-pins` exited 0 with per-path syntax evidence only; `--fg03-wrap-self-overwrite` exited 0 with local sample and pre-cancel behavior only (no mid-operation cancellation seam or independent CPU oracle). No broader semantic or runtime claim follows.

Additional current runs: `--fg03-oracle-bridge-refusal` exited 0 for local supplied-expectation match and missing-pin/attempt/artifact/retirement/cancellation checks; oracle expectations are locally supplied and not independently approved. `--fg04-source-id-collision` exited 0 and reproduced the cross-path collision refusal; consumer admission remains unexercised. External same-AttemptId Host context/custody and independent oracle receipt are still absent.

### FG-01 Pair refusal · HEAD `8e4c6737f7656dc189ab65daa2a1b28aaf03d41c` · Pass within boundary

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg01-public-multiroot-refusal` exited 0. Production `CoreObjectIdentity.cs` SHA-256 `207D63BF0A34281073214F59A81685910CF841EFB00072F03675772EA13E9D42`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Output reports public multi-root Pair refusal, candidate-only. Boundary: refusal only; no BIR, HWIR or retirement evidence.

### FG-02/03 NOP ProcessOp call-edge pins · HEAD `8e4c6737f7656dc189ab65daa2a1b28aaf03d41c` · Pass within boundary

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg-nop-call-edge-source-pins` exited 0. `ProcessOpSourceBinding.cs` SHA-256 `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundary: source binding/call-edge candidate vectors only; no reader admission, BIR, runtime or retirement.

### FG-03/04 source checks · HEAD `8e4c6737f7656dc189ab65daa2a1b28aaf03d41c` · Pass within boundary

`--fg04-source-syntax-pins` and `--fg03-step-source-edge` each exited 0 with `--no-build --no-restore`. `ImmediateReadProjection.cs` SHA-256 `2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781`; `StepSourceBinding.cs` SHA-256 `F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2`. The first establishes per-path syntax pin vectors only; the second establishes Actual8080 Step source edge and mutation refusal only. No semantic admission, coherent runtime snapshot, Host custody or retirement is established.

### Existing packed helper alias check · HEAD `8e4c6737f7656dc189ab65daa2a1b28aaf03d41c` · Pass within boundary

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --packed-helper-alias` exited 0. `PackedHelperAliasChecks.cs` SHA-256 `C939E1F4BB597C1B5F94D8B92DB2559CB598CF214321344C0A93F492D8FA4CA5`; `PackedStateSsaBuilder.cs` SHA-256 `6537429C70495969944BADB8AEBB8B96F03C03FD87F5B70B7661DE2892D9AB87`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundary: existing packed helper alias/effect checks only. This does not cover the enumerated C3–C6 full vectors, helper substitution isolation, declaration limits or route/refusal matrix.

### Existing SEM1 conditional helper check · HEAD `8fa4030203ef03c515332b12c3cf5b0514732f6f` · Pass within boundary

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --sem1-conditional-helpers` exited 0. `Sem1ConditionalHelperChecks.cs` SHA-256 `F73C2EC1B426F091899F3D1FDA4F987C2A559A82988A85072181BD6C223D065F`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Output covers SEM1 conditional receiver and RAM alias/disjoint for/while and count boundaries. This is a separate existing SEM1 vector set; it does not cover all C3 pattern/SSA/shift vectors or C5 helper substitution cases.

### Existing RAM evidence malformed-input check · HEAD `8fa4030203ef03c515332b12c3cf5b0514732f6f` · Pass within boundary

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --ram-evidence-malformed` exited 0. `RamEvidenceMalformedChecks.cs` SHA-256 `4EED45CA15EE9C7D1323D3FE77291899C3415EB5B7F051879B10B484227F3454`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundary: v2 malformed binding, pin mismatch and cancellation refusal vectors only; this does not establish the accepted banked-RAM transition/NoChange contract, semantic design acceptance, synthesis or equivalence.

### Existing RAM projection/wiring/memory analysis · HEAD `8fa4030203ef03c515332b12c3cf5b0514732f6f` · mixed results

`--ram-straight-projection` and `--ram-wiring` each exited 0 with `--no-build --no-restore`. `RamVariantPipelineChecks.cs` SHA-256 `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3`; `RoslynMemoryAccessAnalysisChecks.cs` SHA-256 `DBC273C5A65B267089F8E669F452E88009D442CA885B9475CA9E41F4785A3E25`; DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. `--memory-access-analysis` failed in `CheckSourceDerivedMemoryExecution` at the masked RAM read/write same-address assertion: accepted result/read value or post-write memory snapshot/version did not match the test's expected collision policy. Exact command:

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --memory-access-analysis
```

Boundary: local source-derived memory behavior vectors. This failure needs owner review of the test expectation and current behavior; no production fix or test modification was made. It does not by itself establish the separate validator-owned banked-RAM v0.2 transition contract, synthesis or equivalence.

### Existing replay and invalid-checkpoint JSON runners · HEAD `8fa4030203ef03c515332b12c3cf5b0514732f6f` · mixed results

`--ram-bir-replay` exited 0 with `--no-build --no-restore`, reporting SEM2 RAM BIR snapshot replay and R1 retained ownership vectors. `RamVariantPipelineChecks.cs` SHA-256 `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundary: local replay/retained ownership and mutation refusal; no external Host custody or independent pins.

`--checkpoint-invalid-json` failed before JSON assertions with `System.Reflection.TargetParameterCountException` at `CheckpointInvalidJsonChecks.cs:19`, on reflection invocation of internal `MemoryBoundaryCheckpointCodec.Decode`. The runner expects the reflected signature to take `(byte[], CancellationToken)`, but the current method arity differs. Test source SHA-256 `6446557ECBEC5AF0168BC75410BA0E3430B90BC7A788C06251EC18A2AD774E6E`. This is a runner/API-shape mismatch; no invalid-JSON evidence was obtained. Test-owner follow-up is required; no test or production change was made.

At HEAD `98bc7b821f426518e7f370adf5e2620e8f856666`, `--ram-wiring` and `--ram-straight-projection` were re-run with `--no-build --no-restore`; both exited 0. `RamWiringChecks.cs` SHA-256 `B70B148827F7532E8F73E682985A18C9B08140B4D5C929D2302DC7B43C5B46D2`; `RamVariantPipelineChecks.cs` SHA-256 `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3`; DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Wiring vectors cover malformed manifest/pins, issued implementations, full-BIR writeback/replay and bounded search refusals. Straight projection covers its A2 extraction/latch projection and budget vectors. These remain local candidate/projection checks, not accepted v0.2 semantic contract, synthesis or equivalence.

### SEM2 historical boundary replay · HEAD `98bc7b821f426518e7f370adf5e2620e8f856666` · Pass within boundary

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --sem2-historical` exited 0. `HistoricalRamBirChecks.cs` SHA-256 `19398CE41486AD1BDEBDD6A85D2B9A825DD7D2ABF9C3A1E9C09257705206B37E`; runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Output reports typed v2 boundary replay for `2304b5c` and typed v3 boundary replay for `df4edbc`. Evidence is historical boundary replay only; it does not establish current semantic admission, external pins/custody, runtime, or qualification.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--ram-evidence-malformed` re-ran and exited 0 with `--no-build --no-restore`. Test source `RamEvidenceMalformedChecks.cs` SHA-256 `4EED45CA15EE9C7D1323D3FE77291899C3415EB5B7F051879B10B484227F3454`, production `BankedRamDesignCodecV2.cs` SHA-256 `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`, and runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundary stays malformed binding, pin mismatch and cancellation refusals only.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--ram-bir-replay` also re-ran and exited 0. `RamVariantPipelineChecks.cs` SHA-256 `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3`, runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundary remains local SEM2 snapshot replay and R1 retained ownership/mutation recovery; external Host custody and independent pins are not proven.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--ram-wiring` re-ran and exited 0. `RamWiringChecks.cs` SHA-256 `B70B148827F7532E8F73E682985A18C9B08140B4D5C929D2302DC7B43C5B46D2`, production `BankedRamDesignCodecV2.cs` SHA-256 `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`, runner DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Scope is the existing RAM wiring check; accepted semantic transition/NoChange contract, synthesis and equivalence remain unverified.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--ram-wiring` and `--ram-straight-projection` were re-run together and both exited 0. Source hashes remain `RamWiringChecks.cs` `B70B148827F7532E8F73E682985A18C9B08140B4D5C929D2302DC7B43C5B46D2` and `RamVariantPipelineChecks.cs` `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3`; DLL `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Scope is unchanged: RAM wiring and A2 straight-line projection/budget vectors only. No accepted semantic transition/NoChange contract, synthesis or equivalence claim.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--ram-evidence-malformed` and `--fg05-06-sem-current` also exited 0. Test hashes: `RamEvidenceMalformedChecks.cs` `4EED45CA15EE9C7D1323D3FE77291899C3415EB5B7F051879B10B484227F3454`; `Fg05_06SemCurrentChecks.cs` `58743CFCA20DEA9A09DCEBE2A8BF34618BDDA70F8404118CDB034D1DFF012C34`; DLL `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundaries: malformed binding/pin/cancellation refusals and local SEM1/SEM2 candidate behavior. Independent approval, receipt, runtime and qualification remain absent.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, a combined rerun of `--fg01-public-multiroot-refusal`, `--ram-wiring` and `--ram-bir-replay` all exited 0 with `--no-build --no-restore`. Production `CoreObjectIdentity.cs` SHA-256 `207D63BF0A34281073214E59A81685910CF841EFB00072F03675772EA13E9D42`; tests `RamWiringChecks.cs` `B70B148827F7532E8F73E682985A18C9B08140B4D5C929D2302DC7B43C5B46D2`, `RamVariantPipelineChecks.cs` `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3`; DLL `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundaries remain Pair candidate refusal, RAM wiring vectors, and local SEM2 replay/R1 ownership; no broad qualification or custody claim.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--fg04-prepared-identity-stage` exited 0 with `--no-build --no-restore`. Production `SemanticBirAdmission.cs` SHA-256 `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23`; test source `Fg05_06SemCurrentChecks.cs` SHA-256 `58743CFCA20DEA9A09DCEBE2A8BF34618BDDA70F8404118CDB034D1DFF012C34`; DLL SHA-256 `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Local sample produced four effects with checkpoint SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511`; no Host custody or independent input provenance.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--fg03-snapshot-capability`, `--fg03-oracle-bridge-refusal`, and `--fg04-source-id-collision` each exited 0 with `--no-build --no-restore`. Sources: `PinnedStep.cs` SHA-256 `FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65`; `SemanticBirAdmission.cs` SHA-256 `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23`; test source `Fg05_06SemCurrentChecks.cs` SHA-256 `58743CFCA20DEA9A09DCEBE2A8BF34618BDDA70F8404118CDB034D1DFF012C34`; DLL `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundaries: explicit snapshot-provider unavailability and local artifact bridge; local supplied-expectation oracle behavior without independent approval; cross-path SourceEffectId collision refusal without consumer admission. Host snapshot/custody and independent oracle receipt remain absent.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--fg04-source-syntax-pins`, `--fg03-step-source-edge`, and `--fg-nop-call-edge-source-pins` each exited 0 with `--no-build --no-restore`. Production hashes: `ImmediateReadProjection.cs` `2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781`, `StepSourceBinding.cs` `F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2`, `ProcessOpSourceBinding.cs` `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418`; test hashes: `Fg04SourceSyntaxPinChecks.cs` `1308BC8C28DD80242F9D434F57F5FDFCE53C18433FA66C3233CD69EA99810A95`, `Fg03StepSourceEdgeChecks.cs` `5B491AC3895624C492082A7E69A3AB28C27F9C589CCB9FDBC1C19A102E18636C`, `FgNopCallEdgeChecks.cs` `7D81264C6B6F8C4E213CF1ED57116301F8F867806B3E985600B3959A11138633`; DLL `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundaries: syntax pins, Step source edge/mutation refusal, and NOP call-edge candidate binding only; no reader admission or runtime result.

At HEAD `e020bf8f1a491a74d5d1567ecfd6450617fe4d8d`, `--ram-bir-replay` and `--sem1-conditional-helpers` each exited 0 with `--no-build --no-restore`. Test hashes remain `RamVariantPipelineChecks.cs` `C76BF62F8409172D2544B4DA9014EA4E3C90E22ACC5E861B06ABA6717DFC57C3` and `Sem1ConditionalHelperChecks.cs` `F73C2EC1B426F091899F3D1FDA4F987C2A559A82988A85072181BD6C223D065F`; DLL `B530F05D5ED1E451E2BB32E8D95500B1F24BF40490952669B5BAB6372C89FA79`. Boundaries remain local SEM2 snapshot replay/R1 retained ownership and SEM1 conditional receiver/RAM alias-disjoint/count vectors, respectively; neither supplies independent Host custody or closes all C3–C6 vectors.

Editor Codex. Current Core HEAD `a3aebbef1751970cd441c1d311dfb73cee140bc1`. The worktree contains pre-existing documentation and Core changes; preserve them. No test/build/restore was run for this inventory refresh. These hashes supersede the earlier C3–C6 source inventory and identify the current scalar/route slice:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 5077F049E3DC8D736DE59C81B6B2D438E69324F6FC81843CD743164446C4D5A5
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs C9AD6CFACF6ADDCE568C3FB025E85618AA048E8B90A6F454AB6C066AFDDCBC6F
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs 891D7F2C1031A40BB0396848521E0B3DA8218140FE130D9B3BC876ADC194D1F0
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateSsaBuilder.cs 6537429C70495969944BADB8AEBB8B96F03C03FD87F5B70B7661DE2892D9AB87
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 813868BF13B49B43E78FFCF69229CFDF692315796E29A2FCE9E1D26593B25AAB
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 4BE1DC3C83C7B1B201673EC6379E3E7B0AE5C57D854A87DB6638AF39F7ED8147
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs BAC69B4F8DD43C59AF624110A4C14E767A2889395EF1EDF20B46914F3DA7103C
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs 5A7E4B45E53706BD11232722208AFDA19AABE55FB359E98A73D49F2D7AE438FE
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 78BCF6B0DD72E9E127BEF078778A8FFC6149DC9B224CD3DC271A72A7A0767C8E
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 2AC8854C07953D1CDB16F9360439A8DDDC0D42D11C255092BB2F6868CFB11C94
```

Current FG-02…FG-06/F00 implementation source hashes were rechecked at the same HEAD and match the earlier pool inventory: `ProcessOpSourceBinding.cs` `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418`; `PinnedStep.cs` `FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65`; `StepMemoryBirProjection.cs` `E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5`; `ImmediateReadProjection.cs` `2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781`; `PinnedStepSchedule.cs` `F7DF7D9212133960024ADE409277D1F33E7C2F922E4DD4404BA603B1D2C65615`; `HardwareIrStructuralPreflight.cs` `855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56`; `BankedRamDesignCodecV2.cs` `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`; `NopReaderReadyExportCodecV1.cs` `0F0B0764E91CEFE8B20C64536A0031C59B9341CEAC1437495F2CC85F687FBBE2`. Existing runner outputs remain tied to their individually recorded HEAD/DLL tuples; this hash recheck alone does not promote them to a new run.

### Current Core semantic build and local SEM1/SEM2 check · HEAD `a3aebbef1751970cd441c1d311dfb73cee140bc1` · BuildConfirmed / local candidate vectors

Assets existed; restore was not run. `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore` exited 0 with 4276 warnings and 0 errors. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-06-sem-current` exited 0. `Program.cs` SHA-256 `4CB61CBBEA674B33A4544AAA4EBBC1189D2F23481D7404F71D85E5B84201B6CD`; newly built DLL SHA-256 `E791FB10308B3BCEBF1B4B9D5C26413C0C8B3A2E1A1829561949B7F294F0CFA7`. Dirty production files in this relevant scalar slice: `BehavioralScalarExpressionLowerer.cs` `E45B44716F015968CA58ACAFEDFA59ED2A94686962D29EFB914461C59B06EAF9`; `OwnedScalarExpressions.cs` `A5DCD6B0C24CBECE52BEDDD44E2E643032D638159D9C74F50CFB20E08B97691D`; `RoslynScalarEffectPreflight.cs` `6FAE331FCED83984B6415DFB2B7AC95D194E1F4AEEDA1B734584D247F5B3E2CD`. Output includes local FG01/CWID025/FG02 boundary consumer checks and local SEM1/SEM2 candidate behavior. It does not establish independent approval/receipt, C3–C6 full vectors, Host custody, runtime, RTL or qualification.

### Current FG-04 pin refusal and SourceEffectId collision · HEAD `73de4af608c9ea47f264d3a3fe93424d474b9fdd` · BuildConfirmed / local vectors

At this HEAD, CWINT06 Release `--no-restore` build exited 0 with 4276 warnings and 0 errors. Then `--fg04-admission-null-pins` and `--fg04-source-id-collision` each exited 0 with `--no-build --no-restore`. Production `SemanticBirAdmission.cs` SHA-256 `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23`; test source `Fg05_06SemCurrentChecks.cs` SHA-256 `58743CFCA20DEA9A09DCEBE2A8BF34618BDDA70F8404118CDB034D1DFF012C34`; newly built DLL SHA-256 `DF54B66DEA7E1434E833F12FDB1F1B882B210E12C763AA522627F89CF142178F`. Evidence: six null digest/text pins return `FG04-ADMISSION-PIN` without reader result/projection; cross-path SourceEffectId collision is reproduced and per-path syntax pins distinguish it. Consumer admission and external source custody remain untested.

At HEAD `73de4af608c9ea47f264d3a3fe93424d474b9fdd`, the same freshly built DLL `DF54B66DEA7E1434E833F12FDB1F1B882B210E12C763AA522627F89CF142178F` ran `--fg05-06-sem-current` with `--no-build --no-restore` and exited 0. Output confirms local FG01/CWID025/FG02 boundary consumer vectors and local SEM1/SEM2 candidate behavior. Independent approval/receipt, approved scheduler resources, Host custody, runtime and qualification remain absent.

At HEAD `73de4af608c9ea47f264d3a3fe93424d474b9fdd`, the fresh DLL `DF54B66DEA7E1434E833F12FDB1F1B882B210E12C763AA522627F89CF142178F` also ran `--fg04-source-syntax-pins` and `--fg03-step-source-edge`; both exited 0 with `--no-build --no-restore`. Production hashes: `ImmediateReadProjection.cs` `2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781`, `StepSourceBinding.cs` `F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2`; tests: `Fg04SourceSyntaxPinChecks.cs` `1308BC8C28DD80242F9D434F57F5FDFCE53C18433FA66C3233CD69EA99810A95`, `Fg03StepSourceEdgeChecks.cs` `5B491AC3895624C492082A7E69A3AB28C27F9C589CCB9FDBC1C19A102E18636C`. Evidence remains per-path syntax pins and source-edge/mutation refusal only.

### CW-C3 · FG-02/03 scalar default, SSA/CFG, pattern and shifts · NotRun

Owner: Core Behavioral/Frontend. The queue's existing C3 vectors remain the requested scope: default bit patterns and widths; separate prefix/postfix `++`/`--`, subsequent reads, phi and refusals; bounded pattern CFG and behavioral/direct/source-verifier route comparison; `<<=`/`>>=` scalar and packed promotion/sign/truncation cases. No corresponding current CWINT06 focused runner switch was found. `--packed-helper-alias` and `--sem1-conditional-helpers` are adjacent checks and do not cover this pool.

Exact compile-only command (does not exercise the C3 vectors):

```powershell
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q
```

Focused run command: **unavailable**. The test owner must provide an existing focused vector/runner switch before a behavioral command can be specified. Missing inputs are the accepted C3 focused vectors/runner and per-vector expected BIR/refusal outcomes. Boundary if supplied: only named scalar/packed lowering, SSA/phi, pattern and refusal cases; source/direct parity only where explicitly exercised. No runtime, RTL or qualification inference.

### CW-C4 · FG-02/03 scalar/packed compound operators, `>>>`, patterns and capture route · NotRun

Owner: Core Frontend/Capture. Use current C3–C6 hash inventory above. Missing inputs: fully captured `hwp-scalar-v1` root in block and expression-body forms; explicit packed selection/layout; per-case expected typed BIR and refusals. Required vectors already listed in the C4 section above include the six compound operators, narrow integer overflow/phi/RHS field reads, shift count and negative-value boundaries, and pattern behavior across `?:`, `&&`, `||` and negation. CWINT06 has no C4 focused switch; adjacent/default suite modes are not a substitute.

Exact compile-only command (compile evidence only):

```powershell
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q
```

Focused run command: **unavailable until the test owner supplies an existing runner/vector**. Boundary after that input: only listed C4 forms, routing and fail-closed cases; no general admission, runtime or RTL claim.

### CW-C5 · FG-02/03 static helper substitution and pure short-circuit predicates · NotRun

Owner: Core Frontend/Capture. Use current C3–C6 hash inventory above. Missing inputs: one same-Compilation clean static helper fixture with both supported body shapes, explicit traversal-order/direct-switch cases, and expected output/refusals for two substitutions with distinct arguments. Existing queue vectors also require nested calls, named args, default/pattern, helper mutation, Compilation mismatch, recursion/limit refusal, plus safe/unsafe `&&` and `||` operands. No C5 runner switch exists.

Exact compile-only command (compile evidence only):

```powershell
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q
```

Focused run command: **unavailable until the test owner supplies an existing runner/vector**. Boundary after that input: only helper-substitution isolation, route/refusal and boolean-selection cases named above; no runtime claim.

### CW-C6 · FG-02/03 sequential helper locals and per-call symbol isolation · NotRun

Owner: Core Frontend. Use current C3–C6 hash inventory above. Missing inputs: same-Compilation helper fixtures for 1/16/17 initialized declarations and one return, two distinct invocations with colliding local names, plus expected ordered initializer effects and typed refusals. Existing queue vectors cover unused initializer evaluation, default/pattern return, ref/const/multideclarator/no-initializer/reassignment and direct-vs-substitution refusal. No C6 runner switch exists.

Exact compile-only command (compile evidence only):

```powershell
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q
```

Focused run command: **unavailable until the test owner supplies an existing runner/vector**. Boundary after that input: only linear-helper declaration limits, evaluation order, per-call isolation and named refusal cases; no runtime claim.

### FG-02 · ProcessOp source/canonical pin and admission join · NotRun

Owner: Core Semantic/FG-04. Current source hashes: `ProcessOpSourceBinding.cs` `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418`; `SemanticBirAdmission.cs` `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23`. Host/Core caller input is still missing: one immutable source snapshot, exact same-Compilation trees/spans and source pins, canonical BIR bytes/SHA, and one AttemptId. Existing modes can only establish their named local vectors.

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg02-processop-canonical-sha
```

Evidence boundary: local ProcessOp canonical SHA/checkpoint vector only. It does not establish independent pin provenance, a production caller, same-AttemptId custody, semantic retirement or runtime behavior.

### FG-03 · source-bound step and admitted retirement caller · NotRun

Owner: Core Semantic/Step plus emulator runtime/Host. Current source hashes: `PinnedStep.cs` `FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65`; `StepSourceBinding.cs` `F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2`. Missing external input: a real approved reader caller supplying the same AttemptId, independent source/canonical pins, and an atomic CPU/image/interrupt snapshot plus Host custody. Handoff and source search still report no such production caller.

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-step-source-edge
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-snapshot-capability
```

Evidence boundary: source-edge and explicit unavailable-snapshot capability vectors only. They do not prove actual semantic admission, coherent live snapshot, Host custody, retirement, runtime or qualification. No available runner consumes the missing external bundle.

### FG-04 · source effects and retirement-before-publication · NotRun

Owner: Core Semantic/FG-04; Host owns the independent same-attempt source snapshot. Current hashes: `SemanticBirAdmission.cs` `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23`; `StepMemoryBirProjection.cs` `E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5`; `ImmediateReadProjection.cs` `2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781`. Missing input: same-Compilation immutable source bytes/pins joined to the four source effects and an actual caller AttemptId; current synthetic prepared-stage inputs are not that external proof.

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-admission-null-pins
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-prepared-identity-stage
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-source-id-collision
```

Evidence boundary: null-pin refusal, local prepared identity stage and source-ID collision vectors only. These commands do not prove source-byte custody, actual admitted retirement or external caller integration.

### FG-05 · scheduler guard with approved resource rows · NotRun

Owner: Core Semantic/runtime plus FU profile caller. Current hashes: `PinnedStepSchedule.cs` `F7DF7D9212133960024ADE409277D1F33E7C2F922E4DD4404BA603B1D2C65615`; `SemanticBirAdmission.cs` `17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23`. Missing external input: accepted effectful stage with the same AttemptId and owner-approved `step.next-pc` resource/capacity rows. Current diagnostics only refuse unmapped input.

```powershell
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-scheduler-diagnostic
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-schedule-guard-mutations
```

Evidence boundary: unmapped-resource refusal and internal scheduler guard mutations only. Even if these local vectors pass, approved resource rows, runtime BIR, Host custody, RTL and Integrated remain unproven.

### FG-06 · banked-RAM v0.2 accepted-design contract · NotRun

Owner: Core HWIR validator/codec and consumer. Current hashes: `src/CircuitWeave.HWIR/HardwareIrStructuralPreflight.cs` `855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56`; `src/CircuitWeave.HWIR/BankedRamDesignCodecV2.cs` `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`. Missing external input: validator-owned v0.2 transition, read-enable, collision, initialization and NoChange rules, plus accepted-design serializer/digest semantics and consumer agreement.

```powershell
dotnet build tests/CircuitWeave.HWIR.Preflight.Smoke/CircuitWeave.HWIR.Preflight.Smoke.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.HWIR.Preflight.Smoke/CircuitWeave.HWIR.Preflight.Smoke.csproj -c Release --no-build --no-restore
```

Evidence boundary: existing image reader, codec/refusal and structural smoke only. It cannot establish the missing v0.2 semantic contract, semantic admission, synthesis, equivalence or qualification.

#### FG-06 current HWIR preflight smoke · HEAD `142de2ed45e181c841cddc1c5acf6b4b24d1bbef` · Pass within boundary

`dotnet build tests/CircuitWeave.HWIR.Preflight.Smoke/CircuitWeave.HWIR.Preflight.Smoke.csproj -c Release --no-restore` exited 0 with 688 warnings and 0 errors. `dotnet run --project tests/CircuitWeave.HWIR.Preflight.Smoke/CircuitWeave.HWIR.Preflight.Smoke.csproj -c Release --no-build --no-restore` exited 0. Production source hashes were unchanged: `HardwareIrStructuralPreflight.cs` `855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56`; `BankedRamDesignCodecV2.cs` `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`. Smoke DLL SHA-256 `E8CDF5004FDF1078A8A3A9D3366A8085B819DBAC2FB96098681C678245DEBC47`. Runner output confirms banked image reader checks, v0.2 candidate digest/refusal/malformed/mismatch/cancellation, strict refusal, codec syntax round-trip/refusal and structural preflight. Evidence does not establish semantic acceptance, synthesis, equivalence or qualification; the accepted banked-RAM transition contract remains missing.

### F00 · `cw.nop-reader-ready/v1` exact cross-reader bytes and Host context · NotRun

Owner: Core Export + HB + Studio Contracts for the reader agreement; Host/Deployment for independently held expected context and same-attempt custody. Current Core hashes: `PinnedStep.cs` `FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65`; `StepSourceBinding.cs` `F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2`; `NopReaderReadyExportCodecV1.cs` `0F0B0764E91CEFE8B20C64536A0031C59B9341CEAC1437495F2CC85F687FBBE2`. Current CWINT06 has `--fg-nop-reader-input-guards`, but that covers source/body/input refusals only. No focused runner exists for one identical Core export byte sequence through both HB and Studio readers.

Current reader snapshots: HybridCPU Compilers HEAD `423a196752c1d815eee82f699834432d41c0ebb3`, `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/NopReaderReadyExportReaderV1.cs` SHA-256 `6EEBCA96C6B1DEDB9870FE5A7979BEEC4D9595E2FF3C43EB5F7653D778B3D22E`; Studio HEAD `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, `src/CircuitWeave.Studio.Contracts/NopReaderReadyExportBoundaryV1.cs` SHA-256 `F9981CBED95500C0BF530AE7543339A8D51020B12369A3A1A0DAF30707D483A3`. These are scoped reader-file hashes; Studio WinUI was not inspected.

Missing inputs: externally held AttemptId/OwnerId/CustodyId, independent canonical and path→SHA expectations, same-attempt source/canonical/export bytes, and Host lease/retain link. Existing C2 requested vectors remain in the earlier queue entry; they are requested vectors, not ready runner evidence. Cross-reader run command: **unavailable until reader owners provide an existing exact-byte runner and expected-context input**. Compile-only command:

```powershell
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q
```

That command does not test the wire. Future cross-reader evidence is limited to exact candidate/refusal bytes, context/pin joins and false capabilities. It cannot establish Host authority, custody, publication, runtime or qualification. Studio WinUI remains excluded.

## CW Functional GAP · C9 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c9). Уточняет ожидание C8 для пропущенного initializer.

- [ ] Сверить `int a, b = x; a = b; return a;`, неиспользуемый символ без записи и отсутствие фиктивного нуля. Различать compiler error и отказ lowering для первого чтения в RHS, ++, += и сдвиге.
- [ ] Сопоставить обе ветви первой записи в if/else и обе ветви обновления уже определённой переменной. Проверить чтение прежней версии обеими сторонами, один Select и отсутствие утечки между вызовами. Для ограниченной подстановки проверить разные цели, отсутствие else, второе присваивание в ветви, вызов, деление, доступ к массиву, бюджеты 13+3 и 14+3. Отдельно оценить direct и CFG.

## CW Functional GAP · C10 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c10). Уточняет ограничения C9 на число обновлений, разные цели и отсутствие else.

- [ ] Сопоставить if без else, пустую ветвь и разные цели с исходными значениями. Убедиться, что нет фиктивного нуля при отсутствии значения на одном выходе.
- [ ] Для `if (p) { x++; y = x; x += y; } else { y--; x = y; }` проверить порядок, изоляцию ветвей, одно условие и два Select. Проверить обе ветви первого присваивания, узкие сдвиги и повторный вызов.
- [ ] Проверить 15/16 обновлений на выбор, суммарный бюджет helper с объявлениями, отказ при вложенном if, вызове, чтении массива, делении, записи поля, checked и ref. Различать отказ подстановки и отдельную доступность direct/CFG.

## CW Functional GAP · C11 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c11). Уточняет ожидание C10 для вложенного if.

- [ ] Сверить четыре сочетания p и q для `if (p) { if (q) x++; y = x; }` при разных исходных x и y. Проверить порядок внутренних и внешних Select, вложение с обеих сторон и цепочку else if.
- [ ] Проверить определение значения на всех путях и отказ при недостающем пути. Проверить границы глубины 5/6 и бюджета 16/17 с учётом обеих ветвей и предшествующих объявлений. Проверить отказ для вызова, чтения массива, деления и записи во вложенном условии. Отдельно оценить прежние direct и CFG.

## CW Functional GAP · C12 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c12).

- [ ] Сверить четыре сочетания p и q для `if (p) { int t = x; if (q) t++; y = t; }`. Проверить внутренний Select для t и единственный внешний для y. Сравнить две ветви с одноимёнными временными переменными разных типов и два вызова одного метода.
- [ ] Проверить группы объявлений, первую запись после объявления, чтение до записи, ref/const, вызов и деление в initializer, отсутствие внешних целей и бюджет 16/17 с учётом всех переменных. Различать ошибки компилятора, отказ подстановки и отдельную доступность direct/CFG.

## CW Functional GAP · C13 · Synthetic/NotRun

Редактор Codex Core · 9e18755 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c13).

- [ ] Сверить линейный builder и подстановку helper с `if (p) return a; else if (q) return b; else return c;` для четырёх комбинаций. Проверить порядок при p и q одновременно true, число Select, bool, знаковые и беззнаковые результаты, группы объявлений до выбора.
- [ ] Проверить глубину 5/6 и суммарный бюджет 16/17 с предшествующими объявлениями. Отдельно проверить отсутствие else, несколько операторов в листе, вызов, чтение состояния, деление, несовместимый тип, ошибку компиляции и переход на direct. Сверить прежний одиночный return, Capture и Collect.

## CW Functional GAP · C14 · Synthetic/NotRun

Редактор Codex Core · d760d1f · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c14).

- [ ] Проверить четыре сочетания p и q в двух последовательных if с разными результатами, включая приоритет первого true и оба false. Сравнить линейный builder, подстановку helper с предшествующей инициализацией и исходную семантику C#. Проверить одиночный return в фигурных скобках и последний полный if/else.
- [ ] Проверить границы 4/5 ранних возвратов, глубину 5/6 вместе с последним if, общий бюджет 16/17. Проверить отказ при промежуточной записи, вызове, делении, пропущенном конечном результате и лишнем операторе после return. Разделить диагностику Roslyn, отказ подстановки и отдельную доступность direct/CFG.

## CW Functional GAP · C15 · Synthetic/NotRun

Редактор Codex Core · d760d1f · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c15). Уточняет ожидание C14 для промежуточных локальных записей.

- [ ] Сверить `int x = a; if (p) return x; x++; if (x > b) return x; return x + 1;` для обеих ветвей, переполнения unchecked и приоритета первого выхода. Проверить SSA-ссылки первого результата, следующего сравнения и остаточного результата.
- [ ] Проверить первое объявление только после раннего выхода, группы, отложенную запись, вложенный if с локальной переменной и пустое продолжение. Проверить чтение до записи, ref, вызов, деление, доступ к памяти, запись поля, пределы 4/5 выходов и 16/17 шагов. Сопоставить helper и линейный builder, отличать отказ подстановки от прямого маршрута.

## CW Functional GAP · C16 · Synthetic/NotRun

Редактор Codex Core · d760d1f · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c16). Уточняет ограничения C13–C15 на подготовку результата.

- [ ] Сверить `int x = a; if (p) { x++; return x; } x--; return x;` для двух путей и переполнения unchecked. Проверить, что ни одна версия не зависит от обновления соседнего пути. Сопоставить вызов helper и линейный builder.
- [ ] Проверить одноимённые временные переменные в двух возвращающих ветвях, группы, отложенную запись, вложенное условное обновление и завершающее дерево возвратов. Проверить лимиты 16/17 шагов, отсутствие результата, вложенный ранний выход, чтение до записи, вызов, деление, ref и запись в память. Отличать отказ подстановки от direct/CFG.

## CW Functional GAP · C17 · Synthetic/NotRun

Редактор Codex Core · a028191 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c17). Уточняет ожидание C16 для вложенного раннего выхода.

- [ ] Сверить четыре сочетания p и q для примера в Ф01 C17. Проверить порядок Prefix, внутреннего return и OnFalse, отсутствие утечки временной переменной и сохранение x на внешнем ложном пути.
- [ ] Проверить вложенные проверки в обеих ветвях, суммарно 4/5 ранних выходов, глубину 5/6 и 16/17 шагов. Различать завершающий if/else с возвратами и обычное условное обновление без return. Проверить отказ при неполном возвращающем блоке, недопустимом эффекте и операторе после безусловного return. Проверить отдельно helper и линейный builder.

## CW Functional GAP · C18 · Synthetic/NotRun

Редактор Codex Core · a028191 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c18).

- [ ] Сверить оба порядка ветвей для `int x; if (p) return a; else { int t = b; x = t; } return x;`. Проверить первое присваивание внешнего x только на продолжающемся пути, закрытие области t и отказ при недостающем значении x.
- [ ] Сопоставить последовательные обновления внутри ветви и после неё, следующую раннюю проверку, пустой else и if без else. Проверить порядок входов Select, изоляцию возвращаемой версии, вызовы и чтение памяти в продолжении, пределы 4/5, 5/6 и 16/17. Проверить отдельно helper и линейный builder.

## CW Functional GAP · C19 · Synthetic/NotRun

Редактор Codex Core · a028191 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c19).

- [ ] Сверить четыре комбинации p, q для примера Ф02 C19. При входе x=10 ожидаются 11 для p && q, 13 для p && !q и 9 при !p. Проверить одну проекцию общей части, привязку Select к исходным условиям и приоритет выхода только в выбранной ветви.
- [ ] Проверить внутренний выход с обеих сторон, отсутствие внешнего else, первое определение на двух путях и недостающее определение на одном. Проверить изоляцию временных символов, недопустимые эффекты, бюджеты и отказ при второй внутренней проверке в одной ветви. Отдельно оценить helper и линейный builder.

## CW Functional GAP · C20 · Synthetic/NotRun

Редактор Codex Core · c913997 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c20). Уточняет ограничение C19 на вторую проверку.

- [ ] Сверить восемь комбинаций p, q, r из примера Ф02 C20 при x=10. При !p ожидается 10, при p и q — 10 независимо от r, при p и !q — 11 для r и 12 для !r. Проверить порядок SSA и одну проекцию общей части.
- [ ] Проверить распределение внутренних проверок 3+0, 2+1 и отказ 2+2 при внешнем выборе. Сверить глубину общего продолжения, границы 16/17 шагов, область локальных символов между проверками, отказ для недопустимых эффектов и отдельную доступность direct/CFG.

## CW Functional GAP · C21 · Synthetic/NotRun

Редактор Codex Core · c913997 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c21). Уточняет ограничения C19–C20 для вложенного else.

- [ ] Сверить восемь комбинаций p, q, r из примера Ф02 C21 при x=10. При !p или !q ожидается 10, иначе при r — 11, при !r — 12. Повторить с перестановкой ветвей и отрицанием условия. Проверить порядок входов Select и приоритет первого выхода.
- [ ] Проверить внутренний if/else последним оператором внешнего блока, одинаковые имена временных переменных, первое определение на продолжающейся стороне и отсутствие определения. Проверить единственную проекцию общей части, бюджеты 4/5 и 16/17, отказ при записи в поле и потенциально аварийной операции. Проверить отдельно helper и линейный builder.

## CW Functional GAP · C22 · Synthetic/NotRun

Редактор Codex Core · c913997 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c22).

- [ ] Сверить четыре сочетания p и q для примера Ф01 C22 при a=30 и b=10. При p ожидается 30, иначе при q — 10, без раннего выхода — 11. Проверить симметричный вариант с переставленными ветвями, первое присваивание x и закрытие области t.
- [ ] Проверить два последовательных выхода в продолжающейся ветви, запись между ними и после внешнего if. Проверить приоритет, число проекций продолжения, 4/5 проверок, глубину 5/6 и 16/17 шагов. Сопоставить прежние варианты без внутренних выходов и с двумя продолжающимися путями.

## C23 · Synthetic/NotRun

Редактор Codex Core · 1933fc38 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c23).

- [ ] Для [Ф01](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c23) при a=6 проверить восемь комбинаций p/q/r. По приоритету ожидаются 30, 20, 7 и 10. Сравнить с прямой цепочкой else if, инверсией условий и перестановкой сторон. Проверить первое присваивание x, изоляцию t и обновление после внутреннего условия.
- [ ] Сверить вложенную цепочку внутри PartialJoin, поздний выход после блока и единственный общий хвост. Проверить границы 4/5 ранних проверок, глубины 5/6 и 16/17 шагов, отказ при эффекте внутри условия и при двух продолжающихся сторонах внутреннего выбора с возвратом.

## C24 · Synthetic/NotRun

Редактор Codex Core · 1933fc38 + C23 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c24). Заменяет ожидание отказа C23 для вложенного выбора с двумя продолжающимися сторонами в пределах бюджета.

- [ ] Сверить 16 комбинаций [Ф01](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c24). При p результат 50. Иначе при q проверить r → 30 или 11, при !q проверить s → 40 или 21. Проверить независимость от невыбранной ветви, разделение t и единственное x++ в BIR.
- [ ] Проверить вложенный if без else с ранее определённым x, идентичные версии, первое присваивание только с одной стороны с последующим чтением (отказ), лимиты 4/5 ранних проверок, 16/17 шагов, глубину 5/6 и прежние варианты C22–23.

## C25 · Synthetic/NotRun

Редактор Codex Core · 142de2ed · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c25).

- [ ] Для [Classify](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c25) проверить a=4 с enabled=true/false → 1/0, a=-2 и 9 → 1, a=10 → 0. Сопоставить вызовы в одном корне с разными аргументами, повторное построение по pinned source, общий идентификатор селектора и приоритет when. Отдельно проверить scalar builder.
- [ ] Сверить 1/4/5 образцов до discard, глубину 16/17, not, перекрывающиеся диапазоны, отсутствие discard, привязку переменной, несовместимый тип и эффект в невыбранной ветви или when. Проверить HWR0409 в behavioral preflight, отказ LowerSwitch и прежний direct-путь корневого switch.

## C26 · Synthetic/NotRun

Редактор Codex Core · 142de2ed + C25 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c26).

- [ ] Подать Classify из Ф01 C25 как корень, затем заменить инициализатор на отдельное присваивание. Сверить результаты, единственный блок, порядок Select, отсутствие эффектов и поведение независимого verifier. Проверить helper из второго pinned файла до switch и его Origin. Проверить отказ на недопустимой ветви, 17 шагах и превышении бюджета раскрытия.
- [ ] Проверить Local replay для нового корня и обычного scalar CFG с различными documentation ID и FullyQualifiedFormat. При тех же pins ожидать полное совпадение канонических байтов. Отдельно изменить символ, digest, допустимую константу BIR и источник. Проверить отказ, включая валидную по форме подмену. Перепроверить direct return-switch без локальной переменной.

## C27 · Synthetic/NotRun

Редактор Codex Core · 8e4c673 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c27).

- [ ] Сверить [Score](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c27) для (-1,0), (0,1), (0,2), (1,0) → 1, 6, 7, 8. Сопоставить => и блок с return, преобразование int в long, повторную проекцию и отказ при подмене вложенной ветви. Проверить сохранение direct для одиночного точного integral switch.
- [ ] Для Accept при выключенном enabled ожидать false, при включённом для -1/0/5 ожидать false/true/false. Проверить ||, числовое сравнение со switch, булев selector для ?: и отказ при эффекте либо делении в пропускаемой ветви.

- [ ] Регрессия независимого verifier для корня и helper без switch с телом после =>. Проверить явное и неявное преобразования, внешние скобки и отказ при недопустимом преобразовании в implicit return.

## C28 · Synthetic/NotRun

Редактор Codex Core · 8fa4030 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c28).

- [ ] Сверить [Mix](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c28) при a=5 для key=0,1,2,3 → 77,77,65,52 как корень и helper. Проверить один селектор, обе формы блоков с break, изоляцию t, одинаковые метки секции и независимость её входа от других секций.
- [ ] Проверить первое присваивание на всех путях с default, отсутствие входного значения без default, вложенный switch, локальный if, старый single-target CFG и повторную проекцию checkpoint. Проверить границы 4/5 меток, 16/17 шагов, глубину 5/6. Отказы для goto case, неверного выхода, эффекта в невыбранной секции и смешения return с break.

## C29 · Synthetic/NotRun

Редактор Codex Core · e020bf8 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c29). Для отдельных секций с конечным return или break заменяет ожидание отказа C28.

- [ ] Сверить [Route](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c29) при a=5 и key=0,1,2,3 → 15,6,8,-1 как корень и helper. Проверить изоляцию записи секции 0, одно общее сложение после switch, первое присваивание на break и возвращающий default.
- [ ] Проверить default с break, отсутствие default с входной версией, сгруппированные метки, последовательные switch с ранними возвратами и полностью возвращающий switch в ветви if. Проверить checkpoint и старые профили. Отказ при побочном эффекте в return, неправильном переходе, чтении без определения и нарушении лимитов 4/5 ранних выборов, 16/17 шагов и глубины 5/6.

## C30 · Synthetic/NotRun

Редактор Codex Core · e020bf8 + C29 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c30).

- [ ] Сверить 12 комбинаций [Choose](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c30) при a=5, key=0/1/2 и всех p,q. Для 0 ожидается p ? 6 : 14, для 1 — q ? 30 : 31, для 2 — p ? 40 : 10. Проверить как корень и helper, один общий хвост и отсутствие влияния чужих условий.
- [ ] Проверить цепочки ранних выходов в одной секции, обновление перед финальным return, условие с выходом по false, отсутствие default и вложенное слияние. Сверить 4/5 ранних выборов суммарно по секциям, глубину 5/6 по продолжающимся путям, 16/17 шагов, отказы при эффекте и внутреннем условном break.

## C31 · Synthetic/NotRun

Редактор Codex Core · a3aebbe + рабочие правки · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c31).

- [ ] Сверить [ClassifyKey](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c31) как корень и helper. Для key=5 при enabled ожидать 11 независимо от stop, иначе stop ? 70 : 12. Для key=11 ожидать 13, для -1 — 40, для 13 — stop ? 70 : 12. При key=7 проверить оба перекрывающихся диапазона, enabled ? 11 : 13. Сопоставить приоритет SSA и результата, одно вычисление селектора и общей секции.
- [ ] Проверить отдельный default первым, в середине, последним и отсутствие default. Проверить полный возврат, повторяющуюся константу с разными when, регрессию C25/C28–30, 4/5 меток, глубину образца 16/17, отказ при привязке, эффекте или делении в when. Сравнить повторную проекцию checkpoint.

C31 использует [три SHA-256 из handoff](roadmap/RepairPlan/handoff-core-hb.md#c31--fg-0203--core-frontend) после расширения default. Инвентаризация C3–C6 на a3aebbe описывает более ранний снимок.

## C32 · Synthetic/NotRun

Редактор Codex Core · рабочий diff от HEAD `73de4af` · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c32). Изменены `BehavioralScalarExpressionLowerer.cs`, `OwnedScalarExpressions.cs` и `RoslynScalarEffectPreflight.cs`. Runner и ожидаемые векторы не запускались.

- [ ] Проверить `switch`-секцию с несколькими последовательными условными break и локальными присваиваниями до и после каждого guard. Покрыть break по true и по false, включая присваивания внутри выходящей ветви. Проверить SSA-версии после switch, секцию default, отсутствие default и общий хвост. Ожидаемые значения должны различать выходящую и продолжающуюся ветви.
- [ ] Проверить early return в префиксе до conditional break и конечную секцию с `return`. Убедиться, что ранний return остаётся приоритетным, break продолжает общее продолжение, а возвращающие метки его обходят. Проверить тот же профиль в корневом scalar пути и подставляемом helper, если имеющийся runner это позволяет.
- [ ] Проверить общий бюджет `breaksLeft=4` по секциям одного PlanSwitch, независимый счётчик вложенного switch, общий бюджет 16 шагов и предел глубины 5. Отказы для пятого conditional break, превышенных шагов или глубины, обоих плеч с break, вложенного conditional break, неверного ExitLabel / `goto case`, ref, нетотального или неподдержанного условия и неподдержанного scalar шага. Для незарегистрированного branch проверить `HWR0401`.

Нет команды focused runner, привязанной к этим новым векторам. Нет build, runtime, RTL или qualification evidence.

## C33 · Synthetic/NotRun

Редактор Turn 2 · Core working diff от HEAD `73de4af` · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c33). Planner API виден в рабочем diff; lowerer diff ждёт сверки. Не запускались build, tests или runner.

- [ ] Проверить `x=1; case 0: if(p) { if(q) break; x=10; } else x=20; x++; break; default: x=0; break;`. Ожидания для `key=0`: `p,q → 1`, `p,!q → 11`, `!p → 21`; для default `0`. Проверить, что nested break завершает лишь свой путь, `x++` исполняется один раз для продолжающихся ветвей, а SSA join предшествует общему хвосту.
- [ ] Проверить sibling isolation: `case 0: if(p) { if(q) break; x=10; } else { if(r) { x=2; break; } x=20; } x++; break;`. Ожидания `p,q → 1`, `p,!q → 11`, `!p,r → 2`, `!p,!r → 21`. Ни один nested break не должен подавить продолжение соседней ветви.
- [ ] Проверить вложенные блоки, два продолжающихся пути, break к текущему `ExitLabel`, отдельный counter вложенного switch и общий бюджет локальных шагов. Отказы для break другого switch / `goto case`, standalone block с break без enclosing if-join, неподдержанного nested statement, превышения бюджета, unsupported scalar operations и неверного условия. Сверить CandidateOnly/refusal boundary и повторную проекцию checkpoint.
- [ ] Регрессия: повторить C29 `Route` и C30 `Choose` с `int x;`, сохранив текущие ожидаемые результаты и изоляцию локальных объявлений. Добавить локальную переменную, объявленную в секции до nested if и читаемую после nested join, чтобы проверить область видимости и доступную версию.
- [ ] Повторно спроецировать checkpoint для прежних C32 direct-break векторов и сравнить канонические байты до/после C33 gate lowering. Зафиксировать ожидаемое изменение digest отдельно от семантического сравнения, если новый guard изменяет BIR.

Planner и lowerer исходники проверены статически, но acceptance-векторы выше ещё не запускались. Не выдавать BuildConfirmed, Integrated, runtime или qualification.

## Owner intake refresh · pools pinned to HEAD `732119683cea9148eeb76f147ec76dc433c36e6e` · separate NotRun pools

Редактор Codex Core. Детальные векторы остаются в существующих записях C3–C6 и FG-02/03/04/05/06/F00 выше. Разделы ниже обновляют только входы и команды этих пулов. Хеши отражают рабочие файлы на момент записи. Повторные owner rechecks на HEAD 732119683cea9148eeb76f147ec76dc433c36e6e подтвердили отсутствие focused runner и полных ожидаемых BIR/refusal outcomes для C3–C6 и C522–C526; точные команды отсутствуют. Для C4 ещё нужны captured hwp-scalar-v1 roots и packed layout. Для FG-02/03/04 нужны Host same-AttemptId source/CPU/image snapshot и pins, Core same-Compilation source/spans, admitted retirement caller и FG-04 identity seam. FG-05/06 требуют accepted effectful stage, approved resource/capacity rows и согласованный banked-RAM v0.2 контракт. F00 требует общие export bytes/двойной reader runner, независимый expected context и Host lease/retain link. Новый CPU-window код source-reviewed/preview; execution/join не подтверждены. Тесты, build и restore не запускались.

### Pool C3 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Frontend/Behavioral. Default bits, prefix/postfix SSA/phi, bounded patterns and scalar/packed shifts. Expected BIR and typed refusals for each vector remain to be supplied.

Exact command: unavailable because Core QA has not supplied a focused runner/dispatcher or full expected BIR/refusal outcomes. The adjacent `--packed-helper-alias` and `--sem1-conditional-helpers` checks passed on the recorded local runner. They cover only packed helper alias/effect behavior and SEM1 conditional receiver/RAM alias boundaries. Full C3–C6 expected BIR/refusal vectors remain unavailable. Runtime, RTL and qualification remain NotRun.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:



```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 4EEF3A20D762DD824EA57067FACB3AEB6FAA02A1B71E19D93C2BDE6310D5956C
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 797A856189773E9EF5C178ED88D335629813E1AA2D1E70B0D4BB7C4534A317FA
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 541BA8B354BA4F16D0EE3C015D25CA54E36A71FC5497983891E507EBC00ED730
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs EC85289594BDFD346CCC74B7751B63EB3DE8F59B3B62DB4D328D28DA06FFA82F
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs 6016FB81C59667A56751B38FBA787F67788A54AC9AAE848AC3328217FB277181
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E5EC35C41BD0CEE16E2C0462C812C6490D468398F94A40FB7188B6B8D7C327B1
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 96502A10E6FF23D3975628D12D1AB4A1C2EE44418EE52672CAC235BEFD221327
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs F14B25EAED2FD7B92494C5E51C3AE38F2E102A515F5505D1D24601611E5FC327
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.Jagged.cs C2CEBCD52DD02D2E514D58384D8C48A3E029F70346C408646B7054F20E97C9CE
```

### Pool C4 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Frontend/Capture. Captured hwp-scalar-v1 roots, packed layout, compound operators, logical/arithmetic shifts and pattern routes. Need complete captured fixtures and expected BIR/refusal per case.

Exact command: unavailable because Core QA has not supplied a focused runner/dispatcher, complete captured fixtures, or full expected BIR/refusal outcomes. Missing owner inputs include captured hwp-scalar-v1 roots and packed layout. The detailed requested vectors remain in the existing C4 entry. Future evidence covers only the named vectors and routes. Runtime, RTL and qualification remain NotRun.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:



```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 4EEF3A20D762DD824EA57067FACB3AEB6FAA02A1B71E19D93C2BDE6310D5956C
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 797A856189773E9EF5C178ED88D335629813E1AA2D1E70B0D4BB7C4534A317FA
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 541BA8B354BA4F16D0EE3C015D25CA54E36A71FC5497983891E507EBC00ED730
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs EC85289594BDFD346CCC74B7751B63EB3DE8F59B3B62DB4D328D28DA06FFA82F
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E5EC35C41BD0CEE16E2C0462C812C6490D468398F94A40FB7188B6B8D7C327B1
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 96502A10E6FF23D3975628D12D1AB4A1C2EE44418EE52672CAC235BEFD221327
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.FreshBoundedArray.cs F14B25EAED2FD7B92494C5E51C3AE38F2E102A515F5505D1D24601611E5FC327
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.Jagged.cs C2CEBCD52DD02D2E514D58384D8C48A3E029F70346C408646B7054F20E97C9CE
```

### Pool C5 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Frontend/Capture. Same-Compilation static helpers, named/nested substitutions and short-circuit predicates. Need independent expected output/refusals for both traversal orders.

Exact command: unavailable because Core QA has not supplied a focused runner/dispatcher or independent expected output/refusals for both traversal orders. The detailed requested vectors remain in the existing C5 entry. Future evidence covers only the named vectors and routes. Runtime, RTL and qualification remain NotRun.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:



```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 4EEF3A20D762DD824EA57067FACB3AEB6FAA02A1B71E19D93C2BDE6310D5956C
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 797A856189773E9EF5C178ED88D335629813E1AA2D1E70B0D4BB7C4534A317FA
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 541BA8B354BA4F16D0EE3C015D25CA54E36A71FC5497983891E507EBC00ED730
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs EC85289594BDFD346CCC74B7751B63EB3DE8F59B3B62DB4D328D28DA06FFA82F
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E5EC35C41BD0CEE16E2C0462C812C6490D468398F94A40FB7188B6B8D7C327B1
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 96502A10E6FF23D3975628D12D1AB4A1C2EE44418EE52672CAC235BEFD221327
```

### Pool C6 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Frontend. Sequential helper locals, 1/16/17 declarations, per-call symbol isolation and initializer order. Need same-Compilation fixtures and typed outcomes for unsupported forms.

Exact command: unavailable because Core QA has not supplied a focused runner/dispatcher, same-Compilation fixtures, or typed outcomes for unsupported forms. The detailed requested vectors remain in the existing C6 entry. Future evidence covers only the named vectors and routes. Runtime, RTL and qualification remain NotRun.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:



```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 4EEF3A20D762DD824EA57067FACB3AEB6FAA02A1B71E19D93C2BDE6310D5956C
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 797A856189773E9EF5C178ED88D335629813E1AA2D1E70B0D4BB7C4534A317FA
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 541BA8B354BA4F16D0EE3C015D25CA54E36A71FC5497983891E507EBC00ED730
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs EC85289594BDFD346CCC74B7751B63EB3DE8F59B3B62DB4D328D28DA06FFA82F
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E5EC35C41BD0CEE16E2C0462C812C6490D468398F94A40FB7188B6B8D7C327B1
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 96502A10E6FF23D3975628D12D1AB4A1C2EE44418EE52672CAC235BEFD221327
```

### Pool FG-02/03/04 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Semantic/Step, Host for independent custody. Need immutable same-AttemptId source/CPU/image snapshot, independent pins, same-Compilation trees/spans, admitted retirement caller and identity-preserving multi-declaration BackingMismatch seam. The last successful Core QA and HB/Host owner rechecks were at HEAD 73715063556625088ccc72b14353d7d6816ae343 and confirmed these inputs were missing. Refresh requests at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e could not be delivered because both owner threads were unavailable. The listed commands cover only their local named vectors, not the external join.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs E50A16DBCEE406D5E16C74EAF528A81F36168C2DB7F783D62C8324F7AA879C02
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs 1FE2D370B77F00454D41317302CB9CF4F18EA22147D872E40E37BA4B414689C5
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs 66BF2D8ED4020E2AD1929F87D89D496C894F4A6B226956D91B697B479E8115E9
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs E56964DE4E81B2CDF33B04F17A0139E192B823913D05AB21EC08E2098EEBC761
src/CircuitWeave.Frontend.Roslyn/Behavioral/ImmediateReadProjection.cs 2C77C570D48B83C6E6AB3C258F232F70A3E1A5F71ADF286E320BFBB29E4F988A
src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs 17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindow.cs CC7DD5F68A3CEF584B5E50602BA7E400BBA8A54B856E0DA0CEB7A93975D90158
src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindow.cs F41340C681C6442968653B4C641019C5D9D420A036EE820D1E61CC979503444A
src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowCapture.cs 25C1FD5AA2B5F44CCD41C38BA1CBFB316B0CE30A682C46E13ED28A3723C11F7B
src/CircuitWeave.Orchestration/CpuWindowCheckpointCodec.cs 7D9DD301BDAE33FB0F731E03F8F62A5125142493B271603F2CE98BD35AFB7C51
src/CircuitWeave.Orchestration/CpuWindowCheckpointReader.cs EA6DB7F15DC3ED2D9164B987B4BAC783775FA115F7B8B2D9C064F8475C3A700A
src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs 298FD1867E4B7ED909E056A115543547C51C05A7174716EEFDECCD1BEB306F31
```


Existing local commands (require matching Release outputs):

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg02-processop-canonical-sha
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-step-source-edge
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-snapshot-capability
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-admission-null-pins
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-prepared-identity-stage
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-source-id-collision
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg04-source-syntax-pins
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-oracle-bridge-refusal
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg03-wrap-self-overwrite
```

The executed local commands and their outcomes are recorded in the focused-run section below. Evidence stays limited to each named local SHA, source-edge, null-pin, bridge, self-overwrite, prepared-stage, snapshot, syntax-pin and collision vector. No command supplies the missing Host inputs, independent oracle or external join.

### Pool FG-05/06 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Semantic/runtime/FU profile and HWIR validator/codec/consumer. FG-05 needs an accepted same-AttemptId effectful stage and approved step.next-pc resource/capacity rows. FG-06 needs validator-owned v0.2 transition/read-enable/collision/initialization/NoChange rules, serializer/digest contract and consumer agreement.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs BADCE90203A9CCEAB52864FC736388239E71AEEB16B10D511A976843091E151C
src/CircuitWeave.HWIR/HardwareIrStructuralPreflight.cs 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56
src/CircuitWeave.HWIR/BankedRamDesignCodecV2.cs F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159
src/CircuitWeave.Frontend.Roslyn/Behavioral/AdmittedStepHwirMaterializer.cs 48BCA91531A1A9A6C1D80929D91328F545DE9D7E49883029E288E236817199AD
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindow.cs CC7DD5F68A3CEF584B5E50602BA7E400BBA8A54B856E0DA0CEB7A93975D90158
```


Existing local commands (require matching Release outputs):

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-06-sem-current
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-scheduler-diagnostic
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-schedule-guard-mutations
```

Existing HWIR smoke command:

```powershell
dotnet run --project tests/CircuitWeave.HWIR.Preflight.Smoke/CircuitWeave.HWIR.Preflight.Smoke.csproj -c Release --no-build --no-restore
```

The executed local semantic and guard-mutation commands passed. The scheduler diagnostic command failed its assertion because the fixture lacks exactly one approved step.next-pc resource row and production returned that refusal first. Keep approved resource-row acceptance and the banked-RAM v0.2 semantic contract NotRun. No synthesis, equivalence, runtime, RTL or qualification claim.

### Pool F00 · NotRun

Редактор Codex Core. HEAD 732119683cea9148eeb76f147ec76dc433c36e6e. Владелец: Core Export, HB reader, Studio Contracts reader, Host/Deployment. Need identical Core export bytes through both readers, independent AttemptId/OwnerId/CustodyId and canonical/path-to-SHA expectations, plus Host lease/retain link. Reader owners reported no shared runner.


Working-tree SHA-256 at HEAD 732119683cea9148eeb76f147ec76dc433c36e6e:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs 1FE2D370B77F00454D41317302CB9CF4F18EA22147D872E40E37BA4B414689C5
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs 66BF2D8ED4020E2AD1929F87D89D496C894F4A6B226956D91B697B479E8115E9
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 2E8D8FE5DE08BDE373DB68C6C61852B1F6AC05057382648E942F8BD0792C9A4A
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindow.cs CC7DD5F68A3CEF584B5E50602BA7E400BBA8A54B856E0DA0CEB7A93975D90158
src/CircuitWeave.Orchestration/CpuWindowCheckpointCodec.cs 7D9DD301BDAE33FB0F731E03F8F62A5125142493B271603F2CE98BD35AFB7C51
src/CircuitWeave.Orchestration/CpuWindowCheckpointReader.cs EA6DB7F15DC3ED2D9164B987B4BAC783775FA115F7B8B2D9C064F8475C3A700A
```

Exact cross-reader command unavailable. Existing local commands below exercise source binding and typed reader refusals only. The reader-guard command failed before body refusal because the fixture has placeholder BIR bytes. The call-edge command failed on the duplicate ProcessOp path because dispatch returned `UnsupportedBody` before the expected pin refusal.


Existing local commands (require matching Release outputs):

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg-nop-reader-input-guards
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg-nop-call-edge-source-pins
```

The earlier local fixture returned FG03-NOP-BIR-PIN before the expected body refusal because it used placeholder BIR bytes. Recheck the fixture before interpreting this command. Cross-reader bytes, Host custody, publication, runtime and qualification remain NotRun. Studio WinUI excluded.

### Executed focused command batch · HEAD 732119683cea9148eeb76f147ec76dc433c36e6e

Редактор Codex Test. Existing commands ran after the CWINT06 Release output was refreshed with `--no-restore`. No test sources were changed. The project graph did not include CircuitWeave.Studio.WinUI. The CWINT06 runner was `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/bin/Release/net11.0/CircuitWeave.CWINT06.PublicFrontend.Tests.dll`, SHA-256 `7EEF0B9C1BE3A935C47B37B4AE49C7E43ECA8DEA0F1788D3CC24B5894A6420D1`. Referenced local artifacts were Frontend.Roslyn `D976E2A5774110297E383CD9F21D5F80DF962FF816F45EDBD39FBA2EE71A0547`, Orchestration `4D42944B69801CA21CFC6D2F783B4815FDB546BAB8DD39A3E0287C8D335AE1A1`, and Verification `46B4A978655DE6CFA7E81F2080AA8D4762C2E5A9736B6D1129609AFF1DADA6BD`.

Test source pins were `Program.cs` `4CB61CBBEA674B33A4544AAA4EBBC1189D2F23481D7404F71D85E5B84201B6CD`, `Fg03StepSourceEdgeChecks.cs` `5B491AC3895624C492082A7E69A3AB28C27F9C589CCB9FDBC1C19A102E18636C`, `Fg04SourceSyntaxPinChecks.cs` `1308BC8C28DD80242F9D434F57F5FDFCE53C18433FA66C3233CD69EA99810A95`, `Fg05_06SemCurrentChecks.cs` `58743CFCA20DEA9A09DCEBE2A8BF34618BDDA70F8404118CDB034D1DFF012C34`, `FgNopCallEdgeChecks.cs` `7D81264C6B6F8C4E213CF1ED57116301F8F867806B3E985600B3959A11138633`, `FgNopReaderGuardChecks.cs` `40FBA8FFB28A964FCAE0EFD2225F2989B948AC85E502B356DEA8D2D1F6D998A5`, `PackedHelperAliasChecks.cs` `C939E1F4BB597C1B5F94D8B92DB2559CB598CF214321344C0A93F492D8FA4CA5`, and `Sem1ConditionalHelperChecks.cs` `F73C2EC1B426F091899F3D1FDA4F987C2A559A82988A85072181BD6C223D065F`.

The local production inputs present when this runner was built included `ProcessOpSourceBinding.cs` SHA-256 `E50A16DBCEE406D5E16C74EAF528A81F36168C2DB7F783D62C8324F7AA879C02`, `BehavioralScalarExpressionLowerer.cs` `4EEF3A20D762DD824EA57067FACB3AEB6FAA02A1B71E19D93C2BDE6310D5956C`, `OwnedConstantLookup.cs` `6016FB81C59667A56751B38FBA787F67788A54AC9AAE848AC3328217FB277181`, `OwnedConstantLookup.FreshBoundedArray.cs` `F14B25EAED2FD7B92494C5E51C3AE38F2E102A515F5505D1D24601611E5FC327`, and `RoslynScalarOperationFacts.cs` `EC85289594BDFD346CCC74B7751B63EB3DE8F59B3B62DB4D328D28DA06FFA82F`.

The final runner refresh command was `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-restore -- --packed-helper-alias`. It exited 0 and printed `Packed helper alias/effect checks PASS`.

The selected project graph walk inspected 12 projects and 27 `ProjectReference` edges. It found no WinUI edge.

CWINT06 command prefix for the flags below was `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore --`.

| Flag | Result | Evidence boundary |
|---|---|---|
| `--fg02-processop-canonical-sha` | Pass | Local 1,254,114-byte checkpoint and canonical SHA only. Approval is not established. |
| `--fg03-step-source-edge` | Pass | Actual sample source edge and mutation refusal only. |
| `--fg04-admission-null-pins` | Pass | Six local null-pin refusals only. |
| `--fg03-oracle-bridge-refusal` | Pass | Supplied local expectation bridge and typed refusal vectors. No independent oracle approval. |
| `--fg03-wrap-self-overwrite` | Pass | Local sample and pre-cancel only. No mid-operation cancellation seam or independent CPU oracle. |
| `--fg04-prepared-identity-stage` | Pass | Local sample with four effects. No Host custody. |
| `--fg03-snapshot-capability` | Pass | Local same-attempt bridge and refusal. Snapshot provider unavailable and no independent CPU oracle. |
| `--fg04-source-id-collision` | Pass | Cross-path collision reproduced and per-path syntax pins distinguish it. Consumer admission was not exercised. |
| `--fg04-source-syntax-pins` | Pass | Per-path source syntax pins only. |
| `--fg05-schedule-guard-mutations` | Pass | Valid local stage and six refusal mutations. No schedule candidate asserted. |
| `--fg05-06-sem-current` | Pass | Local SEM1/SEM2 candidate behavior only. No independent approval or receipt. |
| `--packed-helper-alias` | Pass | Packed helper alias/effect checks only. |
| `--sem1-conditional-helpers` | Pass | SEM1 conditional receiver, RAM alias/disjoint and count boundaries only. |
| `--fg05-scheduler-diagnostic` | Fail | Fixture lacks exactly one approved `step.next-pc` resource row. It returned that refusal before the intended diagnostic assertion. |
| `--fg-nop-call-edge-source-pins` | Fail | Duplicate ProcessOp path vector received `UnsupportedBody` before the expected ambiguous source-pin refusal. |
| `--fg-nop-reader-input-guards` | Fail | Placeholder BIR was rejected as `FG03-NOP-BIR-PIN` before the expected NOP-body refusal. |

The independent HWIR smoke command `dotnet run --project tests/CircuitWeave.HWIR.Preflight.Smoke/CircuitWeave.HWIR.Preflight.Smoke.csproj -c Release --no-restore` exited 0 at HEAD `28c9e88984a7c974bde286de40767dcba210f2bb`. Its output reported source-linked image reader checks, v0.2 codec syntax/refusal checks and structural preflight smoke. It explicitly did not validate semantic acceptance, HWIR, synthesis or equivalence. The build printed `CS0436` duplicate `HwCanonicalException` and `CS1591` documentation warnings. Its runner DLL SHA-256 was `4589B7C881912FC4DC0DDD26062E34007EC91E928D91D1803F26565CC16A3F88`, and smoke `Program.cs` SHA-256 was `703B5903AF88C3657779FC107850C0D4DB68DE78AFF587D9EA08E913701819AF`. The later HEADs through `732119683cea9148eeb76f147ec76dc433c36e6e` did not change HWIR smoke sources.

These are local focused results. The C3–C6 full expected BIR/refusal vectors, Host same-AttemptId inputs, approved resource rows, banked-RAM v0.2 semantic agreement, and F00 same-byte cross-reader run remain NotRun.
## C34 · Synthetic/NotRun

Редактор Turn 2 · Core working diff от HEAD 73de4af · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c34). Проверки не запускались.

- [ ] Проверить int x; case 0: if(p) { int t=10; x=t; break; } else { int u=20; x=u; break; } default: return -1; после switch return x+1. Ожидать 11/21 для true/false и -1 для default. Проверить первое присваивание x на обоих путях, отсутствие t/u вне ветвей, SSA и отсутствие фиктивного снимка хвоста.
- [ ] Проверить рекурсивный terminal if с break в обеих ветвях и вложенным if, точный ExitLabel. Для смешанного terminal return/break без явного финального выхода ожидать отказ. Проверить отказ при операторах после полностью завершающего nested if или дополнительном break после него.
- [ ] Повторить C32/C33 векторы и C29 Route/C30 Choose с int x;. Сравнить повторную проекцию checkpoint и канонические байты. Отдельно оценить изменение digest от новых условий достижения.

## C35 · Synthetic/NotRun

Редактор Turn 2 · Core working diff от HEAD 73de4af · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c35). Проверки не запускались.

- [ ] Проверить int x; case 0: if(p) return 7; else { x=10; break; } default: return -1; после switch return x+1. Ожидать 7/11/-1. Повторить с обратной полярностью. Первое присваивание x доступно только на break-пути.
- [ ] Проверить ранний if(q) return 5; перед терминальным if(p) return 7; else { x=10; break; }. При q=true ожидать 5 независимо от p; при q=false — 7 или 11. Проверить default, который возвращает значение и не участвует в SSA общего хвоста.
- [ ] Проверить полностью возвращающий switch с default: case 0: if(p) return 1; else return 2; default: return 3; без общего хвоста. Ожидать 1/2/3. Проверить вложенный terminal if и обе полярности смешанного выхода.
- [ ] Проверить отказ при неполном terminal if, чужом ExitLabel, goto case, неверном типе или нетотальном return, превышении бюджета и коде после полного выхода. Повторить C32–C34 и сравнить канонические байты checkpoint.
- [ ] Проверить полностью возвращающий default с вложенным if и без общего хвоста. Отдельно проверить case с первым присваиванием x перед break и default, который возвращает по обеим ветвям. Только case передаёт x общему хвосту.
- [ ] Проверить возврат после локальных обновлений в ветви, например if(p) { int t=a+1; return t*2; } else { x=a; break; }. Повторить с return в false-ветви и с ранним return перед терминальным if.

## C36 · Synthetic/NotRun

Редактор Turn 2 · Core working diff от HEAD b7bf4e3 поверх C32–C35 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c36). Проверки не запускались.

- [ ] Проверить x=1 и блок с int t=10 перед if(p). При p=true присвоить x=t и выполнить break, при p=false присвоить x=t+1. После блока выполнить x++ и вернуть x. Ожидать 10/12. Проверить обе полярности и версии на break и продолжающемся пути.
- [ ] Проверить последовательные блоки с отдельными int t=10 и int t=20. В первом при p=true присвоить x=t и выполнить break, иначе x=t+1. Во втором выполнить x+=t, затем завершить switch. Для x=1 ожидать 10/31. Проверить изоляцию имён и вложенный блок с собственной локальной переменной.
- [ ] Проверить терминальный блок case 0 с int t=10 и if(p) return t; else { x=t+1; break; }. При default return -1 и общем return x+1 ожидать 10/12/-1. Проверить вложенный вариант, ранний return перед блоком и отсутствие утечки t.
- [ ] Проверить предел глубины при вложенных блоках и расход одного шага на блок без накопления глубины между соседями. Проверить отказ при коде после блока, закрывающего все пути, лишнем break и чужом ExitLabel. Повторить C32–C35 и сравнить канонические байты checkpoint.

## C37 · Synthetic/NotRun

Редактор Turn 2 · Core working diff от HEAD 47d8713 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c37). Проверки не запускались.

- [ ] Проверить пример [Ф01](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c37) с x=1, внутренними case 0 и 1 и без default. Ожидать 7/12 для case 0 при p=true/false, 22 для case 1, 3 для unmatched и -1 для внешнего default. Внутренний break продолжает внешнюю секцию, внешний break ведёт к общему хвосту.
- [ ] Проверить первое присваивание x только на break-путях внутреннего switch при возвращающем default. Проверить SSA, ветви без присваивания на return-пути и отсутствие фиктивного снимка.
- [ ] Проверить перекрывающиеся метки с чистым when, default в середине и совпадение явной метки с общей default секцией. Первый совпавший case определяет возврат и достижимость внешнего хвоста.
- [ ] Проверить полностью возвращающий внутренний switch с default в конце внешней секции. Повторить без default и ожидать отказ при отсутствии обязательного продолжения. Проверить чужой ExitLabel, goto case, глубину и общий бюджет шагов.
- [ ] Повторить C32–C36 и сравнить канонические байты checkpoint и порядок результатов. Build, runtime и qualification остаются неподтверждёнными.
- [ ] Проверить вложенный switch внутри if(p): при y=1 вернуть 1, иначе выполнить внутренний break. После if выполнить x++ и внешний break. При x=1 и общем return x+1 ожидать 1 для p и y=1, во всех продолжающихся случаях 3. При p=false внутренний switch не влияет на результат.
- [ ] Проверить общую секцию case/default внутреннего switch и пересекающиеся метки с чистым when. Проверить приоритет первого совпадения при return до внутреннего break и повторить с переставленными default и явной меткой.

## C38 · Synthetic/NotRun

Редактор Turn 2 · Core working diff от HEAD 47d8713 · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c38). Проверки не запускались.

- [ ] Проверить [пример Ф01](roadmap/CWFunctionalGapPlan/01-identity-calls.md#c38). Для p=true, y=0 ожидать q ? 7 : 11, для y=1 — 21, для unmatched без default — 2. Для p=false и x=30 ожидать 31 независимо от y. Проверить вариант без else и с default return, включая отсутствие влияния невыполненной ветви.
- [ ] Проверить int x; с первым присваиванием только на продолжающемся пути, возвратом в другом пути и присваиванием в else. Проверить полное возвращение switch с default, вложенный return перед switch и приоритет раннего return внутри case до break.
- [ ] Проверить оба расположения switch в true/false ветвях обычного if, последовательные частичные выходы и один общий хвост. Проверить перекрывающиеся метки и общую секцию case/default. Повторить как корень и подставляемый helper.
- [ ] Проверить отказ при недопустимом типе return, отсутствии обязательного продолжения и превышении общих бюджетов. Повторить C32–C37 и сравнить канонические байты checkpoint.

## C39 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c39). Проверки не запускались.

- [ ] Проверить unchecked Int32: 0x7fffffff + 1, 0 - 1, 0xffffffff + 1 в соответствующей unchecked форме. Проверить перенос через несколько битов и заём, включая индекс на границе массива.
- [ ] Проверить локальные += и -= с чистым RHS, вложенные +, -, &, |, ^ и объединение масок на ветвях и обратном ребре. Проверить консервативность при неизвестном операнде.
- [ ] Проверить RHS с вызовом, присваиванием или изменением локала, прямые ref/out аргументы, последующее присваивание тому же локалу в другом аргументе вызова, checked и пользовательские операторы. Убедиться, что неподдержанная форма не сохраняет устаревшую точную маску.
- [ ] Повторить прежние индексные формы и проверить отсутствие ложного доказательства границ после смены значения. Runtime и qualification остаются неподтверждёнными.

## C40 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c40). Проверки не запускались.

- [ ] Проверить <<, >> и >>> для отрицательных значений, количества 0, 31, 32, 33 и -1. Сравнить прямой индекс массива и индекс через локальную переменную при count=-1, 32, 33 и неизвестных младших битах. Проверить compound updates и границы массива после сдвига.
- [ ] Проверить неизвестное количество с ограниченными младшими битами и объединение возможных результатов. Проверить продвижения byte, ushort, char и signed типов.
- [ ] Проверить изменение RHS и ref/out после сдвига, checked и пользовательские операторы. Убедиться в консервативном отказе для неподдержанных форм.

## C41 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c41). Проверки не запускались.

- [ ] В обычном if проверить вложенный блок с локальной t, присваиванием внешней x и ранним return по q. Общий хвост читает x только на продолжающемся пути. Повторить для обеих полярностей if.
- [ ] Проверить соседние блоки с одинаковым именем t, вложенные блоки и первое присваивание x на продолжающихся путях. Проверить partial switch внутри блока и сохранение порядка ранних выходов.
- [ ] Проверить отказ для безусловного return в частичном блоке, превышения глубины и бюджета; терминальные return-ветви проверить через существующий маршрут. Повторить с helper и checkpoint.

## C43 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c43). Проверки не запускались.

- [ ] В local conditional проверить два соседних блока с одинаковым именем private local, разными значениями внешнего x и merge после условия. Изменение одной ветви не должно утечь в другую.
- [ ] Проверить вложенный блок на каждой ветви и несколько уровней блоков с ограничением глубины и расходом шага на каждый scope.
- [ ] Проверить fully returning if arm с final nested block, который возвращает prefix local после локальных обновлений. Проверить отсутствие утечки private local.
- [ ] Повторить как source scalar builder и substituted helper. Сравнить SSA версии и checkpoint, отметить root без отдельного триггера как вне нового покрытия. Runtime и qualification не подтверждены.

## C42 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c42). Проверки не запускались.

- [ ] Проверить (int)(byte)input с полным extent 256 и (int)(sbyte)input с возможной полной sign-extension маской. Проверить обрезание при store в byte/sbyte/short/ushort/char и signed extension при чтении.
- [ ] Проверить uint → int с возможным старшим битом, signed/unsigned константы и unchecked cast шириной до 32 бит. Checked conversion не должна получать узкую маску.
- [ ] Проверить compound +/- только при одинаковом типе target/update/RHS и identity in/out. Проверить compound shifts с integral RHS count и identity in/out, включая uint >>. Узкий promoted compound +/- должен оставаться неизвестным.
- [ ] Проверить ветвевые merges, циклы, RHS side effects и ref/out invalidation для узких типов. Сравнить прямые casts и локальные typed stores. Build/runtime/qualification не подтверждены.

## C44 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c44). Проверки не запускались.

- [ ] Проверить narrow += и -= с promotion к Int32, перенос через границу хранения, truncation при записи и signed extension при чтении.
- [ ] Проверить &=, |=, ^= и <<=, >>=, >>>= для narrow locals с чистым RHS. Проверить shift count masking, signed/unsigned поведение и >>>= после promotion signed narrow к Int32. Проверить unsigned byte и signed narrow после truncate.
- [ ] Проверить умножение и RHS с вызовом/изменением локала. Убедиться, что для неподдержанных форм остаётся только type-width bound без точного переноса. Проверить прямой memory index и index через локальную переменную.

## C45 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c45). Проверки не запускались.

- [ ] Проверить standalone block { if (p) return 7; } return 9; и подтверждение, что empty continuing tail блока передаёт общий suffix.
- [ ] Проверить scoped locals и first assignment внешней переменной только на продолжающемся пути; private locals не должны выходить из блока.
- [ ] Проверить consecutive standalone returning blocks, early return приоритет, а также порядок Prefix, AfterBranch, AfterBlock и единственный общий suffix.
- [ ] Повторить в source scalar builder и substituted helper. Сравнить SSA версии и checkpoint. Runtime и qualification не подтверждены.

## C47 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c47). Проверки не запускались.

- [ ] На одной pinned input compilation пройти обычный root candidate route BuildPureAssignmentCfgCore. Сравнить candidate checkpoint с прежним результатом.
- [ ] Проверить непустые block operations, pure scalar declarations/assignments, join и прямой return в reachable DAG в пределах 64 CFG blocks и 128 edges. Проверить typed refusal для недопустимой операции или выхода за пределы.
- [ ] Зафиксировать только source route/checkpoint результат. Не трактовать его как execution, runtime или qualification evidence.

## C46 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c46). Проверки не запускались.

- [ ] Проверить ((i & 7) * 3) и ожидать максимум 21, extent до 32; проверить ((i & 7) * 4) с possible mask не выше бита 28 и сохранением нулевого результата.
- [ ] Проверить unchecked Int32/UInt32 same-type *, identity *= и promoted narrow *= для byte/sbyte. Проверить truncate/sign extension при narrow storage.
- [ ] Проверить отрицательные signed operands, wrap, ноль, неизвестные operands, pure/effectful RHS и превышение 32×32 operation budget и расход бюджета анализа на каждую строку. Unsupported cases не должны получать узкий product bound.
- [ ] Проверить прямой memory index и индекс через local. Сборка, runtime и qualification не подтверждены.

## C48 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c48).

- [ ] Проверить `int i = pick ? (x & 3) : (y & 7); memory[i]` при единственном CaptureId в том же CFG block и ожидаемой маске, а также межблочное определение и два определения CaptureId на CFG join. Проверить отсутствующее определение, инициализацию capture и индекс с captured array receiver.
- [ ] Проверить ref/out, mutation, lambda/delegate и unsupported capture. Они должны сохранить unknown или fail closed. Сравнить прежние direct index vectors и checkpoint.

## C49 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c49).

- [ ] Проверить capture definition collected in pre-pass, same block, dominating predecessor, one branch only, and both branch definitions with same/different CaptureId. Read after CFG join must remain unknown unless definition dominates.
- [ ] Проверить nested ternary masks, missing definition, ambiguous definitions, ref/out and lambda/delegate refusal. Compare C48 same-block vectors and existing bounds/span checks.

- [ ] Проверить недостижимый CFG block с capture use. Он не должен получить definition из другого блока через dominator set.

## C52 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c52).

- [ ] Проверить capture index до и после ref/out вызова, alias write through helper, and no-ref invocation. Capture refinement must be absent after alias write.
- [ ] Повторить C49/C50 dominance vectors and existing direct index bounds.

## C53 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c53).

- [ ] Проверить capture index до и после ref/out write, alias write на sibling path, and independent CaptureId. Read after dominating alias write must be unknown, sibling-path read may retain its own capture.
- [ ] Проверить same-block ordering, CFG join, repeated capture definitions and existing C49/C50 vectors.

## C54 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c54).

- [ ] Проверить capture read before/after ref/out in the same block, alias write in a dominating predecessor, and sibling-path write. Сравнить C53 behavior.
- [ ] Повторить missing/ambiguous capture, nested ternary and lambda/delegate refusal vectors.

## C55 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c55). Проверки не запускались.

- [ ] Проверить capture definition в родительской области и read во вложенной области, а также definition во вложенной области с read после выхода. Ожидать refinement только для первого случая.
- [ ] Повторить C49–C54 vectors с nested regions, early return, loop body и ref/out alias write. Проверить сохранение dominance, uniqueness и fail-closed поведения.
- [ ] Сверить direct index, local index, captured array receiver и unsupported lambda/delegate forms. Runtime и qualification не подтверждены.

## C56 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c56). Проверки не запускались.

- [ ] Проверить два последовательных FlowCapture с одним CaptureId и read после второй definition. Ожидать маску второй definition.
- [ ] Проверить definitions на sibling branches с read после join. Ожидать unknown при отсутствии одной latest-dominating definition.
- [ ] Повторить C49–C55 vectors для same-block ordering, loops, nested regions, ref/out alias write и capture array receiver. Runtime и qualification не подтверждены.

## C57 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c57). Проверки не запускались.

- [ ] Проверить pure `p && q` и `p || q` в root CFG, owned helper и transaction caller. Сравнить typed Select и Boolean truth table.
- [ ] Проверить вложенные pure short-circuit expressions, switch/pattern leaves, parenthesized forms и constant operands.
- [ ] Проверить refusal для overloaded, lifted, effectful, field/property, memory, ref/out и unsupported operands. Runtime, HWIR и qualification не подтверждены.

## C58 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c58). Проверки не запускались.

- [ ] Проверить `x / 1`, `x % 1` и `x % -1` для int, uint, long и ulong с локальным, параметровым и constant dividend.
- [ ] Проверить отказ для `x / 0`, `x % 0`, `x / -1` для signed types, variable divisor, checked/lifted forms, user-defined operators и narrow implicit promotions.
- [ ] Повторить root CFG, owned helper, transaction expression и conditional Total/preflight vectors. Runtime, HWIR и qualification не подтверждены.

## C59 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c59). Проверки не запускались.

- [ ] Проверить `x /= 1`, `x %= 1` и signed `x %= -1` в root CFG и shared local update для int, uint, long и ulong.
- [ ] Проверить SSA value после identity update, typed zero после remainder, повторные updates и nested lexical scopes.
- [ ] Проверить refusal для property/state target, zero/variable divisor, checked/lifted, non-identity conversion, ref local и unsupported type. Runtime, HWIR и qualification не подтверждены.

## C60 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c60). Проверки не запускались.

- [ ] Проверить checked `x + 0`, `x - 0`, `x * 1`, `x * 0`, `x & 0`, `x | 0`, `x ^ 0` для signed и unsigned exact integer widths.
- [ ] Проверить identity и typed-zero BIR в root CFG, helper expansion, transaction expression и nested conditional.
- [ ] Проверить refusal для checked overflow-capable constants, variable RHS, width-changing promotion, lifted and user-defined operators. Runtime, HWIR и qualification не подтверждены.

## C61 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c61). Проверки не запускались.

- [ ] Проверить checked local `+= 0`, `-= 0`, `*= 1`, `*= 0`, `&= 0`, `|= 0`, `^= 0` в root CFG, conditional planner и nested scope.
- [ ] Сверить прежнюю SSA value для identity cases и typed zero для multiply/AND zero cases.
- [ ] Проверить refusal для property/state targets, variable RHS, overflow-capable constants, non-identity conversion, lifted and user-defined operators. Runtime, HWIR и qualification не подтверждены.

## C62 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c62). Проверки не запускались.

- [ ] Проверить checked `x / 1`, `x % 1`, `x % -1`, `/= 1`, `%= 1`, `%= -1` для signed и unsigned exact integer types.
- [ ] Проверить identity SSA, typed zero, root/helper/CFG/conditional routes и repeated local updates.
- [ ] Проверить refusal для `x / -1`, zero/variable divisor, non-exact conversion, lifted, overloaded, property/state and non-local targets. Runtime, HWIR и qualification не подтверждены.

## C63 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c63). Проверки не запускались.

- [ ] Проверить checked unary `+x` и `~x` для signed и unsigned exact integer widths в root, helper, CFG и nested conditional routes.
- [ ] Сверить identity operand и OnesComplement BIR opcode.
- [ ] Проверить refusal для checked unary minus, lifted, user-defined, boolean and width-changing forms. Runtime, HWIR и qualification не подтверждены.

## C64 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c64). Проверки не запускались.

- [ ] Проверить ordinary `<<`, `>>`, `>>>` для int, uint, long и ulong с count 0, 1, 31, 32, 63 и неизвестным локальным count.
- [ ] Сверить signed `>>>` reinterpret, shift opcode, count operand type и BIR result type с compound shift vectors.
- [ ] Проверить refusal для checked/lifted/user-defined shifts, narrow left operands, non-Int32 count, Boolean и unsupported operands. Runtime, HWIR и qualification не подтверждены.

## C65 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c65). Проверки не запускались.

- [ ] Проверить memory access traversal с ordinary `<<`, `>>`, `>>>` index expressions и сравнить с direct scalar lowering.
- [ ] Проверить `>>>` through `RoslynMemoryAccessAnalysis` before bounds/alias analysis, включая signed reinterpret semantics.
- [ ] Проверить refusal parity для checked, lifted, overloaded, wrong-count and unsupported-width shifts. Runtime, HWIR и qualification не подтверждены.

## C66 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c66). Проверки не запускались.

- [ ] Проверить checked unary `+x` и `~x` в memory index traversal и сравнить с ordinary scalar route.
- [ ] Проверить refusal для checked unary minus, lifted, overloaded, Boolean and unsupported operands.
- [ ] Сверить existing bounds/alias/span admission after unary traversal. Runtime, HWIR и qualification не подтверждены.

## C67 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c67). Проверки не запускались.

- [ ] Проверить memory index `+x` и `~x` для int/uint and narrow-to-Int32 conversions, включая checked `+`/`~`.
- [ ] Сверить possible-bit masks, complement normalization, array bounds and alias/span gates with C63/C66 vectors.
- [ ] Проверить refusal для unary minus, lifted, overloaded, Boolean and unsupported forms. Runtime, HWIR и qualification не подтверждены.

## C68 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c68). Проверки не запускались.

- [ ] Проверить checked index identities `x + 0`, `x - 0`, `x * 1`, `x * 0`, `x & 0`, `x / 1`, `x % 1`, `x % -1` и ожидаемые masks.
- [ ] Сверить direct index, local index, capture index, bounds and alias/span gates with C60–C67 vectors.
- [ ] Проверить unknown divisor, `x / -1`, checked overflow-capable constants, lifted and overloaded forms remain unknown. Runtime, HWIR и qualification не подтверждены.

## C69 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c69). Проверки не запускались.

- [ ] Проверить checked compound index updates `+=0`, `-=0`, `*=1`, `*=0`, `&=0`, `/=1`, `%=1`, `%= -1` и expected pre/post masks.
- [ ] Сверить local, capture and direct array-index routes with C60–C68 vectors.
- [ ] Проверить unknown/overflow-capable constants, lifted, overloaded and non-local targets remain unknown. Runtime, HWIR и qualification не подтверждены.

## C70 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c70). Проверки не запускались.

- [ ] Проверить safe checked widening, narrowing and signed/unsigned conversions in memory indices with expected masks.
- [ ] Проверить refusal for checked overflow-capable conversions, user-defined, lifted, Boolean and unsupported conversions.
- [ ] Сверить direct, local and capture index paths with C42/C68/C69 vectors. Runtime, HWIR и qualification не подтверждены.

## C71 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c71). Проверки не запускались.

- [ ] Проверить safe checked conversion through memory traversal and compare with C70 masks.
- [ ] Проверить lifted, user-defined and unsupported conversion refusal before bounds/alias/span checks.
- [ ] Повторить direct/local/capture index vectors. Runtime, HWIR и qualification не подтверждены.

## C72 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c72). Проверки не запускались.

- [ ] Проверить lifted conversion отказ через scalar lowerer, preflight, memory analysis and helper routes.
- [ ] Повторить safe checked conversion vectors and expected masks from C70/C71.
- [ ] Проверить user-defined, Boolean and unsupported conversion refusal. Runtime, HWIR и qualification не подтверждены.

## C73 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c73). Проверки не запускались.

- [ ] Проверить lifted identity conversion refusal in scalar lowerer, preflight, helper, memory and transaction routes.
- [ ] Повторить C70–C72 safe checked conversion vectors and expected refusals.
- [ ] Проверить user-defined, Boolean and unsupported conversion cases. Runtime, HWIR и qualification не подтверждены.

## C74 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c74). Проверки не запускались.

- [ ] Проверить lifted identity wrappers in masked address and pure int expression traversal.
- [ ] Повторить C71–C73 conversion refusal vectors through bounds, alias and span helpers.
- [ ] Проверить safe non-lifted identity and checked numeric conversions remain admitted where approved. Runtime, HWIR и qualification не подтверждены.

## C75 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c75). Проверки не запускались.

- [ ] Проверить wrapped ushort address constants, variable wrappers and implicit widening through bounds extraction.
- [ ] Проверить lifted, user-defined and unsupported numeric wrappers refuse before range admission.
- [ ] Повторить C71–C74 conversion vectors. Runtime, HWIR и qualification не подтверждены.

## C76 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c76). Проверки не запускались.

- [ ] Проверить lifted identity wrappers in scalar CFG return and multi-result tuple return builders.
- [ ] Повторить C73–C75 conversion refusal vectors through return shape and type gates.
- [ ] Проверить non-lifted identity wrappers remain unwrapped as before. Runtime, HWIR и qualification не подтверждены.

## C77 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c77). Проверки не запускались.

- [ ] Проверить lifted identity wrappers in pure Boolean predicates and constant-table upper bounds.
- [ ] Повторить C73–C76 conversion refusal vectors across helper facts and lookup admission.
- [ ] Проверить non-lifted identities remain admitted. Runtime, HWIR и qualification не подтверждены.

## C78 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c78). Проверки не запускались.

- [ ] Проверить lifted conversion refusal in transaction induction, range, storage identity and span views.
- [ ] Повторить C72–C77 conversion vectors through transaction callers.
- [ ] Проверить non-lifted implicit and identity wrappers remain admitted. Runtime, HWIR и qualification не подтверждены.

## C79 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c79). Проверки не запускались.

- [ ] Проверить lifted address conversion refusal in Step and ProcessOp source-edge binding.
- [ ] Повторить C72–C78 conversion vectors through source-binding paths.
- [ ] Проверить existing non-lifted STA and ProcessOp edges remain recognized. Runtime, HWIR и qualification не подтверждены.

## C80 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c80). Проверки не запускались.

- [ ] Проверить lifted implicit tuple conversion refusal and non-lifted tuple substitution.
- [ ] Проверить lifted numeric conversion refusal in constant-table shape filters.
- [ ] Повторить C72–C79 conversion vectors through tuple and lookup paths. Runtime, HWIR и qualification не подтверждены.

## C81 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c81). Проверки не запускались.

- [ ] Проверить lifted conversion refusal in ScalarWord ALU evidence for base, wide, shift and compare shapes.
- [ ] Повторить C72–C80 conversion vectors through evidence reader.
- [ ] Проверить existing non-lifted opcode evidence remains matched. Runtime, HWIR и qualification не подтверждены.

## C82 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c82). Проверки не запускались.

- [ ] Проверить lifted unary `!` refusal in CFG and short-circuit Boolean admission.
- [ ] Проверить lifted unary lookup shape refusal and non-lifted behavior.
- [ ] Повторить C72–C81 conversion/unary vectors. Runtime, HWIR и qualification не подтверждены.

## C83 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c83). Проверки не запускались.

- [ ] Проверить lifted, overloaded and checked unary `!` refusal in CFG start matching.
- [ ] Повторить C82 Boolean admission vectors through CFG shape recognition.
- [ ] Проверить non-lifted built-in unary `!` remains recognized. Runtime, HWIR и qualification не подтверждены.

## C84 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c84). Проверки не запускались.

- [ ] Проверить lifted short-circuit `&&`/`||` refusal in CFG and bounded Boolean shape admission.
- [ ] Повторить C82/C83 Boolean vectors and non-lifted built-in positive shapes.
- [ ] Проверить overloaded and checked short-circuit refusal. Runtime, HWIR и qualification не подтверждены.

## C85 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c85). Проверки не запускались.

- [ ] Проверить lifted unary `!` refusal in memory consumer traversal.
- [ ] Повторить C82–C84 unary and Boolean vectors through bounds/alias/span analysis.
- [ ] Проверить non-lifted built-in unary forms remain admitted. Runtime, HWIR и qualification не подтверждены.

## C86 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c86). Проверки не запускались.

- [ ] Проверить lifted, overloaded and checked `&&`/`||` refusal in FindStart recursion.
- [ ] Повторить C84/C85 Boolean and memory vectors through CFG start selection.
- [ ] Проверить non-lifted built-in short-circuit branch selection remains recognized. Runtime, HWIR и qualification не подтверждены.

## C87 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c87). Проверки не запускались.

- [ ] Проверить lifted comparison leaf refusal in bounded Boolean admission.
- [ ] Проверить lifted binary parent refusal in constant lookup analysis.
- [ ] Повторить C82–C86 Boolean and lookup vectors. Runtime, HWIR и qualification не подтверждены.

## C88 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c88). Проверки не запускались.

- [ ] Проверить lifted low-word and sign-extension conversion refusal in guarded division/remainder facts.
- [ ] Повторить C72–C87 conversion vectors through guarded arithmetic recognition.
- [ ] Проверить non-lifted guarded division/remainder shapes remain recognized. Runtime, HWIR и qualification не подтверждены.

## C89 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c89). Проверки не запускались.

- [ ] Проверить duplicate/negative/out-of-range argument ordinals in `BehavioralScalarIrValidator`.
- [ ] Проверить missing BIR Argument instruction for declared parameter refusal in HWIR materializer.
- [ ] Проверить missing or stale `OperationMeanings` entries and typed refusal for unsupported overflow/fault semantics. Runtime, RTL, Integrated и qualification не подтверждены.

C89 дополнение. CFG materialization vectors must include missing-argument and duplicate-ordinal refusals alongside expression-body checks. Runtime, RTL, Integrated and qualification remain unconfirmed.

C89 source-review follow-up. Core/FU проверил expression-body и CFG materializer routes, duplicate/range/type/completeness Argument gates и strict OperationMeanings. SourceReviewed, Synthetic/NotRun. Незакрытый вход — owner-approved HWIR profile/digest и runtime evidence.

## C90 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c90). Проверки не запускались.

- [ ] Проверить missing/negative Argument ordinal refusal through every `IsExecutableInstruction` consumer.
- [ ] Проверить Constant metadata with out-of-width bits and unexpected conversion metadata.
- [ ] Проверить non-Argument instructions carrying ArgumentOrdinal and non-Constant instructions carrying ConstantBits. Runtime, RTL, Integrated и qualification не подтверждены.

## C91 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c91). Проверки не запускались.

- [ ] Проверить noncanonical result type refusal in every `IsExecutableInstruction` consumer.
- [ ] Проверить noncanonical operand type refusal before HWIR and transaction materialization. Runtime, RTL, Integrated и qualification не подтверждены.

C90/C91 source-review follow-up. Core/FU подтвердил единый metadata и canonical-type gate во всех executable consumers. SourceReviewed, Synthetic/NotRun. Незакрытый вход — focused malformed-metadata и noncanonical-type vectors.

## C92 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c92). Проверки не запускались.

- [ ] Проверить catalog/emitter opcode coverage for executable scalar instructions.
- [ ] Проверить typed Divide refusal remains before HWIR materialization because of fault profile.
- [ ] Проверить explicit Argument/Constant/Copy/UnaryPlus dispatch and stale meaning behavior. Runtime, RTL, Integrated и qualification не подтверждены.

## C93 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c93). Проверки не запускались.

- [ ] Проверить unknown local index remains conservative after every predecessor join.
- [ ] Проверить compound and checked identity updates use pre-update target masks.
- [ ] Проверить path-sensitive alias refusal vectors. Runtime memory-index evidence, RTL, Integrated и qualification не подтверждены.

## C94 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c94). Проверки не запускались.

- [ ] Проверить checked built-in `<<`, `>>`, `>>>` expression lowering.
- [ ] Проверить checked compound shifts for 8/16/32/64-bit storage widths.
- [ ] Проверить user-defined and lifted checked shifts remain refused.
- [ ] Проверить checked shifts remain conservative in memory traversal. Runtime, RTL, Integrated и qualification не подтверждены.

## C95 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c95). Проверки не запускались.

- [ ] Проверить checked shift memory traversal and index mask propagation.
- [ ] Проверить checked compound shifts across supported storage widths.
- [ ] Проверить checked Add/Sub/Mul/bitwise remain refused in memory analysis. Runtime, RTL, Integrated и qualification не подтверждены.

## C96 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c96). Проверки не запускались.

- [ ] Проверить checked non-lifted shift direct HWIR lowering.
- [ ] Проверить lifted shifts refuse before direct emitter.
- [ ] Проверить direct Bounded HWIR route matches common scalar shift policy. Runtime, RTL, Integrated и qualification не подтверждены.

## C97 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c97). Проверки не запускались.

- [ ] Проверить lifted conversion refusal in direct Bounded HWIR lowering.
- [ ] Проверить lifted unary plus, bitwise, minus and logical-not refusal.
- [ ] Проверить direct/common parity for checked non-lifted shifts and lifted shift refusal. Runtime, RTL, Integrated и qualification не подтверждены.

## C98 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c98). Проверки не запускались.

- [ ] Проверить lifted binary refusal in common scalar lowering.
- [ ] Проверить lifted comparison/arithmetic/bitwise refusal in direct Bounded HWIR lowering.
- [ ] Проверить checked non-lifted shifts remain admitted through the dedicated masked route. Runtime, RTL, Integrated и qualification не подтверждены.

## C99 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c99). Проверки не запускались.

- [ ] Проверить lifted default conversion refusal.
- [ ] Проверить lifted general unary refusal.
- [ ] Проверить checked unary identity and checked shift dedicated routes remain admitted only under their safe gates. Runtime, RTL, Integrated и qualification не подтверждены.

## C100 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c100). Проверки не запускались.

- [ ] Проверить checked non-lifted compound shift target discovery in packed state.
- [ ] Проверить checked Add/Sub/Mul/bitwise target updates remain refused.
- [ ] Проверить standalone statement and exact local target requirements. Runtime, RTL, Integrated и qualification не подтверждены.

## C101 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c101). Проверки не запускались.

- [ ] Проверить valid unchecked by-value increment/decrement target discovery.
- [ ] Проверить checked, lifted and overloaded increment refusal before packed-state discovery.
- [ ] Проверить parity with `LowerLocalIncrement` and `PackedStateSsaBuilder`. Runtime, RTL, Integrated и qualification не подтверждены.

## C102 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c102). Проверки не запускались.

- [ ] Проверить nonexistent conversion refusal in direct Bounded HWIR lowering.
- [ ] Проверить valid built-in conversion still reaches its existing emitter route.
- [ ] Проверить checked, lifted, user-defined and operator-backed conversions remain refused. Runtime, RTL, Integrated и qualification не подтверждены.

## C103 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c103). Проверки не запускались.

- [ ] Проверить nonexistent/non-numeric conversion refusal through `TryGetBuiltInConversion` callers.
- [ ] Проверить valid numeric non-lifted conversions remain admitted in lowerer, lookup and memory analysis.
- [ ] Проверить lifted and user-defined conversions remain refused. Runtime, RTL, Integrated и qualification не подтверждены.

## C104 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c104). Проверки не запускались.

- [ ] Проверить lifted implicit integer literal narrowing refusal in scalar lowering.
- [ ] Проверить lifted implicit integer literal narrowing refusal in memory access analysis.
- [ ] Проверить valid non-lifted implicit literal narrowing remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C105 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c105). Проверки не запускались.

- [ ] Проверить lifted outer sign-extension conversion refusal in guarded division/remainder shapes.
- [ ] Проверить lifted inner sign-extension conversion refusal.
- [ ] Проверить valid non-lifted sign-extension wrappers remain admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C106 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c106). Проверки не запускались.

- [ ] Проверить lifted opcode-cast refusal at the initial scalar dispatch boundary.
- [ ] Проверить initial and inline lifted-conversion refusal parity. Runtime, RTL, Integrated и qualification не подтверждены.

## C107 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c107). Проверки не запускались.

- [ ] Проверить nonexistent opcode conversion refusal.
- [ ] Проверить valid enum opcode conversion remains admitted without numeric-only restriction.
- [ ] Проверить checked/lifted opcode conversion refusal. Runtime, RTL, Integrated и qualification не подтверждены.

## C108 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c108). Проверки не запускались.

- [ ] Проверить nonexistent tuple conversion refusal.
- [ ] Проверить lifted, checked, user-defined and operator-backed tuple conversion refusal.
- [ ] Проверить valid implicit built-in ValueTuple conversion remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C109 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c109). Проверки не запускались.

- [ ] Проверить nonexistent conversion refusal in scalar effect preflight.
- [ ] Проверить operator-backed conversion refusal before lowering.
- [ ] Проверить preflight parity with central/direct conversion gates. Runtime, RTL, Integrated и qualification не подтверждены.

## C110 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c110). Проверки не запускались.

- [ ] Проверить lifted default-value conversion cannot bypass preflight refusal.
- [ ] Проверить valid non-lifted default conversion remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C111 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c111). Проверки не запускались.

- [ ] Проверить lifted unary refusal in scalar effect preflight.
- [ ] Проверить checked unary identity remains admitted only through its safe helper. Runtime, RTL, Integrated и qualification не подтверждены.

## C112 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c112). Проверки не запускались.

- [ ] Проверить lifted equality/relational refusal in scalar effect preflight.
- [ ] Проверить lifted arithmetic/bitwise refusal.
- [ ] Проверить checked non-lifted shifts remain on the dedicated preflight route. Runtime, RTL, Integrated и qualification не подтверждены.

## C113 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c113). Проверки не запускались.

- [ ] Проверить lifted STA ProgramCounter `+= 3` refusal.
- [ ] Проверить operator-backed STA ProgramCounter update refusal.
- [ ] Проверить valid built-in unchecked UInt16 update remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C114 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c114). Проверки не запускались.

- [ ] Проверить nonexistent bank in/out conversion refusal.
- [ ] Проверить valid numeric byte bank updates remain admitted.
- [ ] Проверить malformed bank conversion cannot reach memory SSA projection. Runtime, RTL, Integrated и qualification не подтверждены.

## C115 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c115). Проверки не запускались.

- [ ] Проверить nonexistent wrapped-address conversion refusal.
- [ ] Проверить valid numeric widening and checked ushort address bounds remain admitted.
- [ ] Проверить malformed address conversions cannot influence memory bounds. Runtime, RTL, Integrated и qualification не подтверждены.

## C116 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c116). Проверки не запускались.

- [ ] Проверить nonexistent identity/numeric conversion refusal in memory index facts.
- [ ] Проверить malformed conversions cannot widen `PureIndexValue` or `Mask` results.
- [ ] Проверить valid existing conversions preserve index bounds. Runtime, RTL, Integrated и qualification не подтверждены.

## C117 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c117). Проверки не запускались.

- [ ] Проверить nonexistent ProcessOp address conversion refusal.
- [ ] Проверить valid non-lifted implicit numeric address conversion remains admitted.
- [ ] Проверить malformed address cannot reach pinned memory binding. Runtime, RTL, Integrated и qualification не подтверждены.

## C118 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c118). Проверки не запускались.

- [ ] Проверить nonexistent Step address conversion refusal.
- [ ] Проверить operator-backed and lifted address conversion refusal.
- [ ] Проверить valid existing non-lifted address conversion remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C119 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c119). Проверки не запускались.

- [ ] Проверить nonexistent transaction masked-bound conversion refusal.
- [ ] Проверить nonexistent formal-range conversion refusal.
- [ ] Проверить valid byte/sbyte implicit bounds remain admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C120 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c120). Проверки не запускались.

- [ ] Проверить nonexistent conversion refusal in generic memory traversal.
- [ ] Проверить valid existing identity/numeric/literal conversion remains traversable.
- [ ] Проверить malformed conversion cannot enter memory effect analysis. Runtime, RTL, Integrated и qualification не подтверждены.

## C121 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c121). Проверки не запускались.

- [ ] Проверить operator-backed wrapped address widening refusal.
- [ ] Проверить valid built-in UInt16→Int32 widening remains admitted.
- [ ] Проверить bounds proof excludes user-defined widening. Runtime, RTL, Integrated и qualification не подтверждены.

## C122 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c122). Проверки не запускались.

- [ ] Проверить nonexistent constant lookup conversion refusal.
- [ ] Проверить operator-backed/user-defined lookup conversion refusal.
- [ ] Проверить valid built-in numeric lookup conversion remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C123 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c123). Проверки не запускались.

- [ ] Проверить operator-backed ProcessOp address conversion refusal.
- [ ] Проверить user-defined address conversion refusal.
- [ ] Проверить valid built-in address conversion remains admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C124 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c124). Проверки не запускались.

- [ ] Проверить nonexistent framework span conversion refusal.
- [ ] Проверить exact intrinsic and `Span<T>.op_Implicit` conversions remain admitted.
- [ ] Проверить lifted span conversion refusal. Runtime, RTL, Integrated и qualification не подтверждены.

## C125 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c125). Проверки не запускались.

- [ ] Проверить nonexistent pure Boolean identity conversion refusal.
- [ ] Проверить operator-backed/user-defined identity conversion refusal.
- [ ] Проверить valid built-in identity conversion remains admitted in pure Boolean shape. Runtime, RTL, Integrated и qualification не подтверждены.

## C126 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c126). Проверки не запускались.

- [ ] Проверить lifted logical-not refusal in pure Boolean recognition.
- [ ] Проверить lifted conditional/bitwise/comparison refusal.
- [ ] Проверить valid non-lifted Boolean shapes remain admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C127 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c127). Проверки не запускались.

- [ ] Проверить lifted constant short-circuit pruning refusal.
- [ ] Проверить lifted conditional selector binary/unary refusal.
- [ ] Проверить valid non-lifted selector shapes remain admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C128 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c128). Проверки не запускались.

- [ ] Проверить non-identity/non-numeric conversion refusal in scalar effect preflight.
- [ ] Проверить approved implicit integer literal narrowing remains admitted.
- [ ] Проверить identity and numeric conversions remain admitted. Runtime, RTL, Integrated и qualification не подтверждены.

## C129 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c129). Проверки не запускались.

- [ ] Проверить checked widening conversion with no-overflow proof reaches scalar lowering.
- [ ] Проверить checked narrowing or signed-domain overflow conversion refusal.
- [ ] Проверить non-checked identity/numeric conversion behavior remains unchanged. Runtime, RTL, Integrated и qualification не подтверждены.

## C130 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c130). Проверки не запускались.

- [ ] Проверить valid built-in identity conversion remains admitted as Copy.
- [ ] Проверить checked/lifted identity conversion refusal.
- [ ] Проверить operator-backed or nonexistent identity metadata refusal. Runtime, RTL, Integrated и qualification не подтверждены.

## C131 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c131). Проверки не запускались.

- [ ] Проверить checked built-in Boolean `&`, `|` and `^` reach the common scalar lowerer.
- [ ] Проверить checked numeric `+`, `-`, `*` remain refused unless covered by an existing safe identity helper.
- [ ] Проверить overloaded/lifted Boolean bitwise forms remain refused. Runtime, RTL, Integrated и qualification не подтверждены.

## C132 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c132). Проверки не запускались.

- [ ] Проверить checked built-in equality and relational comparisons reach common scalar lowering.
- [ ] Проверить lifted, overloaded and mismatched scalar comparison refusal.
- [ ] Проверить existing unchecked comparison behavior remains unchanged. Runtime, RTL, Integrated и qualification не подтверждены.

## C133 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c133). Проверки не запускались.

- [ ] Проверить checked built-in Boolean `!` reaches common scalar lowering.
- [ ] Проверить lifted, overloaded and non-Boolean unary refusal.
- [ ] Проверить checked numeric unary behavior remains on existing refusal or identity-helper paths. Runtime, RTL, Integrated и qualification не подтверждены.

## C134 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c134). Проверки не запускались.

- [ ] Проверить same-address read/write with `OldData` collision policy.
- [ ] Проверить same-address read/write with `NewData` collision policy.
- [ ] Проверить invalid masks, guards and version transitions still refuse. Runtime, RTL, Integrated и qualification не подтверждены.

## C135 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c135). Проверки не запускались.

- [ ] Проверить checked numeric widening follows the shared conversion safety contract on the direct route.
- [ ] Проверить checked narrowing and overflow-capable conversions refuse.
- [ ] Проверить behavioral and direct lowering routes produce equivalent conversion shape. Runtime, RTL, Integrated и qualification не подтверждены.

## C136 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c136). Проверки не запускались.

- [ ] Проверить direct and behavioral routes admit the same checked Boolean comparison/bitwise/not shapes.
- [ ] Проверить checked safe unary plus/ones-complement parity.
- [ ] Проверить checked numeric minus and arithmetic refusal remains intact. Runtime, RTL, Integrated и qualification не подтверждены.

## C137 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c137). Проверки не запускались.

- [ ] Проверить memory visitor accepts safe checked numeric conversion and refuses overflow-capable conversion.
- [ ] Проверить checked Boolean operation shapes traverse memory expressions consistently with scalar lowering.
- [ ] Проверить malformed identity conversion metadata refuses before memory address analysis. Runtime, RTL, Integrated и qualification не подтверждены.

## C138 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c138). Проверки не запускались.

- [ ] Проверить supported shift expression reaches pure memory index analysis.
- [ ] Проверить checked shift follows the same masked-count semantics as scalar lowering.
- [ ] Проверить overloaded/lifted/wrong-count shifts refuse. Runtime, RTL, Integrated и qualification не подтверждены.

## C139 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c139). Проверки не запускались.

- [ ] Проверить checked identity conversion no longer enters Memory SSA scan candidates.
- [ ] Проверить safe checked numeric conversion remains discoverable.
- [ ] Проверить valid unchecked identity conversion remains discoverable. Runtime, RTL, Integrated и qualification не подтверждены.

## C140 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c140). Проверки не запускались.

- [ ] Проверить Boolean equality remains admitted.
- [ ] Проверить Boolean relational comparison refuses in behavioral and direct routes.
- [ ] Проверить signed and unsigned scalar relational comparisons remain admitted where catalog signatures allow. Runtime, RTL, Integrated и qualification не подтверждены.

## C141 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c141). Проверки не запускались.

- [ ] Проверить pure Boolean `&&`/`||` direct lowering remains admitted.
- [ ] Проверить effectful or unsupported short-circuit operands refuse before eager HWIR emission.
- [ ] Проверить constant short-circuit pruning remains unchanged. Runtime, RTL, Integrated и qualification не подтверждены.

## C142 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c142). Проверки не запускались.

- [ ] Проверить checked Boolean `&=`, `|=` and `^=` reach common scalar lowering.
- [ ] Проверить checked numeric compound arithmetic remains refused except existing safe identity/division helpers.
- [ ] Проверить planner and preflight agree on compound Boolean metadata. Runtime, RTL, Integrated и qualification не подтверждены.

## C143 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c143). Проверки не запускались.

- [ ] Проверить Core codec emits canonical camelCase/base64 bytes accepted by the approved HB reader.
- [ ] Проверить duplicate/unknown fields and noncanonical source ordering refuse.
- [ ] Проверить exact Core writer bytes are consumed unchanged by HB and Studio after owner handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C144 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c144). Проверки не запускались.

- [ ] Проверить validated facade exports through the Core codec without changing capability flags.
- [ ] Проверить facade/admission AttemptId, source pins and canonical digest remain identical.
- [ ] Feed exact Core writer bytes unchanged to HB and Studio after owner-approved reader handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C145 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c145). Проверки не запускались.

- [ ] Проверить canonical Core export round-trips byte-for-byte through the Core codec.
- [ ] Проверить reordered properties and alternate JSON encoding refuse as noncanonical.
- [ ] Compare exact Core bytes with HB/Studio readers after approved cross-project handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C146 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c146). Проверки не запускались.

- [ ] Проверить null source-pin object refusal.
- [ ] Проверить null source-pin bytes refusal.
- [ ] Проверить malformed JSON remains typed refusal. Runtime, RTL, Integrated и qualification не подтверждены.

## C147 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c147). Проверки не запускались.

- [ ] Проверить source-pin count refusal occurs before deserialization.
- [ ] Проверить oversized base64 artifact refusal in streaming preflight.
- [ ] Проверить malformed/deep JSON remains typed refusal. Runtime, RTL, Integrated и qualification не подтверждены.

## C148 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c148). Проверки не запускались.

- [ ] Проверить valid facade returns exact canonical bytes through `TryExport`.
- [ ] Проверить invalid facade returns typed `FG03-NOP-EXPORT` refusal.
- [ ] Проверить capability flags remain false on successful export. Runtime, RTL, Integrated и qualification не подтверждены.

## C149 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c149). Проверки не запускались.

- [ ] Проверить valid canonical bytes return a typed export through `TryDeserialize`.
- [ ] Проверить malformed/noncanonical bytes return `FG03-NOP-IMPORT` refusal.
- [ ] Compare returned Core object and exact bytes with HB/Studio after owner handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C150 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c150). Проверки не запускались.

- [ ] Проверить exact expected AttemptId/owner/custody/path pins admit.
- [ ] Проверить self-consistent candidate with substituted expected context refuses.
- [ ] Compare independent expected context with Host-issued same-attempt inputs after handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C151 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c151). Проверки не запускались.

- [ ] Проверить expected path→bytes and expected path→SHA agree independently.
- [ ] Проверить candidate source bytes differing from expected bytes refuse even with a matching advertised digest field.
- [ ] Compare Host-issued source bytes with Core import after approved handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C152 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c152). Проверки не запускались.

- [ ] Проверить expected canonical bytes hash and equality against candidate bytes.
- [ ] Проверить substituted canonical bytes refuse despite matching advertised digest metadata.
- [ ] Compare Host-issued canonical bytes with Core import after approved handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C153 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c153). Проверки не запускались.

- [ ] Проверить exact path-map key set parity between expected bytes and expected SHA.
- [ ] Проверить missing or extra expected byte path refuses.
- [ ] Compare complete Host source context after approved handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C154 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c154). Проверки не запускались.

- [ ] Проверить owner/custody/refusal text bounds match HB policy.
- [ ] Проверить path traversal, colon, backslash and null path refusal.
- [ ] Compare Core canonical bytes with HB reader after approved handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C155 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c155). Проверки не запускались.

- [ ] Проверить expected overload requires canonical bytes and source-byte map at compile-time/API construction.
- [ ] Проверить incomplete maps still return typed refusal.
- [ ] Use complete Host-issued expected payload after approved handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C156 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c156). Проверки не запускались.

- [ ] Проверить invalid expected owner/custody/text refusal.
- [ ] Проверить invalid canonical SHA/path expected metadata refusal.
- [ ] Compare approved Host expected metadata after handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C157 · Synthetic/NotRun

Редактор Codex Core · [матрица](roadmap/CWFunctionalGapPlan/matrix.md#c157). Проверки не запускались.

- [ ] Проверить expected maps/bytes are snapshotted before comparison.
- [ ] Проверить concurrent/post-call mutation cannot produce a mixed path/SHA/bytes join.
- [ ] Use Host-owned immutable expected context after approved handoff. Runtime, RTL, Integrated и qualification не подтверждены.

## C158 · FG-02/03/04/05/06/10 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic для Core `b5fe14619115beb2c9c5296d08be0815acf84370` с [локальными изменениями C158](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c158--fg-020304050610). Все проверки NotRun.

- [ ] Сравнить C#, BIR, прямой HWIR и RTL для `uint` и `ulong` с делителями 2, 2^31 и 2^63 в пределах типа. Проверить ноль и максимум делимого, checked/unchecked, вложенный вызов в одной Compilation и однократное вычисление делимого.
- [ ] Проверить отказ вне профиля для знакового деления на 2, нуля, переменного делителя без защиты, nullable и перегрузки. Сохранить отдельные правила для `/1`, `%±1` и checked-преобразований.
- [ ] Проверить чистые сравнения в `&&` и `||`, отказ для побочных эффектов и границы индекса `(int)((~x) % 16u)` при глубине 15 и 16. Для `ulong` исключить вывод диапазона из младших 32 бит.
- [ ] Подать один BIR в оба варианта `BuildProblem` с параметрами `.shift` и `.logic_and`. Проверить конфликт ресурсов, отсутствие выбранной строки, пустой невыбранный шаблон, неполные параметры и границы occupancy/II 0, 1, 32, 33.

## C159 · FG-02/04/06/10 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. [Исходники C159](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c159--fg-02040610) на Core `b5fe14619115beb2c9c5296d08be0815acf84370` с локальными правками C158/C159. Все сценарии Synthetic/NotRun.

- [ ] Сверить обязательные и возможные единичные биты после AND, OR, XOR, логического сдвига, reinterpret, select и phi. Проверить восходящий и нисходящий счётчики, последний достижимый адрес и отказ для недоказанного индекса на выходе.
- [ ] Запись в A[0…7] зависит от чтения B. Последующее чтение A[8…15] не должно ждать эту запись. Для A[7] сохранить ожидание и передачу данных. Смешать несколько записей с разными условиями и проверить приоритет последней активной. Не снимать ограничения портов, WAR, WAW и межитерационные зависимости.
- [ ] Сравнить календарь, восстановленный BIR и HWIR. Проверить отказ при пропущенном RAW, раннем чтении и сдвиге физической записи относительно общего такта фиксации.
- [ ] Проверить локальные `uint` и `ulong` с `/=` и `%=` на 2^k в CFG и во вложенных вызовах одной Compilation. Отдельно проверить checked, перегрузки, nullable, знаковые и сужающие формы. Исключить усечение маски `ulong` до 32 бит.
- [ ] Для обоих входов STA проверить wrap PC, запись поверх каждого из трёх прочитанных байтов, подмену адреса, аккумулятора, исходного образа и постороннего байта результата. Для принятого этапа проверить несовпадение AttemptId, эффектов и байтов checkpoint.
- [ ] Проверить отказ для 2R/1W, 1R/2W, отложенной записи, ожидания, недостаточного интервала выдачи и отсутствующих параметров FU. Сверить аппаратное завершение по параметрам цели отдельно от 13 T-состояний STA.

## C160 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core HEAD `b5fe14619115beb2c9c5296d08be0815acf84370` с локальными изменениями после C159. [Передача C160](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c160--fg-03040711). Все проверки NotRun.

- [ ] Сопоставить последовательности счётчика для `i += -2` и `i -= -2` с соответствующим направлением цикла. Проверить отказ для нуля, `int.MinValue`, неверного направления и превышения лимита.
- [ ] Сравнить адреса `i+c`, `c+i`, `i-c` при обоих направлениях обхода. Исключить допуск по недоказанному диапазону при переполнении, выходе за границы представления и вложенных смещениях.
- [ ] Для шага 1 проверить запись в `A[i+1]` и чтение `A[i]` в текущей и следующей итерациях. Сверить видимость записи, итоговый образ при retirement и покрытие портами всех достижимых ячеек, включая ячейку 63. При неизвестных адресах сохранить возможный конфликт.
- [ ] Для `RamWritebackSchedule` проверить отказ при повторном регионе, неверной глубине или смещении, дубликате порядка обращения и удалении обязательного ребра RAW/WAR/WAW. Проверить готовность адреса, условия и данных записи.
- [ ] Проверить цепочки phi без локального результата на обоих входах заголовка. Удалить по одному переносу и проверить отказ. Для локального результата проверить отказ при пропущенном порядке производителя. Сверить удержание результата условного чтения с BIR.
- [ ] Сопоставить нижнюю границу II с ручным расчётом для ациклического графа, петли на одной вершине, цикла с несколькими вершинами и нескольких компонент с разными расстояниями зависимостей.

## C161 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic: Core HEAD `b5fe14619115beb2c9c5296d08be0815acf84370` с локальным diff после C160; см. [handoff C161](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c161--fg-03040711). Все проверки NotRun.

- [ ] Проверить `RamInductionAddress` только для unfolded full-BIR: одно signed offset из checked SSA для `i+c`, `c+i`, `i-c`; phase-local definition до access, точный producer order и перенос через phi.
- [ ] Проверить default stride +1 и отрицательный stride. При +1 пара write `A[i+2]` → read `A[i]` должна давать RAW distance 2; проверить WAR в обратной паре при отрицательном направлении и WAW для повторной записи. Сверить записанные certificate distances.
- [ ] Проверить unknown offset, overflow, несколько смещений и неподдержанную SSA форму: не создавать точный distance edge, оставить прежний fallback и сериализацию банка.
- [ ] Сверить захват полного образа банка, чтение через перенаправление данных, фиксацию и итоговый образ при retirement. Проверить отказ со старым pin, если в сертификат добавились рёбра C161, и повторный прогон с новым pin.
- [ ] Проверить отказ при недействительном переносе, producer order, backing или изменённом commit edge. DTO/wire contract не изменялись. Runtime, synthesis, RTL, timing closure и qualification — NotRun.

## C162 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Код C162 на Core `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b`. [Передача C162](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c162--fg-03040711)

- [ ] Провести индекс `2 + (i - 1) + 1` через Roslyn, BIR и обе проекции календаря. Для шага `+1` сверить RAW на расстоянии двух итераций между записью по этому индексу и чтением `A[i]`. Проверить противоположное направление и шаг `-2`.
- [ ] Проверить переход от 32 к 33 смещениям, отрицательный промежуточный адрес в пределах `int`, переполнение с обратным смещением и выход итогового индекса из банка. Недоказанный адрес не должен получить точное ребро.
- [ ] При минимальном `II=2` проверить RAW на первом такте следующего тела и WAR/WAW в последней фазе. Сверить захваченный образ, фиксацию, остановку enable и итоговый образ при retirement. Проверить отказ со старым pin, если появились новые рёбра, и принятие нового pin.

## C163 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b` с локальным diff C163. [Передача C163](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c163--fg-03040711)

- [ ] В одной фазе подать две записи `A[i]`, `A[i+1]` и чтение `A[i]`. Проверить восстановление RAW от первой записи при исключении связи со второй. Аналогично проверить WAR от более раннего чтения и WAW от более ранней записи. Проверить условные записи и неизвестный индекс между обращениями.
- [ ] Сверить непересекающиеся константы, совпадающие адреса, константу внутри и вне множества ячеек счётчика при шаге `-2` и ячейку 63. Сохранить зависимости по значению, адресу, условию и условному удержанию чтения.
- [ ] Проверить обе проекции заголовка, точные межитерационные расстояния, резервирование портов, захват, фиксацию и итоговый образ при retirement. Проверить прежний pin при неизменном графе и отказ со старым pin при изменившихся рёбрах.

## C164 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b` с локальным diff C163/C164. [Передача C164](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c164--fg-03040711)

- [ ] Для ряда `6, 4, 2, 0` сравнить индекс `i` с константами 6, 2, 0 и 3. При совпадении только на первом проходе исключить ребро от постоянного адреса к индексу счётчика. При совпадении только на последнем проходе исключить обратное ребро. Для 2 проверить расстояние 1 в обоих направлениях, для 3 исключить точное ребро. Повторить с положительным шагом.
- [ ] Сверить RAW, WAR и WAW для пары одинаковых постоянных адресов и для смеси с индексом счётчика. Проверить один проход, разные константы, неизвестный индекс и перенос константы через определение с проверенным порядком. Для условного доступа оставить защиту порядка полного образа.
- [ ] Сверить сертификаты обеих проекций заголовка, такты видимости, захват, фиксацию и итоговый образ retirement. Проверить отказ со старым pin, если граф получил новые рёбра.

## C165 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b` с локальными изменениями C163–C165. [Передача C165](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c165--fg-03040711)

- [ ] При шаге `+1` записать `A[i+1]` и `A[i+2]` в одной завершающей фазе и прочитать `A[i]` в другой фазе. Для пары захвата и чтения образа ожидается одно ребро RAW с разделением один такт и расстоянием 1. Для обращения в третьей фазе сохранить отдельную пару событий.
- [ ] Сверить WAR от образа чтения к захвату и WAW от фиксации к следующему захвату. Проверить обе проекции заголовка при `II=2` и большем II. Сдвинуть логическое чтение или запись на один такт в проекции и проверить отказ при несовпадении тактов.
- [ ] Подать много известных обращений в одной фазе. Проверить, что число точных межитерационных рёбер зависит от числа физических событий, а ограничения ресурсов, зависимости SSA и порядок внутри фазы сохраняются. Сверить новый digest, видимость записи, остановку enable и итоговый образ retirement.

## C166 · FG-03/04/07/11 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальным diff для формы `c-i`. [Передача C166](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c166--fg-03040711)

- [ ] При `i = 0…4` записать `A[2*i+2]` и прочитать `A[i]` в банке глубиной 16. Для записи на проходе 0 и чтения на проходе 2 проверить наименьшее положительное расстояние 2. Сравнить противоположное направление, отрицательный множитель и случай без общей ячейки.
- [ ] При `i = 0…3` проверить совпадение `A[2*i]` и `A[i+1]` только на проходе 1. Сверить зависимости внутри фазы, шаг счётчика с обоими знаками и случай единственного прохода. Сопоставить последовательности `3-i` и `i` в обоих направлениях.
- [ ] Проверить переполнение промежуточного умножения с последующим сокращением выражения, итоговый адрес вне банка, checked и множитель, зависящий от входа. Недоказанный адрес не должен получить точное ребро.
- [ ] Сверить видимость захваченного образа, резервирование портов и итоговый образ retirement в обеих проекциях заголовка. При изменении графа сертификата проверить отказ со старым pin.

## C167 · FG-04 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальными изменениями M04. [Передача C167](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c167--fg-04--m04)

- [ ] Проверить массивы `new int[N]` без initializer и с initializer длиной N, где N от 1 до 256. Проверить длины 0 и 257, отрицательный N, несовпадение числа элементов, нецелочисленный N и несовпадающий scalar type.
- [ ] Проверить `table.Length` для fresh или tracked immutable backing: receiver identity должен совпасть с backing индексации, а значение длины после lowering должно быть константой. Для static field table подтвердить существующий indexed private-table proof без расширения длины через алиасы.
- [ ] Для массива без инициализатора проверить нулевое значение при постоянном и динамическом индексе. Сопоставить результаты для `int` и `bool`. Сверить однократное вычисление динамического индекса и сохранение допустимых эффектов.
- [ ] Проверить локальный fresh backing, tracked immutable table через CFG phi и отказ на alias, escape, неодинаковые backing на merge, недоказанную границу индекса и изменяемый вход.
- [ ] Сверить `((int)inputByte) >> 6` для массива длиной 4 и `signedValue >>> -2` для того же размера. Проверить маски 31/32 и 63/64, отрицательное значение при арифметическом сдвиге, неизвестный счётчик и логический сдвиг со счётчиком, который после маскирования равен нулю.
- [ ] Сверить отказ при старых semantic pins, если изменился lowering, и воспроизводимый digest ROM image.

## C168 · FG-04 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальными изменениями C167/C168. [Передача C168](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c168--fg-04--m04)

- [ ] Пропустить `table[table.Length - 1]` через packed state lowering для массивов с инициализатором и без него. Сверить последний элемент и доказанное неизменное определение таблицы после слияния ветвей. Проверить отказ при разных хранилищах в ветвях.
- [ ] Сравнить `table[other.Length - 1]` при меньшей, равной и большей длине `other`. Проверить отказ для `table[table.Length]` и отрицательного индекса.
- [ ] Проверить `table[x & (table.Length - 1)]`, сдвиг маски и индекс `2 * (x & 1) + table.Length - 4` при длине 4. Сверить границы ветвей select и ROM. Для `table[(x & 0) + table.Length - 1]` проверить однократное вычисление неконстантного индекса и выбранный элемент.
- [ ] Проверить отказ при промежуточном переполнении `(table.Length + int.MaxValue) - int.MaxValue`, неподдержанном операторе и отрицательной границе. Сверить прежние сценарии константных индексов, сдвигов и масок C167.

## Owner intake resync · Core HEAD `b5fe14619115beb2c9c5296d08be0815acf84370` · NotRun

The working HEAD advanced from `73de4af` while owner coordination was pending. Prior owner recheck and pool hashes above apply only to the earlier source snapshot. The active coordinating thread ended with a usage-limit system error before its requested owner answer; the RepairPlan test owner response at the earlier HEAD remains inventory only. Current `handoff-core-hb.md` now has C158–C161 source reviews and new Core QA vector requests, but no matching runner/verification result for these requests. No test/build/restore was run here. Worktree still contains local production and documentation changes; preserve them.

Current working-tree production SHA-256 for the existing C3–C6 and FG pools:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs AEC36A44EB913758DB081F55FE53FCBB027B8902A38E1803378DB1C722CCB113
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs D65E9566F929CAA3F75809B24A89F82073D73580CEA107C82EE6746BBE8988D6
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 3833B34874A013CDACE57E59316DA6583283356B81143373ACAB8D83C8750E95
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs D955E7219B82C13E7A0B4053579A6BF6DA93B0957BDDF09587A0CE9D755C5B90
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5
src/CircuitWeave.Frontend.Roslyn/Behavioral/ImmediateReadProjection.cs 2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781
src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs 17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs 8F44B401FB56FEE97971A9F30853567E42FD7733CEC9AB7495F7636C725E4393
src/CircuitWeave.HWIR/HardwareIrStructuralPreflight.cs 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56
src/CircuitWeave.HWIR/BankedRamDesignCodecV2.cs F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 2E8D8FE5DE08BDE373DB68C6C61852B1F6AC05057382648E942F8BD0792C9A4A
```

Pool status remains separate: C3–C6 still lack accepted vectors/expected outputs and a dedicated existing runner. FG-02/03/04 still lack same-AttemptId external caller/context and the field-symbol seam; existing exact local commands cover only their listed refusals/checkpoints. FG-05 lacks the accepted effectful stage and approved resource/capacity rows; `PinnedStepSchedule.cs` changed since the earlier command record, so historical mutation-run evidence does not apply to this current tuple. FG-06 semantic contract/consumer agreement remains absent; the existing smoke command only covers the bounded codec/preflight vectors. F00 still lacks exact shared export bytes, two-reader runner and Host independent context/custody; the Core export codec changed to the hash above. No current runtime, Integrated or qualification claim follows.

The RepairPlan test owner has now rechecked this resync at HEAD `b5fe14619115beb2c9c5296d08be0815acf84370`: C158–C160 provide Synthetic/NotRun expected-behavior vectors, but no exact existing test-runner command is present; only state/diff-check commands are recorded. The owner reconfirmed the missing C3–C6 runner/vectors, FG-02/03/04 Host inputs and field-symbol seam, FG-05/06 accepted resource/semantic contract, and F00 shared bytes/cross-reader runner/Host context. Historical Pass results do not transfer to this HEAD. Do not infer a runner from production source review or prior adjacent modes.

### Read-only current runner inventory · Core HEAD `b5fe14619115beb2c9c5296d08be0815acf84370`

Inspected only the Core `tests/CircuitWeave.CWINT06.PublicFrontend.Tests` and `tests/CircuitWeave.HWIR.Preflight.Smoke` source files and dispatchers; no test command was run and no test file was changed.

- C3–C6: `Program.cs` has no matching C3/C4/C5/C6 dispatch switch, and the scoped project file inventory has no matching focused vector class. Existing nearby switches are not exact coverage. Compile-only command remains the only available exact command until an owner supplies a runner.
- FG-02/03/04: existing switches remain `--fg02-processop-canonical-sha`, `--fg03-step-source-edge`, `--fg03-snapshot-capability`, `--fg04-admission-null-pins`, `--fg04-prepared-identity-stage`, and `--fg04-source-id-collision`. The command template for each is the existing CWINT06 `dotnet run ... -c Release --no-build --no-restore -- <switch>` from the corresponding earlier pool entry. These are local vectors only and have no supplied Host same-AttemptId bundle.
- FG-05: existing `--fg05-scheduler-diagnostic` fixture calls `EvaluateAdmittedStepSchedule` with an approved `step.next-pc` operation using resource `pc`, but supplies only the `address` resource row (see `Fg05_06SemCurrentChecks.cs` around lines 288–311). Its exact evidence is the fail-closed unknown-resource refusal before a candidate; it does not exercise an accepted scheduler row. The same source has a serial candidate fixture with both `address` and `pc` rows (around lines 475–485), but no owner-approved resource/capacity provenance is supplied. `--fg05-schedule-guard-mutations` exists, but its old PASS tuple predates the current `PinnedStepSchedule.cs` hash and is not current evidence.
- FG-06: HWIR Preflight Smoke `Program.cs` calls `MemoryRegionRegressionChecks`, `BankedRamImageReaderChecks`, and `BankedRamDesignCodecV2Checks`. These cover image/profile read and codec/refusal plus structural preflight. They do not provide validator-owned v0.2 transition/read-enable/collision/init/NoChange acceptance or consumer agreement. Existing command pair in FG-06 remains bounded to these classes.
- F00: no exact Core export-byte-to-both-reader runner dispatch or matching class was found in the scoped Core focused projects. `--fg-nop-reader-input-guards` remains only source/body/input refusal coverage. Cross-reader command remains unavailable pending owner-supplied same-byte runner and independent Host context.

### Direct owner responses · F00 cross-reader and Core intake · HEAD `b5fe14619115beb2c9c5296d08be0815acf84370`

Read-only replies were requested from the current Core, HB/Host, and Studio Contracts owner threads. No build, restore, test, or production/test-file edit was performed.

- **HB/Host (F08/F10 owner response):** no confirmed same-AttemptId immutable source/CPU/image bundle, independent pins, lease/custody, or exact cross-reader run. `CWFG-C1-F00-WIRE`, `cw.nop-reader-ready/v1` profile C2, is only source-level ReaderReady/writer inventory; Studio handoff says the shared bytes have not been run through both readers. Host owns independent context/custody; Core owns the producer/facade and bytes; Deployment owns approved assembly/API/runtime pins; Studio Integration owns reader consumption.
- **Studio Contracts reader response:** no focused runner is known for feeding one identical Core export byte sequence and independent AttemptId/OwnerId/CustodyId/canonical/path→SHA inputs to Studio Contracts. Existing `NopReaderReadyExportReaderV1.Smoke` is synthetic HB-reader coverage only. No command/revision for a cross-reader run is available. Runtime/Integrated remain NotRun; WinUI was not inspected.
- **Core owner response:** pending. The current Core Functional GAP owner thread remains active on C161 work; its latest progress message concerns the C161 induction-address vector and does not answer C3–C6 runner availability or FG-05/06 accepted inputs. Do not treat that progress as an answer to this intake.

The F00 exact bytes/runner and Host context/custody requirements remain Blocked/NotRun. C3–C6 plus FG-05/06 owner intake remains open until Core answers with vectors/runner or concrete missing inputs.

### C169 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Synthetic-входы на Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальным production diff C169. [Передача C169](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c169--fg-04--m08). Проверки не запускались; focused runner не подтверждён.

- [ ] Проверить точные 3- и 5-аргументные `System.Array.Copy` для `byte[]`, count 0 и 16, обе границы и отказ для count 17, отрицательных/динамических индексов, иных типов/overloads и неподтверждённых диапазонов.
- [ ] Проверить перекрытие в обоих направлениях на одном backing store: все reads precede writes, offsets и cursor соответствуют исходным reports; проверить локальные views с доказанным alias, явный disjoint и отказ `MayAlias`.
- [ ] Проверить BIR/HWIR consumption и типизированный отказ для вызовов не в поддержанном профиле. Runtime, production admission и qualification остаются NotRun.

## C170 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Synthetic-входы на Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальным production diff C166–C170. [Передача C170](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c170--fg-04--m08). Проверки не запускались; focused runner не подтверждён.

- [ ] Проверить 5-аргументный `Array.Copy` для динамических `sourceIndex` и `destinationIndex`, ограниченных чистым выражением `int & mask`: оба крайних адреса и полный count должны попадать в свои backing lengths. Проверить `mask == 0`, mask на последнем допустимом начальном адресе и отказ при `mask + count > Length`, отрицательной/неподдержанной маске и неизвестном диапазоне.
- [ ] Использовать переставленные именованные аргументы, один индекс из локального `int` с доказанной маской, другой из `((int)bank[0]) & 3`. Сверить однократное вычисление каждого аргумента и порядок чтений. Проверить чтения всех исходных байтов до первой записи назначения, включая вычисление индексов при длине 0.
- [ ] Проверить BIR `Add` для lane > 0, точный source report cursor/range для всех reads и writes, count 0, count 16, перекрытие в обоих направлениях и отдельные source/destination backing. Проверить типизированный отказ для неподдержанных вызовов и переполнения/выхода за диапазон. Runtime, production admission и qualification — NotRun.

## C171 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Synthetic-входы на Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальным production diff C166–C171. [Передача C171](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c171--fg-04--m08). Проверки не запускались; focused runner не подтверждён.

- [ ] Проверить dynamic `count` типа `int`, ограниченный встроенным `&` с неотрицательной константной маской не больше 16. Проверить нулевой count, каждый граничный максимум, маски не больше 16, а также отказ для отрицательного/неподдержанного выражения, другой ширины и маски больше 16.
- [ ] Для source и destination отдельно проверить, что backing extent вмещает worst-case `count` при всех доказанных возможных начальных смещениях; проверить точное совпадение конца с длиной и отказ на один байт за границей, неизвестном диапазоне и неоднозначном backing.
- [ ] Проверить переставленные именованные аргументы и side effects в аргументах: count и индексы вычисляются по одному разу в исходном порядке вызова, до копирования. Проверить guard `lane < count` у каждого чтения и записи, zero/skip для неактивного логического чтения и сохранение исходного байта при неактивной записи.
- [ ] Сверить snapshot-порядок чтений до записей, включая перекрытие, report possible-range source flags, BIR static SSA versions для всех lanes и точную привязку cursor/extent/retirement к source report. Register mux и консервативные RAM port reservations остаются обязательными. Runtime, build, production admission и qualification — NotRun.

## C172 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Synthetic-входы на Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальным production diff C166–C172. [Передача C172](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c172--fg-04--m08). Проверки не запускались; focused runner не подтверждён.

- [ ] Проверить `Array.Copy` count из локальных присваиваний и joins на точке фактического аргумента: наборы возможных битов `1`/`2` дают bound 3; `8`/`16` дают bound 24 и типизированный отказ. Проверить literal-mask fallback C171, неизвестный вход, отрицательную ветвь/значение, типы кроме `int` и bound >16.
- [ ] Для source и destination подтвердить worst-case extent по доказанному count при всех возможных смещениях, точную границу/выход на байт и отказ для неизвестного диапазона, неоднозначного backing и другого source witness. Один exact-invocation source witness должен совпадать у всех region reports и projector; проверить две копии в разные банки и отсутствие взаимного подхвата доказательств.
- [ ] Проверить именованный аргументный порядок и однократное вычисление count/индексов, guards `lane < count`, snapshot всех source reads до первой destination write, inactive read/write semantics, retirement/SSA версии и BIR/HWIR resource reservations. Runtime, build, production admission и qualification — NotRun.

## C173 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальным уточнением transfer. [Передача C173](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c173--fg-04--m08)

- [ ] Сверить числовой максимум 16 для ветвей 8 и 16 при маске 24. Повторить с копированием длины в другой локальный `int` и с ветвями, задающими 1 и 2. Проверить отказ при неизвестном, отрицательном или превышающем 16 значении на одной ветви либо на обратном ребре.
- [ ] Сверить доказательство в точке аргумента, размеры обоих банков, число условных обращений и итоговый образ при перекрытии. Проверить отказ, если одному банку не хватает байта при максимальной длине.

## C174 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Synthetic-входы на Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальным source diff C174 поверх C173. [Передача C174](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c174--fg-04--m08). Проверки не запускались.

- [ ] Проверить join значений 4/8, затем `2 * n`: numeric bound 16 допускается даже если mask envelope шире; join 2/4, затем `n + 1` даёт bound 5. Проверить source-order evaluation и однократное вычисление фактического аргумента.
- [ ] Проверить identity/numeric widening и narrowing conversions, включая знаковые и беззнаковые integral типы, только когда доказанное значение 0..16 представимо после conversion. Проверить сохранение числовой границы через локальную копию и conversion chains.
- [ ] Проверить unchecked built-in `int`/`uint` `+`, `*`, `&`; отказ checked/lifted/user-defined операций, неподдержанного типа, неизвестного либо отрицательного входа и результата выше 16. Проверить mask fallback без false numeric claim.
- [ ] Проверить локальные копии с compound `+=`, `*=`, `&=` при точном `int` target и чистом RHS, включая ветвевые joins до update. Проверить один раз вычисленный target/RHS, корректную числовую границу после update и отказ при неподдержанной target identity, RHS side effect или >16.
- [ ] Для принятых случаев сверить оба backing extent по worst-case длине, source reads до destination writes, inactive lane semantics, SSA/retirement и RAM resource reservations. Runtime, build, production admission и qualification — NotRun.

## C175 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C175. [Передача C175](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c175--fg-04--m08)

- [ ] После ветвей `n = 4` и `n = 16` проверить максимум 8 для `n >> 1` и `n >>> -31` при маске возможных битов 10. Проверить оба банка глубиной 8, счётчик 32, переменный счётчик и отрицательный вход для арифметического сдвига.
- [ ] Для `uint` сверить `n / 2u`, `n % 32u`, `/=` и `%=` с тем же доказанным исходным диапазоном. Проверить делитель вне профиля, переполнение при сдвиге влево и значение длины выше 16.
- [ ] Сверить число условных обращений, перекрывающиеся диапазоны, сохранение портов и итоговый образ при retirement.

## C176 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C176. [Передача C176](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c176--fg-04--m08).

- [ ] Сверить максимум 16 для `Twice(n)` после присваиваний 4 и 8 в разных ветвях. Проверить прямой аргумент и промежуточный локальный результат.
- [ ] Сверить переставленные именованные аргументы и вложенный вызов. Для двух вызовов одного символа с разными входными границами проверить независимость доказательств, размеры обоих банков и итоговый образ при перекрытии.
- [ ] Проверить вызовы с неизвестной границей результата, рекурсией, неподдержанной формой параметра или несколькими операторами тела. Сверить отказ при превышении 16 и сохранение порядка чтений, записей и retirement.

## C177 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C177. [Передача C177](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c177--fg-04--m08).

- [ ] Для `int Twice(int n) { int x; x = n; x = x * 2; return x; }` проверить максимум 16 после слияния ветвей 4 и 8. Сравнить объявление с инициализатором, несколько declarators, вложенный вызов и одноимённые локальные переменные в разных функциях.
- [ ] Проверить потерю прежней границы после присваивания неизвестного или отрицательного значения, а также отказ без доказательства для ветвления и составного присваивания в теле helper. Сверить вместимость обоих банков, порядок чтений и записей и итоговый образ при retirement.

## C178 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C178. [Передача C178](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c178--fg-04--m08).

- [ ] Сверить верхнюю границу 16 для функции с ветвями, присваивающими 8 и 16 одной локальной переменной, и для `flag ? 8 : 16`. Проверить вложенный `if`, ветвь без `else` с входным значением и локальное объявление внутри ветви.
- [ ] Проверить потерю доказательства при неизвестном или отрицательном результате пути. Сверить отказ без отдельного доказательства при раннем `return`, `switch` и условии с побочными эффектами. Для допущенных случаев сверить оба банка, snapshot-порядок и итоговый образ при retirement.

## C179 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C179. [Передача C179](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c179--fg-04--m08).

- [ ] Сверить максимум 16 для `if (flag) return 8; return 16;` и для двух возвращающих ветвей. Проверить локальный префикс, продолжение с присваиваниями и вложенную область с конечным возвратом.
- [ ] Сверить, что локальная запись на раннем выходе не меняет факты продолжающегося пути. Проверить потерю доказательства при неизвестном результате выхода, частичном слиянии, вложенном выходе в продолжающейся ветви и `switch`. Для допущенных случаев проверить оба банка, чтение до записи и retirement.

## C180 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C180. [Передача C180](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c180--fg-04--m08).

- [ ] Сверить максимум 16 для `if (a) { if (b) return 8; n = 16; } else { if (b) return 4; n = 2; } return n;`. Повторить с дополнительным вложенным слиянием и с ранним возвратом внутри лексического блока.
- [ ] Проверить порядок действий до ветви, после продолжающейся ветви и в общем суффиксе. Проверить потерю доказательства при неизвестном раннем результате или неизвестном внешнем значении на одном из продолжающихся путей. Локальное объявление ветви не должно переходить в общий суффикс.
- [ ] Сверить проверку размеров обоих банков, число условных обращений и итоговый образ при перекрытии. Проверить отказ без отдельного доказательства для `switch`.

## C181 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core `1be695d8634f2449c4db915860065c867899975a` с локальными изменениями C173–C181. [Передача C181](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c181--fg-04--m08).

- [ ] Проверить числовую границу по всем возвращающим case при наличии и отсутствии `default`. В no-default случае проверить, что путь без совпадения сохраняет входные факты. Для `return 8`/`return 16` ожидать максимум 16.
- [ ] Проверить секции с прямым и условным `break`, присваиваниями до и после выхода, вложенным `switch` с возвратами и продолжением, а также лексическими блоками. В общий suffix должны перейти только доказанные на каждом продолжающемся пути внешние локалы.
- [ ] Проверить обычный `switch` внутри лексического блока вспомогательной функции: входная граница внешнего `n` неизвестна, но каждая case/default присваивает внешний `n` ограниченное значение перед общим `return n`. Локальные переменные отдельных блоков с одинаковым именем должны сохранять разные символы и области видимости.
- [ ] Неизвестный результат хотя бы одного достижимого return, неподдержанный case/разбор секции и граница 17 должны завершаться штатным отказом `Array.Copy` с `InvalidDataException`, не принимать неполный максимум.
- [ ] Для принятых случаев сверить оба банка, source order вычисления аргументов, чтение snapshot до записи при перекрытии и видимость эффектов на retirement. Зафиксировать ожидаемый BIR/refusal и различия при отказе.

Срез исходников прочитан на Core HEAD `1be695d8634f2449c4db915860065c867899975a`. Реальные test vectors, build, restore, тесты, runtime и qualification не запускались и не подтверждены.

## C182 · FG-03/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C182. [Передача C182](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c182--fg-030711--m13a17).

- [ ] В отдельных фикстурах на одном банке задать четыре прохода, `j = 2; j += 2`. Проверить RAW для записи `j + 2` и чтения `j`, WAR для чтения `j + 2` и записи `j`, WAW для записи `j + 2` и записи `j`. Для каждой направленной пары ожидается минимальная положительная дистанция 1. Сверить также пересечения внутри одной фазы и исходный порядок эффектов.
- [ ] Повторить с отрицательным шагом, подобрать допустимые адреса и независимо вычислить дистанции по общим ячейкам. Для `j = int.MaxValue - 1`, двух проходов и `j += 1` проверить отказ от affine proof при переполнении последнего latch update, даже если индексы тела равны 0 и 1.
- [ ] Проверить неизвестный начальный вход или шаг, лишние записи/alias, неоднозначные phi transfers, отсутствующий или конфликтующий ordinal и несколько latch. Не допускать снятия конфликта без доказательства. Сверить типизированный отказ либо консервативный порядок на фактической границе допуска.
- [ ] Сверить для обеих проекций заголовка совпадение тактов BIR и физических событий банка. Проверить RAW capture → read, WAR read → capture, WAW commit → capture, видимость pending image и retirement. Отдельно проверить BIR/refusal на входе и отсутствие физического подтверждения без runtime.

Исходники просмотрены на указанном HEAD с локальными изменениями. Build, restore, тесты, runtime и qualification — NotRun.

## C183 · FG-03 · C07 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок — Core QA. Входы Synthetic на Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C183. [Передача C183](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c183--fg-03--c07).

- [ ] Проверить транзакцию с циклом, записью в банк и persistent state slot перед ранним return, альтернативным продолжением и обычным return. Проверить результат, входы каждого state slot и memory exit version для каждого исходного блока. Исходные эффекты должны остаться в своих блоках.
- [ ] Повторить с read-only банком и одинаковыми версиями памяти на выходах. Для одинаковых версий эпилог наследует версию, для разных создаёт phi с точными входами. Проверить несколько state slots и сохранение не изменённых на одной ветви значений.
- [ ] Сверить предел 32 блока вместе с эпилогом, `EdgeCeiling` для нормализованного тела и три штатных маршрута capture, отложенного FSM и прямого построения. Для неподдержанных исходных форм, несогласованных selectors/state commits/memory exits и превышения лимита проверить диагностируемый отказ на соответствующей границе.
- [ ] Сверить BIR/refusal после восстановления checkpoint, совпадение исходных и восстановленных memory SSA и state identity. Проверить видимость записи и retirement для обоих выходов, включая reset/enable и отсутствие незавершённых эффектов. Runtime и физический результат требуют отдельного подтверждения.

Исходники просмотрены на указанном HEAD с локальными изменениями. Build, restore, тесты, runtime и qualification — NotRun.

## C184 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Входы Synthetic на Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C184. [Передача C184](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c184--fg-03040711--m13a17).

- [ ] Проверить один цикл с двумя безусловными latch после ветвления, одинаковым ненулевым шагом второго int и обращениями как в общем теле, так и в каждой ветви до обновления. Сверить точные входы header phi и диапазоны адресов в C# и BIR.
- [ ] Сверить пересечения и непересечения в одной итерации, порядок RequiredReadOrders, задержки чтений, forwarding, видимость записи и retirement. Проверить отрицательный шаг.
- [ ] Проверить разные шаги latch, лишнюю запись, escape/alias, обращение после обновления и переполнение последнего шага. Проверить отказ либо консервативный порядок на границе допуска. Фиксированная writeback-проекция должна отказать для нескольких latch.
- [ ] Проверить replay BIR и совпадение памяти при восстановлении. Физические события и retirement требуют отдельной проверки.

Исходники просмотрены на указанном HEAD с локальными изменениями. Build, restore, тесты, runtime и qualification — NotRun.

## C185 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Входы Synthetic на Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C185. [Передача C185](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c185--fg-04--m08).

- [ ] Проверить отдельные вспомогательные функции с локальным Add, Multiply, And, Or, Xor и вычитанием нуля. Для `n = x & 3` проверить `n += 2` с границей 5, `n *= 4` с границей 12, `n |= 4` с границей 7. Для `n = x & 7; n &= 4` проверить консервативную границу 4. Сверить порядок вычисления.
- [ ] Проверить поддержанные составные сдвиги, беззнаковое деление и остаток на степень двойки, инкремент с исходной границей меньше 16. Проверить границу 16 и консервативное снятие факта при декременте или неизвестном обновлении.
- [ ] Сверить отказ `Array.Copy` с `InvalidDataException` при неизвестной границе или границе 17. Проверить оба банка, snapshot при перекрытии и видимость записи на retirement. Сверить BIR и отказ за пределами профиля.
- [ ] Проверить вложенное обновление `uint n = 16; uint x = (n /= 2u);` и postfix-выражение. Если lowering принимает форму, значение выражения и новое значение локала должны различаться согласно C#. Факты для обычного выражения не должны повторно применять обновление. Проверить снятие битового и числового фактов при неизвестном эффекте.

Исходники просмотрены на указанном HEAD с локальными изменениями. Build, restore, тесты, runtime и qualification — NotRun.

## C186 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Входы Synthetic на Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C186. [Передача C186](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c186--fg-0307--c06).

- [ ] Для `i < (input & 7) + 1` и `i < 1 + (input & 7)` сверить верхнюю границу 8, число проходов при шаге 1 и ordinal формального входа. Для `i < (input & 15) - 2` сверить верхнюю границу 13 и нулевые проходы при отрицательном пределе.
- [ ] Для расширенного byte с `+ 1` сверить максимум 256, для sbyte с `- 1` максимум 126 и отрицательную нижнюю границу. Проверить включающий предел и другой положительный шаг через `RamInductionRange`.
- [ ] Проверить несовпадающий ordinal, заменённый оператор или константу, неверный порядок и тип, переполнение Int32, изменяемый вход и неподдержанный физический вид. Сверить отказ исходного CFG, BIR и HWIR на соответствующей границе. Проверить отказ динамического убывающего цикла.

Исходники просмотрены на указанном HEAD с локальными изменениями. Build, restore, тесты, runtime и qualification — NotRun.

## C187 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

- [ ] Проверить signed phi первичного и дополнительного счётчиков одного заголовка, Add/Sub, умножение на литерал, Copy/UnaryPlus. Сверить исходный CFG, BIR и прогрессии календаря.
- [ ] Для i=0..3, j=2 с шагом 2 получить a=i+j=2,5,8,11. Проверить RAW a+3 → a с расстоянием 1, обратный WAR, WAW и отсутствие ложных конфликтов. При j=8−i проверить постоянный адрес.
- [ ] Проверить отказ составного доказательства при переполнении промежуточного узла без независимой маски, разных заголовках и переменном множителе. Проверить staged multi-latch и отказ fixed-II при нескольких latch.
- [ ] Сверить точные issue/capture и retirement, видимость записи, forwarding, backpressure и физические такты при конфликтах банков.

## C188 · FG-03/07 · C06 · Synthetic/NotRun

- [ ] Для `(input & 7)*2+1` проверить максимум 15, для `16-2*(input & 7)` диапазон 2..16, для byte * 2 - 1 максимум 509. Проверить отрицательный множитель sbyte и число проходов.
- [ ] Проверить переполнение промежуточного узла до последующей компенсации, глубину более восьми операций, два формальных входа, неверный ordinal и несовпадение формы HWIR. Проверить отказ динамического убывания.
- [ ] Сверить независимые доказательства исходного CFG, BIR и физического контроллера. Проверить retirement и видимость записи на допустимых пределах.

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C173–C188. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.

## C189 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

- [ ] Сверить исходный CFG, BIR и календарь для i0=0, stride=1, j0=4, j_next=i+5 и j0=7, j_next=6−i. Проверить j=4..7 и 7..4, прямой j_next=i при j0=−1 и адрес j+1.
- [ ] Проверить несовпадение seed, post-update, overflow последнего latch, alias и преобразование latch. Проверить RAW/WAR/WAW с d=1, физические issue/capture, forwarding, видимость записи и retirement. Staged требует доказательства всех latch, fixed-II — один latch.

## C190 · FG-03/07 · C06 · Synthetic/NotRun

- [ ] Проверить a=input&7; b=a*2+1; i<b с верхней границей 15 и независимые проверки CFG/BIR/HWIR.
- [ ] Проверить отказ при мутации, ref escape, compound assignment, ветвлении, другом блоке и неоднозначном присваивании. Сохранить проверки цепочки C188 и отказ при несовпадении формы.

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C173–C190. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.

## C192 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Владелец Core QA. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C173–C190 и C192. [Передача C192](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c192--fg-0307--c06).

- [ ] Для `i < (input & 7) + (input & 3)` проверить интервал 0..10 и максимум 10 проходов от нуля с шагом 1. Для `i < (input & 15) - (input & 3)` проверить консервативный интервал −3..15 и фактические значения 0, 4, 8, 12. Сверить исходный CFG, BIR и HWIR, включая повторное чтение сохранённого кандидата.
- [ ] Повторить с двумя локалами одного блока, расширением byte/sbyte и отрицательным множителем-константой. Проверить отказ при другом символе, изменённом ordinal, подмене физического входа, переменном множителе, превышении глубины или бюджета и переполнении до последующего вычитания.
- [ ] Сверить число проходов, итоговый образ банка и retirement при нулевом и максимальном числе итераций, включая остановку по enable. Для C189 отдельно проверить сохранение консервативного конфликта при независимом доказательстве адреса маской.

## C193 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Владелец Core QA. HEAD `1be695d8634f2449c4db915860065c867899975a`; локальные изменения включают C193 в source, BIR и calendar. SourceReviewed; focused QA, build, restore, runtime и qualification — NotRun. [Передача C193](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c193--fg-03040711--m13a17).

- [ ] Проверить зависимую цепочку `i=0..3`, `j0=4; j_next=i+5`, `k0=3; k_next=j` с latch-порядком `k`, `j`, `i`; проверить календарные значения и конфликт адресов для старых и новых значений. Сверить исходный CFG, BIR и календарь.
- [ ] Проверить принятие RAW на расстоянии d=1: write `k+1`, read `k`; также проверить обратный WAR и WAW, банковские конфликты, физические issue/capture, forwarding, видимость записи и retirement. Проверить staged multi-latch и границу fixed-II.
- [ ] Проверить отказ при неверном seed, цикле в цепочке, signed Int32 overflow, неоднозначном или переупорядоченном latch и преобразовании, не сохраняющем identity. Глубина более 8 и неподдержанные формы должны остаться отказом.

## C194 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Владелец Core QA. HEAD `1be695d8634f2449c4db915860065c867899975a`; локальные изменения включают C194 в source/BIR/HWIR. SourceReviewed; focused QA, build, restore, runtime и qualification — NotRun. [Передача C194](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c194--fg-0307--c06).

- [ ] Для `i < (((input & 15) + 1) & 7)` проверить, что inner interval полностью доказан до внешнего mask и итоговый предел равен 7; сверить исходный CFG, BIR и HWIR. Проверить, что direct `input & 7` и C192 выражения продолжают работать.
- [ ] Проверить отказ при двух формальных входах, неподдержанной inner operation, signed Int32 overflow до outer mask, невалидной физической форме и несовпадении формы BIR/HWIR. Внешняя маска не должна скрывать overflow внутреннего выражения.

## C195 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Core HEAD `1be695d8634f2449c4db915860065c867899975a`; локальные изменения включают C195 source/BIR/calendar. SourceReviewed; проверки ниже Synthetic/NotRun. [Передача C195](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c195--fg-03040711--m13a17).

- [ ] Проверить `j0=2; j=i`, `i=0..3`: календарные адреса `2,0,1,2`, точное self-overlap и минимальное положительное расстояние `d=3`. Проверить `j0=0`: `0,0,1,2` и `d=1`. Сверить исходный CFG, BIR `TransactionBlockOrder` и календарь.
- [ ] Проверить один trip с seed `3`, latch `j_next=5`, depth 4: адресный диапазон содержит только cell 3, не tail 5. Проверить cross example `j=3,5,6,7` и `k=2,3,4,5`: `j[0]=k[1]=3`, расстояние `d=1`, и сверить оба exact calendar порядка.
- [ ] Проверить in-bank exceptional seed при доказанном source alignment и latch order. Проверить staged с несколькими согласованными latch и отказ fixed-II для нескольких latch. Проверить out-of-bank seed, неверный latch порядок, signed overflow и отдельную recurrence без alignment proof как типизированный refusal либо консервативный fallback. Сверить bank conflicts, forwarding, write visibility и retirement.

## C196 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Core HEAD `1be695d8634f2449c4db915860065c867899975a`; локальные C195–C196 source/BIR/HWIR. SourceReviewed; проверки ниже Synthetic/NotRun. [Передача C196](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c196--fg-0307--c06).

- [ ] Проверить `(input & 255) >> 33`: signed Int32 arithmetic shift count mask к 1 и максимум 127. Проверить `((input & 7) >> -1) + 1`: отрицательный literal остаётся точной signed константой, эффективный count 31 и максимум 1. Сверить source expression, ordered BIR и HWIR `ashr32_mask5`.
- [ ] Проверить variable shift count, неверную signedness, неожиданный тип/ширину и BIR/HWIR opcode mismatch как типизированный отказ. Сверить одинаковый результат `checked` и `unchecked` для поддержанного `>>` после C198.

Редактор Codex Core. Владелец проверок Core QA. Точные focused runner/commands не назначены в рамках этой передачи. Build, restore, тесты, runtime и qualification — NotRun.

## C198 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Core HEAD `3a658c45104a24dddb0474f4afb2d6c8136be53f`; проверен commit diff для source CFG, BIR и HWIR. SourceReviewed; ожидаемые результаты Synthetic/NotRun. [Передача C198](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c198--fg-0307--c06).

- [ ] Проверить `i < ((input & 7) << 2)` при bounded signed Int32 input: source interval и bound должны быть `[0,28]`; сверить исходный CFG, BIR `TransactionLoopBound.Derive` и физический validator `RamControlBinding.ValidatePhysical`.
- [ ] Проверить literal count masking: `(input & 1) << 32` эквивалентен count 0 и даёт `[0,1]`; `(input & 1) << -1` использует count 31 и должен отказать по signed Int32 диапазону. Проверить HWIR `shl32_mask5` и ожидаемый типизированный refusal при widened interval overflow.
- [ ] Сверить `checked((input & 7) << 33)` и `unchecked((input & 7) << 33)` с одинаковой границей `[0,14]` и маскированием count до `[4:0]` в clocked SystemVerilog. Проверить, что outer mask не скрывает signed wrap в `(((input & 1) << -1) & 7)`.
- [ ] Проверить variable count, two formal inputs, неправильную signedness/type/width и BIR/HWIR opcode-envelope mismatch как типизированный отказ. Убедиться, что unrelated shift-right C196 behaviour сохраняется.

Редактор Codex Core. Точный focused runner/command для C198 не установлен. Build, restore, тесты, runtime и qualification — NotRun.

## C199 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local changes in shared `OwnedScalarExpressions.cs` planner and `RoslynScalarEffectPreflight.cs` consumer. Core QA owns vectors. Status `SourceReviewed`; all cases below `Synthetic/NotRun`. Focused command not identified. [Передача C199](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c199--fg-04--m08).

- [ ] In one same-Compilation source-owned pinned helper test `int n=0; switch(mode) { case 0: n=7; goto case 1; case 1: n+=1; goto default; default: n+=8; break; } return n;`, with `Array.Copy(src,si,dst,di,count)` where `count` is the helper result. Expect helper results 16/9/8 for mode 0/1/other, maximum count 16, exact source-order lane evaluation, guards for lanes 0–15, source reads before writes, and inactive lanes retaining the admitted no-op behavior.
- [ ] Check `goto case` to a multi-label section and `goto default` against their exact same-switch bound target. Check a cycle, unknown label, conditional goto, nested-switch goto to an outer switch and any pattern-label destination as typed refusal. An unsupported transfer must not yield a smaller count bound.
- [ ] Check participating sections with local declarations and expansion over the section-step budget as typed refusal. Check a separate nonparticipating section with an independent local declaration does not block a valid goto chain. Check ordinary switches, existing return/break joins, helper substitutions and direct scalar lowering retain their prior results.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C208 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local cleanup; source changes are in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. `SourceReviewed`; vectors below `Synthetic/NotRun`. Focused runner not identified. [Передача C208](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c208--fg-03-07--c06).

- [ ] With one exact signed Int32 formal, check `(input & 3) | ((input & 3) << 3)` and the corresponding XOR; expected conservative result interval `[0,31]`. Compare against existing single-literal forms and confirm those retain their tighter bound.
- [ ] Require both dynamic operands to be recursively proven nonnegative from the same formal ordinal. Mixed formal ordinals, possibly negative operand, mismatched type/width/signedness, unsupported expression or cap excess must retain typed refusal.
- [ ] Verify source CFG, ordered BIR and physical HWIR independently derive the all-bits-below-highest-plausible-bit mask envelope and agree on the maximum. Physical operation identity/order mismatch must refuse.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C209 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local proofs in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`; expected cases below `Synthetic/NotRun`. Focused runner not identified. [Передача C209](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c209--fg-03-07--c06).

- [ ] Check optional possible-bit positions propagate from nonnegative literal `&` through certified signed Int32 `<<`, `>>`, and `>>>`, including masked counts and effective zero. Check OR/XOR union known positions and contiguous-mask fallback when positional evidence is missing.
- [ ] For `(input & 3) | ((input & 3) << 3)` and XOR counterpart, expect positions `0b00011 ∪ 0b11000` and exact maximum 27 (`[0,27]`), refining the prior contiguous envelope `[0,31]`. For `((input & 2) << 33) | 1`, count masks to 1 and upper bound is 5.
- [ ] Verify arithmetic operations and complement drop positional information. Preserve sign, evaluation order, intermediate overflow and exact witness `Maximum`. If the result changes a saved wider bound, require a regenerated report/certificate under the applicable pins; schema and admission policy remain unchanged.
- [ ] Mismatched shift envelope, wrong operation order, overflow or mismatched witness maximum must refuse. Runtime and qualification remain unverified.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C210 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local C209/C210 source proof changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`; vectors below `Synthetic/NotRun`. Focused runner not identified. [Передача C210](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c210--fg-03-07--c06).

- [ ] With signed Int32 dynamic AND operands independently proven nonnegative from one exact formal, check `(input & 13) & ((input & 7) << 1)`; the masks are 13 and 14, their intersection is 12, and expected maximum is 12.
- [ ] Check literal AND operand order `(input & 13)` and `(13 & input)` through C#, BIR and HWIR. Check `((input & 13) & ((input & 7) << 1)) | 2` gives maximum 14.
- [ ] Possibly negative operand, mixed formal ordinals, type/width/signedness mismatch or mismatched physical maximum must retain typed refusal. Preserve source order and the existing conservative fallback when MayBits are absent.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C213 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local `RamInductionAddress.cs` changes. Status `SourceReviewed`. Core QA owns focused runner selection. [Передача C213](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c213--fg-03040711--m13a17).

- [ ] For `i=0..7`, check `(2*i+1)&5` gives `[1,1,5,5,1,1,5,5]` and self distance 1. Check both mask operand orders, literal affine stages, reverse subtraction and signed endpoints.
- [ ] For eight trips, `(i+1)&3` to `i&3` gives positive distance 1. The reverse gives 3. Compare finite enumeration, same-phase overlap and shorter horizons.
- [ ] Check sparse and contiguous masks, ordered SSA copies/transfers and the 32-node resolution limit. Preserve conservative ordering for unknown sources, unbound transfers, out-of-range masks and signed stage overflow. Check capture, forwarding, commit and retirement edges.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C212 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core `374378cbe755d6fa1b3adcd5c908c45c84b67678` (calendar), `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` (matrix/phase). SourceReviewed. Core QA owns focused runner selection. [Передача C212](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c212--fg-03-04-07-11--m13a17).

- Through full BIR writeback, check `i & 3` and `3 & i` for start 0 and stride 1. Four trips give no positive self distance, five or eight give 4. With stride 2 and `i & 7`, expect 4 after five trips. Include negative start, descending stride, stationary residue, depth 64, two unequal periods and a masked index crossing a phase transfer.
- Depth 8 and eight trips, `q=i`, `r=i&3`. Expect same-phase overlap, q→r distance 4, r→q absent. For a constant zero producer and r consumer, four trips give no positive distance, five give 1. Reverse direction gives 1 at four trips. Include affine prefix exceptions followed by stationary and descending tails. Compare all results to an independent finite enumeration.
- Keep order for unknown source, sparse mask, unbound transfer, header access, oversized mask or unproven induction. Check hidden earlier overlap after a disjoint write, read data/guard dependencies, forwarded capture→read, read→capture, commit→capture, fixed-II conflict refusal, stalls and last commit before done.

## Core QA build evidence · CS0136/C215 · BuildConfirmed Debug

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local C214/C215 and name-scope fixes. The Core owner ran the authorized commands below with `--no-restore`. Initial Roslyn compilation reported two CS0136 errors in `TransactionLoopBound.cs` at lines 235 and 259. The enclosing arithmetic `amount` was renamed to `literalAmount` in that file and `TransactionFsmBir.cs` before the successful rerun.

| Command | Result |
| --- | --- |
| `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` | Exit 0, 0 errors, 1148 warnings |
| `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` | Exit 0, 0 errors, 1047 warnings |
| `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` | Exit 0, 0 errors, 1896 warnings |
| `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225a2358a81b3ac5147fee5b93643355ae17` | Exit 0, 0 errors, 6114 warnings, 25.73 s |

The first three successful builds confirm the named Debug projects at `2b4ab22` plus local changes. The CLI rerun confirms Debug compilation at `58aa225`. C215 vectors remain `Synthetic/NotRun`. Tests, runtime, qualification and restore remain `NotRun`. No focused C215 dispatcher or command was identified. [Core/HB handoff](roadmap/RepairPlan/handoff-core-hb.md#core-qa-build-evidence--cs0136c215--buildconfirmed-debug).

## C218 · FG-04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216/C217/C218 changes. C218 calendar proof is in `RamInductionAddress.cs`. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C218](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c218--fg-040711--m13a17).

- [ ] Check `(i&3)+4` and `(i&3)|4` for eight trips. They coincide in every phase and repeat at distance 4. Check `(i&3)^1` to `i&3` for minimum positive distance 1 and `(i&3)|1` for self distance 1.
- [ ] Exercise constant AND/OR/XOR in either operand order and nonnegative outer lane additions. Compare normalized `((source & mask) ^ flip) + offset` with ordered source and BIR evaluation. Include sparse masks and carry into selected bits.
- [ ] Check depth ≤64, periodic horizon ≤131, disjoint low/high lanes and mixed ring/affine accesses. Unsupported layouts, invalid offsets or unknown source must retain baseline order. Verify forwarding, commit and retirement edges.

The authorized CLI Debug build passed at `58aa225` plus local C216/C217/C218 changes. The command `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` returned exit 0, 0 errors, 2059 warnings, 9.14 s. `BuildConfirmed` applies to this build. Functional vectors remain `Synthetic/NotRun`. Tests, runtime, qualification and restore remain `NotRun`.

## C217 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216/C217 changes. Source proof changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C217](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c217--fg-0307--c06).

- [ ] Check `(~(x & 7)) ^ (~(x & 3))` and `(~(x & 3)) ^ (~((x & 1) << 2))` for signed Int32 operands from the same exact formal. Both yield conservative `[0,7]`.
- [ ] Compare source, BIR and HWIR proofs using the complemented signed minima to bound the nonnegative XOR result. Mixed-sign operands, mixed formals, dynamic negative OR and a mismatched physical shape or maximum must refuse.
- [ ] Confirm existing literal and nonnegative profiles remain supported. Check the final loop cap and preserve typed refusal on intermediate overflow.

The authorized CLI Debug build passed at `58aa225` plus local C216/C217 changes. The command `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` returned exit 0, 0 errors, 2195 warnings, 8.30 s. `BuildConfirmed` applies to this build. Functional vectors remain `Synthetic/NotRun`. Tests, runtime, qualification and restore remain `NotRun`.

## C216 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216 changes in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`, `TransactionBlockOrder.cs` and `RamInductionAddress.cs`. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C216](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c216--fg-03040711--m13a17).

- [ ] With `i=0..5`, `k0=3`, `j0=1`, `z0=2`, read old values before `z=j`, `j=2*k+i`, `k=i`. Check `z=[2,1,6,1,4,7]` and `z&3=[2,1,2,1,0,3]` with self distance 2. Horizons 1 and 2 have no positive self distance. Horizons 3 and 4 give 2.
- [ ] Compare unary and composite source/BIR proofs for three exceptional visits and the affine tail, including inputs with two exceptional visits. Compare `ThirdSeed`, tail and finite calendar against independent enumeration, including ring/affine pairs and sparse-mask carries.
- [ ] Check signed intermediate overflow, last latch overflow, unsupported transfers and more than three exceptional visits. Preserve refusal or conservative ordering when proof fails. Check phase order, forwarding, commit and retirement.

The authorized CLI Debug compilation is `BuildConfirmed` on the recorded working tree. No focused C216 runner or command was identified. Build evidence does not establish functional correctness. Tests, runtime, qualification and restore remain `NotRun`. [Build evidence](#c216-cli-debug-build-evidence).

The subsequent CLI Debug build with C216 and C217 local changes also passed at `58aa225` with 0 errors and 2195 warnings in 8.30 s. The exact command and scope are recorded in [C217](#c217--fg-0307--c06--syntheticnotrun).

## C216 CLI Debug build evidence

Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216 changes. The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal`. Exit 0, 0 errors, 3207 warnings, 19.53 s. `BuildConfirmed` applies to this CLI Debug build only.

## C215 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local `RamInductionAddress.cs` changes. Status `SourceReviewed`. Core QA owns focused runner selection. [Передача C215](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c215--fg-03040711--m13a17).

- [ ] With `i=0..7`, `k0=3`, `k_next=i`, `j0=1`, `j_next=2*k+i` using old values, check `r=j&3` gives `[1,2,1,0,3,2,1,0]` and self distance 2. Two trips have no positive self distance. Three trips give 2.
- [ ] Check both mask operand orders, two exceptional visits, stationary and descending tails, sparse masks with carries into selected bits, and mixed ring/affine accesses. Compare same-phase overlap and directed distances against finite enumeration.
- [ ] Check the 32-node resolution limit, invalid source/transfer, out-of-range mask and signed intermediate overflow. Preserve conservative ordering when proof fails. Check capture, forwarding, commit and retirement ordering.

Proposed expected values for the existing C215 comparison, pending Core QA acceptance

- For the stated eight trips, raw j is [1,6,1,4,7,10,13,16]. With r=j&3 and q=i&3, r is [1,2,1,0,3,2,1,0] and q is [0,1,2,3,0,1,2,3]. No same-phase overlap. Both r→q and q→r have nearest positive distance 1.
- With sparse masks r=j&5 and q=i&5, r is [1,4,1,4,5,0,5,0] and q is [0,1,0,1,4,5,4,5]. No same-phase overlap. Both directed distances are 1 and r self distance is 2. Retain the raw residue through the tail for carries.
- For two trips r=j&3 has no self collision; at three trips the first and third cells match at distance 2. These are source-derived expectations for the existing request. The runner must independently compare the finite sequences and the produced schedule.

Working-tree production pin at review time `src/CircuitWeave.Orchestration/RamInductionAddress.cs` SHA-256 `BAA4A42553823452252633F1DD44AD245999D8C1382B4487644DFAF4CEB339C1`. No focused C215 dispatcher or command was identified. Core QA owns the finite-enumeration comparison and refusal vectors above.

Adjacent runner for local projection entry checks only

```powershell
dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --ram-bir-replay
```

Source review shows `Run(replayOnly: true)` calls `CheckWritebackProjectionEntry` before returning. This checks straight-line refusal for a branched body and cancellation at the projection entry. It does not execute the C215 finite-enumeration comparison or establish ring-distance correctness. Matching Release outputs are required. The C215 focused command remains unavailable.

Debug compilation of the named projects is `BuildConfirmed` for the working tree recorded in [Core QA build evidence](#core-qa-build-evidence--cs0136c215--buildconfirmed-debug). Release, restore, tests, runtime and qualification remain `NotRun` for this pool.

## CS0136 · Core QA recheck · BuildConfirmed Debug

Core QA owns a focused recheck of the source changes in `TransactionBoundaryProjector.cs`, `RamControlBinding.cs`, `TransactionFsmBir.cs` and `TransactionLoopBound.cs`. Review local name scopes and the earlier diagnostics against the current revision and working diff. An actual build requires explicit user authorization. Build confirmation is recorded separately.

Редактор Codex Core. HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2`, source review of the current local diff. In `TransactionFsmBir.cs` the enclosing pattern now uses `literalAmount` at line 235, resolving the previously identified conflict with child shift `amount` names. In `TransactionLoopBound.cs` the enclosing literal now uses `literalAmount` at line 372, with its arithmetic uses renamed consistently. The two child shift blocks retain their separate `amount` locals. The previously identified name collision is resolved in the reviewed source. The owner subsequently recorded successful Debug builds in [Core QA build evidence](#core-qa-build-evidence--cs0136c215--buildconfirmed-debug). `TransactionBoundaryProjector.cs` now uses `scalarArgument` for the copy argument. `RamControlBinding.cs` now uses `shiftAmount`, `maximumBits` and `provenRange` in the reviewed branches. No compiler diagnostics were collected in this review. Further builds require authorization.

## C214 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs` changes. Status `SourceReviewed`. Core QA owns focused runner selection. [Передача C214](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c214--fg-03-07--c06).

- [ ] Check `(x & 7) * (x & 3)` → `[0,21]` for two nonliteral operands from one exact formal. Check `((x & 7) - 4) * ((x & 3) - 2)` → `[-6,8]` and `((x & 3) - 4) * ((x & 1) - 2)` → `[1,8]` as intermediate intervals.
- [ ] Check the four Int64 endpoint products, signed Int32 limits and final maximum cap independently in source, BIR and physical validation. Drop positional-bit information after multiplication. Reject mixed formal ordinals, incompatible types and mismatched physical maximum.
- [ ] Reject an overflowing product before an outer mask can hide it. Confirm existing literal multiply, ordered operands and typed refusals remain intact. A negative intermediate interval alone does not establish an admissible final loop bound.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C211 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `0a840f90349ec17604135c120ff9fa3b59b9fa06` plus local BIR/HWIR changes in `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`; vectors below `Synthetic/NotRun`. Focused runner not identified. [Передача C211](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c211--fg-03-07--c06).

- [ ] With signed Int32 dynamic AND operands independently proven from one exact formal and at least one proven nonnegative, check `(~input) & (input & 7)` → `[0,7]` and `((input & 7) - 4) & ((input & 3) << 1)` → `[0,6]`.
- [ ] For a negative-capable operand, use known MayBits or `uint.MaxValue` when positional precision is absent; do not cap by that operand's signed maximum. Cap result by the intersection mask and every nonnegative operand maximum; lower bound stays 0.
- [ ] Two possibly negative operands, mixed formal ordinals, intermediate overflow or modified physical shape/maximum must refuse. Literal AND and strict OR/XOR behavior must remain unchanged.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C207 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local source/BIR/calendar changes in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` and `RamInductionAddress.cs`. Status `SourceReviewed`; vectors below `Synthetic/NotRun`. Focused runner/command not identified. [Передача C207](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c207--fg-03-04-07-11--m13a17).

- [ ] Check at most two distinct signed Int32 old phi in one header and at most eight ordered Add/Sub/Mul stages total. Multiplication must be by a nonzero literal; reverse subtraction is allowed. Check per-path recursion depth 8, slope-stage cap ±`uint.MaxValue`, and signed Int32 at actual first/second/penultimate/last input samples; the last sample is the RHS for the final latch.
- [ ] For `i=0..4; k0=3; k_next=i; j0=1; j_next=2*k+i` ordered before both updates, expect `k=[3,0,1,2,3]`, `j=[1,6,1,4,7]`, footprint `{1,4,6,7}`, final j latch 10 outside the footprint and j self distance 2. Check reverse subtraction `j_next=7-(2*k+i)` for sign.
- [ ] Companion `q=3*i+1` yields `[1,4,7,10,13]`, overlaps `j` at `t=0`, has `q→j` minimum positive distance 2 and no positive `j→q` dependence. BIR must compare computed prefix samples across staged latches as well as stage/input structure.
- [ ] Require at most one exceptional source sample and two destination samples. Third phi, variable/zero factor, two-prefix source, signed overflow, reordered old phi, reassociated expression or unequal staged latch transform must refuse or preserve conservative conflict. Fixed-II remains single-latch.
- [ ] Check source IDs and ordered transform identity across staged latches, delayed latch/writeback visibility, forwarding and retirement. Runtime/scheduling qualification remains unverified.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C203 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d`; source changes in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` and `RamInductionAddress.cs`. Status `SourceReviewed`; vectors below `Synthetic/NotRun`. Focused runner/command not identified. [Передача C203](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c203--fg-03-04-07-11--m13a17).

- [ ] Check one recurrence dependency × nonzero signed Int32 literal in either operand order, with optional signed literal add/subtract including literal minus product. Prove raw multiply and final RHS signed Int32 ranges from actual body source endpoints and final latch; preserve exact predecessor and old-phi order.
- [ ] For `i=2..5; j0=1; j_next=2*i-3` before `i++`, expect body addresses `[1,1,3,5]`, footprint `{1,3,5}`, final latch 7 outside the footprint and self dependence distance 1. Companion `q=2*i-3` yields `[1,3,5,7]`; same-phase overlap is `t=0`, `q→j` distance 1, and no positive `j→q` dependence.
- [ ] Check equal transforms at all staged latches and fixed-II refusal unless there is one latch. Check negative multiplier, reverse subtraction and signed stage overflow. In the C197 exceptional-source chain, exercise scaled affine continuation and final latch range.
- [ ] For one trip with `j_next=int.MaxValue*i+3`, require raw product overflow refusal/conservative conflict even though unchecked wrap could produce 1. Verify existing enabled-edge pending write, forwarding/commit visibility and retirement ordering.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C204 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local changes include `TransactionFsmBir.cs`, `TransactionLoopBound.cs`, and `RamControlBinding.cs`. Status `SourceReviewed`; expected vectors `Synthetic/NotRun`. Focused runner/command not identified. [Передача C204](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c204--fg-0307--c06).

- [ ] With one signed Int32 formal, verify exact folded signed literal counts: `input >>> 20` → `[0,4095]`, `input >>> -1` (effective 31) → `[0,1]`, and `(input & 255) >>> 33` (effective 1) → `[0,127]`. Check direct input and a source-proven same-block local alias where supported.
- [ ] Verify effective count 0 preserves a previously proven representable signed expression interval; full signed Int32 input with effective count 0 or 16 must refuse because the loop bound exceeds the cap. Variable count, multiple formals, mismatched type/signedness or unsupported aliases must refuse.
- [ ] Compare source proof, ordered BIR `Reinterpret` → `ShiftRight` → `Reinterpret`, and physical signed bitcast → `lshr32_mask5` → unsigned bitcasts. Require matching origin/formal ordinal and exact shape; malformed/reordered shape or mismatched physical maximum must refuse.
- [ ] RTL behavior, runtime, production admission and qualification remain unverified.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C197 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Владелец проверок Core QA. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; source changes in `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` include `SecondSeed` carried separately from affine `TailFirst`. SourceReviewed only; no runtime/scheduling evidence. [Передача C197](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c197--fg-03040711--m13a17).

- [ ] Проверить `i=0..4; j0=4; k0=2; k=j; j=i`: `j=[4,0,1,2,3]`, `k=[2,4,0,1,2]`. Сверить source CFG и BIR calendar: нет within-phase совпадений; RAW `j→k` имеет `d=1`, self `k` имеет `d=4`, `k→j` имеет `d=3` (`k[0]=j[3]=2`).
- [ ] Проверить 0, 1 и 2 actual trips, exact occupied cells, prefix seeds и affine continuation. Проверить последний latch overflow вне адресного диапазона: one trip, depth 4, `j0=int.MaxValue-1; k0=3; use bank[k]; k=j+2; j=i`; body footprint остаётся `{3}`, но final latch RHS `k` выходит за Int32 и proof отказывает. Контроль `k=j+1` даёт законный `int.MaxValue` latch RHS вне footprint.
- [ ] Проверить >2 exceptional prefixes, reversed/misaligned source recurrence, out-of-bank addresses и неподдержанный update/order как typed refusal/консервативный конфликт. Stationary или reversed affine tail не считать отказом только из-за нулевого/отрицательного шага, если in-bank endpoints и exact steps доказаны.
- [ ] При depth 4 и адресах `k=[2,4,0,1,2]` использовать `j` только как скаляр. Второй seed `4` — единственный адрес вне банка. Сверить типизированный отказ для C# и отдельно для проверки сохранённого BIR, до вычисления битовой маски банка.
- [ ] Сверить staged и fixed-II допуск на одной unconditional latch/header форме, включая branch-folded исходные ветви в реальные BIR phases. Проверить pending forwarding/commit/done на enabled edge и сохранение порядка retirement при stall/enable.

Точный focused runner/command не установлен. Build, restore, тесты, runtime и qualification — NotRun.

## C200 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local source diff in `RoslynMemoryIndexDataflow.cs`. Owner Core QA. `SourceReviewed`; vectors below are `Synthetic/NotRun`. Focused runner/command has not been identified. [Передача C200](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c200--fg-04--m08).

- [ ] Root CFG: `int count = 8; if (mode) count = 15; count++; Array.Copy(src, si, dst, di, count);`. The joined old bound is 15, after standalone unchecked builtin non-lifted Int32 `++` the bound is 16. Verify allocated lanes are guarded by `lane < count`, actual count is evaluated once at its source-order argument position, all active source reads precede writes, and inactive lanes retain their specified no-op behavior.
- [ ] Previous bound 16 followed by `count++` must not produce an accepted copy bound. Unknown or absent input fact, alias/ref mutation, checked increment and decrement must not manufacture a numeric upper bound. An increment used as a value inside an expression or later argument is outside this exact standalone transfer.
- [ ] Compare prefix `++count;` and postfix `count++;` when the result is unused. The same incoming bound should yield the same numeric fact, while possible-bit facts remain conservative.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C201 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. Core QA owns vectors. Status `SourceReviewed`; expected results below `Synthetic/NotRun`. Focused command not identified. [Передача C201](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c201--fg-0307--c06).

- [ ] Check `i < ((input & 3) | 8)` for signed Int32 input: expected range `[8,11]` and loop maximum 11. Check `(input & 7) ^ 4`: conservative range `[0,7]`, loop maximum 7. Check nested OR/XOR with the same formal ordinal and instruction order.
- [ ] Require one nonnegative Int32 literal and one recursively bounded nonnegative operand. Negative literal, variable second operand, mixed type/width/signedness, a second formal input and a negative operand range must preserve typed refusal. `(input & 3) | 65536` exceeds the loop limit and must refuse.
- [ ] Check direct source analysis, exact ordered BIR and independent physical HWIR range reconstruction. Unsupported opcode/envelope, reordered or unavailable operand, and a mismatched physical maximum must refuse. Do not treat an OR/XOR substitution that preserves the conservative maximum as a semantic-digest check.
- [ ] Verify `or` and `xor` have SystemVerilog lowering in `ClockedRegisterSystemVerilogEmitter`; RTL execution and equivalence remain unverified.

Build, restore, tests, runtime and qualification remain `NotRun`.

## Current source tuple refresh · HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf` · owner inputs still NotRun

Source hashes are working-tree SHA-256 values captured during this read-only refresh. The Core owner thread is still active on C161 and has not replied to the targeted request for C3–C6 and FG-05/06 runner/input owners. The queue contains C197–C198 vector requests from Core QA, both Synthetic/NotRun; no exact focused command was supplied. Existing test dispatchers expose only the previously inventoried FG switches. F00 replies from HB/Host and Studio still report no shared export-byte run or independent custody context. Earlier direct owner replies and runner inventory remain tied to their noted evidence boundaries; no tests/build/restore ran.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 81489313BF99799CFE9DEE6230C553F4EF11C0BFBD5939CB572A4D4B037540A3
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 51A76FE4856855BE5550DCB50F0939FEDA54D7E541CD8C60ACE2BDCE01F36413
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 3833B34874A013CDACE57E59316DA6583283356B81143373ACAB8D83C8750E95
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs D955E7219B82C13E7A0B4053579A6BF6DA93B0957BDDF09587A0CE9D755C5B90
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5
src/CircuitWeave.Frontend.Roslyn/Behavioral/ImmediateReadProjection.cs 2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781
src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs 17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs 8F44B401FB56FEE97971A9F30853567E42FD7733CEC9AB7495F7636C725E4393
src/CircuitWeave.HWIR/HardwareIrStructuralPreflight.cs 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56
src/CircuitWeave.HWIR/BankedRamDesignCodecV2.cs F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 2E8D8FE5DE08BDE373DB68C6C61852B1F6AC05057382648E942F8BD0792C9A4A
```

### Core QA owner recheck · HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf` · C3–C6/C197–C198/FG-05/06 · NotRun

The RepairPlan test owner rechecked the current queue read-only. No focused runner command exists for C197/C198; the requested vectors remain Synthetic/NotRun. C3–C6 still have no matching runner or complete accepted vectors/expected BIR/refusal outcomes. FG-05 still lacks an accepted same-AttemptId effectful stage and approved `step.next-pc` resource/capacity rows. FG-06 still lacks validator-owned banked-RAM v0.2 transition/read-enable/collision/initialization/NoChange rules, serializer/digest contract and consumer agreement. The owner did not transfer older Pass results to this HEAD. No tests, build, restore or file edits were performed by the owner.

Current working-tree source SHA-256 snapshot:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 81489313BF99799CFE9DEE6230C553F4EF11C0BFBD5939CB572A4D4B037540A3
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 5476AFEFA52E9292DC84291663437ACBFE65258DC01D9DFDC29A747619485857
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs B51F9B21F04CD558D566D9D50863D044842112FB1D8ACDF6FB13695095CA9DF4
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs D955E7219B82C13E7A0B4053579A6BF6DA93B0957BDDF09587A0CE9D755C5B90
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepMemoryBirProjection.cs E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5
src/CircuitWeave.Frontend.Roslyn/Behavioral/ImmediateReadProjection.cs 2065D707002E6497BA7FD4B9080756571A4202533624DFF9237A7F42B07C2781
src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs 17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23
src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStepSchedule.cs 8F44B401FB56FEE97971A9F30853567E42FD7733CEC9AB7495F7636C725E4393
src/CircuitWeave.HWIR/HardwareIrStructuralPreflight.cs 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56
src/CircuitWeave.HWIR/BankedRamDesignCodecV2.cs F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 2E8D8FE5DE08BDE373DB68C6C61852B1F6AC05057382648E942F8BD0792C9A4A
```

### Core QA owner recheck · C199–C201 · HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf` · Synthetic/NotRun

The RepairPlan test owner confirmed by read-only review that C199, C200 and C201 provide scenarios only; no exact focused runner or dispatcher command is present in TEST_TODO or the corresponding handoff entries. The owner reconfirmed C3–C6 still lack focused runners and expected outcomes, and FG-05/06 still lack the accepted resource/capacity inputs and banked-RAM v0.2 semantic/serializer contract. No tests, build, restore or file edits were performed by the owner; no older Pass is transferred to this HEAD.

## C202 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d`; local source changes are owned by parallel implementation agents. `SourceReviewed`; expected vectors below `Synthetic/NotRun`. Focused runner/command not identified. [Передача C202](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c202--fg-04--m08).

- [ ] Check root CFG and source-owned helper `int n=(input & 15)+1; --n;` with all positive incoming cases: expected bound `[0,15]`. Exercise incoming alternatives through `if` and `switch`; check a helper with all returns at least 1 preserves that minimum.
- [ ] Check an early return of zero lowers the caller minimum and does not leave a stale positive bound. Verify the length bound reaches the normal `Array.Copy` lane guards while source reads complete before destination writes.
- [ ] Require incoming lower bound ≥1 and known upper bound ≤16; positive upper alone is insufficient. Zero/unknown lower fact, unknown/over-limit upper fact, checked decrement, ref/alias mutation and decrement used as an expression value must retain typed refusal. A count without proof must refuse; do not broaden this into a ban on standalone signed arithmetic. Compare ordinary helper/root count paths and ensure the transfer uses the old fact for decrement.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C205 · FG-03/04/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `61214961903d6f99810414956c6d39ffa3aa32b6` (base `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d` plus local C205/C206 changes). Source diffs in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` and `RamInductionAddress.cs`. `SourceReviewed`; vectors `Synthetic/NotRun`. Focused runner/command not identified. [Передача C205](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c205--fg-03-04-07-11--m13a17).

- [ ] Check up to eight ordered dependency stages with nonzero literal multiplication, constant add/subtract and reverse subtraction. Preserve the exact old phi; source/BIR normalized transform sequences must match, and each intermediate stage and final latch RHS must remain signed Int32.
- [ ] For `i=0..4; j0=1; j_next=((2*i+1)*3)-2`, expect body addresses `[1,1,7,13,19]`, footprint `{1,7,13,19}`, final latch 25 outside the footprint and self dependence distance 1. Companion `q=6*i+1` overlaps at `t=0`, with `q→j` distance 1 and no positive `j→q` dependence.
- [ ] A one-trip `j_next=((int.MaxValue*i+3)*3)-2` at `i=2` must reject the first overflowing multiply even if later unchecked stages wrap to 1. Reject nine stages, reordered old phi, unequal staged latch transform chains, variable or zero factors and signed overflow. Fixed-II accepts only its single latch; staged requires equal transforms at each latch.
- [ ] Verify enabled-edge pending write visibility, forwarding/commit and retirement order. Runtime and qualification remain unverified.

Build, restore, tests, runtime and qualification remain `NotRun`.

## C206 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `61214961903d6f99810414956c6d39ffa3aa32b6` (base `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d` plus local C205/C206 changes). Status `SourceReviewed`; vectors `Synthetic/NotRun`. Focused runner/command not identified. [Передача C206](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c206--fg-03-07--c06).

- [ ] Check `(~input) & 7` for a bare exact signed Int32 formal followed by a supported cap-proving mask; expected maximum 7. Check `12 - ~(input & 3)` → `[13,16]` and `-((input & 7) - 8)` → `[1,8]`.
- [ ] Check `(-(((input & 1) - 2147483647) - 1)) & 7`: the negate operand may be `Int32.MinValue`, so typed refusal must happen before the following mask. Do not infer safety from unchecked overflow behavior.
- [ ] Compare source/BIR unary op identity and physical signed `not` for complement and signed `sub(0,x)` for negate. Unsupported shape, type/signedness or intermediate range retains typed refusal.

Build, restore, tests, runtime and qualification remain `NotRun`.


### Core QA source index · C202–C214 · historical snapshot · NotRun

Редактор Codex Core. HEAD 58aa225a2358a81b3ac5147fee5b93643355ae17. Индекс уточняет существующие записи и не создаёт новые проверки. Хеши относятся к текущим рабочим файлам с локальными изменениями.

- C202 · FG-04 · Core Frontend · RoslynMemoryAccessAnalysis.cs. Evidence: Lower/upper bound transfer and refusal.
- C203/C205/C207 · FG-03/04/07/11 · Core Frontend/calendar · RoslynMemoryAccessAnalysis.cs; BehavioralStateSnapshotTransitionInterpreter.Addresses.cs; RamInductionAddress.cs. Evidence: Ordered recurrence, signed stage overflow, directed distances.
- C204/C206/C208–C211/C214 · FG-03/07 · Core BIR/HWIR · TransactionFsmBir.cs; TransactionLoopBound.cs; RamControlBinding.cs. Evidence: Signed interval, bitwise/shift and product proof, physical witness refusals.
- C212/C213 · FG-03/04/07/11 · Core calendar/writeback · RamInductionAddress.cs; RamWritebackSchedule.cs; HardwareCompiler.Writeback.cs. Evidence: Finite overlap, directed distance, pending visibility and retirement.

Core QA должен предоставить focused entrypoint и полные typed outcomes для указанных в существующих записях векторов. Точная команда focused запуска пока не установлена. Runtime, RTL и qualification остаются NotRun.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 9298223C97A5ADAE95B1C897BBDF3A970F28A913C92E127F10CF4F34363337C8
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs EFB3E63562B0D75AB3070C33DC9D39FEE9E890701B4A77E4E6DF017E845237F0
src/CircuitWeave.Orchestration/RamInductionAddress.cs BAA4A42553823452252633F1DD44AD245999D8C1382B4487644DFAF4CEB339C1
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs F4E35B012D01FCFF4BC557C5BFC054BB971D2E6C05C64714CAE8038730F3205C
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs F20AA6F4DEB789563B90A3AC25B5D43DC9994ACFD2C56D24993871DFB763F3EF
src/CircuitWeave.Orchestration/RamControlBinding.cs A53C43A64999EAC6861057351B28FADF898DD54E6780CD48E280FCD761408F1A
src/CircuitWeave.Orchestration/RamWritebackSchedule.cs 2751CBA10B188EB486B652052364FF3D5DC0D31911EA4A7E2B77CC5885E73E79
src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs 4CCA294BE17705CADD965F8D7B4880A2FA646DD5857167987EF73D117271F76F
```

### Core QA owner recheck · HEAD af69a84c8af542d003c7b51a0813c03bef988246 · current open pools · NotRun

RepairPlan test owner reports no newly available focused runner for C3–C6 or C215–C218. The CWINT06 dispatcher still has no switches for those vector sets. C216–C229 and C521–C522 now have scenario requests in the queue, while their functional vectors remain Synthetic/NotRun. Core QA read-only recheck confirms C521 has no complete expected BIR/refusal outcome and no exact runner or dispatcher command. C522 is also owned by Core QA and has no dispatcher command or complete expected outcome. Its Roslyn BuildConfirmed result is compilation evidence only. Existing `--ram-bir-replay` is only an adjacent local projection-entry command recorded under C215. It does not cover finite ring/calendar comparison. FG-02/03/04 still need Host same-AttemptId snapshot, independent pins and admitted retirement caller plus the FG-04 Roslyn identity seam. FG-05/06 still need approved resource/capacity inputs and accepted banked-RAM v0.2 semantic/serializer contract with consumer agreement. F00 still lacks identical export bytes through both readers and independent Host context/custody. HB/Host owner read-only recheck at this HEAD confirms that an immutable same-AttemptId CPU/image/source bundle, independent pins and lease/custody/revalidation are not confirmed as available. Host owns context and custody, Core Semantic owns producer/facade contract, and Deployment owns approved dependency and codec pins. No existing HB runner passes identical bytes through both readers and no exact future command was supplied. For FG-02/03/04, accepted vectors, full expected BIR/refusal outcomes, exact focused runner and independent oracle trace remain unconfirmed. FG-05 still lacks approved step.next-pc resource/capacity rows and an accepted effectful stage. FG-06 still lacks the agreed validator-owned transition/read-enable/collision/initialization/NoChange, serializer/digest and consumer contract.

Current production SHA-256 at HEAD af69a84c8af542d003c7b51a0813c03bef988246:

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 3D682DC2B71A61199559AAB794BC14C38F6B72A3E2411354608C3B6EE1D15F36
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs F15346CD60A7048B98675400E58925304AD2B4C01D70BB7BCD7DBCCF1F86734A
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs 7550EB19DE02C4FA9273B302AE44706851CA461D8D2FBA492225544F66D1CDE4
src/CircuitWeave.Orchestration/RamInductionAddress.cs 206C3CA6AD0FB6A0B908374B41082D208654CAF8764E8D2479BE162AD29F3C2F
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs 6C0B3E758CFA486FB7A091A81B48257363FC8500C016AD7280A443088E822A36
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs F4C77DA12307280C9FC0796E6BC85EA092E922DDB7DC1A2CA8CB1048D0A47F80
src/CircuitWeave.Orchestration/RamControlBinding.cs 62B0B0BBED6B76A54CED841FBFC2DDD7EB55832B4ED9F5FC7A283F65244714D3
src/CircuitWeave.Orchestration/RamWritebackSchedule.cs 74F76AFFC227874931118363CE676E03363CC8BB2639D8182948BF9152C00D61
src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs F46D38B06D8CEC69544ECAD0EDA67496D8E65A35D57DDFA470662E63FDEA42FF
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs A29EF2D451AD4B4BA790632DC95A27CF606D9975F9C67EA9DC67CB52259280C5
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 78BF0CF34DDA7BE0A5DE598385E417484F5D3FCD018CDFE8BCA6008A485B4DA5
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E6B129C10B73F1A7AB15F84BF8BBDB2E63BC04A55042A7301E7C6B18B3CC0229
```

## C219 · FG-04/06/11 · M11/M13 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216–C219. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C219](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c219--fg-040611--m11m13).

- [ ] Check `((i&3)+4)` possible cells {4,5,6,7} and `((i&1)|4)^5` {0,1}; verify same-phase disjointness and required read orders.
- [ ] Check `((i&3)+1)` conservative mask without asserting an exact set or distance. Exercise carry chains, negative inputs and signed overflow, competing guards and phi widening.
- [ ] Check pending commit visibility, forwarding and retirement. Unknown addresses retain baseline ordering. Full bank scheduling needs separate evidence.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216–C219 returned exit 0, 0 errors, 1148 warnings, 5.36 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C220 · FG-04/06/07/11 · M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216–C220. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C220](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c220--fg-04060711--m11m13a17).

- [ ] Check even/odd disjoint cells for `(i&3)<<1` and `((i&3)<<1)|1`, self distance 4 at 5 or more trips and no positive self distance before then.
- [ ] Compare `(i<<1)&6` with `(i&3)<<1`. Check counts 33, -31 and 32, chained shifts totaling at least 32 with fixed suffix bits, unknown counts, signed bit loss and bank bounds.
- [ ] Verify overlap, read orders, pending writes and retirement against baseline when proof is absent. Full bank scheduling remains separate.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216–C220 returned exit 0, 0 errors, 3207 warnings, 11.78 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C221 · FG-04/06/07/11 · M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `58aa225` plus local C216–C221 at build time. Current source review at `6c02fa2` plus working changes. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C221](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c221--fg-04060711--m11m13a17).

- [ ] Check signed Int32 right shift with counts 1, 33, -31 and 32, including negative values and sign replication in both Must and May.
- [ ] Check `(i>>1)&3` for `i=0..7`: [0,0,1,1,2,2,3,3], self distance 1. Compare `((i>>1)&3)<<1` and `i&6` with sufficient bank depth.
- [ ] Unknown count, projection beyond the supported low six input bits and out-of-bank addresses must retain conservative ordering or refusal. Check pending write visibility and retirement separately.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216–C221 returned exit 0, 0 errors, 6114 warnings, 13.27 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

Повторная инкрементальная сборка той же командой на Core `6c02fa2` с локальными правками документации завершилась за 1,21 с. Код выхода 0, ошибок 0, предупреждений в этом запуске 0. Счётчик относится к повторной сборке. Сценарии зависимостей, forwarding и retirement остаются `Synthetic/NotRun`.

## C222 · FG-04/06/07/11 · M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `6c02fa2` plus local C222/C223. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C222](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c222--fg-04060711--m11m13a17).

- [ ] Check `(i>>6)&3` and `(i>>8)&3` for `i=0..1023`: self distance 1, periods 256 and 1024. Compare phase and carried ordering to the finite sequence.
- [ ] Check three exceptional seeds, tail invariant bits and signed slope differences requiring 33 bits. Exercise a long period with a short finite horizon and refusal beyond the supported cap.
- [ ] Verify unknown counts, sign replication and unsupported projections retain baseline or refuse. Check pending write visibility and retirement separately.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `6c02fa2` plus local C222/C223 returned exit 0, 0 errors, 2059 warnings, 4.71 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C223 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `6c02fa2` plus local C222/C223. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C223](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c223--fg-0307--c06).

- [ ] Check `(x&7)<<(x&3)` → [0,56] and `(x&7)>>x` → [0,7] across source, BIR and HWIR proofs.
- [ ] Exercise negative counts, direct same-ordinal formal counts and all 32 residues. Mixed formals, signed left overflow and dynamic unsigned right shift must refuse. Check final loop cap.

## C225 · FG-03/07 · C06 · Synthetic/NotRun

Редактор Codex Core. Ревизия `a79896303e7582dae8211d38c5a969fbb762d657`. Core QA проверяет штатный путь Roslyn → BIR → HWIR. [Передача C225](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c225--fg-0307--c06)

- [ ] `x >>> ((x & 3) + 28)` даёт консервативный диапазон `[0,15]`. Сверить точный максимум свидетеля HWIR.
- [ ] `x >>> ((x & 1) + 31)` покрывает остатки 31 и 0. При 0 требуется исходный знак. Проверить отказ по лимиту для немаскированной границы и принятие с внешней маской `& 15`.
- [ ] Проверить отказ при разных формальных входах, неверном порядке SSA, изменённом типе или несовпадающем физическом максимуме.

## C224 · FG-04/06/07/11 · M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `6c02fa2` plus local C222–C224. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C224](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c224--fg-04060711--m11m13a17).

- [ ] Check `A=(i>>10)&3`, `B=A^2` for `i=0..4095`: no same-phase overlap, directed distance 1025 in both directions for 2049 or more visits, none for 2048.
- [ ] Compare descending and negative signed inputs, three exceptional prefix visits and block boundaries. Exercise 64 versus 65 blocks and the short finite-tail fallback.
- [ ] Compare directed retirement and pending-write visibility to baseline, including conflicts inside blocks and across boundaries. Full bank scheduling remains separate.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `6c02fa2` plus local C222–C224 returned exit 0, 0 errors, 2059 warnings, 4.63 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C226 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226/C227. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C226](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c226--fg-04060711--m13a17).

- [ ] Check `A=(((i-5)>>31)&3)`, `B=A^3` at `i=0..7`. No same-phase overlap; both directed distances are 1.
- [ ] Check sign-only projections over `i=0..4095` with threshold 2048, descending and negative inputs, exceptional prefixes and the aligned-block boundary.
- [ ] Check sign folding and nonconstant sign dependency. Verify pending write visibility and directed retirement against baseline.

## C227 · FG-04/06/07/11 · M11 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226/C227. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C227](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c227--fg-04060711--m11).

- [ ] Check `((x&7)<<(x&3))` Must=0, May=63 and `((x&7)<<((x&1)|2))` May=60 as conservative bit bounds.
- [ ] Exercise negative count residues, signed right shift, phi widening and unknown counts. Verify possible cells and required read orders against baseline.
- [ ] Check last-write pending visibility, forwarding and retirement. These masks do not prove exact cross-iteration distances.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226/C227 returned exit 0, 0 errors, 3207 warnings, 7.87 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C228 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C229. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C228](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c228--fg-04060711--m13a17).

- [ ] Check `A=(i&3)<<(i&1)`, `Q=i&3`, `i=0..7`: A=[0,2,2,6,0,2,2,6], A→Q distance 1, Q→A distance 3, A self distance 1.
- [ ] Exercise signed and logical right shift, exact reinterpret ordering, outer literal masks, three prefix visits, period 1024 and finite horizon 1027. Unknown or out-of-bank profiles retain baseline.
- [ ] Check `((i-4) >>> ((i&1)|30)) & 3` for `i=0..7`: [3,1,3,1,0,0,0,0]. Preserve the first and third visits and verify no sign fill at residue 31.
- [ ] Check directed ordering with pending writes and retirement separately.

## C229 · FG-04/06/07/11 · M11 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C229. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C229](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c229--fg-04060711--m11).

- [ ] Check `(x&63)>>((x&1)|4)`: only residues 4 and 5, cells within depth 4. Exercise literal AND/OR/XOR, depth/budget exhaustion, phi widening and unknown counts.
- [ ] Check last-write pending visibility and forwarded image. A fused exit PC may coincide with capture; `cw_done` is on return-to-idle, and physical commit may coincide with done.
- [ ] Check stalls hold live/pending/PC/done on the same enabled clock. Exercise reset during pending write and verify retirement against baseline. No runtime evidence yet.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C229 returned exit 0, 0 errors, 2196 warnings, 5.71 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

The final incremental run of the same CLI Debug command after removing the duplicate using returned exit 0, 0 errors, 1047 warnings, 2.63 s. The 2196 warnings above belong to the preceding build. `BuildConfirmed` applies to the final CLI Debug configuration only. Functional vectors remain `Synthetic/NotRun`.

## C230 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C231. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C230](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c230--fg-04060711--m13a17).

- [ ] Check `A=((i>>(i&3))&7)` over `i=0..2047`: count period 4, observed low six value bits, common period 64 and self distance 1.
- [ ] Check signed and logical right shift with selected sign-replicated and nonreplicated bits. Verify the three prefix visits, finite horizon and unknown fallback.

## C231 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C231. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C231](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c231--fg-04060711--m13a17).

- [ ] Check A and A+8 disjoint at depth 16. For `i=0..7`, `((A+1)&2)` visits [0,0,0,0,0,2,2,0].
- [ ] Exercise literal addition, subtraction and reverse subtraction with carry/borrow, wrapping and outer masks. Verify operand proof failures and final bank bounds retain baseline.
- [ ] Check visibility and retirement separately. Full bank scheduling remains unconfirmed.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C231 returned exit 0, 0 errors, 1047 warnings, 3.44 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C232 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C232. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C232](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c232--fg-04060711--m13a17).

- [ ] Check `((i >> ((i>>1)&3))&7)` for `i=0..2047`, common period 64. Check `((i>>(1<<(i&1)))&7)` for `i=0..7`: [0,0,1,0,2,1,3,1], period 32 over the longer profile.
- [ ] Check `(((i-4) >>> ((i&1)|30)) << (i&1)) & 7` for `i=0..7`: [3,2,3,2,0,0,0,0]. Include negative counts and short prefixes.
- [ ] Check nested inner values outside bank depth that are masked later. Exercise four-level limit, shared node/sample budgets, period and final bank bounds. Unsupported proofs retain baseline.
- [ ] Check forwarding, pending write visibility and retirement separately.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C232 returned exit 0, 0 errors, 2059 warnings, 6.23 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C233 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C233. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C233](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c233--fg-04060711--m13a17).

- [ ] For `i=0..7`, check `A=(i&3)<<(i&1)`, `B=(i&1)<<(i&1)`, `R=(A+B)&15`, `Q=(i+1)&3`. R=[0,4,2,8,0,4,2,8], no same-phase overlap, R→Q distance 3 and Q→R distance 1.
- [ ] Check `(B-A)&15` = [0,0,14,12] and `(A*B)&15` = [0,4,0,12] repeating. Exercise signed wrapping, operand order, bitwise composition and carry/borrow/partial-product dependencies.
- [ ] Check three exact prefixes, period and finite-horizon limits, shared work budgets and final bank bounds. Missing proofs retain baseline. Verify pending-write visibility and retirement separately.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C233 returned exit 0, 0 errors, 1047 warnings, 2.27 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C234 · FG-04/06/07/11 · M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C234. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C234](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c234--fg-04060711--m11m13a17).

- [ ] Check `static int Pick(int i) => (i&1)==0 ? (i&3) : ((i&3)|4);` in `bank[Pick(i)]` at depth 8. A=[0,5,2,7] repeating; Q=(i+1)&3 over i=0..7 has no same-phase overlap, A→Q distance 3 and Q→A distance 1.
- [ ] Exercise negation and all six ordered/equality signed comparisons, both arms, exact prefix visits and period bounds. Mismatched operands, unknown conditions and unsupported phases retain baseline.
- [ ] Check same-Compilation helper binding, nonnegative range and mask intersection. Direct ternary may lower to a CFG phi; general diamond support remains unproved.
- [ ] Verify pending visibility, forwarding and retirement separately.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C234 returned exit 0, 0 errors, 2046 warnings, 8.07 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## C235 · FG-04/06/07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core. Core HEAD `a798963` plus local C226–C235. Status `SourceReviewed`. Core QA owns functional vectors. [Передача C235](roadmap/RepairPlan/handoff-core-hb.md#cwfg-functional-c235--fg-04060711--m13a17).

- [ ] Check `Pick(i) = i<2048 ? (i&3) : ((i&3)|4)` and the opposite-lane selection for `i=0..4095`: no same-phase overlap, both directed distances 4.
- [ ] Exercise descending signed comparisons, short prefixes and switches near a period or block boundary. Check both independently proved arms and cross-boundary directed ordering.
- [ ] Unknown operands, unsupported phases, equality extensions and general CFG diamonds retain baseline or refuse. Check stall, pending write visibility and retirement separately.

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C235 returned exit 0, 0 errors, 2059 warnings, 6.02 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

<a id="c236--fg-04060711--m11m13a17--syntheticnotrun"></a>

### C236 · FG-04/06/07/11 · M01/M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `a79896303e7582dae8211d38c5a969fbb762d657` plus local C226–C236. SourceReviewed. Request independent source-to-calendar checks, with original and canonical bytes and target pins when available.

- Check `(condition ? (i & 3) : (i & 7)) & 3` for both arms and exact bounded range. Reject effectful or ref arms.
- For `i=0..7`, `i==4 ? 7 : (i<3 ? 0 : 1)` visits [0,0,0,1,7,1,1,1]. Against constant 7 expect same-phase overlap only at visit 4 and minimum positive distance 1 in both directions. Against a second selection returning 7 only at visit 6 and 2 elsewhere, expect no same-phase overlap, forward distance 2 and no reverse edge. Check equality with no integral hit, a hit at the first or last visit, !=, descending induction, and Boolean conjunction and disjunction.
- Check segment transitions, same-phase overlap, directed RAW/WAR/WAW, stalls, pending-write visibility and retirement separately. Exceeding proof budgets or missing target/certificate pins must retain baseline or typed refusal.
- `git diff --check` covers tracked changes. Review untracked calendar source files separately. Build, restore, tests, runtime and qualification remain NotRun.

<a id="c237--fg-0204--t11m01--syntheticnotrun"></a>

### C237 · FG-02/04/10 · T11/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD `a79896303e7582dae8211d38c5a969fbb762d657` plus local C226–C237. SourceReviewed. Request independent source-to-BIR/HWIR checks using the same compilation and pinned inputs.

- Verify `-7 / 4 == -1`, `-7 % 4 == -3`, positive and zero dividends, Int32/Int64 MinValue and MaxValue. Include checked and unchecked expressions and initialized local `/=` and `%=` updates.
- Inline an owned helper containing signed division and remainder. Check single evaluation, value-copy and transaction effects. Verify `(i & 31) / 4` in a RAM index has bound 7 and remainder bound 3.
- Check zero and negative divisors, MinValue/-1, nonconstant and overloaded operators against existing refusal paths. Verify index depth and unsupported alias handling independently.
- `git diff --check` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C238 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `a79896303e7582dae8211d38c5a969fbb762d657` plus local C226–C238. SourceReviewed. Request independent source-to-calendar and dependency checks.

- For `i=0..7`, depth 8, `a=(i & 3) | (i<4 ? 0 : 4)`, `b=(a+1)&7`, expected visits are a=[0,1,2,3,4,5,6,7], b=[1,2,3,4,5,6,7,0]. No same-phase overlap. Write a/read b gives RAW 7, WAR 1. Write both gives directed WAW 7 and 1.
- Check reversed accesses, descending induction, signed shifts and counts, composed operations on either side, and nested Select boundaries. Reject final cells outside depth, including negative values. Exceed 12 operations or 7 segmented Select nodes and verify conservative ordering.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Review untracked source separately. Build, restore, tests, runtime and qualification remain NotRun.

### C239 · FG-04/07/11 · M01/A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `a79896303e7582dae8211d38c5a969fbb762d657` plus local C226–C239. SourceReviewed. Request independent source-to-calendar checks.

- For `i=0..4095`, depth 8, use `n=i<1024 ? 1 : (i<2048 ? 3 : 5)`, `a=(i+n)&7`, `b=(a+1)&7`. Expect no same-visit overlap. Within a branch a→b needs distance 7. Across either switch n increases by 2, so d+2+1 must be divisible by 8. The minimum a→b is 5 (a[1019]=b[1024]=4), b→a is 1. Check RAW and WAR with a written and b read. For two writes check WAW per ordered pair before minimization by physical endpoint.
- Check carry, borrow, constant multiplication, sparse masks, signed shifts and negative intermediates against independent Int32 evaluation. Check final depth and conservative refusal when the proof budget or address bounds fail.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Review untracked source separately. Build, restore, tests, runtime and qualification remain NotRun.

### C240 · FG-04/07/11 · M01/A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `a79896303e7582dae8211d38c5a969fbb762d657` plus local C226–C240. SourceReviewed. Request independent source, transaction SSA and calendar checks.

- At depth 8, `i=0..7`, evaluate `(i<4 ? 1 : 2) * (i==3 ? 3 : 1)`. Expected visits [1,1,1,3,2,2,2,2]. Compare against a second access for same-phase overlap and directed RAW/WAR/WAW.
- Check signed Int32 negative intermediates, wrap, guaranteed and possible row bits. Verify the eight-row dynamic proof limit, wider unknown fallback, and final depth rejection. Check constant multiplication separately.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Review untracked source separately. Build, restore, tests, runtime and qualification remain NotRun.

### C241 · FG-07/11 · M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `554982b57a80610b81a678cdd92e13d28d5b587f`. SourceReviewed. Request independent phi and calendar checks.

- For `i=0..5`, initialize `x=1, y=0`, update simultaneously `x'=2*i+1, y'=x+3`. Expect x=[1,1,3,5,7,9], y=[0,4,4,6,8,10], and `y&7`=[0,4,4,6,0,2] at depth 8. Compare a second proved address for same-phase overlap and both directed distances.
- Check sibling dependencies, copied transfers, descending induction, short horizons, repeated sources and unique predecessor identity. Reject cycles, more than four sources or eight stages, exhausted 256-call or 32-step budgets and overflowing intermediates.
- Check forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C242 · FG-04/07/11 · M01/A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `548001531b3daa05a8d3af6598be100de55e64a1`. SourceReviewed. Request independent source, transaction SSA and calendar checks.

- At depth 8, `i=0..7`, `a=(~(i&7))&7` visits [7,6,5,4,3,2,1,0]. Compare against `b=i&7` in both directions.
- Check unchecked negation of MinValue, complement Must/May ordering, nested operations and final depth. Checked overflow and unsupported shapes retain refusal.

### C243 · FG-10/02/04 · T11/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD `548001531b3daa05a8d3af6598be100de55e64a1`. SourceReviewed. Request independent BIR/HWIR and transaction checks.

- Verify `-7 / -4 == 1` and `-7 % -4 == -3`, positive and zero dividends, Int32/Int64 minimum divisors, checked/unchecked and by-value local updates in owned helpers.
- Verify `(i & 31) % -4` has bound 3. A negative quotient must not use the nonnegative index proof. Check zero, -1, MinValue/-1 and unsupported operators separately.
- `git diff --check` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C244 · FG-04/07/11 · M01/A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `548001531b3daa05a8d3af6598be100de55e64a1` plus local C242–C244. SourceReviewed. Request independent source, transaction and calendar checks.

- For `i=0..5`, initialize `x=1,y=2,z=3,a=0`. Update simultaneously `x'=i+1,y'=i+2,z'=i+3,a'=x+y+z+i`. Expect a=[0,6,7,11,15,19] and a&7=[0,6,7,3,7,3] at depth 8.
- Check three and four distinct sources, repeated sources, fifth-source refusal, cyclic dependencies, unique transfers and 256-call budget. Check same-phase overlap and both directed distances independently.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` and the scoped diff against a798963 returned exit 0. Build, restore, tests, runtime and qualification remain NotRun.

### C245 · FG-04/07/11 · M01/A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `548001531b3daa05a8d3af6598be100de55e64a1` plus local C242–C245. SourceReviewed. Request independent source, transaction and calendar checks.

- For `i=0..6`, `y=7`, `y'=7+(~i)`, expect body [7,6,5,4,3,2,1] and final latch 0. Compare with a separately proved address in both directions.
- Check unary root, nested complement and negation, signed predicate boundaries, MinValue negation overflow and stage exhaustion. Preserve the four-source, 256-call and 32-step Peel limits.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C246 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `31171a0f7f7b42bb753e78604b44d787606a68f9` plus local C246. SourceReviewed. Request independent calendar checks.

- At depth 8, `i=0..7`, `i<5 && (i&1)==0 ? (i&3) : 7` visits [0,7,2,7,0,7,7,7]. Compare with a separately proved companion in both directions.
- Check periodic and affine predicates on both sides, switches at period boundaries, true and false arm windows, and same-phase overlap. Verify directed RAW/WAR/WAW across switches. Unsupported general CFG diamonds still refuse InitiationInterval.
- Check forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C248 · FG-02 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be`. SourceReviewed. Request independent source-to-BIR checks.

- Check branches containing only private locals, nested scopes and no escaping targets. Check a local initialized on one path then assigned unconditionally after the branch. A read before definite assignment must retain refusal. Check both branch values and effectful branch rejection.

### C249 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be`. SourceReviewed. Request independent calendar checks.

- For `i=0..4095`, `i < ((i&3)+4) ? 0 : 1` visits 0 four times then 1 for the remaining visits. Compare the reversed orientation and descending induction.
- Check wide affine values below 0, inside 0..63 and above 63. Exercise entry, exit, short horizons, stationary values, both Select arms and directed RAW/WAR/WAW. General CFG diamond writeback must retain InitiationInterval refusal.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C247 · FG-03/04 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C247/C250. SourceReviewed. Request independent source-to-SSA checks.

- In a cyclic RAM path, `a[c ? (i&3) : (j&3)]` has index bounds 0..3 on both arms. Check captured values at their definitions and the final address SSA.
- Check region exit, missing predecessor facts, intervening writes and aliases. Unknown capture inputs must remain conservative.

### C250 · FG-01/04 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C247/C250. SourceReviewed. Request independent receiver and transaction checks.

- Use one direct by-value `byte[] a` formal with a conditional index. Verify receiver identity, evaluation order, both index arms and SSA joins.
- Check distinct arrays, aliases, ref formals, ambiguous captures, region boundaries and missing definitions. Refuse unsupported identities and general CFG diamond writeback scheduling.
- Verify forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C251 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C247/C250/C251. SourceReviewed. Request independent source-to-SSA checks.

- At depth 8, `a[(c ? (i & 3) : (j & 3)) + 4]` has index bounds [4,7]. Check both branch snapshots and the enclosing addition, with final SSA addresses and depth verified separately.
- Check pure uses, capture-free definitions, conservative mask overapproximation, region exits and missing predecessor facts. Intervening writes, aliased or effectful uses and unknown captures must retain conservative treatment.
- Check general CFG diamond writeback refusal and forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C252 · FG-06/07/11 · A12/M11/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C252/C253. SourceReviewed. Request independent full-BIR certificate checks.

- Header 0, choice 1, arms 2, join 3, latch 4 give unfused II 5. Check both control/value edges and phi inputs. Reject unequal path lengths, side exits, side entries and noncanonical transfers.
- Check shared binding, header fusion and mapping retain their prior profile restrictions.

### C253 · FG-06/07/11 · A12/M11/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C252/C253. SourceReviewed. Request independent bank image checks.

- Both mutually exclusive arms at offset 2 read one bank. Check one whole-bank physical image issue and distinct logical access IDs, guards, versions and phi results. Check preservation of untouched cells.
- Check directed RAW/WAR/WAW, forwarding, commit, retirement and stalls separately. Reject mismatched versions or ambiguous bank identities. FG-06 replay requires approved target and certificate pins.
- `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C254 · FG-07/11 · M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C247/C250–C254. SourceReviewed. Request independent balanced-body address checks.

- In a balanced diamond, resolve both phi inputs `p` to the same SSA induction `i` through copies. At depth 4, `i=0..7`, write `a=p&3`, read `b=(p+1)&3` after the join. No same-phase overlap. Minimum positive a→b distance 3, b→a distance 1.
- Check identical signed literals, differing origins, unequal literals, missing or duplicate phi edges, nonunique ordinals, header accesses and unsupported transfers. Unknown branches must remain possible on every trip.
- Check forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C255/C257/C258 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C255/C257/C258. SourceReviewed. Request independent dedicated full-BIR writeback and address checks.

- Check one two-arm split with distinct address values entering one join phi. Require complete, unique ordinal/id mapping across both predecessor edges.
- Check synchronized arms up to 32 phases and the documented 3→(4→5 | 6→7)→8→9 path. Verify unequal lengths, missing or duplicate inputs and nonbijective mappings refuse. Nested splits must preserve conservative ordering when TraceSplit fails.
- Check Boolean phi and Select guards against the branch witness. Unknown or mismatched conditions must conservatively include both arms or refuse. Check both branch accesses and the join access for same-phase overlap and directed RAW/WAR/WAW.
- Shared binding, header fusion and mapping remain outside this extension. General CFG scheduling still refuses. FG-06 replay requires target and certificate pins. `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C256 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C256/C259. SourceReviewed. Request independent source-index dependency checks.

- Check nested pure captures from leaves to root. Verify capture-free definitions, accepted pure uses, known regions and overapproximate masks.
- Check cycles, missing predecessor facts, effectful or aliased uses and any unsafe transitive dependency remain unknown and keep conservative address bounds.

### C259 · FG-06/07/11 · A12/M11/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C256/C259. SourceReviewed. Request independent dedicated and shared balanced full-BIR placement and memory-order checks.

- For C267, place two distinct phases of the same retained `unit.Id` at the same offset and verify one physical FU issue is reused. Use a different retained unit with the same ResourceId/instance/offset and expect ProfileLimit; differing offsets or instances remain separate lanes.
- Create a schedule with no exact address refinement but no resource collision. Expect conservative dependency ordering, not placement ProfileLimit.
- Check two different lanes at the same offset and reuse of a lane at different offsets. C266 candidate mapping covers balanced equal-length paths; folded-header and older shared-only entry points retain their own restrictions. FG-06 replay requires target and certificate pins.
- `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C260 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C255–C260. SourceReviewed. Request independent source-to-calendar checks.

- For `i=0..7`, P writes address 0 at latch when `(i&3)==0`. Q reads address 0 only in the traced split arm active when `(i&3)==1`. Expected directed distances are P→Q 1 and Q→P 3. Check both arm orientations.
- Check local Select activity combined with split activity, same-phase overlap, inactive consumers, short horizons and period boundaries.
- Verify common memory and control edges remain. Unknown guards retain conservative ordering. Check forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C261 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C261. SourceReviewed. Request independent nested split and address checks.

- Check nested balanced joins with two-input phis whose paths share necessary split facts. Verify inner activity reaches footprints and directed distances with local access guards.
- Check unrelated conditions, missing/duplicate predecessors, more than two phi inputs and unknown branch facts preserve conservative edges. Common required control and memory edges must remain.

### C262 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C256/C262. SourceReviewed. Request source-to-index checks.

- Verify a pure captured expression initializes a by-value Int32 local used in an array index and preserves the overapproximate mask. Check direct assignment identity.
- Check captures used outside the index or by-value initializer, aliased writes, region escapes, cycles and missing predecessor facts invalidate the proof and retain conservative bounds.
- `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C263 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C261–C263. SourceReviewed. Request independent multiway phi and calendar checks.

- Build a three-way balanced join from nested binary splits. Use distinct leaf address values and a Boolean phi with matching split structure. Check every leaf transfer, activity, same-phase overlap and both directed distances.
- Verify a split is accepted only when it partitions the entire current subset. Check conservative fallback on an unresolved split, ninth distinct input, unknown condition or over-budget tree. Expect schedule rejection on missing/duplicate inputs or mismatched ordinals.
- Verify common dependencies stay in the graph and check forwarding, commit, retirement and stalls separately. FG-06 replay requires target and certificate pins. `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C262 · уточнение capture assignment / initializer · Synthetic/NotRun

Точное сопоставление operation с правой частью и by-value Int32 целью проверяется в [C262 capture vectors](#c262--fg-04--m01--syntheticnotrun). Не считать произвольную ссылку внутри initializer или assignment допустимым use.

### C264 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C264. SourceReviewed. Request a source review of the Roslyn CFG shape and downstream count admission.

- When Roslyn emits a pure Int32 capture feeding a by-value local initializer, verify mask, upper and lower facts reach that local before invalidation.
- For a path maximum of 8 or 16, verify Array.Copy TryResolveCount derives 16 rather than mask-only 24. Confirm the result against the actual CFG and bounds.
- Check absent captures, impure definitions, region exit, mutation, missing numeric bounds and unsupported CFG forms retain the prior refusal. Build, restore, tests, runtime and qualification remain NotRun.

### C265 · FG-04 · M08 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C264/C265. SourceReviewed. Request source review of the emitted CFG and Array.Copy argument ordering.

- Verify a direct framework Array.Copy call whose scalar source/destination offsets are pure captured Int32 arguments. Check exact-point upper bound 8 or 16 intersected with the possible mask.
- Check named length first and last in source order when the framework call binds directly. Validate count before extent checks. Array receiver captures must not bind through this scalar path.
- Check mask fallback for missing numeric bounds and numeric fallback for unknown masks. Reject unproved offsets, unresolved backing identity and extent overflow. Existing TryResolveCount remains the final count gate. Build, restore, tests, runtime and qualification remain NotRun.

### C266 v1 · FG-07/11 · A12/M11/A17 · Proposed · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C252–C266. SourceReviewed. This records a candidate boundary only.

- Check unfused dedicated and combinational shared full-BIR mapping formats. Confirm one logical BIR mapping row per access and one forwarded image per bank and enabled cycle.
- Check retained request, snapshot, BIR, allocation, plan, certificate, lowered HWIR and mapping identities. Replay must reject mismatched certificate, HWIR or mapping pins. RTL remains optional.
- Unequal branches, multiple latches, staged ports and unsupported shared profiles retain refusal. Folded scheduling remains unchanged. No CLI/HB/Studio or external exchange is connected. Host/target replay inputs remain missing.
- `git diff --check 31171a0 -- src/CircuitWeave.Orchestration/RamWritebackSchedule.cs src/CircuitWeave.Orchestration/RamWritebackMemoryMapping.cs src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs` returned exit 0. Build, restore, tests, runtime and qualification remain NotRun.

### C267/C268 · FG-06/07/11 · A12/M11/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C267/C268. SourceReviewed. Request checks for exact retained-unit sharing and ordinary v4/v5 internal mapping validation.

- Confirm only phases with identical retained `unit.Id` and offset reuse one physical FU issue in unfused full-BIR. Existing shared allocation, PC one-hot, lane and unit remain; a different retained unit at the same ResourceId/instance/offset reports ProfileLimit.
- Check ordinary v4/v5 full-BIR calls run internal BindIssues without adding CLI mapping fields. Encode is optional for mapping export only, and the serialized Row does not contain its internal guard. Check per-bank/per-cycle image owner is the minimum phase, including SourceOriginUnavailable rows.
- Preserve C266 equal-length balanced-path, single-latch and no-staged-port limits, plus replay pins and no external writer activation. `git diff --check 31171a0 -- src/CircuitWeave.Orchestration/RamWritebackSchedule.cs src/CircuitWeave.Orchestration/RamWritebackMemoryMapping.cs src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs` returned exit 0. Build, restore, tests, runtime and qualification remain NotRun.

### C269-C271 · FG-01/04 · M01/M08 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C269-C271. SourceReviewed. Review exact CFG captures and the shared canonical storage identity from source analysis through transaction projection.

- Check a direct Array.Copy whose receiver is a captured byte[] formal and whose Roslyn capture has an implicit reference upcast to System.Array. Verify the exact capture is bound to the backing formal and the expected source/destination use is accepted.
- Check same-block uses after a standalone definition and reject uses before it. For C271, test multiple capture definitions in one declaring region with identical captured type and canonical backing, and verify every incoming path reaches a matching definition. Missing path definitions, mismatched type/backing, ambiguous captures or unsupported uses retain refusal.
- For C270, check an immutable local byte[] view maps to the same canonical backing with no new bank or SSA chain. Check reassignment, escape, mutable alias and unknown backing refusal. Keep C265 scalar argument range handling separate.
- `git diff --check 31171a0` covers tracked changes. Build, restore, tests, runtime and qualification remain NotRun.

### C272 · FG-07/11 · A12/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` plus local C272. SourceReviewed. Request calendar checks for Boolean SSA equality/inequality.

- Check two independently proved Boolean SSA values under `==` and `!=`, including nested Select and phi sources, operand reversal and negation. Verify output polarity and window/period intersection.
- Exercise exactly 32 proof steps and the over-budget boundary. Unknown leaves keep conservative dependencies and common required control/memory edges.
- `git diff --check 31171a0 -- src/CircuitWeave.Orchestration/RamInductionAddress.PeriodicCondition.cs` returned exit 0. Build, restore, tests, runtime and qualification remain NotRun.

### C273-C275 · FG-05/07/11 · A04/A05/A12/M11/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C273–C275. SourceReviewed. Request independent source-to-schedule and HWIR checks.

- Check balanced diamond paths with the same retained unit.Id at equal offset, dedicated and shared allocations, one physical FU issue and one-hot PC. Different units on the same lane and offset must report placement refusal.
- Check every body phi mux chain against complete predecessor sets and exact ordinals. Check header substitution, balanced bank mapping, minimum-phase image ownership and unchanged schema and pin domains.
- Check folded search and replay for equal-length paths. Reject unequal paths, side entries or exits, header shared issues, non-latch writes and staged ports. Check cancellation and search budgets. Host and target replay pins remain missing.
- Source whitespace review using git diff --check 357c26c4b09a63a1360a57a5e8f618927a842015 -- src/CircuitWeave.Orchestration/HardwareCompiler.FoldedSearch.cs src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs src/CircuitWeave.Orchestration/RamWritebackHeaderFusion.cs src/CircuitWeave.Orchestration/RamWritebackMemoryMapping.cs src/CircuitWeave.Orchestration/RamWritebackSchedule.cs returned exit 0. Build, restore, tests, runtime and qualification remain NotRun.

### C276 · FG-03/04 · C03/C04/C06/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C276. SourceReviewed. Check short sign extension, ushort and char zero extension from the exact formal through source, BIR and HWIR control binding. Include implicit promotion and checked explicit widening to Int32 for 8-bit and 16-bit non-bool integers. Check helper for/while FormalRange with its separate expansion budget of 256. Include n & 15, signed negative values, raw ushort/char maximum 65535, and expressions exceeding 65534. Check EdgeCeiling separately. Reject mismatched extension, identity, overflow or unsupported bounds. The raw maximum has no unconditional admission.

### C277 · FG-07/11 · A12/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C277. SourceReviewed. Check folded header comparison using the exact sampled BoundInput and pure negate, complement, multiply and shifts within 16 operations. Verify sample mux and register clock/enable/reset, initial entry and latch bypass. Reject a live port, different argument, altered sampling, effects, shared header issue or excess operation count. Check stall and reset behavior separately. Build, restore, tests, runtime and qualification remain NotRun.

C276/C277 source review at Core HEAD `357c26c4b09a63a1360a57a5e8f618927a842015` plus local changes. From Core, `git diff --check 357c26c -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs src/CircuitWeave.Orchestration/RamControlBinding.cs src/CircuitWeave.Orchestration/RamWritebackHeaderFusion.cs` returned 0. No build configuration was exercised. Restore, build, tests, RTL replay, runtime and qualification remain NotRun.

### C278/C280 · FG-03/04 · C03/C04/C06/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C278/C280. SourceReviewed. Check descending loops with a dynamic nonnegative floor such as n & 15, strict and inclusive comparisons, both operand orientations and zero-trip inputs. Verify the minimum floor bounds maximum trips and HWIR checks the same extremum. Check ascending maximum separately. Exercise both local operands and nested affine locals with a unique earlier same-block definition. Reject mutated bounds, escaping locals, ambiguous carries, negative floors and exceeded trip or edge ceilings. Check stride overshoot and all latch paths.

### C279 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C279. SourceReviewed. Check periodic Boolean Select, AND/OR/XOR and ==/!= with nested proved operands, negation and differing periods. Compare each trip with direct evaluation and directed memory distances. Check unknown operands and shared node-budget exhaustion retain conservative ordering. Build, restore, tests, runtime and qualification remain NotRun.

### C281 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C281. SourceReviewed. Check periodic Boolean and signed Int32 joins with two through eight incoming values, nested splits and complete partitions. Compare selected values and periods with direct per-trip evaluation. Exercise negate, complement and masked suffixes reaching the header, including low-bit demand and sign behavior. Check unknown predicates, ninth input, incomplete partitions and exhausted shared budgets retain conservative ordering. Verify directed memory distances separately. Build, restore, tests, runtime and qualification remain NotRun.

### C282 · FG-03/04 · C03/C04/C06/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C282. SourceReviewed. Compare source, BIR and HWIR bounds for descending i > (n & 65535) and ascending i < ((n & 65535) & 7). The first can use floor zero and the second upper bound seven. Reject ascending i < (n & 65535) when its final extremum exceeds 65534. Check int.MaxValue intermediate masks, negative masks, one-formal identity, expression budgets and trip/edge limits. Build, restore, tests, runtime and qualification remain NotRun.

### C283 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C283. SourceReviewed. Check ((i & 255) ^ 128) < 100 with signed periodic operands outside bank depth. Compare direct per-trip evaluation with local and split-arm activity, Select and phi guards, and both directed memory distances. Check predicate polarity and period boundaries. Check Boolean/phi recursion at depths 31 and 32. Reject selected addresses outside the bank, unknown operands and exhausted node, sample, depth or period budgets with conservative ordering. Build, restore, tests, runtime and qualification remain NotRun.

### C284 · FG-03/04 · C03/C04/C06/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C284. SourceReviewed. Compare source, BIR and HWIR bounds for (n >> 8) & 255 and (n >> (n & 31)) & 7 over signed Int32 endpoints and negative values. Check count 0 and 32, negative counts and the low-five-bit rule. Check logical right shifts separately where admitted. Reject unproved different formals, left-shift or arithmetic overflow, and final extrema or trips outside existing limits. Build, restore, tests, runtime and qualification remain NotRun.

### C285 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C285. SourceReviewed. Compare ((i & 255) ^ 128) < i over a long loop with direct signed evaluation. Reverse operands and comparison direction. Check both affine slopes, zero slope, prefix visits, period wrap and windows before, within and after the periodic value envelope. Verify local and split activity, same-phase overlap and both directed distances. Unknown progressions, excessive periods and exhausted proof budgets retain conservative ordering. Check selected addresses separately against bank depth. Build, restore, tests, runtime and qualification remain NotRun.

### C286/C288 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C286/C288. SourceReviewed. Check ((select ? x : y) >> 5) & 3, literal counts 0 and 32, sparse bitwise masks, complement and negation borrow. Verify signed right shift sign replication and conservative dynamic count demand. Check i < 3000 && ((i & 255) < ((i >> 2) & 255)) against direct evaluation at the threshold and period boundaries. Check negation, split activity and both directed distances. Unknown inputs and exhausted budgets retain conservative order. Build, restore, tests, runtime and qualification remain NotRun.

### C287 · FG-03/04 · C03/C04/C06/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C287. SourceReviewed. Check (n & 255) & ~7 in source, BIR and HWIR. C290 must preserve the signed constant in BIR for C287. Verify possible-bit intersection and reject a negative mask without a nonnegative source proof. Check different formals, intermediate masks and final trip and edge ceilings.

### C289 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C289. SourceReviewed. Compare ((i < 3000 ? -1 : 0) >>> 30) with direct unsigned shift evaluation across the threshold. Check count 0/32, exact reinterpret pairs, signedness and defining order. Verify final bank bounds and directed distances. Malformed casts and exhausted budgets retain conservative ordering. Build, restore, tests, runtime and qualification remain NotRun.

### C290 · FG-03/04 · C03/C04/C06/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C290. SourceReviewed. Check (n & 255) & ~7, ~7 & (n & 255), and literal -8 in both operand orders. Verify exact signed Int32 BIR constant and C287 nonnegative-source proof. Check overloaded, lifted, checked and nonliteral forms retain their prior lowering or refusal. Confirm downstream bounds and trip ceilings remain. Build, restore, tests, runtime and qualification remain NotRun.

### C291 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C291. SourceReviewed. Check ((i < 3000 ? -1 : 0) >>> 30) == 3 before, at and after the threshold. Compare signed segmented operands in both orientations and under negation. Check exact reinterpret order and count masking. Exercise shared seven-select, twelve-operation and 32-Boolean-step limits across multiple numeric comparisons in one Boolean SSA tree, including nested Select and bitwise predicates. Verify internal arm predicates cannot reopen segmented comparison recursively. Check unknown operands, malformed casts, exhausted budgets and out-of-bank addresses retain conservative ordering. Verify same-phase overlap and both directed distances. Build, restore, tests, runtime and qualification remain NotRun.

### C292-C297 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальные C292-C297. SourceReviewed. В календаре проверить same-phase accesses with guards p and !p, unknown guards, and two signed s32 Select addresses x ? 1 : 2 and x ? 2 : 1; check distinct literals and C297 comparison proofs separately. Check seven split visits and refusal after budget exhaustion, unknown/nonconstant leaves, malformed order and address identity. Check exact comparison pairs for all six operators, reversed operands, same SSA identity and independent pairs. For C295 verify signed/unsigned 8/16/32/64-bit literal decoding and repeated thresholds such as x < 8, x >= 8, and x >= 12. For C297 verify a guard comparison reused to separate address leaves, including x != y and x < 8 with leaves x and 12. For conditional write then read, verify a proved-disjoint pair suppresses only that forwarding producer edge and the disabled read still selects its hold value. Overlapping or unknown cases retain forwarding. Verify the 64 SSA visit and six opaque atom limits. No change to port issue or atomic commit. Same-phase facts must not remove cross-iteration RAW/WAR/WAW edges or establish distances. FG-06 replay still requires target and certificate pins. Source command: git diff --check 357c26c4b09a63a1360a57a5e8f618927a842015 -- src/Shared/RamGuardExclusion.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RamScheduleProjection.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmMaterializer.cs src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj. Tracked-file diff-check exit 0; untracked src/Shared/RamGuardExclusion.cs source reviewed separately. Build, restore, tests, runtime and qualification remain NotRun.

### C298 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C298. SourceReviewed. For same-phase accesses with addresses i & 7 and (i + 1) & 7, compare direct evaluation over shared SSA assignments and verify no address collision across the admitted 64-cell bank domain. Repeat with signed s32 Add/Subtract carry and borrow, unary plus/complement, literal shifts and Select arms. Check repeated uses preserve bit identity, all six low bits are considered, and the 256 evaluation budget and depth below 32 are enforced. Include equal-address controls, unknown input bits, unsupported operators, future/out-of-order definitions and budget exhaustion. In transaction projection, confirm only a proven same-block forwarding producer edge is removed. Verify hold selection, port scheduling, atomic commit and loop-carried RAW/WAR/WAW edges remain unchanged. The proof supplies no cross-iteration distance and no FG-06 replay evidence. Source command: git diff --check 357c26c -- src/Shared/RamGuardExclusion.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs. Exit 0 for tracked changes; untracked src/Shared/RamGuardExclusion.cs reviewed separately. Build, restore, tests, runtime and qualification remain NotRun.

### C299 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C299. SourceReviewed. Compare ((i * 3) & 7) with ((i * 3 + 2) & 7) under shared SSA assignments and verify same-phase disjointness. Check low-bit product row accumulation, repeated factor identity, signed wrap, negate and carry/borrow propagation. Check AND/OR pruning when a fixed input bit determines the result. Exercise equal-address controls, unknown values, unsupported multiply widths, bit budget 256 and depth 31/32. In transaction dataflow, confirm only a proved same-block forwarding producer edge is removed. Port issue, atomic commit and loop-carried edges remain unchanged. No replay proof. Build, restore, tests, runtime and qualification remain NotRun.

### C301 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C301. SourceReviewed. Check dynamic shift address i >>> (k & 1), masked by & 7, against its XOR-1 address form over shared input assignments. Include signed and unsigned 32-bit words and exact reinterpret nodes. Exercise negative counts and 0/32 masking, count-bit partition consistency, logical right zero fill and arithmetic sign propagation. Check 256 evaluations and depth below 32, unknown atoms, out-of-order values and refusal on exhausted work. Verify same-block forwarding only, with unchanged ports, atomic commit and loop-carried dependencies. FG-06 replay remains unproven. Build, restore, tests, runtime and qualification remain NotRun.

### C302 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C302. SourceReviewed. Under guard x == 2, compare ((x + 1) & 7) with 2 and verify every feasible assignment differs in at least one of the six low bits. Under guard x == y, compare (x & 7) with ((y + 1) & 7) using shared bit assignments. Add control cases where low six bits agree and verify overlap remains possible even if high bits might differ. Check false guards, unknown values and over-budget resolution. In transaction dataflow, remove a forwarding producer only when no feasible low-bit collision remains. Keep hold selection, port scheduling, atomic commit and inter-iteration dependencies unchanged. Test debt only, no execution. SourceReviewed, QA Synthetic/NotRun; build, restore, tests, runtime and qualification remain NotRun.

### C300/C303/C304 · FG-04 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальные C300/C303/C304. SourceReviewed. For C300, check a same-block flag ? 3 : 4 index in an eight-cell bank yields the exact union {3,4} without requiring loop-bound derivation. Confirm depth five is rejected because admitted bank depths are powers of two from 2 to 64. Check Copy/UnaryPlus leaves, definition order and same-block scope. For C304, check (flag ? 1 : 2) * 2 yields {2,4} and (flag ? 3 : 4) - 2 yields {1,2}, both at depth eight. Exercise Add/Subtract/Multiply above Select, operand sets restricted to 0..63, exactly 4096 pair budget, out-of-range pair results and conservative fallback. Independently validate the executable BIR address. For C303 helper receiver slice envelopes, check (i & 3) * 4 over extent 16, a conditional flag ? 3 : 4, nested Add/Subtract/Multiply, depth 4/5, negative or overflowing ranges and extent boundaries. Preserve branch guards and verify source range is only an envelope while BIR checks the actual access. Source command: git diff --check 357c26c -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs. Exit 0. No build, restore, tests, runtime or qualification ran.

### C305 · FG-04 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C305. SourceReviewed. Check bounded masks over built-in unary plus, unchecked minus and complement on Int32 expressions. Check exact signed/unsigned 8/16-bit local and formal promotion to Int32 and low-byte preservation in TryBit. Include checked negation overflow, user-defined/lifted conversions, mutable references, calls and unsupported widths as retained refusal/fallback cases. Confirm resulting address proof still checks independently in executable BIR and only supported power-of-two bank depths 2..64 are admitted. Build, restore, tests, runtime and qualification remain NotRun.

### C306 · FG-04 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C306. SourceReviewed. In a same-block helper at depth eight, check ((flag ? 3 : 4) ^ 1) & 7 produces exactly {2,5}. Check non-ref Boolean local and formal conditions, both pure Int32 arms, and bitwise AND/OR/XOR propagation after Select. Reject ref condition, impure arm, unsupported operator, out-of-range value and exhausted budget. Confirm source range is an envelope and executable BIR independently validates each address. Preserve supported bank depths 2,4,8,16,32,64. Build, restore, tests, runtime and qualification remain NotRun.

### C307 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C307. SourceReviewed. Check strict chain x < y && y <= z excludes x == z and makes the equality outcome of x versus z impossible under the same feasible guard assignment. Check reversed operand order and each strict/non-strict opcode placement. Check non-strict x <= y && y <= z still permits x == y == z and cannot prove disjointness. Include missing intermediate relation, independent SSA pairs, unknown values and exhausted budget. Verify strict facts remove a forwarding producer only when every feasible address collision is excluded. Preserve conservative ordering otherwise, with no port, commit or loop-carried changes. Build, restore, tests, runtime and qualification remain NotRun.

### C308 · FG-04 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 плюс локальный C308. SourceReviewed. Check ZeroExtend from byte/ushort formal, local and block argument seeds May to 0..Mask(width), and SignExtend seeds a full-word possibility. Check unsigned 32-bit state seed. Verify narrow value & 7 retains its low-bit mask through the selected address proof. For depth eight, flag ? (byteValue & 7) : 255 must remain out of range and be rejected. Check each arm independently, joins, block argument conversions and unknown conversion kinds. Executable BIR validation remains independent. Build, restore, tests, runtime and qualification remain NotRun.

Редактор Codex Core. Сверка C298–C308 после смены HEAD на `d5171a54539c933109fcb0d54bd11379aa16cc02`. В этой ревизии уже есть исходники C308 и общий файл `src/Shared/RamGuardExclusion.cs`. Локально дополнена документация C308. Команды `git diff --check 357c26c d5171a5` и `git diff --check d5171a5` завершились с кодом 0. Статус SourceReviewed. Входы Synthetic, сборка, restore, тесты, runtime и qualification остаются NotRun.

### C309/C311 · FG-04/06/07/11 · C11/M11/A08/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальные C309/C311. SourceReviewed. For C309, use a complete forward join with two to eight incoming parents and paired addresses that overlap as unions but differ on every matching parent, such as parent A: left 0/right 1 and parent B: left 1/right 0. Check complete incoming predecessor sets, exact parent matching and per-access range materialization. A missing/mismatched parent, backedge, ninth input or unresolved leaf must retain the ordinary conservative path. Verify NeedsForwarding suppresses only the producer edge when all matching partitions are disjoint. For C311, use a balanced join whose Boolean guard depends on incoming constants; check the resolver separately per parent and require every parent to prove disjointness. One unresolved parent keeps overlap. Check out-of-order definitions and transfers. Preserve hold, port and commit behavior and all cross-iteration dependencies. FG-06 replay remains separate. SourceReviewed, QA Synthetic/NotRun; build, restore, tests, runtime and qualification remain NotRun.

### C310/C312 · FG-04/07/11 · M01/A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальные C310/C312. C310 сохраняет конечные множества 0..63 для чистых Roslyn-индексов через локальные значения, captures, условные arms и CFG joins, а AccessAnalysis строит envelope только из полного множества. C312 принимает identity-preserved secondary phi с нулевым шагом и constant latch reseed, разделяя первый body sample и последующий tail. Неподдержанные операции, неизвестные входы, неполные latch paths и выход за Int32 сохраняют штатный conservative отказ. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C313 · FG-07/11 · A12/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C313. RamInductionAddress guard resolver follows up to sixteen same-phase Copy/UnaryPlus definitions from each exact incoming parent edge to a typed constant. Missing, reordered or unsupported definitions retain conservative overlap. Проверка остаётся same-phase, без loop-carried distance. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C314 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C314. RoslynMemoryIndexDataflow переносит конечное множество через встроенный чистый unary minus только если все результаты остаются в 0..63. Отрицательный результат, unsigned wrap, перегруженный оператор и неизвестный operand сбрасывают факт. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C315 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C315. RoslynMemoryIndexDataflow переносит конечное множество через встроенные сдвиги с константным count 0..31, только при результатах в 0..63. Переполнение, wrapping, переменный count и неизвестные operands сохраняют консервативный путь. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C316 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C316. Finite index transfer принимает чистое конечное множество Int32 shift counts, если каждый count меньше 32. Cross-product значений и counts проверяется на диапазон 0..63, неизвестные и out-of-range counts сохраняют conservative fallback. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C317 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C317. Finite index transfer вычисляет pure Int32/UInt32 `/` и `%` по конечным неотрицательным множествам. Возможный divisor zero, неизвестный operand, неподдержанное преобразование или overflow сохраняют conservative fallback. Purity gate принимает только built-in unchecked Int32/UInt32 operands. Все quotient/remainder должны остаться в 0..63. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C318 · FG-04/07/11 · C11/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C318. BehavioralStateSnapshotTransitionInterpreter принимает `Divide` в bounded address-cell convolution после Select/phi, проверяет каждый operand pair, zero divisor и предел bank. Неподдержанные пары сохраняют маски и conservative scheduling. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C319 · FG-04/07/11 · C11/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C319. BIR address-cell convolution принимает `ShiftLeft` и `ShiftRight` после Select/phi, проверяет counts 0..31 и bank range. Неизвестные, out-of-range и overflowing пары сохраняют mask/conservative scheduling. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C320 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C320. RoslynMemoryIndexDataflow purity gate принимает pure unchecked local `i++` и `i--`, затем сохраняет finite index set с проверкой каждой предыдущей клетки. State update uses the new value, while postfix address expressions retain the old value. Checked, lifted, overloaded и non-local forms сохраняют conservative fallback. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C321 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C321. Scan array index фиксирует read старого значения до postfix update и нового значения после prefix update, а state transfer сохраняет новый local value. Порядок вычисления C# и visibility storage сохранены. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C322 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C322. Pure unchecked local compound updates `+=`, `-=`, `*=`, `/=`, `%=`, `&=`, `|=`, `^=` получают cross-product старого finite target set и чистого RHS. Zero divisor и выход за 0..63 сохраняют conservative fallback. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C323 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C323. RoslynMemoryIndexDataflow сохраняет UInt32 FlowCapture в purity gate, capture region registration и by-value initializer tracking вместе с Int32. Signedness и conservative invalidation сохранены. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C324 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C324. Array-index scan записывает pure UInt32 expressions в тот же read snapshot path, что и Int32, включая capture-backed finite sets. Storage identity и conservative unknown handling не изменены. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C325 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C325. RoslynMemoryAccessAnalysis visitor пропускает pure unchecked UInt32 local increment до существующего Access proof. Checked, overloaded и decrement forms сохраняют прежние guards. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C326 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C326. Scanner классифицирует pure unchecked UInt32 standalone increment как local update, поэтому finite capture/snapshot facts не теряются на CFG transition. Остальные формы сохраняют прежние guards. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C327 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C327. Pure unchecked local compound shifts `<<=`, `>>=` и `>>>=` получают cross-product finite target и shift-count sets. Counts ограничены 0..31, результат каждой клетки должен оставаться в bank 0..63, иначе сохраняется conservative fallback. Checked, lifted, overloaded и non-local forms не расширены. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C328 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C328. `TransactionBoundaryProjector.LocalUpdate/UpdateOpcode` теперь пропускает built-in unchecked `<<=`, `>>=` и `>>>=` для согласованных Int32/UInt32 local и byte-bank updates в существующие shift opcodes. `>>>=` явно получает `BehavioralOpcode.ShiftRight`, а scalar lowerer сохраняет unsigned operand envelope. Checked, lifted, overloaded и invalid-conversion forms остаются отказом. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C330 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C330. `OwnedConstantLookup.TryIndexRange` принимает bounded built-in left shift в индексах immutable constant arrays. Effective count использует C# width mask, source должен быть nonnegative, а `input.Max << count` обязан оставаться ниже лимита типа. Negative, overflowing и unsupported forms сохраняют typed refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C331 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C331. `OwnedConstantLookup.TryIndexRange` расширен на bounded nonnegative `/` и `%` в immutable constant-array indexes. Operand types должны совпадать, divisor range строго положителен, quotient/remainder extrema проверяются против signed/unsigned limit. Zero, negative и overflowing forms сохраняют typed refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C332 · FG-05 · A04/A05 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C332. HWIR materializer включил generated fixed-width shift nodes `shl32/64_mask`, `ashr32/64_mask`, `lshr32/64_mask` в exact expression sharing. Дедупликация разрешена только при совпадении opcode, result type, operands, wrapping overflow и fault-free contract. Signedness, count masking, conversion envelope и observable timing не меняются. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C333 · FG-05 · A04/A05 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C333. Materializer находит physical shift node внутри generated bitcast/count envelope. При совпадении physical opcode, shifted operands, operation type и final result type новые bridge nodes удаляются, а результат переиспользует первый final signal. Conversion envelope и masked-count semantics сохраняются. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C334 · FG-05 · A04/A05 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C334. HWIR materializer делит generated comparison envelopes для `!=`, `<=`, `>=` только при совпадении source comparison opcode, physical compare opcode, operands, operation type и final result type. Fault, overflow и four-state guards обязательны. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.

### C335 · FG-05 · A04/A05 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C335. Existing branch-exclusive operand-mux sharing расширен на same-opcode `and`, `or`, `xor`. Сохраняются one-use producers, равные result types, wrapping overflow и fault-free guards. Add/sub/mul opposite-opcode path и shift envelopes не изменены. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C337 · FG-05 · A04/A05 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C337. HWIR expression sharing распознаёт generated `Negate` как zero-constant плюс wrapping `sub` и удаляет повторный envelope только при совпадении operation type, operand и final result type. Fault-free, two-state и wrapping guards обязательны. Разные signedness/type, unknown operand, nonzero constant, fault или overflow сохраняют исходные узлы. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C338 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C338. `OwnedConstantLookup.TryIndexRange` принимает `condition ? whenTrue : whenFalse` для immutable constant-array indexes только в non-ref форме с одинаковым типом arms, чистым Boolean predicate и доказанными диапазонами обеих ветвей. Проверить Boolean parameter/local/literal и identity conversion, exact arm hull, nested conditionals, mismatched types, effectful predicates, user-defined conversions, negative and out-of-range arms. Typed refusal сохраняется за профилем. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C339 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C339. Проверить builtin non-lifted unary `+` в immutable constant-array indexes для Int32/UInt32 и nested range expressions. Mismatched type, overloaded operator, lifted form и out-of-range range должны сохранить typed refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C340 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C340. Проверить checked built-in `+`, `-` и `*` в immutable constant-array indexes для Int32/UInt32. Допуск возможен только если точный BigInteger interval целиком лежит в signed/unsigned result type. Overflow, lifted, overloaded и unknown forms должны сохранить typed refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C341 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C341. Проверить checked built-in `/` и `%` в immutable constant-array indexes с nonnegative dividend, strictly positive divisor interval и bounds quotient/remainder. Zero divisor, negative divisor, min/-1 overflow, lifted и overloaded forms должны сохранить typed refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C342 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C342. Проверить immutable constant-array indexes с built-in `|` и `^`, где один operand является nonnegative integer constant, второй имеет bounded range, а span не превышает 4096 candidate values и оставшийся work budget. Проверить operand order, signed/unsigned types, negative constants, nonconstant masks, overflow и budget exhaustion. За профилем сохраняется typed refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C343 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C343. Проверить immutable constant-array indexes с built-in `&` и одним nonnegative integer constant в operand order, exact candidate min/max и fallback для nonconstant, negative, overflow или over-budget forms. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C344 · FG-10/02 · T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C344. Проверить built-in identity conversion в checked context для одинакового operand/result type, включая Int32, UInt32, Int64 и UInt64 при доступном scalar profile. Ожидается существующий BIR `Copy` без изменения width, signedness, value или fault order. Проверить user-defined, changing-type, lifted и value-changing checked conversions, которые должны сохранить прежние rules/refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C345 · FG-10/02 · T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C345. Проверить checked built-in integral `&`, `|` и `^` через обычный BIR binary opcode path, включая signed/unsigned operands, literal mask alignment и both operand order. Checked add/subtract/multiply/divide/remainder, lifted и overloaded operators должны сохранить прежние gates/refusals. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C345 consumer extension · FG-04/M01 · Synthetic/NotRun

Проверить checked Int32/UInt32 `&`, `|` и `^` в pure index expressions после `RoslynMemoryIndexDataflow.PureIndexValue`. Finite-cell evaluation должна сохранить точные cells при bounded operands. Mask-only consumers могут оставаться conservative. Checked arithmetic other than bitwise, bool path, lifted and overloaded forms должны сохранить прежние отказа. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C346 · FG-04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C346. Проверить checked local `&=`, `|=` и `^=` на Int32/UInt32 в CFG, включая prefix/postfix evaluation, exact target identity, finite cells и mask transfer. Checked `+=`, `-=`, `*=` или divide updates, lifted, overloaded и non-local targets должны сохранить прежние отказа. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C347 · FG-02/04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C347. Проверить checked local integral `&=`, `|=` и `^=` с exact target/value/result types и identity in/out conversions через scalar lowering и BIR opcode path. Проверить byte/ushort promotions, nonidentity conversions, overloaded, lifted и checked arithmetic operators, которые должны сохранить typed refusal или прежний path. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C348 · FG-03/04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C348. Проверить checked Int32/UInt32 local `&=`, `|=` и `^=` через `TransactionBoundaryProjector.LocalUpdate`, включая exact BIR opcode, identity conversions, local storage identity and update order. Checked arithmetic, byte-bank targets, lifted, overloaded and nonidentity conversion forms должны сохранить refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C349 · FG-04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C349. Проверить checked byte-bank `&=`, `|=` и `^=` с promoted Int32 constant RHS 0..255 через `BankUpdate` и `UpdateByte`. Проверить operand order, exact zero-extend/truncate, dynamic RHS, negative/out-of-range constants, checked arithmetic, lifted и overloaded forms. Unsafe cases должны сохранить refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C350 · FG-04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 плюс локальный C350. Проверить checked byte-bank `+= 0`, `-= 0`, `*= 0` и `*= 1` через `BankUpdate` и `UpdateByte`, включая promoted Int32 constants и unchanged storage value/visibility. Проверить другие constants, dynamic RHS, division, shifts, lifted и overloaded forms, которые должны сохранить refusal. SourceReviewed, QA Synthetic/NotRun. Build, restore, tests, runtime и qualification остаются NotRun.


### C351 · FG-04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C351. Проверить finite cells и mask transfer для checked local bitwise updates, prefix/postfix snapshots и вложенных побочных эффектов. Проверить исчерпание общего бюджета и сохранение консервативного отказа. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C352 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C352. Проверить extrema AND/OR/XOR для независимых неотрицательных интервалов, включая несовпадающие границы и ширины 1 и 64. Проверить single-known AND и отказ при неизвестных границах или исчерпании бюджета. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C353 · FG-02/10 · T01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C353. Проверить checked integral bitwise и exact scalar identity conversions через preflight, helper ownership, memory analysis и scalar lowering. Проверить отказ для overloaded, lifted, nonidentity conversions и checked value-changing arithmetic. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C354 · FG-02/03/04/10 · C12/M01/T01 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C354. Проверить Int32/UInt32 local shift updates с Int32 count, signed logical right shift, helper local/field updates и return continuation. Проверить типы BIR, маску счётчика, порядок вычислений и отказ для неподдержанных типов. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C355 · FG-05 · A04/A05 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C355. Проверить expression-body HWIR sharing для shifts, inverted comparisons, negation и conversions. Сверить typed input signals, opcode, conversion kind, result type, fault/overflow и four-state guards. Проверить отсутствие sharing для различающихся входов и неизменность CFG path. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C356 · FG-04/06/07/11 · M01/C11/A08/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C356. Проверить finite counts 0..63, маску 31, обе стороны сдвига, Int32/UInt32 Select, phi и reinterpret через Roslyn index transfer и независимый BIR address proof. Проверить выход результата за границы банка и исчерпание бюджета, сохранение forwarding, port и commit timing. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C357 · FG-04/07 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C357. Проверить прямые константные counts -1, 64, Int32.MinValue для левого и правого сдвига в source finite-cell transfer и BIR address proof. Проверить отсутствие гарантии сохранения через source captures. Контрпример обычный индекс 64 остаётся вне 0..63 и не превращается в 0. Проверить консервативный отказ при неизвестном значении. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C358 · FG-04/07 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C358. Проверить count facts для locals, flow captures и conditional joins, отрицательные counts, 64 и Int32.MinValue, unknown fallback и обычный индекс 64. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C359 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C359. Проверить dynamic signed/unsigned shifts для 32/64 бит, пересечение count interval с границей маски, sign changes, left wrap и исчерпание бюджета. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C360 · FG-04/07 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C360. Проверить BIR modulo-count для negate, complement, add/subtract/multiply, bitwise и nested shift; divide by zero и right-shift data operand не должны терять значимые биты. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C361 · FG-04/06/07/11 · M01/A08/M13/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C361. Проверить два адреса с одним exact Select test в одном блоке и непересекающимися соответствующими arms. Проверить разные SSA tests, блоки, пересечение arms, budget exhaustion и loop recurrence с консервативным forwarding. FG-06 требует target pins от владельца целевого профиля. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C362 · FG-04/07 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C362. Проверить остатки после prefix/postfix и составных присваиваний, включая переполнение в unchecked, неизвестный RHS и исчерпание бюджета. Сопоставить c <<= k и c = c << k при k = -1, 32, 64. Проверить, что residue не становится полным адресом. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C363 · FG-02/03/04/10 · C12/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C363. Проверить Int32/UInt32 locals и Int32 helper fields, включая signed logical right shift, nested RHS и continuation. Проверить identity conversions, сохранение старого значения и отказ для неподдержанных targets. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C364 · FG-02/04/10 · T01/T13/M01 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C364. Проверить checked signed sbyte >>>= 24 против 25 на отрицательных значениях, signed short на границе 16/17, unsigned AND с dynamic RHS и signed/unsigned right shift с dynamic count. Проверить отказ для unsafe left shift, out-of-range constants и user-defined conversions. Сверить scalar и byte-bank commit. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C365 · FG-02/03/10 · T01/T13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C365. Проверить standalone packed local checked narrow по C364 и exact checked integral/Boolean bitwise для local и packed state. Проверить identity conversions, SSA merge, сохранение storage identity и порядка RHS. Проверить отказ checked overflow, lifted и неподдержанных форм. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C366 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C366. Проверить парные conditional operands для add/subtract/multiply, смену selector, ref escape и побочные эффекты в arms. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C367 · FG-04/07 · M01/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C367. Проверить stable bool capture diamonds вне и внутри циклов, изменение local/parameter, ref escape и разные selectors. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C368 · FG-04/06/07/11 · M01/A08/M13/C11 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C368. Проверить 1–3 predicates, independent and shared roots, compatible assignments, different blocks и исчерпание бюджета. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C369 · FG-06/11 · A08/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C369. Проверить sparse read default, singleton fixed lane и union across phases. Проверить guard, latency, port conflict и commit timing. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C370 · FG-04/11 · M01/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C370. Проверить singleton и sparse image, guarded reads/writes, reverse VerifyStorage replay и preserveEffect при одинаковых wires. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C371 · FG-04/07/11 · M01/C11/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C371. Проверить typed Argument ordinal, Copy, LogicalNot, bool eq/neq/xor constant, polarity и разные SSA types. Неподтверждённая identity сохраняет консервативный порядок. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C372 · FG-04/07/11 · C11/M01/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C372. Проверить forward diamond с latched argument и inverted predicate через phi, разные predecessor edges и local SSA roots. Проверить неполный diamond и loop recurrence с консервативным fallback. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C373 · FG-04/06/07/11 · A08/M01/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C373. Проверить совпадающие и противоположные guards для write/read, частично известные selector roots и пересекающиеся активные cells. Сверить полный storage range, canonical graph, WAR/WAW и консервативный forwarding. Для FG-06 target pins остаются необходимыми для qualification. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C374 · FG-04 · M04 · Synthetic/NotRun

Редактор Codex Core, HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C374. Проверить `(p ? 0 : 7) & (!p ? 0 : 7)` с ожидаемой границей 0, а также OR/XOR, двойную инверсию и разные selectors. Проверить ref escape, side effects, несовпадающие типы, исчерпание бюджета 2048 и единственный независимый проход с бюджетом 2048. При недоказанной границе сохранить отказ. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C375 · FG-04/07/11 · C11/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C381. Проверить UInt32 periodic shifts, signed/unsigned reinterpret pairs, composed suffixes, wrong word widths и exhausted traversal/progression limits. Проверить final bank bound. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C376 · FG-04/07/11 · C11/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C381. Проверить сравнения u32 около 0x7fffffff/0x80000000 и wrap, equality polarity, mixed s32/u32 отказ и bounded sample behavior. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C377 · FG-04/07/11 · C11/M13 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C381. Проверить constants включая 0xffffffff, reinterpret chain, Copy/UnaryPlus, composed operations, wrong-type edges, operation budget и final bank bound. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C378 · FG-04/07/11 · C11/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C381. Проверить crossings для обоих operands и их difference, slopes обоих знаков, equality на соседних visits, constants и loop prefix. Проверить unknown progression/final-depth fallback. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C379 · FG-04/07/11 · C11/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C381. Проверить оба направления affine/periodic, periodic period 1024 и превышение, crossings с каждым tail sample, zero split, first three visits, same-phase и carried windows. Проверить fallback для неизвестных профилей и отсутствие claim runtime/qualification. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C380 · FG-04/07/11 · C11/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C381. Проверить s8/u8/s16/u16, matching and mismatched extension, observed low bits, high-bit sign demand, ordered phase transfer, type disagreement and 16-link limit. Проверить fallback and final bank bounds. A17 writeback/runtime/qualification remain unconfirmed. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.


### C381 · FG-04/07/11 · C11/M13/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, C378–C381 локальные. Проверить signed и unsigned mixed comparison в обоих направлениях, split по zero и каждому periodic tail sample, directed distance, carried и same-phase окна. При unknown periodic profile проверить bounded fallback или отказ. SourceReviewed. Build, restore, tests, runtime и qualification — NotRun.

Для C379/C381 взять один банк глубины 8 и 12 итераций от i = 0 до 11. Для A = unchecked((uint)(i - 4)) <= (uint)(i & 3) ? ((i & 3) | 4) : (i & 3) и Q = (i + 1) & 3 ожидаемые адреса A равны [0,1,2,3,4,5,6,7,0,1,2,3]. На одной итерации совпадений с Q нет. Минимальное положительное расстояние A → Q равно 3, Q → A равно 1. Повторить с перестановкой операндов и обратным сравнением, затем с независимым вторым банком. Для signed-сравнения без обоих приведений первая четвёрка A должна измениться на [4,5,6,7]. Ожидания выведены вручную. Synthetic/NotRun.


### C382 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C386. Для обмена (x, y) = (y, x) при начальных (0, 1) проверить чередование и минимальное расстояние 1 между записью x и чтением y. Для периода 3 сравнить горизонты 1027 и 1028, во втором случае исключить экстраполяцию. Check coupled periodic recurrence closure with up to eight header arguments, shared old-state updates, 128 expression nodes, depth below 32, caller sample budget, period limit, and complete short finite horizon. Проверить final bank bound и conservative fallback. SourceReviewed, CandidateOnly для A12/A17, NotRun для runtime/qualification. Build, restore и tests — NotRun.


### C383 · FG-04 · M01/M04 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C386. Check paired conditional shifts for same and inverted selectors, 32/64-bit widths, masked count residues, overflow refusal, shared budget 2048 and one independent fallback budget 2048. Для таблицы длины 8 проверить (flag ? 7 : 1) << (flag ? 0 : 2). Ожидаются 7 и 4. Для разных селекторов при отсутствии независимой границы ожидается BehavioralExpressionRefusalException. SourceReviewed, NotRun для runtime/qualification. Build, restore и tests — NotRun.


### C384 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C386. Check same-snapshot Select and PhiSplit predicates, pure typed branches, full 32-bit cycle comparison, narrow truncation/extension, and conservative fallback. Проверить final bank bound и conservative fallback. SourceReviewed, CandidateOnly для A12/A17, NotRun для runtime/qualification. Build, restore и tests — NotRun.


### C385 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C386. Check Boolean header phi with direct seed 0/1, toggling and coupled word state. Verify same-snapshot control use and reject invalid seed or bool-as-address. Проверить final bank bound и conservative fallback. SourceReviewed, CandidateOnly для A12/A17, NotRun для runtime/qualification. Build, restore и tests — NotRun.


### C386 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core, HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 в HEAD, локальные изменения C378–C386. Check literal and closed preheader word expression seeds, evaluation once before latch, type/order constraints, 128-node budget, missing definition refusal, and direct-only Boolean seed. Проверить final bank bound и conservative fallback. SourceReviewed, CandidateOnly для A12/A17, NotRun для runtime/qualification. Build, restore и tests — NotRun.


### C387 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. Для периодов 3, 5, 6 и 1024 проверить первые три посещения и переход через конец хвоста. При периоде 1025 сравнить горизонты 1027 и 1028. Для второго без другого доказательства сохранить порядок. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C388 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. Сопоставить последовательности 3 и 4 в `Select`, сравнении и сдвиге с 12 посещениями хвоста. Для 6 и 9 ожидать 18. При НОК свыше 1024 исключить повтор по маркеру 1025. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C389 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. В одном банке сопоставить активные и подавленные обращения к одной ячейке. Проверить перенос последней записи через границу окна и отличить совпадение в той же итерации от положительных RAW, WAR и WAW. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C390 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. При p = 257 и q = 263 проверить длины 67591 и 67592. Для p = 240 и q = 336 проверить НОД 48 и НОК 1680, разные классы остатков и минимальное строго положительное расстояние на длинах 1680, 1727 и 1728. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C391 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. Для p = 257 и q = 263 сопоставить длины окон 783, 784, 65537 и 67590 с прямым перечислением. Проверить первую пару сразу за границей, отсутствие совпадений, неактивную последнюю запись и перенос через следующее окно. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C392 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. Для состояния периода 6 и адреса периода 3 проверить сокращение до 3. Изменить только последний наблюдаемый бит шестого посещения и исключить преждевременное сокращение. Первые три посещения не должны влиять на делитель. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.

## C393–C404 · FG-04/07/11 · Core Roslyn и Scheduling

Редактор Codex Core. HEAD `755bfe426337c221aaf74ecb1955d09de6537384` и локальные C393–C404. SourceReviewed. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Для full-BIR A12/A17 сохраняется CandidateOnly.

Для штатной транзакции `RamLoopBound.TripCapacity(phases)` ограничивает число итераций величиной `floor(65535 / phases) − 1`. При четырёх фазах это 16382 итерации. Предел 65536 относится к внутреннему анализу. Прежние сценарии с большими горизонтами проверяют только алгоритм на синтетических входах. Они не подтверждают допуск транзакции.

### C393 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Проверить `(i >> 5) & 63` на 5000 посещениях с переходом через период 2048. Сравнить с прямой трассой, проверить последние ячейки 62 и 63, затем отказ при глубине 63. Для НОК 67591 проверить полный конечный хвост без повторения по маркеру 65537.

### C394 · FG-04 · M01/M04 · Synthetic/NotRun

Для `table[(flag ? 0x40000000 : 0x20000000) << (flag ? 2 : 3)]` ожидать ячейку 0. Для `(flag ? 0x40000000 : 0x40000001) << 2` ожидать 0 или 4, отказ при длине 4. Сравнить `checked` и `unchecked`, отрицательные счётчики, границу знака, независимые селекторы и 64-битные операнды.

### C395 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для `s32` и `u32` проверить оба порядка сравнения, переход через ноль, 2050 и 2051 различных внутренних границ. При отказе одного доказательства проверить запасной путь и исключить потерю активного обращения.

### C396 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для адреса периода 256 и разрешения периода 15 проверить НОК 3840. Сопоставить подавленные обращения, RAW, WAR и WAW с прямой последовательностью. Проверить отказ при выходе за `TripCapacity` до календаря. Пара 65535/65536 проверяет только внутреннюю арифметику НОК.

### C397 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для p = 3, q = 2048 сравнить длины 2054, 2055 и 6143. Проверить обе ориентации пары, первое совпадение за горизонтом, обращение на стыке окон и строго положительное расстояние до записи.

### C398 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для p = 4096 и q = 2048 проверить НОД 2048, НОК 4096 и длину 8192. При единственной активной паре с одинаковыми остатками проверить совпадение в одной итерации и положительную дистанцию 2048. Для остатков 2047 и 0 ожидать 1.

### C399 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для периодов 2048 и 1539 взять 8000 посещений в обеих ориентациях. Сравнить с прямым просмотром, включая повторные обращения к одной ячейке, отключённые обращения и перенос через границу окна. Проверить длины 5126 и 5127 по обе стороны порога 2048 + 2 × 1539.

### C400 · FG-04 · M01/M04 · Synthetic/NotRun

Для `table[(flag ? int.MinValue : int.MinValue + 1) >>> 30]` обе ветви дают индекс 2. Проверить принятие при длине 3 и отказ при длине 2. Сравнить `>>` и `>>>`, смешанные знаки, счётчики 0, 32, −2 и эквивалентные случаи для 64 бит. Проверить однократное вычисление адреса.

### C401 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для периодов адреса 31 и активности 37 сравнить маску с прямым просмотром на окнах 1024, 1025 и 5000. Отдельно проверить выключенный выход за глубину банка, отсутствие разрешённых посещений и первый разрешённый доступ сразу после конца окна.

### C402 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для a = trip mod 31 и g = trip mod 37 взять 5000 посещений. Писать при g = 0 в `(a == 0 ? 0 : 1)` и читать при g = 2 из `(a == 2 ? 0 : 2)`. Обе маски содержат ячейку 0, но в одной итерации конфликта нет. Повторить с чтением при g = 0 и a = 0 для положительного случая.

### C403 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

Для входа C402 с чтением при g = 2 проверить минимальное RAW-расстояние 2. Сопоставить результаты с прямым просмотром для WAR и WAW, перехода через префикс, границ 1, 64 и 65, раннего исчерпания бюджета и случая без совпадений.

### C404 · FG-04/07/11 · C11/M13/A12/A17 · Synthetic/NotRun

При 5000 посещениях взять `a = (a + 1) & 2047` с началом 0 и адресом `(a >> 5) & 63`. Сравнить прямой, обратный и перемежающийся просмотр на позициях 1026/1027, 1090/1091 и 2050/2051. Для конечного следа без повтора проверить неполный последний блок, обмен связанных переменных и отказ при превышении бюджета. Для обновления `a = (a + 1) ^ 0x10000` с тем же адресом младшие 11 бит повторяются через 2048 шагов. Полное слово при этом меняется. Сравнение полного слова не должно использовать сокращённое доказательство адреса.

## C405–C410 · FG-04/02 · M01/M02/M04/T01/T02 · Synthetic/NotRun

Владелец записи: Codex Core. Ревизия исходников: HEAD `755bfe426337c221aaf74ecb1955d09de6537384` плюс локальные C393–C410. Статус SourceReviewed, входы Synthetic, проверки NotRun. Build, restore, tests, runtime и qualification не запускались.

### C405–C406 · прямоугольная форма и координаты

Сверить `int[,]` с размерами 2×3, rank 3 2×2×2 и rank 4 2×2×2×2. Проверить инициализацию точной формы, нулевое заполнение без initializer, отказ для нулевой оси, mismatched initializer, неверного типа leaf, произведения 2×129 и иных total >256. При 2×3 `[1,2]` должен стать row-major индексом 5 в typed BIR ROM/Select. `[0,3]` должен быть отвергнут по второй оси, хотя плоское значение 3 находится внутри длины 6. Проверить независимо известные координаты, неизвестный диапазон, signed/unsigned typed coordinates, source order, максимальную ёмкость ROM 256 и отказ при недоказанном попадании.

### C407–C408 · локальная таблица и shape intrinsics

Проверить local immutable table в scalar behavioral, helper/source projection и packed state: один initializer, точный тип, прямые element reads и shape calls. `int[,] a = new int[2,3]` даёт Rank 2, Length 6, GetLength(1)=3, GetLowerBound(1)=0, GetUpperBound(1)=2. Проверить GetLength/GetLowerBound/GetUpperBound с непостоянной, отрицательной и axis==Rank координатой, alias/ref/out/capture/escape, изменение после объявления, повторные declaration sites и превышение лимита. Проверить operation scan 65536 и nesting depth 256 как профили приёмки.

### C409 · FG-02 · T01/T02 · unchecked coordinate conversion

Для `unchecked((byte)(256 + (x & 3)))` и `unchecked((int)(4294967296L + (x & 3)))` проверить доказанный диапазон 0..3 и сохранение исходного Convert в BIR. `unchecked((byte)(254 + (x & 3)))` пересекает byte wrap и должен получить типизированный отказ для extent 4. Сравнить checked conversion, identity conversion, signed/unsigned границы и 32/64-bit destination.

### C410 · FG-04 · локальные таблицы в scalar CFG

Проверить acyclic scalar CFG `if` с одним shared local table, созданной до ветвления и читаемой на обеих ветвях, затем после join. Точное `IArrayCreationOperation` должно сохраниться через все predecessor по `ReferenceEquals`; scalar local phi остаётся. Два разных branch-local создания, разные type/tree/span, loop, escape, неподходящая ownership и более 16 array declarators должны отказать. Линейный метод остаётся source projection. Сопоставить корректность `cfg.OriginalOperation` source identity и локального `TryLocalTable` proof.

## C411–C417 · FG-04 · M03/M04/M05 · Synthetic/NotRun

Редактор Codex Core. Проверен HEAD `4620abaf9ea7eb022c0dab6111505d30ec4bcbc0` с промежуточной реализацией C411–C414 и локальными изменениями C411–C417. Статус SourceReviewed, входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun.

### C411–C412 · форма и адресация строк

Для `int[][] t = new[] { new[] { 10, 11 }, new[] { 20, 21, 22 } }` сверить константы `t[0][1] == 11` и `t[1][2] == 22`. Для `t[x & 1][y & 1]` проверить адреса 0–3, слова ROM, порядок вычислений и эквивалентный `Select`. `t[0][2]` должен получить отказ, хотя плоский адрес 2 существует. Сверить суммы длин 256 и 257, нулевое заполнение, скобки вокруг строки, отсутствие инициализатора внешнего массива, пустую строку, `null`, повторное использование строки, запись, захват и передачу по ссылке.

### C413–C416 · размеры строк и связанные индексы

Для `t[r].Length`, `t[r].Rank`, `t[r].GetLength(0)`, `t[r].GetLowerBound(0)` и `t[r].GetUpperBound(0)` проверить значения для каждой достижимой строки. Отказать для непостоянной/отрицательной оси и оси 1. Для одинакового стабильного bool selector проверить парные row/column choices, включая обратную полярность и выход одной ветви за короткую строку. Положительный from-end случай: `t[x & 1][t[x & 1].Length - 1]`; отдельно `t[x & 1][t[x & 1].GetUpperBound(0) - 0]`. Проверить отказ при разных выражениях row index, разных row lengths, k за границами и превышении proof budget. Проверить preflight, owned closure, packed path и scalar path с одной `Compilation`.

### C417 · одинаковые слова и выбор смещения

Для `new[] { new[] { 7, 7 }, new[] { 7, 7, 7 } }` при допустимых индексах сравнить результат с Constant и убедиться, что динамические row/column expressions всё равно вычисляются ровно один раз. Для равномерных префиксов длины 4 проверить row*4 как `ShiftLeft`; для stride 3 — `Multiply`; stride 1 — прямой row index. При разной длине до Last проверить ROM/Select offsets. Убедиться, что длина последней строки не меняет её prefix offset. Это проверяет scalar BIR lowering; бюджетный выбор RAM target остаётся NotRun и открыт.

## C418–C423 · FG-04/14 · M05/§7.04/§8.01 · Synthetic/NotRun

Редактор Codex Core. Ревизия `949e20ea63d0d87d1cdc6c4c8f7032039a90ab54` включает C418–C423. Статус SourceReviewed, входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun.

Для C418 проверить соседние одинаковые слова, ненулевую последнюю ячейку, нулевой хвост и одно значение на всём адресном домене. Для C419 сравнить оба порядка проверки битов с деревом диапазонов, включая два диапазона, повторяющиеся поддеревья и таблицы длиной 1, 3, 255 и 256. Включить однобитный адрес и широкие адреса с установленными старшими битами. Для C420 проверить точную границу 257/258 узлов скалярного модуля и 4096/4097 узлов вместе с экземплярами иерархии. Ожидаемые отказы при превышении — `HWC0702` и `HWC0712` соответственно.

Для C421 сравнить каждое слово с `base + index`, `base - index` и `base XOR index`. Включить переполнение по ширине 8 и 64 бита, знаковый результат, несовпадение одного слова и равную стоимость вариантов. Арифметика допустима только при строгом выигрыше. Для неполной таблицы проверить возврат нуля при адресе, который после сужения совпал бы с существующей ячейкой.

Для C422 проверить цепочку ROM с обратным порядком имён, повторяющиеся ненулевые слова, точные метки, нулевое значение по умолчанию и полностью нулевую таблицу. Сверить остановку и сброс с исходным расписанием. Для C423 переставить узлы входного модуля и сверить выбор общего чтения и сохранение идентификаторов. Различие сигнала адреса, типа, длины или хотя бы одного слова должно исключать объединение.

## C424–C431 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

Редактор Codex Core. HEAD `949e20ea63d0d87d1cdc6c4c8f7032039a90ab54` содержит C393–C423; локальный diff C424–C431. SourceReviewed по `RamInductionAddress.KnownBits.cs`, `RamInductionAddress.cs`, `RamInductionAddress.PeriodicShift.cs`, `RamWritebackSchedule.cs`, `TransactionBlockOrder.cs` и callers `BehavioralStateSnapshotTransitionInterpreter.Transaction.cs`, `TransactionFsmMaterializer.cs`, `RamScheduleProjection.cs`. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun; full-BIR CandidateOnly, FG-06 target pins отсутствуют.

Для C424–C425 проверить константы `s32/u32`, копирование, `Reinterpret`, `Select`, полные и неполные входы `phi`, сужение с расширением, переносы, заёмы и знаковый бит. Включить глубины банка 1, 3, 63 и 64, отрицательный индекс, пропущенного производителя и превышение 128 посещений или глубины 32. Начальное значение `phi` не считать инвариантом.

Для C426 проверить множители с нулевыми младшими битами на одной и обеих сторонах, умножение на ноль, `((opaque & ~31) | (i & 31)) & 31` и вариант с меняющимся младшим битом маски. Сравнить все 32 бита итогового индекса и границы банка до и после заполнения кэша из 4096 запросов.

Для C427 проверить определяющий ноль AND и единицу OR, неизвестную величину сдвига, счётчики 1 и 34, арифметический и логический сдвиги. Для C430 сравнить `Select` с вариантами `{1, 2}` и `{0, 3}`. При глубине 4 ожидаются непересекающиеся множества. При глубине 3 ячейка 3 запрещает такое доказательство. Проверить неизвестные старшие биты, 64 и 65 пар в `Combine`, сохранение младших шести битов при сужении, `((s ? 1 : 2) * 3) & 2` и перенос старших битов при правом сдвиге. Множество остатков само по себе не доказывает период.

Для C428 при неизвестном расстоянии по очереди убрать из исходного расписания каждое ребро `read → capture`, `capture → read`, `capture → commit` и `commit → next capture`. Ожидается отказ. При доказанном отсутствии пересечения дополнительное ребро не требуется. При точной дистанции сверить направление RAW, WAR и WAW и ближайшее расстояние. Для C429 сравнить `x & 31` с `(x + 4) & 31` в одной фазе. Подменить общее слово, перенести обращение в другую фазу и добавить обязательную зависимость чтения. Убедиться, что сохраняются обязательные рёбра, передача ожидающей записи, удержание значения при отключённом чтении, число портов и такт commit.

Для C431 взять запись по индексу `g ? (s ? 1 : 0) : (s ? 0 : 1)` с условием `g` и чтение по индексу `s ? 0 : 1` в одном блоке. Оба множества ячеек равны `{0, 1}`, но при `g` адреса всегда различаются. Сверить отсутствие лишнего ожидания и мультиплексора в проекции расписания и FSM. Сделать одну активную строку совпадающей и проверить сохранение передачи данных. Повторить с перестановкой селекторов, инверсией условия, разными блоками и неполной таблицей. Проверить удержание результата отключённого чтения и атомарную фиксацию записи.

## C432–C433 и CS0266 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`; локальный diff в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `RamInductionAddress.cs`. SourceReviewed. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Full-BIR CandidateOnly, FG-06 target pins отсутствуют.

C432. Проверить ветви с 0, 1 и 16 промежуточными блоками, включая прямой переход к слиянию с одной стороны. Сверить непосредственных предшественников и полярность при инверсии условия. Добавить 17-й блок, боковой вход, обратное ребро, развилку, третьего предшественника и разные точки слияния. Такие случаи запрещают прямое связывание по форме ветвей через `TraceArm`. Отдельно проверить C434: 17 блоков и вложенные diamonds могут дать edge facts, только если все нужные рёбра forward и каждый selector доказан; боковой вход, backedge, неизвестный selector или неполный join должны оставить путь возможным.

C433. Проверить логический phi с одним типизированным параметром на всех входах. При общей полярности ожидается восстановление номера параметра и полярности. При разных полярностях или номерах параметров сохранить локальную идентичность. Для констант true/false и false/true в непосредственных предшественниках проверить обе полярности ветвления. Добавить одинаковые константы, чужое определение, неполные входы, несовпадение типов, глубину 8/9 и бюджет 32/33. Сверить решение о передаче данных в BIR, расписании и FSM, включая случай одного совпадающего активного адреса.

CS0266. Проверить совпадающий с `source.Order`, отсутствующий и неверный `ProducerOrder`. В последних двух случаях нельзя выводить константу или подставлять номер по умолчанию.

## C434–C436 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`, локальный diff в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. SourceReviewed, full-BIR CandidateOnly. Целевые pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C434. Проверить слияние путей с общими и различающимися условиями. Наследовать только условия, обязательные для каждого входа. На цепочке из 17 блоков проверить отдельное доказательство по рёбрам при отказе `TraceArm`. Добавить боковой вход, обратное ребро, неизвестное условие и неполное слияние. Проверить предел в семь предыдущих условий плюс текущее и три кандидата на слияние.

C435. Сравнить адреса `a ? (b ? 0 : 1) : 2` и `a ? (b ? 1 : 0) : 3` при общих параметрах. Ожидается исключение передачи данных между несовместимыми строками. Заменить 1 во втором адресе на 0 и проверить сохранение зависимости при `a && b` в BIR, расписании и FSM. Проверить повтор с двумя и одним селектором при исчерпании бюджета широкой таблицы. Пустая или отсутствующая строка запрещает использовать такую таблицу.

C436. Проверить логический phi с 2 и 8 предшественниками, константами обоих значений из непосредственных родителей и общей полярностью относительно параметра. Включить `a ? (b ? true : true) : false` и инверсию. Неполные входы, чужая константа, единственное значение, расхождение полярности и неизвестное условие на одном из рёбер должны исключить это доказательство.

## C437–C446 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C437. Проверить формулы над одним, двумя и тремя типизированными стабильными bool-параметрами: `!a`, `a & b`, `a ^ b`, `a == b`, `a ? b : false`. Сверить все строки truth table и нормализацию инверсии/перестановки входов. Добавить четвёртый вход, не-Boolean operand, чужой тип, недоступное или более позднее определение, неподдержанный opcode, глубину/посещения сверх бюджета. Для отказа не создавать устойчивый formula selector; локальная SSA identity сохраняется.

C438. Перенести формулу через Copy/LogicalNot, полный phi и forward CFG diamonds с теми же входами и полярностью. Проверить точную карту предшественников, входы phi, внешние определения, side entry, backedge, неизвестный edge fact, разные ordinals и exhausted budget. Неподтверждённое межблочное соответствие не должно связывать разные селекторы.

C439. Сравнить адресные строки записи `(a & b) ? 1 : 0` и чтения `(a | b) ? 0 : 1`. Без guard существует совпадение при `a != b`, поэтому forwarding dependency сохраняется. При доказанном guard `a == b` строки непересекаются для обоих значений общего состояния, и лишняя forwarding dependency может быть снята. Добавить ровно одну совпадающую строку под guard и проверить, что зависимость остаётся. Повторить с инверсией формулы, общими формулами разного представления, неразделяемыми SSA входами, неизвестными/лишними входами и превышением трёх входов. Сверить BIR, `NeedsForwarding`, календарь/FSM, обязательные read dependencies, число портов и atomic commit.

C440. Проверить phi `a ? b : c`, инверсию результата и эквивалентный `Select` через последовательность полных forward joins с 1 и 8 предшественниками. Все входы должны выражаться через общий набор до трёх стабильных bool-параметров и необходимые edge conditions. Проверить перекрывающиеся области родителей: равные значения допускают proof, несовпадающие требуют fallback. Добавить недоказанное условие с различными входами, отсутствующий predecessor, непокрытые строки truth table и join вне forward-порядка. Убедиться, что цепочка с корректным предшествующим C436 proof продолжает работать, а недоказанный phi сохраняет прежнюю SSA identity.

C441. Для `TransactionGuard.Exclusive` проверить противоположные условия, пару `a & b` и `!a`, а также неизвестную формулу. Для `EnabledCells` взять запись по адресу `a ? 1 : 0` при `a & b` и чтение по постоянному адресу 0. Передача записанного значения не требуется. Снять условие записи и проверить, что зависимость снова учитывается. Для проверки границ, выбора ячейки чтения и фиксации записи сохранить полную таблицу.

C442. Для `int`, `uint`, `long` и `ulong` проверить все шесть сравнений с типизированной константой в обоих порядках. Включить минимум, максимум, ноль, знаковый бит и соседние значения. Проверить цепочки `Copy` и `UnaryPlus`, несовпадающий тип и недоступное определение.

C443. Для одного параметра сравнить два порога и равенство, например `x < 4`, `x < 8`, `x == 4`. Сверить допустимые строки в точках 3, 4, 5, 7 и 8. Повторить с разными параметрами. Четвёртое условие не должно исключать возможное совпадение.

C444. Для логического phi потребовать покрытия всех выполнимых строк и совпадения значений на пересечениях. При разных значениях на выполнимой строке сохранить прежнюю проверку. Сопоставить запись и чтение по одному адресу под условиями `x < 4` и `x >= 8`, затем заменить второе условие на `x >= 3`. Во втором случае сохранить передачу данных при 3 в BIR, расписании и FSM.

C445. Проверить расширения `byte → int`, `sbyte → int` и `uint → long`. Включить пороги внутри диапазона, на границах и сразу за ними. Для `byte` сравнение с 256 не должно сводиться к сравнению с нулём. Не переносить порог через `Truncate`, `Reinterpret` или знаковое расширение в беззнаковый тип.

C446. Для вложенного `Select` без отдельного столбца проверить условие `x < 8`. При `x < 4` выбирается истинная ветвь, при `x >= 4` возможны обе. Повторить с инверсией, независимым параметром и неизвестным условием.

## C447–C450 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C447. Проверить все шесть сравнений двух целых параметров в обоих порядках. Включить одинаковый параметр с разными смещениями и разные параметры после расширения в общий тип. Для `константа - x`, несовпадающих типов и неподтверждённых источников сохранить прежний порядок.

C448. Исключить сочетания `x < y` и `y <= x`, а также `x < y`, `y < z`, `z <= x`. Проверить обе возможности для `x != y`, совместимость с порогами, независимые параметры и границы знаковых и беззнаковых 64-битных чисел. Включить три сравнения шести параметров. Четвёртое неподтверждённое условие не должно исключать строку.

C449. Для расширенных байтов проверить `x + 1`, `1 + x` и `x - 1`. При `x < y` и `y <= x + 1` возможно совпадение при `y = x + 1`. Для общего адреса проверить сохранение передачи данных в BIR, расписании и FSM. Для произвольного `int x` исключить перенос через `x + 1` и через пару операций `(x + 1) - 1`, если промежуточный результат может переполниться.

C450. Сравнить числовые phi с 1 и 8 предшественниками при одинаковых номере параметра, исходном типе и смещении на всех ветвях. Изменить один номер, тип или смещение. Отдельно проверить входной блок, пропущенного предшественника, обратное ребро и границу 32 посещений. При недостаточном доказательстве не снимать зависимость на основании этого phi.

## C451–C456 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C451. Сверить `NumericOperand` для сравнения и адреса. Проверить номер параметра, ширину, знаковость и смещения при расширениях `byte`, `sbyte`, `uint`. При замене параметра на независимый диапазон прежнего параметра использовать нельзя.

C452. Для каждой выполнимой строки проверить нижнюю и верхнюю границы при обоих порядках `!=`. Если хотя бы один допустимый порядок выходит из банка, доказательство непригодно. Включить глубины 1, 8, 63 и 64, ячейку 63 и отрицательный индекс.

C453. При глубине 8 проверить `x >= 0 && x < 8 ? x : 0`, `4 <= x && x < 12 ? x - 4 : 0` и `4 <= x && x < 12 ? 11 - x : 0`. Ожидаются ячейки 0–7. При замене `< 12` на `<= 12` возможны 8 и −1. Сверить полный набор ячеек в FSM и зависимости чтения в расписании.

C454. Проверить обязательные условия при входе в блок определения и использования. Включить последовательные переходы, слияние, боковой вход, обратное ребро и неизвестное условие. Разрешение эффекта без доказанной границы индекса не даёт допуска.

C455. Пропускать только доказанно невозможные строки. После расчёта всех возможных строк заполнить пропуски общим непустым объединением. При провале возможной строки не принимать частичную таблицу. Проверить повтор с меньшим числом селекторов и прежний отказ при отсутствии доказательства.

C456. Для расширенных байтов проверить `x >= y && x < y + 8 ? x - y : 0` при глубине 8. Ожидается диапазон 0–7 даже при больших значениях обоих параметров. Заменить `<` на `<=` и отдельно убрать нижнюю границу. Возможность индекса 8 или отрицательного результата должна исключить допуск по этой проекции.

## C457–C460 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C457. Проверить адреса из двух источников SSA в сложении, вычитании и произведении. Сверить наборы ячеек в BIR, расписании и FSM при общих и независимых параметрах.

C458. Проверить совместные границы двух параметров, включая противоречивые отношения и обе ветви неравенства. Проверить исчерпание бюджета 4096 назначений и сохранение консервативного порядка.

C459. Проверить промежуточное переполнение 32-битных знаковых и беззнаковых операций, включая выражение, чей конечный результат попадает в банк после переполнения. Частичное доказательство не должно снимать зависимость.

C460. Проверить `3*x < 12`, `3*x == 5`, `-3*x < -6`, нулевой множитель и крайние пороги в обоих порядках сравнения. Проверить отказ переноса при возможном переполнении.

## C461–C463 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C461. Проверить цепочки `2*(x+1)-3`, `5-x`, умножение на ноль и отрицательную константу. Проверить знаковые и беззнаковые границы и промежуточное переполнение даже при допустимом конечном результате.

C462. Проверить сравнения `3*x+1 < 3*y+5` и `-3*x+1 < -3*y+5`, равенство и неравенство, оба порядка операндов, точную и неточную делимость разности. Проверить отсутствие ложного исключения ячеек в BIR, расписании и FSM.

C463. Проверить `3*x+1 < x+5`, `x < 3*x`, `0*x < y` и `x < 0*y`, отрицательные и нулевые коэффициенты и крайние пороги. Разные ненулевые коэффициенты независимых источников и неподтверждённое отсутствие переполнения должны сохранять прежний порядок.

## C464 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить копии, унарный плюс, отрицание и побитовое дополнение в обеих сторонах сравнения, включая `~x < ~y`, `-x == -y` и расширенный байт перед отрицанием. Проверить знаковые и беззнаковые крайние значения, двойные операции и достижимый Int32.MinValue. При возможном переполнении отрицания зависимость сохраняется. Сверить ячейки и передачу данных в BIR, расписании и FSM.

## C465–C467 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C465. Проверить индексы с `&`, `|`, `^`, `~` и отрицанием над общими и независимыми источниками. Включить знаковый минимум и маски старшего бита. Сверить ячейки и зависимости в BIR, расписании и FSM.

C466. Проверить левый и правый сдвиги знаковых и беззнаковых слов, счётчики −1, 0, 31, 32 и 33. Проверить арифметический правый сдвиг отрицательного слова и потерю старших битов при левом сдвиге.

C467. Проверить деление положительных и отрицательных значений с округлением к нулю, нулевой делитель и Int32.MinValue / −1. При недопустимой паре или исчерпании бюджета сохранить прежнюю зависимость без частичной маски.

## C468–C471 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C468. Проверить вложенные Select с прямым и инвертированным условием, в том числе условие, следующее из другого селектора. При неизвестном условии сохранить обе ветви или прежний отказ.

C469. Проверить полный forward phi с единственным возможным предшественником, двумя возможными входами, неполным набором и обратным ребром. Вложенное слияние должно выбирать вход независимо от родительского блока.

C470. Проверить маску родителя по фактам ребра и условиям входа, включая константные деревья и противоречивые строки. Сверить ячейки и зависимости в BIR, расписании и FSM.

C471. Проверить источник индекса, отсутствующий в условиях, при полном диапазоне и при свободном слоте. Проверить лимит слотов и бюджет назначений. При превышении лимита или выходе за банк частичная маска недопустима.

## C472–C474 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C472. Проверить выражения с 1–6 общими числовыми источниками и повторным использованием одного SSA. При превышении шести слотов сохранить консервативный порядок.

C473. Проверить транзитивные границы через промежуточный источник, равенства и неравенства. Сверить наборы ячеек и зависимости BIR, расписания и FSM с совместными назначениями.

C474. Проверить большие независимые диапазоны, узкую диагональ равных источников, границу 4096 назначений и исчерпание бюджета префиксов. При отказе частичная маска недопустима.

## C475–C477 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C475. Проверить вложенные phi и два операнда из одного слияния. На каждом повторе выбирать общего родителя для всех phi этого блока. Сверить ячейки и зависимости в BIR, расписании и FSM.

C476. Проверить повторные Select с прямым и инвертированным условием, в том числе одинаковые локальные имена в разных областях. Не связывать нестабильные селекторы разных блоков.

C477. Проверить факты отдельных рёбер, противоречивые альтернативы и полное объединение масок. При отказе любой возможной альтернативы или исчерпании 64 попыток сохранить консервативный порядок.

## C478–C480 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `RamGuardExclusion.cs`, `TransactionBlockOrder.cs` и `RamScheduleProjection.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C478. Проверить беззнаковое деление на 1, 2, 8 и 2^31, старший бит и значения по обе стороны кратного делителя. Нулевой делитель и неподтверждённая константа не должны давать доказательство.

C479. Проверить знаковые делители ±2^k, отрицательные и положительные делимые, точное и неточное деление, Int32.MinValue. Делитель −1 исключён. Сверить округление к нулю и поправку переноса при отрицательном делителе.

C480. Проверить непересекающиеся и пересекающиеся WAR/WAW в одном блоке, взаимно исключённые guards и неизвестные адреса. Сверить RAW forwarding, локальные зависимости сертификата, публичный граф, порты и commit. Межитерационные зависимости сохраняются.

## C481–C483 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `RamInductionAddress.cs` и `RamInductionAddress.PeriodicRecurrence.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C481. Проверить s32/u32 деление на константы, включая 0, −1 и 0x80000000 для u32. Проверить типы, порядок определения и переинтерпретацию слова. Неподтверждённый делитель должен давать отказ.

C482. Проверить окна знакового частного при возрастающем и убывающем делимом, переход через ноль, неполное деление и границы первых трёх итераций. Сверить пересечения адресов в фазе и между итерациями.

C483. Проверить рекуррентный индекс, у которого равные младшие биты дают разные будущие частные. Проверить полное 32-битное состояние и беззнаковое деление на степень двойки с маской. При исчерпании бюджета сохранить консервативный порядок.

## C484–C486 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `RamInductionAddress.cs` и `RamInductionAddress.PeriodicCondition.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C484. Проверить сложение и вычитание u32, умножение на операнд с постоянным значением после трёх начальных итераций. Включить переход через знаковую границу и промежуточное переполнение. При отсутствии непрерывного знакового представления отклонить проекцию.

C485. Проверить окна u32 деления при переходе через 0x80000000 и 0, делители 1, 2 и 0x80000000. Сверить частное и пересечения адресов по обе стороны разреза. Для большого шага проверить оценку числа окон по числу посещений.

C486. Проверить составной индекс с масками наблюдаемых битов, повторными источниками и переходом через границу слова. Сверить наборы ячеек и межитерационный порядок. При превышении бюджета сохранить консервативный порядок.

## C487–C489 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C487. Проверить составные индексы с независимыми периодами операций и guards, когда общий НОК превышает предел. Сверить маску с независимым перебором при периодах 256 и 257 для окон длиной 65536, 65537 и 65792 после префикса.

C488. Проверить взаимно простые и кратные периоды, повторяющиеся ячейки, полный круг и остаток длины по обе стороны границы i < L%p. При исчерпании бюджета частичная маска недопустима.

C489. Проверить sameIteration и carried-пары со сдвигами, включая отключённые обращения и границы окон. Сверить минимальную положительную дистанцию и порядок записи с прямым перебором.

## C490–C492 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C490. Проверить вложенные операции с периодами 256 и 257, внешней маской и повторным использованием источника. Сверить конечную маску с прямым перебором.

C491. Проверить SegmentedSelect с постоянным и периодическим условием, включая неактивную ветвь и границы BlockEnd. Нулевой период без доказанной неизменности окна не должен сокращаться до 1.

C492. Проверить до восьми меняющихся частей двух адресов и guards с раздельными началами и сдвигом. Проверить нехватку слотов, бюджета и разбиения. Частичная маска при отказе недопустима.

## C493–C495 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальные изменения в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

C493. Проверить редкие активации при длинном окне и разных периодах адреса и guard. Сверить упорядоченные offsets по ячейкам с прямым перебором.

C494. Проверить carried-расстояния 1, 64, 65 и больше, обе ориентации короткой стороны и совпадающие offsets. Одновременные обращения не должны давать нулевую carried-дистанцию.

C495. Проверить последнее активное обращение перед границей окна, первое после неё и окна без активности. При исчерпании отдельного бюджета сохранить консервативный путь без частичного обновления latest/nearest.

## C496 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить WindowDistance при `p == q`, `p != q`, полном и неполном цикле. Для разных периодов быстрый residue-путь не допускается. Сверить минимальную положительную дистанцию, sameIteration и консервативный replay.

## C497 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить один изменяющийся лист при периодах 1, 2, 64 и 1024, неполном окне и повторяющихся ячейках. Сверить активность, совпадение второго адреса и пустую маску. При выходе за глубину или нехватке полного периода сохранить отказ.

## C498 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить p != q при общем цикле 1, 2, 65536 и за пределом 65536, полный и неполный хвост, sameIteration и carried. Сверить минимальную положительную дистанцию, latest и консервативный residue-путь. Проверить границы ячеек и отказ при выходе за depth.

## C499 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить carried latest до первого окна, между окнами и после последнего активного события. Проверить строгую положительную дистанцию, обновление только для carried режима, sameIteration без изменения latest, пустые окна и границы ячеек.

## C500 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить AddressPeriodAt == 0, guard period 1 и составной период через НОК. Сверить полный конечный span, границы последнего события, пустую активность, бюджет WindowEvents и отказ при выходе за depth.

## C501 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить один изменяющийся лист с периодом 1, 2, 64 и 1024 при достаточном и недостаточном бюджете. Сверить, что полный период списывается до маски, а пустая маска или выход за depth не публикуются.

## C502 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить длинное carried-окно со skipAt/resumeAt, ближайшие расстояния до и после пропуска, пустые окна и границы блока. Убедиться, что latest обновляется на каждой посещённой итерации и sameIteration сохраняет прежний быстрый путь.

## C503 · FG-04/11/06 · M01/M13/M11 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `f08741cd8e75d6bef3610373d339ab9fb5b42ee0`. Локальная правка в `RamInductionAddress.cs`. Full-BIR — CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить carried-окно со skipAt/resumeAt, активными и пустыми событиями, расстояниями на границе окна и несколькими ячейками. Сверить перенос latest, минимум nearest и строгую положительную дистанцию. При отказе табличного переноса должен выполняться полный консервативный проход без частичного состояния.

## C505 · FG-05/06 · Scheduling → HWIR · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `f08741cd8e75d6bef3610373d339ab9fb5b42ee0`. Локальная проверка `AdmittedStepHwirMaterializer.cs`. Full-BIR — CandidateOnly, target pins отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun.

Проверить валидированный admitted Step с четырьмя effects, тремя reads, NextMemory 65 536 байт и корректными pins. Ожидается typed refusal после всех проверок. Зафиксировать отсутствие HWIR consumer и сохранить отказ при malformed boundary или пустых коллекциях.


## C506 · FG-02/03 · T12/C01/C06 · Synthetic/NotRun

SourceReviewed, редактор Codex Core, базовый HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` плюс локальный diff в `RoslynScalarOperationFacts.cs`, `RoslynScalarEffectPreflight.cs`, `TransactionLoopBound.cs` и `BehavioralStateSnapshotTransitionInterpreter.Transaction.cs`. BuildConfirmed для Release. Вызов `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` завершён с 0 ошибками и 1150 предупреждениями. Сценарии, runtime и эквивалентность NotRun.

- [ ] Через `BoundedRoslynHardwareFrontend.Extract` сопоставить C#, BIR и HWIR для `enabled && ((x >> n) & 7) == 3` и `skip || ((x + 1) / 4) % 8 == 2` в unchecked. Проверить обе ветви, знаковые границы, счётчики −1, 31, 32, 63, 64, вложенные преобразования и сохранение ширины.
- [ ] Для делителя из входа, checked-переполнения, вызова с эффектом, перегрузки, lifted-операции и неподдержанного преобразования проверить HWR0405 либо более раннюю диагностику. Сверить глубины 64 и 65. Недоказанное выражение не должно попасть в пропускаемую ветвь `Select`.
- [ ] Сравнить `i < (x & 7)` и `i < +(x & 7)` для Int32. Проверить диапазон [0,7], маску, порядок определений, заголовок FSM и интерпретатор снимка. Проверить отказ при неверном типе, обратном порядке определения, недоказанной границе или трёх независимых входах.

## C507 · FG-03 · C06 · Synthetic/NotRun

SourceReviewed, редактор Codex Core. HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными изменениями C506 и C507. Входы C507 — `TransactionFsmBir.cs`, `TransactionLoopBound.cs`, `RamControlBinding.cs`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` и `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q`. Ошибок 0, предупреждений 1150 и 1048 соответственно. Поведение, RTL и эквивалентность NotRun.

- [ ] Сверить верхнюю границу в Roslyn, `TransactionLoopBound.Derive` и `RamControlBinding.ValidatePhysical` для `i < ((x & 7) & 131071)`, перестановки маски и варианта с унарным плюсом. Ожидается 7. Для `((x & 10) & 5) + 1` ожидается 1. Проверить нулевой проход при входе 0 в первом примере и однократность записи на каждой фактической итерации.
- [ ] Для `byte b` проверить `b & 131071` с максимумом 255. Для `ushort u` проверить `u & 65543` с максимумом 7. Для `sbyte` со значением −1 сохранить знаковое расширение и отказ при превышении лимита. Проверить отказ при недоказанном промежуточном переполнении, трёх разных формальных входах и подмене физической границы.

## C508 · FG-03 · C06 · Synthetic/NotRun

SourceReviewed, редактор Codex Core. HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C508. Входы — `BehavioralScalarExpressionLowerer.cs`, `TransactionFsmBir.cs`, `TransactionLoopBound.cs` и `RamControlBinding.cs`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` и `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q`. Ошибок 0, предупреждений 1150 и 1048 соответственно. Поведение и эквивалентность NotRun.

- [ ] Для Int32 `i < (((x & 7) | -8) ^ -1)` сверить исходное условие, порядок BIR и физическую границу. Промежуточный диапазон от −8 до −1, итог равен `7 - (x & 7)`. Проверить x = 0, 7, −1 и Int32.MinValue, перестановку констант, формы `~7` и `~0`, нулевой проход и однократность записи.
- [ ] Сверить отказ при недоказанном знаке источника XOR с отрицательной константой, выходе за предел цикла, подмене физической константы с изменением максимума и подмене входа. Проверить, что перегрузка оператора и эффектный операнд не сворачиваются в константу.

## C509 · FG-03 · C06 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C509. Состав и границы передачи описаны в [журнале Core](roadmap/RepairPlan/handoff-core-hb.md#c509--fg-03-c06--ramloopboundv2--proposed). BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` и `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q`. Итоговые сборки дали 0 ошибок, 1150 и 1048 предупреждений соответственно. Поведение и эквивалентность NotRun.

- [ ] Сверить в C#, BIR, снимке и HWIR цикл от нуля с шагом один до `(x & 7) + (y & 3)`. Ожидать 0, 7, 3 и 10 проходов для пар (0,0), (7,0), (0,3), (−1,−1). Перестановка операндов сохраняет порядок номеров по возрастанию. Проверить произведение, переменный сдвиг, повторное использование одного параметра и вложенные циклы.
- [ ] После старта изменить оба порта, ввести stalls и сверить удержание исходной пары, число записей и выходы при включённом и выключенном объединении заголовка с записью. Проверить reset. Для одиночного входа сравнить прежние байты JSON и поддержку узких типов.
- [ ] Ожидать отказ при третьем входе, несоответствии типов пары её описанию, переполнении промежуточного значения, дубликате или перестановке номеров в свидетельстве, пропавшем регистре и замене второго регистра первым при совпадающем максимуме.

## C510 · FG-03 · C06 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C510. [Состав и форма данных](roadmap/RepairPlan/handoff-core-hb.md#c510--fg-03-c06--ramloopboundv21--proposed). BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` и `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q`. Ошибок 0, предупреждений 1450 и 1048 соответственно. Поведение и совместимость байтов NotRun.

- [ ] Сверить Roslyn, BIR, снимок и HWIR для границы `(b & 7) + (s & 3)`, где b — byte, s — short. Максимум 10, при b = 255 и s = −1 ожидается 10 проходов от нуля с шагом один. Поменять порядок операндов и отдельно порядок параметров. Сопоставить тип каждого номера и регистр, проверить удержание при stalls, reset и однократность записей.
- [ ] Проверить `b + (x & 3)` для byte и Int32 с максимумом 258 в пределах бюджета фаз. Проверить `(b & 511) + (u & 512)` для byte и ushort с максимумом 767, исключить использование ширины первого входа для второго.
- [ ] Сверить старые байты при отсутствии InputPairTypes, чтение false для беззнакового входа и отказ при недостающем поле, лишней паре типов для двух Int32, ошибочной ширине, подмене sext/zext, Mixed, третьем номере и подмене регистра. Проверить сохранение отказа при недоказанной границе.

## C511 · FG-02/03/04/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C511. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight, BehavioralScalarExpressionLowerer, BoundedRoslynHardwareFrontend, TransactionFsmBir, RoslynMemoryAccessAnalysis и RoslynMemoryIndexDataflow. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Сверить C#, BIR и HWIR для `checked(a * b + 1)` с двумя short. Для −32768 и −32768 ожидать 1073741825. Проверить byte + byte, sbyte − ushort, константу слева и справа, порядок вычислений и расширения типов. Сравнить прямой путь и helper, чистый предикат, границу цикла и индекс RAM с отдельной проверкой размера банка.
- [ ] Ожидать отказ при произведении двух ushort, `checked((a + int.MaxValue) - int.MaxValue)` для byte a, перегрузке, lifted и неизвестном диапазоне. Проверить, что маска после возможного переполнения не снимает отказ, а unchecked сохраняет wrap.

## C512 · FG-02/03/04/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C512. Те же файлы, что в C511. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Сверить прямой HWIR и BIR Negate для `checked(-(a - b))` над byte. Ожидать −255 при (255,0), 255 при (0,255) и 0 при равенстве. Для `checked(-s)` над short ожидать 32768 при s = −32768. Проверить вложенность, порядок и однократное вычисление операнда, отрицание в сравнении, адресе RAM и границе цикла.
- [ ] Сохранить отказ для произвольного Int32, `checked(-(int.MinValue + b))` при byte b, перегрузки, lifted и превышения бюджета. Сверить, что допустимость отрицания не разрешает отрицательный индекс. Проверить прежнее поведение unchecked при Int32.MinValue.

## C513 · FG-02/10 · T02/T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C513. Изменён `RoslynScalarOperationFacts.TryPromotedRange`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Сверить через Extract прямой HWIR и BIR для `checked((long)x * y)` с двумя int.MinValue (результат 4611686018427387904) и `checked((ulong)u * v)` с двумя uint.MaxValue (18446744065119617025). Проверить знаковое и нулевое расширение, унарный минус, вложенные операции, маскирование пропускаемой ветви и сохранение единственного вычисления операндов.
- [ ] Для тех же uint проверить отказ при умножении с результатом long, а также для вычитания без доказанной нижней границы в ulong, знакового расширения в беззнаковый тип с возможной потерей значения и промежуточного переполнения перед вычитанием. Проверить пограничные глубины 8/9 и бюджет 128 операций.

## C514 · FG-02/04/10 · T12/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C514. Изменён `RoslynScalarOperationFacts.IsSafeCheckedNarrowUpdate`. Проверены вызовы в `SupportsNarrowCompoundAssignment`, `TransactionBoundaryProjector.BankUpdate` и `UpdateByte`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Сверить локальные переменные, поля поддержанного состояния и byte RAM для динамического `checked { b ^= flags; }` с byte b = 0xA5 и byte flags = 0x3C. Ожидать 0x99. Проверить OR и AND на границах signed/unsigned 8 и 16 бит, например short −32768 с byte 255 даёт −32513 при OR. Сверить расширение в Int32, вычисление, сужение, единственное чтение старого значения до правой части и отсутствие повторной записи при stalls.
- [ ] Проверить отказ при недоказанном диапазоне правой части, несовместимом знаке, перегрузке и lifted-операции. Различать ошибку связывания C# и отказ frontend. Для unsigned AND сохранить прежнее правило. Независимо подтвердить границы адресов и порядок доступа к памяти.

## C515 · FG-02/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C515. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight и RoslynBehavioralScalarControlFlowBuilder. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для byte a, b проверить `checked { int x = a; x += b; return x; }` на 0 и 255. Для вычитания ожидать диапазон −255…255, для умножения 0…65025. Повторить с отдельным присваиванием в том же блоке, для long с двумя int и ulong с двумя uint. Сверить символ переменной, предыдущее значение SSA, порядок и однократное вычисление правой части, диапазон и знак HWIR.
- [ ] Сохранить отказ при переходе через слияние, посторонней операции между определением и обновлением, ином символе, ref-алиасе, возможном переполнении или отрицательном результате uint. Проверить, что прежние безопасные тождественные обновления и unchecked сохраняют допуск.

## C516 · FG-02/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C516. Входы — путь C515 и BehavioralScalarExpressionLowerer. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Для byte a, b сверить `checked { short x = a; x += b; return x; }` с максимумом 510 и вычитание с минимумом −255. Для `ushort x = a; x *= b;` ожидать 65025 при a = b = 255. Для `byte x = 0; x += b;` ожидать b. Сопоставить тип прежнего значения, расширения, одну операцию Int32 и сужение в BIR и HWIR.
- [ ] Для тех же входов отклонить умножение с записью в short, отрицательную разность с записью в ushort и сумму с записью в byte при недоказанном диапазоне. Сверить отказ при переходе через phi и изменении символа. Подтвердить, что локальное доказательство не используется для поля или RAM и не меняет порядок чтения, вызовов и записи.

## C517 · FG-02/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `5aa3e43c9ba95a6ccef4981e03e76abbffbe3fe5` с локальным C517. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight, RoslynBehavioralScalarControlFlowBuilder и BehavioralScalarExpressionLowerer. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 3173 предупреждения). Поведение и эквивалентность NotRun.

- [ ] Через Extract сверить C#, BIR и HWIR для `checked { short x = a; x += b; x -= 1; return x; }` с byte a,b. Ожидать −1 и 509 для пар (0,0) и (255,255). Проверить аналогичные цепочки для int и long с умножением. У каждого узла должны быть прежнее SSA-значение, единственное вычисление правой части, точные расширение и сужение.
- [ ] Сверить допуск цепочки из 16 обновлений и отказ на 17-м. Проверить отказ при промежуточном переполнении до последующего уменьшения, при смене локального символа, между блоками CFG, при вставке сторонней операции, при ref-алиасе и при неизвестном диапазоне. Сверить прежний допуск одиночного обновления и прежнюю обработку полей и RAM.

## C518 · FG-02/03/10 · T10/C01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `5aa3e43c9ba95a6ccef4981e03e76abbffbe3fe5` с локальными C517–C518. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight, RoslynAdmission и RoslynBehavioralScalarControlFlowBuilder. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract сверить C#, BIR и HWIR для `checked { short x; if (flag) { x = a; } else { x = b; } x += 1; return x; }` с byte a,b. Проверить обе ветви с различными значениями, значения 0 и 255, границы 1…256, типы входов SSA, одну операцию после слияния и сужение до short. Повторить с прямым сравнением и обновлениями 32/64 бит.
- [ ] Дождаться отказа при переполнении хотя бы на одном входе, отсутствующей записи, присваивании другому символу, лишнем действии в ветви, вставке операции перед обновлением и недоказанном диапазоне правой части. Сверить прежние C515–C517 и запрет переноса этого доказательства на поля и RAM.

## C519 · FG-02/03/10 · T10/C01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `0468177012941ab5be4bf627d24da2d7b5fcdb87` с локальным C519. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight и RoslynBehavioralScalarControlFlowBuilder. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 3173 предупреждения). Поведение и эквивалентность NotRun.

- [ ] Через Extract сопоставить C#, BIR и HWIR для `checked { short x; if (flag) x = a; else x = b; x += 1; x *= 2; return x; }` с byte a,b. Для обеих ветвей сверить диапазон 2…512, порядок операций, один вход SSA с выбранного ребра и одно следующее значение на каждое обновление.
- [ ] Сверить цепочки из 1, 16 и 17 обновлений. Проверить отказ, когда только одна ветвь приводит к переполнению на втором шаге даже при допустимом конечном математическом результате, а также при записи другому символу, вставке операции между шагами или дополнительном предшественнике. Сверить совместимость одиночного обновления C518 и цепочки в одном блоке C517.

## C520 · FG-02/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `0468177012941ab5be4bf627d24da2d7b5fcdb87` с локальными C519–C520. Изменён анализ диапазонов в RoslynScalarOperationFacts. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract сопоставить C#, BIR и HWIR для `checked { short x = a; x *= x; return x; }` с sbyte a и для обновления после выбора a или b того же типа. При −128, 0 и 127 ожидать 16384, 0 и 16129. Сверить один и тот же SSA-вход, знаковое расширение до Int32, умножение и сужение.
- [ ] Для short x из sbyte проверить `x += x` (−256…254) и `x -= x` (точно 0). Для byte x = 200 перед `x += x` ожидать отказ. Для ushort x из byte проверить `x *= x` до 65025, для short с тем же входом сохранить отказ. Проверить чтение другого символа, произвольную правую часть, выход за лимит цепочки и неподдержанные типы.

## C521 · FG-02/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `af69a84c8af542d003c7b51a0813c03bef988246` с локальным C521. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight, RoslynBehavioralScalarControlFlowBuilder и BehavioralScalarExpressionLowerer. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений при повторной сборке). Поведение и эквивалентность NotRun.

- [ ] Через Extract для byte a сверить `checked { short x = a; x++; --x; return x; }` на 0 и 255. Проверить обе формы записи, каждое SSA-обновление и смешанную цепочку после двух присваиваний в if/else. Сверить операции BIR и разрядность HWIR.
- [ ] Ожидать отказ для `byte x = 255; x++;`, `uint x = 0; --x;` и для превышения предела на любом входе слияния, даже если результат далее вернулся бы в допустимые границы. Сверить отказ для значения `return x++;`, ref, поля, элемента массива и цепочки из 17 шагов. Сверить отсутствие регрессии отдельно для unchecked и профиля индукции for.

Core QA read-only recheck at HEAD af69a84c8af542d003c7b51a0813c03bef988246 confirmed that no C521 dispatcher switch or focused runner is present, and no complete expected BIR/refusal outcomes have been accepted. Exact existing command is unavailable. Production working-tree SHA-256 at this review:

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs A29EF2D451AD4B4BA790632DC95A27CF606D9975F9C67EA9DC67CB52259280C5
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 78BF0CF34DDA7BE0A5DE598385E417484F5D3FCD018CDFE8BCA6008A485B4DA5
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E6B129C10B73F1A7AB15F84BF8BBDB2E63BC04A55042A7301E7C6B18B3CC0229
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs BCA899BC7058AA4927F20B7BF863A5359E4D1FF1F2059C5A2B275D1E1A10B777
```

## C522 · FG-02/03/10 · T10/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `af69a84c8af542d003c7b51a0813c03bef988246` с локальными C521–C522. Входы — RoslynScalarOperationFacts, RoslynScalarEffectPreflight, RoslynBehavioralScalarControlFlowBuilder и BehavioralScalarExpressionLowerer. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для byte a и результата short сверить `checked { short x = a; return x++; }` и `checked { short x = a; return ++x; }`. Для a = 255 ожидать соответственно 255 и 256. Для `x--` и `--x` при a = 0 ожидать 0 и −1. Проверить одно обновление SSA в BIR и правильное значение выхода HWIR после упрощения графа.
- [ ] Повторить с допущенным if/else и обеими ветвями, со смежными обновлениями до return и с пределом 16 операций, включая возврат. Проверить отказ при переполнении даже для postfix, отсутствии доказанного определения, вложении в арифметику, неявном преобразовании результата, ref, поле или массиве. Прямой return локального обновления, ранее отказной вход C521, проверяется здесь по новому профилю.

Core QA read-only recheck at HEAD af69a84c8af542d003c7b51a0813c03bef988246 confirmed this pool is owned by Core QA. Existing C# expected return values are recorded above, but complete expected BIR/refusal outcomes are not. CWINT06 Program.cs has no C522 or direct-return local ++/-- switch. No exact test command is available. The Roslyn BuildConfirmed result is compilation evidence only. Behavior remains Synthetic/NotRun.

Current production working-tree SHA-256:

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs A29EF2D451AD4B4BA790632DC95A27CF606D9975F9C67EA9DC67CB52259280C5
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 78BF0CF34DDA7BE0A5DE598385E417484F5D3FCD018CDFE8BCA6008A485B4DA5
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs E6B129C10B73F1A7AB15F84BF8BBDB2E63BC04A55042A7301E7C6B18B3CC0229
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs BCA899BC7058AA4927F20B7BF863A5359E4D1FF1F2059C5A2B275D1E1A10B777
```

## C523 · FG-02/10 · T01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `af69a84c8af542d003c7b51a0813c03bef988246` с локальными C521–C523. Входы — RoslynScalarOperationFacts, BehavioralScalarOperationRules и RoslynScalarEffectPreflight. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Повторная сборка на HEAD 30c7e9d0fb54efd17fd2b18501e726dda0e04002 дала 0 ошибок и 3173 предупреждения. Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x сверить `checked((byte)((x & 31) + 1))` при x = 0, 31, −1 и Int32.MinValue. Ожидать 1, 32, 32 и 1. Повторить с константой слева от AND, с long и с изменением знаковости при той же ширине. Сверить точные Roslyn-типы, один вычисленный операнд, битовое преобразование BIR/HWIR. Для индекса RAM отдельно проверить размер банка и порядок доступа.
- [ ] Ожидать HWR0404 для `checked((byte)((x & 255) + 1))` и отрицательного возможного результата. Проверить отказ для перегрузки, lifted, неизвестного диапазона, переполнения до приведения и цепочки вложенных проверяемых приведений без доказательства. Сверить сохранение полного диапазона при старом безопасном расширении и прежнее сужение unchecked.

### Core QA owner follow-up · HEAD 73715063556625088ccc72b14353d7d6816ae343 · C522/C523 · NotRun

Core QA owner rechecked C522/C523 at HEAD 73715063556625088ccc72b14353d7d6816ae343. No focused runner or dispatcher appeared. C523 has numeric source expectations and HWR0404 refusal cases, but lacks complete typed BIR/HWIR and refusal outcomes. C522 also lacks complete expected outcomes. Existing build records apply only to compilation on their recorded revisions. Both remain Synthetic/NotRun.

Current production working-tree SHA-256 at HEAD 73715063556625088ccc72b14353d7d6816ae343:

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs BB2A6EBF25160B9AE9F7A32CE1F90DBF1D354CB595F1203ED53AB77C8DDEC425
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 6B99DA8E367663CE6A9753B4D9045908A6585B11FB6B305F32E04F035D6C0644
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 96502A10E6FF23D3975628D12D1AB4A1C2EE44418EE52672CAC235BEFD221327
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs EE09C021B2468F3E9424AF6BC8273AEACB8313267A8CC7428CD669F43AB111B9
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 8DCF4E25CBC8B688D41798600704713C754BA974A002CC47DD73B259261ACC6D
```

## C524 · FG-02/10 · T01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальным C524. Входы — RoslynScalarOperationFacts и BehavioralScalarOperationRules. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x сверить `checked((byte)((short)((x & 31) + 1) + 1))` при x = 0, 31, −1 и Int32.MinValue. Ожидать 2, 33, 33 и 2. Сверить граф типов Int32 → Int16 → Int32 → Byte и порядок вычисления. Проверить знаковые и беззнаковые 64-битные промежуточные типы и операнд со встроенным unchecked приведением, которое сохраняет значение в доказанном диапазоне.
- [ ] Сверить отказ HWR0404 для `checked((sbyte)(byte)(x & 255))` и для внешнего безопасного расширения с переполнением во внутреннем checked приведении. Проверить, что сужение unchecked с возможным переносом через границу не переносит исходный диапазон, а безопасное полнодоменное расширение сохраняет прежний допуск. Сверить лимиты глубины и числа узлов, пользовательские и lifted преобразования.

## C525 · FG-02/10 · T12/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C525. Входы — RoslynScalarOperationFacts и Behavioral/OwnedConstantLookup. Используется единый расчёт диапазона сдвига, до 256 остатков за доказательство. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x сверить `checked((byte)(x >>> 24))` при x = 0, Int32.MinValue и −1. Ожидать 0, 128 и 255. Повторить с −8 и 56 как эквивалентными счётчиками. Для ulong проверить `checked((byte)(x >> 56))`, для long — `checked((sbyte)(x >> 56))`. Сверить типы, маски счётчиков и арифметический или логический сдвиг в BIR и HWIR.
- [ ] Проверить `checked((byte)((x & 15) << (n & 3)))` с диапазоном 0…120 и `checked((byte)((0x40000000u + (uint)(x & 7)) << 2))` с диапазоном 0…28 после отсечения старших битов. Сверить отказ при `x >>> 32` с произвольным знаковым x и при возможном результате выше 255. Проверить границы бюджета и прежние результаты поиска таблиц.

## C526 · FG-02/10 · T11/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C526. Вход — RoslynScalarOperationFacts; допуск использует существующие признаки степени двойки. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x сравнить `checked((sbyte)(x % -128))` при x = −129, −128, −127, 0, 127, 128, Int32.MinValue. Ожидать −1, 0, −127, 0, 127, 0, 0. Повторить с делителем 128. Проверить `checked((sbyte)(x / (1 << 24)))`, включая края −128 и 127, и смену знака частного с отрицательным делителем. Сверить UInt64, отрицательный Long.MinValue как делитель и сохранение вычисления делимого.
- [ ] Сверить отказ для `checked((byte)(x % 128))` при произвольном int, для результата 128 после смены знака частного при сужении в sbyte, и для деления вне допуска. Повторить byte с беззнаковым либо доказанно неотрицательным делимым. Для остатка на модуль 8 проверить диапазоны 9…11, 7…9 и −11…−9. Ноль и пара MinValue/−1 требуют отдельной проверки существующих маршрутов, они вне C526.

### Core QA owner follow-up · HEAD 73715063556625088ccc72b14353d7d6816ae343 · C524–C526 · NotRun

Core QA rechecked C524, C525 and C526 at this HEAD. Existing numeric source expectations remain, but there is no complete typed BIR/HWIR or refusal outcome set and no focused dispatcher command. No C524/C525/C526 argument was present in `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Program.cs`. The exact recorded Core command is compile-only: `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q`; this is not semantic evidence. Owner input still required: complete typed expected outcomes and an accepted focused runner/fixture. All three remain Synthetic/NotRun; no runtime, equivalence or qualification claim.

Current production working-tree SHA-256 at HEAD 73715063556625088ccc72b14353d7d6816ae343:

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs BB2A6EBF25160B9AE9F7A32CE1F90DBF1D354CB595F1203ED53AB77C8DDEC425
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs ADAB957E82CECF86B7A98853FB76A69D73BFA85D20979F2164648BF9017E5056
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 96502A10E6FF23D3975628D12D1AB4A1C2EE44418EE52672CAC235BEFD221327
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 6B99DA8E367663CE6A9753B4D9045908A6585B11FB6B305F32E04F035D6C0644
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs EE09C021B2468F3E9424AF6BC8273AEACB8313267A8CC7428CD669F43AB111B9
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 8DCF4E25CBC8B688D41798600704713C754BA974A002CC47DD73B259261ACC6D
```

## C527 · FG-02/10 · T11/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C527. Вход — RoslynScalarOperationFacts; доказанное деление на −1 использует существующее знаковое lowering со степенью 0. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x сверить `checked((sbyte)((x & 127) / -1))` при 0, 127, −1 и Int32.MinValue. Ожидать 0, −127, −127 и 0. Проверить signed widening из short или int в long, отрицательное делимое и вложенное деление на −1. Сверить BIR и HWIR при нулевом эффективном сдвиге, единственное вычисление делимого и точный знак результата.
- [ ] Ожидать типизированный отказ для произвольных int/long и диапазона, включающего MinValue, в checked и unchecked. Проверить, что маска после возможного переполнения не разрешает деление, а диапазон, исключающий минимум на входе деления, разрешает. Сохранить отказ для нуля и отдельно сверить старый профиль остатка на −1 и его поведение для MinValue и операнда с эффектами (C526).

## C528 · FG-02/04/10 · T11/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C528. Входы — RoslynScalarOperationFacts, BehavioralScalarExpressionLowerer, BoundedRoslynHardwareFrontend, RoslynAdmission. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x проверить `checked((x & 127) % -1)`, `checked((byte)((short)x % 1))` с допустимым внутренним приведением и signed/unsigned `x / 1`, `x % 1` в обычном и checked контексте. Сверить путь BIR и прямой HWIR, включая SSA-зависимость от делимого при остатке на единицу, и один вызов допустимого helper. Проверить локальный `x %= 1`.
- [ ] Для произвольного знакового int/long и диапазона с возможным MinValue проверить отказ `% -1` и `%= -1` (включая unchecked). Проверить доказанный отрицательный диапазон, исключающий минимум. Сверить обновлённую границу прежних C52 и последующих проверок единичных делителей. Отдельно проверить маски адресов RAM и сохранение отказа при эффектном или недоказанном делимом.

## C529 · FG-02/10 · T11/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C529. Входы — RoslynScalarOperationFacts, BehavioralScalarExpressionLowerer, RoslynBehavioralScalarControlFlowBuilder. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для byte a сверить `checked { int x = a; x /= -1; return x; }` (−255…0) и `checked { int x = a; x /= -1; x %= -1; return x; }` (0). Повторить в unchecked, с long и знаковым узким источником, с допустимым слиянием двух записей и последующими checked обновлениями. Сверить точные конверсии, прежний SSA-вход, однократное обновление и нулевой показатель сдвига в BIR/HWIR.
- [ ] Сверить отказ для значения, которое может равняться MinValue, даже в unchecked, при третьем входящем ребре, разрыве цепочки, ref, поле, RAM, узком составном преобразовании и превышении лимита 16. Проверить, что прежний отказ на неизвестном текущем значении сохраняется, а допустимые единичные и степенные делители работают по прежним путям.

## C530 · FG-02/10 · T11/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C530. Вход — RoslynScalarOperationFacts; диапазон цепочки использует существующие признаки допуска составного деления и остатка. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для byte a сверить `checked { int x = a; x %= 16; x *= 2; return x; }` (0…30), signed отрицательный диапазон и отрицательный степенной делитель. Проверить `/= 1` и `%= 1` перед последующим checked обновлением, UInt32/64, повторное деление на −1 и смешанную checked/unchecked последовательность делителей. Сверить SSA и HWIR без изменения прежнего порядка.
- [ ] Сверить диапазон на обоих входах поддержанного if/else, отказ при недопустимом делителе, MinValue/−1, изменении символа, разрыве цепочки, переполнении последующего шага и превышении предела 16. Проверить старый автономный путь деления с неизвестным начальным диапазоном, когда делитель сам по себе безопасен.

## C531 · FG-02/10 · T12/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C531. Входы — RoslynScalarOperationFacts, BehavioralScalarExpressionLowerer, RoslynBehavioralScalarControlFlowBuilder. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int a сверить `checked { byte x = (byte)(a & 15); x <<= 2; x += 1; return x; }` (1…61). Проверить динамический счётчик `n & 3`, знаковый и логический сдвиг вправо, отрицательный счётчик и ширины 16/32/64. Сверить значения SSA до и после сужения, точное расширение и маски счётчиков в HWIR.
- [ ] Проверить unchecked сужение после сдвига, включая пересечение границы модуля и переход к полному диапазону хранилища. Сверить отказ checked narrow при возможном результате выше границы хранилища, даже если ниже есть дальнейший сдвиг. Проверить оба входа слияния, недопустимые конверсии, эффектную правую часть, третий вход, предел 16 обновлений и бюджет 256 остатков за доказательство. Проверить прежние автономные сдвиги в CFG, packed-state и RAM-профилях.

## C532 · FG-02/10 · T12/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C532. Входы — RoslynScalarOperationFacts, Behavioral/OwnedConstantLookup и RoslynBehavioralScalarControlFlowBuilder. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int a сверить `checked { int x = a; x &= 15; x += 1; return x; }` (1…16) и `checked { byte x = 0; x |= a & 15; x ^= 3; x += 1; return x; }` (1…16). Проверить знаковые отрицательные OR/XOR, переход диапазона через ноль, 64-битные верхние границы, `x ^= x`, слияние ветвей и unsigned. Сверить расширение, один SSA-шаг на операцию и checked сужение.
- [ ] Проверить отказ checked narrow при ненулевых старших битах, не входящих в тип, даже если последующий AND их убирает. Сверить unchecked-сужение, полный начальный диапазон by-value local/parameter, отказ при изменении символа и исчерпании бюджета 65536 состояний битового анализа. Сравнить прежние таблицы с использованием исходного unsigned DP и исключить перенос разрешения эффекта или неизвестной адресации RAM.

## C533 · FG-02/10 · T12/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C533. Вход — RoslynScalarOperationFacts; диапазон бинарных побитовых выражений использует общий TryTypedBitwiseRange из OwnedConstantLookup. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x сравнить `checked((sbyte)~((x & 63) | 64))` при x = 0, 63, −1 и Int32.MinValue. Ожидать −65, −128, −128 и −65. Проверить XOR с отрицательной константой, беззнаковое ulong побитовое отрицание, унарный плюс, динамические маски, вложенные приведения и последующие checked обновления. Сверить точные типы и ширину BIR/HWIR.
- [ ] Проверить отказ при недоказанном диапазоне сужения, недопустимом типе/перегрузке и переполнении вложенной checked-арифметики, в том числе перед AND. Сверить поведение при исчерпании бюджета 65536 битовых состояний и лимита глубины. Проверить старый профиль масок, независимость доказательства адреса RAM и однократное вычисление операндов.

## C534 · FG-02/03/10 · C01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C534. Входы — RoslynScalarOperationFacts и RoslynAdmission; для чистого выражения возврата с вложенным условным оператором используется штатная проекция исходного дерева в BIR. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для bool flag, int a,b сравнить `checked((byte)(flag ? (a & 15) : (b & 31)))` с диапазоном 0…31; проверить обе ветви, граничные значения и вложенные условные операторы. Сверить Select, типы BIR, ширину HWIR и выбранный результат. Повторить с последующей арифметикой checked и сужением, при котором каждая ветвь помещается в тип назначения.
- [ ] Сверить отказ при недоказанном диапазоне одной ветви, несовпадении типов, ref-условном операторе, вызове или эффекте за пределами исходной проекции, а также возможном checked переполнении в любой ветви. Проверить, что простой условный return сохраняет прежний CFG, а проекция исходного выражения не использует диапазон для пропуска проверки эффекта или адреса RAM.

## C535 · FG-02/03/10 · C01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `30c7e9d0fb54efd17fd2b18501e726dda0e04002` с локальными C524–C535. Вход — RoslynScalarOperationFacts; используется существующая проекция вложенного switch в BIR. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для int x проверить `checked((byte)(x switch { 0 => 3, 1 => 17, _ => x & 31 }))` с диапазоном 0…31. Ожидать 3, 17, 2 и 31 для x = 0, 1, 2 и −1. Сверить выбор по порядку, точные типы, Select в BIR/HWIR и вложенное checked-приведение. Проверить поддержанную охрану шаблона, отрицательные диапазоны и последующую арифметику.
- [ ] Сверить отказ при недоказанном диапазоне одной ветви, неохваченном результате без допустимого discard, лишних ветвях, локальных переменных шаблона или эффектной охране, а также возможном checked переполнении в ветви. Проверить вложенный switch и простой прежний switch, где диапазон охватывает все допустимые ветви без их исключения.

## C536 · FG-02/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальным C536. Входы — RoslynScalarOperationFacts, BehavioralScalarOperationRules и BehavioralScalarExpressionLowerer. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 3173 предупреждения). Поведение и эквивалентность NotRun.

- [ ] Через Extract для статического помощника `Mask(int x) => x & 31` в той же Compilation сверить `checked((byte)Mask(x))` при 0, 31, −1 и Int32.MinValue. Проверить помощник `Add(int x, int y) => x + y` с масками на аргументах, именованными аргументами в обратном порядке и точным связыванием параметров. Сверить однократное вычисление аргументов и сохранение SSA.
- [ ] Проверить отказ при недоказанном диапазоне, ссылочном или пропущенном аргументе, виртуальном, экземплярном или обобщённом методе, несовпадении символа, эффектном помощнике, неподдержанной цепочке внутри тела и внешней Compilation. Повторить с вызовом из ветви CFG и проверкой, что отсутствие точного тела в таблице lowerer сохраняет отказ. Проверить независимость допуска операций внутри тела от доказательства внешнего приведения.

## C537 · FG-02/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C537. Входы — RoslynScalarOperationFacts и OwnedScalarExpressions. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract для `Mask(int v) => v & 31` и `Shifted(int v) => Mask(v) + 1` сверить `checked((byte)Shifted(x))` при 0, 31, −1 и Int32.MinValue. Ожидать 1, 32, 32 и 1. Проверить возврат к параметрам вызывающего метода после вложенного вызова, несколько вызовов одного помощника и вычисление каждого аргумента в исходном порядке.
- [ ] Сверить проверку точного символа и отказ при рекурсии, отсутствии закреплённого тела, эффекте или недоказанном checked-приведении внутри вложенного помощника. Проверить границы глубины и бюджета, а также сохранение прежнего допуска C536.

## C538 · FG-02/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C538. Вход — RoslynScalarOperationFacts и закреплённое тело помощника из той же Compilation. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить `checked((byte)Shifted(x))` с телом `int a = x & 31; a = a + 1; return a;` для 0, 31, −1 и Int32.MinValue. Сверить точные типы, диапазон 1…32, порядок SSA и результат HWIR. Повторить с несколькими деклараторами и вложенным помощником в правой части, сохранив значение локальной переменной вызывающего метода.
- [ ] Сверить типизированный отказ для недостаточного диапазона, неполного тела, присваивания через alias, compound update либо эффекта в неиспользуемом инициализаторе. Проверить границы 16 локальных шагов и общего бюджета, а также повторные вызовы с разными значениями.

## C539 · FG-02/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C539. Вход — RoslynScalarOperationFacts и штатный BIR lowering локалов. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить `checked((byte)Shifted(x))` с телом `int a, b = x & 31; a = b + 1; return a;` для 0, 31, −1 и Int32.MinValue. Сверить первое определение SSA только в присваивании и результат HWIR. Повторить с вложенным вызовом в правой части, неиспользованным объявлением без инициализатора и последующим присваиванием с чтением прежнего значения.
- [ ] Сверить диагностический отказ для чтения до первого присваивания в инициализаторе, RHS собственной записи, условии `?:`, аргументе вложенного вызова и return. Отдельно проверить отказ при чтении после записи только в одной ветви без начального значения, alias, compound update или недоказанном диапазоне. Сверить обработку ошибок Roslyn до BIR и отказ на точно связанном IOperation при отсутствии значения в кадре.

## C540 · FG-02/03/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C540. Входы — RoslynScalarOperationFacts, существующие `PlanChoice` и `PlanLocalScope`, штатный BIR `Select`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить `checked((byte)Choose(flag, x))` с телом `int a; if (flag) a = x & 31; else a = x & 63; return a;`. Для ревизии C540 взять целочисленный флаг и условие `flag != 0`; точное связывание прямого `bool`-аргумента добавлено в C541. Сверить общий диапазон 0…63, BIR Select и HWIR, включая результат 31 или 63 для x = −1 и свой флаг каждой ветви. Проверить порядок обновлений во вложенном if, локал внутри отдельного блока, перенос изменения внешнего локала и сохранение входного значения для ветви без записи.
- [ ] Сверить отказ при недоказанном диапазоне одной ветви, чтении локала, присвоенного лишь на одном пути, чтении символа за пределами блока, скрытом эффекте условия, ранних return, switch, compound update и превышении лимитов. Проверить, что после неполного слияния последующая безусловная запись снова даёт доступное значение и что анализ не исключает ветвь из диапазона по значению условия.

## C541 · FG-02/03/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C541. Входы — RoslynScalarOperationFacts, штатные `PlanGuardSequence`, `LowerReturnChoice` и BIR `Select`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить `checked((byte)Choose(flag, x))` с точными by-value аргументами `bool flag, int x` и телом `if (flag) { int a = x & 31; return a; } return x & 63;`. Для x = −1 ожидаются 31 и 63. Сверить все возвращаемые диапазоны, BIR Select и HWIR. Повторить с терминальным if/else и именованными аргументами в обратном порядке.
- [ ] Сверить ранний возврат из вложенной области и частичный выход из каждой ветви до общего хвоста. Проверить, что записи возвратного пути не видны в продолжении, а в общий хвост попадают только внешние значения, определённые на обоих продолжающихся путях. Сверить вложенные ветви, последовательность присваиваний перед общим return, изоляцию локальных имён и однократное вычисление условия. В варианте с общим хвостом `int a = x & 15; { int b = a + 1; return b; }` проверить, что запись внешнего `a` предшествует инициализатору `b` во вложенной области. Для `int a = 1; if (g) { a = 2; if (h) return a; a = 3; return a; } return a;` сверить результаты 1, 2 и 3 на соответствующих путях.
- [ ] Сверить отказ при широком диапазоне любого возвращаемого пути, в том числе при постоянном условии, эффектном условии, чтении локала без значения, неподдержанном составном присваивании и превышении лимитов. Проверить повторное использование результата C540 с bool-флагом на ревизии C541.

## C542 · FG-02/03/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C542. Входы — RoslynScalarOperationFacts, штатный план `LocalSwitch`, `LowerLocalSwitch` и BIR `Select`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить checked-сужение результата помощника с телом `switch (x) { case 0: return 3; default: return x & 63; }`. Сверить общий диапазон 0…63, результаты 3, 1 и 63 для x = 0, 1 и −1, порядок проверки меток, BIR Select и HWIR.
- [ ] Проверить смешанный вариант `int a; switch (x) { case 0: return 3; case 1: a = 17; break; default: a = x & 63; break; } return a;`. Сверить 3, 17 и 63 при тех же входах, отсутствие возвратной секции в кадре продолжения, инициализацию `a` на каждом пути с `break` и изоляцию локальных переменных секций. Повторить без `default` с входным `a = 9` и проверить неизменённое значение на несовпавшем входе. Отдельно проверить обычный switch только с `break`, несколько меток секции и проверяемую охрану метки.
- [ ] Сверить типизированный отказ для слишком широкого диапазона прямого возврата либо общего хвоста, широкого входного значения без `default`, чтения неинициализированного локала, эффекта селектора или охраны метки, неподдержанного составного присваивания либо превышения лимитов. Проверить, что постоянный селектор сам по себе не исключает секцию из доказательства.

## C543 · FG-02/03/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C543. Входы — RoslynScalarOperationFacts, штатный план `SectionBody`, `LowerLocalSwitch` и BIR `Select`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить checked-сужение результата помощника с телом `int a = 5; switch (x) { case 0: if (flag) { a = 11; break; } return 3; default: return 7; } return a;`. Ожидать 11 и 3 при x = 0 для двух значений flag и 7 при x ≠ 0. Сверить общий диапазон 3…11 и что поздний return не использует запись из ветви break. Повторить с отрицательной полярностью условия выхода.
- [ ] Проверить обе выходящие ветви: `int a = 7; switch (x) { case 0: if (flag) { a = 11; break; } else { a = 19; break; } default: break; } return a;`. Ожидать 11, 19 и 7, диапазон 7…19, BIR Select и HWIR. Повторить с вложенной областью, где есть локальная переменная секции, и сверить перенос только внешних символов. Проверить две продолжающиеся ветви и случай, где продолжает только одна ветвь.
- [ ] Проверить `int a = 5; switch (x) { case 0: switch (y) { case 1: return 3; default: a = 17; break; } a = a + 1; break; default: return 7; } return a;`. Ожидать 3, 18 или 7. Сверить, что внутренний break доходит до `a = a + 1`, а внутренний return закрывает весь путь. Проверить отказ, когда только состояние на раннем break выходит за диапазон byte, а также при эффектном условии, чтении локала без значения, неподдержанном составном присваивании и превышении лимитов.

## C544 · FG-02/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C544. Входы — RoslynScalarOperationFacts, штатные `UpdateTarget`, `LowerLocalUpdate` и существующие проверки форм. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через Extract проверить checked-сужение результата помощника с `int a = x & 31; a += a; a ^= 1; return a;`. Сверить диапазон 0…63, чтение прежнего значения обеими частями первого обновления, единственную запись на оператор и результат BIR/HWIR. Повторить внутри ветви `if` и секции switch с условным `break`, с вложенным вызовом в правой части вне спекулятивной ветви, для signed/unsigned 32/64 бит и поддержанных checked-побитовых форм.
- [ ] Проверить `uint a = uint.MaxValue; unchecked { a += 5u; } return a;` (4) и `byte a = 250; unchecked { a += 9; } return (int)a;` (3). Сверить по BIR/HWIR знаковое и нулевое расширение перед сдвигом или арифметикой, усечение при записи, `>>=`, `>>>=`, маскирование сдвига, поддержанное деление/остаток на константы и округление signed деления к нулю. Проверить границы Int32.MinValue, Int64.MinValue, UInt64.MaxValue.
- [ ] Сверить типизированный отказ для диапазона, который пересекает границу модульного перехода и после расширения до полного домена не помещается в тип назначения. Проверить отказ для checked-переполнения, узкой checked-записи за пределом типа, делителя 0 или недопущенного отрицательного единичного делителя, чтения локала до первой записи, ссылочного хранилища и перегруженного оператора. Сверить, что доказательство внешнего checked-приведения не расширяет ранее допущенный профиль внутренних checked-обновлений.

## C545 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C545. Входы — RoslynMemoryAccessAnalysis, штатный сбор `OwnedScalarExpressions.Collect` и анализ индексов `LocalIndexMasks` в RoslynMemoryIndexDataflow. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через публичный `AnalyzeMemorySsa` на закреплённом методе `static byte Read(byte[] memory, int a) => memory[Mask(a)];` и помощнике того же типа `static int Mask(int n) => n & 63;` передать ordinal буфера и представление всего региона [0,64). Ожидать принятый SSA-отчёт с точной привязкой символа корня и формального параметра памяти, одним чтением [0,64), без записи и с неизменённой версией памяти. Повторить с помощником в отдельно закреплённом файле partial-типа, вложенным вызовом и именованными точными аргументами.
- [ ] Проверить ветвление с записью в `memory[Mask(a)]` и последующим чтением. Сверить порядок доступов, входные версии, версию записи и память после слияния в SSA. Повторить с тем же точным индексом без вызова и с уже допускаемым `Array.Copy`, чтобы сверить совместимость прежних входов.
- [ ] Сверить отказ `HWMEM0002` для региона короче верхней границы, неподтверждённого диапазона, отсутствующего или устаревшего закрепления тела, другого типа или Compilation, рекурсии, глубины более 8, несовпадения фактического и формального символа/типа, опущенного или ссылочного аргумента, эффекта или потенциально ошибочной операции внутри помощника. Проверить эффект в однострочном теле, в том числе когда вызов расположен вне индекса, и сохранение прежних результатов физического RAM пути для его закреплённых входов.

## C546 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `bfd596441022748712b0bc0411913266e58a5a40` с локальными C536–C546. Входы — RoslynBoundedRamMaterializer, RoslynMemoryAccessAnalysis и прежний профиль `BoundedRam1R1W`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через `ExtractBoundedRam` передать закреплённый метод `static byte Ram(byte[] m, int r, int w, bool re, bool we, byte data, byte hold) { if (we) m[Mask(w)] = data; return re ? m[Mask(r)] : hold; }`, помощник `static int Mask(int n) => n & 63;` в том же исходном файле, профиль BoundedRam1R1W и независимый 64-байтовый образ. Сверить Memory SSA, точные BIR AND и формалы, HWIR RAM 1R/1W, порты, read enable, hold и NewData при коллизии с прямым вариантом `r & 63` / `w & 63`. Повторить с чтением перед записью для OldData, смешанным прямым и вычисляемым адресами, композицией масок и разреженной маской с 32-битным портом.
- [ ] Через штатные ExtractMemoryBir / MaterializeMemoryBir при привязке снимка входов сверить повторное построение канонического BIR и совпадение контракта HWIR. Повторить после изменения литерала маски при сохранённом исходном pin и ожидать отказ. Сверить тот же маршрут для исходного прямого адреса.
- [ ] Сверить типизированный отказ для `static int Mask(int n) => (n & 31) + 32;`, хотя диапазон входит в банк, для маски за пределом глубины, другого исходного файла с помощником или константой маски, двух формальных параметров, ссылочного аргумента, эффекта и рекурсии. Подтвердить самостоятельный source Memory SSA C545 для помощника в другом закреплённом файле и отделить его от аппаратного допуска C546.

## C547 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с локальным C547. Входы — RoslynBoundedRamMaterializer, MemoryBirPersistence, закреплённый набор входов Roslyn и существующий снимок v2. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 3173 предупреждения при компиляции; повторная инкрементальная сборка на указанном HEAD — 0 ошибок, 0 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Повторить нециклический пример C546 через `ExtractMemoryBir` и `MaterializeMemoryBir` с `RequireFrontendInputPin`, точным `SemanticSnapshotSha256` и закреплённым методом-помощником `Mask` в отдельном файле того же partial-типа. Сверить канонический BIR при повторной проекции, порты, точные маски и коллизии RAM с однофайловым вариантом. Повторить с вызовом второго закреплённого помощника и со смешанными прямыми адресами и вызовами.
- [ ] Оставить корневой файл и его pin прежними, изменить только байты файла помощника, включая изменение комментария без влияния на маску, и проверить отказ при повторном открытии исходного снимка v2 по digest входов. Проверить отказ со старым pin, отсутствующим помощником, неоднозначным путём и подменённым BIR при корректных полях снимка.
- [ ] Проверить отказ при передаче полного снимка v2 с отключённым `RequireFrontendInputPin`, а также отказ для того же раздельного исходника на прямом `ExtractBoundedRam` и через снимок v1. Сверить прежний однофайловый C546 и отказ для помощника другого типа либо функции без доказанного побитового равенства маске.

## C548 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с локальными C547–C548. Входы — RoslynBoundedRamMaterializer, RoslynMemoryAccessAnalysis и прежний профиль `BoundedRam1R1W`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Повторить C546 через `ExtractBoundedRam` с помощником `static int Mask(int n) { int mask = 127; int a = n & mask; a = a & 63; return a; }` и 64-байтовым образом. Сверить диапазон SSA [0,64), канонический BIR AND, адресные порты HWIR/RTL и результаты чтения, записи и коллизий с прямой маской. Повторить с разреженной маской, вложенным вызовом с локальным аргументом и переиспользованием локала после присваивания.
- [ ] Повторить через `ExtractMemoryBir` и `MaterializeMemoryBir` для того же файла и раздельных закреплённых файлов из C547. Сверить воспроизводимость BIR и совпадение результата с прямым аппаратным маршрутом при одном файле.
- [ ] Сверить отказ для двух независимых формальных адресов, чтения до инициализации, составной записи, перехода управления, литеральной маски за глубиной, внешнего `const` и `(n + 1) & 63` на срезе C548. Последняя форма в C548 требует согласованного расширения Core HWIR и CIRCT, у которых штатный потребитель сейчас допускает прямой порт или один AND с константой.

## C549 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C549. Входы — HWIR `BoundedRam1R1W`, валидатор и штатный SystemVerilog-генератор CIRCT. BuildConfirmed для `dotnet build src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj -c Release --no-restore -v:q` (0 ошибок, 643 предупреждения). Передача [CW-C549-RAM-ADDR](roadmap/RepairPlan/handoff-core-hb.md#cw-c549-ram-addr--fg-04--proposed).

- [ ] Через `FailClosedHardwareIrValidator.Validate` и штатный CIRCT-генератор проверить HWIR с одним или двумя адресами вида `(port + offset) & mask`, signed Int32, Wrap, без ошибок. Входы для 64-байтового банка: offset 1 и −1, маска 63 и разреженная 60, адреса 0, 63, −1 и Int32.MaxValue. Сверить младшие 32 бита результата до применения маски, адреса чтения и записи, NewData, OldData и NoChange при совпадении вычисленных адресов. Повторить со смешанным прямым и вычисляемым адресами, а также с существующей одиночной AND-маской на знаковом порту.
- [ ] Сверить отказ при другой ширине или знаковости, немодульном сложении, другой операции, неверной длине литерала, маске ≥ depth, отсутствующей маске, втором ADD, цикле, постороннем узле, множественных входах вместо одного порта и нарушении ограничений RAM. Сверить прежние канонические результаты для прямого адреса и одиночного AND.
- [ ] После подключения производителя отдельно проверить `ExtractBoundedRam`, `ExtractMemoryBir` и `MaterializeMemoryBir` с повторной проекцией снимка v2, включая точные BIR, HWIR и RTL для помощника из отдельного закреплённого файла. До подключения входы C# с арифметикой адреса продолжают выдавать диагностический отказ.

## C550 · FG-04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C550. Входы — RoslynBoundedRamMaterializer, PersistentStraightRamMaterializer, потребители HWIR/CIRCT C549. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). [Передача CW-C549-RAM-ADDR](roadmap/RepairPlan/handoff-core-hb.md#cw-c549-ram-addr--fg-04--proposed).

- [ ] Через `ExtractBoundedRam` на закреплённом методе с двумя раздельными формальными адресами и 64-байтовым образом проверить `m[(r + 1) & 63]` и `m[(w + -1) & 60]`. Сверить точные BIR Add → BitwiseAnd, размер адресного диапазона SSA, signed 32-битные входы, граф HWIR и RTL. Для 0, 63, −1 и Int32.MaxValue сверить модульный результат и работу NewData/OldData при коллизии. Повторить с одним прежним прямым или только маскированным адресом.
- [ ] Повторить через `ExtractMemoryBir` / `MaterializeMemoryBir` со снимком v2. Проверить помощник `static int Offset(int n) { int x = n + 1; return x & 63; }` сначала в основном файле, затем в отдельно закреплённом файле того же типа. Сверить повторную проекцию, совпадение HWIR и RTL между прямым и сохранённым однофайловыми путями, а также отказ после изменения только исходника помощника.
- [ ] Проверить диагностический отказ для `checked(n + 1) & 63` и `(n & 31) + 1`, двух разных формальных адресов в одном выражении, маски вне глубины, другого типа помощника и неподтверждённого файла. Для сохранённого BIR сверить отказ при другой ширине или знаковости Add, неверном порядке операндов, смещении вне 32-битного слова и отсутствии завершающего AND.

## C551 · FG-02/10 · T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C551. Входы — OwnedScalarExpressions, BehavioralScalarExpressionLowerer, RoslynScalarOperationFacts и существующее доказательство `IsSafeCheckedLocalArithmetic`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений). Поведение и эквивалентность NotRun.

- [ ] Через `Extract` проверить `checked((byte)Shifted(x))` с помощником `static int Shifted(int x) { checked { int a = x & 31; a += 1; ++a; return a; } }`. Сверить общий диапазон 2…33, результаты на 0, 31 и −1, точный символ локала, вычисление правой части до записи, два отдельных определения SSA и соответствующий HWIR. Повторить с `-=`, `*=`, `--` и внутренними цепочками разных точных типов хранения, включая разрешённое продвижение узкого целого.
- [ ] Сверить типизированный отказ для возможного переполнения, выхода узкой записи за диапазон, пропущенного определения, неподтверждённой записи из соседнего лексического блока, другого целевого символа, перегруженного оператора и превышения 16 шагов. Для помощника, где безопасность можно вывести только из диапазона фактического аргумента, проверить, что вызывающий checked cast не предоставляет права пропустить предварительное доказательство операции в теле.
- [ ] Проверить прежние формы C544 и CFG-путь главного метода, существующее доказательство на слиянии ветвей, чистоту ветвевых операций и диагностику чтения до записи. Сверить, что вызов из ветви и вложенное лексическое тело используют только доказательство исходного оператора и свой кадр.

## C552 · FG-05/06 · A06 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C552. Входы — ConditionalUnitAllocation, HardwareScheduleComposition, явные строки FU и мультиплексора. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений). Расписание, сертификат и RTL поведенчески NotRun.

- [ ] Через обычный scheduling route взять допущенный pure BIR для `flag ? a + common : common + b`, с одним ресурсом ADD и одним ресурсом Select. Указать явные latency, delay, occupancy, II и capacity, затем проверить один общий ADD, один входной мультиплексор с маршрутами `a` / `b`, прямое подключение `common` и новую пару зависимостей guard/data. Сверить расписание, привязанный к физическому графу сертификат и обе ветви RTL обычного `FixedPipeline`. Повторить для общего операнда в другой позиции, и для уже разрешённых mul/and/or/xor с тем же точным типом.
- [ ] Проверить, что `flag ? a - common : common - b` не проходит перестановку. Проверить другой тип, второй потребитель ветви, неподдержанный opcode, два разных операнда без запаса Select и отсутствие подтверждённых целевых строк. Сверить штатный отказ планировщика при невозможном расписании и корректность прежнего выделения ресурсов, когда хватает отдельных FU.
- [ ] Сверить сохранение источников true/false в `ConditionalUnitBinding` и повторное открытие checkpoint с новым графом. Старый сертификат параллельного графа должен дать отказ, а повторная проекция того же закреплённого входа должна дать те же назначения и маршруты.

## C553 · FG-05/06 · A06 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C553. Входы — ConditionalUnitAllocation, FixedPipeline и явные параметры цели. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений). Расписание, checkpoint и RTL поведенчески NotRun. [Передача CW-C553-FU-ROUTE](roadmap/RepairPlan/handoff-core-hb.md#cw-c553-fu-route--fg-0506--proposed).

- [ ] Через штатное планирование для допущенного BIR с `flag ? a + b : b + a` и одним экземпляром ADD сверить один физический ADD без входных мультиплексоров, исходный идентификатор результата Select, соответствие обеих исходных операций и прежнюю привязку исходного условия в отчёте. Сверить пустой список физических маршрутов, отсутствие резервации удалённого Select и результаты при обеих ветвях и модульном переполнении.
- [ ] Повторить для совпадающих операндов по позиции, отдельного давления на ресурс мультиплексора и случая, когда Select имеет явный профиль без ресурса. Проверить суммарное освобождение двух размещений, когда ADD и Select используют один пул, и сохранение прежнего размещения без дефицита. Сверить отсутствие свёртки для `a - b` против `b - a`, неодинаковых типов, повторного использования плеча и неподдержанного эффекта. Отдельно повторить одномультиплексорный C552.
- [ ] Проверить повторное открытие закреплённого checkpoint с пустым массивом маршрутов, привязку нового сертификата к обновлённому графу, отказ для прежних или изменённых pins и физические привязки исходных операций при штатной публикации Core. Потребители HB/Studio в этом этапе не проверены.

## C554 · FG-05/06 · A07 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C554. Входы — StepStaScheduleContract, общий проверяющий сертификаты и штатный PinnedStepSchedule. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1633 предупреждения; финальная инкрементальная сборка — 0 ошибок, 483 предупреждения). Поведение и эквивалентность NotRun. [Передача CW-C554-STA-LANES](roadmap/RepairPlan/handoff-core-hb.md#cw-c554-sta-lanes--fg-0506--proposed).

- [ ] Через `StepStaScheduleV1.CreateSerial` и `CheckMemoryCalendar` при явном профиле памяти 1R/1W, задержке чтения 0, немедленной записи, нулевом ожидании, II памяти 2 и общем FU с latency 1, occupancy 5, II 6 проверить старты чтений 0, 2, 4, сборку адреса на 5 и запись на 6. При capacity 2 ожидаются PC на 7 в экземпляре 1 и retirement на 8. При capacity 1 ожидаются PC на 11 в экземпляре 0 и retirement на 12. Сверить календарь и физический номер ресурса, отсутствие новых операций памяти и один retirement. Повторить отдельно с ограничением только occupancy и только II, с освобождением экземпляра 0 ровно к запуску и раздельными ресурсами.
- [ ] Перепроверить прежний детерминированный сертификат при capacity 2 с PC на 11 в экземпляре 0. Проверить отказ при произвольной задержке, неверном номере экземпляра, смене назначения без обновления календаря, несовпадении профиля цели и подмене BIR intent. Сверить, что отсутствие явной целевой строки, нулевой capacity, отсутствующий список портов и выход за ограничения памяти сохраняют отказ.
- [ ] После появления подтверждённого профиля цели провести тот же случай через штатный `CreateScheduledStep` с точными BIR, образом, попыткой и независимыми ожиданиями SEM1/SEM2. Сверить, что аппаратный счётчик завершения меняется только по заданному ресурсу, а ISA-эффекты и 13 T-состояний инструкции сохранены.

## C555 · FG-02/04 · M01 · Synthetic/NotRun

Редактор Codex Core. C555–C558 · SourceReviewed на Core `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с локальными C547–C558. [Передача CW-C555-FG](roadmap/RepairPlan/handoff-core-hb.md#cw-c555-fg). SHA-256 файлов данного пакета указаны по байтам рабочего дерева. Сборки BuildConfirmed на SDK 11.0.101. Все команды выполнялись из корня Core.

- `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` — после подключения C558 и обновлений C555 0 ошибок, 1150 предупреждений.
- `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` — C557 и проверяющий C558, 0 ошибок, 1531 предупреждение.
- `dotnet build src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj -c Release --no-restore -v:q` — 0 ошибок. Итоговый инкрементальный проход CIRCT, Orchestration и Roslyn по этим командам — по 0 ошибок и предупреждений. Это проверка сборки. Исполнение, сравнение RTL, интеграция и квалификация NotRun.

Вход RoslynBoundedRamMaterializer.cs `FEB64B74BFD52988762ABA91E85D560E9EC5934BB6B962576C3CC6DCC7D0B18A`.

- [ ] Core Roslyn/HWIR. На форме C550 с глубиной 64 сравнить `static int Index(int n, int k, int mask) { int x = n; x -= k; x &= mask; return x; }` при `Index(mask: 63, n: r, k: 1)` и `Index(w, -1, 60)` с прямыми `(r - 1) & 63` и `(w + 1) & 60`. Проверить Int32.MinValue, 0, 63, Int32.MaxValue, смещение −2147483648, вложенный вызов и взаимное сокращение смещений. Ожидать один ADD до AND для ненулевого смещения, прежний путь без ADD при сокращении. Проверить локальный `+=`, сохранение копии до изменения и независимость кадров.
- [ ] Через `ExtractBoundedRam` и `ExtractMemoryBir → MaterializeMemoryBir` сравнить SSA, BIR, HWIR и CIRCT RTL, включая чтение до записи, после записи, отключённую ветвь и коллизию. Например, r=1 и w=−1 дают адрес 0 на обоих портах. Повторить с отдельным файлом помощника при закреплении v2. Отклонить устаревшие pins, неявный или ref-аргумент, два переменных входа вызова, четвёртый аргумент, `k - n`, непроверенный checked, ненулевое смещение после маски и выход за глубину.

## C556 · FG-02/03/10 · C01/T11 · Synthetic/NotRun

Core Roslyn. SourceReviewed и BuildConfirmed по C555. RoslynScalarOperationFacts.cs `BB2A6EBF25160B9AE9F7A32CE1F90DBF1D354CB595F1203ED53AB77C8DDEC425`.

- [ ] На scalar frontend и behavioral BIR проверить `enabled && checked(x / 1) < 0` и `skip || (x % 1) == 0` для обоих значений guard, signed/unsigned 32/64 с типизированными литералами и крайними делимыми. Сопоставить C#, Select, HWIR и RTL. Делимое вычисляется один раз при lowering, результат деления тождественен входу, остаток равен нулю.
- [ ] Сохранить отказы pure-профиля при эффекте в делимом, возможном переполнении, делителе 0, переменном делителе и недоказанном signed MinValue / −1. Сверить ранее допустимые ±2^k.

## C557 · FG-05/06 · A06 · Synthetic/NotRun

Core Orchestration. SourceReviewed и BuildConfirmed по C555. ConditionalUnitAllocation.cs `90E05D61BF6E55D813E624A547C0C16C13EA300A9F143827D563D74D11CB0CD0`.

- [ ] Через `HardwareVariantCompiler → HardwareScheduleComposition.PrepareAsync` сопоставить выделенные и общие FU при `g ? ~a : ~b` и `g ? !p : !q`. Для двух приватных операций и дефицита NOT ожидать один NOT и один mux слота 0 при разных входах, ноль mux при одинаковых. Проверить обе стороны, ширину, знак, явные delay/latency/occupancy/II, mapping, повторное открытие checkpoint, сертификат физического графа и fixed RTL.
- [ ] Не объединять при несовпадении профилей, дополнительном потребителе, эффекте или отсутствии нужного ресурса маршрутизации. Отдельно проверить отсутствие дефицита, отказ невозможного расписания и прежние бинарные C552/C553.

## C558 · FG-05/06 · A07 · SourceReviewed/NotRun

Core Verification и Roslyn. BuildConfirmed по C555. StepStaScheduleContract.cs `EB55601DF633D0055FB289EA89E8C6D4CF0CBB8D32A7451348E45F0066FD4841`, PinnedStepSchedule.cs `2F8400A50595D01BB16AF39A3617A3788D07DF3FB78766E2000B14CEF526CE9C`. Для Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373` команда `Get-FileHash -Algorithm SHA256` по каждому из пяти файлов [SEM1/SEM2](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md#actual8080-source-pins) дала совпадение всех пяти pins. Сверены исходники обычного пути Step → ProcessOp → STA. Одобрение CPU owner и независимый replay отсутствуют.

- [ ] Synthetic. На C554 повторно открыть оба допустимых календаря через `CheckTargetCalendar`. Для неизменного BIR intent и памяти пересобрать самосогласованный сертификат другой цели. По отдельности менять clock, period, memory delay, address/PC FU, latency, delay, occupancy, capacity, II, порядок и состав строк. При исходных ожиданиях получить отказ даже при допустимой общей проверке памяти. Проверить отсутствующие профили и прежнее точное размещение на экземпляре 0.
- [ ] После подтверждения цели и pins владельцами CPU/Host проверить обе ветви `EvaluateStepScheduleCandidate → CreateScheduledStep` с одной попыткой и точными байтами. Для основного вектора сверить чтения 0100h, 0101h, 0102h из v0, единственную запись 5Ah в 2010h до v1, PC=0103h, неизменный A и одно завершение с 13 T-состояниями независимо от такта retirement. Повторить только согласованные wrap и self-overwrite из SEM1/SEM2. Подмена образа, символа, BIR или попытки должна быть отклонена. Для effectful Step HWIR сохраняется отказ C505.

## C559 · FG-02/04 · M01 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с локальными C547–C559. RoslynBoundedRamMaterializer.cs SHA-256 `E56BF384AC2FEEF97A77A8628506D2E952EB8AD687072D2D3B69608302F577A0`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` на SDK 11.0.101, 0 ошибок, 1150 предупреждений. Эквивалентность NotRun.

- [ ] Core Roslyn/HWIR. На входе C555 с глубиной 64 сравнить `((n & 63) + 1) & 63`, `((n & 127) - 1) & 60` с прямым смещением без внутренней маски. При n=63 первый индекс равен 0, при n=0 второй равен 60. Повторить с Int32.MinValue, Int32.MaxValue, разреженной внутренней маской 95 и конечной 31, переносом через несколько обновлений локала, отменой смещений и маской снаружи вложенного вызова.
- [ ] Через ExtractBoundedRam и повторную проекцию v2 ExtractMemoryBir → MaterializeMemoryBir проверить одну пару ADD/AND при ненулевом смещении, отсутствие лишней записи, совпадение OldData/NewData и RTL. Отклонить `((n & 61) - 1) & 60`, утечку недоказанных битов из помощника даже при нулевых битах аргумента, а также checked-смещение без доказательства.

## C560 · FG-02/04/10 · M01/T13 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с локальными C547–C560. RoslynBoundedRamMaterializer.cs SHA-256 `9A2E76DFF78428CF66C48490EA56D4436E648708849FB44F2580FE997058F0C6`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` на SDK 11.0.101, 0 ошибок, 1150 предупреждений. Поведение и эквивалентность NotRun.

- [ ] Core Roslyn/HWIR. В профиле C559 через ExtractBoundedRam и повторную проекцию v2 проверить `checked((n & 63) + 1) & 63` в прямом индексе и закреплённом методе. Для n=63 ожидается промежуточное 64, адрес 0. Повторить вычитание единицы при n=0 и сравнить адрес 63, BIR, HWIR и RTL для чтения и записи при коллизии.
- [ ] Для метода `static int Next(int n) { int x = n & 63; x++; return x & 63; }` проверить обе настройки CheckOverflow, отдельные префиксные и постфиксные ++/-- и варианты +=1, -=1. Сверить однократное обновление и версии локальной копии. Отказ для использования результата вложенного обновления, непроверенного `checked(n + 1) & 63`, переполнения до взаимного сокращения смещений и вложенной маски со сложением в теле helper без доказательства старых битов. Для прямого адреса действует [новый профиль](#fg-04--bounded-ram-inner-mask-address).

C560 · Повторная сборка той же командой после смены HEAD на `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b` с неизменным SHA-256 RoslynBoundedRamMaterializer.cs дала 0 ошибок и 3173 предупреждения. Вне коммита остались изменения документации.

## C561 · FG-05/06 · A06 · Synthetic/NotRun

Редактор Codex Core Orchestration. SourceReviewed на `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b` с локальным C561, ConditionalUnitAllocation.cs SHA-256 `2DE39B850B22BC7E19B9B72A6085E5BE8211D2A38E6F0001A8720878BEA9203E`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений). [Передача](roadmap/RepairPlan/handoff-core-hb.md#cw-c561-cmp--fg-0506-a06--proposed).

- [ ] Через HardwareVariantCompiler и HardwareScheduleComposition.PrepareAsync проверить `g ? a < b : a < c` для int/uint/long/ulong при дефиците компаратора. Явно задать LessThan:bool(int,int), Select:bool(bool,bool,bool) и Select:int(bool,int,int) либо точные аналоги. Ожидать один входной mux слота 1 нужной ширины и знака и один компаратор. Сверить задержку mux в зависимости, occupancy, II и ёмкость, повторное открытие checkpoint, обе исходные привязки и fixed RTL. Повторить для дефицита только булевого mux при отдельном свободном пуле данных.
- [ ] Для равенства проверить перестановку операндов, включая bool и ноль маршрутов у совпавших сравнений. Для `g ? a < b : b < a` требуются две линии без перестановки. Проверить границы знака, отсутствие timing или ёмкости входного mux, один общий пул, дополнительного потребителя, отказ при недопустимом расписании и отсутствие преобразования для инверсных форм. При недостаточных ресурсах маршрутизации исходный граф сохраняется. Повторить C553 и C557.

## C562 · FG-05/06 · A03/A06/A18 · Synthetic/NotRun

Редактор Codex Core Roslyn. SourceReviewed на `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b` с локальными C560–C562. SHA-256 Cpu8080P0ResourceCatalog.cs `FBA86F7E3129B5ACCF77D84F40DDEE487C0278800D73A8A63B1684F78810DBF5`, Cpu8080P0FunctionalUnitCatalog.cs `AA89630191440A96D7FEE82BB36329B6049A242ADF144275236341B9AC97F3C0`. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1150 предупреждений).

- [ ] Core Scheduling. Для обоих вариантов на допущенной проекции `g ? a < b : a < c` задать `fu8080.shared.less_than_int`, `fu8080.shared.select_bool`, `fu8080.shared.select_int` или парные dedicated-строки. В BuildProblem ожидать логические сравнения и выбор bool. В BindForAllocation ожидать также точный Select:int(bool,int,int) с параметрами цели. Передать TimingBindings и Resources в HardwareScheduleRequest и сверить размещение C561, календарь и сертификат. Повторить с Equal, int/uint/long/ulong и Equal для bool.
- [ ] Исключить лишние строки для постороннего типа, повтор уже выбранного Select и дублирование при двух сравнениях. Без необязательной строки не создавать физический маршрут. Без обязательной строки, при неверном варианте, отрицательной задержке или II вне 1…32 ожидать отказ. Сверить прежние входы StaScheduleInput и отсутствие дополнительных операций в STA. Измеренные параметры и независимые векторы Actual8080 остаются за владельцами цели и SEM1/SEM2.

## C563 · FG-05/06 · A18 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b` с локальными C560–C563. [Передача](roadmap/RepairPlan/handoff-core-hb.md#cw-c563-alloc--fg-0506-a18--proposed). SHA-256 по рабочим файлам

- BehavioralScheduleFunctionalUnitCatalog.cs `3DE054FDE804F555BC7EE56000EB2DD164877589E4C519CEB5E325B5AEF15EC4`
- Cpu8080P0FunctionalUnitCatalog.cs `61623DD96F8E68BC9493ED1E832B2023A2F3F07E30A8C066D617855034C3FE8F`
- HardwareVariantCompiler.cs `6682800273B38281752FC6069AE79DDBAD9C4561F4A85F502A1EFAD1A2AD764D`
- ScheduleAllocationCatalog.cs `202A8CAC175BFCEE3D15A429B848D212A93C374BBC3BD16CBFA301419F45A027`

BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1534 предупреждения с Verification, финальная сборка 1048) и `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1144 предупреждения).

- [ ] Core Orchestration. Для C562 вызвать `CompileWithCatalogAsync(graph, request, new Cpu8080P0AllocationCatalog(variant, target), token)` с явно пустыми Timing и Resources и закреплёнными параметрами цели. Сопоставить результат с CompileAsync при тех же развёрнутых строках и идентичном контексте. Проверить входные mux, выдачу, занятость, II, ключ архитектуры, сертификат, checkpoint и RTL. Отдельно проверить разрешение прежнего имени типа результата из Roslyn через перенаправление в Verification.
- [ ] Два корня с общим ресурсом должны получить одну строку ёмкости. При конфликте параметров, дубле в одном корне, пропуске требуемой сигнатуры, неизвестном ресурсе, смешении каталога с явными строками, превышении 128/32 или неверных pins ожидать отказ. При изменении параметров исключить повторное использование прежнего сертификата. Сверить отмену, неизменность источника и сохранение CandidateOnly. CLI, runtime, qualification NotRun.

## C564 · FG-05/06 · A18 · Synthetic/NotRun

Редактор Codex Core Orchestration. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b`, HardwareVariantCompiler.cs SHA-256 `C34E0243643A9ADE01FFFBE00150721204F33ACA10DEB61351B8D0510564CE00`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 3032 предупреждения). [Передача](roadmap/RepairPlan/handoff-core-hb.md#cw-c564-catalog-batch--fg-0506-a18--proposed).

- [ ] Core Orchestration. Сравнить `CompileVariantBatchWithCatalogAsync` с отдельными вызовами C563 на одном графе с двумя корнями и разными каталогами. Проверить порядок результатов, уникальность invocation, однократное связывание на корень и вариант, отдельные ключи архитектуры, сертификаты и RTL. Повторить с параллелизмом 1 и 4, с 64 вариантами, отменой, конфликтом последнего каталога и неверным сертификатом последнего варианта. При ошибке предварительной проверки ожидать отказ до выдачи результатов и записи checkpoint.
- [ ] Через `CompileCompatibleWithCatalogAsync` проверить поиск с одинаковыми развёрнутыми строками, затем изменить latency, ёмкость, II и ресурс входного Select. Сверить исключение несовместимого checkpoint архитектуры и повторную проверку сертификата. Проверить отсутствие подходящего расписания, явный solver, конфликт pins и отказ при одновременной передаче явных строк. Для fixed II=1 требуются occupancy и II по 1, отдельные экземпляры и до 64 стадий.

## C565 · FG-05/06 · A03/A06 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальным C565. SHA-256 ConditionalUnitAllocation.cs `BD20D0E207CD462E5AFB3342579488E3E144EAFAA5FFAA50E86372A942ABFD68`, Cpu8080P0ResourceCatalog.cs `42782D35F456AE66D21E69B0A4B05350B313FEF2BDAF4C9FB61F1AE347AE656D`, Cpu8080P0FunctionalUnitCatalog.cs `0B75BD949927DAA1FFCD18945C90637C2F9E16E15BEA5BD613132578C1519ABF`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений) и `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1186 предупреждений).

- [ ] Core Orchestration. Через CompileWithCatalogAsync с обоими вариантами P0 и явным профилем цели проверить `g ? a > b : a > c` и `g ? a <= b : a <= c`. Сверить выбор b/c на физическом слоте 0, общий вход a на слоте 1 и порядок BIR a, выбранное значение. Для <= ожидать один узел сравнения с одной инверсией в такте владельца. Для >= проверить прямой порядок входов и инверсию. Сравнить результаты на равенстве, крайних int/uint/long/ulong и обоих значениях g.
- [ ] Сверить `g ? a != b : b != a` для bool и целых с нулём маршрутов, а также два различающихся входа с двумя маршрутами. Проверить отказ при недостающем обязательном профиле, отсутствие свёртки при повторном потребителе внутреннего сравнения или ветви, недостаточной ёмкости входного Select и разных сигнатурах. Сопоставить закреплённый checkpoint, сертификат, привязки и RTL с независимым ожиданием. Повторить C561–C564.

## C566 · FG-05/06 · A06/A18 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C566. SHA-256 ConditionalUnitAllocation.cs `618B6619082143BCE28DD2C1EF9AC93E06EB6CA05ECE6B9C0B04E5BA3FB76E67`, Cpu8080P0ResourceCatalog.cs `DC432212CE229C256227F63A2A04A031DBEF41F7F7365B49BEC2E6B19A23C793`, Cpu8080P0FunctionalUnitCatalog.cs `E8A7F4CF6D11EB73D9DEC04D13C445D3D3A2B9654C42F1A2DEF6FACAA00EF47F`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений) и `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1144 предупреждения).

- [ ] Core Orchestration. Через CompileWithCatalogAsync для `g ? a < b : c > a` задать `fu8080.shared.order_int` с ёмкостью 1 и строки select_bool и select_int. Проверить один компаратор, общий вход a на слоте 0, выбор b/c на слоте 1 и результат при обоих значениях g. Повторить с переставленными плечами, `g ? a < b : b > a` без маршрутов и двумя различающимися входами. Проверить `g ? a <= b : c >= a` с `fu8080.shared.order_inverted_int` и одной инверсией. Повторить на границах int, uint, long, ulong. Сопоставить типизированный BIR, физические слоты, задержку, занятость, II, исходные привязки и RTL.
- [ ] Проверить BuildProblem и BindForAllocation для обоих направлений. При одновременном указании общего пула и отдельной строки сравнения, неизвестном типе или варианте dedicated для общего пула ожидать отказ. Через CompileAsync проверить явные совпадающие профили, затем разные ресурсы, задержки, знаковость и полярность. В несовместимых случаях ожидать сохранение исходных операций и отказ при невозможном расписании. Повторно открыть checkpoint с тем же каталогом и проверить отказ при замене целевого профиля или маршрута. Сверить C565 для отдельных строк.

## C567 · FG-05/06 · A06/T12 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C567. SHA-256 ConditionalUnitAllocation.cs `436BEDC60F5D7F34F0FC6B4571E91AB5C1224B000DDFD8985229E2AAE267CF41`, Cpu8080P0ResourceCatalog.cs `370D5C8295E8908602EE05E052C5FD969CFD0E73B9D726857B88FD8C9FC160A6`, Cpu8080P0FunctionalUnitCatalog.cs `CD09A6CF0CBC3310937A903F2F398BF8D27F0E21C6D8508F53A84C24AC7856F2`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений) и `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1144 предупреждения).

- [ ] Core Orchestration. Через CompileWithCatalogAsync для `g ? a << n : b << m` и аналогичного `>>` задать для обоих вариантов P0 ёмкость shift 1, занятость и II по 1, Select для данных и Int32 счётчика. Сопоставить типизированные BIR, HWIR, физические слоты 0 и 1, зависимости с задержкой Select, одну операцию сдвига, checkpoint и RTL. Проверить int, uint, long, ulong, отрицательные значения signed, n и m из −1, 0, 31, 32, 63, 64 и Int32.MinValue. Для 64 бит сверить zext счётчика, для signed — оба bitcast данных. Сравнить с C# для обоих значений g.
- [ ] Проверить общий счётчик, общие данные и совпадение обоих входов. Для int с двумя различными входами требуется ёмкость 2 для Select:int, для long достаточно одной строки каждого типа с ёмкостью 1. Проверить совпадающий пул данных и счётчика, пропущенный профиль, недостаточную ёмкость, разные направления сдвига, дополнительного потребителя, неверный промежуточный узел и отдельную форму signed `>>>` с преобразованиями BIR. Проверить сохранение исходной схемы при недоказанном совместном размещении и штатный отказ при невозможном расписании. Повторить C553, C557 и C561–C566.

## C568 · FG-02/05/06 · A06/T01/T02 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C568. SHA-256 ConditionalUnitAllocation.cs `7452557D12EFA61055F85AD1B5F52A8FE56E05B7D28971679976D7243D67F116`, Cpu8080P0ResourceCatalog.cs `CE2612F34ECFFF435123AE5CDEFC0A23ACD776EF6D839E81FB73ED987FC27B05`, Cpu8080P0FunctionalUnitCatalog.cs `8F93D5C980EEF50B228D056CFF26337320403F48B2F940712B15D49367DBD9D1`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений) и `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1144 предупреждения).

- [ ] Core Orchestration. Через CompileWithCatalogAsync для `g ? (long)a : (long)b` с int и uint задать ёмкость 1 для .wide_conversion, явно указать Select:long и Select исходного типа. Ожидать один входной mux и одно расширение. Для int проверить sext, для uint проверить zext с единственным bitcast. Для `g ? unchecked((ushort)a) : unchecked((ushort)b)` с int и uint использовать .width_conversion и сверить trunc. Для обоих вариантов P0 сопоставить знаковость и биты на границах, задержку, занятость, II, исходные привязки, checkpoint, сертификат и RTL.
- [ ] Проверить reinterpret int/uint и long/ulong, расширение byte/ushort в int, независимый профиль узкого входного mux и общий вход без mux. Через CompileAsync проверить отдельные сигнатуры char и ushort, разный тип источника, разные профили, отсутствие нужного ресурса, дополнительный потребитель и подмену внутреннего bitcast. Ожидать сохранение исходной схемы при недостатке доказательств, отказ при невозможном расписании и отказ Roslyn для недоказанного checked-сужения. Сверить прежние C565–C567 и состав ресурсов STA.

## C569 · FG-02/05/06 · A06/T10/T12 · Synthetic/NotRun

Редактор Codex Core. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C569. SHA-256 ConditionalUnitAllocation.cs `78C66601B901BB7258738A55A19DD87A1BF2E4AD19FFC5D679398DAAB13436E9`, Cpu8080P0ResourceCatalog.cs `B4F94B7F572EC808C56FEDF077A011F4776F8E0958476677AF8B7F0D5A182C33`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений) и `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1144 предупреждения).

- [ ] Core Orchestration. Через CompileWithCatalogAsync для `g ? -a : -b` в unchecked-контексте задать .negate_int или .negate_long с ёмкостью 1 и соответствующий Select для обоих вариантов P0. Сверить один нулевой литерал, sub с нулём на слоте 0 и маршрутом a/b на слоте 1, одно логическое значение BIR на входе Negate, сохранённые идентификаторы обеих ветвей и сертификат. Сопоставить результаты на MinValue, MaxValue, −1 и 0 для обоих значений g. Проверить совпадающие входы без маршрута и повторное открытие checkpoint.
- [ ] Сверить отказ Roslyn для недоказанного checked-отрицания и допуск `checked(-(a & 63))` при доказанном диапазоне. Для синтетического HWIR проверить сохранение исходного графа при чужом потребителе нуля, неверной ширине, ненулевом литерале, переставленных операндах или дополнительном потребителе результата. Проверить прежний C557 для .logical_not и .ones_complement_<тип>, отсутствие обязательного профиля, ограничения occupancy и II, fixed RTL и неизменный набор операций STA.

## C570 · FG-04/06/11 · M01/M11/M13 · Synthetic/NotRun

Редактор Codex Core Orchestration. SourceReviewed на `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C570. RamInductionAddress.cs SHA-256 `CBDEAA906738D5FB2B438B568230F1A7AD0D21B3B6FEF2DF09171CBAB729209C`. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1048 предупреждений). Full-BIR CandidateOnly.

- [ ] Core Roslyn/Orchestration. В цикле с индукцией i и банком 64 проверить `((int)(byte)(sbyte)i) & 63` и `((int)(short)(ushort)i) & 63` в unchecked-контексте. Сверить BIR Truncate → Reinterpret → ZeroExtend или SignExtend, передачу TypeIdentity и ScalarConversion в GetPhaseOperations, повторную проекцию и календарь RamWritebackSchedule. Сопоставить последовательности с `i & 63` и проверить RAW/WAR/WAW, порядок захвата и commit на переходах 63/64, 127/128, 255/256 и 32767/32768. Для `((int)(sbyte)(byte)i >> 7) & 1` проверить, что бит 7 исходного слова влияет на адрес после знакового расширения. Повторить с промежуточным Copy и передачей между фазами.
- [ ] Проверить недоказанное checked-сужение, подмену знака или ширины, неверный порядок и непроверенный producer transfer, цепочку сверх 16 шагов и выход за глубину. При неполном доказательстве ожидать консервативный порядок либо диагностический отказ при отсутствии обязательных рёбер. Сверить C503, прежнее прямое сужение и отсутствие изменения версий памяти. Владелец цели предоставляет параметры для admission.

## C571–C572 · Whole CPU · FG-01…06/13/14/15 · CandidateOnly · NotRun

Core QA. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C572. Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`. SourceReviewed. Все шесть SHA образов совпадают с [SEM1/SEM2](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md). Tick и пять источников сверены по сырым байтам. Команды BuildConfirmed из корня Core для X = Verification, Frontend.Roslyn, Orchestration, Cli — `dotnet build src/CircuitWeave.X/CircuitWeave.X.csproj -c Release --no-restore -v:q`. Итоговая сборка Cli со всеми зависимостями дала 0 ошибок и 3704 предупреждения. `git diff --check -- src docs` прошёл. Входы Synthetic только для предложенных образов, аппаратная пара и исполнение NotRun.

- [ ] C571. Из утверждённого захвата открыть выданный результат через OpenStateEvaluator и EvaluateAdmittedStepAndCompareClocked. Сохранить challenge с отдельными pins Step, Tick и HWIR, память 65536 байт, полный Registers, SP, готовность обоих каналов на 1…256 фронтах. Для normal, wrap, self-overwrite проверить адреса и байты трёх чтений, стабильность при задержках, единственную принятую запись, PC+3, marker 4D и конечный SHA образа. Сопоставить удержание enable, приоритет reset, mux и 64-битные сдвиги. Отказ при замене SHA, порта, исходника, attempt, отказе готовности, повторе эффекта и неверной длительности.
- [ ] C572. Из одной попытки вызвать CSharpHlsCompileService.ComparePackedStaPairAsync с точными BIR/source/effect map, reader pins, request/snapshot, двумя независимыми HWIR pins. Записать обе invocation, RTL и HWIR, число операторов по типу и ширине, сигналы по фронтам, состояние и образы. Проверить отказ при совпадении кандидатов, неверном порядке, мутации данных или флага, смене задержки и расхождении состояния. Отдельно сопоставить трассы с независимым RTL. Владелец цели выдаёт план портов, latency/II/occupancy и PPA. CPU owner выдаёт capture и утверждает ожидания. Host/HB связывает pins с попыткой.

SHA-256 рабочих входов Core:

- HwScalarReferenceEvaluator.cs 452150D518330974CC297871D590B818787F905F5F452679537F1138C183D278
- ClockedStateEvaluator.cs 5FEECB68F1BC0F10F87E5EE7475A3F19C5AE3AA6056C386FF84FE53C9961C09E
- ClockedStaReplay.cs 6A3264050E6DC58561A02E9F257EA7FE6498396FDC41D9655B62BD38CFED44B1
- ClockedStaReplayContracts.cs C5504471C2F38DF60F64F1E0F074AFB1E1A434F600453D26CFDAE02976E77205
- CompilationResult.cs E1540979E36045112B5FF908CD61EA83B7395F436161C1C5E7EEC0297C0A5C2B
- AdmittedStepOracleBridge.cs FC3BA0F28253E346A8853317CEDC02BC7AF923C837935358A93C9E32B0B8D6EB
- PinnedStep.cs 038292AD0EEF67120977403235470153AFD2CB91E167610EA8771F96937E9DBD
- PackedClockedTransition.cs 94B2831B7AF0F9488DCAA711743C8C93073F5004739585C7BB140D70EBF222CE
- CSharpHlsCompileService.ClockedPair.cs 3DFD8110786664831794A6BA8A3C8CEF65FAE5AF837C351DA36FD290A5226031

## C573–C574 · Whole CPU · FG-01…06/13/14/15 · CandidateOnly · NotRun

Core QA. SourceReviewed на Core `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C574, Studio и SHA Tick из C571. BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` и `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`. Итоговая CLI со всеми зависимостями 0 ошибок, 3704 предупреждения. Входы Synthetic из трёх [векторов](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md) требуют утверждения владельцем CPU. Вызов, испускание конкретной пары и наблюдение RTL NotRun.

- [ ] C573. Для каждого образа при выпуске кандидата CompileAdmittedStepBusAsync сопоставить внешний reader, attempt, checkpoint, BIR, effect map, параметры цели и digest сертификата. Одна RAM 65536 байт, read latency 0 и 1 с II 2 и 3 соответственно, нулевая задержка записи, ready без ожидания, отдельные form-address и next-pc latency/occupancy 1 на экземпляре 0. Сверить command до enabled edge, ответ в c+L, перенос адреса и PC по модулю 65536, 3R→1W, полные SHA образов, PC в момент retired, 13 T-state отдельно от счётчика календаря. Для задержки общего enable удержать RAM и CPU синхронно. При внезапном reset восстановить образ. Проверить отказ до store при нехватке, опережении либо подмене байта и блокировку повторного start после store. Проверить несовместимый профиль FU и смену BIR.
- [ ] C574. Вызвать CompareWholeCpuStaAsync с одним attempt, снимком, независимым expectation, тремя HWIR pins, двумя ready-векторами. Подтвердить 3 issued results, порядок шины, сохранность регистра A и PC, перенос stall, wrap, self-overwrite и один эффект. Отдельно подменить источник, request, календарь и одну схему. Сравнить независимое RTL по тем же принятым эффектам. CPU owner даёт capture, Host/HB — custody, target — подтверждённые характеристики и задержки, QA — результаты отдельно от сборки.

SHA-256 C573–C574, включая обновлённые потребители C571–572, замещают одноимённые строки C571–572.
- AdmittedStepHwirMaterializer.cs 6076083CC6F10649D745520C7AA5C5C0C2A5C860E7B22AE1903FEA315718C261
- PinnedStepBus.cs C47F83124E54C832099D1598980A8EF54868C2E311ABE3C22AF6812B62B80109
- CSharpHlsCompileService.StepBus.cs 8425002A6489C0A8FFB75165E7E00D2088808B067E1FC26AA11E75B74A4D4BF4
- CSharpHlsCompileService.ClockedPair.cs 7B3285526D8D377854526812A16815268E6DD433100C3B60405A1426EE1B4971
- StepBusReplay.cs A57FAB5C583A3D52CB96D38BE89E0692ACDE89B6CC10A13520A7BAD820213AC6
- ClockedStaReplay.cs A9F87DE5DC575CC1673835A36947CBB3AE783CCCF138CA5D569E7AD8F2D37737
- ClockedStateEvaluator.cs 218F8662A458B4539104A3514A86CF506D6F724AC690329EACA55371BAE16991

## C575–C577 · Whole CPU · FG-01…06/13/14/15 · CandidateOnly · NotRun

Core Verification. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C577, Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, снимок Actual8080 без локальных правок. SourceReviewed. BuildConfirmed для `dotnet build src/CircuitWeave.Verification/CircuitWeave.Verification.csproj -c Release --no-restore -v:q`, `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` и `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`. Итоговая CLI 0 ошибок, 3727 предупреждений. Во всех пунктах ниже исполнение, фактическое издание RTL и квалификация NotRun.

- [ ] C575. CPU/sample owner и независимый SEM1 подтверждают упорядоченные входы на 2…64 завершения. Первое ожидание из [трёх SEM1](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md). Каждый последующий normal 32h/00h предъявить с отдельным независимым ожиданием, точными source/BIR/effect pins, передать одной AttemptId. Проверить отказ при замене owner Compilation, backing, версии кода, PC, изображения после записи, получателя или checkpoint. NOP требует private rebind тела из той же Compilation с захватом fetch, изменения PC и возврата 4, прежний reader F00 ограничен fetch. Внешнее утверждение второго retirement открыто.
- [ ] C576. CSharpHlsCompileService.CompareWholeCpuWindowAsync, те же pins C574, один capture и начальное состояние, digest полной цепочки ожиданий независимо от графов. Проверить выпущенные Step/combined/shared на одной попытке с тремя внешними SHA. Сверить общую память после каждой записи, PC со свёрткой, 3R→W или fetch без store, число физических фронтов отдельно от 13/4, удержание bus при отрицании ready, полный перенос регистров без reset и A/B после каждого commit. Отказ при разрыве календаря, повторном эффекте или заменённой попытке. Независимый RTL trace остаётся отдельной задачей владельца Verification.
- [ ] C577. Для 2, 19 и 64 retirement переоткрыть CpuWindowPlan.CertifyDispatch. Независимо сверить 1 общий слот, memory transfer L+1, occupancy, адрес/PC, большой II между retirement и следующим fetch, RAW на чтении последней версии, максимум 448 операций. Подмена certificate/trace/clock/instance и пропуск gap должны дать отказ. Применить календарь к каждой выдаче портов, удержать общий enable с памятью. Владелец цели выдаёт каталог и timing, Core QA проверяет отдельно от PPA. Источник ожиданий — независимая сторона CPU, попытка и custody — Host/HB.

SHA-256 рабочих исходников. Текущие строки замещают предыдущие SHA-256 одноимённых файлов в C571…574.
- AdmittedStepHwirMaterializer.cs A122AB67D5C2DBEA72AC434CE08CD4669A260DC029F7E6FFAAEEDAFD1D706FAD
- PinnedCpuWindow.cs 0EFD59137F488584FA4D3782338A5AB850B3C0218B516B89C2DDF9264676BA27
- CSharpHlsCompileService.CpuWindow.cs F4AB0200D703EBE436EBF9B3563E67865A53E4349A1F9A032BE19625A3D0B143
- ClockedStaReplay.cs C4EC9F5D47DAA212C6C297D298AA8722D6AB457BB001E7DDA41067F54AFAE635
- ClockedCpuWindowReplay.cs 21B34DEA4A7A2B279FAE4F1607DAC36C53E61C4BCBD69BBE6E4B48D9682CFC5E
- CpuWindowContracts.cs 50649A3ED8AE38148E4468C79778794B439856379917EC6EFF6FED3F92D28D3B
- CpuWindowBusReplay.cs 967D01A647BF983110656960AC9001B5AD0F21959FB4142D73F75AB394FA4459
- CpuWindowSchedule.cs 91D129250CB133275DB692E2B6619983A76778CE722918D5CECC136F76CFC836
- ScheduleCertificateVerifier.cs 7BD91EE94B59D75B2E125E2E85D28D69E81819B6BAB955670F3DA4086A4EE9B0

## C578 · Whole CPU · FG-05/06/13/14/15 · CandidateOnly · NotRun

Core Verification. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C578, Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, Actual8080 без локальных правок. SourceReviewed, BuildConfirmed для `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок) и `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3727 предупреждений, последний инкрементальный прогон 512 предупреждений). `git diff --check -- src docs` без ошибок. Конкретный выпуск/исполнение/RTL/PPA NotRun.

- [ ] CompareScheduledCpuWindowPairAsync из одного допущенного Step/NOP окна с externally pinned ожиданиями и двумя raw HWIR SHA. Target должен подтвердить единый ADD16 pool capacity=2, latency/occupancy=1, общий delay с учётом mux, II при котором сталкиваются address и PC. У A PC instance 1, у B весь ADD16 на instance 0 с новой датой PC/retirement. Проверить оба календаря при NOP между STA, перенос занятости, общий порт, отсутствие коллизий. У B два входных mux, один ADD16 и раздельный capture результата, у A два ADD16; обе схемы имеют прежние вспомогательные PC+1/PC+2 для чтений операндов. При подмене левой/правой линии, capture, lane, clock, свидетельства BIR, assignment digest и отсутствии конфликта должен следовать отказ. Независимая сверка принятой записи, PC и результата каждой инструкции против внешних pins, wrap и self-overwrite в пределах утверждённого окна. Оценивать PPA и RTL отдельно. CPU owner — capture и независимый trace, target owner — параметры ресурса/port, Host/HB — custody. Packed C575 остаётся самостоятельным путём сверки. Новый путь не является общим FU lowering, квалификация Whole CPU открыта.

SHA-256 C578 (текущие одноимённые строки замещают предыдущие).
- AdmittedStepHwirMaterializer.cs AA8B0AA7B8027495BC985C0454A6DE76489750136924903FF617B3A75C81E709
- PinnedCpuWindow.cs 7B3261E8451F3BFFC8EFBD29F5B10A7FDE2819497B5368F5FC6DC86243C5F86C
- CSharpHlsCompileService.CpuWindow.cs 56774F917359CBCD0962FCD7144319A11D48A0434B4785D6050C5E8B796B0D7A
- CpuWindowContracts.cs 0DB7CD3BCDF30A8F58EDE69A01FE506806781FD8C5A5E46EDA672FB746F062B6
- CpuWindowTopology.cs C27F0BC089ECE919BE8D4AAA68EDDD52472222710ADA86DF9EE7FC3D1A846059
- CpuWindowBusReplay.cs 7B06CC86C9D835B250621A6416BA9DD5F065DF3788378B7DF120CBB57D63D449
- CpuWindowSchedule.cs F63F28D6BE2452FE16B1FF5AFF36C4F59D4210AA4DF764C28D240DD5A3CAF470

## C579–C580 · Whole CPU · FG-00/01…06/13/14/15 · CandidateOnly · NotRun

Core Verification. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C580, Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, Actual8080 без локальных правок. SourceReviewed. BuildConfirmed для `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` (0 ошибок, 1061 предупреждение), `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore -v:q` (0 ошибок, 1156 предупреждений), `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (итоговый 0 ошибок, 3229 предупреждений). `git diff --check -- src docs` без ошибок. Cold/restart, хранение и выдача действительного артефакта, независимое RTL/PPA и квалификация NotRun.

- [ ] C579. CompareAndRetainScheduledCpuWindowPairAsync с утверждёнными входами C578 и существующим приватным CompilerStageStore. Проверить атомарный checkpoint с полным DAG до RTL, канонический payload circuitweave.cpu-window-checkpoint/v1, лимит 36 MiB, count 2…64, одна AttemptId, two invocations, exact source/BIR/effect map, входное и последующие изображения, две HWIR и RTL. CpuWindowCheckpointStore.Open в новом экземпляре store и при re-open одного адреса — воспроизводимый план, две HWIR и наблюдения без новой компиляции. Подмена внешних manifest/attempt/binding/request/snapshot/trace/image/HWIR/RTL pins, clock, certificate или placement, byte mutation, некорректный JSON/duplicate/oversize, частичная запись и отказ custody должны дать отказ. При RequireRetainedOwnership проверить callbacks, RenewRunLease, отказ при потере lease, повторные чтения до и после replay. Статус candidate. Доверенный exchange, pointer publication, retention GC под concurrent readers проверяются отдельно в действующем Host/SDK.
- [ ] C580. OpenScheduledCpuWindowCheckpoint восстанавливает каждый pinned canonical memory boundary и effect map, передаёт последующий образ, исполняет retained typed BIR без Roslyn source extraction, сопоставляет след с обеими HWIR. Для 00h NOP проверяет canonical fetch-only текст, точные Step/ProcessOp, PC и возврат. Проверить мутацию BIR/alias/storage/source region, порядок memory versions и подмену одного BIR/map, PC wrap и self-overwrite в пределах входов SEM1/SEM2, отказ при несогласованном или отсутствии продолжения. Требуются разрешённые CPU owner capture/trace, target и Host custody, отдельная независимая RTL сверка.

SHA-256 C579–C580 (для одноимённых файлов замещают предыдущие).
- CpuWindowCheckpointContracts.cs D9505C2AD5C7E53BAF3A8A9354FA6EC9C90C445E4C3DC0C1C1D56F74A4A68092
- CpuWindowCheckpointCodec.cs 0CEE71651960380AE47697219F8C28F8A95F0497B4E8035279F9D910B20754F8
- CpuWindowCheckpointReader.cs 6CF731781D6FA6FE1E6FB9CADB67E9802975262488F5F5B3CB3007D75DC20161
- CpuWindowCheckpointStore.cs 9F392FD5E91B9E8DA8987B6B0D3FA221B0CCE7F25146793A2CAA2C3ED82EF487
- CSharpHlsCompileService.CpuWindow.cs 2AF9CFBBAE00812F18C8AD102489C81DA9C4EDD1724E6EAF84962CBE7EBE550A
- PinnedCpuWindowReplay.cs 3560CAB5EDFA6D39A74EBB7FAF1176FD80BD310D9384A235ECCD2946A9137301
## C581–C582 · Whole CPU · FG-05/06/13/14/15 · CandidateOnly · NotRun

Core Verification/CLI. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C582, Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, scope Actual8080. SourceReviewed, BuildConfirmed для `dotnet build src/CircuitWeave.Verification/CircuitWeave.Verification.csproj -c Release --no-restore -v:q` (0 ошибок) и `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3765 предупреждений, итоговая инкрементальная сборка 530 предупреждений). Tool execution, runtime, qualification и PPA NotRun.

- [ ] C581. CpuWindowRtlScenario.Build и IcarusVectorSimulationProvider для явно закреплённого clock contract CPU, 21 порт, 116 бит aggregate, до 32768 samples. Проверить синхронный reset, disabled edge с pending request, low/high clock, latency 0/1 и остальные допустимые значения, II, gap, отсутствие двойной записи, строгие known bits и padded hex. Проверить границы source/RTL 8 MiB, plan 32 MiB, harness 16 MiB, bytecode 64 MiB, capture 2 MiB только vvp. Сохранить single-output EXT03 и отказ при stale source/RTL/clock/versions, forbidden paths, waveform, truncation, malformed или extra sample, X/Z. CW-INT-14 и Linux/Host owner предоставляют approved tool identity, exact binaries/version transcript, paths, capture budget, custody.
- [ ] C582. CompareRetainedCpuWindowRtlAsync из одного retained C579/C580, externally approved scenario/clock hashes для обеих схем, одинаковые tool pins и отдельные RTL. CpuWindowRtlTraceReader сверяет четыре tool transcripts, raw stdout, argv/hash, независимые векторы и реконструирует pre-edge accepted read/write, перенос памяти и retirement для разных календарей. Проверить normal/wrap/self-overwrite только в независимых SEM1/SEM2, late/early response, лишние или пропущенные bus effects, hash/trace/step/bytecode pin mutation, итоговый idle, custody loss. CPU/sample owner предоставляет approved capture и независимые frame expectations, target owner — физические параметры, Host/Linux owner — approved tool/custody. Invocation и bytecode SHA остаются raw observations. Отдельная независимая квалификация, actual exchange и runtime receipt открыты. Synthetic для подготовленных сценариев, actual observation NotRun.

SHA-256 C581–C582.
- ExternalSimulationModels.cs 8099E828BD60B2DD39437EBEA3571DE5314B1FC30350D04B3D195EA6AD818964
- ToolBridgeSimulationTransport.cs 35B33D94C3EF464EFC682610D6DE355E6391412759CBA85D9912993DC48E14E6
- IcarusVectorSimulationProvider.cs 01484E092A1E26576554EE76183AB9BC863720956B08D929EFDFABB9D37C87CB
- CocotbScenarioDriver.cs 9798BC002EAED2C956EC6D1F648975D2ECB3FB4D52BA11A07935A56C0305D9E0
- CpuWindowRtlScenario.cs CF07B0363EC9BF7A0A8A924D6D95D91D3F0025F053BC85DFDF002AA130D8006D
- CpuWindowRtlTraceReader.cs DCCBD4577F308B80513706EF31C81AD2F17962D2DE91D657C412886D6D03AC1C
- CSharpHlsCompileService.CpuWindowRtl.cs 94B57A05342ED06FD907F8A9D6069203A4AD38B014943F1B08F568A9024DC743
## C583 · Whole CPU · FG-05/06/13/14/15 · CandidateOnly · NotRun

Core CLI, HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C583. SourceReviewed, `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` BuildConfirmed, 0 ошибок, 908 предупреждений. Реальный Linux tool execution/qualification NotRun.

- [ ] CompareRetainedCpuWindowRtlFromCheckpointAsync из C579/C580 через переданный CW-INT-14 approved IHardwareToolBridge. Передать два approved request без SourcePath/RtlPath с внешними scenario/clock/source/RTL/version pins. Сверить exact retained source и RTL обеих схем, лимит 8 MiB, различные invocation и RTL SHA, private Linux directories, CreateNew и readback до передачи Icarus. Проверить отказ на несовпадение второго независимого pin до любых записей, явный supplied path, symlink, существующий файл, отсутствующий каталог, дрейф readback и custody, отмена между записями. Частичные приватные каталоги остаются для диагностики и управляются владельцем workspace. Старый CompareRetainedCpuWindowRtlAsync со штатно предоставленными путями остаётся доступен. CPU/sample owner — independent capture/expectations, target owner — approved target, Host/Linux owner — approved workspace, lease и CW-INT-14 tool pins; при их отсутствии actual runtime и qualification NotRun.

SHA-256 C583 (текущий файл CLI замещает SHA C582).
- CSharpHlsCompileService.CpuWindowRtl.cs 874727860024247B4E5B4D6AE351CA371A55EF7F545AFA8ED18A3CA49BEBCC2A
- CpuWindowRtlInputStage.cs 85453840B5F455B87796C91728EBD1F4C7A317497356A549664F94D26A3DFE81
## C584 · Whole CPU · FG-05/06/13/14 · CandidateOnly · NotRun

Core Verification/Roslyn/Orchestration. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C584. SourceReviewed, `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` BuildConfirmed, 0 ошибок, 3770 предупреждений. Runtime, external RTL, PPA и qualification NotRun.

- [ ] C584. CompareScheduledCpuWindowPairAsync и CompareAndRetainScheduledCpuWindowPairAsync с CpuWindowTarget.OperandAddress (ID sta.operand-address, отдельный target ADD16 capacity=1, latency/occupancy=1, II<=memory SI, delay с mux). CertifyDispatch/Compose добавляют sta.low-address/high-address до read issue на один enabled edge, проверяют fetch/read prerequisites, operand capture→read, resource interval между операндами и между инструкциями. До 576 операций, 1280 зависимостей. Проверить normal/wrap/self-overwrite по SEM1/SEM2, STA/NOP, обе схемы C578, разные latencies и II, единственный физический ADD16 с mux(1,2), сохранение типизированного U16 wrap, CpuWindowBusReplay capture and one store, strict CpuWindowTopology и отсутствие альтернативных PC+1/2 ADD16. Отказ при отсутствующем resource, присвоении адресу и PC того же ресурса, capacity/latency/occupancy/II/delay вне профиля, неверных placement/capture/target/pins, повреждении retained graph. Сверить старый checkpoint v1 без свойства, новый checkpoint и cold reopen, C583 exact RTL input staging и raw reader. Target owner предоставляет параметры и mux delay, CPU owner — внешние BIR/trace/HWIR pins, Host/Linux — custody и CW-INT-14. Независимые runtime и PPA receipts открыты.

SHA-256 C584 (одноимённые строки замещают предыдущие).
- CpuWindowContracts.cs 02733A53233B4A82DD1FFF889F319EDEF6FE19556973E4F20988CFF9A41FB019
- CpuWindowSchedule.cs BF3768174959AF1320D97CB3C4743F2D2EE7B2C1E2ACF321162F9E2AD065F019
- ScheduleCertificateVerifier.cs BE1EEDD32EFE08F280190F287B7A4F788E1B4046F4780B8431001FD894A22EF9
- PinnedCpuWindow.cs 89D70E7C83575C12B15844A809DA0FE153D69C1062680FADC312357B1388969D
- AdmittedStepHwirMaterializer.cs 6040087351EAA5815CF9CDA7F7CB7D5F07A74FDB6064967B4F68BC054DA8E4E7
- CpuWindowBusReplay.cs 8F1AF8118D9A58D9DE8ECFAB734655198D378843359E89188D06E17B5EBC1C1B
- CpuWindowTopology.cs 61F62CA3808FCCC7F061E9F71CB5313F792FFFEFE9B97FEE20BD4B5F73F1F1BB
- CpuWindowCheckpointReader.cs C9102B393721E57CAF781BA66E23771EE2CCB405FF4C9835090ADC0ACEC5D152
## C585 · Whole CPU · FG-04/06/13 · CandidateOnly · NotRun

Core Verification/CLI. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C585. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`, 0 ошибок, 3771 предупреждение, последующая инкрементальная сборка 0/0). RTL execution, runtime и квалификация NotRun.

- [ ] CpuWindowBusReplay проверяет неизменность всех выходов на disabled edge первой выставленной записи и принимает запись на следующем enabled edge. EXT03 сценарий `CpuWindowRtlScenario.Build(..., holdPendingWrite: true, token: ...)` добавляет две выборки, сохраняя enabled calendar. Для обеих схем передать независимые TestPlanDigest одного режима. Проверить C583 staging и raw reader: request, write, address и data стабильны на обеих выборках, образ обновляется один раз, переходы и retirement совпадают для normal/wrap/self-overwrite. Старые pins, смешанный режим пары, пропущенная/лишняя выборка, ранняя запись и изменение значения при hold. RAM acceptance синхронизирован с общим enable. Владелец CPU предоставляет capture и ожидания, target owner — параметры, Host/Linux — CW-INT-14 и custody.

SHA-256 C585 (замещают одноимённые строки).
- CSharpHlsCompileService.CpuWindowRtl.cs 87997EE1D1E56514275BE470B5BB6218F513023CDD016E116CD1E13B2B109B09
- CpuWindowRtlTraceReader.cs 7C07D7D98EFFFAD290245BB79EFEA3AD955A6A3A7D9D12B6A8B05E5030B870A1
- CpuWindowRtlScenario.cs 23925CC4406FB2D66BCBD1CD7A21D6324B6A1A22857B7D53782E318900AE3A03
- CpuWindowBusReplay.cs 462944514EC540433F98CFD6434DC574854B3CC82C1C47CC4DC040C0CBD30D38
## C586 · Whole CPU · FG-13/14 · ReportOnly · NotRun

Core Orchestration/CLI. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C586. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`, 0 ошибок, 2091 предупреждение, итоговая инкрементальная сборка 0 ошибок, 1061 предупреждение). Actual PPA, native EDA и qualification NotRun.

- [ ] CompareRetainedCpuWindowPhysicalReports из C579/C580. Два физических отчёта Sky130HD с independently held AttemptId/ManifestSha256/CompilerInvocation, profile/chain/tool invocation SHA, точный raw RTL и одинаковые target scope, PDK revision, corner, напряжение, температура, Liberty/SDC, collateral/tool pins. Период из обоих календарей. Сверить полный CW-INT-16 stage chain и tool-audit index, 13 raw roles при max 32 MiB/role и 64 MiB/variant. Из checked report bytes проверить um2, mW, setup/hold WNS, shared-minus-dedicated и отсутствие дельты при неполном, stale или blocked отчёте. Покрыть swapped side/attempt, mismatched period/constraint, duplicate invocation, mutation audit/index/report, unconstrained endpoints, timing/DRC/LVS refusal и custody loss. Physical/EDA owner предоставляет actual RTL-to-mapped-netlist lineage, PDK, параметры запуска и pinned bundles обеих схем. Host удерживает checkpoint lease. PPA qualification требует отдельного независимого verdict, raw ReportOnly не повышает authority.

SHA-256 C586.
- CSharpHlsCompileService.CpuWindowPhysical.cs 4E95C888F753D04C3D30CC15BF3BBE0FDBAB58BF0010ED4D4704FACAA3CDE21C
- ExternalTargetReportImporter.cs 697A85A16E15E320EC1DCBEE16312406E7480B934D5A976137DD8E78348D3052
- Sky130HdStageReceiptInspector.cs 9D2DD9324709301CD130280546C9C1D46BF185A43FA1B0B0C73E84E59DE2E18F
## C587 · Whole CPU · FG-00/01…06/13 · CandidateOnly · NotRun

Core CLI. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C587. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`, 0 ошибок, 908 предупреждений). Исполнение команды и квалификация NotRun.

- [ ] `pipeline inspect-cpu-window --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin>`. Из процесса без прежнего состояния открыть закреплённый C579/C580 checkpoint, сопоставить typed BIR, обе HWIR, RTL pins, dispatch gaps, enabled edges и до 64 retirement, результат JSON cw.cpu-window-inspection/v1, exit 0. Проверить exit 2 на неподдержанные/дублированные флаги, JSON duplicate/unknown/missing, pin drift, link ancestor, >16 KiB, относительный путь, попытку, неверный manifest или изменённый payload, exit 3 при отмене. Убедиться, что нет записи в stage-root и stdout при отказе. CPU/sample owner и владелец цели предоставляют independently pinned inputs. Для Host custody следует использовать вход сервиса с Host-owned CompilerStageStore; внешний RTL, EDA и qualification требуют отдельных входов и критериев.

SHA-256 C587.
- CpuWindowInspectCommand.cs 7C3BD2FAA05082B63C4D7EBA5C0B95CA57EC26C0A84280B41C8EAE3B961451C1
- ProductionPipelineCommand.cs 50EEE2D4DF6ADD123AC1086FA3636B3974D52493F33BE860AD1DBF0BA3BF66FE
- Program.cs 0E236A73A3E74506C43FBC1C1AF8E3E9E01705FCFF9D8A0CF942A268716709C5
## C588 · Whole CPU · FG-00/01…06 · CandidateOnly · NotRun

Core CLI. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C588. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`, 0 ошибок, 908 предупреждений). Исполнение команды, RTL/PPA и qualification NotRun.

- [ ] `pipeline retain-cpu-window --stage-root <absolute-directory> --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin>`. Независимый ordinary CSharpHlsRequestV2 и строгое PascalCase CPU input JSON (<=48 MiB, изображение и canonical BIR в base64), externally approved snapshot, source/symbol bindings, BIR+maps, target, expectation/HWIR pins. Проверить exact Step companion identity, один frozen compiler snapshot, 2…64 кадра в пределах STA/NOP и SEM1/SEM2, C579 checkpoint, C587 чтение по независимо удерживаемым pins и точному адресу. Проверить отказ при переходном request, generated/attested/analyzer inputs, чужой helper/assembly/commit, stale snapshot, wrong loaded Roslyn, hash drift, лишнее или отсутствующее поле, mutation BIR/map, нарушение BIR budget, отмена. Владелец CPU предоставляет capture и ожидания, владелец цели — параметры и approved HWIR pins, Host — соответствующую custody через managed store. Локальный CLI пишет только в явно заданный stage store. Observed result не повышает CandidateOnly.

SHA-256 C588 (одноимённые строки замещают предыдущие).
- CSharpHlsCompileService.CpuWindowCapture.cs C6CB82062C5EE04EF0B38957B1CADE697B7F27CBDDA359C7505B46B0C22BF895
- CpuWindowRetainCommand.cs 29F5DF3E105DEB0810856C052DA99B32FFFD1CF78140F0823F72BE131B2247D0
- ProductionPipelineCommand.cs 12459B1D3328EFC6B77654F4D3A4BB3F63C64DD0610BF4D84F999A3F9CE3A66C
- Program.cs B6324F6D0321C83AE1A7A9B24335D9D6B25F183D616C6A57F5A1076BD8A6F79C
## C589 · Whole CPU · FG-05/06/13 · PreviewOnly · NotRun

Core CLI. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C589. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`, 0 ошибок, 908 предупреждений). Исполнение CLI и квалификация NotRun.

- [ ] `pipeline preview-cpu-window --request <absolute-json> --request-sha256 <external-pin> --cpu-input <absolute-json> --cpu-input-sha256 <external-pin>`. Independent C588 capture, bindings, images, BIR, trace and target pins. Обе HWIR SHA можно оставить пустыми для preview, либо передать точную пару. Проверить PreviewOnly schema, Base64 exact canonical bytes до 8 MiB каждое, raw SHA и distinct normalized topology. Оба HWIR replay сверены с независимым retirement; проверить refusal при смешанных/устаревших pins, неверной трассе, отмене, malformed capture и смене цели. Штатный retain по independently reviewed SHA должен выдать идентичные HWIR bytes. Preview не пишет checkpoint. Внешние RTL/PPA и qualification отдельны. CPU owner предоставляет capture/trace, владелец цели — target и независимую проверку HWIR, Host — custody.

SHA-256 C589 (одноимённые строки замещают предыдущие).
- CSharpHlsCompileService.CpuWindowCapture.cs F5C25BFB06B2199B6284842DEDE00D5282DD9F8BBEE687D90EABFF04B0079C32
- CpuWindowRetainCommand.cs 86A69949527D57E321C274AA17E613218F3A3B72ACC52BC33903BF209D2CCB2C
- ProductionPipelineCommand.cs 72EB7C545E7540B7752FFFF608D626A7A7F88A7A5B2DAF1EDDEF47D12506F08E
- Program.cs E9DE729380D24AC2949C2958DAA1F13AA0E93ABF7D7790DD954469D643980875
## C590 · Whole CPU · FG-01…04 · CandidateOnly · NotRun

Core Roslyn/CLI. HEAD `fa2f10273d3e184d4239c7e52a4eb0bd3b57d67f`, локальный итог C589 и C590. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`). Runtime, native RTL/PPA и qualification NotRun.

- [ ] C588/C589 с `Artifacts: []`, 2…64 externally pinned SEM1/SEM2 CPU frames и точная pinned Compilation. Сравнить подготовленные STA memory-boundary bytes, effect map, NOP canonical fetch-only bytes с independently supplied вариантом и повторным чтением C587. Проверить порядок fetch/low/high/store, один store, PC mod 65536, 13/4 architectural cycles, обновление памяти и lineage при normal/wrap/self-overwrite, отсутствие эффектов NOP. У независимых pins подменить source/image/BIR/map и один frame/attempt, Assembly/receiver, invalid opcode, отсутствие NOP binding. Сверить прежний отказ публичного NOP reader при пустых supplied bytes и отказ на частичный список артефактов. Владелец CPU предоставляет capture, ожидаемые эффекты и точные pins, владелец цели — профили и HWIR pins, Host — custody.

SHA-256 C590 (одноимённые строки замещают предыдущие).
- CSharpHlsCompileService.CpuWindowCapture.cs EEDE993264D4DA236E77405A481894756DB71B52A4845DE22A48F9E3F292A928
- PinnedStep.cs C27BD26263B628645A95C14B623D8B078254BCCB630F8427155E0C7F842EBC29
- PinnedCpuWindowArtifacts.cs 86D94CD8C59502E1B1148DA5C65E778F015A96DA5DC0C00565760C47C3606143
## C591 · Whole CPU · FG-06/13/14 · CandidateOnly · NotRun

Core Verification/CLI. HEAD `fa2f10273d3e184d4239c7e52a4eb0bd3b57d67f`, локальные C589–C591. SourceReviewed. Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`). Actual CLI invocation, Linux tool execution, runtime и qualification NotRun.

- [ ] `pipeline inspect-cpu-rtl --stage-root <absolute-directory> --manifest-sha256 <external-pin> --pins <absolute-json> --pins-sha256 <external-pin> --rtl-capture <absolute-json> --rtl-capture-sha256 <external-pin>`. Capture JSON PascalCase из C583 approved Linux run, с исходными request pins (Scenario опущен или null) и raw observations для exact compiler invocations. Сверить same attempt/address, независимый SHA корпуса, clock/RTL/source/tool pins, четыре transcript и raw vector rows; одинаковый verdict на Linux и Windows без доступа к путям Linux. Проверить root, direct child cw-ext03-32hex, noncanonical path/argv, подмену стороны или invocation, повторный каталог, чужой checkpoint, malformed/oversize JSON, stale observation и mismatch. Совпадение обеих RTL retirement трасс с ожиданиями обязательно для exit 0. Повторить pending-write hold C585. Host/Linux поставляет фактический approved capture и custody, CPU/target owners — независимые ожидания и параметры. Действительность отчёта, runtime и квалификация отделены от raw replay.

SHA-256 C591.
- CSharpHlsCompileService.CpuWindowRtl.cs AE9AF0A79F2FC26B4457B10D316BBE33EB08A4F491A0EAAFE492212052827816
- CpuWindowInspectCommand.cs C57FE7EDC1CD63ED3C4B36CA4CADF3DBA85882C91490E5695EB42465B498B78C
- ProductionPipelineCommand.cs 8827F06F2785D2DEC7A9554761080324CCFD20652345D2EF124401D848C7E24F
- Program.cs 4EFAD99135B1A0073000ACB915B97DE6242955565DFEBF0780A0E488ED3244BA
- CpuWindowRtlTraceReader.cs 8E639AE63C0F0005928207F9AA3C1EC4F95D14EFB418E6F1DCDDFF3D637F6E11
## C592 · Whole CPU · FG-13/14 · CandidateOnly · NotRun

Core CLI. HEAD `fa2f10273d3e184d4239c7e52a4eb0bd3b57d67f`, локальные C589–C592. SourceReviewed, Release CLI BuildConfirmed (`dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`, 0 ошибок, 908 предупреждений). Фактический Linux tool run, обмен, runtime и qualification NotRun.

- [ ] `CaptureRetainedCpuWindowRtlAsync` с одобренным CW-INT-14 Bridge и утверждёнными C583 pins. Согласовать точный AttemptId, manifest, две compiler invocation и источник/RTL/clock/test/tool pins. Сохранить возвращённые immutable JSON bytes и raw SHA в custody Host, передать C591 `pipeline inspect-cpu-rtl` на Linux и Windows. Проверить bounds 24 MiB и strict PascalCase, сохранение всех tool steps/samples, отсутствие Scenario и staged paths, одинаковые reconstructed retirements и финальный recheck, отказ на missing raw observation, raw Matched с отказом reader, reused run directory, потерю custody, drift байтов и отмену при записи JSON. Диагностические mismatched/blocked captures не повышают scope результата. Host/Linux поставляет утверждённый инструмент, рабочие каталоги и custody, CPU/target owners — независимо закреплённые ожидания и параметры. Доверенный exchange, независимый verdict и PPA отдельно.

SHA-256 C592 (одноимённые строки замещают предыдущие).
- CSharpHlsCompileService.CpuWindowRtlCapture.cs 1126B54077F0E1780374A0F68C9EF92C3F8A7BE4A23594F49D75F84E2647FF57
- CpuWindowRtlCaptureCodec.cs B3A32A632B75CAC2DA2E3A6F74ED6336393D84CB8ECB64CA5C1179D8D1B60D67
- CpuWindowInspectCommand.cs 5A1FF10DDE727EF22A711E33C61493666DD2ECAA3A02F775C0DCDF935699EE4D

## C593 · Whole CPU · RW-47 / T28

Редактор Codex Core. FG-00/01/03/04/05/06/12/15. HEAD 3938e24567d1414000d515f31356effbb5b16b5d и локальные файлы ниже. SourceReviewed, CandidateOnly. Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` дала BuildConfirmed, 0 ошибок, 6194 предупреждения в первой сборке и 2596 в заключительной после общего ResolveCpuWindowOwner и проверок ExpectationDigest. `git diff --check` прошёл. В tests не найден адресный сценарий CpuWindow с закреплёнными входами. Тесты не создавались и не запускались. Synthetic/NotRun, проверка поведения, холодного открытия, обмена, runtime и квалификации NotRun. [Фаза 03](roadmap/CWFunctionalGapPlan/03-cpu-schedule.md).

- [ ] Core после C550–C554, C579 и C587. Через `pipeline preview-cpu-window` и `pipeline retain-cpu-window` для одной попытки, захваченного C# без генераторов, 65536 байт и 2…64 завершений STA/NOP повторить явный BIR и `Artifacts: []`. При одинаковых ожиданиях, snapshot и BIR отдельно менять допустимый период и бюджет FU. В сохранённых CompilerStageGraph сравнить Digest и Dependencies. Semantic/Bir совпадают, Architecture/Schedule и зависимые Hwir/Rtl меняются. Сверить две топологии, сертификаты и совпадающие эффекты обеих схем. Для изменения исходника, metadata reference и compiler options с обновлёнными входными pins ожидать новые Semantic/Bir.
- [ ] Открыть в новом процессе `pipeline inspect-cpu-window --stage-root <root> --manifest-sha256 <manifest> --pins <pins> --pins-sha256 <sha>`. Сравнить ordered reads, один store на STA, PC, cycles и итоговый образ. По отдельности заменить manifest, attempt, request, snapshot, binding, expectation, image, invocation, HWIR и RTL при корректном SHA файла pins. Ожидать отказ без публикации результата. Старый граф ключей v1 отклоняется RequireGraph, нужны новые HWIR pins и повторный retain. Схема самого manifest не менялась.
- [ ] Подмена владельца Step, файла или ревизии в любом пути артефактов даёт FG01-CPU-WINDOW-ARTIFACTS либо HWI0382. Проверить HWV1040 для повторных/переставленных тактов шины, замены NOP BIR, неверного little-endian адреса, порядка чтений, A, PC или циклов. Проверить HWV1041 при изменении выходов на disabled edge во время ответа, записи или retirement. Проверить wrap, self-overwrite и отсутствие второго эффекта после разрешения.
- [ ] CPU предоставляет одобренные capture и независимые ожидания SEM1/SEM2, target — параметры и HWIR pins, Host/Linux — custody и ToolBridge для C591/C592, EDA — сопоставимые закреплённые цепочки обоих RTL. FG-13/14 проверены по исходникам, статус ReportOnly. Обмен HB и Studio Integration/UIv2 отдельно, Integrated не заявлен.

SHA-256 локальных исходников C593.
- PinnedCpuWindow.cs DDF38072F41704F10566D5A2CBBF55E0216C90A95164C1C9A4B93D9FFC343806
- PinnedCpuWindowArtifacts.cs 3C942E42CDAEF311EEBA506EDDA33DEC4A09409F786719ECD7A3BD317CC08AAB
- CpuWindowCheckpointStore.cs F2F28EBA4A84F9A3CDC444F97EBAD5EB1F7B2AAC606DCBDBB3D2C8C4BDAB6185
- ClockedCpuWindowReplay.cs 616FE0572BFA8F109326A0A7E65438F2315E123AE8982697AE08B0B3F8391B51
- CpuWindowBusReplay.cs D4BB7CCFB217E8AB070565F2447D0819A48C59AF3B674098472171078A131C96
- CpuWindowContracts.cs 95EF5A1354A4E84B24B567C13D33AF52CA73EAE0E6F27903808EDBF8867A4FAD

## C594 · Whole CPU · EXT03

FG-06/12/14. Codex Core, HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593/C594. SourceReviewed, BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3771 предупреждение). git diff --check прошёл. CandidateOnly. Synthetic, RTL, обмен и квалификация NotRun. Тесты не запускались.

- [ ] CPU и target закрепляют STA/NOP, обе схемы C593 и отдельные TestPlanDigest для BuildWithBoundaryHolds. Host/Linux выдаёт approved CW-INT-14 и custody. Через CaptureRetainedCpuWindowRtlAsync и `pipeline inspect-cpu-rtl` сравнить наблюдения с двумя прежними профилями. Для latency 0 и ненулевой проверить удержание valid/data и всех выходов на двух отсчётах каждой остановки, один commit после enable, повторный STA, self-overwrite и retirement NOP.
- [ ] Ожидать FG-CPU-WINDOW-RTL-PAIR до запуска при разных профилях, FG-CPU-WINDOW-RTL-PINS при неизвестном digest, HWV1044 при изменении отсчёта удержания в raw trace и HWV1043 за пределом 32768 vectors. Сохранить лимит capture 24 MiB и проверить прежние pins без изменения.

SHA-256 C594.
- CSharpHlsCompileService.CpuWindowRtl.cs 0981AEADB5C59071F54CAC08B3AA0D0BB108782BA06535F8BA99260832CC9767
- CpuWindowRtlScenario.cs 5D2810D49DC1227649E60F6C9291F34DF52722F79A5F3316F75FF71F6E6D8F14
- CpuWindowRtlTraceReader.cs F7783B8FB11821D09FA73CB6CBF9D581FD97E0F339939B34FCA40932EEDF6BC5

## C595 · Whole CPU · RW-47

FG-00/05/06, Codex Core, HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C595. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2083 предупреждения, после добавления физических параметров 0 ошибок и 908 предупреждений). git diff --check прошёл. Тесты не запускались. Synthetic, холодный прогон, внешние RTL и квалификация NotRun.

- [ ] После C593 владелец Core запускает `pipeline compare-cpu-window --stage-root <root> --manifest-sha256 <candidate> --pins <candidate-json> --pins-sha256 <candidate-sha> --baseline-manifest-sha256 <baseline> --baseline-pins <baseline-json> --baseline-pins-sha256 <baseline-sha> --change target`. CPU предоставляет одну попытку с независимыми ожиданиями, target закрепляет варианты частоты и бюджета FU. Проверить совпадение Semantic и Bir, инвалидирование Architecture, Schedule, Hwir и Rtl, период, capacity и II обеих сторон. Отличать смену ключей от смены самих байтов RTL. При одинаковом расписании и новых invocation либо другой попытке ожидать FG-CPU-WINDOW-TARGET.
- [ ] С `--change compilation` отдельно сменить исходник, metadata reference и опцию компилятора. Проверить смену snapshot, binding, Semantic и Bir. Для одной только смены цели ожидать FG-CPU-WINDOW-COMPILATION. По очереди подменить независимые pins обеих сторон, удалить один manifest перед финальной проверкой и проверить отказ без вывода отчёта. Команда не аттестует происхождение snapshot и не измеряет PPA.

SHA-256 C595.
- CSharpHlsCompileService.CpuWindow.cs BB92F05401A7E70E004B302CDE8122C32A0DD88273F6CD602DC0D55B6617B610
- CpuWindowInspectCommand.cs C90C6B50839C3319C745E1A0011094526F7861F600EBBF7F15D0790DA408D33F
- ProductionPipelineCommand.cs C75FC1679BC489FAD38CD1EFC80141CB21A4428A9F763792D540CBBED0F87142
- Program.cs 64F5C23574B00BF97CC411659C7394CBE03435D005E21CCCA1A0E045ADC57C03
- CpuWindowCheckpointStore.cs 619B216DBD6B7656775C990796B0B7B7A7535AB619E41A24C500ED15139CC0F6

## C596 · Whole CPU · NOP

FG-01/02/03/15. Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C596. SourceReviewed. Первая сборка выявила ошибку экранирования разделителя пути, исправлена. BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2065 предупреждений). Тесты не создавались и не запускались. Synthetic и исполнение NotRun.

- [ ] Core CWINT06. Повторить `--fg-nop-call-edge-source-pins` для call edge. `--fg-nop-reader-input-guards` ожидает старый отказ FG03-NOP-BODY на Actual8080, применимость отдельно сверить с CPU и SEM1/SEM2. Эти проверки не доказывают положительный допуск локальных ссылок.
- [ ] Для ReadNopStepV1 и preview/retain-cpu-window проверить исходный ++, += 1 и `var c = cpu; var r = c.Registers; var old = r.ProgramCounter; r.ProgramCounter = unchecked((ushort)(old + 1)); return 4;`. Сравнить один fetch 00, ноль записей памяти, 4 цикла, PC FFFF → 0000 и следующую выборку из актуальной версии. Повторить явный и выводимый BIR, оба HWIR и холодное открытие по независимым pins CPU/target. Для другого receiver, ref, записи в копию, checked-сужения, лишнего вызова, другого поля или +2 ожидать FG03-NOP-BODY либо отказ привязки до выдачи BIR.

SHA-256 C596.
- NopSourceBinding.cs A275363B5ED3EFBF686804C066B87963C496F9F86261878208BE2768B37B8DE9
- PinnedStep.cs 1FE2D370B77F00454D41317302CB9CF4F18EA22147D872E40E37BA4B414689C5
- ProcessOpSourceBinding.cs DA645F2164EF8BC496A4C7C5BA70E09AAFFFAB493BC658FF411FDBF54342FB1D

## C597 · Whole CPU · STA

FG-01/02/04/15. Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C597. SourceReviewed. BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` до и после допуска Int32 индекса (0 ошибок, 2065 предупреждений в каждой сборке). git diff --check прошёл. Тесты не создавались и не запускались. Synthetic и исполнение NotRun.

- [ ] Core Verification после C550–C554. Проверить прежнюю форму через CWINT06 `--fg04-prepared-identity-stage` и `--fg03-wrap-self-overwrite` с одобренными входами SEM1/SEM2. Для `var res = cpu.Registers.ReadImmediate(memory); int address = res; byte value = cpu.Registers.A; memory[address] = value; cpu.Registers.ProgramCounter += 3; return 13;` повторить с ushort, каждой копией отдельно и в обоих порядках после ReadImmediate. CPU закрепляет исходники, BIR и независимые ожидания, target — параметры и HWIR pins.
- [ ] Через preview/retain и inspect-cpu-window проверить прямой origin как в HEAD и origin чтения A в инициализаторе копии, один вызов, два чтения операндов, одну запись 0 → 1, PC + 3 и 13 T-состояний в обоих вариантах. Для подмены локального символа, signed-сужения, ref, повторного вызова, чтения A до ReadImmediate, другого receiver, checked PC либо лишней записи ожидать отказ привязки STA до выдачи BIR.

SHA-256 C597.
- StaSourceBinding.cs 81697187A9EED40F9B804357D7325377BB9A40C7525263ED45B7BE182BFDC98A
- PinnedSta.cs 2059246AED507CECE91747344024BA9181E4D268A6876C834065E5EDFACB62F7

## C598 · Whole CPU · STA receivers

FG-01/02/04/15. Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C598. SourceReviewed. BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2065 предупреждений, заключительная инкрементальная сборка после проверки formal ReadImmediate — 0 ошибок, 1157 предупреждений). git diff --check прошёл. Тесты не создавались и не запускались. Synthetic, runtime и квалификация NotRun.

- [ ] Core Verification на входах C597 сравнить прямой STA с `var m = memory; var r = cpu.Registers; var address = r.ReadImmediate(m); var data = r.A; m[address] = data; r.ProgramCounter += 3; return 13;`. Повторить с обратным порядком объявлений, только одной ссылкой, прямым чтением A или обновлением PC через cpu.Registers и с одной прямой операцией памяти. CPU и target закрепляют входы, ожидания и HWIR pins для preview/retain/inspect. Сверить общий MemoryId, backing, владельца A и PC, отдельные storage IDs, две выборки операндов, один store 0 → 1, PC + 3, 13 циклов и одинаковые эффекты обеих схем.
- [ ] По отдельности заменить владельца, getter, formal ReadImmediate, ref, тип локала, добавить вторую ссылку на тот же объект, переприсваивание, escape либо вызов перед store. Ожидать отказ привязки до BIR. Проверить CWID023 при недоказанном владельце и FG04-PROOF-CALL при несовпадении параметра ProcessOp с получателем записи. Старый прямой STA сохраняет origin store для чтения A.

SHA-256 C598.
- CoreObjectIdentity.cs D8777666F54DB77144E5BE11F548F427740C9C115FB17D81F0FAFCF939911218
- StaSourceBinding.cs B7EE5B005B63EF404C8D2E6BBB9E795C7E94E05C88C9C31383F3FDCA9DAC2357
- StepMemoryBirProjection.cs 847DB5822BBE9A20EAAC2F60DFFABF4160FFCF68A6D310A84BE396DCCA34AA8F

## C599 · Whole CPU · Step

FG-01/02/03/15. Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C599. SourceReviewed. BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2065 предупреждений, заключительная инкрементальная сборка после проверки formal symbols — 0 ошибок, 1157 предупреждений). git diff --check прошёл. Тесты не создавались и не запускались. Synthetic, runtime и квалификация NotRun.

- [ ] Core Verification. CWINT06 `--fg03-step-source-edge` проверяет исходный вызов и отказ для `return cycles + 1;`. Для входов CPU и target с независимыми pins проверить прямой Step и `ushort pc = Registers.ProgramCounter; int cycles = ProcessOp(memory, pc);` после обеих проверок. Добавить `int result = cycles;` до либо после проверки задержки, вернуть result. Через preview/retain и inspect-cpu-window проверить единственный вызов, точный span, исходное поле PC, одинаковые эффекты STA/NOP обеих схем, включая wrap. При смене исходника ожидать новые ранние ключи.
- [ ] Проверить отказ до BIR для другого PC, ref, повторного вызова, подмены formal или memory, вычисления вместо копии, затенения interruptEnableDelay, перестановки проверок, перегрузки логических операторов и пропуска обновления задержки. Сохранить отказ для исполнения IRQ, HALT и ненулевой задержки вне нормального профиля.

SHA-256 C599.
- CoreObjectIdentity.cs F9418E06E0694D019FA26CDBB6C524D0E80D599290F463B35E5724448BDAF5B2
- StepSourceBinding.cs 1BF2948D232F18FA47AD8A80CD17A62CE099524139D78FD8D51FF4FE11DE08D9

## C600 · Whole CPU · ProcessOp

FG-02/03/04/15. Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C600. SourceReviewed. Первая сборка обнаружила три CS1061 в PinnedProcessOp, исправлено обращение к Syntax операции. BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2065 предупреждений, заключительная после проверки getter и аргумента — 0 ошибок, 1157 предупреждений). git diff --check прошёл. Тесты не создавались и не запускались. Synthetic, runtime и квалификация NotRun.

- [ ] Core Verification. Повторить CWINT06 `--fg-nop-call-edge-source-pins` и `--fg02-processop-canonical-sha` на прежней форме. Сопоставить выражение switch, блок с одним return и `byte opcode = memory[location]; return opcode switch { ... };` с теми же ветвями. Использовать независимо закреплённые CPU и target входы для preview/retain/inspect. Проверить один fetch, точный UTF-16 span индексатора в BIR и карте эффектов, прежние receiver/backing и версию памяти, A/B retirement STA и NOP, включая выборку после самозаписи. Обновить исходные pins при смене формы.
- [ ] Подставить другой локал, ref, повторное чтение, вычисляемый адрес, другой Memory, виртуальный getter, дополнительную инструкцию или предшествующую ветвь с guard. Ожидать отказ привязки ProcessOp до выдачи BIR. Подмена карты на span имени opcode должна отклоняться при сверке с проекцией.

SHA-256 C600.
- ProcessOpSourceBinding.cs B6B28337A0A48C7163EFE76CDB38422A6E207EBB100F00F751CF0C5D559C87E6
- StepSourceBinding.cs D9359677C3024B14E06AB6A82364268BDA8FD48490709B41714355620EAE70C9
- StepMemoryBirProjection.cs 5B9AD6CADBCEC0CFF411967F42C522C8E340282CD728BFF0946A8F7C187F78A0
- PinnedProcessOp.cs 009E3F2DC5AA5DA6846EFDF7024187C6B7562D2807D24A6CE9E07FCC0432B714

## C601 · Whole CPU · FU occupancy

FG-05/06. Codex Core. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C601. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2596 предупреждений). Тесты не создавались и не запускались. Synthetic, runtime, внешнее RTL-исполнение и квалификация NotRun.

- [ ] Core после C550–C554. В preview/retain-cpu-window использовать закреплённый STA/NOP с памятью latency 0 и II 2, ADD16 latency 1, II 1, занятостью form-address 5 и next-pc 12. При прочих допустимых параметрах ожидать PC issue 7 на втором экземпляре и 10 на общем экземпляре, затем сверить межинструкционные паузы из-за занятости PC. Проверить холодный inspect, инвариант ключей compare --change target и одинаковые retirement, включая последовательности STA → NOP и STA → STA. Проверить прежнюю форму с занятостью 1 и конфликтом из-за II.
- [ ] Для отдельного operand ADD16 при II памяти 2 сравнить допустимую занятость 2 с занятостью 3. Во втором случае ожидается HWV1040 до выдачи HWIR. Проверить отказ при занятости 0 или 33, подмене профиля при холодном открытии и превышении допустимой задержки результата. В EXT03 проверить паузы и один commit на STA. CPU и target закрепляют входы, ожидания и HWIR pins, Host/Linux предоставляет approved Bridge и custody.

SHA-256 C601.
- CpuWindowContracts.cs B9BB8FA9AC90CF8E7DEB0B6E5B896D401D89C827918EE1DD1066CDB8B4F22D03
- CpuWindowBusReplay.cs 1AA81BE3F3369C758D101AC04808423E4A76DAB79EB2ADE21B7C4B1599AA080D
- AdmittedStepHwirMaterializer.cs 305BB0185BFE5975E5580E7495B814A3828B8AA7C89B766DCD625E4510DF6B1F

## C602 · Whole CPU · Calendar report

FG-05/06. Codex Core CLI. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C602. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 908 предупреждений). Тесты не создавались и не запускались. Исполнение и квалификация NotRun.

- [ ] С закреплёнными входами CPU и target из C601 добавить `--include-calendar true` к `pipeline inspect-cpu-window` и `pipeline compare-cpu-window`. Сверить v2 календарь обеих схем с сертификатами, включая номера экземпляров, global enabled issue, completion, earliest reuse, зависимости и паузы. Проверить, что retirement имеет те же архитектурные циклы. Без опции ожидаются прежние v1 отчёты.
- [ ] Проверить неизвестное значение, дубликат опции, подмену pins, потерю checkpoint перед повторной проверкой и отмену при подготовке отчёта. Неполный отчёт не публикуется. Сравнить две цели с неизменным BIR и разными occupancy. Проверить C594 отдельно на закреплённых наблюдениях Host/Linux.

SHA-256 C602.
- CpuWindowInspectCommand.cs F3589B86E56EA0AEC3C6609861FA4A38B5300056F5E804F9EC5E7B94FA10A9E5
- Program.cs C90B303C2147B0F34AC51174E684573E3CF4FD49FDCBDB1DBFEF6C9F595C3A42

## C603 · Whole CPU · PC latency

FG-05/06/14. Codex Core. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C603. SourceReviewed. Первая сборка выявила обращение к Operations через профиль порта в bus replay. Исправлено чтением профиля PC из расписания. BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 6194 предупреждения). Тесты не создавались и не запускались. Synthetic, runtime, внешнее RTL-исполнение и квалификация NotRun.

- [ ] Core после C550–C554 и C601. Через preview/retain/inspect-cpu-window проверить PC ADD16 latency 2 и occupancy 2…32 с однократной выдачей и захватом после двух разрешённых фронтов. Сверить общий и раздельный экземпляры, C602 calendar, PC FFFF → 0000, прежние архитектурные 4/13 циклов, одну запись STA и равные эффекты A/B. Для NOP проверить memory latency 0 и больше 0, включая II памяти с запасом. CPU и target закрепляют входы, оба HWIR и ожидания.
- [ ] Через C594 capture/inspect-cpu-rtl с Host/Linux custody проверить остановку до захвата PC. При прежней latency 1 сравнить HWIR, календарь и pins сценария с C601. Для latency 3, occupancy меньше latency и превышения периода ожидать отказ. Для преждевременного захвата или изменённого opcode в окне выдачи и готовности ожидать отказ replay.

SHA-256 C603.
- AdmittedStepHwirMaterializer.cs 3373FE3A0622A3CB23639C6020ECFB96591EC9C84EC5C202D16DC4433FE55B34
- CpuWindowContracts.cs CC832F7AFCE2EC4E12F6386BC74ECB9C9C0D0250575B1D3E23E4AA202BB3E2DC
- CpuWindowSchedule.cs 0459EDB89F7EFFE1014AEF91AB44DDCD8019B6BCAF5488AE949D9EFAFF4231E5
- CpuWindowBusReplay.cs ACEEAD67F76CAE35E6236D060FB2FB38F61EE6BC8AB335DB2EB6BBED85B8AA0A
- CpuWindowRtlScenario.cs ACEFF4227B5100D903E9B2753B0DDD25CA73222DFC53CE9064250B76A2AA208B
- CpuWindowRtlTraceReader.cs 69D8C1B25BCDBD552F32894BB29A1E6753F69A392E69F5D7A4BB6A753DDE5D1F

## C604 · Whole CPU · STA address latency

FG-05/06/14. Codex Core. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные правки C603 и C604. SourceReviewed. Заключительная команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` завершилась с 0 ошибок и 3771 предупреждением. Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] Core после C550–C554. Preview/retain/inspect-cpu-window с памятью latency 0 и II 2, form-address latency 2 и occupancy 5, PC latency 1 или 2. Сверить выдачу адреса на слоте 5, захват на втором разрешённом фронте, запрос записи на слоте 7. На общей схеме PC issue 10 против 8 на раздельной при подходящих ресурсах. Сравнить C602 calendar, эффекты и архитектурный retirement с однотактной формой, включая PC wrap, адрес назначения равный адресу старшего операнда и самозапись.
- [ ] CPU и target закрепляют входы, HWIR pins и независимые эффекты. Через C594 с утверждённым ToolBridge и Host custody сверить удержание при остановке до захвата, затем единственную запись. Для занятoсти ниже задержки, другого selector phase или преждевременной записи ожидать отказ. Сверить неизменные pins однотактного профиля при одинаковых прежних входах и локальных ревизиях.

SHA-256 C604.
- AdmittedStepHwirMaterializer.cs B33884463304C7E6E524BE5505F00BADD6D9DF74BB2171BF08EF9C1C3B2B8BF3
- PinnedCpuWindow.cs A8F4F7F0E076052E5BAD84AA356E1A5A81EE07676475C774B8DBCF01EE78A3F2
- CpuWindowCheckpointReader.cs 2E86D8AFA7C99BEE81F06A4D0E57439DD41D545195E7ABE3033B94D1DD2BDF61
- CpuWindowBusReplay.cs 8C953AB71E28E0BF65B7ED84381375A08C02DF96360AF4ADE6FF9BC6C4CF2069
- CpuWindowContracts.cs 1E829AA2E8BC6DB68D6F06C9990DED1040797C63CA636BE2B8FF5294C4EC2014
- CpuWindowRtlScenario.cs CFAB0D6B275E0B80B0E9BDBF397B2E22C9D38342204EC420178A91F179017376
- CpuWindowRtlTraceReader.cs 3F55A86B1A779BBCD9C6EB421BEED0EF565E0A0954A41B6E7ACB7CCF0D11115C
- CpuWindowTopology.cs 14BE52FC1C778580A0AD71AA84958A12A3C2ADC0288FA72F76CFB9455F46B4AC

## C605 · Whole CPU · Operand address latency

FG-05/06/12/14. Codex Core. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные C603–C605. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3771 предупреждение в заключительной сборке). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554. Preview/retain/inspect-cpu-window с памятью latency 0 и II 3, operand ADD16 latency 2, occupancy 2, II 2, form-address occupancy 5 и достаточным периодом. Проверить выдачу адресов на слотах 1 и 4, захват перед чтениями 3 и 6. Сверить календарь C602, PC wrap, наблюдения и одинаковый retirement A/B. Для однотактных профилей сравнить прежние HWIR/RTL и календарь побайтно при неизменных входах.
- [ ] При недостаточной занятости, конкурирующем ресурсе либо нарушении фазы захвата ожидать отказ. Для memory II 2 и latency 0 использовать обновлённый профиль C616. При остановке перед каждым захватом EXT03 проверить удержание адреса и выдачу запроса на разрешённом фронте. CPU и target закрепляют входы, HWIR pins и независимые эффекты. Host/Linux предоставляет approved Bridge и custody.

SHA-256 C605.
- AdmittedStepHwirMaterializer.cs 23DEDCC67CF0896C5E9F8AF59E07840CB035F9EFE3AE92BFA9E27CA68DD35376
- PinnedCpuWindow.cs 053E165A21757557EAED5FA67D8D650868A8FCC42DA3E3108963678D05F5C2BD
- CpuWindowCheckpointReader.cs 032002C1D5A8C37FAF619A6336F80F2DDCCB84D2C8E28B98F337B4581D9913ED
- CpuWindowBusReplay.cs 7EF1AFEC8B8378669EDB881E1DB084307C60AF48FE3B8381E17831CE484A695B
- CpuWindowContracts.cs 1C2DA75FC92B50025173ECD6B33260C0D12934E63F3805CFDB1E328D799ABFA9
- CpuWindowRtlScenario.cs 903D1EEBDB51D5768C5CEB1F546D84027DDB0F18DE78C62C736BBD6ADFCD8176
- CpuWindowRtlTraceReader.cs 08DA4CA6EB4709B22298ACB6A9A8CB46AE83B27696A689BEDFC397D666FDC039
- CpuWindowSchedule.cs B5064CDA67C60654D545D5CB57FFAE72E77F11BD37393B252D6D5111E9978127
- CpuWindowTopology.cs C5FB377DA5C087233032BFF42FB6ACA557C1727AF99534E10430F304E2D42A3D

## C606 · Whole CPU · Bus response refusal

FG-04/06/12. Codex Core. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные C603–C606. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3771 предупреждение в заключительной сборке). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] Через preview/retain/inspect-cpu-window проверить обе схемы STA/NOP с memory latency 0 и больше 0. На каждом ответе C606 отдельно подаёт пропуск и подмену байта. Проверить HWIR, который неправильно фиксирует пропуск или подмену, а также принимает лишний ответ перед записью. Для штатного HWIR ожидать сохранение PC, счётчика retirement, циклов и принятых байтов, отсутствие дальнейшей записи или retirement и отказ повторного start. Запись C606 об отказе в проверяемой схеме получает HWV1041.
- [ ] Сверить остановку на краю испорченного ответа и запоздалый ответ от разрешённого фронта STA write до retirement. Для последнего случай с запоздалым ответом должен давать те же выходы, что и штатный фронт. Проверить два STA с самозаписью, затем NOP из обновлённого образа. CPU и target закрепляют входы, HWIR pins и независимые эффекты. Отдельная проверка внешней fault-трассы требует Host/Linux и нового согласованного входа EXT03.

SHA-256 C606.
- CpuWindowBusReplay.cs EACE1EE00810391313B33FDE68EE125EA3A066E66F8A4BE8D60C0750A37E2D81

## C607 · Whole CPU · RTL missing response

FG-04/06/12/14. Codex Core. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс C603–C607. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3774 предупреждения). Тесты не создавались и не запускались. Исполнение и обмен NotRun.

- [ ] CPU и target закрепляют STA/NOP и TestPlanDigest для BuildWithMissingHighResponse обеих схем, Host/Linux предоставляет approved Bridge и custody. Через CaptureRetainedCpuWindowRtlAsync и inspect-cpu-rtl сверить отказ на разрешённом фронте при отсутствии response_valid, удержание на остановке и повторный start. Повторить при latency памяти 0 и больше 0. Ожидать 0 записей, 0 retirements, bothFaultResponsesVerified=true при точном совпадении отсчётов. BothMatched относится к штатному исполнению и остаётся false для этого профиля.
- [ ] Смешать обычный и диагностический profiles пары, заменить независимые pins, изменять fault, request, write, retire, PC и ordinal в отсчётах. Ожидать отказ без подтверждения. Сверить прежние три profiles и формат capture. Внешняя квалификация отдельно.

SHA-256 C607.
- CSharpHlsCompileService.CpuWindowRtl.cs 293E7D78CD5497D0848774100F9B6B21BF19AF911673162560596722DC4AC8D0
- CpuWindowInspectCommand.cs 2333C155A7924CD43A781AA47A0E54599F891828D5CC61D7C6E6362EFA7C0089
- CpuWindowRtlScenario.cs 9D469064B56F6C2073C7136FC8BA90B8FA88E0CCA1E7197D4E21CE8EED981879
- CpuWindowRtlTraceReader.cs 15D54CEA3EA5B06E8FEA31F01FF2FF6CD89EAF313EB2D680C080642DC0099634

## C608 · FG-07/11 · Периодическое деление адреса

Core Orchestration, A12/M13/A17. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные C603–C608. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 1593 предупреждения). Тесты не создавались и не запускались. Synthetic, runtime и квалификация NotRun.

- [ ] Core Verification на штатном Full-BIR writeback (`csharp-hls produce --result-format ram-writeback-v5` с закреплёнными RAM-входами). В пределах 128 итераций и банка 16 сравнить индекс `(int)(((uint)i / 4u) >> (i & 1)) & 15` и `(index + 1) & 15`. По независимой последовательности проверить непересечение на одной итерации и ближайшие переносимые RAW/WAR/WAW, видимость записи и fallback при недоказанном периоде. Для signed ветви проверить `(((i & 31) - 16) / 3 >> (i & 1)) & 15` с отрицательными числителями и переходом через ноль.
- [ ] Подставить делитель ноль, signed −1, неизвестный делитель и индекс за глубиной. Доказательство не должно ослаблять порядок. Проверить холодный resume с прежними pins при неизменном сертификате и отказ при подмене нового сертификата. Владелец RAM/target закрепляет независимые layout, версии и ожидаемые расстояния.

SHA-256 C608.
- RamInductionAddress.PeriodicShift.cs D9AAFFB756786EA8BBDEB2C3B3B363E7E37F5D3EB315760FE1192B7C639EF88B

## C609 · Whole CPU · Physical inspection

FG-13/14. Codex Core CLI. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные C603–C609. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 910 предупреждений). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C586 EDA закрепляет raw reports и stage chains двух схем, CPU и target — исходный manifest, pins и обе цепочки. Host предоставляет custody. Прочитать `pipeline inspect-cpu-physical --stage-root <root> --manifest-sha256 <pin> --pins <absolute-json> --pins-sha256 <pin> --dedicated-physical <absolute-json> --dedicated-physical-sha256 <pin> --shared-physical <absolute-json> --shared-physical-sha256 <pin>`. Сравнить независимые area, power, setup и hold в исходных единицах, знак shared минус dedicated, ReportOnly, qualification NotRun, tapeoutReady false, rtlToMappedNetlist Unverified. Проверить чтение без запуска внешнего инструмента.
- [ ] Раздельно подменить попытку, RTL, manifest, invocation, bytes отчёта, последовательность стадий, условия и SHA файла. Повторить с повторяющимися и неизвестными полями, присланным DeterministicDigest, глубиной 33, 16385 токенами, файлом больше 256 MiB, прерыванием и изменённым checkpoint. Ожидать отказ без дельты. Регрессия прежней inspect-cpu-rtl после общего разбора ключей.

SHA-256 C609.
- CpuWindowPhysicalInspect.cs 1BA24D332C31A90C307CF21F446D92EED357DF41451A81EA55230F3C41CF9CC4
- CpuWindowInspectCommand.cs E280416D079448C73F52BBDB72011B77E0AB0A59F271945E6A8F1E3DDF245416
- Program.cs 5ED93D806F5D397BED99AA2D268D592BC65B114AAC89874DF1250FDBDD3815E3
- ProductionPipelineCommand.cs B95DF9C52ADD4B28291BAF3A5C4401E409376573F1363E09DF88665B0E50E8E4

## C610 · Whole CPU · Runtime evidence

FG-00/01/03/04/14. Codex Core. Ревизия 2841af3f584ffc382a34d6a41f9594938c3e8c46. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3788 предупреждений). Тесты не создавались и не запускались. Исполнение, захват и квалификация NotRun.

- [ ] По C550–C554, SEM1/SEM2 и закреплённому checkpoint выполнить `pipeline inspect-cpu-runtime --stage-root <absolute-directory> --manifest-sha256 <pin> --pins <absolute-json> --pins-sha256 <pin> --runtime-state <absolute-json> --runtime-state-sha256 <pin> --step-trace <absolute-json> --step-trace-sha256 <pin>`. Владелец CPU предоставляет независимые наблюдения Actual8080 в профиле STA/NOP, Host закрепляет custody и исходные pins. Сравнить wrap, self-overwrite и повторные записи одного байта. Проверить 2 и 64 завершения, суммарные T-состояния и отсутствие сырых регистров или памяти в выводе.
- [ ] Независимо менять AttemptId, RequestSha256, SnapshotSha256, состояние прерываний, идентификаторы объектов, SP, младшие биты Registers, SHA портов, порядок чтений, версию памяти и байт вне области записи. Сверить FG-CPU-WINDOW-RUNTIME-PINS/IDENTITY/CONTROL/ENTRY/RETIREMENT/COMMIT/IMAGE. Проверить файлы за границей 256 КиБ, повтор и отсутствие полей, неизвестные поля и подмену исходных байтов state при предыдущем StateSha256. Диагностическое совпадение не предоставляет права на статус Integrated.

## C611 · Whole CPU · Source and RTL

FG-00/04/12/14. Codex Core CLI. 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс C611. SourceReviewed и BuildConfirmed для той же команды Release CLI (0 ошибок, 6211 предупреждений). Исполнение и обмен NotRun. Тесты переданы в очередь.

- [ ] Добавить `--rtl-capture <absolute-json> --rtl-capture-sha256 <pin>` к C610. Host/Linux закрепляет пару C591 на одном checkpoint с отдельными invocation, approved CW-INT-14 и custody. Для штатных трёх профилей проверить повторную сверку обеих последовательностей с исходными наблюдениями, совпадение циклов и байтов и отчёт v2 CandidateOnly. Сопоставить pins обоих RTL и двух ToolInvocationSha256 с оригиналами.
- [ ] Для C607, частичной пары и единственной совпавшей схемы исключить положительный отчёт. По отдельности изменить файл trace, manifest, один отсчёт и raw transcript, снять lease перед печатью и прервать чтение. Ожидать отказ без публикации результата. Сверить отдельно прежний v1 без пары EXT03.

SHA-256 C610–C611.
- CpuWindowRuntimeEvidence.cs F21271F0E952426EBDAA42011C10D312FDE9F228709473023BD27C322A7E6876
- CpuWindowRuntimeInspect.cs 84224DCA1C975A691343DFB385C26D1E07F950AD83BB75D4AEA0BA723AA0D409
- ProductionPipelineCommand.cs EAD42C8FCFB8E315BB04DDE3ABF75811EEADB65C68EB7430AF564F1E83B78DD6
- Program.cs 1D35565542F064C727E1E06EC1D538EEBB82C993721F5A18BB6C240B2A81981D

## C612 · Whole CPU · Runtime admission

FG-00/03/04/14. Codex Core CLI. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс локальные C611–C612. SourceReviewed. Первая сборка выявила CS1061 при обращении к Step.SourceSha256. SHA исходных байтов берётся из первого проверенного кадра. Семантический SourceDigest проверяется отдельно в capture binder. Release BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 910 предупреждений). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554, C610 и C611 добавить полный комплект `--runtime-state <absolute-json> --runtime-state-sha256 <pin> --step-trace <absolute-json> --step-trace-sha256 <pin>` к `pipeline preview-cpu-window` и `pipeline retain-cpu-window`. Варианты с Artifacts пустым и явным. Проверить совпадение attempt/request/snapshot, обоих file pins, ordered reads, версии памяти и суммы T-состояний для A/B. Повторно открыть через inspect-cpu-runtime с теми же pins, затем присоединить C611. Подтвердить прежний формат v1 при отсутствии всей группы. Владелец CPU предоставляет независимые ожидания и состояния, владелец target — HWIR pins, Host закрепляет custody и lease.
- [ ] Удалить по одной опции, добавить дубликат, переставить SHA файлов, подменить StepSourceSha256 семантическим digest, испортить retirement, заменить входную память или AttemptId. При конфликте наблюдений ожидать отказ до выдачи HWIR и помещения manifest в store. Отдельно проверить отказ на подменённом запросе и несовпадении snapshot при самосогласованной паре state/trace. Сверить пустой вывод при отказе и сохранность предыдущего checkpoint.

SHA-256 C612.
- CpuWindowRuntimeInspect.cs 7AAA5FDEC3238D4FD08834413C43EBD29817A5C98175DDE086BA733A5605CCC9
- CpuWindowRetainCommand.cs CFAB0E7461FCC1DF8F7041CBE77442B8D60047514EE2E5781E0546A010672047
- Program.cs 14CC48DD3A3C21D028AAD3377E63658CACEFB6E9E313691FA5377C7E470C3272
- ProductionPipelineCommand.cs EAD42C8FCFB8E315BB04DDE3ABF75811EEADB65C68EB7430AF564F1E83B78DD6

## C613 · Whole CPU · Independent expectations

FG-00/03/04/14. Codex Core CLI/Verification. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс C611–C613. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2181 предупреждение). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554. Владелец CPU закрепляет state и step-trace C610 с независимыми SEM1/SEM2 ожиданиями. Владелец BIR предоставляет отдельный `cw.cpu-window-artifact-pins/v1` со SchemaVersion, AttemptId, RequestSha256, SnapshotSha256, StepSourceSha256 и Frames. На каждый Ordinal передать CanonicalBirSha256 и EffectMapSha256. STA требует SHA canonical checkpoint и карты, NOP — SHA fetch-only BIR и явный null для карты. Запустить `pipeline prepare-cpu-expectations --runtime-state <absolute-json> --runtime-state-sha256 <pin> --step-trace <absolute-json> --step-trace-sha256 <pin> --artifact-pins <absolute-json> --artifact-pins-sha256 <pin>`. Сравнить начальный STA, последующие выборки из обновлённого образа, wrap, self-overwrite и сумму T-состояний по независимой трассе. Проверить 2 и 64 завершения. Владелец CPU сверяет Frames и ExpectationSha256 до переноса в cpu-input. Проверить preview и retain с C612, холодное открытие и C611 с обоими target pins на одной попытке.
- [ ] Менять отдельно сырые байты, поля попытки, исходник, длину и порядок Frames, первую команду, чтения, версию памяти, final image, отдельную карту STA и карту NOP. Проверить отказы HWV1040, HWV1022, FG-CPU-WINDOW-RUNTIME-ARTIFACTS/ORDER и C610. Отдельно передать синтаксически допустимый чужой SHA BIR с обновлённым внешним SHA набора. Ожидать CandidateOnly до рассмотрения CPU и отказ preview при последующей сверке с реальными байтами. Для превышения 16 КиБ pins, дубликата опции, неизвестного поля или отмены ожидать отказ без частичного JSON. Отдельно проверить контроль происхождения файлов владельцем Host.

SHA-256 C613.
- CpuWindowRuntimeEvidence.cs CA19C8BF8216241FDE5419F9B39168FA9CD9C0E5B3817085593548C4194698F7
- CpuWindowExpectationCommand.cs 8AAB08C2C7253BDDBE6CF0623FAE6A049DC04317F34A85E337CD8B47546A1F99
- CpuWindowInspectCommand.cs 9E2A7F30A530B8578AA936C39596B6980C19EBB841149787F9B46C63C8B7AC13
- ProductionPipelineCommand.cs F3B612EEDC527D3AEBFD39B164EAFCAD53CB5478A91792A3D02F8E1E657CDFAD
- Program.cs CC7C28C1FD6E04F2FB2A0B8DA8C7D71B7392A897D336E5A5292D17542DB9E1FD

## C614 · Whole CPU · ProcessOp dispatch

FG-02/03/04/15. Codex Core Roslyn. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс C611–C614. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2067 предупреждений). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] Core Verification, после C550–C554. Повторить C600 через прежний вход и через `switch (memory[location])` с несколькими константными метками в секции, одним прямым return для STA и NOP и отдельным default. Повторить с by-value byte local. В каждой форме закрепить исходные bytes, проверить точный span indexer и вызова, receiver, одну выборку, общий BIR для A/B и одинаковые эффекты и retirement. Для A/B нужны C610/C613 и независимые pins CPU, цели и Host.
- [ ] Проверить отказ на guard и неподдержанные метки, переход goto или эффект перед return в выбранной секции, замену target/receiver, повторный fetch и старые pins после смены формы. Для switch expression проверить прежний отказ на непроверенную предшествующую ветвь.

SHA-256 C614.
- PinnedProcessOp.cs AD357F676DB9642B387779B823C477247809D0405D456B69A7B1CFB0A964FCDC
- ProcessOpSourceBinding.cs BE23760386B793D1B32E222616588C7BDFBE7BB11B5E0D131D75F22E353A12B1
- StepMemoryBirProjection.cs E56964DE4E81B2CDF33B04F17A0139E192B823913D05AB21EC08E2098EEBC761
- StepSourceBinding.cs 853DD037AB8FBC6B831FCFF40ED61D53F6AE06277434DE9BC58B3B20205BA391

## C615 · Whole CPU · Dual HWIR replay

FG-00/14. Codex Core Orchestration/CLI. HEAD dfc9ce087c6b399b889d34edaf40e30ef16c2403 плюс C615. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 6224 предупреждения). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] Core Verification, после C550–C554. Открыть в новом процессе checkpoint C610–C614 с независимыми pins. Сопоставить результаты каждой HWIR схемы с CPU state/Step trace по retirements, PC, A, циклам, последовательности bus effects и версиям образа. Повторить `pipeline inspect-cpu-runtime` с RTL capture и без него. Для прежних отчётов проверить v1/v2 layout, общий CandidateOnly статус и отсутствие обязательного RTL в режиме v1.
- [ ] Независимо подменить shared HWIR bytes/pin, shared invocation, source trace и последний digest образа. Ожидать отказ до JSON, со штатной ошибкой checkpoint для HWIR и с FG-CPU-WINDOW-RUNTIME для состояния и трассы. Handoff Host/Linux и квалификация требуют отдельных входов.
- FG-05/06, source review. При RAM latency L, interval II и operand latency 2 календарь назначает запросы на II и 2II. С требованием завершённого fetch перед low issue получается II >= L+3, и ранняя выдача high issue до low response недостижима. Изменения календаря отложены до доказанного чистого вычисления PC+1 с резервированием operand ADD16 и на NOP. Владелец Core Scheduling.

SHA-256 C615.
- CpuWindowRuntimeInspect.cs 776660E6F1A0B1203CA358297863A1FC9D7A329746277C1FBA01637278E66C35
- CpuWindowCheckpointContracts.cs 8FAA6354E21465D47B3FF9A22EE578280B7DFCD383248392FF88864181D31A18
- CpuWindowCheckpointReader.cs DF4E8EED9B4BF44451A1DA1C0DB47AE26886B5624FFCC51165F5554415268A60
- CpuWindowCheckpointStore.cs BEF556A9ED27DDB6BEC70305837F0044A0E4F36CD80F1304BAE85326D0EB24E6

## C616 · Whole CPU · Early operand address

FG-05/06/14. Codex Core Scheduling/HWIR. HEAD 379f89265a87163e57cb650929e3c8525fbb2676 плюс C616. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 559 предупреждений в заключительной сборке). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554. Preview/retain с RAM latency 0, II 2, отдельным operand ADD16 latency/occupancy/II 2, PC ADD16 latency 1, затем latency 2. Сверить общий BIR, разные pinned варианты и календарь C602. Первый STA: выборка 0, выдача operand ADD16 0 и 2, захват на enabled edges 1 и 3, запросы low/high 2 и 4. Для NOP запланировать low ADD16 без захвата адреса, включая общее завершение с PC для latency 1. Повторить с RAM latency 1 и II 3, wrap, self-modifying STA→NOP→STA и одинаковыми порядком эффектов и retirement обеих схем.
- [ ] Повторить C605 II 3 и latency 0 и прежний однотактный профиль. При прежних pins проверить идентичный checkpoint/cert, cold-open и compare. На новом профиле ожидать HWV1040 при operand occupancy или II больше RAM II, конфликте FU либо неверной latency. Подменить фазу low issue, разрешить захват на NOP, изменить сертификат или pins одной стороны. Ожидать отказ topology, replay либо checkpoint reader.
- [ ] EXT03 и HWIR replay. Удержать enable до opcode response, на low response/high issue, до каждого STA захвата и на завершении отброшенного результата NOP. Проверить отсутствие преждевременного запроса и отсутствие изменения address/retired на NOP. При неверном или пропущенном ответе ждать sticky fault без лишнего запроса и записи. Для сквозного прогона владельцы CPU и цели дают независимые pins, Host/Linux предоставляет approved Bridge и custody.

SHA-256 C616.
- AdmittedStepHwirMaterializer.cs B6068FAA86113A1AEBB9409FF0CFADE06E376BE77169ED48A80929CFB58A4A54
- PinnedCpuWindow.cs B64F1097534BE77C1190D4481807A638EAB38AFCED55B24BE5FCAB511EE5DEB5
- CpuWindowCheckpointReader.cs B934D0B3335D925614F4ECB9F17A2D84ADB94BEB645C5AFBA476E285F5086499
- CpuWindowBusReplay.cs F9E62BA2F7DA4EA5999E6F3E4BEDA33D1C9F22667C71213C427B4FFC083BCBD3
- CpuWindowContracts.cs CCFD0ECEB876B3AAD12AA8929E4C0A11E8BC056D1E0C3ADB90F22DDF9FB9390E
- CpuWindowRtlScenario.cs 264E84B5074BDD974C5B7E508DA491D1ED1215B6C9947A12B5D3761C25BBDDEB
- CpuWindowRtlTraceReader.cs 74644A8AC7CEF9C50E6AE1580164A8F6761C5FA769122A1CE5D2420F47F026A9
- CpuWindowSchedule.cs F31DF97DBDFB61F5B282890B0EA8C71D230F7EECC80F0BB12FE2C4C38BC2A370
- CpuWindowTopology.cs 32A6954C148B718098844A196F899DD6311D76A25CCBAFEF2990299D9F5AB15F

## C617 · Whole CPU · Control storage and retention report

FG-00/01/03/14. Codex Core CLI/Roslyn. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 4535 предупреждений). Предыдущая попытка завершилась CS2012 на занятом CircuitWeave.HWIR.dll, повтор после завершения csc прошёл. Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] Core Verification, после C550–C554. Сохранить исходный stdout retain-cpu-window с runtime evidence, закрепить точные байты внешним SHA и открыть тот же checkpoint с `pipeline inspect-cpu-runtime --retention-report <path> --retention-report-sha256 <pin>`. Сверить CandidateOnly v3, обе HWIR трассы, число циклов, порядок эффектов и итоговый образ. Повторить с RTL capture и без него. Без report повторить прежние v1/v2 выходы.
- [ ] Менять отдельно байты отчёта, вложенный status/schema, manifest, каждый вариант pins, attempt/request/snapshot, state/trace digest и cycles/count. Для state/trace проверить семантически одинаковые bytes с новой пробельной разметкой при старом отчёте. Некорректный pinned отчёт должен давать FG-CPU-WINDOW-RETENTION-REPORT. Одна опция из пары, дубликат, неизвестное поле и лишние bytes не дают CandidateOnly v3.
- [ ] Прежний normal Step с readonly Bus и очередью, bool auto getters или полями и Int32 field delay. Проверить обе формы ProcessOp C614 и сохранение эффектов STA/NOP. Подменить геттер с тем же текстом Step, включая C# field-backed getter, виртуальный или внешний getter, volatile/static field, хранилище delay с setter, другой receiver либо пользовательский TryDequeue. Ожидать отказ source binding FG03-CONTROL-STORAGE до выдачи BIR. Нормальный вход по-прежнему требует живые Bus/queue и независимое подтверждение состояния. Исполнение IRQ/HALT и ненулевой задержки остаётся открытым.
- Следующий независимый участок Core Scheduling FG-07/11. RamMemorySchedule.AllocateAccesses начисляет обе условные записи одному write lane как одновременные. Нужно согласовать same-phase proof RamInductionAddress.GuardsDisjoint с реальным write mux и cold reader, сохраняя эффект при совпадении адресов и порядок carried зависимостей.

SHA-256 C617.
- CpuWindowRetentionReport.cs 89F37458D384028278A250C8EFB0351AA984654D022FB2703717BEDAC51FE1CE
- CpuWindowRuntimeInspect.cs B337E7C8E63E268EDA790C26DF5AF555F0D7DACC3C3455F06C72A9A435F9B7C7
- Program.cs 07436885AC006361D849BBE2F40DF678E09B9F6D94BF91E8BB1D9564FB8D08F5
- StepControlStateBinding.cs B6B3064A8EEDFE7F941A3AB1BF1578692485B7CC0404077FE4533DF977638C2C
- StepSourceBinding.cs 66BF2D8ED4020E2AD1929F87D89D496C894F4A6B226956D91B697B479E8115E9

## C618 · FG-07/11 · Guarded RAM write lanes

FG-07/11. Codex Core RAM. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C618. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 3670 предупреждений в заключительной сборке). Первый прогон обнаружил CS0136 на имени локальной переменной, исправлено. Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] Core Verification, после C550–C554. Ввести закреплённый циклический RAM-вход с точным helper того же владельца. В одном вызове helper исполняет `if (choose) bank[i] = x; else bank[i] = y;`, чтобы TransactionHelperComposer создал две записи общей фазы под `choose` и `!choose`. Штатный вход `csharp-hls produce --result-format ram-structural-v4 --architecture ram-variants --architecture-unit v1-r1w1/v1-r1w2 --stop-after hwir` с существующими pins capture и stage store. Проверить обе ветви, один физический write lane при r1w1, отдельные логические эффекты, общий BIR и совпадающие адреса, данные, версии и память обеих схем. Повторить с разными адресами и с безопасным чтением между записями. На r1w2 ожидать прежний plan/HWIR.
- [ ] Проверить неподтверждённое исключение, пересекающиеся условия, различие только адресов и Array.Copy с пересекающимися guards. На недостижимой ёмкости ожидать atomicWriteLanesExceeded, а при доступном большем числе lanes сверить последнее активное обновление и переход итерации. Подменить guard, порядок, lane или цикл в сохранённом плане. Ожидать отказ пересчёта по pinned BIR даже при обновлении внешнего SHA недоверенного плана.
- [ ] Холодное открытие из stage store через ram-compilation-v2, полная проверка scheduled mux и RAW/WAR/WAW обоих вариантов. Опубликованный структурный пакет без BIR должен дать FG11-WRITE-LANE-PROOF для общего write lane. Для исполнения RTL нужны независимые ожидания владельца задачи, pins цели и утверждённые Linux/EDA.

SHA-256 C618.
- IRamTransactionState.cs D5BD0BF557777CD0B41580CAD1736C98FDCDBC733F174E3098E5E28141F82623
- RamMemorySchedule.cs 8D31028EC55FE166AC39A802FEB7A744FB812C04B30DCE800655B7B567790431
- BehavioralStateSnapshotTransitionInterpreter.Transaction.cs 739FBC3B08A6ACC252E38101F954B2C704A403E8750B6162AA157BBE32047863
- RamAllocationPlanner.cs 98363403A54676190C008AD24E72BAB1C11EA35919A0C41236291FDE2C292253
- RamScheduleProjection.cs A6646E1DD0AD10E6A964AE9946D452095A3106C4B77C8A3A3BC0A501DE3A9C4F
- TransactionBlockOrder.cs F3644C19D55974D0EB828D40567DF68DFFC4EC377C4862C6DCB432041650120B
- TransactionFsmMaterializer.cs 2DC8CEF0495D71AA738F12757B44397C5347E14D7D2B640365556B46B2988266
- RamExecutionState.cs 3D4DED3832BC25EC66031564FFD459D8243D70BB760D9D339F17F8ED32BB6BAA
- RamExploration.cs DD3BDE680812353BB338FE2388663D54CF0FB56A41BA49F2EE6224F9014C651E
- RamGuardExclusion.cs 2A69E4678338D7B8B9B8910E97A7079EF7A33FF727713F797002D91B687C0DE3

## C619 · Whole CPU · Overlapped PC

FG-05/06/12/14. Codex Core Scheduling/HWIR. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C619. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 2778 предупреждений в заключительной сборке). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554. Preview/retain с теми же C# и BIR и разными target pins. Для OverlapNextPc=true выбрать RAM latency 0/II 2, общий ADD16 pool ёмкостью 2 и II 1, form address latency 1/occupancy 3, PC latency 2/occupancy 2. Сверить dedicated issue PC 5, временный capture одновременно с store 6, retire 7. Shared issue PC 8, retire 10. У обеих схем проверить одинаковые bus effects, PC, циклы ISA, retirement и версии образа. Повторить с C602 calendar, холодным чтением и compare target. Старая конфигурация без флага сохраняет ранние ключи и прежний serial календарь.
- [ ] Для нового профиля проверить отказ при одном lane, отсутствии фактического overlap, неполной занятости, подмене edges fetch→PC/store→retire или capture phase, чужих HWIR pins. Остановить обе схемы на store, на ответе high и на retirement. На dedicated удержать next_pc на отключённом фронте store, затем на принятии store проверить только временное обновление, на следующем enabled edge ровно один retirement. Проверить self-overwrite и fault до принятия записи.
- [ ] C616 correction. При раннем вычислении операнда STA и NOP проверить offset 1 на обоих фронтах. Захват адреса и выдача команды RAM допускаются только для STA. Старые HWIR pins для раннего C616 отклоняются. Повторить preview и получить новые независимые pins обеих схем для retain. Контракт Host и Linux/EDA требует отдельных подтверждений.

SHA-256 C619.
- StepStaScheduleContract.cs 21F73AF083CCB1B5E0BDADF5D6033D2E3305ECAD8AA6EC199A29F64BAB94A106
- CpuWindowBusReplay.cs F851597CDAD5C28B64539E9BEB503AC172228ADD67D1747845D6844C6D4900E2
- CpuWindowRtlScenario.cs 5870A3C8C9132436D3303E8DC493C048807E6D65B9CB729C800C711E6D74AE0F
- CpuWindowRtlTraceReader.cs E8656C0258ABEB8A723D456FCB89588379951DEFE39F88A3AE1AD73FDEACAB02
- CpuWindowTopology.cs 27FA684AA77B39A2E067922AFAAC40A6912F51B56B186A9500A7BD835DD867FB
- AdmittedStepHwirMaterializer.cs AAA80B66E5868D63DEF5DAF5D9E498750EC35067D4D3B270FDE45E0C0E520F18
- PinnedCpuWindow.cs DFBC682B16AD62F9AD5824C6A9859EDE338FBC9AAD5CADDAAB482275072BA812
- PinnedStepSchedule.cs BADCE90203A9CCEAB52864FC736388239E71AEEB16B10D511A976843091E151C
- CpuWindowCheckpointReader.cs 89664BAD931DD2F7842C1B97A036FD2EF36257B80728BD18934ACFDF0D8D7F52

## C620 · Whole CPU · RTL plan preparation

FG-00/12/14. Codex Core CLI/Verification. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C620. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 910 предупреждений). Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554. Холодное открытие закреплённого C619 checkpoint через `pipeline prepare-cpu-rtl` с каждым из start-only, first-write, all-boundaries, missing-high-response. Для обеих схем проверить SHA канонических ASCII JSON plans и clock contract, invocation/HWIR/RTL pins, исходник, общее ожидание, top cw_cpu_window, число векторов и разные календари. Сверить детерминированность байтов и CandidateOnly workflow со статусом ReviewOnly/PreviewOnly, без запуска инструментов и нового checkpoint.
- [ ] Host отдельно утверждает точные план, тактирование и Icarus pins для двух Linux рабочих каталогов. Передать утверждённые значения как ExternalSimulationRequest в CompareRetainedCpuWindowRtlFromCheckpointAsync или CaptureRetainedCpuWindowRtlAsync. Проверить совпадение обоих сценариев, custody, потом импорт через inspect-cpu-rtl и C617 runtime. Для missing-high-response сверять fault trace до записи с нулём retirements.
- [ ] Ожидать отказ без частичного JSON при неизвестном профиле, дубликате опции, неверном manifest/pins/HWIR или превышении лимита. После подготовки подменить отдельно clock digest, plan digest, профиль одной схемы, source SHA и RTL SHA. Ожидать отклонение на штатном Host/inspect вызове до принятия наблюдения. Проверить, что подготовленные хеши требуют независимого утверждения и не заменяют одобренные pins.

SHA-256 C620.
- CSharpHlsCompileService.CpuWindowRtl.cs ED1DC83105B3AB87EF6E7BD37BE228EDDAE4DDFE5FD0FA5CE417B783E36E806B
- CpuWindowRtlPreparation.cs DD5E457CD27D5173A32FCE93F989281A6739F4592423BA295EADDCA3FF4F7690
- CpuWindowRtlProfiles.cs 8115692A4557B79A1E4C7E2EB1958E2C7B2E82765AC15134CBCB985EA6091ECC
- CpuWindowInspectCommand.cs DF901BD84183C040D3F657A6064EFC80A051C3389016F446E7AF8284E99B57E1
- ProductionPipelineCommand.cs 7F5BBC80E98F5451AF1AE023F5E3324B9431A95BE2CC25D556FA7F92B5DE2359
- Program.cs DF225B34D9E0F1FD47B51AE9D2DAC2589C4BE64B88AEA25E2EBBD65CC44EE6FC

## C621 · CPU · Typed CMA preview

FG-01/02/03/04/15. Codex Core CLI/Roslyn. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C621. SourceReviewed и BuildConfirmed для `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 ошибок, 1168 предупреждений в заключительной сборке). Первичный CS0246 исправлен. Тесты не создавались и не запускались. Исполнение, обмен и квалификация NotRun.

- [ ] После C550–C554. Независимый владелец CPU предоставляет capture с обычным Step, исходным CMA и закреплёнными точными методами. `pipeline preview-cpu-cma --request <path> --request-sha256 <pin> --cpu-input <path> --cpu-input-sha256 <pin>`: CPU input содержит Step, ProcessOp, Cma bindings, Initial state/image, Expected Step, опциональный CanonicalBirSha256. Проверить 2F, A=00/FF/80, PC=FFFF, один read, ноль writes, 4 цикла, сохранение остальных полей, две версии состояния и canonical BIR v3 с проверкой codec и generic snapshot evaluation. Повторить с независимо закреплённым BIR pin.
- [ ] Подменить guard, getter/indexer, receiver, backing, A/PC symbol, checked cast/PC update, source/compilation pin, opcode, initial/result digest, ожидаемые поля или BIR pin. Ожидать отказ source proof либо FG-CPU-CMA-PREVIEW до отчёта. Отдельно повторить C614/C617 для прежнего STA/NOP.
- CMA не включена в Whole CPU HWIR, RTL и окно retirement. Следующий владелец Core Scheduling связывает carry A и новую ветвь с BIR и обеими схемами после независимого подтверждения CPU. Actual8080 используется только в границах SEM1/SEM2, новый preview не подтверждает SEM.

SHA-256 C621.
- CSharpHlsCompileService.CpuCma.cs 244D23D0A6B788B808562568F67FCB1887DB3F8B431CC2B82821DCA89DC2226B
- CSharpHlsCompileService.CpuWindowCapture.cs 14FBCA7A765627D8A8FFB2CE597E83C49FCF04A16A1AF652BAC95D29D3F63444
- CpuCmaPreviewCommand.cs FC1FFA08BCB4FB2A87096A9D31FC2E22E659604ED997BADC9BAEA70AE45D8460
- ProductionPipelineCommand.cs 4F477C9BA845FAA1AA2B15DA691D63D1D5DCBB04B56D2E06B087AA644CC234A6
- Program.cs 983A085DA2BBB5B738F8AA07007519E8A71565DC888299CEEAD95410DCB06C72
- CmaSourceBinding.cs 466213D20D61578213C00236A561D2DAFA6639E4EA18703DF97904B84A834702
- CmaStepBir.cs 701D93F5DA34F25F9F20291C363FE99CD8E0204B91218388F3E94EA7A7BB9331
- PinnedCmaStep.cs 893D7F6EE557CB7211D11DAAA3F49A897BA420736C09E5375FC4426350F1E704
- ProcessOpSourceBinding.cs B331012198D4AFDC6FE7E448D1A51FC204A79AE0C01C02A6B625BD897E7453E3
- BehavioralStateTransitionEventProjector.cs F0D7AB4C3EA8383F40AF32D871FC43AC517FCF0F650BE81092DF61D5FCA27805
- BehavioralStateSnapshotTransitionInterpreter.cs 8C4497409E0E51C2A854010AAACDDF7D60D3DD012FB8CB76E1E001EDAED57E27
- BehavioralStateSnapshotCommitter.cs 6DDBCD9828FDE458E3325AC1CC976B4F564288470B47A564C09BC811A180A335


## C622 · CPU · Mixed window preview

Core, HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс локальные C617–C622. SourceReviewed, Release BuildConfirmed. Выполнена сборка dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q, 0 ошибок, 2111 предупреждений. Первый CS0246 исправлен. Runtime, RTL, PPA и qualification NotRun.

- [ ] CPU/SEM. Передать закреплённый request и cpu-input в pipeline preview-cpu-mixed. Проверить PreviewOnly и cw.cpu-mixed-preview/v1 на 2…64 кадрах STA/NOP/CMA, включая CMA → STA с изменённым A, перенос PC через FFFF и чтение после записи. Сверить независимые Before/After, чтения, запись, циклы, SHA образов и при наличии CanonicalBirSha256.
- [ ] Core. Проверить отказ FG-CPU-MIXED-PREVIEW на несовпавших состояниях, эффектах, образах, BIR pins, недопустимой длине и подмене request. Проверить отказ FG03-MIXED-CPU при неподдержанном opcode и FG03-CMA-SOURCE при подмене тела CMA или storage. Сохранить отказ при другой Compilation.
- [ ] Core Scheduling/target и Host. Для смешанного HWIR/RTL нужны перенос A через расписание, целевые FU/порты и pins, независимые ожидания SEM и custody Host. Существующая пара STA/NOP остаётся CandidateOnly.

SHA-256 C622
- src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedMixedCpuWindow.cs D9A350574E08310044086856AADB0DEA7921965543138BFED70B554EB11A88F1
- src/CircuitWeave.Cli/CSharpHlsCompileService.CpuMixed.cs 47121492B602C350B678A351B8BB946ED8487E2141B64BC8F63F2FBDED737D65
- src/CircuitWeave.Cli/CpuMixedPreviewCommand.cs 9D749F4BC4995B5703250C9CBFE2DF1291EB4C60F2DA8A8D028B7F4D16C9C02D
- src/CircuitWeave.Frontend.Roslyn/Behavioral/CmaSourceBinding.cs A7079604FB40137368A34B427D6CB96CABF88E641F4F17F51E346C4C81BCDB71
- src/CircuitWeave.Frontend.Roslyn/Behavioral/CmaStepBir.cs 701D93F5DA34F25F9F20291C363FE99CD8E0204B91218388F3E94EA7A7BB9331
- src/CircuitWeave.Cli/ProductionPipelineCommand.cs E24C4FD84146A43E3FB644095E11FF8E5108E069F8E305C749BD85D63158CC17
- src/CircuitWeave.Cli/Program.cs 40578E14073F59C592D91323EA351899FBADCF3D24EEEE75C1FB28097E481E13

## C623 · Whole CPU · CMA calendar and replay

FG-03/04/05/06/15. Core Roslyn and Verification. HEAD 89c129a0e31b3f93640a57da5a307a76ee474f37 plus local C623. SourceReviewed and BuildConfirmed for the calendar, HWIR materializer, bus replay and typed BIR replay with `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` (0 errors, 2112 warnings). Fixed initial compile errors in the new cold BIR pattern. Tests, runtime and qualification NotRun.

- Compare pinned STA → CMA → STA → NOP with independent normal-entry state. Verify A holds until CMA retires, then the second STA writes the complemented byte. Both variants must share the same semantic expectation digest and BIR pins, and validate their own schedules.
- Exercise complement latency 1/2, extended occupancy/II, disabled edges and a missing or wrong opcode response. Verify PC and A commit together once, and no store is issued by CMA. Substitute CMA BIR bytes, A continuity, or complement profile and require a typed refusal.
- Repeat the earlier STA/NOP pair with exact legacy expectation digest and port profile. Complete C550–C554 in queue before extending the physical verification claims.
- Core still needs to connect source admission, topology, checkpoint and EXT03 to this profile. External execution still requires independent CPU expectations, target pins, Host custody and approved Linux tools.

C623 preview integration. The later Release CLI build with source admission, topology, and `pipeline preview-cpu-window` wiring passed (0 errors, 2114 warnings). Pass an exact `Cma` binding, `Target.CmaComplement`, and independently pinned mixed frames; the command checks both materialized HWIR variants against the same expectation digest. The mixed retention entry returns `FG-CPU-WINDOW-CAPTURE` pending checkpoint reader support. Addressed executions are NotRun.

Final BuildConfirmed slice (SHA-256, after CMA/STA backing check).
- src/CircuitWeave.Cli/CSharpHlsCompileService.CpuWindowCapture.cs D27E1632CE3E89863B46621C9532F5B99226A706B718BA13AF52E10A7E91B43D
- src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindow.cs F689CBEB79E809CFC503BCE69DA7AB1E72810C7ADE7F7BD962B6CE6A99A3FAB5
- src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindowArtifacts.cs C2BCDEBC3CDE1FCA5E7C1A6ED883BADA605818C1A0499491074B17DDB5BD6631
- src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedCpuWindowReplay.cs 579186DD933BCFC1212DB2EBC159705F997AE189533C799B872728500923D749
- src/CircuitWeave.Frontend.Roslyn/Behavioral/CmaStepBir.cs 1E9A33A3B88EB4F7E63578FBB2FF4F81FDD79F1FAAF91748A3A652396A0A26DA
- src/CircuitWeave.Frontend.Roslyn/Behavioral/AdmittedStepHwirMaterializer.cs 1D8C318F6BA715111B085349624753C9BAC2AEBF4937B05D3568ADF48E5A7537
- src/CircuitWeave.Verification/IndependentLadder/CpuWindowContracts.cs CD98725D2A0682CA915484D34564898A9458C9B58986D64C54AA6D16C1E0A650
- src/CircuitWeave.Verification/IndependentLadder/CpuWindowSchedule.cs 12499EFECE2FFFEE09A29F655F47E96D0207A3CE92A60710E403A0E8B0DBA758
- src/CircuitWeave.Verification/IndependentLadder/CpuWindowBusReplay.cs B08208F76DE72FC55148F6162CB9508CFEC9A6B81F3FC73E61EF1A664EEF8F70
- src/CircuitWeave.Verification/IndependentLadder/CpuWindowRuntimeEvidence.cs 96F380592C8F994BAA935F7283989AF852BC4785463CDC30A1EBD9C6BCE49946
- src/CircuitWeave.Verification/IndependentLadder/CpuWindowTopology.cs F6429FFDD92F12C94D2FA688AE5D6559A190AEC449BA5063EC59BC509F2E7440

## C624 · Whole CPU · Mixed checkpoint and EXT03

FG-00/03/05/06/12/13/14 · T35/RW53. Редактор Codex Core. Аудит 3185a6e66c08af981e9c48da39f7f8df5ad98e54 указывал на отказ mixed retain после preview. На Core 1a29fc77befe9542d190e833a6a545c1377841fe, tree c449a361ef82ffcec81d19970749f62504859113, оба запрета в CSharpHlsCompileService.CpuWindow{,Capture}.cs подтверждены по коду. [Матрица §7.19](roadmap/CWFunctionalGapPlan/matrix.md) · [Фаза 03](roadmap/CWFunctionalGapPlan/03-cpu-schedule.md#c624-смешанный-checkpoint-и-rtl) · [Передача](roadmap/RepairPlan/handoff-core-hb.md).

Локальный diff Core src, 9 файлов +146/−86, PowerShell `git diff -- src | git hash-object --stdin` = 29cd686a4ac5121dab7287bc2e45a1ad25f0e919. SourceReviewed. CpuWindowCheckpointCodec/Reader используют v2 только с CMA и сверяют профиль A/B. CpuWindowTopology проверяет однобитный selector PC и отдельные fault/retire каждой схемы. CpuWindowRtlScenario, IcarusVectorSimulationProvider, CocotbScenarioDriver и CpuWindowRtlTraceReader согласуют 21/23 порта, 116/132 выходных бита и порядок имён Ordinal. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` BuildConfirmed (reader 6275 предупреждений, итог 3850, 0 ошибок). `git diff --check` прошёл. Тесты не создавались и не запускались. Исполнение, перезапуск, Linux/EDA, Studio, runtime и квалификация NotRun.

**Blocked до смешанного preview.** ClockedStaReplay.RequireSemVector закрепляет полные вход и выход первого STA. Во всех трёх [SEM1/SEM2](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md) следующие байты нулевые. Добавление 2Fh меняет SHA и даёт HWV1022 на пути PinnedCpuWindowArtifacts либо PinnedCpuWindow. Владелец CPU передаёт независимые образы до/после первого STA с SHA, начальное состояние, raw source pins и покадровый эталон. Core сверяет и добавляет согласованные pins, сохраняя прежний отказ для неизвестных образов.

- [ ] Core + CPU, NotRun. Для прежнего STA/NOP и после допуска нового вектора выполнить `pipeline preview-cpu-window --request <request> --request-sha256 <sha> --cpu-input <input> --cpu-input-sha256 <sha>`. Явный BIR и Artifacts=[] должны совпасть. Проверить 2 и 64 кадра, STA → CMA → STA → NOP, две CMA и wrap PC. Ожидать A=5Ah → A5h на CMA, запись A5h следующим STA один раз, 13/4/13/4 архитектурных циклов независимо от enabled edges. Владелец цели закрепляет Target.CmaComplement (cma.complement, latency 1/2, occupancy ≥ latency, отдельная FU capacity 1), ADD16 2→1, II, clock, память и отдельные HWIR/RTL SHA. Общие attempt, source, ordered BIR/map, expectation.
- [ ] Core, NotRun. `pipeline retain-cpu-window` с теми же параметрами, утверждёнными HWIR pins и --stage-root <root>. В новом процессе `pipeline inspect-cpu-window --stage-root <root> --manifest-sha256 <manifest> --pins <pins> --pins-sha256 <sha>`. Проверить старые v1 байты, v2 replay PC/A, image versions и одинаковые эффекты A/B. По одному менять opcode, A, BIR, target, сертификат, версию, manifest, attempt, request/snapshot, HWIR/RTL pins. Ожидать отказ без публикации.
- [ ] Host/Linux + Core, NotRun. `pipeline prepare-cpu-rtl` с аргументами inspect и --profile all-boundaries, отдельно start-only, first-write, missing-high-response. Для двух точных RTL получить независимые EXT03 observations с одинаковыми Icarus/vvp pins, согласованным профилем, отдельными plan/clock SHA и Host lease. `pipeline inspect-cpu-rtl` с аргументами inspect и --rtl-capture <capture> --rtl-capture-sha256 <sha>. Сверить удержание A и next_accumulator, захват до retirement, совместный PC/A commit, зарегистрированный write_data, отсутствие повторного store. Отказ на stale/wrong sample, другой профиль, tool или port width. Missing high response должен дать sticky fault без записи. Физические отчёты отдельно через inspect-cpu-physical (ReportOnly), нужны сопоставимые corner/constraints и RTL→netlist→report.

### C593 · RW-47/T28 · повторная сверка при C624

SourceReviewed на том же HEAD. Гипотеза аудита 3185a6e о смешении ранних и физических ключей для частоты/FU не подтверждается в CpuWindowCheckpointStore.BuildGraph. PinnedRoslynCandidateInputs.ComputeInputsDigest учитывает source, metadata, compiler options и toolchain. PinnedCpuWindow включает digest в binding. Semantic зависит от snapshot/binding, Bir дополнительно от attempt/image/expectation и покадровых pins. Отдельный переиспользуемый BIR без oracle остаётся задачей. Потребитель CpuWindowInspectCommand.Compare сравнивает открытые графы и печатает digest/dependencies. Смена toolchain может изменить ранние входы.

- [ ] Core/Host, NotRun. Нужны baseline и независимо закреплённые повторные checkpoint из [C593](#c593--whole-cpu--rw-47--t28). `pipeline compare-cpu-window` с аргументами inspect и --baseline-manifest-sha256 <sha> --baseline-pins <file> --baseline-pins-sha256 <sha> --change target. По отдельности менять период и FU budget при неизменных ранних входах, требовать равных Semantic/Bir и изменения Architecture/Schedule/Hwir/Rtl. Затем три отдельных --change compilation для source, metadata reference и options с обновлёнными pins, требовать новых Semantic/Bir. Сохранить фактические ключи, cold-open и отказ при stale pins. Измерений пока нет.

## T29/RW48 · Live Cpu.Step STA/NOP

FG-01…06/15. Codex Core. HEAD 1a29fc77befe9542d190e833a6a545c1377841fe, tree c449a361ef82ffcec81d19970749f62504859113. Поверх локального C624. SourceReviewed. Actual8080 ограничен существующими SEM1/SEM2, первый STA и следующий NOP. Путь CpuWindowRetainCommand → PreviewCapturedLiveCpuStep → ExtractLiveCpuStep → AdmittedStepHwirMaterializer → ClockedStateEvaluator → LiveCpuStepReplay. Результат PreviewOnly.

- [ ] Core + CPU, NotRun. `pipeline preview-cpu-step --request <file> --request-sha256 <sha> --cpu-input <file> --cpu-input-sha256 <sha>` с закреплёнными request/snapshot, исходниками Step/ProcessOp/STA/NOP одной Compilation, ordered BIR/map, образом 65536 байт и независимым expectation SHA. 2–64 кадра включают обе ветви. Серийная цель без отдельного OperandAddress и OverlapNextPc. Указать pin посвящённого HWIR при повторе. Сравнить ordered reads, один STA store, отсутствие NOP store, PC, A, 13/4 ISA cycles и полный SHA памяти. Проверить basic, wrap и self-overwrite из SEM1/SEM2, explicit и derived BIR, неверный snapshot/BIR/HWIR pin и профиль с CMA.
- [ ] Core Verification, NotRun. После source admission на одном сохранённом HWIR подать синтетические данные шины: сначала NOP вместо STA, затем STA с другим little-endian адресом, затем повторный start после паузы. Эти данные проверяют контроллер после admission и не расширяют список Actual8080 SEM vectors. Ожидать разветвление по прочитанному opcode, адрес из фактических low/high, A из регистра и строго один эффект на enabled edge. Replay должен наблюдать слоты fetch → low → high → store в этом порядке и retirement ровно на сертифицированном фронте. Сдвинуть один слот или фронт retirement на один такт, сохранив конечные эффекты, и ожидать отказ replay. Неверный opcode, пропущенный или несвоевременный response до store дают sticky fault с подавлением записи/retirement. Проверить hold на disabled edge, отсутствие старта в cooldown и сохранение порядка после повторного старта.
- [ ] Core Scheduling, NotRun. Проверить память с допустимой задержкой и несколькими II, удержание bus на паузе, освобождение FU и границы cooldown. Для прежнего preview-cpu-window проверить прежний HWIR pin и отказ на подменённый байт ответа.

T29/RW48. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q` завершилась с 0 ошибок и 561 предупреждением на финальном diff. Файл LiveCpuStepReplay.cs имеет Git blob b36ab72028a6d3ef8fb8370cb66a46cd23eca567. `git diff --check` прошёл. Тесты не создавались и не запускались.

### T29/RW48 · сверка входов и ветвей

Codex Core, HEAD 1a29fc77befe9542d190e833a6a545c1377841fe с локальными C624/T29. SourceReviewed, адресный запуск NotRun. Поиск через rg --files -uu и rg -il -uu по файлам данных Core, HybridCPU Compilers и Studio с исключением WinUI. Каталог CWLEGACY/currentSave в этом checkout отсутствует. Get-FileHash для Cpu.cs, Ops.cs, Registers.cs, Memory.cs и Utils.cs в Studio samples/Actual8080/source/emu8080.Core совпал с [SEM1/SEM2](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md). Среди 162 snapshot-request.json Actual8080 четыре local-snapshot-request/v1 и 158 v2. Actual8080CycleV1/evidence/actual8080-cycle-v1-request.json имеет SHA a24ec389b040c4eec72076b32c8cb063bda91130d7e527b8b44f4fd56632437e и корень ClockedCpuExecute.Tick, профиль hwp-packed-transition-v1. BindCpuCaptureSources отклоняет packed transition через FG-CPU-WINDOW-CAPTURE-REQUEST. Найденные memory-bir.json в sem2-2304b5c и sem2-df4edbc относятся к MemoryFixture. Полный комплект CPU и согласованный target не найдены.

Проверено по Ops.cs, AdmittedStepHwirMaterializer и LiveCpuStepReplay. Replay отдельно сопоставляет наблюдаемые слоты fetch, low, high и store, затем сверяет retirement с точным сертифицированным фронтом. Для основного SEM1 ожидается fetch 0100h=32h, low 10h, high 20h, одна запись 2010h=5Ah, PC 0103h и 13 циклов. При удерживаемом start следующий fetch разрешён после gap=max(II ресурсов, occupancy операций). При 0103h=00h ожидается PC 0104h, A=5Ah, 4 цикла, без новой записи. На disabled edge регистры удерживаются. Проверка response_valid действует при активной фазе до слота принятия store. Пропущенный или внеочередной ответ в этом интервале и неподдержанный fetch ставят sticky fault и подавляют запись и retirement. Допустимый изменённый байт операнда участвует в вычислении адреса. Расхождение с эталоном выявляет replay по эффектам. Штатный Observe подаёт только своевременные ответы, поэтому отрицательная инъекция требует отдельного runner из очереди выше.

Blocked. CPU/Host capture передаёт обычный CSharpHlsRequest с точным Cpu.Step, companion, request/snapshot SHA и CpuWindowCapturedInput с внешним SHA, одной попыткой, bindings, 64 KiB, двумя или более кадрами, независимыми BIR/map/expectation pins. Владелец цели предоставляет CpuWindowTarget с memory 1R/1W, handshake, read latency 0…30, write latency и MaximumWaitCycles 0, II от read latency + 2 до 32, ClockDomain, PeriodPicoseconds, MemoryDelayPicoseconds и профилями sta.form-address и step.next-pc с ресурсами, capacity, occupancy, II и latency 1/2. OverlapNextPc=false, OperandAddress и CmaComplement отсутствуют.

### T29/RW48 · operand ADD16 и отказ при ответе

Core 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. Production diff в PinnedCpuWindow, AdmittedStepHwirMaterializer и LiveCpuStepReplay имеет Git hash f175bc35fd295d41ba7b1bcdcdcfb716de8cbab9. SourceReviewed. Дополнение к сценарию выше предусматривает необязательный OperandAddress. Для сертификата требуются отдельная линия ADD16 и выдача после готовности предыдущего ответа.

- [ ] Core Scheduling, NotRun. После C550–C554 выполнить preview-cpu-step с прежним вариантом без OperandAddress и с отдельной линией. Для latency памяти 0 и II 3, latency ADD16 2 и occupancy/II 3 ожидать issue 1/4 и чтения 3/6. Повторить с latency ADD16 1. Сверить общие BIR/effect pins, разный HWIR, одинаковые PC/A и эффекты. Отказать при latency 2 и II памяти 2, если первый issue окажется до готовности opcode. Отдельно отклонить конфликт occupancy или capacity.
- [ ] Core Verification, NotRun. В адресном preview проверить встроенные отрицательные ветви replay. На копии состояния пропустить ожидаемый ответ, подать FFh на fetch и лишний ответ перед store. Сверить отсутствие записи, PC/A/retirement hold, sticky fault на повторном start и сохранение состояния при disabled edge. Основной STA/NOP replay должен дойти до retirement на исходных ответах. Для внешнего RTL эти инъекции требуют отдельного независимого захвата.

Release CLI BuildConfirmed. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q завершилась с 0 ошибок и 3850 предупреждениями после исправления синтаксиса промежуточного diff. Тесты и адресное исполнение NotRun.

## T19 · ROM · power-of-two stride

FG-07/10/14 · M05/§7.04 · продолжение C418–C423. Редактор Codex Core. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. Production diff RomDecisionPlan.cs и RomHwirExpansion.cs имеет Git hash ba132e93cf35962607d0e171fd4e19878f60a3ac. SourceReviewed и BuildConfirmed. `dotnet build src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj -c Release --no-restore -v:q` завершилась с 0 ошибок и 71 предупреждением. Адресные тесты, RTL и PPA NotRun.

- [ ] Core Backend, NotRun, Synthetic. Через ScalarCirctMlirLowerer и HierarchicalCirctMlirLowerer подать HWIR ROM из 16 восьмибитных слов `(240 + 4*i) mod 256`, адрес 5 бит. Сверить все 32 адреса с прямым чтением массива, в том числе wrap 252 → 0 по данным и нулевой ответ с адреса 16. Для знакового адреса 5 бит проверить отрицательные индексы как старшие битовые представления, для знакового результата сравнить биты и signed value.
- [ ] Core Backend, NotRun, Synthetic. Изменить последнее слово и ожидать переход к прежнему дереву. Для плотного полного адресного домена проверить отсутствие лишнего guard, для wide адреса сохранить guard до trunc. Сверить сколько узлов фактически добавил вариант, включая константу и операцию масштабирования, проверить предельный бюджет и отказ на узел сверх него. При равной стоимости сохраняется прежний кандидат. Два одинаковых чтения должны сохранять общий producer. Сравнить RTL после утверждённого CIRCT и отдельно измерить физическую стоимость.

## FG-09 · Elastic ready/valid replay

Редактор Codex Core Orchestration. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. На входе локальные T29 и T19. Git blobs рабочей версии FixedPipelineElastic.cs 52b0b2de73585e220fbd3a81e18433afaa2f2426 и ElasticTransferReplay.cs ca2ee3426b255034baa65242c860a6a53f2b0347.

- [ ] Core Verification + владелец kernel, NotRun. Получить из HardwareCompiler.LowerElasticAsync / LowerBufferedElasticAsync или из RetainElasticAsync / OpenElasticAsync выданный Candidate.HandshakePlan. Для одного точного invocation и wrapper SHA передать в HandshakePlan.ReplayTransfers независимые пары ожидаемых input/output tuple и захват сигналов перед фронтами. Порядок полей следует Ports, биты передаются MSB-first. Для 0, 1 и 16 выходных ступеней проверить начальный reset, пустые такты, full, одновременные приём и выдачу, stall с неизменным payload, reset в занятом состоянии и последующее опустошение. Сверить принятые, завершённые и сброшенные элементы. Во время reset ожидать in_ready=0 и out_valid=0. Владелец kernel передаёт независимые ожидаемые tuple, включая выходы для входов, которые позже сбрасываются. Владелец capture закрепляет происхождение трассы из точного wrapper и core RTL.
- [ ] Core Verification, NotRun. Подменить invocation, wrapper SHA, ширину поля, ready/valid при stall, порядок и payload, убрать хвост трассы при оставшихся элементах. Отдельно изменить вход при удерживаемом in_valid и in_ready=0. Ожидать InvalidDataException. Входы и выходы на reset и invalid bubbles не участвуют в сравнении payload. Для холодного чтения получить новый HandshakePlan из выданной попытки и закрепить соответствующий invocation. Повторяется модель протокола, EDA и происхождение наблюдения проверяются отдельно.

Release CLI BuildConfirmed. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q завершилась с 0 ошибок и 2119 предупреждениями. git diff --check прошёл.

### FG-09 · импорт наблюдений после холодного открытия

Редактор Codex Core. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. На входе локальные T29/T19 и FG-09 ReplayTransfers. Штатный SDK сохраняет исходный invocation из проверенного sidecar в выданном ElasticStageResult. ReplayRetainedTransfers проверяет принадлежность кандидатного результата выданному checkpoint и затем сравнивает наблюдения с исходным invocation и wrapper SHA.

- [ ] Core CLI + владелец RTL capture, NotRun. Выдать elastic-v2 через csharp-hls produce с закреплёнными request/schedule, --architecture fixed, --elastic-module, --elastic-stages, --stop-after rtl, --clocked-rtl CandidateOnly и --stage-store. В новом процессе с теми же входами добавить --resume-elastic <checkpoint-sha> --elastic-trace <absolute-json> --elastic-trace-sha256 <raw-sha>. JSON ElasticTransferInputs использует camelCase. Положительный вход включает исходный invocation и wrapper SHA, независимые expected tuples и pre-edge trace. Ожидать cw.elastic-transfer-inspection/v1, исходный invocation отдельно от текущего, pins request/snapshot/core HWIR/RTL/wrapper/trace и счётчики.
- [ ] Core CLI, NotRun. Проверить отказ с новым invocation вместо исходного, другим manifest, неверным wrapper SHA, подменой trace SHA, дубликатами/лишними полями, пропуском парной опции, превышением 16 MiB и вызовом без --resume-elastic. Обычный elastic-v2 resume без опций импорта должен сохранить прежнюю схему выдачи. Для SDK проверить отказ на вручную созданном ElasticStageResult и при замене выданного плана через копию.

Release CLI BuildConfirmed. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q завершилась с 0 ошибок и 2119 предупреждениями. Git hash diff CLI/Orchestration 1afcd14bed0fd52b26dd7556e1995fdbda13cb41 и blob нового ElasticTransferReplay.cs cc28e2bc5e1a3c299e44d80b811ec4543a517082. Адресный cold-open и импорт трассы NotRun.
## FG-14 · clocked native/CIRCT SV parity

FG-06/14. Core Backend отвечает за clocked lowering, Core Verification — за сравнение трасс. NotRun. Взять допущенный обычный C# transition и закреплённый clocked HWIR с одним синхронным регистром. Active-high reset имеет приоритет над enable. Для одного HWIR и набора pins снять native SV и CIRCT SV, затем сравнить независимые значения после каждого rising edge: reset=1, enable=1, D≠0 даёт reset value; reset=0, enable=1 загружает D; enable=0 при изменившемся D удерживает регистр; reset=1, enable=0 задаёт reset value; затем повторно загрузить регистр. Записать digests source/request/HWIR, порты, границы профиля, версии и hashes обоих инструментов, hashes RTL и независимые ожидания. Изменённый reset/enable pin или наблюдение, приписанное не тому RTL, должны давать отказ. Штатный entry point clocked-mlir-v1 выдаёт MLIR и native RTL; Host/Linux runner для внешнего экспорта и трасс остаётся открытым. Core Backend расширяет lowering, владелец kernel — C# и ожидаемую таблицу фронтов, Host/Linux — закреплённый инструмент и два независимых captures. Retirement, PPA и runtime не входят в первую вертикаль.

FG-06/14 · clocked MLIR v1. Release CLI BuildConfirmed (0 ошибок, 6276 предупреждений), исходный HEAD 73715063556625088ccc72b14353d7d6816ae343; при завершении HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267 с локальными правками. Команда из Core: dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly. Backend blob 5fd2d64e360c15cf9177c9795e6eefc2d6716c65.

- [ ] Core Backend / Verification, NotRun. Через штатный ordinary register equation request (C# next-state возвращает непосредственно D, текущий state и D одного типа) запустить csharp-hls produce --request <json> --request-sha256 <sha> --workspace <dir> --result-format clocked-mlir-v1 --stop-after rtl --clocked-rtl CandidateOnly с применимыми request/source pins. Сверить raw HWIR и native RTL SHA и UTF-8 SHA MLIR. На hwir stop native RTL отсутствует. Проверить unsigned/signed 8/64, ненулевой reset, удержание, reset при enable=0, отказ HWC0710 на другой topology и повторную выдачу exact MLIR при том же HWIR. Отдельно Host/Linux закрепляет pass pipeline и экспорт SV на firtool-1.160.0, владелец kernel предоставляет независимые ожидания, затем сравнить обе трассы по существующему сценарию. Исходный request и инструментальный capture отсутствуют среди подтверждённых входов этого этапа.

FG-06/14 · комбинационный next-state. Core Backend / Verification, NotRun. На одном HWIR проверить обратную связь регистра, константы, mux, add/sub/mul/and/or/xor/not/eq/lt_signed/lt_unsigned, trunc/sext/zext/bitcast с wrap и без fault. Сверить MLIR и оба RTL по независимым значениям на фронтах reset/enable/hold. Проверить отказ HWC0710 для неподдержанной операции и комбинационного цикла. Host/Linux предоставляет закреплённый экспорт CIRCT и трассы.

FG-06/14 next-state. HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267, backend blob 67b06379fd5d681948510da13e5eb0bfec0fd4cb. Release CLI BuildConfirmed, dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 944 предупреждения. Адресный запуск NotRun. Для одного ordinary C# transition проверить state + input с wrap, знаковое и беззнаковое сравнение, ветвь с mux, byte promotion/truncation, повторную выдачу exact MLIR и прямой Q. Владелец kernel закрепляет C# request и таблицу независимых ожидаемых значений, Host/Linux — инструмент и две трассы.

FG-06/14 · multi-register. Clocked MLIR v1 поддерживает 1–16 регистров, 4–64 порта и 2–512 узлов. Каждый выход связан напрямую с соответствующим Q. Регистры имеют общие clock/reset, собственные enable и reset value в пределах canonical profile. Обычный transition-stage CLI выдаёт HWIR, MLIR и опциональный native SV одной попытки. Packed transition остаётся вне этого маршрута. SourceReviewed и Release CLI BuildConfirmed, 0 ошибок, 1015 предупреждений. Экспорт CIRCT SV и parity NotRun.

- [ ] Core Verification, NotRun. Владелец kernel предоставляет ordinary C# transition с обменом значений двух регистров и независимой таблицей фронтов. Проверить одновременный обмен из старого состояния, независимые enable, reset с приоритетом и индивидуальные reset value, порядок выходных портов. Сверить native/CIRCT RTL по одному HWIR. Отдельно отклонить лишний регистр и отсутствующий выход либо их подменённые pins. Host/Linux предоставляет закреплённый экспорт и две трассы.

FG-06/14 multi-register: HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267, backend blob d81785e7b958160ea90718e6a63c9ac1e8ee3a07. Финальная инкрементальная Release CLI сборка (dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly) — 0 ошибок, 71 предупреждение. NotRun для адресного сценария.


## FG-06/14 · packed clocked CIRCT export

Core Backend / Verification, SourceReviewed, адресные проверки NotRun. Вход — ordinary и packed transition-stage request с закреплёнными source, producer image и snapshot. Владелец kernel предоставляет независимые ожидаемые значения фронтов. Host/Linux предоставляет утверждённый pinned firtool и runner для двух SV. Проверить `clocked-mlir-v1` с `--stop-after rtl --clocked-rtl CandidateOnly`, затем `clocked-circt-sv-v1` с `--clocked-firtool <absolute-linux-path> --expected-hwir-sha256 <sha> --expected-mlir-sha256 <sha>` из первого ответа. Передать те же request и producer pins.

- [ ] Сверить exact HWIR/MLIR, native/CIRCT SV hashes и tool audits. Для packed проверить разные enables/reset, одновременное чтение старого состояния и отдельный ReturnPort с нулевым reset. Сверить фронты reset при enable=0 и 1, load, hold и повторный load с независимой таблицей.
- [ ] Проверить границы 1 и 17 регистров, 64 порта и 512 узлов, отказ на превышение, подмену HWIR/MLIR pins, неподдержанную операцию и цикл. Не считать экспорт без независимых трасс подтверждением parity. Runtime, публикация и PPA остаются NotRun.

Core FG-06/14 · HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267. Рабочие blobs ClockedSeqCirctMlirLowerer.cs 9314e8dbaf48199a56bc81ad5321e431cb6ef809, CirctScalarCandidateEmitter.cs 6f94fe8c709a60fce3a65904e7b910e84e948efa, CSharpHlsCompileService.cs 30ff4e5184688904b76e4c2a5c6766ae9563d8df. Release CLI BuildConfirmed, dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок и 944 предупреждения. Проверить отказ до вызова инструмента при несовпадении toolchain.circtExecutablePath и --clocked-firtool либо отсутствии pin в запросе, отказ при изменении executable между --version и экспортом, неполном stdout, подмене top или audit. Для успеха закрепить SHA обоих stdout и независимых наблюдений. NotRun.

## FG-14 · inspect-clocked-parity v1

Core Verification · SourceReviewed, Release CLI BuildConfirmed. HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267 плюс локальные packed lowering, экспорт, Program, CpuWindowInspectCommand и ClockedParityCommand/Edges/Export. Сборка dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 944 предупреждения.

- [ ] NotRun. Владелец kernel закрепляет исходный обычный и packed request с ReturnPort и независимо рассчитанные биты Q на каждом фронте. Host/Linux предоставляет stdout clocked-circt-sv-v1 с точным SHA, approved simulator SHA и два отдельных запуска native и CIRCT из этого экспорта с разными runId. Запустить в новом процессе csharp-hls inspect-clocked-parity --export <json> --export-sha256 <sha> --expected <json> --expected-sha256 <sha> --native <json> --native-sha256 <sha> --circt <json> --circt-sha256 <sha> --simulator-sha256 <sha>. Форматы описаны в [протоколе](roadmap/CWFunctionalGapPlan/architecture-4-circt.md#холодная-сверка-парных-sv).
- [ ] NotRun. Проверить 5 и 4096 фронтов, reset при enable=1 и 0, загрузку, disabled hold при изменении данных, повторную загрузку, разные enable, постоянное поле и зарегистрированный возврат. На каждом фронте сверить все Q с независимой таблицей. Ожидать Matched, CandidateOnly, точный edgeCount и pins двух запусков. Отдельно открыть Linux-экспорт на Windows и проверить повторный вывод native SV с LF и MLIR. Отказ при подмене export, HWIR, MLIR, SHA SV, tool audit, simulator, портов, sampling, runId, обрыве, X/Z, лишнем фронте, ошибке hold и одинаковом неверном Q обеих ветвей. Использовать независимо закреплённые pins каждого входа. Владелец запуска Core Verification.

## FG-06/14 · clocked paired execution v1

Core Backend и Verification · HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25 tree 7fed834618a3d51d0f4282e40d973fea31c76267 с [локальными blobs](roadmap/RepairPlan/handoff-core-hb.md#fg-0614--clocked-paired-execution-v1--readerready--writerready). SourceReviewed, BuildConfirmed. Из корня Core выполнено dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q, 0 ошибок, 943 предупреждения. Запуск NotRun. [Область профиля](roadmap/CWFunctionalGapPlan/architecture-4-circt.md#парный-запуск-ext03).

- [ ] NotRun. Владелец kernel предоставляет ordinary и packed request с ReturnPort и независимые clocked-expectations/v1 для reset, enable, удержания и повторной загрузки, включая разнонаправленные enable. Закрепить shl/lshr/ashr при 0, 31, 32, 63, 64 и всех единицах счётчика, старший бит операнда равен 1. Проверить совпадение C# и младших 5/6 бит счётчика, комбинаторный D и Q после фронта. Перестановка Q, разная ширина, fault и неразрешённый opcode должны отклоняться.
- [ ] NotRun. Host/Linux выдаёт экспорт clocked-circt-sv-v1 с точным stdout и внешним SHA. Выполнить csharp-hls prepare-clocked-parity --export <json> --export-sha256 <sha> --expected <json> --expected-sha256 <sha>. Утвердить invocation, top, обе RTL SHA, PlanSha256, ClockSha256. На approved Linux ToolBridge вызвать CSharpHlsCompileService.CompareClockedParityAsync с теми же файлами, утверждённым планом, приватным workspace и раздельными tool pins iverilog/vvp с полными version transcript. Сверить 5 и 4096 rising, 9 и 8191 samples, два разных каталога с четырьмя наблюдениями процесса в каждом, один harness SHA, один план, совпадение каждого Q и low hold, MatchedEdges равен EdgeCount, CandidateOnly. Повторно закрепить артефакты после перезапуска.
- [ ] NotRun. Отказ до симуляции при несовпадении ожидаемого плана, изменённом SV или expectations, несовпадении имени clock с закреплённым портом HWIR, ширине Q свыше 256 бит суммарно, неполной карте. При исполнении отклонить чужой version transcript, смену tool binary, compiler diagnostics, X/Z, лишнюю строку, одинаково неверную пару, неверный Q на low и повторное использование каталога. Отдельно сверить совместимость plan-v1 и профиля CPU при отсутствии ClockedPair. Владелец проверки Core Verification.

## FG-14 · clocked paired receipt v1

Core Verification. SourceReviewed и Release BuildConfirmed на Core 7c04aa9e377b3e36194546488525775f5fb3db84, tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Команда dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 6275 предупреждений. [Handoff](roadmap/RepairPlan/handoff-core-hb.md#fg-14--clocked-paired-receipt-v1--writerready).

- [ ] NotRun. Владелец kernel предоставляет ordinary и packed request и независимую таблицу фронтов. Host/Linux закрепляет профиль circuitweave.clocked-pair-host/v1, выполняет два запуска из одного clocked-circt-sv-v1 с approved ToolBridge, передаёт результат CompareClockedParityAsync в EncodeClockedParityReceipt и закрепляет точные возвращённые байты внешним SHA. Из нового процесса выполнить csharp-hls reopen-clocked-parity --export <json> --export-sha256 <sha> --expected <json> --expected-sha256 <sha> --receipt <json> --receipt-sha256 <sha> --host-profile <json> --host-profile-sha256 <sha>. Сверить CandidateOnly, обе выдачи ToolInvocationSha256, MatchedEdges, отсутствие запуска инструментов и чтения рабочих каталогов при холодном открытии. Повторить на Windows с локальными копиями четырёх файлов.
- [ ] NotRun. Отклонить другой профиль Host, cwd или tool path, изменённый argv, audit, harness SHA, repeated run directory, потерянный элемент массива, иной байт stdout, оба одинаково неверных выходных слова и ошибку удержания на low. Для проверок внутренних связей независимо закрепить SHA именно изменённого входа. Проверить 5 и 4096 фронтов в поддерживаемом бюджете harness и сохранение прежних plan-v1, CPU EXT03 и inspect-clocked-parity. Владелец проверки Core Verification. BytecodeSha256 хранится как часть наблюдения Host, байты bytecode не входят в формат.

## FG-06/14 · EXT03 именованный clock

Core CLI и Verification, SourceReviewed, Release BuildConfirmed. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальные ClockedParityExecution.cs f4240fbf74aa9cdc8f32028d4a3c3dcd2d17e2f6 и IcarusVectorSimulationProvider.cs 3668a8beed2291bf051215314e354c93a823f0d8. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 3850 предупреждений.

- [ ] NotRun. По [парному запуску](#fg-0614--clocked-paired-execution-v1) и [холодному открытию](#fg-14--clocked-paired-receipt-v1) провести packed request с clock sys_clock, отдельным reset, несколькими Q, а также обычным входом данных по имени clk. Подтвердить, что sys_clock записывается последним, clk остаётся данными, Q удерживается на low, reset/enable и повторная загрузка совпадают с независимым эталоном. Отклонить подмену clock в expectations, карте входов либо pinned plan, совпадающий clock/reset и неподдержанные имена. Для прежнего clk сверить exact plan, clock и harness SHA, отдельно сверить generic/CPU профили. Владелец kernel поставляет запрос и независимые ожидания, Host/Linux предоставляет approved firtool и Icarus/VVP с наблюдениями обеих ветвей.

## T36/RW54 · Guarded RAM pair replay

Core CLI и Orchestration. FG-07/11/14, C618. SourceReviewed, Release BuildConfirmed. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, рабочие blobs в [handoff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-071114--guarded-ram-pair-replay-v1--readerready). Команда dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 943 предупреждения в итоговой сборке, 2118 в предыдущей.

- [ ] NotRun после C550–C554. Владелец kernel закрепляет один cyclic RAM CSharpHlsRequest с двумя соседними записями в банке одной фазы и взаимоисключающими SSA guards. Core/владелец цели получает две физические стороны из одного BIR по C618, независимо закрепляет Architecture/HWIR checkpoint и raw HWIR/RTL каждой. На том же request/producer/snapshot выполнить csharp-hls produce --result-format ram-guarded-pair-replay-v1 --architecture temporal --clocked-rtl CandidateOnly --stop-after rtl --stage-store <store> --memory-bir-format snapshot-bound-v1 --ram-pair-pins <absolute-json> --ram-pair-pins-sha256 <sha>. Для BIR v2 использовать snapshot-bound-v2. Ожидать CandidateOnly, новый invocation каждой стороны, общие BIR и логические access/hazards, физические lanes 0/0 против 0/1 и исходные HWIR/RTL SHA. Повторить после перезапуска, сверить отсутствие новой публикации.
- [ ] NotRun. Отказать при подмене BIR, Architecture/HWIR pins, при Architecture checkpoint вместо HWIR, смене порядка/адресов/guard/version, переставленных политиках, равных физических сторонах, неподтверждённом исключении и отсутствии реального sharing. Без BIR у прежнего compare-ram-variants ожидать FG11-WRITE-LANE-PROOF. Core Verification сверяет неизменность stage store при неверном checkpoint.
- [ ] NotRun. Владелец kernel даёт отдельную независимую таблицу ожидаемых эффектов при каждом guard, обоих false в профиле с общим предикатом, collision, stall и reset. Host/Linux снимает обе точные RTL трассы. Ожидать отсутствие записи при обоих false, удержание на stall, порядок RAW/WAR/WAW и однократный commit. Структурный replay и независимое RTL наблюдение имеют отдельные статусы.

## T29/RW48 · Live Step bus plan v1

Core Verification/CLI · FG-03/05/06/14. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff по [handoff](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-03050614--live-step-bus-plan-v1--readerready). SourceReviewed, Release CLI BuildConfirmed. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 3850 предупреждений. Адресное исполнение NotRun.

- [ ] NotRun. CPU/Host передаёт обычный Step request и CpuWindowCapturedInput с одной попыткой, 64 KiB и независимыми STA/NOP ожиданиями в пределах SEM1/SEM2. Владелец цели фиксирует серийный профиль. Добавить к штатному pipeline preview-cpu-step --step-bus-plan sta-nop. Сверить canonical HWIR и exact native SV SHA, plan/clock/harness SHA, карты входов/выходов и условия первого reset. В отчёте повторный start дожидается cooldown, штатный replay наблюдает один STA store, отсутствие NOP store, exact PC/A, cycles и image SHA. Повторить без флага и сверить прежний preview v1.
- [ ] NotRun. Отдельно запланировать missing-fetch-response, unsupported-opcode и unsolicited-response (для последнего нужен свободный pre-store edge). Сверить отсутствие эффекта на disabled fault input, sticky fault и отказ повторного start, reset при enable=0, новый fetch с исходного PC после reset. Пропущенный fetch использует response_valid=0, unsupported opcode — FFh, unsolicited — response_valid=1 без ожидаемого ответа. Обычная ветвь обязана отдельно пройти независимые ожидания. Отклонить неизвестный профиль, unsupported HWIR, stale pins и бюджет >4096 rising samples.
- [ ] NotRun. Host/Linux с approved EXT03 передаёт scenario и exact native SV из busPlan, отдельно закрепляет request/source и iverilog/vvp binary и version pins. Подтвердить 2N−1 наблюдений, удержание на каждом low и отсутствие лишнего store. Сравнить RTL с планом и независимыми эффектами STA/NOP отдельно. План fault происходит от HWIR replay с синтетическим ответом и не добавляет SEM vectors. Регистрировать отказ при подмене RTL/plan/clock, изменении observed Q, лишней строке, X/Z или повторной записи.

## T29/RW48 · Live Step EXT03 capture v1

Core Verification/CLI · FG-03/05/06/14. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, рабочие blobs в [handoff](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-03050614--live-step-ext03-capture-v1--writerready). SourceReviewed, Release CLI BuildConfirmed. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 943 предупреждения. Реальный обмен NotRun.

- [ ] NotRun. CPU/Host передаёт ordinary CSharpHlsRequest и same-attempt CpuWindowCapturedInput с независимыми STA/NOP кадрами. Владелец цели даёт serial CpuWindowTarget. Сформировать все достижимые live Step bus plans, независимо утвердить circuitweave.live-cpu-step-host/v1 с точными входами, HWIR/RTL, plan/clock SHA, cwd и pins двух инструментов. Host/Linux помещает exact Step source как step.cs и exact native SV как candidate.sv в утверждённом cwd, вызывает CSharpHlsCompileService.CaptureLiveCpuStepRtlAsync через approved isolated bridge и закрепляет полученные байты.
- [ ] NotRun. После перезапуска выполнить pipeline inspect-cpu-step-rtl --request <file> --request-sha256 <sha> --cpu-input <file> --cpu-input-sha256 <sha> --host-profile <file> --host-profile-sha256 <sha> --rtl-capture <file> --rtl-capture-sha256 <sha>. Сверить аргументы и audit SHA четырёх запусков, source SHA, обе ветви STA/NOP и повторный start, каждое Q, 2N−1 отсчётов при N rising, hold на low, sticky fault и reset recovery. Проверить холодный запуск на другой ОС без исходных Linux cwd. Наблюдения должны быть CandidateOnly. Сопоставить результаты normal replay с независимыми ожиданиями от владельца CPU, а синтетические fault stimuli с заявленным профилем.
- [ ] NotRun. После обновления внешнего SHA подменённого файла отклонить другой attempt или профиль, request/CPU input, изменённый Step bytes или RTL, cwd, executable path/version/tool SHA, переставленный argv, digest аудита, отсутствующий sample, неверный Q на low и X/Z. Проверить отсутствие запуска процессов при отказе reader. Bytecode bytes вне формата, происхождение observations закрепляет Host custody. Владелец запуска Core Verification и Host/Linux.

## C593 · RW47/T28 comparison axes v1

- [ ] `BuildConfirmed` для Core `7c04aa9e377b3e36194546488525775f5fb3db84`, tree `442945423cfa29badaf68cb0d1b3161f425a2ed0` с локальным diff из [handoff](roadmap/RepairPlan/handoff-core-hb.md#c593--rw-47t28--fg-010615--сравнение-осей-cpu-checkpoint-v1--readerready). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` завершилась с 0 ошибок и 943 предупреждениями.
- [ ] `NotRun`. Получить два результата `pipeline retain-cpu-window` по C579/C587, сохранить независимые manifest/pins и повторно открыть в новом процессе через `pipeline compare-cpu-window --stage-root <root> --manifest-sha256 <candidate> --pins <candidate-pins> --pins-sha256 <candidate-pin-digest> --baseline-manifest-sha256 <baseline> --baseline-pins <baseline-pins> --baseline-pins-sha256 <baseline-pin-digest> --change <axis>`. Для `source`, `reference`, `options` передать `--baseline-request <absolute-json> --request <absolute-json>`. Владелец CPU/Host предоставляет отдельные ordinary capture requests, companion с актуальными pins, 64 KiB и независимый SEM1/SEM2 oracle для одинаковых 2…64 завершений STA/NOP. По одному изменить source, metadata reference и поддерживаемую compilation option с сохранением наблюдаемых эффектов и цели. Сверить новые Semantic/Bir, точные request/snapshot SHA и порядок эффектов.
- [ ] `NotRun`. Владелец target предоставляет отдельно изменённый допустимый период и отдельно допустимый non-memory FU budget (capacity или issue interval). Для `target-clock` и `target-fu-budget` удержать attempt/request, исходник, BIR/effect maps, 64 KiB и независимые ожидания. Сверить неизменные Semantic/Bir, новые Architecture/Schedule/Hwir/Rtl keys, обе календарные проекции и одинаковые последовательности эффектов по оракулу, отдельно записать SHA байтов обоих HWIR и RTL. Проверить отказ на изменении второй оси, подмене request или checkpoint pins, дрейфе наблюдаемой цели или эффектов, и прежние форматы v1/v2 для `target` и `compilation`. Артефакт v3 остаётся CandidateOnly.

## FG-06/14 · clocked-circt-sv-v2

- [ ] SourceReviewed, BuildConfirmed. На Core `7c04aa9e377b3e36194546488525775f5fb3db84`, tree `442945423cfa29badaf68cb0d1b3161f425a2ed0` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-0614--clocked-circt-sv-v2--writerready) команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 0 ошибок, 943 предупреждения.
- [ ] NotRun. Владелец kernel предоставляет ordinary и packed request с ReturnPort, producer/snapshot pins и независимые `circuitweave.clocked-expectations/v1` для того же экспорта. Host/Linux утверждает executable и stdout точной версии firtool. В Ubuntu WSL по пути `/usr/local/libexec/circuitweave-p00/firtool-1.160.0/bin/firtool` найден root-owned executable SHA-256 `bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2`, наличие и SHA проверены по файлу. Архив SHA-256 `1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823` совпадает с P00 CI. P00 source относится к комбинационному scalar профилю. Версию исполнения, approved Icarus/vvp и captures подтверждает Host/Linux отдельно.
- [ ] NotRun. Получить HWIR/MLIR pins из `csharp-hls produce --result-format clocked-mlir-v1`, затем выполнить на утверждённом Linux `csharp-hls produce --request <file> --request-sha256 <pin> --workspace <dir> --producer-image-sha256 <pin> --producer-source-snapshot-sha256 <pin> --result-format clocked-circt-sv-v2 --stop-after rtl --clocked-rtl CandidateOnly --clocked-firtool <path> --expected-hwir-sha256 <pin> --expected-mlir-sha256 <pin>`. Для packed добавить закреплённый companion по штатным параметрам запроса. Удержать SHA точного stdout вне результата. После перезапуска выполнить `csharp-hls prepare-clocked-parity --export <json> --export-sha256 <pin> --expected <json> --expected-sha256 <pin>`, затем парный EXT03 и `reopen-clocked-parity` по [парной очереди](#fg-14--clocked-paired-receipt-v1). Сверить version stdout, оба восстановленных tool fingerprints, raw HWIR/MLIR и оба SV, post-rising Q и low hold по независимому kernel oracle.
- [ ] NotRun. Отказать при подмене version stdout, executable/cwd, успешном audit от другого MLIR или аргументов с пересчитанным внутренним audit digest, смешении v1/v2 полей и повторном audit. Для внутренних отказов подавать новый внешний SHA изменённого файла. При неверном входном HWIR/MLIR pin, ключевом слове SV в имени модуля или порта, имени длиннее 128 символов ожидать отказ до первого ToolBridge invocation. Сравнить legacy v1 на обычном и packed valid вводе. Владелец исполнения Core Verification совместно с Host/Linux.

## T34/RW52 · CPU runtime receipt v1

- [ ] SourceReviewed, BuildConfirmed. На Core `7c04aa9e377b3e36194546488525775f5fb3db84`, tree `442945423cfa29badaf68cb0d1b3161f425a2ed0` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t34rw52--fg-00s07--cpu-runtime-receipt-v1--writerready-core-local) команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 0 ошибок, 2124 предупреждения.
- [ ] NotRun. CPU даёт независимые SEM1/SEM2 state/trace для закреплённого checkpoint. Владелец цели предоставляет обе пары compiler invocation/RTL SHA. Host/Linux выдаёт normal paired `--rtl-capture`, Host выдаёт `cw.cpu-window-runtime-receipt/v1` и отдельно удерживаемые `cw.cpu-window-runtime-context/v1` и SHA обоих файлов одной попытки. Вызвать `pipeline inspect-cpu-runtime --stage-root <dir> --manifest-sha256 <parent> --pins <file> --pins-sha256 <pin> --runtime-state <file> --runtime-state-sha256 <pin> --step-trace <file> --step-trace-sha256 <pin> --rtl-capture <file> --rtl-capture-sha256 <pin> --runtime-receipt <file> --runtime-receipt-sha256 <pin> --runtime-context <file> --runtime-context-sha256 <pin> --retain-runtime-evidence true`. Закрепить возвращённый manifest. После перезапуска заменить последний флаг на `--runtime-evidence-manifest-sha256 <pin>` при тех же входах и активном сроке. Повторить с закреплённым retention report и без него. Сверить exact receipt bytes, v4 CandidateOnly, совпадение обеих последовательностей retirement и чисел циклов с независимым CPU эталоном, lineage и единственную зависимость RuntimeEvidence от Rtl. В режиме проверки без двух флагов не должно возникать записи.
- [ ] NotRun. Сопоставить новый Context SHA и новый receipt SHA с изменённой только RuntimeEvidence key при прежнем CPU manifest и всех ключах. Повторить открытие с прежним evidence manifest и новым контекстом, с просроченным/не-UTC deadline, неверными lease/owner/custody/scope, request/snapshot, state/trace SHA, отсутствующим или ошибочным report, подменой обоих/одного compiler invocation или RTL/capture SHA, повреждением локального leaf. Для проверки внутренних сравнений закрепить SHA именно изменённого файла. Ожидать отказ без новой записи и без Host publication. Потребовать прежние v1–v3 без receipt. Сверить, что RuntimeEvidence не допускается как основание ForPublication и local Bind отказывает store с внешними callbacks. Владелец Core Verification. Для проверки реальной authority и чтения Studio владельцы Host/HB и Studio Integration закрепляют отдельный live bundle и reader agreement.

## T31/RW50 · CPU mapped input capture v1

- [ ] SourceReviewed, BuildConfirmed. Core 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0 с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t31rw50--fg-1314--cpu-mapped-input-capture-v1--readerready). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 4147 предупреждений и 0 ошибок.
- [ ] NotRun. Host/EDA закрепляет точные RTL из одного checkpoint, одинаковую Liberty, отдельные cwd и утверждённые Yosys/ABC binaries и runtime closure. Для каждой стороны выполняет план ToolAuditReplay.Sky130HdMappingInvocation с rtl_<sha>.sv и lib_<sha>.lib из точных bytes. Сверить stdout SHA с raw mapped input-netlist, далее CW-INT-16 с тем же netlist/synth chain и сопоставимыми TT 1.8V/25C PDK, SDC и остальным collateral. Оформить независимо закреплённый cw.cpu-window-mapping-capture/v1 с SHA exact C609 raw JSON и обоими audits. В новом процессе выполнить C609 inspect-cpu-physical с дополнительными --mapping-capture <absolute-json> --mapping-capture-sha256 <pin>. Сверить v2 ReportOnly, PinnedMappingCaptureMatched и численные дельты по независимым отчётам. Без флагов сохранить v1.
- [ ] NotRun. Отказать при неправильном attempt/manifest/side, подмене RTL/netlist, всего C609 JSON, Liberty, Yosys pin, argv/cwd, повторном audit или cwd, усечённом stdout, подмене corner/PDK/SDC, отсутствующей цепи. При каждом внутреннем отказе независимо закрепить SHA изменённого capture. ABC pin и фактические staged bytes проверяет Host/EDA независимо; холодный replay проверяет согласованность предъявленного capture. Точный PDK и полный approved Linux toolchain отсутствуют; отдельные EDA-бинарники обнаружены в Ubuntu и Ubuntu-24.04 WSL. Qualification NotRun. План Yosys основан на [CLI](https://yosyshq.readthedocs.io/projects/yosys/en/stable/cmd_ref.html), [technology mapping](https://yosyshq.readthedocs.io/projects/yosys/en/stable/cmd/index_passes_techmap.html) и [write_verilog](https://yosyshq.readthedocs.io/projects/yosys/en/latest/cmd/index_backends.html), фактическая версия и запуск требуют Host approval.

## FG-08/09 · dual elastic workers v1

- [ ] SourceReviewed, BuildConfirmed. Core 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0 с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-0809--dual-elastic-workers-v1--writerready-core-local). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 2127 предупреждений и 0 ошибок.
- [ ] NotRun. Владелец kernel закрепляет один scalar C# root с различимыми входами/выходами и независимыми expected tuples каждого worker. Владелец цели выдаёт pinned fixed schedule. Выполнить `csharp-hls produce --request <file> --request-sha256 <pin> --workspace <dir> --producer-image-sha256 <pin> --producer-source-snapshot-sha256 <pin> --result-format elastic-dual-v1 --architecture fixed --schedule <file> --schedule-sha256 <pin> --elastic-module <top> --elastic-stages <0|1|16> --stop-after rtl --clocked-rtl CandidateOnly`. Закрепить raw core, worker и top RTL, interface ports, sidecar, invocation, request/snapshot/schedule pins. Host/Linux наблюдает независимую трассу exact трёх модулей. Сверить два независимых входных ready/valid, tagged shared output, отсутствие потерь/дублирования, FIFO порядок каждого worker, RR чередование при двух непрерывно valid, simultaneous dequeue/refill, held output/tag при stall, сброс заполненного слота и обеих pipeline, полный drain. Проверить разные асимметричные stall входы и reset recovery.
- [ ] NotRun. Отказ при colliding generated ports/top name, неподдержанной ширине/clock/reset, подменённых worker/plan pins, лишнем root, stage store/resume, неверном schedule. Legacy elastic-v1/v2 проверить отдельно. Владелец Core Verification; dual-specific холодный replay и общий behavioral multi-root state/shared bank остаются отдельным долгом.

## FG-08/09 · dual elastic replay v1

- [ ] SourceReviewed, BuildConfirmed. Core 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0 с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-0809--dual-elastic-replay-v1--readerready). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 2142 предупреждения и 0 ошибок.
- [ ] NotRun. Получить exact raw elastic-dual-v1 export по предыдущему пункту. Kernel owner отдельно закрепляет cw.dual-elastic-expectations/v1 с двумя sequences acceptedInputs/expectedOutputs в порядке worker ports. Host/Linux снимает raw cw.dual-elastic-trace/v1 pre-rising rows exact core/worker/top SV с pins original export, invocation, top SHA и expectations. После перезапуска повторить тот же produce request/schedule/producer pins, модуль и число стадий с --dual-elastic-export <file> --dual-elastic-export-sha256 <pin> --dual-elastic-expectations <file> --dual-elastic-expectations-sha256 <pin> --dual-elastic-trace <file> --dual-elastic-trace-sha256 <pin>. Сверить exact source re-emission и original sidecar, отдельные invocation, CandidateOnly, accepted/retired/dropped по каждому worker, ContendedGrants > 0, SharedStallEdges > 0, reset заполненного слота с потерями, полное drain. Сценарии 0/1/16 slots. Проверить FIFO порядок каждого worker при одновременных grants между разными фронтами, fair RR, asymmetric producer stalls, dequeue/refill и reset.
- [ ] NotRun. Подменить отдельно export/sidecar, invocation, top/worker/core SHA, schedule/request pin, expectations SHA, trace tag, tuple width/order, inReady, masked reset, held input, output during stall, omitted drain, duplicate fields, partial options. При внутренних отказах обновить независимый raw pin именно изменённого входа. Прежний elastic-dual-v1 без inspection сохраняет result v1, elastic-v1/v2 сохраняются. Наблюдение не повышает authority. Владелец Core Verification. Общая behavioral-композиция roots/shared bank и CDC остаются следующими профилями.

## FG-08/09/14 · dual elastic EXT03 v1

- [ ] SourceReviewed, BuildConfirmed. Core 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0 с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-080914--dual-elastic-ext03-v1--readerready). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 3874 предупреждения, 0 ошибок; повтор incremental 0/0.
- [ ] NotRun. Kernel owner закрепляет все входы предыдущего dual replay, плюс cw.dual-elastic-vectors/v1 с raw trace SHA и full vectors (inputs/expectedOutputs, padded lowercase hex). 5…4096 rising, первый reset высоко, далее low/high с теми же nonclock inputs, low соответствует pre-edge trace, high — независимые ожидания после фронта; все физические bits включая invalid payload отдельно указаны в vectors. Для полного протокола проверить low изменения ready на out_ready и valid при reset, held output/tag при stall, simultaneous grant/refill, поочерёдные grants и reset flush. Повторить produce с --dual-elastic-vectors <file> --dual-elastic-vectors-sha256 <pin>, получить cw.dual-elastic-ext03-plan/v1. Сверить exact joined core LF worker LF top bytes, plan/clock SHA, harness/driver SHA, 2N−1 samples, N−1 pre-edge samples и один reset warmup.
- [ ] NotRun. Host/Linux утверждает cw.dual-elastic-ext03-host/v1 с plan/clock/RTL/vectors pins, cwd, absolute executable paths и iverilog/vvp pins (точные version transcripts). В approved workspace разместить exact vectors.json и candidate.sv, построить ExternalSimulationScenario из ports/clockedPair/clockContractText и vectors, исполнить через IcarusVectorSimulationProvider approved ToolBridge, сохранить raw camelCase ExternalSimulationObservation и независимо закрепить SHA. В новом процессе с предыдущими флагами добавить --dual-elastic-host <file> --dual-elastic-host-sha256 <pin> --dual-elastic-capture <file> --dual-elastic-capture-sha256 <pin>. Ожидать cw.dual-elastic-ext03-inspection/v1 CandidateOnly, совпадение всех raw samples и четырёх fingerprints, отдельно отметить reset warmup и pre-edge count.
- [ ] NotRun. Отказать при подмене RTL, vectors/trace/export/expectations SHA, профиля, cwd, tool pins, audit, argv, перестановке clock, изменении inputs внутри low/high, X/Z или неполном stdout, подмене low ready/tag/valid и mismatched high raw bits, превышении port/sample/harness/file bounds. Для внутренних отказов independently pin изменённый вход. Прежняя clocked-pair/v1 должна по-прежнему требовать равенства low и предыдущего high, CPU EXT03 и named clock digest сохраняются. Владелец Core Verification, Host/Linux и kernel. Независимые captures отсутствуют.

## FG-08/09/14 · dual elastic EXT03 Host writer

- [ ] SourceReviewed, BuildConfirmed. Рабочий checkout Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52 с [diff](roadmap/RepairPlan/handoff-core-hb.md#fg-080914--dual-elastic-ext03-v1--host-writer-writerready). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 6300 warnings, 0 errors.
- [ ] NotRun. Host/Linux утверждает exact bytes cw.dual-elastic-ext03-plan/v1, vectors и cw.dual-elastic-ext03-host/v1 с раздельными raw SHA. Размещает exact vectors.json и candidate.sv в утверждённом cwd, вызывает CSharpHlsCompileService.CaptureDualElasticRtlAsync с шестью path/SHA параметрами и approved isolated ToolBridge (iverilog/vvp). Проверить raw observation <=32 MiB, закрепить его SHA, повторить предыдущий cold produce --dual-elastic-host/--dual-elastic-capture в новом процессе, сверить все samples и четыре audits. Повторить с теми же staged bytes и другим отдельным run directory. Владелец Host/Linux и Core Verification.
- [ ] NotRun. Отказать при другом plan/clock/vector/RTL/harness/driver, старых или подменённых staged file bytes, иной schema, counts, tool version/path/SHA, неканоническом или linked cwd, неверных out_worker/ready/valid. Проверить отказ до вызова инструмента при ошибке preflight, и отказ на неверном raw stdout/audit. Сохранить CandidateOnly, отсутствие записи в staged file и внешний pin capture. Независимые kernel ожидания и Host custody отсутствуют.

## FG-10/T06 · fixed-point-mul-v1

- [ ] SourceReviewed, BuildConfirmed. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52 с [diff](roadmap/RepairPlan/handoff-core-hb.md#fg-10t06--fixed-point-multiply-floor-wrap-v1--writerready-core-local). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 2149 предупреждений, 0 ошибок.
- [ ] NotRun. Владелец kernel предоставляет actual ordinary request/companion и producer/snapshot pins для двух точных функций: signed short inputs/result, `unchecked((short)(((int)a * (int)b) >> F))`; unsigned ushort inputs/result, `unchecked((ushort)(((uint)a * (uint)b) >> F))` (F compile-time literal). Владелец target предоставляет pinned retained schedule/v1 с пятью типизированными operations, Timing/Resources и certificate, period, legal latency/occupancy/II. Выполнить `csharp-hls produce --request <file> --request-sha256 <pin> --workspace <dir> --producer-image-sha256 <pin> --producer-source-snapshot-sha256 <pin> --result-format fixed-point-mul-v1 --fixed-point-profile <signed16-floor-wrap|unsigned16-floor-wrap> --fixed-point-fraction <F> --architecture fixed --schedule <file> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly`. Сверить exact source/BIR operation identities, physical node types, forwarding, mul/shift result widths, independent rounding and wrap, FU issue/reservation/capacity, exact HWIR/SV hashes, fixed clocked result and enabled-edge latency.
- [ ] NotRun. Independent kernel oracle: signed F=1,15, unsigned F=1,16; zero, ±1 raw bits, signed MinValue×MinValue (F15 -> 0x8000 wrap), negative nonmultiple of 2^F floor, max×max, unsigned F1 overflow and F16 boundary. Feed values across stalls, reset and back-to-back II=1; check valid and output bits after declared latency. Reject wrong shift literal/fraction, inverted logical shift, mixed signedness, implicit ushort promoted int product, unsupported saturation/rounding, extra BIR effects, unchecked width mismatch, faulty schedule or changed resource certificate. Target and Host provide independent RTL observations. P00 MultiplyWord source does not establish Q arithmetic. No standalone replay/qualification claim.

## FG-10/T06 · fixed-point HWIR replay v1

- [ ] SourceReviewed, BuildConfirmed. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52 и [рабочий diff](roadmap/RepairPlan/handoff-core-hb.md#fg-10t06--fixed-point-hwir-replay-v1--readerready). Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 3890 предупреждений и 0 ошибок.
- [ ] NotRun. Для обоих предыдущих профилей владелец kernel закрепляет независимо рассчитанный cw.fixed-point-vectors/v1 с request/snapshot/scheduleInput/profile/HWIR/RTL SHA. Rows содержат reset/enable/inValid, 16-bit raw left/right и ожидаемые post-rising valid/result на каждом фронте, включая invalid. В новом процессе повторить прежний produce с `--fixed-point-vectors <absolute-json> --fixed-point-vectors-sha256 <pin>`. Сверить signed floor на отрицательном остатке, MinValue×MinValue и unsigned wrap, back-to-back II=1, hold при stall с изменением входа, reset с enable=0 и 1, сброс незавершённых результатов, отсутствие повторного retirement, полный drain. Последний потребитель cw.fixed-point-inspection/v1, CandidateOnly. Подтвердить accepted=retired+dropped и expected reset/stall counters.
- [ ] NotRun. Ожидать отказ при неправильном valid или data даже на invalid edge, подмене профиля, schedule, HWIR/RTL либо SHA файла, отсутствии reset/drain, неизвестном или повторном поле, превышении размера/строк/node×edge. Для внутренних сравнений подавать отдельный SHA изменённого файла. Без vectors сохраняется прежний fixed-point-mul-v1. Владелец Core Verification вместе с kernel/target; RTL capture и квалификация отдельные.

## FG-12/T29 · late-high-response

- [ ] SourceReviewed, BuildConfirmed. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52 и [рабочий diff](roadmap/RepairPlan/handoff-core-hb.md#fg-12t29--live-step-late-high-response--readerready--writerready-core-local). Release CLI `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 1522 предупреждения и 0 ошибок.
- [ ] NotRun. CPU предоставляет pinned ordinary Step/STA-NOP capture и независимый SEM1/SEM2, target — serial schedule с latency 0 и отдельный допустимый latency >0. Выполнить штатный `pipeline preview-cpu-step --step-bus-plan late-high-response` с request/capture pins. На certified highSlot+read latency удержать состояние на disabled edge, пропустить ответ на enabled, затем подать exact байт memory[PC+2] со start на следующем enabled edge. Сверить fault, отсутствие write/retired, сохранение PC/A/ordinal и уже принятых байтов, reset и повторный fetch. Положительный normal STA/NOP подтвердить отдельно, в том числе отсутствие двойного store.
- [ ] NotRun. Host/Linux утверждает прежний live CPU Host profile с новым profile, pin plan/clock/tool и exact candidate.sv/step.cs. Выполнить CaptureLiveCpuStepRtlAsync и `pipeline inspect-cpu-step-rtl` с независимо закреплёнными SHA после перезапуска. Проверить отказ на другом профиле, подменённых pins, ошибочном позднем sample или clock. Сравнить прежние четыре профиля и сохранить CandidateOnly. Владелец Core Verification совместно с CPU/target/Host.

## FG-12/T29 · post-store-response

- [ ] SourceReviewed, BuildConfirmed. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52 с [diff](roadmap/RepairPlan/handoff-core-hb.md#fg-12t29--live-step-post-store-response--readerready--writerready-core-local). Release CLI `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 3891 предупреждение, 0 ошибок.
- [ ] NotRun. На независимом STA/NOP-входе выполнить `pipeline preview-cpu-step --step-bus-plan post-store-response` с request/capture pins. После принятого store и до retirement включительно предъявлять старший байт с response_valid=1 при stall и продвижении. Сверить exact один принятый write, один retirement, no fault, PC/A/ordinal, полный итоговый образ и дальнейший NOP с normal sta-nop baseline. Для отличия фаз повторить late-high-response до store и ожидать sticky fault без записи. Проверить ближайший допустимый retirement и расписание с промежуточным тактом.
- [ ] NotRun. Владелец CPU предоставляет pinned source/capture и независимые эффекты, target — serial schedule и latency, Host/Linux — ToolBridge, version/plan/clock pins и exact EXT03 observation. CaptureLiveCpuStepRtlAsync и повторный `pipeline inspect-cpu-step-rtl` в новом процессе, включая отказ при подменённом профиле, повторе store, неверном sample, tool/capture pin. CandidateOnly.

## FG-15 · immediate static delegate v1

- [ ] SourceReviewed, BuildConfirmed. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2120 предупреждений, 0 ошибок. [Ревизия и diff](roadmap/RepairPlan/handoff-core-hb.md#fg-15--immediate-static-delegate-v1--sourcereviewed).
- [ ] NotRun. Владелец kernel закрепляет одну Compilation, Helper со скалярной сигнатурой и root с `((System.Func<int,int>)Helper)(x)` либо `new System.Func<int,int>(Helper).Invoke(x)`. Через обычный `csharp-hls produce` получить scalar HWIR, затем fixed schedule RTL для pinned schedule с допустимыми ресурсами. Сверить точный method symbol и исходные pins, typed BIR, прямой вызов как независимое исходное ожидание, разный порядок формальных параметров и вычисления named arguments на двухаргументном варианте. Сверить RTL с независимым kernel oracle.
- [ ] NotRun. Отказать при локальной переменной delegate, capture/lambda, receiver, ref/out, covariance/contravariance, внешней или recursive цели, project graph, изменённом pin closure. Core Verification выполняет проверки, владелец kernel поставляет запрос и ожидания, target — расписание. Общая конечная диспетчеризация и lifetime остаются отдельными.

## FG-16 · fresh bounded zero-array v1

- [ ] SourceReviewed, BuildConfirmed. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2120 предупреждений, 0 ошибок. [Diff](roadmap/RepairPlan/handoff-core-hb.md#fg-16--fresh-bounded-zero-array-v1--sourcereviewed).
- [ ] NotRun. Владелец kernel закрепляет scalar root с `(new byte[(n & 255) + 1]).Length` и отдельно `(new byte[(n & 255) + 1])[0]`; через штатный csharp-hls produce проверить typed BIR, scalar HWIR и RTL по независимым C# ожиданиям при n=0, 255, -1. Для динамического индекса взять доказуемую нижнюю длину больше 1, проверить порядок extent/index и signedness результата. Проверить отказ на выходе размера за 1…256, отрицательном или недоказанном индексе, записи, ref/escape, лямбде с захватом и неподдержанной форме. Сохранить результат fixed-size ROM и RAM paths. Core Verification выполняет проверки, kernel даёт pinned source/expectations. Stateful allocator и exhaustion остаются открытыми.

## FG-16 · owned local bounded zero-array v1

- [ ] SourceReviewed, BuildConfirmed. Core 9655d885af884790d828e2667dd20344f0c71b51 tree 318a27ca1183ae6e21a91417ccf1ecccda2006de и [рабочий diff](roadmap/RepairPlan/handoff-core-hb.md#fg-16--owned-local-bounded-zero-array-v1--sourcereviewed). Release CLI: 2120 предупреждений, 0 ошибок.

- [ ] NotRun. Владелец kernel закрепляет scalar C# request с `int m = (n & 255) + 1; var a = new byte[(m & 255) + 1]; m = 0; return a.Length;` и отдельное чтение с доказанным индексом, например длина `(n & 127) + 128` и индекс `i & 127`. Через штатный `csharp-hls produce` сверить typed BIR, scalar HWIR и RTL по независимым C# ожиданиям. Проверить использование одного SSA extent после изменения m и по обе стороны слияния в CFG. Для straight-line профиля предъявить pinned fixed schedule от владельца цели и проверить RTL при stall/reset.
- [ ] NotRun. Отказать при изменении или копировании ссылки, escape, capture, записи в элемент, ref/out, недоказанной длине/индексе, неподдержанной dimension query. Проверить неизменный допуск прежних fixed-size tables и непосредственных fresh zero-array expressions. Core Verification выполняет проверки, kernel даёт pinned source и oracle. Runtime allocate/free и exhaustion остаются открытыми.

## FG-06/14 · clocked packed ROM

- [ ] SourceReviewed, BuildConfirmed. Core `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de` с локальным blob backend `2881234358c178c3953f0c169a4f0f479fea9fa5` и параллельным FG-16. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 1022 предупреждения.
- [ ] NotRun. Владелец kernel закрепляет direct packed C# request и companion с локальной readonly-таблицей из четырёх различных слов, адресованной маскированным предыдущим Q. Закрепляет независимую последовательность reset, выбор каждого слова, hold при выключенном enable, возобновление и одновременное обновление Q и ReturnPort. Владелец Core Verification сверяет исходный `HwRomReadNode` в canonical HWIR и exact MLIR через `csharp-hls produce --result-format clocked-mlir-v1`. Для HWIR на уровне backend дополнительно проверить signed address с выставленным старшим битом и адрес сразу за таблицей, ожидаемый ответ ROM нулевой. Для принятого HWIR с развёртыванием больше 512 узлов ожидать `HWC0710` до firtool. Повторить закреплённый non-ROM вход и сравнить HWIR, MLIR и native SV с прежними pins.
- [ ] NotRun. Host/Linux выполняет `csharp-hls produce --result-format clocked-circt-sv-v2` с HWIR/MLIR pins из первого шага и прежним pin firtool. Удерживает SHA точного stdout, две отдельные EXT03 трассы и receipt. После перезапуска сверить `reopen-clocked-parity` и отклонение подменённых pins по [протоколу](roadmap/CWFunctionalGapPlan/architecture-4-circt.md#холодная-сверка-парных-sv).

## FG-06/14 · clocked export identity

- [ ] SourceReviewed, BuildConfirmed. Core `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de` с локальными blobs `ClockedParityExport.cs` `4122650b0163d2fab937ee23e8c8e64ab549b89a`, `ClockedParityCommand.cs` `b95b87f9eba9c6feedf72f7025ba36e7fcbdf2f2` и параллельными FG-16/clocked ROM. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 950 предупреждений.
- [ ] NotRun. Core Verification получает от Host/Linux exact stdout двух штатных экспортов `clocked-circt-sv-v1` и `clocked-circt-sv-v2` с внешними SHA. Владелец kernel закрепляет пары request/snapshot и независимые ожидания Q. Через `prepare-clocked-parity --export <json> --export-sha256 <pin> --expected <json> --expected-sha256 <pin>` подтвердить обе схемы. Для каждой схемы независимо подменить только `inputRequestSha256`, затем только `inputSnapshotSha256` другой синтаксически допустимой SHA. Для негативной проверки закрепить изменённые bytes и согласовать pin экспорта в ожиданиях, чтобы дойти до сравнения полей. Ожидается отказ `FG14-CLOCKED-PARITY` с отдельной причиной request или snapshot до генерации плана. Повторить открытие настоящего экспорта после перезапуска через `reopen-clocked-parity` по [парной очереди](#fg-14--clocked-paired-receipt-v1).

## FG-06/14 · clocked SV output shape

- [ ] SourceReviewed, BuildConfirmed. Core `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de` с локальными blobs `CirctScalarCandidateEmitter.cs` `d34e447425b4659cb28df2543821e54f225ae031`, `ClockedParityExport.cs` `9891e2e99be982252931249003fc0a64821158aa`. Остальные локальные изменения включают FG-16, clocked ROM и проверку SHA запроса/снимка. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 1022 предупреждения.
- [ ] NotRun. Для положительной проверки Host/Linux сохраняет exact stdout исходных `csharp-hls produce --result-format clocked-circt-sv-v1` и `clocked-circt-sv-v2` по [парной очереди](#fg-14--clocked-paired-receipt-v1). Владелец kernel закрепляет request, companion и независимые ожидания Q. Core Verification сверяет допуск в `prepare-clocked-parity`, после парного захвата повторяет `reopen-clocked-parity`. Для отрицательной проверки передать writer/reader fixtures с изменённым именем, `endmodule` перед заголовком, вторым токеном `module` без допустимого заголовка или символами NUL/U+FFFD. При проверке cold reader согласовать SHA изменённых SV bytes, export и аудита в synthetic fixture, чтобы достигнуть общей проверки формы. Ожидается `HWC0707` для writer и `FG14-CLOCKED-PARITY` с причиной `CIRCT SV module differs.` для reader. Проверить прежний положительный scalar export отдельно.

## FG-10/T06 · signed16-toward-zero-wrap

- [ ] SourceReviewed, BuildConfirmed. Core `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de` с [рабочими blobs](roadmap/RepairPlan/handoff-core-hb.md#fg-10t06--signed16-toward-zero-wrap--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 2149 предупреждений.
- [ ] NotRun. Владелец kernel закрепляет C# request с корнем вида `static short Mul(short a, short b) => unchecked((short)((a * b) / 2));` и окна для F=1, 5, 15. Владелец цели закрепляет fixed schedule с ресурсами для обеих конверсий, multiply, двух signed shifts, mask and, add и truncate. Выполнить штатный `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-toward-zero-wrap --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly` с pinned request/producer. Проверить выдачу TowardZero, соответствие BIR/HWIR и заверенный календарь. Для холодного HWIR replay передать `--fixed-point-vectors <json> --fixed-point-vectors-sha256 <pin>` по [профилю replay](#fg-10t06--fixed-point-hwir-replay-v1). Внешний oracle вычисляет знаковое деление Int32 и последующий unchecked wrap. При F=1 проверить (-3,1) → -1, (-4,1) → -2 и (3,1) → 1; при F=15 проверить (Int16.MinValue, Int16.MinValue) → Int16.MinValue. Проверить stall, reset при in-flight, back-to-back и полный drain по объявленной latency.
- [ ] NotRun. Проверить отказ на `>> F`, отрицательный или неположительный делитель, другой масштаб, unsigned operands, изменённый mask/bias, перестановку operands, подмену расписания и pins векторов. Отдельно повторить signed и unsigned floor-wrap с прежними pins. Host/Linux закрепляет независимые наблюдения native SV для выданных bytes согласно параметрам цели.

## FG-16 · Bounded zero-array shape queries

- [ ] SourceReviewed, BuildConfirmed. Core `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-16t19--запросы-формы-bounded-zero-array--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 6321 предупреждение.
- [ ] NotRun. Владелец kernel закрепляет scalar request для fresh queries и линейной local declaration `int length = (n & 255) + 1; var a = new byte[length]; length = 1; return a.GetUpperBound(0) + a.Rank;`. Для a ожидается исходный extent с верхней границей extent−1. Сверить Length и GetLength(0), Rank и GetLowerBound(0) при n=0, 255, -1. Для fresh проверить `(new byte[(n & 255) + 1]).GetUpperBound(0)` и независимый случай Rank. Штатный `csharp-hls produce` с закреплёнными request/schedule/target проверяет domain admission, typed BIR, SSA extent, HWIR и штатный native SV. Повторить с scalar if перед запросом формы для CFG, фиксируя extent обеих входящих ветвей. Host/Linux сверяет независимые RTL наблюдения.
- [ ] NotRun. Отказать при `GetLength(1)`, отрицательной или непостоянной оси, приведении receiver к System.Array, ранге 2, недоказанной длине, reassignment, alias, write/ref/out или вложенном захвате массива. Повторить предыдущие Length, zero read и constant table paths.

## C593 · Compiler-axis schedule mode

- [ ] SourceReviewed, BuildConfirmed. На исходном HEAD и tree из записи FG-16 рабочий blob `CpuWindowPhysicalAxes.cs` `67f281247cdeadc03820aa5e05ffdc82a7d30f55`. Release CLI 0 ошибок, 6321 предупреждение. После перехода рабочего дерева на `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9` (tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`) повторная инкрементальная Release сборка CLI с обеими правками дала 0 ошибок, 0 предупреждений.
- [ ] NotRun. Владельцы CPU/target и Core Verification подготавливают две независимо закреплённые пары request/checkpoint по [очереди осей](#c593--rw47t28-comparison-axes-v1). В `pipeline compare-cpu-window --change source|reference|options` изменение только выбранной оси при прежнем календаре должно классифицироваться как выбранная ось. При той же смене compiler input дополнительно изменить serial ↔ OverlapNextPc с сохранением clock, FU и архитектурных retirements. Сначала подтвердить самостоятельное cold-open каждой пары. Ожидается `FG-CPU-WINDOW-TARGET` при сравнении зависимостей/назначений до классификации. Проверить dedicated и shared отдельно. Подмена target у позднего STA-кадра должна быть отвергнута уже холодной проверкой. Оси target-clock и target-fu-budget повторить раздельно по прежней очереди.

## FG-15 · Immediate static delegate capture review

- [ ] SourceReviewed, BuildConfirmed. Core `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`, рабочий blob `RoslynIndependentBindingSourceVerifier.cs` `892f4476dc19f222f8a3747f742e4421d7cde5b5`. В рабочем дереве сохранены FG-16 и C593. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 1170 предупреждений.
- [ ] NotRun. Владелец kernel закрепляет C# ordinary static root с `((Func<int,int,int>)Subtract).Invoke(arg2: y, arg1: x)` и helper `Subtract(int x,int y) => x-y`. Владелец HB/Host предоставляет захваченные exact source/reference bytes, Csc PE/PDB, capture index, profile, manifest/lock и внешние pins одной попытки. Через `pipeline qualified-candidate` с этим комплектом сверить независимую re-emission PE/PDB, exact owned-graph digest и полный typed boundary. Обычная static цель должна присутствовать в graph один раз, а ее args должны сохранить вычисление по source order и привязку по ordinal. Проверить helper в primary source и отдельно в закреплённом owned-body файле с Csc profile. Получить независимые результаты для двух переставленных операндов у владельца kernel. Статус остаётся в пределах кандидата.
- [ ] NotRun. Проверить отказ на stored delegate, lambda, instance method group, подпись с variance, ref/out и подмену target/helper исходника или PDB. Для invalid delegate ожидается HWC0306 в closure либо OwnedGraphMismatch на границе независимой проверки. Допуск локальных функций требует отдельной сверки лексического символа, тела и обработки объявления.

## FG-15 · Immediate static local delegate

- [ ] SourceReviewed, BuildConfirmed. Core `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5` с [рабочими blobs](roadmap/RepairPlan/handoff-core-hb.md#fg-15--immediate-static-local-delegate--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 2121 предупреждение.
- [ ] NotRun. Владелец kernel закрепляет scalar request, где в ordinary static root объявлено `static int Subtract(int a, int b) => a - b;`, а результат — `((Func<int,int,int>)Subtract).Invoke(arg2: y, arg1: x)`. Повторить с блоком локальной функции и typed local initializer. Через `csharp-hls produce --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly` с закреплёнными request/producer inputs сверить (x,y)=(7,2) → 5 и (2,7) → −5, порядок вычисления вложенных аргументов, точные ordinals, отсутствие исполняемой декларации в BIR и ресурсы sub в HWIR. Владелец цели закрепляет fixed schedule. Host/Linux снимает независимые RTL-наблюдения.
- [ ] NotRun. HB/Host сохраняет PE/PDB, индекс, manifest/lock и внешние pins для того же kernel в отдельной попытке `pipeline qualified-candidate`. Проверить лексическую идентичность локальной цели в Methods и Calls, независимое восстановление closure и полную typed admission. Добавить обычный helper с таким же простым именем и проверить точную локальную цель. Повторить предыдущий ordinary static delegate для совместимости closure.
- [ ] NotRun. Проверить отказ на direct local call, unused static declaration, non-static capture, stored delegate, `ref`, неподдержанный эффект, неподтверждённое тело, подмену вызывающей цели и неактуальные pins. Для прямого или неподдержанного вызова ожидается HWC0306 в closure либо HWR0403 в preflight.

## FG-08/09/14 · Dual elastic post-edge

- [ ] SourceReviewed, BuildConfirmed. Core `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5` с [рабочими blobs](roadmap/RepairPlan/handoff-core-hb.md#fg-080914--dual-elastic-ext03-post-edge-consistency--proposed). Последняя команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дала 0 ошибок, 951 предупреждение.
- [ ] NotRun. Владелец kernel закрепляет независимые worker tuples, pre-edge trace и полный файл EXT03 vectors по [очереди dual EXT03](#fg-080914--dual-elastic-ext03-v1). В нормальном `csharp-hls produce --result-format elastic-dual-v1` с export/expectations/trace/vectors pins проверить `high` после refill, удержания на stall, consume без refill и reset заполненного слота. После каждого фронта сверить out_valid, для действительного слота сверить out_worker и tuple, после reset ожидать out_valid=0. Владелец цели закрепляет fixed schedule, Host/Linux предоставляет approved profile и независимый захват. После перезапуска повторить холодный импорт с host/capture pins.
- [ ] NotRun. При прежних `low` выборках, trace, request и ожиданиях независимо подменить только `high` out_valid, tag или действительный payload, заново закрепив изменённый vector file. Ожидается отказ `FG-08/09-EXT03` до выдачи плана или импорта raw observation. Повторить прежний trace-only replay. Неактивные payload bits проверяются внешним полным вектором.

## FG-08/09/14 · Dual elastic post-edge ready

- [ ] SourceReviewed, BuildConfirmed. Core `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-080914--dual-elastic-ext03-post-edge-ready--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 3322 предупреждения.
- [ ] NotRun. По [очереди post-edge](#fg-080914--dual-elastic-post-edge) повторить штатный `elastic-dual-v1` с прежним набором pins. Для 0, 1 и 16 выходных буферов проверить оба `in_ready` сразу после reset, заполнения последнего свободного слота, одновременного consume/refill и состязания при смене round-robin preference. Держать `out_ready` неизменным от low до high. Использовать независимо рассчитанные worker tuples и RTL-наблюдения. Поменять по отдельности только high `w0_in_ready` и `w1_in_ready`, закрепив изменённый vector file. Ожидается FG-08/09-EXT03 с индексом фронта и именем порта до плана или импорта. Kernel владеет ожиданиями, target закрепляет schedule, Host/Linux предоставляет approved profile и независимый захват.

## FG-16 · Zero-length array shape

- [ ] SourceReviewed, BuildConfirmed. Та же сборка Core с рабочим blob `OwnedConstantLookup.FreshBoundedArray.cs` `dfeef80e10b6bbe223e98b24bb087612d74ab759`.
- [ ] NotRun. Владелец kernel закрепляет C# для `(new byte[n & 255]).GetUpperBound(0)` и варианта `int size = n & 255; var a = new byte[size]; size = 1; return a.GetLength(0) + a.GetUpperBound(0);`. Штатный scalar `csharp-hls produce` с закреплёнными request и fixed schedule проверяет unsigned mask внутри Int32 extent, захват одного SSA и signed Int32 результат верхней границы. При n=0 ожидается −1 в обоих примерах, при n=255 ожидаются 254 и 509. Отдельно проверить Length=0, Rank=1 и GetLowerBound(0)=0. Владелец цели закрепляет schedule, Host/Linux предоставляет независимые RTL-наблюдения.
- [ ] NotRun. `(new byte[n & 255])[0]` и одноимённый local array read получают отказ, поскольку минимальная длина ноль. Повторить прежний положительный `(new byte[(n & 255) + 1])[0]`, отрицательный размер и неподтверждённый индекс по [базовому профилю](#fg-16--bounded-zero-array-shape-queries).

## FG-16 · Int64 bounded array shape

- [ ] SourceReviewed, BuildConfirmed. Core `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#fg-16--int64-shape-bounded-array--sourcereviewed). Финальный `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 1171 предупреждение.
- [ ] NotRun. Владелец kernel закрепляет scalar C# для `static long Fresh(int n) => (new byte[n & 255]).LongLength;` и `static long Local(int n) { int length = n & 255; var a = new byte[length]; length = 1; return a.GetLongLength(0); }`. Через `csharp-hls produce` с закреплёнными request/producer inputs и fixed schedule проверить 0, 1, 255 и отрицательные входы. Сверить exact System.Array member, один captured extent SSA и `Convert.SignExtend:long(int)` в typed BIR, 64-битный signed выход HWIR и RTL. Отдельно проверить `(new byte[(n & 255) + 1]).GetLongLength(0)` при n=255 с ожидаемым 256. Target owner закрепляет расписание, Host/Linux предоставляет независимое наблюдение.
- [ ] NotRun. Проверить отказ на `GetLongLength(1)`, `GetLongLength(-1)`, динамическую ось, receiver после приведения к `Array`, alias, escape, неподтверждённый или чрезмерный extent. Повторить прежние Int32 shape и zero-read сценарии вместе с независимой проверкой их pins.

## T29/RW48 · Busy start

- [ ] SourceReviewed, BuildConfirmed. Core `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-03061214--live-step-busy-start--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 0 ошибок, 6324 предупреждения.
- [ ] NotRun. Для cooldown=1 и cooldown>1 проверить сохранение всех выходов при disabled, включая gap и retired предыдущего фронта. Снять start после последнего countdown, оставить enabled на один такт и сверить полный idle Q с предыдущим состоянием. Только явный последующий запуск даёт ровно один fetch. Для прежних профилей сверить прежние SHA планов, для превышения 4096 фронтов ожидать FG03-LIVE-STEP.
- [ ] NotRun. CPU/Host передаёт ordinary `Cpu.Step` request и same-attempt STA/NOP capture с образом 64 KiB, точными BIR/effect map pins и независимыми ожиданиями. Владелец цели закрепляет серийный `CpuWindowTarget`. Выполнить `pipeline preview-cpu-step --request <file> --request-sha256 <pin> --cpu-input <file> --cpu-input-sha256 <pin> --step-bus-plan busy-start`. Сверить STA и NOP, `start=1` на disabled и enabled активных фронтах, отсутствие смены PC/A или дополнительного запроса до штатной границы, единственный store STA, один retirement на запуск и штатный запуск после cooldown. Сравнить независимые эффекты с профилем sta-nop.
- [ ] NotRun. Host/Linux утверждает существующий профиль для точного плана busy-start, закрепляет `iverilog`/`vvp` и capture. После перезапуска выполнить `pipeline inspect-cpu-step-rtl` с request/input/host/capture pins по [очереди live EXT03](#t29rw48--live-step-ext03-capture-v1). Для отрицательной проверки изменить ответ после активного фронта, bus write или retirement в наблюдении и независимо закрепить изменённый вход. Ожидается отказ на несовпадающей трассе. Отдельно повторить штатный wrong-response профиль, где start retry и reset имеют прежний контракт.

## T29/RW48 · Live Step CIRCT v1

- [ ] SourceReviewed, BuildConfirmed. Core `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be` + [локальные изменения](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-030614--live-step-circt-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 951 предупреждение, 0 ошибок. T29/RW48 FG-03/06/12/14. Выполнение команд, EDA, обмен, перезапуск, холодное чтение и parity — NotRun.
- [ ] NotRun. CPU/Host передаёт ordinary C# request с точным Step и закреплёнными Linux path/SHA firtool, CPU input той же попытки, начальные 64 KiB, независимые STA/NOP frames и expectation SHA. Владелец цели предоставляет серийный календарь. Для трёх вызовов `pipeline` общий набор `--request <json> --request-sha256 <pin> --cpu-input <json> --cpu-input-sha256 <pin> --step-bus-plan parity-reset`. Сначала `inspect-cpu-step-mlir`. Сверить HWIR и native RTL с `preview-cpu-step`, сохранить contentDigest MLIR и liveStep.planSha256. Проверить reset с enable и start, единственный fetch до hold, смену start при hold, отмену запроса disabled reset, повторный fetch по исходному PC, обе ветви и единственный store STA.
- [ ] NotRun. Host/Linux для `export-cpu-step-circt` добавляет `--producer-image-sha256 <pin> --producer-source-snapshot-sha256 <pin> --expected-hwir-sha256 <pin> --expected-mlir-sha256 <pin> --expected-plan-sha256 <pin> --clocked-firtool <absolute-linux-path> --workspace <absolute-directory>`. Ожидается audited v2 до 8 MiB с контекстом liveStep, версией и двумя аудитами. Сменить по одному HWIR/MLIR/plan, путь и pin инструмента, ожидать отказ до выдачи SV. Повторить ordinary и packed clocked v1/v2 без контекста.
- [ ] NotRun. CPU предоставляет отдельный `circuitweave.clocked-expectations/v1` со всеми входами и Q после каждого rising edge и SHA фактического export. После перезапуска `inspect-cpu-step-circt` с общими входами, обоими producer pins и `--export <json> --export-sha256 <pin> --expected <json> --expected-sha256 <pin>`. Сравнить native RTL и HWIR побайтно, ClockedParityExecution.Prepare должен восстановить тот же plan SHA по независимым значениям. Подменить attempt, profile, CPU input, tool audit, native RTL, один hold или выход request, обновив внешний pin изменённого файла. Ожидается отказ. Для parity-reset отсутствие expected отклоняется. Для busy-start без таблицы ожидается expectations=NotRun.
- [ ] NotRun. По [парному плану](roadmap/CWFunctionalGapPlan/architecture-4-circt.md) передать те же export и expected в `prepare-clocked-parity`, Host/Linux утверждает план, iverilog/vvp и два раздельных запуска. Проверить совпадение обеих трасс с oracle и холодный `reopen-clocked-parity`. Изменённый plan при сохранённом liveStep должен получить отказ уже на подготовке. CandidateOnly, публикация и квалификация NotRun.

## T29/RW48 · Live Step paired replay v1

- [ ] SourceReviewed, BuildConfirmed. Release CLI `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 2694 предупреждения, 0 ошибок. Исходная ревизия и локальные blobs в [handoff](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-03061214--live-step-paired-replay-v1--proposed). Исполнение и квалификация NotRun.
- [ ] NotRun. CPU/Host и владелец цели предоставляют закреплённые STA/NOP request, capture одной попытки, начальную память, oracle и серийную цель с read latency 1 и >1. Для `pipeline preview-cpu-step --step-bus-plan reset-stale-fetch` с request/input pins проверить pending fetch, stall с start=1, отмену enabled reset в слоте ожидаемого ответа и старый байт на disabled/active idle. Сравнить все Q с чистыми переходами, отсутствие fault, write и retirement, повторный fetch по исходному PC и один принятый store рабочей последовательности. При latency=0 ожидается FG03-LIVE-STEP. Подмена stale edge, ignored store, hold либо повторной выдачи должна расходиться с независимыми ожиданиями.
- [ ] NotRun. После [экспорта](#t29rw48--live-step-circt-v1) и независимых симуляций Host/Linux закрепляет профиль и receipt. В новом процессе выполнить `pipeline reopen-cpu-step-parity` с полным набором аргументов `inspect-cpu-step-circt`, включая expected и его внешний SHA, добавив `--host-profile <absolute-json> --host-profile-sha256 <pin> --receipt <absolute-json> --receipt-sha256 <pin>`. На одной попытке ожидаются совпадение обоих RTL с oracle, исходные clock, plan, matchedEdges и разные invocation SHA. Сверить с `reopen-clocked-parity`. Подменить attempt/profile при том же HWIR, один отклик, approved clock, invocation, receipt второго запуска или транскрипт версии инструмента, отдельно пересчитав внешний SHA изменённого файла. Ожидается отказ до отчёта Matched. Повторить без каждой из пар входов, ожидать отказ. Для обеих reset-проб отсутствие expected отклоняется и при inspect.

## RW54 · Shared write lane recheck

- [ ] FG-07/11/14 · SourceReviewed, BuildConfirmed в той же сборке CLI. NotRun. Владелец Core Memory предоставляет закреплённый BIR, target и retained plan для [C618](#c618--fg-0711--guarded-ram-write-lanes). Через штатный `csharp-hls produce` проверить свежую и retained аллокацию и повтор prepared DSE. Две взаимоисключающие записи в одном банке и фазе должны делить линию при точных address/data, guard, входной и выходной версии. В паре с тремя записями проверить также первую против третьей. Подмена site, lane, версии, guard, пересечение или неизвестная дизъюнктность не должны дать совместное размещение. Сравнить отдельную и общую схему по независимому oracle при обоих false, RAW/WAR/WAW, stall и reset. Отдельно открыть пару через `ram-guarded-pair-replay-v1` с pinned BIR. Структурный reader без BIR должен сохранить FG11-WRITE-LANE-PROOF.

## FG-16 · Constant empty array shape

- [ ] SourceReviewed, BuildConfirmed в той же сборке CLI. NotRun. Core Frontend через `csharp-hls produce` на обычном pinned scalar request проверяет fresh и owned local `new int[0]`, `new int[0] { }`, `new int[] { }` с точным Int32 zero в Roslyn. Сравнить с CLR oracle для Length, LongLength, Rank, GetLength, GetLongLength, GetLowerBound, GetUpperBound на оси 0, включая верхнюю границу −1. В BIR ожидается скалярная проекция без RAM. Проверить отказ на чтение [0], запись, ref, alias, escape, другую ось. Инициализатор с вычислением или непустая таблица должны сохранять вычисление на прежнем пути либо получить штатный отказ. Повторить динамические размеры 0 и 256 и выход за предел 256.

## T36/RW54 · Guarded RAM pair trace v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 951 предупреждение, 0 ошибок. Core `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be` с [локальным diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-04071114--guarded-pair-trace-v1--proposed).
- [ ] NotRun. Владелец kernel предоставляет request, retained BIR, две физические реализации и независимо закреплённые vectors с ABI inputs, resultBits, banks, fields и упорядоченными writes. После перезапуска использовать команду из [фазы 04](roadmap/CWFunctionalGapPlan/04-loop-banking.md#t36rw54--fg-04071114--холодная-трасса-пары). Сверить первую запись, вторую, оба false одной линии, hold непосредственно перед commit, reset незавершённой транзакции, same-value store и непрерывность версий при промежуточном чтении. Проверить отказ на неверный порядок/адрес/данные или лишнюю запись, ожидаемый образ, pin пары, недостаточное покрытие, превышение 4096 фронтов. Повторить прежний replay без vectors. Host/Linux предоставляет независимые RTL трассы.

## T29/RW48 · Live Step store stall

- [ ] SourceReviewed, BuildConfirmed в той же сборке CLI. NotRun. `pipeline preview-cpu-step --step-bus-plan store-stall` с закреплёнными request/CPU input одной попытки. Владелец цели предоставляет серийный календарь, CPU — независимые ожидания STA/NOP и отдельную таблицу фронтов. Сверить стабильные address/data/request/write при изменении start/ответа, один разрешённый store, hold после store, штатный retirement, прежний NOP. В `inspect-cpu-step-circt` отказ без expected и при подменённом фронте. Host/Linux предоставляет две отдельные трассы для `reopen-cpu-step-parity`. Для общего paired SDK проверить отказ до staging на неверный ID инструмента, pin или версию короче четырёх, длиннее 128 либо содержащую управляющий символ, и одинаковое решение cold reader.

## FG-16 · Framework empty array shape

- [ ] SourceReviewed, BuildConfirmed в той же сборке CLI. NotRun. Core Frontend через `csharp-hls produce` с закреплённым scalar kernel сверяет `System.Array.Empty<int>().Length`, `LongLength`, `Rank`, обе границы и dimension queries на оси 0 с CLR oracle. Проверить `using static`, типизированные скаляры в BIR, отсутствие массива, отказ на alias/escape, чтении, неверной оси и подменённом методе с тем же именем. Для structured helpers зафиксировать границу допуска отдельно.

## T36/RW54 · Guarded RAM RTL plan v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-071114--guarded-ram-rtl-plan-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 951 предупреждение, 0 ошибок.
- [ ] NotRun. Владелец kernel передаёт независимые vectors предыдущего trace и две pinned схемы. Выполнить штатный `csharp-hls produce --result-format ram-guarded-pair-rtl-plan-v1` с теми же pins, BIR store и vectors, как в [trace](#t36rw54--guarded-ram-pair-trace-v1). Для каждой схемы сверить ABI inputs, точные RTL bytes и SHA, отдельные plan/clock/harness/driver pins, reset во время работы, hold с предыдущим result и valid, valid на retirement с независимым resultBits. Проверить, что подмена входа, результата, HWIR/RTL pin либо превышение лимита отклоняются. Сравнить повторный вывод до поля invocation. Повторить старые replay и trace.
- [ ] NotRun. Host/Linux утверждает обе пары (RTL, scenario), iverilog/vvp и раздельные запуски EXT03. Проверить все return/valid samples против плана. Артефакты содержат только штатные выходы. Для независимого сравнения внутренних сигналов нужен отдельный закреплённый профиль RTL-наблюдения bank/lane/enable/address/data до фронта, с проверкой памяти после фронта. Сверить same-value captures результата/полей и ожидаемый отказ при захвате до commit на уровне HWIR. Для FG-16 отдельно повторить source closure при `using static` и скобках вокруг `Array.Empty<T>()` по [очереди](#fg-16--framework-empty-array-shape).

## T36/RW54 · Guarded RAM RTL receipt reader v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-111314--guarded-ram-rtl-receipt-reader-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 951 предупреждение, 0 ошибок.
- [ ] NotRun. Владелец kernel предоставляет независимые vectors/v2 с чередующимся BIR порядком записей двух банков в одном commit, оба исхода одной общей линии и оба false. Повторить `csharp-hls produce --result-format ram-guarded-pair-rtl-plan-v1` с прежними pins и файлами. Проверить отказ на перестановке BIR order при v2 и приём прежней сортировки bank/order при v1. Использовать узкие signed входы и результаты как битовые UInt64 по ширине порта.
- [ ] NotRun. Host/Linux закрепляет профиль и оба сценария, выполняет `csharp-hls prepare-guarded-ram-rtl --plan <json> --plan-sha256 <pin> --vectors <json> --vectors-sha256 <pin> --host-profile <json> --host-profile-sha256 <pin>`. В каталоги shared/separate передать точные vectors.json и candidate.sv, запустить независимый EXT03 через approved bridge с выданными запросами. В новом процессе выполнить `csharp-hls inspect-guarded-ram-rtl` с теми же входами и `--shared-capture <json> --shared-capture-sha256 <pin> --separate-capture <json> --separate-capture-sha256 <pin>`. Сверить independent returns по первым valid, reset/hold samples, 8 различных tool invocation SHA, RTL и clock/plan pins каждой стороны. Подмена resultBits, второго запуска, RTL или части raw stdout при отдельном pin должна дать FG14-GUARDED-RTL. Область return-valid, внутренние записи RTL и квалификация NotRun.
- [ ] NotRun. По Core/HB проверены tracked samples, artifacts, TempEnv, Legacy и точный Actual8080 source path, подходящий ordinary same-attempt STA/NOP request/capture не найден. Владельцы CPU/Host предоставляют request, image/capture и независимые expectations, владелец цели предоставляет серийный календарь. Для C624 отдельный вход CPU/SEM — закреплённые смешанные векторы и соответствующий Core admission. Для RW54 недостаёт kernel oracle, pinned pair и двух Host/Linux captures.

## T36/RW54 · Guarded RAM RTL Host capture v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-111314--guarded-ram-rtl-host-capture-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 2122 предупреждения, 0 ошибок.
- [ ] NotRun. Владелец kernel передаёт независимые vectors/v1 или v2 и закреплённые планы shared/separate. Host/Linux утверждает bridge, profile и рабочие каталоги, размещает в каждом точные vectors.json и candidate.sv, вызывает `CSharpHlsCompileService.CaptureGuardedRamRtlAsync(planPath, planSha256, vectorsPath, vectorsSha256, hostProfilePath, hostProfileSha256, approvedBridge, token)`. Закрепить оба возвращённых JSON. После перезапуска сверить через `csharp-hls inspect-guarded-ram-rtl` по [очереди reader](#t36rw54--guarded-ram-rtl-receipt-reader-v1). Для положительного случая проверить оба независимых журнала, reset после пробного запуска, hold до commit и после valid, точные return bits для каждой транзакции.
- [ ] NotRun. При одинаковом ожидаемом результате подменить вход запуска на одной стороне, удалить hold, добавить reset или лишний фронт между транзакциями и независимо закрепить изменённый план, профиль и векторы. Ожидается отказ подготовки по форме сценария или ABI. При несовпадении staged bytes второй схемы отказ до первого запуска. Отдельно проверить отмену, подмену receipts, лимит длины дочернего пути EXT03 и Linux access. Область return-valid, независимые внутренние записи RTL остаются отдельным входом.

## FG-16 · Framework empty array structured helpers

- [ ] SourceReviewed, BuildConfirmed в той же сборке CLI. NotRun. Core Frontend через `csharp-hls produce` с обычным pinned scalar request проверяет структурированную ветку с `Array.Empty<int>().Length` и `GetUpperBound(0)`. Сверить оба достижимых исхода по независимому CLR oracle, исходный порядок остальных выражений и скалярный BIR. Подменить точный framework метод, ось, тип элемента или добавить эффект в соседнем выражении. Действующие проверки отказа должны сработать.

## T36/RW54 · Guarded RAM write probe v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` + [локальный diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-071114--guarded-ram-rtl-write-probe-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 951 предупреждение, 0 ошибок.
- [ ] NotRun. Владелец kernel передаёт независимые vectors/v2 и пару pinned `v1-r1w1/v1-r1w2` с общим банком до 16 байт. Тот же вызов [guarded RTL plan](#t36rw54--guarded-ram-rtl-plan-v1) с `--result-format ram-guarded-pair-write-probe-plan-v1`. В выбранном банке пройти каждый guard и оба false, включая запись прежнего значения, разные адреса и разные данные. Сверить exact native prefix, canonical HWIR, стабильную регенерацию wrapper, размер банка, упаковку cw_write_N и возвраты. На reset и disabled rising ожидать нулевой event, на low между фронтами предыдущий event. При двойном разрешении проверить отказ, даже если итоговый байт совпал. Отдельно закрепить и подменить только wrapper, HWIR, размер банка, packed event, адрес, данные или порядок наблюдений. Ожидается отказ. Старый return-valid plan по-прежнему должен открываться без probe.
- [ ] NotRun. Host/Linux утверждает bridge и две пары инструмент/сценарий. Разместить probe RTL как candidate.sv каждой стороны и вызвать `CaptureGuardedRamRtlAsync`, затем холодный `csharp-hls inspect-guarded-ram-rtl` с закреплёнными захватами. Проверить байты и весь упорядоченный поток событий выбранного банка, включая stall/reset, совпадение обеих схем с oracle и отказ на втором запуске из иной попытки. RTL publication, другие банки и квалификация остаются отдельными проверками.

## FG-16 · Constant zero-initialized array

- [ ] SourceReviewed, BuildConfirmed в той же сборке CLI. NotRun. Core Frontend через `csharp-hls produce` сверяет fresh `(new int[3])[2]`, owned local `var a = new int[3]; return a.Length + a[2];` и границу длины 256 с CLR oracle и скалярным BIR без памяти. Проверить переход от значений 0 и 255, отказ при чтении элемента 256, размере 257, alias, escape, ref и записи. Для непустой таблицы с инициализатором сохранить прежний путь. Для `new int[0]` сохранить допустимую форму и отказ на чтении.

## T36/RW54 · Guarded RAM CIRCT MLIR v1

- [ ] NotRun. Владелец kernel и Core Memory предоставляют небольшой cyclic RAM kernel, ту же закреплённую пару `v1-r1w1/v1-r1w2`, BIR store и независимые vectors предыдущего trace. Штатный `csharp-hls produce --result-format ram-guarded-pair-circt-mlir-v1` с остальными аргументами [guarded trace](#t36rw54--guarded-ram-pair-trace-v1). Сверить общие BIR/request/snapshot pins, разные HWIR/native SV и MLIR SHA. Проверить сохранение всех приватных Q и двух зарегистрированных портов, общий rising clock, active-high reset с приоритетом над enable, hold, RAW и guards. Отдельно повторить прежние packed transition и live Step lowering. При превышении 512 узлов, 128 регистров, подмене enable/clock, лишнем выходе или недопустимой операции ожидать типизированный отказ HWC0710.
- [ ] NotRun. После перезапуска выполнить `csharp-hls inspect-guarded-ram-circt-mlir --report <absolute-json> --report-sha256 <pin> --pair-pins <absolute-json> --pair-pins-sha256 <pin> --vectors-sha256 <pin>`. Сравнить побайтно native SV и MLIR обеих схем, проверив port order и закреплённые stage pins. Сменить порт/ширину, MLIR, native байт, HWIR или набор vectors, отдельно закрепив подменённый отчёт. Ожидается отказ. Внешний firtool export, native/CIRCT parity и квалификация NotRun до отдельного Host/Linux witness.

## T36/RW54 · Guarded RAM CIRCT SV v1

- [ ] NotRun. Владелец kernel предоставляет тот же закреплённый guarded RAM request, pair pins, vectors и отчёт `ram-guarded-pair-circt-mlir-v1`. Host/Linux предоставляет approved workspace, абсолютный firtool с qualified release SHA в request и pins producer. Повторить все аргументы MLIR produce с `--result-format ram-guarded-pair-circt-sv-v1 --ram-circt-mlir-report <absolute-json> --ram-circt-mlir-report-sha256 <pin> --clocked-firtool <absolute-linux-path>`. Проверить две отдельные записи audited v2, контекст guardedRam для каждой стороны, точные native/CIRCT SV, два аудита firtool каждой стороны и ограничения байтов. Смена HWIR/MLIR второй стороны, firtool или report pin должна получить отказ до первого исполнения инструмента. Повторить ordinary, packed и live Step для прежних форматов.
- [ ] NotRun. Открыть в новом процессе `csharp-hls inspect-guarded-ram-circt-mlir --report <absolute-json> --report-sha256 <pin> --pair-pins <absolute-json> --pair-pins-sha256 <pin> --vectors-sha256 <pin> --sv-export <absolute-json> --sv-export-sha256 <pin>`. Сравнить обе стороны с повторно полученным HWIR, native SV и MLIR. Переставить стороны, заменить MLIR/байты, side tag, producer pin, чужой audit/path, подменить одну v2 и независимо закрепить изменённый отчёт. Ожидается отказ. Сравнение наблюдений native/CIRCT требует отдельного утверждённого плана и независимых трасс, публикация и квалификация NotRun.

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` + [локальный diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-061114--guarded-ram-circt-sv-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 1023 предупреждения, 0 ошибок.

## T36/RW54 · Guarded RAM native/CIRCT parity v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` с [рабочим diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-061114--guarded-ram-nativecirct-observation-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 951 предупреждение, 0 ошибок.
- [ ] NotRun. Владелец kernel предоставляет независимые vectors и два checkpoint, Host/Linux предоставляет утверждённые firtool, Icarus/vvp и bridge. Для `csharp-hls prepare-guarded-ram-circt-parity` закрепить --plan, --vectors, --host-profile, --report, --pair-pins и --sv-export с отдельным --<имя>-sha256 для каждого. Сверить четыре запроса и один сценарий для native и CIRCT каждой схемы. Смена snapshot, BIR, stage pin, native RTL или side в bundle должна дать отказ до запуска.
- [ ] NotRun. В четырёх утверждённых каталогах заранее разместить точные vectors.json и candidate.sv. Выполнить `CaptureGuardedRamCirctParityAsync` через approved bridge. После перезапуска передать четыре сырых наблюдения с pins в `csharp-hls inspect-guarded-ram-circt-parity` по штатному help. Сверить return/valid при reset, hold и retirement, раздельные 16 tool invocation SHA; отказ на дублирующемся запуске, подмене RTL, чужом plan и изменённом output sample. Уровень CandidateOnly, область return-valid. Наблюдение записей через CIRCT требует отдельного профиля.

## T36/RW54 · Guarded RAM CIRCT write probe MLIR v1

- [ ] NotRun. Владелец kernel предоставляет тот же закреплённый pair pins, independent vectors/v2, native write-probe plan и обычный CIRCT MLIR report. Host предоставляет профиль с SHA плана. Выполнить `csharp-hls prepare-guarded-ram-circt-probe` с файлом и SHA для --plan, --vectors, --host-profile, --report и --pair-pins. Сверить canonical HWIR и ABI, номера банка, ширины и порядок cw_write_N, 0, 1, 6, 7 и 16 наблюдаемых ячеек в пределах объявленного профиля. При нуле, частичном или чрезмерном банке, иной схеме, изменённом HWIR или probe output pin ожидается отказ. Существующий обычный MLIR должен совпасть побайтно в прежнем вызове.
- [ ] NotRun. Для утверждённого firtool сверить внешним запуском i10 для каждой ячейки. Контрольные случаи включают оба guards по одному, оба false, повторный active mux и сохранение прежних данных в ячейке. На reset/disabled rising ожидается ноль, на low сохраняется предыдущее значение probe Q. Обе структуры сверить с native write probe и независимыми vectors; запуск, публикация и квалификация отдельные.

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` + [локальный diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-061114--guarded-ram-circt-write-probe-mlir-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 1023 предупреждения, 0 ошибок.
## T36/RW54 · Guarded RAM CIRCT write probe SV v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` и [рабочий diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-061114--guarded-ram-circt-write-probe-sv-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, последняя сборка 952 предупреждения, 0 ошибок.
- [ ] NotRun. Владелец kernel передаёт исходный RAM request и закреплённые vectors/v2, пару checkpoint и plan. Host/Linux предоставляет утверждённые firtool и workspace. Выполнить `csharp-hls export-guarded-ram-circt-probe` с входами prepare по help и закреплёнными --probe, --request, --clocked-firtool, --workspace. После перезапуска выполнить `csharp-hls inspect-guarded-ram-circt-probe` с теми же входами и закреплённым --sv-export. Сверить точные байты, два разных workdir, HWIR/MLIR/SV pins, порядок и ширину probe outputs. Подмена probe, request/target, SV, audit, перестановка сторон или неканонический JSON с новым SHA должны дать FG14-GUARDED-CIRCT-PROBE. Отдельно подключить инструментированный SV к четырём EXT03 наблюдениям и сверить записи с независимой трассой, включая duplicate и disabled edge.

## FG-10 · Fixed-point replay retirement

- [ ] SourceReviewed, Release CLI BuildConfirmed той же конфигурации. NotRun. Владелец kernel предоставляет pinned request и независимые векторы, владелец цели предоставляет target/schedule. В штатном `csharp-hls produce` с fixed-point профилем проверить reset-only и accepted-then-reset без retirement при согласованных pins. Ожидается FG10-FIXED-REPLAY. Тот же HWIR для независимого вектора с одним enabled retirement должен дать Matched и Retired=1. Добавить отрицательное неделимое signed произведение для различения floor и округления к нулю.

## FG-12 · Live Step post-store response

- [ ] SourceReviewed, Release CLI BuildConfirmed той же конфигурации. NotRun. CPU/Host предоставляют pinned request, Actual8080 STA/NOP capture, начальный образ и отдельные ожидания SEM1/SEM2, владелец цели закрепляет serial target. Для `pipeline preview-cpu-step --step-bus-plan post-store-response` сравнить допущенные STA→NOP и STA→NOP→STA→NOP, на всех оставшихся фронтах первой STA подать устаревший ответ, сверить held Q, один commit, один retirement, PC/A и образ. При NOP-first ожидается отказ на capture/BIR до построения RTL, в зависимости от наличия переданных артефактов. Повторный start и неверный активный ответ остаются отдельными проверками T29/RW48.
## T36/RW54 · Guarded RAM CIRCT write probe parity v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` и [рабочий diff](roadmap/RepairPlan/handoff-core-hb.md#t36rw54--fg-061114--guarded-ram-circt-write-probe-parity-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 952 предупреждения, 0 ошибок на этапе parity.
- [ ] NotRun. Владелец kernel предоставляет закреплённый RAM request, pair pins, оба checkpoint и независимые vectors/v2 с перекрывающимся адресом банка, каждым guard по отдельности и обоими false. Host/Linux предоставляет approved firtool/Icarus/vvp и bridge. После pinned SV export выполнить `csharp-hls prepare-guarded-ram-circt-probe-parity` с входами inspect-guarded-ram-circt-probe по help. Сверить четыре workspace, native wrapper top и исходный CIRCT top, одинаковые plan/clock/vector pins в каждой паре и отдельно построенные harness/driver pins.
- [ ] NotRun. Разместить четыре пары точных candidate.sv и vectors.json по указанным путям, выполнить `CaptureGuardedRamCirctProbeParityAsync` и сохранить сырые captures с отдельными pins. После перезапуска вызвать `csharp-hls inspect-guarded-ram-circt-probe-parity` с четырьмя --<side>-capture/--<side>-capture-sha256. Сверить данные, адрес, выбранный guard, ноль на reset/disabled, удержание на low, порядок записей, return/valid и 16 отдельных tool audits. Подмена receipt, top, RTL, вектора, tool pin, reused capture или любой packed output должна дать FG14-GUARDED-CIRCT-PARITY. Уровень CandidateOnly, область return-valid-write-probe.

- [ ] NotRun. По A01 kernel owner закрепляет отдельно наблюдаемый итоговый образ банка для каждой из четырёх RTL, включая запись прежнего значения. Host/Linux снимает post-edge память, Core сверяет её с независимым oracle и write probe. Владелец цели и Host/Linux закрепляют mapped netlist и отчёт привязки общих и раздельных линий на одинаковых constraints. Для изменённого netlist или pin проверить отказ на несовпавших pins цепочки RTL → netlist → report.

## FG-12/T29 · Unsupported opcode domain

- [ ] SourceReviewed, acceptance NotRun. Владелец CPU/Host предоставляет pinned request, STA/NOP capture, исходный 64 KiB образ и независимые ожидания, владелец цели предоставляет serial calendar. Штатный `pipeline preview-cpu-step --step-bus-plan unsupported-opcode`. На первом сертифицированном fetch локально проверить все 254 байта вне 0x00/0x32, включая 0x01 и 0x2F. Disabled edge удерживает состояние, на enabled edge возникает sticky fault без записи, запроса и retirement, повторный start не меняет архитектурное состояние. При изменённом HWIR, который принимает иной opcode, ожидается FG03-LIVE-STEP. У внешнего плана прежний 0xFF, для него отдельно механизм reset/restart и сравнение точных байтов плана.

## FG-16 · Initialized SZ table Int64 shape

- [ ] SourceReviewed, acceptance NotRun. Владелец kernel предоставляет pinned source request и независимые ожидания, владелец цели предоставляет фиксированное расписание и target. Через штатный `csharp-hls produce` проверить свежий и локальный nonempty scalar SZ table, смешанные .LongLength и .GetLongLength(0) с индексом и .Length, включая checked Int64 потребителя. Typed BIR/HWIR должны сохранять Int64 и выдавать точную длину. Для axis != 0, неизвестного axis, подмены символа, alias/escape, записи, неподдержанного типа или jagged в новом long-query профиле ожидается прежний отказ Roslyn admission.
- [ ] Release CLI BuildConfirmed для FG-12 и FG-16. Core и конфигурация те же, что в [T36/RW54](#t36rw54--guarded-ram-circt-write-probe-parity-v1). Полная очередная пересборка затронутых проектов дала 3895 предупреждений, 0 ошибок. Рабочие blobs LiveCpuStepReplay `480f6b4d0df904a8b27699e1c6b48f9798b4005d`, OwnedConstantLookup `4acca5db8c0c1a1b94c2d91166f77c433c22a5cc` и Shape `94e57ed5d5fcf366954f3ea1e16058731cb3efbe`.
## FG-12/T29 · Early high-byte response

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. CPU/Host передают закреплённый STA-first request/capture, 64 KiB образ и независимые SEM ожидания. Владелец цели закрепляет serial RAM read latency 1 и отдельно >1. Выполнить `pipeline preview-cpu-step --step-bus-plan early-high-response`. На фронте high slot + latency − 1 подать верный старший байт из памяти, проверить полный hold на disabled edge и sticky fault без записи, запроса и retirement на enabled edge; в штатный срок подать этот же байт со start, затем проверить reset/restart с исходного PC. Чистая ветвь должна сверить PC/A/образ по независимому вектору. Нулевая latency, отсутствие доказанного high read или другая закреплённая таблица дают отказ. Для native выполнить capture/inspect по существующему Host v1. Для CIRCT закрепить независимую таблицу наблюдений и выполнить export/inspect/reopen. Внешний запуск, обмен и холодное открытие NotRun.

## T29/RW48 · NOP-first admission

- [ ] Blocked. Действующий `pipeline preview-cpu-step` требует начальную STA: supplied artifacts используют StorePins кадра 0, derivation требует opcode 0x32, frontend вызывает RequireSemVector для нулевого STA, verifier использует schedules[0]. Владелец CPU/Host предоставляет отдельный NOP→STA capture, исходный 64 KiB образ, упорядоченные SEM1/SEM2 ожидания и независимые pins; владелец цели предоставляет serial calendar. Core должен отдельно допустить новый SEM-профиль и выбрать STA calendar, сохранив прежние входы и bytes. Текущий ожидаемый отказ на этапе capture/BIR. STA→NOP→STA остаётся возможным сценарием проверки post-store-response с прежним STA-first guard.

## T36/RW54 · Guarded RAM CIRCT probe SV ABI

- [ ] SourceReviewed, Release CLI BuildConfirmed, external acceptance NotRun. Владелец kernel передаёт независимые probe inputs, Host/Linux предоставляет фактический qualified firtool SV для обеих аллокаций. Через `export-guarded-ram-circt-probe`, `inspect-guarded-ram-circt-probe` и probe parity сверить соответствие ANSI header top и полному набору имён, направлений и ширин scenario, включая cw_write_N. Сгруппированные объявления и комментарии допустимы в bounded формате. Удалённый, повторный, добавленный или суженный порт, изменённое направление, развёрнутый range либо иной top должны дать отказ до EXT03 даже при пересчитанных descriptive pins.
- [ ] NotRun. Core RAM/Orchestration предоставляет pinned BIR и обе retained allocations для независимого восстановления привязки Store.Step/Phase к physical enabled edge. Нынешний writer подтверждает Step/Phase через BIR; внешний cold reader связывает packed samples с закреплённым планом и проверяет порядок/данные событий. Для следующей ступени смещение события на другой enabled edge при новом плане должно дать отказ холодного reader по независимой карте. Учесть старт без commit, issue/prep phases, hold и финальный bypass.

## FG-16 · Initialized rectangular Int64 shape

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel передаёт pinned scalar kernel и CLR oracle, владелец цели — fixed schedule/target. `csharp-hls produce` и semantic closure `pipeline qualified-candidate` проверить на exact local/fresh rank 2..4, constant initializer, суммарно до 256 элементов, включая 2×2 с `GetLongLength(1) + LongLength` = 6. Сохранить Int64 и lookup значения исходных элементов. Отказ на неверной/динамической оси, dynamic rectangular extent, jagged, alias/escape, записи, превышении 256 и подмене receiver. Повторить прежние SZ/Int32 профили.

- [ ] Release CLI BuildConfirmed для трёх новых изменений. Core `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` плюс рабочий diff. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, последняя сборка 952 предупреждения, 0 ошибок.
## T36/RW54 · Guarded RAM probe cold timing receipt

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel передаёт исходный pinned RAM request, write-probe plan и independent vectors/v2; Core RAM/Orchestration предоставляет snapshot-bound stage store с общим BIR и обеими архитектурными/HWIR ревизиями. После перезапуска `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v1 --ram-pair-check-plan <absolute-json> --ram-pair-check-plan-sha256 <pin>` с теми же pinned request, producer, pair, vectors и store по help. Сверить timing receipt, оба stage lineage и точный raw plan SHA. Два invocation GUID могут различаться между запусками; их отсутствие, дубли или malformed значения приводят к отказу.
- [ ] NotRun. Перенести записанный cw_write_N на иной разрешённый фронт при тех же адресе/данных и независимо пересчитать descriptive plan/clock/tool pins. Ожидается FG14-GUARDED-PLAN-TIMING до внешнего запуска. Проверить disabled hold, launch без commit, обособленные issue/prep phases, финальный bypass, отсутствие записи и reset. Отдельно подменить stage/BIR, bank, probe width, HWIR/RTL, вектор или лишнее поле. Сравнение должно опираться на заново восстановленный календарь, прежний сценарий нельзя использовать как oracle.
- [ ] NotRun. Host/Linux получает receipt и SHA отдельно от проверяемого плана. Выполнить probe parity prepare/capture/inspect с --probe-timing и --probe-timing-sha256; сверить четыре наблюдения, отметку timingScope=retained-allocation-bir и receipt pin. Подмена receipt, plan, контекста либо отсутствие одной опции должны отклоняться. Режим без receipt сохраняет прежнюю проверку закреплённого сценария. Публикация/квалификация отдельно.

## FG-12/T29 · Native edge expectations

- [ ] SourceReviewed, Release CLI BuildConfirmed, NotRun. Владелец CPU передаёт отдельно pinned full edge table `circuitweave.live-cpu-step-native-expectations/v1` для того же attempt, request/input, snapshot, architectural expectation, profile, top, plan/clock и точных HWIR/native RTL. Host/Linux предоставляет raw EXT03 capture и approved Host profile. Выполнить `pipeline inspect-cpu-step-rtl --expected <absolute-json> --expected-sha256 <pin>` с обычными pins. Сверить все входы, hold и Q на каждом крае, independentObservation=Matched, expectedSha256, audit и CandidateOnly. Подмена каждого поля, одного fault/hold sample, clock/sampling, port order/width либо вывод за пределы 8 MiB/160000 tokens должны дать T29-LIVE-STEP-RTL. Повторить без новой пары опций и с её половиной для совместимости и отказа.

## FG-15 · Direct static local helper

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel предоставляет pinned source request и независимый CLR oracle; владелец цели предоставляет fixed schedule/target. `csharp-hls produce` и `pipeline qualified-candidate` проверить на одну Compilation, root-block static local helper, точные параметры по ordinal и порядок вычисления named arguments. Проверить сохранение checked/unchecked, signedness и typed BIR, а также прежний немедленный делегат к этому же helper. Ожидается bounded отказ на capture, generic/ref/nested/recursive или delegate escape и подмену exact target/tree/source pin.
- [ ] Release CLI BuildConfirmed, Core `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` плюс рабочий diff, FG-15 resolver blob `5fb0329d0a9ada3378856a5184c35e97c30e98b8`. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, последняя сборка 1171 предупреждение, 0 ошибок.
## FG-06/09/14 · Elastic core CIRCT MLIR

- [ ] SourceReviewed, acceptance NotRun. Владелец kernel предоставляет pinned scalar request, fixed schedule с несколькими стадиями и independent ready/valid expectations. Вызвать `csharp-hls produce --result-format elastic-core-circt-mlir-v1 --architecture fixed --schedule <json> --schedule-sha256 <pin> --elastic-module <top> --elastic-stages <0..16> --stop-after rtl --clocked-rtl CandidateOnly`. Сверить canonical HWIR, native core/wrapper SHA, MLIR SHA, цепочку valid, latency, reset/enable и ширины. Проверить отказ на непроверенном FixedPipeline, смешении стадий, превышении 128 регистров, 512 узлов или 64 портов. SV export и parity требуют отдельного закреплённого контракта и Host/Linux.

## FG-15 · Static local sibling graph

- [ ] SourceReviewed, acceptance NotRun. Через `csharp-hls produce` и `pipeline qualified-candidate` проверить цепочку static local A→B в одном верхнем блоке обычного метода, общий exact lexical owner и typed BIR, повторное использование B, named arguments и CLR oracle. Владелец kernel предоставляет pinned request и независимые ожидания, target owner — fixed schedule. Проверить отказ на цикл, capture, escape, вложенные объявления, более 32 методов или 16384 операций. Повторить immediate delegate и прямой вызов.

## C593 · Compiler-axis full calendars

- [ ] SourceReviewed, acceptance NotRun. Сценарии из [C593](#c593--rw47t28-comparison-axes-v1). Для source/reference/options проверить оба календаря всех кадров после cold-open, нормализация только BIR intent. Дополнительное изменение latency, occupancy, II, слота, ресурса, dependence или retirement в любом кадре должно дать FG-CPU-WINDOW-TARGET до классификации оси. CPU/Host и target owner предоставляют закреплённые requests, обе пары checkpoint и независимые SEM ожидания.
- [ ] Release CLI BuildConfirmed для FG-06/09/14, FG-15 и C593. Core `d38521f22770cca437ebddb990a4979229842ebe`, tree `05e94df3dea2251b273f48f5be59a58435ce14fa`. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 6325 предупреждений, 0 ошибок. Функциональные проверки NotRun.
## FG-06/09/14 · Elastic core MLIR cold replay

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `d38521f22770cca437ebddb990a4979229842ebe`, tree `05e94df3dea2251b273f48f5be59a58435ce14fa` плюс рабочий diff CLI. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` дал 952 предупреждения, 0 ошибок, повторная инкрементальная сборка 0/0.
- [ ] NotRun. Владелец kernel предоставляет pinned source request и fixed multistage schedule, producer pins и первоначальный отчёт `elastic-core-circt-mlir-v1`. После перезапуска повторить штатный produce с --elastic-core-check-report и --elastic-core-check-report-sha256. Проверить восстановление производного FixedPipeline metadata после открытия ClockedCandidate, точные native core/wrapper/HWIR/MLIR и sidecar первоначального invocation, новый invocation в replay receipt. Отказать при изменённой цепочке valid, порядке портов, request/schedule/producer, wrapper, MLIR, исходном sidecar, лишнем поле или неполной паре опций. Фактический cold-open, SV export и Host/Linux observation NotRun.
- [ ] FG-12/T29 · Native edge expectations: NotRun. Проверить ожидаемую таблицу 4096 rising / 8191 samples и 23 порта в пределах 8 MiB с количеством токенов >160000. Новый лимит только для expected равен 8191*64+4096. Сохранить отказ при превышении лимита, подмене pin, malformed scenario, прежние лимиты host/capture. Владелец CPU предоставляет полную независимую таблицу.
## FG-06/09/14 · Elastic core CIRCT SV v1

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa` плюс рабочий diff [handoff](roadmap/RepairPlan/handoff-core-hb.md#fg-060914--elastic-core-circt-sv-v1--proposed). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` 1024 предупреждения, 0 ошибок.
- [ ] NotRun. Владелец kernel предоставляет pinned source request с явно закреплённым firtool, fixed schedule, первоначальный MLIR report и независимую таблицу готовности/valid/данных. Host/Linux утверждает executable и workspace. Повторить `csharp-hls produce --result-format elastic-core-circt-mlir-v1` с прежним набором options, --elastic-core-check-report и его SHA, --clocked-firtool, --expected-hwir-sha256, --expected-mlir-sha256. Сверить recompiled report, canonical HWIR, MLIR, native core/wrapper pins, prior handshake SHA и два firtool audit. Сохранить exact receipt pin. После перезапуска повторить с --elastic-core-check-sv и SHA; сверить восстановленный ABI ядра, top, ширины, направления, tool path, version stdout, audit и точные SV bytes. Холодное чтение должно работать без запуска инструментов на Windows.
- [ ] NotRun. Отказать при подмене report/request/schedule/producer, HWIR/MLIR pin, SV/top, отсутствующем/добавленном/повторном порте, изменённом tool pin, audit или receipt context даже с новым внешним pin. Проверить invalid options pair, legacy clocked profile и предел SV 1 MiB. Wrapper, parity, runtime и квалификация отдельные.
## FG-06/09/14 · Elastic core CIRCT wrapper pair

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `d38521f22770cca437ebddb990a4979229842ebe`, tree `05e94df3dea2251b273f48f5be59a58435ce14fa` плюс рабочий diff. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` 952 предупреждения, 0 ошибок.
- [ ] NotRun. Владелец kernel предоставляет pinned source/schedule/report, Host/Linux предоставляет approved core SV receipt и SHA. Через `csharp-hls produce --result-format elastic-core-circt-mlir-v1` с прежним replay и --elastic-core-check-sv + SHA, добавить --elastic-core-prepare-pair true. Сверить exact native/CIRCT combined RTL, оба wrapper/core SHA, единственное изменение provenance marker и общий ABI/top/architecture/handshake pins. Проверить отказ при другой версии report/receipt, подмене core или wrapper, неполной паре опций, лишнем marker, превышении inline бюджета.
- [ ] NotRun. SDK `ElasticHandshakePlan.ReplayTransfersWithPostEdges` на независимых ordered input/output tuples и pre-edge rows проверяет прежние counts, post-edge ready/valid и valid payload для 0,1,16 output stages, reset/flush, stall и simultaneous retire/accept. Проверить ошибочные pre-edge tuple/hold и полный drain. Для invalid payload требуется отдельное независимое полное наблюдение. Host/Linux paired EXT03 scenario, capture и import остаются следующей ступенью, внешний запуск NotRun.
## FG-06/09/14 · Elastic core CIRCT paired EXT03

- [ ] SourceReviewed, acceptance NotRun. Владелец kernel предоставляет pinned source/schedule/report, approved core SV receipt и независимый `circuitweave.elastic-core-pair-expectations/v1` с reportSha256, svReceiptSha256, transferInputs (original invocation и native wrapper pin) и полной таблицей 2N−1 EXT03 samples. Выполнить штатный `elastic-core-circt-mlir-v1` с cold SV и --elastic-core-prepare-pair true, --elastic-core-pair-expectations и SHA. Сверить общий plan/clock/harness/driver, combined RTL pins, 2..4096 фронтов, минимум один retirement. Проверить 0/1/16 output stages, reset при заполнении, stall, simultaneous retire/accept, полный drain. Для каждого low/high сравнить ready/valid и действительный tuple, при invalid payload независимо закрепить полную таблицу. Отказать при подмене одной pre/post строки, входа, tuple, schedule, report/receipt, clock/port/hex или недостижимом retirement.
- [ ] NotRun. Host/Linux утверждает profile `circuitweave.elastic-core-circt-host/v1`, plan artifact SHA, expectations SHA, native/circt RTL SHA, paths and binary/version pins Icarus/vvp. По плану разместить точные expectations.json и candidate.sv в отдельных native/circt каталогах. Вызвать `CaptureElasticCoreCirctPairAsync` с закреплёнными plan/expectations/host и approved bridge, сохранить два raw observations с отдельными pins.
- [ ] NotRun. После перезапуска повторить первоначальный produce с --elastic-core-pair-plan, --elastic-core-pair-host, --elastic-core-native-capture, --elastic-core-circt-capture и их SHA. Сверить весь заново построенный план с первоначальным, допустимо только новое currentInvocation. Сверить pre/post samples, два независимых runs, восемь tool audit, точный source/RTL/clock/harness/driver pin. Подмена, повтор capture, неправильный tool, неполная пара опций, missing/stale plan должны дать отказ. CandidateOnly, публикация/квалификация отдельно.
- [ ] Release CLI BuildConfirmed. Core `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa` плюс рабочий diff. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` 954 предупреждения, 0 ошибок. Внешние проверки NotRun.
## FG-08/09 · Dual elastic instance lineage

- [ ] SourceReviewed, Release CLI BuildConfirmed. Core `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa` плюс рабочий diff. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` 3350 предупреждений, 0 ошибок.
- [ ] NotRun. Владелец kernel передаёт pinned request/schedule, исходный `elastic-dual-v1` export и независимые expectations двух потоков. Через `csharp-hls produce --result-format elastic-dual-v1 --dual-elastic-lineage true --dual-elastic-export <absolute-json> --dual-elastic-export-sha256 <pin>` и прежние options повторить штатную компиляцию. Проверить точные instance paths, core instance paths, два разных ordinal/tag, child port direction/width/target, shared clock/reset, разные входы, гранты и общий выходной slot. Проверить имя prefix при конфликтующем top port. Выход legacy SV / JSON сопоставить побайтно при прежнем вызове.
- [ ] NotRun. При обычном dual replay и EXT03 добавить --dual-elastic-check-lineage с SHA. Отказать при подмене одного instance/tag/path/connection, root request/schedule, top, worker, handshake или mapping SHA даже при новом внешнем pin. Проверить отдельно stall обоих workers, reset, round-robin и наблюдаемое соответствие tag. Host/Linux предоставляет approved capture. Общий multi-root с RAM остаётся открытым.

## T18 · Bounded copy range subtraction

- [ ] SourceReviewed, Release CLI BuildConfirmed той же конфигурации, acceptance NotRun. Владелец kernel предоставляет pinned source request и независимый CLR oracle, target owner — RAM profile. Проверить штатный RAM transaction с `Array.Copy(src, 0, dst, 0, ((x & 7) + 8) - (y & 7))`, extent не менее 15, границы count 1..15 и snapshot чтение до записи, точные BIR guards, адреса и data. Проверить overlap, count 0 в другом доказанном диапазоне, signed/unsigned и проверенные checked случаи. Неупорядоченные диапазоны `(x & 7) - (y & 7)`, неподтверждённое переполнение, user overload и превышение 16 получают отказ, если отдельное доказательство не устанавливает границы.
## FG-12/T29 · Reset store profiles

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. CPU/Host предоставляют pinned STA-first request/capture/64 KiB image/SEM expectations, target owner — serial calendar. `pipeline preview-cpu-step --step-bus-plan reset-before-store` и `reset-after-store`. На первом достигнутом STA запросе проверить disabled reset локально и enabled reset в capture, полный reset Q, no duplicate request/write/retirement, restart с исходного PC/A. Для after-store проверить принятие единственного store перед reset и сохранение внешней памяти по независимой RAM model, для before-store — отмену записи по acceptance enable && !reset && request && write. Clean replay сверяет обычные frames по независимой таблице. Проверить отказ на недостижимый probe. Для native/CIRCT предоставить full edge expectations и approved Host capture. RTL controller Q не подтверждает сам по себе внешнюю RAM acceptance.

## FG-06/09/14 · Elastic compact EXT03 plan v2

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Через штатный paired produce добавить --elastic-core-compact-plan true с pinned expectations. Сверить v2 scenarioContract, vectorCount, обе RTL SHA и полный plan/clock/harness/driver SHA с v1 на коротком сценарии. Для 4096 rising / 8191 samples большой independent vector файл до 8 MiB хранится отдельно, inline plan <=512 KiB−2. Проверить Host capture и cold import без дубля vectors, подмену одного sample, count, ports, clock, mixed v1/v2 fields, неверную опцию и превышение inline/expectation limit. Kernel owner поставляет source/schedule/report/full oracle, Host/Linux — captures. Внешнее выполнение NotRun.

## FG-11 · Descending ROM stride

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel предоставляет pinned exhaustive ROM examples и независимые CLR values. Через штатный scalar/clocked/hierarchical CIRCT lowering проверить bounded ROM с 8-bit словами `32,28,24,20,...` и шагом −4, включая модульный переход через ноль. При меньшей стоимости выбирается typed sub(basis,scaled index); сложение и прежние варианты сохраняют приоритет при равной стоимости. Сверить все слова и OOB, signed/unsigned index/result widths, исходный canonical HWIR и native/CIRCT RTL. Для одного изменённого слова, неподтверждённого шага или более дорогой формы сохранить прежний decision plan. Host/Linux поставляет independent RTL observations.

- [ ] Release CLI BuildConfirmed для трёх изменений. Core `d38521f22770cca437ebddb990a4979229842ebe`, tree `05e94df3dea2251b273f48f5be59a58435ce14fa` плюс рабочий diff. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` 6352 предупреждения, 0 ошибок.

## FG-10 · Unsigned16 nearest-half-up-wrap

- [ ] SourceReviewed на Core 600cc58, acceptance NotRun. Владелец kernel предоставляет закреплённый UInt16 kernel и независимые целочисленные ожидания, владелец цели — fixed schedule. Через `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-nearest-half-up-wrap` проверить F=1 и F=16, границы tie, максимальное произведение, wrap, reset/stall/drain. Сверить UInt32 произведение и bias 2^(F−1) перед logical shift, UInt16 truncation и typed HWIR. Отказать при другом bias, signed input или лишней операции.

## T29 · Independent RAM observation

- [ ] SourceReviewed на Core 600cc58, acceptance NotRun. CPU/Host предоставляет STA-first capture и исходный образ, RAM/Host — отдельно закреплённые события и конечный SHA, target owner — серийный календарь. Для `inspect-cpu-step-rtl` с native expectations и raw capture передать `--memory-observation` с SHA. Отдельно проверить отмену активного STA reset и сохранение принятого store при reset до retirement. Подмена edge, data, образа, attempt или capture pin должна дать отказ.

- [ ] T29/RW48 · FG-03/12/14 · CIRCT RAM v1. SourceReviewed, Release CLI BuildConfirmed на Core `600cc585c276501cf8a290956779b190df493f26` + [локальные изменения reader](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-031214--circt-ram-observation-v1--proposed). Acceptance и cold-open NotRun. CPU/Host передаёт независимые SEM STA-first request, capture, образ 65536 байт и ожидания, владелец цели — serial calendar (C554), Host/Linux — проверенные инструменты и paired receipt, RAM/Host — отдельно закреплённые события и SHA конечного образа CIRCT. Для каждого из `reset-before-store`, `reset-after-store` взять соответствующий план `pipeline preview-cpu-step` и экспорт, повторно открыть в новом процессе через `pipeline reopen-cpu-step-parity` с request, cpu-input, step-bus-plan, export, producer-image/source-snapshot pins, expected, host-profile, receipt и `--memory-observation <absolute-json> --memory-observation-sha256 <pin>`. Каждый файл имеет отдельный SHA-256.
- [ ] Сверить `circuitweave.live-step-parity-replay/v2`, CandidateOnly и `circtMemoryObservation` с независимым RAM sampler. Три чтения opcode/lo/hi, при enabled reset до store ноль записей и исходный образ, после принятия store одна запись A по адресу hi:lo и её сохранение до повторного fetch. Проверить и случай совпадения исходного байта с A. Подменять по одному receipt, RTL, invocation, SHA объекта result.circt (включая замену на native), attempt, edge, address, data, final SHA с обновлением внешнего pin. Ждать exit 2, `T29-LIVE-STEP-CIRCT` с `T29-LIVE-STEP-MEMORY` при расхождении контракта, без успешного отчёта. Отдельно отклонить неполную пару флагов, профиль вне [допуска RAM](#t29rw48--ram-response-probes-v1) и native v1 без envelope. Без новых флагов сохранить parity-replay/v1. Native RAM сверяется своим inspector.

## FG-01/02 · Tuple copy lane replacement

- [ ] SourceReviewed на Core 600cc58, acceptance NotRun. Kernel owner передаёт исходник с локальной копией ValueTuple и перестановкой исходных полей на RHS. Проверить выдачу сохранённой копии на различимых значениях, отказ при alias/ref и неподходящем типе. Отдельно сверить direct lowering и ограничение typed BIR.

## G0 · Clean checkout inputs и P15

- [ ] SourceReviewed, execution NotRun. Core `600cc585c276501cf8a290956779b190df493f26`, tree `c9433ae7c5d92edff9f9d3fa9de75dc439bf3d22`. Владелец CPU/HB binding входа передаёт утверждённые manifest/lock для нужного CPU source, origin и pins. Core CI связывает их с workflow, которые читают `samples/HybridCPU/bindings.v0.2.json`. P14 fixture имеет собственную область применения. Проверить чистый checkout, точные bytes и отказ на отсутствующий либо подменённый input. Повторить целевые jobs после согласования источника. [net11](../.github/workflows/net11-scaffold.yml) · [P00](../.github/workflows/cw-p00-circt-recovery.yml)
- [ ] NotRun. На текущем Core HEAD `00bcd68a4fb3c8033a46dcb3a39138d854a3d25a`, tree `6a96aced7653df61fd4e707980e1661916d830b8`, `docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md` присутствует в tracked tree. P15 reader по-прежнему включает этот путь в `PAGES`; штатный workflow запускает unittest discover, затем `audit.py --root .`. SourceReviewed подтверждает устранение отсутствующего файла в текущем дереве, execution остаётся NotRun до clean-checkout запуска штатного job с сохранёнными commit, step и полным логом. [P15 reader](../tests/CircuitWeave.P15.DocAudit/audit.py) · [P15 workflow](../.github/workflows/cw-p15-doc-audit.yml)
- [ ] Core CI предоставляет лог architecture job 164511226843 на этой ревизии. По метаданным Restore и Compile architecture завершились, отказал `Architecture + strict manifest negative/deterministic smoke`, следующий положительный manifest validate пропущен. Лог вернул HTTP 403, список artifacts пуст. Причина отказа не установлена. Повтор на текущем HEAD и точная проверка assertion остаются NotRun. [Architecture job](https://github.com/yuriyyak23/CircuitWeave/actions/runs/53125853038/job/164511226843)

## T29/RW48 · RAM retirement v1

- [ ] Core CLI, FG-03/06/12/14, SourceReviewed, acceptance NotRun. Для STA-first 2…64 кадра CPU/Host закрепляет request, cpu-input, образ 65536 байт и независимые SEM ожидания по каждому retirement. Target owner передаёт серийную цель C554 с read latency 0 и отдельные варианты 1…30. Host/Linux и RAM/Host предоставляют два независимых набора наблюдений Q, событий и SHA образа. Повторить [native и CIRCT вызовы](#t29--independent-ram-observation) с --expected, --memory-observation и отдельными SHA по профилям sta-nop, busy-start, parity-reset, store-stall, post-store-response через pipeline inspect-cpu-step-rtl и pipeline reopen-cpu-step-parity.
- [ ] Сверить risingEdge по физическим фронтам с нуля, ответ на чтение по enabled слотам. В parity-reset и store-stall отменённый fetch не принят. При store-stall два дополнительных hold и обычный hold до записи не добавляют событий, после записи hold не дублирует store. В busy-start нет лишней команды. В post-store-response лишний ответ с верхним байтом только после первой STA и до её retirement не создаёт чтения. Проверить STA → NOP → STA, запись поверх будущего операнда и запись равного байта. Сверить события, PC, ordinal и цепочку SHA на каждом retirement. При подмене физического фронта, дублировании записи, пропуске чтения, подмене данных или конечного образа с обновлённым внешним SHA ожидать T29-LIVE-STEP-MEMORY и exit 2. Повторить оба reset-store с положительной latency и disabled фронтами между чтением и ответом.

## FG-11 · Scaled XOR ROM

- [ ] Core CIRCT, SourceReviewed, acceptance NotRun. Владелец kernel передаёт исходник с 16 словами UInt8 по формуле 0x34 XOR (i * 4) и независимую полную таблицу CLR. Через штатные scalar, clocked и hierarchical CIRCT lowering сверить выбор mul + xor при меньшем числе узлов, все значения, ноль вне границ, signed/unsigned ширины, узкий результат и переполнение при масштабе 2^63 для UInt64. Отдельно изменить одно слово и потребовать отказ от неверной формулы. При равной стоимости сохранять исходный план, среди масштабированных кандидатов порядок add, sub, xor. Host/Linux сопоставляет независимые native и CIRCT RTL наблюдения. Физическая стоимость требует отдельного mapped отчёта.

## FG-15 · Immediate sibling delegate

- [ ] Core Roslyn, SourceReviewed, acceptance NotRun. Kernel owner передаёт pinned C# с двумя static local функциями A и B в верхнем блоке метода. A вызывает ((Func<int,int>)B)(x) непосредственно. Через csharp-hls produce и pipeline qualified-candidate с тем же source проверить точный target B, reachable closure, порядок вычисления аргументов, ordinal, typed BIR и совпадение с независимым CLR результатом. Ожидать отказ для вложенного владельца, нестатического capture, сохранённого delegate, рекурсии и подмены символа одноимённой функцией другой Compilation.

## FG-16 · Jagged outer Int64

- [ ] Core Roslyn, SourceReviewed, acceptance NotRun. Владелец kernel передаёт pinned C# с полностью инициализированной ступенчатой таблицей из строк разной длины. Через csharp-hls produce и pipeline qualified-candidate сверить с CLR внешний LongLength и GetLongLength(0) на fresh и exact owned-local receiver. Ожидать число строк типа Int64 в BIR и HWIR, включая случай, где сумма длин отличается от числа строк. В GetLength, GetLowerBound, GetUpperBound сверить тип Int32 константы после привязки аргумента Roslyn, в том числе допустимое расширение byte в Int32. Проверить отказ на оси 1, отрицательной или динамической оси, LongLength строки с недоказанным индексом, alias, escape, write, null row, неподтверждённом initializer или сумме более 256 элементов. Host/Linux предоставляет независимые RTL наблюдения.

### Сборка Core для T29 RAM retirement, FG-11, FG-15 и FG-16

BuildConfirmed для Core 600cc585c276501cf8a290956779b190df493f26 tree c9433ae7c5d92edff9f9d3fa9de75dc439bf3d22 с [локальными изменениями](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-03061214--ram-retirement-v1--readerready). SDK 11.0.101, `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2125 предупреждений, 0 ошибок. Приёмка и внешний обмен NotRun.

## T29/RW48 · RAM response probes v1

- [ ] FG-03/12/14, SourceReviewed, acceptance NotRun. CPU/Host передаёт независимые STA-first request, cpu-input, SEM ожидания и полный образ. Target owner задаёт серийную цель C554. Host/Linux и RAM/Host предоставляют независимо закреплённые таблицы контроллера и наблюдения памяти. Повторить [оба вызова](#t29--independent-ram-observation) для шести сценариев, затем холодное открытие с теми же pins. Для reset-stale-fetch при latency 1 и 30 принять одно чтение до reset, игнорировать его запоздалый ответ, отменить следующий запрос до принятия и сверить полный штатный хвост. Для early-high-response предъявить верхний байт на слот раньше и повторить его на штатном слоте, для late-high-response пропустить срок и предъявить байт на retry. В обоих случаях три чтения, ноль записей. Для missing-fetch-response и unsupported-opcode принять fetch с байтом исходного образа, на интерфейсе CPU соответственно снять valid либо подать FF. В unsolicited-response подать ноль вне слота ответа при достижимом календаре. В пяти fault-профилях требовать sticky fault, отсутствие записи и retirement аварийного кадра, reset и новый запрос без события RAM на последнем фронте.
- [ ] Подставить FF в событие исходного чтения вместо байта RAM, продублировать early/late как ещё одно чтение, добавить событие на disabled или финальном fetch, исключить принятое до reset чтение, изменить конечный образ. С обновлением внешнего SHA ожидать T29-LIVE-STEP-MEMORY и exit 2. Сверить независимые host/capture pins и отказ при их замене отдельно.

## FG-11 · ROM address masks

- [ ] Core CIRCT, SourceReviewed, acceptance NotRun. Kernel owner передаёт pinned C# и независимую полную таблицу CLR для 16 слов UInt8 с `i & 3` и `i | 5`, частичной таблицы 13 слов и signed результата. Через scalar, clocked и hierarchical CIRCT lowering проверить выбор and/or только при меньшей цене, ноль вне диапазона по исходному адресу, изменение одного слова, приоритет прежнего плана при равенстве. Host/Linux сравнивает native и CIRCT захваты с эталоном. Измерение PPA отдельно.

## FG-16 · Jagged row Int64

- [ ] Core Roslyn, SourceReviewed, acceptance NotRun. Kernel owner передаёт pinned C# для csharp-hls produce и pipeline qualified-candidate с fresh и owned-local ступенчатой таблицей. На строках длины 1 и 3 с селектором i & 1 сверить с CLR LongLength и GetLongLength(0), однократное вычисление индекса, Int32 адрес и Int64 значение в BIR/HWIR. Повторить при равных длинах. Требовать отказ на недоказанном диапазоне, оси 1, динамической оси, null row, alias, escape, изменении строки и сумме выше 256. Host/Linux предоставляет независимые RTL наблюдения.

Сборка трёх пакетов на Core ccd68cf70e46aac7def879c031fb38c7cd0dc08b tree 96c2273e0da953c9ff3069fe230552df96586cb9 с [локальными изменениями](roadmap/RepairPlan/handoff-core-hb.md#t29rw48--fg-031214--ram-response-probes-v1--readerready). SDK 11.0.101, `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6354 предупреждения, 0 ошибок.

## FG-10 · Signed16 nearest ties positive wrap

- [ ] Core FG-10/T06, SourceReviewed, acceptance NotRun. Kernel owner передаёт независимые C# request и SHA для `unchecked((short)(((int)a * (int)b + bias) >> F))`, где bias — константа Int32 2^(F−1). Target owner передаёт schedule и SHA. Runner `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-nearest-ties-positive-wrap --fixed-point-fraction F --architecture fixed --stop-after rtl --clocked-rtl CandidateOnly` с request/workspace, producer pins, schedule и отдельным повтором с --fixed-point-vectors и SHA. Сверить NearestTiesPositive, Int32 add, arithmetic shift, wrap с независимой расширенной арифметикой. При F=1 для произведений −3,−1,1,3 ожидать −1,0,1,2. При F=15 сверить обе границы Int16 и wrap 32768 → −32768. Проверить back-to-back, stall, reset и число retirement. Для F=0/16, неверного bias, unsigned, перестановки add и shift ожидать отказ CLI или FG10-FIXED-MUL. Host/Linux предоставляет независимый RTL capture.

## FG-11 · Masked XOR ROM

- [ ] Core CIRCT, acceptance NotRun. Kernel owner передаёт C# и эталон CLR для 16 слов с периодом 2,3,0,1 и неполного диапазона 13 слов. На scalar, clocked, hierarchical lowering сверить basis XOR (index AND selector), все слова и OOB по исходному адресу, signedness результата, сохранение прежнего плана при равной цене или изменении одного слова. Host/Linux сверяет native и CIRCT RTL.

## FG-16 · Fresh row helper totality

- [ ] Core Roslyn, acceptance NotRun. Kernel owner передаёт pinned structured helper с выбором длины строки fresh таблицы в одном плече условного выражения. Через csharp-hls produce и pipeline qualified-candidate сравнить с CLR оба плеча, индекс i & 1, строки 1 и 3, LongLength и GetLongLength(0), однократное вычисление индекса. Проверить отказ спекуляции при побочном эффекте, неподтверждённом вызове или диапазоне, alias и строке null. Локальная таблица без контекста владения не входит в этот допуск.

Сборка FG-10/T06, FG-11 и FG-16 на Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 с [локальными изменениями](roadmap/RepairPlan/handoff-core-hb.md#fg-10t06--signed16-nearest-ties-positive-wrap--writerready). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6355 предупреждений, 0 ошибок. Приёмка NotRun.

## FG-08/09 · Dual elastic coverage v1

- [ ] Core Orchestration/CLI, SourceReviewed, acceptance NotRun. Для `csharp-hls produce --result-format elastic-dual-v1 --dual-elastic-require-coverage true` передать pinned request, schedule, producer pins, --dual-elastic-export, --dual-elastic-expectations, --dual-elastic-trace с отдельными SHA. Владелец kernel даёт два независимых FIFO-эталона, включая равные payload с разными ordinal. Для каждого worker показать хотя бы один valid без ready одновременно с принятием соседом, удержание собственного тега на общем выходе, reset с потерей незавершённой операции и последующий retirement. Требуются конкурирующий grant и полный drain. Проверить accepted = retired + dropped + occupied на каждом фронте, включая shared slot и reset, и порядок каждого FIFO.
- [ ] При удалении по одному признаку покрытия из допустимой трассы ждать FG-08/09-COVERAGE, без флага сохранить обычный инспектор. Подменить tag, нарушить hold, порядок и drain. Повторить с нулём и 16 выходными стадиями. Отдельно повторить с --dual-elastic-vectors и его SHA, затем с Host/Linux профилем и capture с pins. Трасса до 65536 фронтов, EXT03 до 4096. Флаг не заменяет проверку независимого RTL или физического sharing.
Release CLI BuildConfirmed на Core 207c2fa72db42948187e9baf31bd611ab7454ee6 с [локальными изменениями](roadmap/RepairPlan/handoff-core-hb.md#fg-0809--dual-elastic-coverage-v1--readerready). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2179 предупреждений, 0 ошибок.

## FG-08/09 · Dual distinct roots v1

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel предоставляет две независимые C# функции с разными RootId, например сложение и XOR с одинаковыми портами. Для каждой провести fixed HardwareVariantCompiler.CompileAsync до RTL с отдельным compiler domain и утверждёнными request/snapshot/schedule pins. Владелец цели задаёт разные ModuleId и глубины. Через DualElasticRootPair.CreateAsync собрать пару с 0 и 16 выходными стадиями, затем поменять порядок. Сверить точные байты обоих core, wrapper и top, pins и пути экземпляров. Ожидать FG-DUAL-ELASTIC при совпадении RootId, конфликте имён модулей, изменении порядка, знака или ширины порта. Подменённый compilation или чужой domain должны отказать до выдачи пары.
- [ ] DualElasticRootPair.Replay с двумя независимыми очередями CLR. Нужны различимые результаты на одинаковых входах, конкуренция, независимые stalls, удержание общего тега, reset при заполненных очередях, повторный запуск и полный drain. Сверить ready по отдельной глубине каждого worker, порядок ordinal, accepted = retired + dropped + occupied на каждом фронте. Подменить tag, данные, ready и пропустить последний retirement. Host/Linux предоставляет независимый захват пяти модулей. Для CLI и EXT03 требуется отдельное согласование пары, прежний elastic-dual-v1 проверить на неизменность legacy SV.
- [ ] Сборка Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 с локальным diff. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2190 предупреждений, 0 ошибок.

## FG-08/09/14 · Dual root EXT03 v1

- [ ] SourceReviewed, acceptance NotRun. Владелец kernel передаёт два [single-root входа](#fg-0809--dual-distinct-roots-v1) с одинаковыми портами, разным числом стадий и различимыми данными. Host закрепляет отдельный Guid композиции и bytes CSharpHlsCompileService.ExportDualRootIdentity(pair, invocation), SHA-256 отдельно. Повторно собрать пару через DualElasticRootPair.CreateAsync. В InspectDualRootExt03(pair, invocation, pinnedFiles) передать пары абсолютных путей и SHA для --dual-elastic-export (identity до 1 MiB), --dual-elastic-expectations и --dual-elastic-trace (до 16 MiB каждый), --dual-elastic-vectors (до 8 MiB). Ожидания и trace используют Guid композиции, SHA identity и SHA top. Таблица vectors ссылается на SHA trace. Проверить 5…4096 фронтов, reset, stalls, конкуренцию, drain, pre-edge и post-edge ready обоих worker, tag и результат. В плане сверить точные байты core0 LF wrapper0 LF core1 LF wrapper1 LF top, до 8 MiB.
- [ ] Host/Linux закрепляет SHA плана и approval, размещает точные файлы в рабочей папке, вызывает CaptureDualElasticRtlAsync через утверждённый bridge с pins iverilog/vvp. В новом процессе повторить InspectDualRootExt03 с --dual-elastic-host и --dual-elastic-capture и их SHA. Ожидать CandidateOnly и совпадение всех фронтов. По одному менять Guid, порядок корней, sidecar, глубину, RTL, векторы, ready, tag и capture, проверить отказ до положительного отчёта. Отдельно повторить legacy elastic-dual-v1. Внешняя приёмка, custody и qualification NotRun.
Release CLI BuildConfirmed на Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 с [локальными изменениями](roadmap/RepairPlan/handoff-core-hb.md#fg-080914--dual-root-ext03-v1--writerready). `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2193 предупреждения, 0 ошибок.

## FG-08/09/14 · Dual root CLI v1

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel передаёт два scalar C# request с разными RootId и независимые ожидания, владелец цели — два retained-schedule/v1 с разными moduleName и одинаковым упорядоченным интерфейсом. Host закрепляет UTF-8 JSON до 64 KiB с полями schema = cw.dual-root-request/v1, invocation (непустой Guid), topModule, producerImageSha256, producerSourceSnapshotSha256, first и second. В каждом root обязательны request, requestSha256, schedule, scheduleSha256, workspace и outputStages (0…16). Пути абсолютные.
- [ ] `csharp-hls dual-root-export --composition <json> --composition-sha256 <pin>`. Сохранить точные байты stdout без добавления перевода строки. Проверить cw.dual-root-identity/v2 с compositionSha256, оба sidecar, top и общий RTL SHA. В новом процессе `csharp-hls dual-root-inspect --composition <json> --composition-sha256 <pin>` с --dual-elastic-export, --dual-elastic-expectations, --dual-elastic-trace и --dual-elastic-vectors и парным -sha256 для каждого. Ожидать план пяти модулей. Затем выполнить [Host/Linux capture](#fg-080914--dual-root-ext03-v1) и повторить inspect с --dual-elastic-host и --dual-elastic-capture и их SHA. Сверить оба ready, выход, тег и все фронты с независимыми очередями. Поменять порядок, schedule, producer pin или только пробелы manifest, обновив внешний pin и оставив прежнюю identity. Требовать отказ без положительного stdout. Отклонить SDK v1 в CLI и CLI v2 в SDK. Отдельно проверить отмену, одинаковый RootId, несовместимые порты и неполные пары флагов.
- [ ] Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 с локальными изменениями. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 954 предупреждения, 0 ошибок.

## FG-08/09/14 · Dual root coverage and slot v1

- [ ] Core CLI, SourceReviewed, acceptance NotRun. Повторить [dual-root-inspect](#fg-080914--dual-root-cli-v1) с `--dual-elastic-require-coverage true` сначала для плана, затем с независимым Host/Linux capture. Для двух разных глубин kernel owner передаёт независимые очереди и трассу с конкурирующим grant, остановкой каждого входа при принятии соседом, удержанием обоих тегов, reset с потерей и последующим retirement каждого worker. Удалять по одному признаку покрытия из допустимой трассы. Ожидать FG-08/09-COVERAGE. Без флага сохранить обычный replay, отклонить false, дубликат и флаг в export.
- [ ] Для обоих путей EXT03 владелец RTL независимо сверяет регистры SV на каждом low и high. Выдать ненулевой payload от worker 1, опустошить общий слот без нового grant, удержать данные и tag=1 при invalid, затем подать reset. На low с активным reset должны сохраниться предыдущие данные и тег, на high стать нулевыми. Повторить при занятом слоте и смене grant. Изменить только invalid payload или tag, пересчитать SHA vectors, ожидать отказ ещё до запуска Host. Отдельно проверить подмену capture. Уровень CandidateOnly.

- [ ] Core CLI, NotRun. Для dual-root-inspect и dual-root-export пересчитать composition SHA после замены TopModule на cw_ext03_tb, имя с дефисом, цифрой в начале или 121 символом. Ожидать exit 2 до компиляции roots. Контроль с допустимым именем длины 120. Отдельно проверить конфликты имён core и wrapper при композиции.
Release CLI BuildConfirmed на локальном diff 207c2fa7, повторная инкрементальная сборка без ошибок. Исполнение и capture NotRun.

## FG-08/09/14 · Dual root module admission v1

- [ ] Core CLI, acceptance NotRun. Повторить команды [dual-root CLI](#fg-080914--dual-root-cli-v1) для export и inspect. Из двух независимых retained schedules и request pins получить пять имён по исходным ModuleName, TopModule и суффиксам _worker0/1. По одному заменить каждое core имя на соседнее, top, любой wrapper или cw_ext03_tb, пересчитать SHA расписания и composition. Ожидать FG-DUAL-ELASTIC, exit 2 до первой компиляции. Отдельно подменить второй schedule pin и requestSha256 внутри него. С валидной парой сменить файл после чтения и проверить по независимому SHA, что обе сессии используют исходные bytes. В следующем вызове со старыми pins ожидать отказ. Для single elastic проверить обычный путь с файлом, отказ без источника или с двумя источниками и обязательность SHA. Для положительного сравнения Host/Linux предоставляет RTL и capture одной попытки.

## FG-10/T06 · Fixed-point independent oracle

- [ ] Core Numeric/FU, NotRun. Для пяти профилей выполнить штатный [produce с pinned vectors](#fg-10t06--fixed-point-hwir-replay-v1). Kernel owner передаёт независимые CLR-наблюдения. Сверить правила округления по рациональному результату P/2^F. Покрыть отрицательные остатки для floor и toward-zero, обе стороны половины и саму половину для nearest, signed min/max, unsigned max и wrap при минимальном и максимальном F профиля. Проверить retirement на соседних enabled фронтах, удержание valid при stall и dropped при reset. При подмене одной строки с пересчитанным SHA ожидать FG10-FIXED-REPLAY с номером фронта. Через verification API отдельно подать canonical HWIR с изменённой арифметикой и вариант с неверным valid. Проверить различные причины отказа. Владелец цели предоставляет закреплённое расписание, Host/Linux предоставляет независимый RTL capture.

## T36/RW54 · Guarded RAM probe port names

- [ ] Core CLI, acceptance NotRun. В штатном [write-probe parity](#t36rw54--guarded-ram-circt-write-probe-parity-v1) закрепить запрос и HWIR с выходом cw_write_result, затем с выходом cw_write_1 и банком до шести ячеек. Ожидать, что холодный reader сохраняет оба имени как native result и сверяет данные по независимым vectors. Повторить с cw_write_0 либо увеличить банк до семи ячеек для cw_write_1. Ожидать типизированный отказ при конфликте с реально сгенерированным портом. Проверить подмену имени или ширины probe в плане и отсутствие native result. Kernel owner передаёт запрос и независимые ожидания, Host/Linux предоставляет четыре точных захвата для сквозной приёмки.

- [ ] Для нового профиля наблюдения Core и Host/Linux сверяют бюджет EXT03. При инварианте одной записи за фронт на выбранный банк общий выход может кодировать 4 бита адреса, 8 бит данных, valid и collision. Вместе с 128 битами фактического состояния 16 ячеек, 64 битами результата и valid получается 207 бит. Collision должен обнаруживать две активные линии одной ячейки и запись в две разных ячейки. Независимый oracle сверяет предыдущее состояние, post-edge образ, reset, stall и запись прежнего значения. Критерий отказа проверяет подмены write event и Q по отдельности. Это вариант для согласования отдельной схемы, текущий probe v1 остаётся в своём профиле.

## T36/RW54 · Guarded RAM bank observation v1

- [ ] Core CLI/Host Linux, acceptance NotRun. Повторить [inspect guarded RAM CIRCT probe parity](#t36rw54--guarded-ram-circt-write-probe-parity-v1) после холодного старта с --bank-observation и --bank-observation-sha256. Host/Linux снимает полный Q после каждого rising edge и передаёт JSON circuitweave.ram-guarded-bank-observation/v1. Поля planSha256, bank и sides. Ключи sides — shared, separate, shared-circt, separate-circt. Каждая сторона содержит captureSha256, rtlSha256, invocationSha256 и postEdge (массив строк Base64, байты в порядке возрастания адресов). Сверить bankObservation=Matched и matchedBankEdges для каждого запуска. Kernel owner передаёт независимые vectors. Проверить оба guard по отдельности, оба false, запись прежнего значения, reset до записи, reset после записи и stall. По одному заменить Q, число снимков, банк, capture/RTL/invocation pin и пересчитать SHA входа. Ожидать FG14-GUARDED-BANK, для ошибки состояния имя стороны и индекс фронта с нуля. Без нового входа сохранить результат v1, одиночный path/pin отклонить. Отдельно проверить, что наблюдение не выдаётся за qualification или подтверждение mapped sharing.

## T36/RW54 · Guarded RAM probe waveforms v1

- [ ] Core CLI/Verification и Host/Linux, NotRun. Для [четырёх RTL](#t36rw54--guarded-ram-circt-write-probe-parity-v1) вызвать prepare-guarded-ram-circt-probe-parity --probe-vcd true. В Linux SDK CaptureGuardedRamCirctProbeParityAsync с captureVcd: true проверить четыре JSON receipts и четыре ключа <side>.vcd, до 4 MiB на VCD. Сверить SHA точных байтов, generated harness с VCD, четыре независимых запуска, ширины и зарегистрированные значения top-level выходов. Повторить cold inspect с --probe-vcd true, затем опустить флаг и ожидать отказ. Для прежних captures без VCD проверить прежний режим и отказ при включённом флаге. Для повреждённой декларации выхода, отсутствующего значения или превышения лимита ожидать отказ провайдера.
- [ ] Host/Linux закрепляет VCD probe hierarchy mapping для конкретного native и CIRCT RTL. Для каждого банка сверить фактический сигнал Q с независимой моделью на rising edge после обновления регистра. Передать отдельный [bank observation](#t36rw54--guarded-ram-bank-observation-v1) с waveformSha256 по стороне. Подменить только waveformSha256 с пересчитанным SHA документа, ожидать FG14-GUARDED-BANK. Извлечение Q и фактический обмен NotRun. Структурный VCD receipt сам по себе уровень CandidateOnly.

## T36/RW54 · Guarded RAM bank VCD map v1

- [ ] Core CLI/Host Linux, acceptance NotRun. Получить четыре точных VCD и JSON receipts по [Probe waveforms](#t36rw54--guarded-ram-probe-waveforms-v1). Host/Linux закрепляет JSON circuitweave.ram-guarded-bank-vcd-map/v1 с planSha256, bank и sides. Ключи sides — shared, separate, shared-circt, separate-circt. Для каждой стороны указать rtlSha256 и cells в порядке адресов. cells содержит полные пути через / от cw_ext03_tb/dut. Native пути имеют вид cw_ext03_tb/dut/cw_probe_dut/cw_mem_<bank>_<cell>. CIRCT пути получить из exact RTL и VCD и сверить с HWIR банком независимо от ожидаемых значений.
- [ ] В новом процессе выполнить inspect-guarded-ram-circt-probe-parity --probe-vcd true с прежними pins и добавить --bank-waveform-map <path> --bank-waveform-map-sha256 <pin>, четыре --<side>-vcd <path> и их --<side>-vcd-sha256. Ожидать bankWaveformObservation=Matched и число фронтов каждой стороны. Сверить независимые snapshots на reset, hold, оба guards отдельно, оба false и запись прежнего значения. Обязательность точного VCD SHA подтвердить заменой файла или передачей VCD соседней стороны. Подменить один scope, ширину или символ ячейки, timescale, timestamp и clk. При проверке parser через verification runner отдельно закрепить изменённый VCD и capture pin, чтобы пройти внешнюю проверку SHA. Проверить отказ на неизвестном Q, изменении при low и изменении байта после фронта. Сравнить legacy sidecar и VCD map в одном запуске. CandidateOnly. Подтверждение физического sharing требует отдельного mapped netlist.

## T36/RW54 · Guarded RAM VCD port reconciliation

- [ ] Core CLI/Verification, acceptance NotRun. Холодно повторить [bank VCD map](#t36rw54--guarded-ram-bank-vcd-map-v1) на четырёх RTL. Владелец Host/Linux передаёт точные VCD и receipts. В независимом runner восстановить запланированные сигналы входа и stdout aggregate из VCD после обновлений в каждом интервале 1 нс. Проверить начальный reset, чередование clock, hold и события всех cw_write_N. Проверить два разных выходных порта с легальным общим VCD-символом одной ширины. Отдельно подменить только верхнеуровневый вход, часть stdout-эквивалентного выхода, декларацию ширины, входной alias или alias двух ячеек. Чтобы проверить содержательный отказ, закрепить изменённый VCD и обновить только waveform pin в receipt и его SHA. Ожидать FG14-GUARDED-BANK-VCD с именем стороны и индексом стимула для расхождения значения. Независимая карта CIRCT Q по exact RTL остаётся входом; имена внутренних регистров firtool не закреплены ABI.

## FG-16 · Fresh bounded array helper totality

- [ ] Core Roslyn, acceptance NotRun. В штатном csharp-hls produce закрепить scalar helper, обе ветви которого сводятся к Select. Сравнить с CLR выбор между (new int[(n & 3) + 1]).Length и скалярной константой, а также между (new int[4 + (n & 3)])[i & 3] и ненулевым результатом. Проверить обе ветви, знаковые пределы n/i, Int64 shape и нулевую длину для запроса формы. Сверить exact receiver, typed BIR, отсутствие materialized RAM, порядок extent и index, результат активного плеча. Варианты с недоказанной границей, записью, ref, escape или вызовом с эффектом в extent/index должны отказать штатной диагностикой профиля. Kernel owner передаёт pinned C# request и независимый CLR oracle. Host/Linux предоставляет захват RTL.

## G0/P15 · Execution packages index

- [ ] Core CI/P15, SourceReviewed. В локальном diff Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 восстановлен ожидаемый путь 07_EXECUTION_PACKAGES.md. Восемь прямых ссылок новой страницы существуют. Штатный audit/job NotRun. После попадания страницы в tracked tree проверить P15 на чистом checkout и сохранить job/commit/step/лог. [Исторический job и binding manifest](#g0--clean-checkout-inputs-и-p15) остаются отдельными входами.

## FG-11 · Shifted masked XOR ROM

- [ ] Core CIRCT, acceptance NotRun. Kernel owner передаёт pinned C# lookup и CLR oracle для повторяющихся слов 0,2,4,6, варианта с ненулевой базой XOR и неполного диапазона. На штатной выдаче CIRCT scalar, clocked и hierarchical сверить весь образ, порядок AND затем масштабирование степенью двойки затем XOR, узловой бюджет и guard по исходному адресу. Сравнить разные ширины адреса и результата (включая 1 и 64 бита), shift=63, знаковый результат, отрицательный и старший ненулевой адрес за пределом, адрес с совпадающими младшими битами и изменённое слово. На равном числе узлов сохранить прежний план. Host/Linux предоставляет независимые native/CIRCT RTL-захваты. Фактическое уменьшение площади требует отдельного mapped netlist и отчёта.

## T29/RW48 · Paired RAM observation v1

- [ ] Core CLI/CPU/Host, acceptance NotRun. Для STA-first взять pinned request, CPU input, initial image 65536 байт, SEM1/SEM2, target serial calendar C554 и exact paired RTL receipt. Вызвать [reopen-cpu-step-parity](#t29--independent-ram-observation) с существующими --memory-observation и --memory-observation-sha256 для CIRCT и новыми --native-memory-observation и --native-memory-observation-sha256. Native envelope circuitweave.live-step-native-memory/v1 содержит receiptSha256, nativeRtlSha256, nativeInvocationSha256 и observation v1. Внутренний rtlCaptureSha256 равен SHA canonical native capture bytes внутри той же receipt. Внутренние hostProfileSha256 и expectedSha256 берутся из paired входов. RAM/Host получает отдельные журналы для обоих запусков. Ожидать v3, memoryParity=Matched, scope accepted-events-and-image-hash и отдельно оба observation SHA.
- [ ] Для reset-before-store ожидать ноль записей на каждой стороне, для reset-after-store — одну. Сверить store-stall, повторный start, latency 0 и 30 и response-fault профили по независимым ожиданиям. Переставить envelope между сторонами, заменить только native invocation, native RTL, receipt, edge, data либо конечный SHA, пересчитать SHA входного файла и ожидать T29-LIVE-STEP-MEMORY. Одиночный native input без CIRCT отклоняется. Без RAM входов ожидается v1, с одиночным CIRCT — v2. Standalone native сохраняет прежний профиль. Для отдельного физического Q/custody требуется собственный Host/RAM артефакт.

## C593 · Isolated FU capacity and II

- [ ] Core/CPU/target, acceptance NotRun. По [C593](#c593--rw47t28-comparison-axes-v1) закрепить baseline и два допустимых кандидата, один со сменой non-memory FU capacity и другой со сменой issue interval. Выполнить холодный pipeline compare-cpu-window отдельно с --change target-fu-capacity и --change target-fu-ii. Удержать request, source, references, options, snapshot, attempt, BIR, образ и SEM1/SEM2 effects. Ожидать прежние Semantic/Bir, изменённые Architecture/Schedule/Hwir/Rtl keys и axisEvidence указанной оси. Для обоих dedicated/shared сохранить problem digests каждого кадра и фактические HWIR/RTL byte SHA. Сменить отдельно и вместе capacity и II, подставить противоположную ось, изменить memory resource или период, либо изменить поле в позднем кадре. Ожидать FG-CPU-WINDOW-TARGET на смешении. Для прежнего target-fu-budget сохранить разрешение обеих non-memory FU характеристик. Владелец цели предоставляет валидные профили и календари C552–C554, CPU/Host — отдельно закреплённые checkpoint pins и независимый SEM oracle.

## C624 · Retirement state inspection v1

- [ ] Core/CPU/Host, acceptance NotRun. По [C624](#c624--whole-cpu--mixed-checkpoint-and-ext03) получить прежний STA/NOP и после SEM admission закрепить STA → CMA → STA → NOP. Выполнить inspect-cpu-window и inspect-cpu-rtl с --include-retirement-state true. Ожидать cold v3 и RTL v2. Сравнить ordered opcode, PC/nextPC, A/nextA, reads, write, initial/result image SHA, BIR и effect map pins на каждом retirement для обеих схем против независимого SEM. Проверить перенос A после CMA точно на следующий STA, единственный store этого кадра, перенос image SHA и wrap PC. Статус memoryScope=replayed-memory-model. Физическое состояние требует отдельного артефакта RAM/Host.
- [ ] Проверить старые версии при отсутствии флага, сочетание с --include-calendar true для cold, ошибку на false и дубликате. Для missing-high-response ожидать fault v2 и пустые retirements. Повторить cold open и импорт capture с подменой attempt, capture/RTL, opcode/BIR, A и image pins. Ожидать штатный отказ reader до успешного отчёта. CPU owner предоставляет signed mixed SEM и admission input, target owner — физические pins, Host/Linux — захват и custody.

## FG-15 · CFG static local source model

- [ ] Core Roslyn, acceptance NotRun. Через штатный csharp-hls produce закрепить scalar root, который идёт по CFG с ветвлением и SSA join и после join вызывает static local helper напрямую либо через ((Func<int,int>)Local)(value). Проверить источник операции с SemanticModel=null и повторное связывание точного invocation в той же Compilation; сверить source target, named аргументы с порядком, отличным от ordinal, и выход каждого пути против CLR. Повторить для вызова sibling из helper и для прежнего прямолинейного пути. Подменить лексического владельца, дерево или symbol identity в verification runner, затем проверить запрет alias на stored delegate, capture, nested local и рекурсию. Ожидать штатный BIRCFG0001 либо отказ owned closure с причиной local target. Kernel owner передаёт независимые CLR-векторы и pinned request. Host/Linux предоставляет независимый RTL захват для внешней проверки.

## FG-04 · Bounded RAM single-bit XOR address

- [ ] Core Roslyn/HWIR/CIRCT, NotRun. По [C550](#c550--fg-04--m01--syntheticnotrun) подать pinned 64-byte 1R/1W RAM с (r ^ 32) & 63 и (32 ^ w) & 63. Сравнить независимое CLR-вычисление каждого младшего адреса, отрицательные значения, Int32.MinValue/MaxValue, одну коллизию для OldData и NewData. Сверить canonical Int32 wrapping ADD 32, затем AND 63 в BIR, прямой ExtractBoundedRam и сохранённый ExtractMemoryBir/MaterializeMemoryBir, исходный RAM guard в HWIR и CIRCT lowering. Повторить с выразительным helper, для последовательного ^= проверить его штатный preflight. Проверить отказ на (n ^ 1) & 63, многобитном XOR, переключении известного нуля, втором формальном адресе и маске вне глубины. При подмене BIR ширины, порядка или отсутствующем AND сохранить штатный отказ reader. Kernel owner передаёт независимые CLR-векторы, Host/Linux — захват RTL.

## T31/RW50 · Mapping tool pins v1

- [ ] Core CLI/Host EDA, acceptance NotRun. По [mapping capture](#t31rw50--cpu-mapped-input-capture-v1) закрепить две raw physical цепочки и mapping capture. Host/EDA отдельно предоставляет PascalCase JSON cw.cpu-window-mapping-tools/v1 до 8 KiB. Поля Schema, AttemptId, ManifestSha256, LibertySha256, Yosys и Abc. Оба tool объекта имеют ExecutablePath и ExecutableSha256. SHA получают из утверждённых exact binaries, отдельно фиксируют runtime closure и custody. Выполнить холодный pipeline inspect-cpu-physical с --mapping-tools и --mapping-tools-sha256 вместе с mapping capture. Ожидать v3, mappingToolsSha256, PinnedToolDeclarationMatched, ReportOnly и прежние дельты. Проверить старые v1/v2 без новых флагов.
- [ ] Подменять отдельно ABC SHA при прежнем argv, ABC path, Yosys SHA/path, Liberty, attempt или manifest. Независимо закреплять SHA изменённого манифеста или capture. Ожидать FG-CPU-WINDOW-PHYSICAL-MAPPING на расхождении, в том числе при наличии tool manifest без mapping capture. Проверить ожидаемые отказы на недостающей паре флагов, oversized, дубликатах и неизвестных полях. Внешний результат требует Host/Linux с PDK и точными paired chain/netlist/report bytes.

## T31/RW50 · Mapping capture SDK v1

- [ ] Host/Linux и Core CLI, acceptance NotRun. По [mapping tools](#t31rw50--mapping-tool-pins-v1) закрепить tool manifest, exact checkpoint, Yosys, ABC, PDK Liberty и два отдельные canonical workspace. Разместить rtl_<sha>.sv и lib_<sha>.lib в каждом workspace. Через утверждённый ToolBridge вызвать CaptureRetainedCpuWindowMappedNetlistsAsync. Независимо сверить exact argv и stdout digest каждой стороны. Сохранить возвращённые UTF-8 bytes декодированного stdout без BOM, trim или нормализации, до 4 MiB. Runtime closure и custody закрепляет Host/EDA.
- [ ] Выпустить парные physical reports на этих точных mapped inputs с одинаковыми целевыми условиями. Выполнить BindRetainedCpuWindowMappedReports с двумя отдельно закреплёнными physical JSON и тем же tool manifest. Закрепить возвращённые bytes mapping-capture/v1. В новом процессе выполнить inspect-cpu-physical с обоими JSON, mapping capture и mapping tools. Ожидать v3 ReportOnly и совпадающие numeric deltas по независимым отчётам.
- [ ] Для отказов проверить подмену staged RTL, Liberty и ABC до запуска или между проверками, общий workspace, pin неподтверждённого Yosys, truncated/oversize output, расхождение аудита и stdout, подмену netlist в составе physical input и чужой attempt. Проверить отмену между двумя запусками и отсутствие пары при отказе одной стороны. Реальный Host/Linux запуск и measurements NotRun.

## FG-08/09/14 · Round-robin coverage v2

- [ ] Core CLI/RTL, acceptance NotRun. Для legacy dual inspect и csharp-hls dual-root-inspect повторить [закреплённую пару](#fg-080914--dual-root-cli-v1) с --dual-elastic-require-coverage round-robin-v2. Kernel owner передаёт независимые очереди для двух workers, включая разные output depths и ситуации, где оба готовы выдать результат на двух последовательных grant. Сценарий должен содержать stall каждого worker при приёме соседом, удержание выходного слота, reset с потерей и отдельный retirement после reset.
- [ ] При непрерывной конкуренции потребовать разные теги у двух последовательных grant. Между ними допустим stall без grant. Затем разорвать последовательность отдельным бесспорным grant либо reset и сохранить остальные признаки legacy true. Ожидать FG-08/09-COVERAGE при отсутствии другой подходящей пары grant в трассе. Сравнить legacy true и отсутствие флага. При подменённом tag ожидать прежний отказ replay, при подмене post-edge wire — EXT03 refusal. Host/Linux предоставляет независимые exact captures, сохраняется CandidateOnly.

## FG-08/09 · Reset input observation

- [ ] Core CLI/RTL, NotRun. Для legacy dual inspect и dual-root-inspect повторить pinned vectors с обоими workers, подающими valid и explicit tuple при reset. Сверить поля каждого tuple с физическими inputs, ready=0, out_valid=0, отсутствие accepted на reset, dropped только для прежней occupancy, последующий retirement после снятия reset. Изменить длину/ширину tuple и одно поле vectors с обновлённым SHA, ожидать отказ. При valid=0 и tuple ожидать отказ. Legacy valid=1 с null tuple должен сохраниться, но payload в таком случае не декларируется в trace. Kernel owner передаёт независимые очереди, Host/Linux — captures.

## FG-10 · Signed16 ceiling wrap

- [ ] Core Numeric/FU, acceptance NotRun. csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-ceiling-wrap --fixed-point-fraction F с прежними pins и fixed schedule. Kernel owner передаёт exact Int16 source: два расширения в Int32, multiply, прибавление (1 << F)-1, арифметический сдвиг F, unchecked short. F=1…15. Независимый CLR oracle вычисляет ceil(P/2^F) и wrap на 16 бит. Сверить положительный/отрицательный ненулевой остаток, точное деление, extrema и wrap, reset/stall/drain, HWIR constant и physical FU. Подмена bias, shift, signedness или F вне границы должна дать отказ FG10-FIXED-MUL либо профильный отказ. Host/Linux предоставляет RTL capture.

## FG-10 · Signed Q15 floor saturate

- [ ] Core Numeric/FU, acceptance NotRun. csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-q15-floor-saturate --fixed-point-fraction 15 с pinned request/schedule/target и обычным fixed RTL stop. Исходник: int q = ((int)a * (int)b) >> 15; return unchecked((short)(q == 32768 ? 32767 : q));. Независимый CLR oracle использует Int64 floor(P/32768), затем clamp [-32768,32767]. Сверить exact seven typed operations и зависимости, eq/mux, constants, signed shift, физические FU и retirement. Для (-32768,-32768) ожидать 32767, для (-32768,32767) ожидать -32767, отдельно положительные и отрицательные неделимые произведения. Сравнить legacy wrap для исключительной пары. Проверить reset/stall/drain и независимые native/CIRCT RTL captures. Подменить comparator, bound 32768, max 32767, branch polarity, shift или signedness и ожидать FG10-FIXED-MUL либо штатный отказ. F!=15 вне допуска. Kernel owner передаёт pinned source и CLR vectors, target owner — schedule и Host/Linux — захват.

## FG-10 · Signed16 floor saturate

- [ ] Core Numeric/FU, acceptance NotRun. Для штатного fixed-point-mul-v1 использовать signed16-floor-saturate, F=1…15, exact scalar C# с объявленными Int32 constants Low=-32768, High=32767: int q=((int)a*(int)b)>>F; int lo=q<Low?Low:q; return unchecked((short)(lo>High?High:lo));. Независимый CLR oracle вычисляет Int64 floor и clamp. Сверить nine typed operations, signed comparisons, mux, constants и physical FU. Проверить обе границы, включая одно значение до/после границы, отрицательные остатки, min×min, разные F и reset/stall/drain. Проверить отклонение неверной границы, polarity, unsigned compare, перестановки operands или ошибочного select. Для отрицательного literal, если Roslyn выдаёт отдельный Negate, сохраняется штатный отказ точного профиля; использовать pinned Int32 constant. Сравнить Q15 специальный профиль и legacy wrap. Kernel owner предоставляет C# и CLR vectors, target owner — schedule, Host/Linux — captures.

## T36/RW54 · Public state probe v2

- [ ] Core CLI/CIRCT/Host, acceptance NotRun. По [T36](#t36rw54--guarded-ram-circt-write-probe-parity-v1) закрепить один BIR, два retained RAM plans и independent vectors/v2. Использовать produce --result-format ram-guarded-pair-write-probe-plan-v2, затем прежние prepare/export/inspect guarded RAM CIRCT probe и четырёхсторонний parity. Сверить scope return-valid-write-state-probe, 10 bits/cell, бит 9 duplicate, бит 8 event, биты 7:0 Q. Для каждого фронта сравнить полный банк с независимой моделью, включая reset image, stall, both guards false, запись прежнего значения, обе линии отдельно. При 16 ячейках наблюдение 160 бит плюс result/valid. Проверить низкие samples и совпадение четверых независимых captures. Отдельно выполнить v1 с intent data и сверить сохранение схемы и байтов.
- [ ] Подменять отдельно flags, Q активной и неактивной ячейки, reset image, ширину/имя порта, scope, native wrapper, CIRCT MLIR и SV pins. Ожидать штатный отказ reader. Сверить cold timing receipt для v2 и отказ при смешении v1/v2. Kernel owner передаёт независимые vectors, Host/Linux — tool pins и четыре captures; mapped netlist для physical sharing отдельно.

## T36/RW54 · Public state capture report v2

- [ ] Core CLI/Host, acceptance NotRun. По [public state probe](#t36rw54--public-state-probe-v2) выполнить inspect-guarded-ram-rtl и inspect-guarded-ram-circt-probe-parity на подтверждённых captures. Ожидать inspection/v2 и capturedBankState для двух или четырёх сторон. Независимый runner декодирует ActualHex каждого high sample из raw stdout по ordinal ports, сверяет resetBank, postEdge bytes в Base64, risingEdge/cell/postEdgeData у writeEvents, RTL и invocation pins. Включить запись прежнего значения, reset/stall, обе ветви, inactive cell hold. Изменить Q либо event только в raw capture, пересчитать SHA входа, требовать отказ ReplaySingle до выдачи отчёта. Отдельно проверить v1 schema и прежний scope. Host/Linux предоставляет независимые captures и kernel owner — vectors. Для выбранных pre-edge data используется отдельный v1 capture, physical sharing требует mapped netlist.

## T36/RW54 · Public intent and state probe v3

- [ ] Core CLI/CIRCT/Host, acceptance NotRun. По [public state probe](#t36rw54--public-state-probe-v2) выбрать result-format ram-guarded-pair-write-probe-plan-v3, затем existing native/CIRCT producer, export, prepare, inspect и cold timing. Ожидать scope return-valid-write-intent-state-probe. ABI v2 плюс cw_write_intent 14 бит: [7:0] pre-edge selected byte, [11:8] cell, [12] valid, [13] collision. Для 16 cells всего 174 probe bits, с result и valid максимум 239 bits. Kernel owner передаёт один BIR, два allocation plans и independent vectors. Host/Linux снимает четыре exact captures. Сверить event flags, intent address/data и после фронта bank Q для каждого адреса, записей прежнего значения, обеих guards по отдельности, both false, reset/disabled и low hold. В inspection/v3 проверить capturedBankState preEdgeData/postEdgeData по raw samples, independent store и полному образу.
- [ ] Проверить collision при двух mux conditions одной ячейки и двух активных адресах, подменить отдельно intent byte/tag/valid/collision, Q активной/неактивной ячейки, guard/lane/version/pin, scope и plan SHA. Ожидать типизированный отказ до успешного report. v1/v2 exact bytes и прежние scope сохраняются. Physical sharing требует отдельно закреплённый mapped netlist и отчёт привязки.

## FG-02/11/16 · Fresh table helper ROM

- [ ] Core Roslyn/HWIR/CIRCT, acceptance NotRun. В штатном csharp-hls produce закрепить structured helper с локальным scalar x и if/else update, где одно плечо читает (new int[] { 9, 2, 7, 4 })[i & 3]. Повторить для rectangular fresh table с двумя независимо ограниченными координатами; switch arm и вложенный scope. Сверить exact source receiver и индекс, значение каждого плеча по CLR, SSA join, typed BIR ROM и фактический backend lowering. Проверить exit с прежним локальным значением, отсутствие mutable memory и отказ на недоказанном индексе, вызове с эффектом в индексе, неподтверждённом receiver/alias. Kernel owner передаёт независимые CLR vectors, Host/Linux — захват.

## FG-01/02 · Tuple bidirectional copy update

- [ ] Core Roslyn/HWIR, acceptance NotRun. Для штатного direct lowering bounded ValueTuple2 взять pinned request с signed/unsigned scalar parameters, var original=(a,b); var copy=original; copy=(original.Item2,copy.Item1); return original.Item1; и варианты возврата каждого поля original/copy, присваивания original, перестановки, distinct lane types с параметрами соответствующей ширины. Сверить exact local/field symbols, обе старые lane SSA до присваивания и результат каждого наблюдаемого поля против CLR. Проверить отказ на ref, escape, third local, чужой tuple или field, несоответствующей lane type. Typed BIR/retain для tuple остаются открыты. Kernel owner передаёт independent expected values, Host/Linux — захват RTL.

## FG-01/02 · Tuple scalar BIR projection

- [ ] Core Roslyn/BIR/HWIR, acceptance NotRun. Повторить [tuple bidirectional](#fg-0102--tuple-bidirectional-copy-update) через csharp-hls produce с pinned request и --stop-after bir, затем HWIR/RTL. Ожидать scalar typed lane bindings без агрегатной storage, обе RHS из старых SSA, exact receiver и выбранный return value. Kernel owner передаёт независимые CLR vectors для каждой комбинации reassigned/returned original/copy и обоих полей, signed/unsigned и heterogeneous lane types. Проверить retained checkpoint и холодную повторную проекцию, смену source/receiver/return lane и отказ при подмене BIR. Проверить exact ports даже при неиспользуемом scalar parameter. За пределами четырёхоператорного exact source shape, alias, escape, ref и nested tuple сохраняются штатные отказы. Host/Linux предоставляет RTL captures.

## FG-01/02 · Tuple sequential copy updates

- [ ] Core Roslyn/BIR/HWIR, acceptance NotRun. По [tuple scalar BIR](#fg-0102--tuple-scalar-bir-projection) закрепить root с original=(a,b), copy=original, original=(c,copy.Item1), copy=(original.Item2,original.Item1), original=(copy.Item2,original.Item2), return copy.Item1. Для всех полей и обоих локалов сравнить с независимым CLR oracle; проверить последовательность из 1 и 16 replacements, mixed scalar types и повторное чтение lane в одной RHS. Сверить exact target/receiver, source-ordered SSA, canonical retained BIR, HWIR and RTL. При 17 replacements, ref, escape, third local, чужом поле или несоответствующей lane type ожидать профильный отказ. Kernel owner передаёт pinned source и CLR vectors, Host/Linux — захват.

## FG-04 · Bounded RAM inner mask address

- [ ] Core Roslyn/HWIR/CIRCT, NotRun. По C550 использовать прямой адрес ((n & 31) + 1) & 63 в 64-байтовом банке в ExtractBoundedRam и ExtractMemoryBir / MaterializeMemoryBir. Повторить checked и unchecked, константу слева и справа от ADD, обе стороны RAM и независимые CLR адреса на 0, 31, 32, -1, Int32.MinValue/MaxValue. Сверить signed Int32 input, AND→ADD→AND и эффекты OldData/NewData при совпадении адресов. Ожидать отказ без внешней маски, при отрицательном шаге, при step > Int32.MaxValue - innerMask, несовпадении signedness и при неверно закреплённом retained BIR. Kernel owner передаёт закреплённый C# и независимый эталон, Host/Linux предоставляет RTL-захваты.

## FG-04 · Bounded RAM inner mask helper

- [ ] Core Roslyn/HWIR/CIRCT, NotRun. По [прямому профилю](#fg-04--bounded-ram-inner-mask-address) использовать точный helper static int Address(int x) => unchecked(((x & 31) + 1) & 63) и вызов Address(x: r) от одного Int32 формального входа. Повторить с единственным return, в основном и отдельно закреплённом файле того же типа. Проверить порядок AND→ADD→AND и совпадение адресов с CLR по ExtractBoundedRam и сохранённому BIR. Проверить checked отдельно через действующий helper preflight. Требовать отказ на неверном source pin, другом типе, аргументе с побочным эффектом, лишних операторах за пределами прежнего helper summary или переполнении. Kernel owner передаёт исходник и независимые CLR-векторы, Host/Linux предоставляет RTL-захваты.

## FG-03/C01 · Ternary short-circuit operands

- [ ] Core CFG/FSM и Core Verification, acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` со штатными request и producer pins провести `gate && (pick ? yes : no)` и `gate || ((pick ? x : y) < limit)` с exact Bool и Int32 lanes. Повторить до HWIR, по direct HWIR профилю и через холодное чтение retained BIR с теми же pins. Независимый CLR oracle проверяет все Boolean комбинации и signed границы Int32, обе ветви, оба режима short-circuit и вложенный тернарный выбор. Сверить типы и входы Select/mux. Неподтверждённое checked переполнение, переменный/нулевой делитель и вызов с эффектом в любой ветви должны сохранять диагностический отказ, включая HWR0405 на недоказанном кратком замыкании. Kernel owner предоставляет закреплённый C# и CLR-векторы, Host/Linux предоставляет RTL-захваты.

## FG-08/09/12/14 · Dual root named port compatibility

- [ ] P07, Core Orchestration и Core Verification, SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Повторить [dual-root export/inspect](#fg-080914--dual-root-cli-v1) для двух pinned scalar roots с переставленными именованными входами, например `(byte x, ushort y)` и `(ushort y, byte x)`. Kernel owner предоставляет независимые CLR-векторы с разными ширинами и значениями и отдельный случай с равной шириной и некоммутативной операцией. Target owner предоставляет отдельные закреплённые schedules и разные глубины wrappers. Каждому root передать аргументы CLR по его формальным именам. В обоих replay tuples поля следуют порядку worker 0 и top. Сверить именованные RTL connections и signals, exact sidecar каждого root, пять RTL модулей, accepted/retired/dropped для каждого worker, tag, stall, reset и drain.
- [ ] Host/Linux предоставляет exact vectors, approved tool pins и отдельный capture для первого и холодного inspect. Отклонить переставленные поля ожидаемого tuple без соответствующего изменения named vectors, а также переименование, смену регистра имени, дублирующееся имя, смену ширины, signedness, направления, kind или clock domain, лишний и пропущенный порт. При подмене порядка в отдельном sidecar с прежним export pin либо в закреплённом export с исходной issued plan ожидать отказ. Сверить прежнюю пару с одинаковым порядком и однокорневый legacy dual по точным байтам top, wrappers и sidecars.

## FG-04/C550 · Bounded RAM signed inner mask offset

- [ ] Core Memory SSA и Core Verification, acceptance NotRun. По [предыдущему профилю](#fg-04--bounded-ram-inner-mask-helper) провести `((index & 31) - 1) & 63` и `((-1) + (index & 31)) & 63` в 64-байтовом банке через ExtractBoundedRam и ExtractMemoryBir / MaterializeMemoryBir. Повторить checked и unchecked, прямой вход, exact pinned helper и холодное чтение с прежними request/producer/snapshot pins. Независимый CLR oracle проверяет все 32 младших комбинации, отрицательные входы, Int32.MinValue/MaxValue, обе стороны RAM и коллизии OldData/NewData. Сверить signed Int32, AND→ADD→AND и UInt32 bits 0xFFFFFFFF смещения. Контрольный `((index & 31) - 1) & 31` сохраняет прежний сокращённый BIR, если прежний summary уже доказывал его.
- [ ] Сверить верхний край `delta = 2147483616` при inner mask 31 и отрицательный край с offset −2147483648. Для checked `(index & 31) + 2147483617`, checked `(index & 31) - (-2147483648)`, literal minus masked input, маски вне depth и неверного helper pin требуется профильный отказ. На retained границе проверить raw signed bits, положительное переполнение, zero delta внутри явного AND→ADD→AND и подмену BIR pin. Kernel owner передаёт закреплённый C# и независимые CLR-векторы, Host/Linux предоставляет exact RTL-захваты.

## FG-10/T06 · Signed16 nearest-ties-even wrap

- [ ] Core Numeric/FU и Core Verification, acceptance NotRun. Kernel owner передаёт два Int16 входа и C# root с exact source order: Int32 widen обоих аргументов, `p = a*b`, `q = p >> F`, `parity = q & 1`, `biased = p + bias`, `sum = biased + parity`, арифметический `sum >> F`, unchecked truncate Int16. Использовать буквальный Int32 bias `(1 << (F-1)) - 1`, включая нулевой bias и unchecked ADD при F=1. Владелец цели предоставляет pinned schedule и ресурсы widen, multiply, shift, AND, add и truncate. Через [штатный fixed-point вызов](#fg-10t06--fixed-point-mul-v1) запустить `--fixed-point-profile signed16-nearest-ties-even-wrap --fixed-point-fraction F` для F=1…15. Сверить `NearestTiesEven`, `Wrap`, BIR, оба закреплённых shift counts и физические issue/forwarding/retirement. Повторить с `--fixed-point-vectors` и `--fixed-point-vectors-sha256` при новом вызове с теми же request, snapshot, schedule, profile, HWIR и RTL pins.
- [ ] Независимый эталон использует Int64 product, DivRem с делителем 2^F, сравнение удвоенного модуля остатка с делителем, коррекцию по знаку произведения при превышении половины или нечётном quotient на точной половине, затем wrap до Int16. При F=2 произведения ±2, ±6, ±10, ±14 дают 0, ±2, ±2, ±4 соответственно. Проверить соседей каждой половины, F=1 и 15, пару (Int16.MinValue, Int16.MinValue), знаки, wrap, stalled valid и reset/drop перед retirement. Проверить один retirement на принятый и не сброшенный элемент после полного drain.
- [ ] На независимых копиях подменять fraction 0 и 16, parity mask, один из shift counts, знак/тип widening, bias, источники обоих ADD и signed output. Ожидать FG10-FIXED-MUL на неподходящем плане, профильный отказ на неверных pins и FG10-FIXED-REPLAY при несовпадении наблюдения. Сверить предыдущие профили и отдельно получить RTL-захват от Host/Linux. CandidateOnly сохраняется на уровне HWIR replay.

## FG-15/O14 · Immediate delegate identity conversion

- [ ] Core Semantic и Core Verification, acceptance NotRun. По [исходному профилю](#fg-15--cfg-static-local-source-model) провести `((Func<int,int>)(Func<int,int>)B)(x)` и `((Func<int,int>)(Func<int,int>)B).Invoke(x)` для обычного статического helper и соседних static local функций одного метода. Сверить Roslyn operation tree с exact identity conversion и точный target в source closure, typed BIR, HWIR и в независимом `pipeline qualified-candidate` source verifier. Повторить с дополнительными скобками, двумя exact identity casts и явной ветвью CFG. Kernel owner передаёт pinned source и CLR oracle для обоих направлений ветвления, границ Int32 и именованных аргументов с переставленными ordinal. Отдельно проверить обычный вызов без лишнего cast.
- [ ] Ожидать прежний типизированный отказ для сохранённого delegate, захваченного receiver, приведения через object или другой delegate type, ref/out и вызова к чужому source owner. В qualified-candidate использовать самостоятельно закреплённые source и graph pins и подменить только target либо одно объявление. Host/Linux предоставляет независимый RTL-захват.
- [ ] Для сквозного qualified-candidate HB/Host предоставляет захват одной попытки, approved manifest/lock, bridge index и closure pins. Core Binding отдельно закрепляет independent CSC closure profile и binding ID. Эти входы требуются дополнительно к штатному `csharp-hls produce` и CLR oracle.

## FG-16/M02 · Fresh bounded rectangular shape

- [ ] Core Memory SSA и Core Verification, acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` со штатными request и producer pins и `--schedule`/ `--schedule-sha256` провести `(new int[4 + (n & 3), 4]).Length` и отдельные roots для LongLength, Rank, GetLength/GetLongLength/GetLowerBound/GetUpperBound по всем допустимым константным осям. Повторить до HWIR и с cold-open retained BIR. Kernel owner передаёт независимые CLR-векторы для rank 2…4, signed inputs включая отрицательные, zero axes в начале и конце, точный максимум 256, пустой прямоугольник и положительную постоянную форму из прежнего профиля. Ожидать Int32 длины, Int64 LongLength/GetLongLength, lower bound 0 и upper bound −1 на оси длины 0. Сверить один расчёт каждой размерности в порядке исходника, exact axis, ширину результата, операции произведения, исходный retained BIR для прежней формы и отсутствие materialized RAM.
- [ ] Для structured helper сверить обе ветви с CLR, включая query, который использует лишь одну ось. Подменить отдельно вторую размерность на отрицательную, неподтверждённую или способную выбросить исключение, проверить ось вне rank и runtime axis, initializer, escape и консервативный product bound свыше 256. Ожидать профильный отказ HWR0402 либо связанный отказ оценки выражения. Host/Linux предоставляет независимый RTL-захват.

## FG-16/M02 · Owned local rectangular shape

- [ ] Core Memory SSA и Core Verification, acceptance NotRun. По [штатному вызову fresh shape](#fg-16m02--fresh-bounded-rectangular-shape) передать pinned C# с `int k = n; var a = new int[k & 7, 4]; k = 0; return a.Length + a.GetLength(0);` и независимый CLR oracle `5 * (originalN & 7)`. Отдельно проверить GetLongLength, Rank, обе границы, нулевую ось, несколько запросов и объявление до ветвления с использованием формы после join. Сверить exact local symbol, вычисление размерностей в порядке объявления, их повторное использование через одни SSA values, typed BIR и scalar HWIR. Повторить cold-open с теми же pins. Kernel owner поставляет CLR-векторы, target owner — schedule, Host/Linux — захват.
- [ ] Отказ до HWIR при element read/write, alias, escape, capture, переопределении local, dynamic axis, другом receiver либо недоказанной размерности. Повторить прежние fresh, SZ и постоянные таблицы с их BIR pins.

## FG-05/06/A06 · Net FU route capacity

- [ ] Core Scheduling/Verification, acceptance NotRun. По [C552](#c552--fg-0506--a06--syntheticnotrun) через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir` с request/producer/schedule pins подать `(pick ? a < pivot : b < pivot) ^ (other ? u : v)` для Boolean селекторов и Int32 сравнения. Target owner задаёт один Bool Select ресурс, пул ёмкости два для signed LessThan и Int32 Select, а также отдельный XOR. Occupancy и II равны единице. При rewrite ожидаются один Int32 operand mux и один signed compare в двух экземплярах общего пула, один Bool Select и XOR. Сверить расписание, зависимости guard/data, ready и latency, exact C552 source bindings и обе ветви с CLR oracle на signed границах. Повторить до RTL с CandidateOnly и при холодном открытии с новыми checkpoint pins.
- [ ] Отклонить неподтверждённый тип маршрута, отсутствующий target row и непомещающийся рост demand. При равной потребности до и после rewrite в перегруженных пулах сохранить штатную диагностику планирования. Повторить C553 без входного mux и старый C552 с отдельным mux pool. Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват.

## FG-05/06/T12 · Unsigned logical shift BIR

- [ ] Core Roslyn/Allocation, acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` с request, producer и schedule pins подать `pick ? (a >>> count) : (b >> count)` отдельно для UInt32 и UInt64. Два плеча должны иметь одинаковый typed ShiftRight с Int32 count. Повторить до HWIR, выбрав один shift FU и одну совместимую data Select строку, как в C552. Ожидать один логический сдвиг, один data mux и прямой общий count. Проверить выдачу, готовность и retirement в стандартном FixedPipeline латентностью из закреплённого расписания. Повторить до RTL с CandidateOnly и при холодном открытии.
- [ ] Kernel owner передаёт отдельный CLR oracle `(pick ? a : b) >> count` для unsigned входов, включая старший бит, MaxValue, ноль, счётчики −1, 0, 31, 32, 63, 64 и Int32.MinValue. Target owner передаёт pinned schedule. Сверить проверяемый checked/unchecked профиль, различающиеся счётчики с отдельным signed Int32 route, отказ при отсутствии обязательной типизированной строки и сохранение действующего signed `>>>` пути. Host/Linux предоставляет независимый RTL-захват.

## FG-06/A07 · Fixed value dependence reconciliation

- [ ] Core Scheduling/Verification, acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir` с request/producer/schedule pins провести signed shift с вычисляемыми data и count, signedness bridge при widening, отрицание, ROM address, обычный Select и перестроенный C552 route. Повторить с несколькими roots и CSE, общим producer на нескольких входах и отдельными результатами. Независимый эталон сопоставляет BIR producer/consumer с ближайшими запланированными producer за HWIR cast/mux/ROM, проверяет ready cycle, допустимый тактовый путь и общий retirement. Повторить на холодном checkpoint с точными pins.
- [ ] На границе `FixedPipelinePlan.Build` удалить Value edge из двух операций одной стадии с индивидуальной задержкой 60 ps при периоде 100 ps. Пересчитать problem digest и certificate. Ожидать отказ о несовпадающей зависимости до forwarding. Повторить с лишним или дублированным edge, несовпадением operation IDs и заменой HWIR operand за вспомогательным cast при прежнем typed BIR. С правильным edge и той же стадией ожидать штатный отказ по 120 ps. Разделить операции по стадиям и сверить сохранение готовности и результата. Kernel owner передаёт CLR-векторы, target owner — расписание, Host/Linux — захват.

## FG-06/A07 · Fixed direct operand identity

- [ ] Core Scheduling/Verification, acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir` с request/producer/schedule pins провести `(a + 3) - (b * 2)`, bitwise-путь, выбор из двух разных значений и bounded ROM. Сверить exact opcode, ordered source/port arguments и данные CLR на разных входах. Повторить для нескольких корней с общими именами входов, rewritten C552 Select, C553 с удалённым mux и cold checkpoint.
- [ ] На границе `FixedPipelinePlan.Build` поменять местами входы Subtract, true/false у Select, заменить формальный вход либо константу другим однотипным ID, подменить ROM address другим формальным входом и заменить sub на add. Оставить оба исходных набора Value edges и закреплённый BIR/сертификат. Требовать отказ на ordered operand или opcode до forwarding. Проверить прежние формы shift/compare с вспомогательными узлами по [проверке зависимостей](#fg-06a07--fixed-value-dependence-reconciliation). Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват.
## FG-06/A07 · Fixed comparison identity

- [ ] Core Scheduling/Verification, acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir` с request/producer/schedule pins провести шесть операторов сравнения, все четыре word32/64 типа, равенство Bool и поддержанные promoted narrow operands. Проверить signed и unsigned CLR на границах, одинаковые и разные входы, `pick ? a > pivot : b < pivot` и `pick ? a <= pivot : b >= pivot` с общим comparator FU и закреплёнными типизированными маршрутами C552. Сверить exact opcode, operands, инверсию, forwarding и cold checkpoint.
- [ ] На границе `FixedPipelinePlan.Build` подменить отдельно порядок операндов, полярность результата, `lt_signed`/ `lt_unsigned`, источник за NOT или тип входа. Сохранить исходные BIR Value edges и сертификат. Ожидать отказ сравнения до CSE/forwarding. Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват.
## FG-05/06/T12 · Fixed shift wiring

- [ ] Core Scheduling/Verification, acceptance NotRun. По [штатному вызову T12](#fg-0506t12--unsigned-logical-shift-bir) провести ShiftLeft и ShiftRight на Int32, UInt32, Int64, UInt64 отдельно и после C552 sharing. Для signed `>>>` сверить форму с явным reinterpret к unsigned и обратно там, где её допускает BIR. Kernel owner передаёт независимые CLR-векторы для знакового старшего бита, отрицательных и граничных счётчиков, одинаковых и разных counts в правой и левой ветвях. Target owner передаёт pinned schedule. Сверить exact data/count routes, masks 5/6, forwarding и cold-open.
- [ ] На границе `FixedPipelinePlan.Build` подменить отдельно arithmetic/logical opcode, data/count, 32/64 width или цепочку преобразования счётчика с сохранением прежних BIR edges и certificate. Ожидать диагностический отказ до CSE/forwarding. Повторить с подменой signed wrapper и со счётчиком из другого однотипного формала. Host/Linux предоставляет независимый RTL-захват.
## FG-05/06/A06 · Fixed conversion wiring

- [ ] Core Scheduling/Verification, acceptance NotRun. По [штатному вызову C552](#fg-0506a06--net-fu-route-capacity) провести `unchecked((ulong)signedInt)`, `(long)unsignedInt`, `unchecked((uint)signedLong)`, `unchecked((int)unsignedInt)` и по отдельности преобразования с `char` и `ushort`. Проверить exact BIR input/output signature, sign/zero extension, усечение и bitcast. Для смены signedness при расширении проверить два физических шага и их порядок. Повторить с C552 условным общим FU, cold checkpoint и отдельным CLR oracle на −1, минимуме signed и старшем бите unsigned. Kernel owner передаёт pinned source и CLR-векторы, target owner — расписание, Host/Linux — захват.
- [ ] На границе `FixedPipelinePlan.Build` подменить исходный формальный вход однотипным, расширение знака на расширение нуля, внутренний тип или финальный bitcast при прежнем сертификате. Проверить отказ до CSE/forwarding. Для char/ushort сохранить точные CLR сигнатуры в ресурсном профиле, хотя физическая разрядность одинакова.
## FG-16/M02 · Fresh rectangular zero read

- [ ] Core Memory SSA/Verification, acceptance NotRun. По [штатному вызову fresh shape](#fg-16m02--fresh-bounded-rectangular-shape) передать `(new int[4 + (n & 3), 4])[i & 3, j & 3]` и аналогичные корректные rank 3/4, Boolean и signed/unsigned элементы. Kernel owner передаёт независимые CLR-векторы для обеих границ каждой координаты, нулевого результата и общего объёма 256. Сверить typed default, порядок вычисления всех размеров перед координатами, отсутствие RAM и повторное открытие retained BIR. Повторить внутри structured helper. Target owner передаёт расписание, Host/Linux — захват.
- [ ] Проверить профильный отказ при нулевой достижимой длине, отрицательной координате, индексе на границе длины, объёме выше 256, недоказанной размерности, write или ref. Повторить случай с fault в размере или индексе при маске конечного значения. Сверить прежние constant-table read и local rectangular shape.
## FG-16/M02 · Owned local rectangular zero read

- [ ] Core Memory SSA/Verification, acceptance NotRun. По [штатному вызову owned local shape](#fg-16m02--owned-local-rectangular-shape) передать `int k = 4 + (n & 3); var a = new int[k, 4]; k = 0; return a[i & 3, j & 3] + a.GetLength(0);`. CLR oracle ожидает `4 + (n & 3)`. Повторить с несколькими чтениями, Boolean и wide элементами, rank 3/4, проходом через CFG join и двумя разными точными local declarations. Сверить один расчёт размеров, source order координат, типизированный ноль, отсутствие RAM и cold-open. Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват.
- [ ] Повторить с одним unsafe read среди нескольких, нулевой осью, индексом на верхней границе, alias, write, ref, capture, escape и исчерпанием proof budget. Требовать отказ до HWIR. Повторить прежние fresh read, constant table и local shape без чтения элементов.

## T36/RW54 · Guarded probe phase reachability

- [ ] Core CLI/Verification, acceptance NotRun. По [v3](#t36rw54--public-intent-and-state-probe-v3) провести `csharp-hls prepare-guarded-ram-rtl`, `inspect-guarded-ram-rtl` и `inspect-guarded-ram-circt-probe-parity`. Kernel owner даёт один BIR, два плана и независимые vectors/v2 с фазами commit и возвратом. Независимо вывести календарь из CFG и физических задержек каждой стороны. Проверить ветвление, цикл с повторной записью, launch, wait, disabled holds, reset после первого launch и valid ровно на предельном разрешённом фронте. Host/Linux передаёт четыре независимых EXT03 capture и pins.
- [ ] При согласованном пересчёте производных pins сдвинуть событие вместе с intent, Q и flags на недостижимый фронт, подменить Phase, сократить или удлинить путь к valid, превысить bound на один enabled edge. Требовать отказ на подготовке даже без timing receipt. Повторить с v1/v2. Отдельно проверить достижимую ветвь с неверным предикатом через cold BIR replay и внешнее исполнение.

## T36/RW54 · Guarded HWIR write selection

- [ ] Core CLI/Verification, acceptance NotRun. По [календарю](#t36rw54--guarded-probe-phase-reachability) и [probe v3](#t36rw54--public-intent-and-state-probe-v3) провести подготовку и повторное открытие shared/separate с одним BIR, двумя pinned HWIR и vectors/v2. Kernel owner передаёт независимые ветви, последовательность commit и ожидаемые байты. Проверить обе линии по отдельности, отсутствие выбора, запись прежнего байта, разные wait и disabled holds, reset после launch и завершение на верхней границе. Сверить четыре захвата Host/Linux и сохранение v1/v2.
- [ ] Подставить structurally reachable PC из противоположной ветви, событие при ложном guard с неизменным Q, пропуск записи того же байта, иной selected byte, раннее completion. Пересчитать зависимые pins сценария и ожидать отказ reader при расхождении с HWIR. Для другого source Order или Step сверять сохранённый BIR через cold replay. Отдельно проверить отмену, depth limit и прежнюю диагностику RamHwirTrace.

## T29/RW48 · Reset image binding

- [ ] Core Verification, acceptance NotRun. По [paired RAM observation](#t29rw48--paired-ram-observation-v1) открыть через `inspect-cpu-step-rtl` и `reopen-cpu-step-parity` профили reset-before-store и reset-after-store. CPU/Host передаёт STA-first request, capture, независимый первый кадр и исходные 65536 байт. RAM/Host снимает события и итоговый образ, владелец цели фиксирует enabled slots. Проверить адрес, совпадающий с операндом STA, отдельный адрес и запись прежнего значения. До store требуются ноль записей и initial SHA кадра, после одна и result SHA даже при равных SHA. Подменить initial или result pin, пересчитать SHA observation и требовать отказ T29-LIVE-STEP-MEMORY при несоответствии в reader. Отдельно исключить лишнюю запись и повторный commit на hold.

## T36/RW54 · Guarded all-bank commit replay

- [ ] Core CLI/Verification, acceptance NotRun. По [guarded HWIR](#t36rw54--guarded-hwir-write-selection) провести `csharp-hls prepare-guarded-ram-rtl`, `inspect-guarded-ram-rtl`, `inspect-guarded-ram-circt-probe-parity` на одном закреплённом BIR с shared/separate и vectors v1/v2. Kernel owner передаёт независимые CLR-трассы с двумя банками, чтениями разной задержки, разным числом disabled edges, циклом, пропуском блока, совпадением данных и записью двух байтов по одному адресу вне выбранного банка. Векторы должны покрывать обе ветви и обе ложные защиты. Host/Linux передаёт четыре независимых захвата и pins, повторное открытие идёт в новом процессе.
- [ ] Требовать совпадения физических mux всех банков с группами записей на enabled edge, логического пути после удаления PC регистров чтения, номеров Step, общего числа commits и обеих длин в физических фронтах. Перенести Step на другое посещение того же PC, поменять адрес, данные, порядок записей одной ячейки, номер банка, lane flags, число commits, убрать запись прежнего значения вне выбранного банка. При обновлённых зависимых SHA ожидать InvalidDataException. Подменить один байт при промежуточном retirement, восстановить финальный образ, переставить имена целей только для одной транзакции с различимыми историями. Для точных имён, порядка BIR и охвата необъявленных линий обязателен отдельный cold replay. В RTL наблюдается выбранный банк. Для физического sharing нужен mapped netlist.

<a id="fg-16--fresh-index-acceptance"></a>

## FG-16/M02 · Fresh shape in index ranges

- [ ] Core Roslyn/Verification, acceptance NotRun. По [bounded shape](#fg-16m02--fresh-bounded-rectangular-shape) выполнить `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` по штатному request с producer и schedule pins. Для `var a = new byte[4]; return a[(new byte[n & 3, 2]).GetLength(0)];` сверить диапазон 0…3 и byte zero. Повторить для SZ и rank 2…4, rank/length, проверенных преобразований LongLength, индекса таблицы с различимыми элементами, вложенной формы и нулевой оси. Kernel owner передаёт CLR значения и порядок вычисления размеров, Core проверяет typed BIR, cold reopen, HWIR и отсутствие выделения дополнительной RAM, Host/Linux передаёт захват.
- [ ] Для пустой оси проверить GetUpperBound == −1, отказ прямого чтения по этому индексу и допустимую компенсацию +1. Для неизвестной размерности даже на другой оси, недопустимой оси, alias/escape, превышения 256, исчерпания общего бюджета или глубины требовать профильный отказ до HWIR. Отдельно проверить совместимость прежних таблиц с initializer и обрезку по разрядности.

<a id="fg-10--unsigned16-nearest-ties-even-wrap"></a>

## FG-10/T06 · unsigned16 nearest ties even wrap

- [ ] Core Numeric/FU и Verification, acceptance NotRun. По [штатному вызову](#fg-10t06--fixed-point-mul-v1) выполнить `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-nearest-ties-even-wrap --fixed-point-fraction F --architecture fixed --stop-after rtl --clocked-rtl CandidateOnly` с request, snapshot, producer, schedule и SHA. Kernel owner передаёт независимые CLR-векторы для F=1…16 и точный root с двумя ushort, расширением каждого до uint, p=a*b, q=p>>F, parity=q&1u, biased=p+bias, sum=biased+parity, unchecked ushort(sum>>F). В исходнике F — литерал Int32 и bias — литерал UInt32 со значением 2^(F−1)−1. Проверить девять операций, два логических сдвига, маску uint, цепочки forwarding, FU issue и retirement. Target owner передаёт расписание.
- [ ] Повторить с `--fixed-point-vectors` и `--fixed-point-vectors-sha256` при тех же pins профиля и артефактов. Эталон Int64 использует частное и остаток. При F=1 пары (1,1) и (1,3) дают 0 и 2. При F=16 пары (1,32768), (3,32768), (65535,65535) дают 0, 2, 65534. Проверить соседние остатки, нечётное частное при чётном произведении, wrap при F=1, hold со сменой входов, reset при заполнении, valid на retirement, drain. Подменить тип маски, shift count, источник parity, bias, знак данных, FU pin или один постфронтовой результат. Ожидать FG10-FIXED-POINT, FG10-FIXED-MUL либо FG10-FIXED-REPLAY на соответствующей границе. Нулевой F и 17 отклонить. Host/Linux предоставляет независимые native и CIRCT captures с tool pins. Отдельно повторить signed ties-even и unsigned half-up.

<a id="fg-080914--joint-reset-coverage-v3"></a>

## FG-08/09/14 · Joint reset coverage v3

- [ ] Core Architecture/Verification, acceptance NotRun. Для `csharp-hls produce --result-format elastic-dual-v1` с pinned export, expectations, trace и для `csharp-hls dual-root-inspect` по [паре roots](#fg-080914--dual-root-cli-v1) использовать `--dual-elastic-require-coverage joint-reset-v3`. Kernel owner передаёт независимые очереди, узнаваемые payload и независимые pins. Включить alternating contended grants, isolated stall и held output каждого worker, stall зарегистрированного общего выхода на последнем фронте перед reset, обе очереди с незавершёнными передачами на самом reset, затем отдельное завершение каждого worker до следующего reset. Сверить для каждого accepted = retired + dropped. Повторить с разными глубинами и совпадающими payload.
- [ ] Разделить потери на разные reset, убрать stall непосредственно перед общим reset, повторить reset после retirement только одного worker, подменить tag при совпадающем payload. Для неполного покрытия требовать FG-08/09-COVERAGE, для неверной передачи отказ replay. Сравнить прежние режимы true, round-robin-v2 и отсутствие флага на тех же входах. Host/Linux передаёт pinned EXT03 vectors и независимый захват 5…4096 фронтов для обеих форм, затем cold reopen.

<a id="fg-16--local-shape-index-range"></a>

## FG-16/M02 · Local shape in index ranges

- [ ] Core Roslyn/Verification, acceptance NotRun. По [fresh shape](#fg-16--fresh-index-acceptance) провести `var shape = new byte[n & 3, 2]; n = 0; var a = new byte[4]; return a[shape.GetLength(0)];` и вариант с различимыми значениями таблицы. Владелец kernel передаёт независимые CLR ожидания для исходного n=0…3 и отрицательных n. Проверить равенство исходных символов при source и CFG, один захват размерностей в объявлении, повторное чтение через прежние SSA значения после изменения n, вложенную форму другого массива, LongLength, часть пути через CFG join и пустую ось. Сверить сохранённый BIR, HWIR и RTL capture при независимых schedule и Host pins.
- [ ] Заменить точный symbol одноимённым из другой области, добавить alias, запись, ref, capture, escape, неподдержанный размер второй оси или индекс ровно на границе. Требовать bounded refusal до HWIR. Отдельно проверить исчерпание общего бюджета при нескольких вложенных ссылках на декларации и сохранение прежних постоянных таблиц.

## T29/RW48 · Store hold and busy start stimulus

- [ ] Core Verification, acceptance NotRun. По [RAM retirement](#t29rw48--ram-retirement-v1) открыть `inspect-cpu-step-rtl` и `reopen-cpu-step-parity` с обеими независимыми RAM observations. В `store-stall` сверить три disabled фронта до первой STA-записи. В порядке фронтов start, response_valid и read_data равны (1,1,~A), (0,1,A), (0,0,0). После единственной записи требовать disabled (1,1,~A) и неизменные Q. В `busy-start` удерживать start до выхода из cooldown, наблюдать idle edge без start, затем ровно один fetch от нового start. Для reset сверить весь вектор Q с первоначальным reset и приоритет над start.
- [ ] Удалить один hold, заменить входной байт или валидность, включить enable на hold, заменить idle edge запуском, изменить одно поле Q при reset. Требовать отказ RAM reader при отклонении предъявленного сценария. CPU/Host передаёт независимые SEM и исходный образ, target owner — календарь, RAM/Host — события и image SHA, Host/Linux — захваты.

## C624 · Retained NOP symbol binding

- [ ] Core Verification, acceptance NotRun. По [retirement state](#c624--retirement-state-inspection-v1) провести `inspect-cpu-window` для legacy STA/NOP и смешанного окна после SEM admission. Проверить совпадение Step в закреплённых расписаниях STA и в BIR всех NOP, одинаковые канонические NOP байты для разных PC. При согласованных производных pins подменить Step, оставить пустой ProcessOp или NOP id, поменять один NOP id во втором NOP кадре. Требовать типизированный отказ checkpoint reader. Для точного ProcessOp сверить отдельный Roslyn replay. CPU/Host передаёт исходник, утверждённые семантические кадры, pins и cold checkpoint.

- [ ] Повторить через `CpuWindowCheckpointStore.Open` и `inspect-cpu-window` с непустым, но другим `process=M:...` во всех NOP, с подменой exactSymbol только во втором STA, дублирующим exactSymbol и неподдержанной версией заголовка STA BIR. Согласовать производные pins и ожидать InvalidDataException на границе Store. Положительные окна с одним NOP и несколькими NOP, включая STA → CMA → STA → NOP после SEM admission, должны сохранить общий ProcessOp. Полную проверку графа, effect map и CMA оставить отдельному typed replay. Acceptance NotRun.

## C593 · FU axis bound resource

- [ ] Core/CPU/target, acceptance NotRun. По [изолированным осям](#c593--isolated-fu-capacity-and-ii) сравнить через `pipeline compare-cpu-window` baseline и кандидата с изменённой capacity или II у non-memory строки без привязанной операции. При достижении сравнения ожидать FG-CPU-WINDOW-TARGET с ID ресурса. Повторить с одним разрешённым FU и одной неиспользуемой строкой одновременно. Допустимые изменения ADD16 и поддерживаемого II отдельного OperandAddress или CmaComplement должны пройти проверку оси на обеих схемах при соблюдении календаря. CPU/Host передаёт независимые SEM и retained pins, target owner — варианты C552–C554.

## C624 · Rebuilt shared frame calendar

- [ ] Core Orchestration/Verification, acceptance NotRun. По [C624](#c624--retained-nop-symbol-binding) открыть через Store и `inspect-cpu-window` штатную пару из ReserveSingleAdder. Проверить совпадение восстановленного shared по всем STA кадрам, назначения, физические интервалы, retirement и отдельных OperandAddress/CmaComplement. Подменить один calendar row, binding intent или retirement в позднем shared STA при сохранённых dispatch gaps и пересчитанных зависимых pins. Требовать отказ checkpoint reader либо предшествующего admission. Повторить legacy STA/NOP и смешанный профиль после независимых SEM. CPU/Host передаёт retained пары и oracle, target owner — расписание.

## T29/RW48 · Store reset restart boundary

- [ ] Core Verification, acceptance NotRun. Для [reset image binding](#t29rw48--reset-image-binding) повторить native и paired native/CIRCT с независимыми RAM events. Требовать reset на предпоследнем фронте и запуск ровно одного fetch в Q на последнем фронте с initial PC/A и ordinal=0. В RAM events отсутствует приём этого fetch. До store остаётся ноль записей, после store одна. Убрать restart, вставить лишний фронт между reset и restart, заменить PC/A, opcode fault либо добавить ошибочно принятый fetch. Ожидать T29-LIVE-STEP-MEMORY. CPU/Host передаёт кадры и образ, RAM/Host — события, Host/Linux — захваты.

## T36/RW54 · VCD input transitions within a stimulus slot

- [ ] Core CLI/Verification, acceptance NotRun. По [VCD port reconciliation](#t36rw54--guarded-ram-vcd-port-reconciliation) выполнить `inspect-guarded-ram-circt-probe-parity --probe-vcd true` с картой и четырьмя закреплёнными VCD. Host/Linux передаёт точные Icarus VCD, capture receipts и tool pins. Независимый runner сверяет каждый записанный переход clock, reset, enable и payload в пределах 1 ns, завершённый dumpvars при #0, установившиеся Q и stdout. Положительные случаи включают неизменный вход без новой записи и повтор того же значения.
- [ ] Между двумя отметками времени внедрить clock 0→1→0 либо входной байт с возвратом к штатному значению до границы слота. Отдельно внедрить X/Z после установленного входа, пропустить закрывающий $end для $dumpvars. Сохранить план и stdout, обновить waveform pin и SHA файла захвата. Ожидать FG14-GUARDED-BANK-VCD для каждой подмены. Для вывода о mapped sharing нужны независимые netlist и отчёт привязки.

## FG-16/M02 · CFG source-owned array index proof

- [ ] Core Roslyn/Verification, acceptance NotRun. По [local shape index](#fg-16--local-shape-index-range) выполнить `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` для `var shape = new byte[n & 3, 2]; n = 0; var t = new byte[] { 11, 22, 33, 44 }; return t[shape.GetLength(0)];`. Kernel owner передаёт независимые CLR значения 11/22/33/44 по исходному n, включая отрицательные n, и вариант с CFG join. Сверить exact local table, typed ROM/Select и вычисление каждого индекса на штатном CFG пути. Повторить со свежим SZ и `(new byte[4 + (n & 1), 2])[shape.GetLength(0), 1]`, где результат byte zero и каждый размер вычисляется до индексов.
- [ ] Подставить ссылку на одноимённый local или поле, alias, неподдержанный axis или индекс 4. Ожидать штатный отказ до HWIR. Повторить прежние constant-table формы, private static readonly table, fresh/local zero read и циклический RAM профиль без расширения области допуска. Target owner передаёт независимое расписание, Host/Linux — захват после проверки typed BIR и cold reopen.

## FG-16/M03 · CFG jagged index proof

- [ ] Core Roslyn/Verification, acceptance NotRun. По [CFG M02](#fg-16m02--cfg-source-owned-array-index-proof) провести `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` для локального `int[][] t = { new[] {11}, new[] {21, 22} };` и `int r = t[n & 1][t[n & 1].Length - 1]; if (n == 3) return r + 1; return r;`. Kernel owner передаёт независимые CLR значения 11 и 22, для n=3 — 23. Отдельно проверить `t[n & 1].GetLongLength(0)`, свежий литерал и выбор строки без материализации массива. Сверить два вычисления row selector по местам исходника в чтении, исходный порядок row и column, Int64 длину при Int32 индексе, typed ROM/Select и cold reopen. Target owner предоставляет расписание, Host/Linux — захват.
- [ ] Подставить другой selector с иным диапазоном или чтением изменяемого ref, смешать строки разной длины с небезопасной корреляцией, добавить alias, пустую строку или выход за пределы. Ожидать штатный отказ до HWIR. Отдельно проверить CFG, в котором весь nested receiver заменён захватом array value. Такой capture остаётся вне данной формы допуска. Повторить legacy прямоугольный lookup и собственный локальный SZ read.

## FG-15/O14 · CFG immediate delegate capture

- [ ] Core Roslyn/Verification, acceptance NotRun. По [immediate static delegate](#fg-15--immediate-static-delegate-v1) провести `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` для `return ((Func<int,int>)Pick)(flag ? a : b);`, где Pick — точный static helper в той же Compilation. Повторить с named arguments и static local helper. Kernel owner передаёт независимые CLR значения, порядок вычисления аргументов и обе ветви. Проверить, что CFG capture получателя приходит из одного точного method group definition по всем входящим рёбрам, а аргументы используют текущие SSA. Отдельно отклонить смену метода, delegate phi разных целей, сохранение, capture/ref и escape. Проверить BIR/HWIR и cold reopen с target schedule; Host/Linux — захват.

## FG-16/M02 · CFG fresh dimension proof

- [ ] Core Roslyn/Verification, acceptance NotRun. По [CFG index proof](#fg-16m02--cfg-source-owned-array-index-proof) провести `var dims = new int[1 + (n & 3), 2]; return (new byte[dims.GetLength(0) + 1, 1])[0, 0];`. Повторить fresh SZ, Length/GetLongLength и два последовательных запроса с изменением n после объявления dims. CLR oracle проверяет каждую размерность и порядок чтения, BIR сохраняет текущие captured SSA и typed zero. Для неизвестной оси, размера вне 0…256, произведения сверх 256 или недействительного receiver ожидать отказ. Target owner передаёт расписание, Host/Linux — захват.

## FG-15/O14 · CFG method-reference identity

- [ ] acceptance NotRun. По [immediate capture](#fg-15o14--cfg-immediate-delegate-capture) повторить явный cast, `new Func<int,int>(Pick)` и вызов `.Invoke` при условном аргументе и совпадающем exact method-reference site. Сверить общий лимит 64 scalar и receiver captures на входе и после merge, исключить пересечение ID и phi разных определений. Подменить method-reference span или symbol при той же сигнатуре. Требовать штатный отказ до HWIR. Независимые CLR-векторы передаёт kernel owner, target owner — расписание.

### FG-10 · unsigned16-floor-saturate

- [ ] SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Kernel owner — pinned C# root with two ushort parameters, `uint q = ((uint)a * (uint)b) >> F; return unchecked((ushort)(q > 65535u ? 65535u : q));`, independent UInt64/Int64 expected values. Target owner — fixed schedule for 7 typed operations. Use pinned `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-floor-saturate --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly`. Assert Floor/Saturate, exact zext/mul/lshr/lt_unsigned/mux/trunc dependencies, F=1..16. For F=1 use (0,65535)→0, (2,65534)→65534, (2,65535)→65535, (3,43691)→65535, (65535,65535)→65535; F=16 max pair→65534. Independently compute min(65535, widened product / 2^F), cover exact boundaries and floor remainder, reject wrong limit, signed compare, alternate select wiring and F=0/17 with FG10-FIXED-MUL or CLI profile refusal. Replay pinned vectors with `--fixed-point-vectors <json> --fixed-point-vectors-sha256 <pin>`; check stalls, reset priority, drain and accepted=retired+dropped. Host/Linux owner — exact RTL captures and independent tool pins. CandidateOnly, runtime/qualification NotRun.

## FG-08/09/14 · Shared slot coverage v4

- [ ] Core Architecture, acceptance NotRun. Use the pinned calls under [joint reset coverage](#fg-080914--joint-reset-coverage-v3) with `--dual-elastic-require-coverage shared-slot-v4` on legacy `csharp-hls produce --result-format elastic-dual-v1` and `csharp-hls dual-root-inspect`. Kernel owner supplies independent per-worker ordered tuples and the pre/post-edge trace. Include both 0→1 and 1→0 when a valid old tag retires and the other worker fills the slot on that rising edge. Assert old tuple/tag at the accepted low sample and the new tuple/tag at high with valid still asserted. Include fill of an empty slot, an output stall and drain to empty. None can count as a replacement. A valid v3 trace with replacements in only one direction must refuse in v4 with `FG-08/09-COVERAGE`. Repeat distinct-root with unequal pipeline depths. Target owner supplies both schedules and Host/Linux supplies pinned EXT03 capture/tool pins for cold reopen. CandidateOnly.

<a id="t36rw54--falling-slot-bank-q"></a>

## T36/RW54 · Falling slot bank Q

- [ ] Core RAM/Verification, acceptance NotRun. Use the existing pinned `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true` invocation with the mapped bank and four Host captures from [VCD port reconciliation](#t36rw54--guarded-ram-vcd-port-reconciliation). The independent memory model updates Q only on enabled rising writes or reset. Confirm that low-slot Q stays equal to the prior rising snapshot, including a no-op update with the same value. In a separate synthetic capture, keep clock, inputs, public transcript and high snapshots fixed, change one selected Q then restore it in the same low slot, and repeat with unknown then restore. Update the independent waveform and capture pins to exercise the parser after custody checks. Each of the four sides must refuse with `FG14-GUARDED-BANK-VCD` and the stimulus and cell indexes. Host/Linux owns approved waveforms and CIRCT cell map. Kernel owner supplies independent reset, collision and stall expectations. Physical sharing still requires the mapped netlist.

<a id="fg-04c550--bounded-ram-disjoint-address-bits"></a>

## FG-04/C550 · Bounded RAM disjoint address bits

- [ ] Core Memory SSA/Verification, acceptance NotRun. Use the pinned C550 64-byte 1R/1W kernel with `((r & 19) | 36) & 63` and `(36 ^ (w & 19)) & 63` on distinct signed address formals. Repeat with exact pinned same-type helpers taking one Int32 argument, including a named argument and each literal position. Enter through `HardwareCompiler.Memory.ExtractBoundedRamAsync`, then through retained BIR extraction and materialization with the original request, source and snapshot pins. Assert signed Int32 AND→ADD→AND, literal bits 36, one read and one guarded write with branch-specific observations. Independent CLR oracle checks both source expressions for all 64 low-bit combinations and negative inputs including Int32.MinValue, and fixed examples r=0→36, r=19→55, r=63→55. Repeat with the same effective read/write address 55 in OldData and NewData and disabled writes. Refuse overlapping XOR masks (19 and 37), a negative bit literal, a mask 64, a second input in the selector or a changed helper source pin. Check `CW-RAM-FE-001` or the earlier source/SSA refusal and reject unpinned BIR replacement. Kernel owner supplies independent CLR vectors, target owner supplies bank/port configuration, Host/Linux supplies exact RTL captures.

<a id="fg-03c01--nested-boolean-short-circuit"></a>

## FG-03/C01 · Nested Boolean short-circuit

- [ ] Core CFG/FSM and Verification, acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` compile `gate && ((p || q) == !r)` and `gate || (x != default(int))`. Repeat at HWIR and with a cold retained BIR on the matching source, producer and snapshot pins. Use an independent CLR oracle for all 16 Boolean combinations and for both values of gate with x in {Int32.MinValue, -1, 0, 1, Int32.MaxValue}. Assert Boolean comparison, conditional branch selection and typed Int32 zero. Include an owned helper with an observable effect or a possibly faulting division inside a Boolean comparison operand and require HWR0405 at preflight. Compare existing simple short-circuit output. Kernel owner supplies pinned C# and expectations, target owner supplies fixed schedule, Host/Linux supplies exact RTL observations.

<a id="fg-16m01--framework-empty-shape-index"></a>

## FG-16/M01 · Framework Empty shape in index bounds

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (2130 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` for `int[] t = { 11, 22 }; return t[System.Array.Empty<int>().Rank] + n;`. Kernel owner supplies independent CLR vectors (n=0→22, n=-22→0, n=5→27). Repeat with Length, GetLength(0), and GetLowerBound(0), which select 11, and GetUpperBound(0)+1, which also selects 11. Use `unchecked((int)System.Array.Empty<int>().GetLongLength(0))` as a coordinate and check that typed BIR represents Int64 zero before any conversion or folding. Repeat through a branch in the retained CFG. Assert that bare GetUpperBound(0) for this table, invalid GetLength(1), exact-shape lookalike methods, and stored Empty references are refused before HWIR. Repeat supported input at HWIR and cold-open retained BIR with source, producer and snapshot pins. Target owner supplies fixed schedule and Host/Linux supplies exact RTL capture.

<a id="t29rw48--ram-reader-cpu-frame"></a>

## T29/RW48 · RAM reader CPU frame

- [ ] Core Verification, acceptance NotRun. Use the existing pinned STA-first STA/NOP `pipeline preview-cpu-step`, `pipeline inspect-cpu-step-rtl` and `pipeline reopen-cpu-step-parity` commands and inputs from [RAM response probes](#t29rw48--ram-response-probes-v1). CPU/Host supplies the independent 64 KiB image and frames with initial PC and nonzero A, and distinct STA vs NOP PC/cycles values. Verify that the initial reset snapshot matches the first frame and has no request/write/retirement. At each retirement check PC, A, ordinal, and cycles against the corresponding frame while RAM/Host accepted events and final image match independently. Include reset-before-store and reset-after-store with zero and one accepted write respectively, and a response-fault trace with no retirement. With regenerated synthetic pins, independently perturb A or cycles in the expected and matched capture samples at one retirement, or PC/A at initial reset. Keep all RAM event and image bytes fixed and require `T29-LIVE-STEP-MEMORY` if earlier capture checks accept the fixture. Target owner supplies the serial calendar. Host/Linux supplies native/CIRCT captures, receipt and tool pins for cold reopen. CandidateOnly.

<a id="fg-0506a06--fixed-negation-wiring"></a>

## FG-05/06/A06 · Fixed negation wiring

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (2203 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use `unchecked(-x)` and `pick ? unchecked(-x) : unchecked(-y)` for signed Int32 and Int64. Target owner supplies distinct dedicated and sharing schedules using the [C552 route](#c552--fg-0506--a06--syntheticnotrun). Kernel owner supplies independent widened subtraction modulo the target width, including 0, ±1, MinValue and MaxValue. Assert exact second data operand, private all-zero constant of the correct signed type, wrapping subtraction and no fault. For the shared schedule assert guard routing before the single negation and unchanged latency, occupancy, II and retirement.
- [ ] At `FixedPipelinePlan.Build`, keep the pinned projection and certificate and replace the RHS with another formal of the same type, swap operands, replace zero with a nonzero constant of the same type, or substitute add for sub. Require `Fixed HWIR negation differs from the BIR projection` before forwarding. Repeat cold-open on the original prepared graph and pins and refuse substituted graph bytes. Host/Linux supplies exact RTL captures.

<a id="fg-06a07--fixed-rom-image"></a>

## FG-06/A07 · Fixed ROM image

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (6183 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use `int[] t = { -7, 0, 29, int.MinValue }; return t[i & 3];`. Compare all four addresses with standalone CLR values and include negative inputs producing those addresses. Repeat with UInt32 and distinct roots with unequal tables. Assert address identity, result width and signedness, ordered full image, and unchanged scheduled retirement. Target owner supplies the exact ROM/FU timing rows and schedule. Host/Linux supplies exact RTL captures.
- [ ] At `FixedPipelinePlan.Build`, hold BIR projection and schedule certificate fixed, and individually replace one word at the same width, swap two words without changing length, substitute address, change result signedness, and omit fresh ROM evidence. Require `Fixed HWIR ROM differs from the BIR projection` before forwarding. Cold-open the original semantic and architecture checkpoints with source, producer, schedule and snapshot pins and confirm that the admission evidence is re-established. Substitute ROM HWIR bytes and require byte equality or pin refusal. Confirm unchanged checkpoint encoding for a fixture captured before this change.

<a id="fg-06a07--fixed-literal-payload"></a>

## FG-06/A07 · Fixed literal payload

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (6187 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use `unchecked((x + 3) ^ (y - 7))` and repeat for Int64, UInt32 high-bit literals and a Boolean literal consumed in a scheduled operation. Compare independent CLR outputs at signed extrema, zero and representative pairs. In a joint schedule use two roots whose local literal SSA names coincide and whose literals have different values. Repeat conditional allocation and check that forwarded constants retain each scoped ID/type/bits. Target owner supplies schedules and Host/Linux supplies exact RTL captures.
- [ ] At `FixedPipelinePlan.Build`, hold BIR projection and schedule certificate fixed, and individually change a literal's bit pattern, signedness or width without changing its ID. Repeat with a missing node and missing admission evidence. Require `Fixed HWIR literal differs from the BIR projection` before forwarding. Cold-open the original semantic and architecture checkpoints with source, producer, schedule and snapshot pins, verifying that admission evidence is recovered and the payload bytes match the prior wire format.

<a id="fg-06a07--fixed-port-types"></a>

## FG-06/A07 · Fixed port types

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (6189 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use one root `int A(int x, uint y) => unchecked(x + (int)y)` and a joint schedule with `uint B(uint y, int x) => unchecked(y - (uint)x)`. Use identical shared port names/contracts in different source order, with distinct output names and distinct same-width reset patterns. Kernel owner supplies independent CLR tuples including signed and unsigned extrema. Assert both roots use the intended shared arguments, preserve output slot order, and retire together with unchanged schedule. Repeat with a different supported output width and a conflicting same-name input type to exercise composition refusal.
- [ ] At `FixedPipelinePlan.Build`, hold BIR projection and schedule certificate fixed, and individually change a formal's signedness or width, change an output's type together with its driving result, and reorder same-width output ports while keeping drivers fixed. Require the relevant `Fixed HWIR formal type differs from the BIR projection` or `Fixed HWIR output order or type differs from the BIR projection` diagnostic before forwarding. Cold-open the original semantic and architecture checkpoints with source, producer, schedule and snapshot pins and confirm the type evidence is re-established. Target owner supplies schedules and Host/Linux supplies exact RTL captures.

<a id="fg-10--fixed-replay-stage-conservation"></a>

## FG-10/T06 · Fixed replay stage conservation

- [ ] Core Numerics/Verification, SourceReviewed, Release CLI BuildConfirmed (3947 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile <profile> --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly --fixed-point-vectors <json> --fixed-point-vectors-sha256 <pin>`. Kernel owner supplies independent widened-arithmetic vectors with a multi-stage signed clamp and unsigned clamp, alternating bubbles and valid launches, a disabled hold, enabled and disabled reset with work in flight, then drain. A reset that clears a last-stage valid already counted at retirement must add no drop for that slot. Verify per-edge stage occupancy and accepted=retired+dropped+inFlight and final counters. Include latency 1, where there are no pre-retirement slots. Target owner supplies schedules and Host/Linux supplies exact RTL observations.
- [ ] At the public `FixedPointPipelineReplay.Replay` boundary, add a disconnected duplicate of a supported arithmetic node to validated canonical HWIR and supply a matching synthetic HWIR pin. Keep interface, numeric outputs and vectors fixed. Require `FG10-FIXED-REPLAY: Scalar operation is disconnected from the fixed-point result.` before vector replay. For CLI, also substitute HWIR or an artifact pin and require the existing issued-candidate refusal. RTL execution and cold reopen NotRun.

<a id="g0--historical-binding-inputs"></a>

## G0 · Исторические binding inputs и P15 job

- [ ] Core CI и CPU/HB binding owner, SourceReviewed, execution NotRun. Core `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Исторические bytes из Core `e4e2faeda14184ed9832f3bdab70bcdf9aeb0fad` удалены из tracked tree коммитом `2690a8c3a100daee1362030ccce5207292ae6d68`. Для `samples/HybridCPU/bindings.v0.2.json` blob `625a16e2a3a1c9427245629b6b1f452acb7db5d0`, SHA256 `d0f85c17ba4662128ca6b42e95c91ae67dbad36c0c88399f05bcad0f6ea3f458`. Для `samples/HybridCPU/bindings.lock.example.json` blob `b99b96512ea4f5e7eeffb513072fe8f64f6e6d92`, SHA256 `ba13655b754bfd63972b46947682c2a233896b20062fa124d3ac0e9aa3db4131`. Исторический AddWord имеет статус proposed и указывает Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, совпадающий с P00, P05 и Golden AddWord. P00 отдельно сверяет Git blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc` у исходника и лишь печатает SHA файлов bindings. Исторический lock имеет NOT_QUALIFIED, null digests и пустые bindings. CPU/HB binding owner подтверждает exact manifest bytes, origin и ожидаемый lock/pins. После этого Core CI связывает утверждённые inputs с потребителями по [адресному сценарию](#g0--clean-checkout-inputs-и-p15).
- [ ] Core CI/P15. В GitHub Actions репозитория `yuriyyak23/CircuitWeave` на `4f98fb665e23a83643de14e77a405119edae4321` job `164016391905` завершился failure на шаге `Verify current documentation links`. Загрузка полного лога вернула 403, число run artifacts 0, точная причина по логу не установлена. В текущем HEAD ожидаемая страница `docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md` имеет tracked blob `fa48ee7d0a583bdf734388ab616528c95b8c8457`; локального diff страницы или workflows нет. Штатный audit на текущем HEAD имеет статус NotRun. [Job P15](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931653/job/164016391905).

<a id="t36rw54--rising-slot-bank-q"></a>

## T36/RW54 · Rising slot bank Q

- [ ] Core RAM/Verification, SourceReviewed, Release CLI BuildConfirmed (959 warnings, 0 errors), acceptance NotRun. Use the pinned `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true` invocation from [VCD port reconciliation](#t36rw54--guarded-ram-vcd-port-reconciliation) and four Host captures. Each selected Q may transition once to a known value per rising slot after initial reset, and must settle to the value from the independent RAM model. Include same-data writes, reset of multiple cells, disabled edges and the initial reset with a known final value. Then mutate each capture separately at a later rising slot by inserting an intermediate wrong Q or unknown before the correct final Q. Keep clock, other ports, transcript and settled bank image fixed. Regenerate independent synthetic waveform/capture pins and require `FG14-GUARDED-BANK-VCD` with stimulus and cell indexes. Host/Linux supplies exact waveforms and CIRCT cell map. Kernel owner supplies independent collision/reset/stall model and write expectations. Physical sharing still requires mapped netlist.

<a id="t29rw48--ram-reader-response-fault-state"></a>

## T29/RW48 · RAM reader response fault state

- [ ] Core Verification, acceptance NotRun. Use the existing pinned STA-first `pipeline preview-cpu-step`, `pipeline inspect-cpu-step-rtl` and `pipeline reopen-cpu-step-parity` commands from [RAM response probes](#t29rw48--ram-response-probes-v1). Repeat missing-fetch-response, unsupported-opcode, unsolicited-response, early-high-response and late-high-response. Use nonzero A and distinguishable operand bytes. At fault and immediate retry check phase idle, PC/A/ordinal against the independent frame and verify that cycles, opcode and operand latches retain their pre-edge values. Confirm no store or retirement there. After disabled reset, require a fetch request at initial PC with initial PC/A and no accepted read at that last edge. In synthetic samples matched to capture with independently regenerated pins, perturb A, cycles or one operand latch on fault or retry, and PC or A after reset. Keep accepted RAM events and final image fixed. Require `T29-LIVE-STEP-MEMORY` if earlier capture checks accept the fixture. CPU/Host supplies independent frame expectations and image, RAM/Host accepted events and final image, target owner serial calendar and Host/Linux captures and tool pins. CandidateOnly.

<a id="fg-16m01--checked-framework-empty-shape"></a>

## FG-16/M01 · Checked framework Empty shape

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, use `checked((int)System.Array.Empty<int>().GetLongLength(0))` as a scalar and as the index of a two-word owned constant table. Repeat with LongLength, parentheses and using static System.Array. Check Int64 zero before the typed conversion and support for a subsequent scheduled scalar operation. Use independent CLR expectation of zero or the first table entry. Refuse `checked((uint)System.Array.Empty<int>().GetUpperBound(0))` with HWR0404, and repeat unsupported axis 1, same-name non-framework method and stored receiver. Keep the existing unchecked profile in the acceptance cases. Kernel owner supplies pinned source and CLR values, target owner schedule and Host/Linux exact RTL capture. HWIR and cold-open acceptance NotRun.

<a id="fg-06a07--fixed-direct-operation-types"></a>

## FG-06/A07 · Fixed direct operation types

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (1130 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use `unchecked((x + 3) ^ (y * 7))` across Int32/UInt32/Int64/UInt64 and Boolean selection and bitwise forms. Kernel owner provides independent CLR values including signed extrema and unsigned wrap. Repeat a shared FU case that routes one Int32 shift count for a UInt64 operation, and verify that the generated Select remains Int32 while the scheduled result remains UInt64. Preserve latency and retirement in both dedicated and shared schedules.
- [ ] At `FixedPipelinePlan.Build`, hold BIR projection and schedule certificate fixed, and individually replace an intermediate result's signedness or width, or set a direct operation to CheckedTrap or an explicit fault. Require the exact result-type or direct-operation refusal before forwarding. Include an unrecognized signature and verify refusal. Repeat valid input on cold-open with pinned source, producer, schedule, snapshot and checkpoint. Target owner supplies schedules and Host/Linux supplies exact RTL captures.

<a id="c593--paired-retirement-comparison"></a>

## C593/RW47/T28 · Paired retirement comparison

- [ ] Core CLI/Verification, acceptance NotRun. Use pinned `pipeline compare-cpu-window` as in [C593](#c593--rw47t28-comparison-axes-v1). Open both cold checkpoints with independent manifest and pin documents. Vary source, reference, options one at a time with the same target; repeat target clock, non-memory FU capacity and II independently with the same semantic inputs. Compare cold dedicated and shared replay streams by ordinal, PC/A, cycles, ordered reads and write, per-frame pre/post image SHA against independent SEM values. Confirm that enabled calendar edges may differ for target comparisons while architectural cycles agree. In a bounded internal consumer fixture substitute only a shared retirement field or pre-image SHA and expect side/ordinal in FG-CPU-WINDOW-COMPILATION or FG-CPU-WINDOW-TARGET. For cold bytes tampering earlier pin/admission refusal takes precedence. CPU/Host supplies approved SEM traces and image, target owner supplies both schedules and Host/Linux supplies exact capture inputs. CandidateOnly.

<a id="fg-15o14--delegate-literal-default"></a>

## FG-15/O14 · Immediate delegate literal default

- [ ] Core Roslyn/Verification, acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, use `delegate int D(int left, int right, int bias = 7);` with same-type owned `static int Mix(int a, int b, int z = 99) => unchecked(a - b + z);` and `((D)Mix).Invoke(right: y, left: flag ? x : 0)`. Independent CLR vectors x=12, y=4 give 15 for true and 3 for false. Assert exact method symbol, receiver capture bound to the same Invoke site, source order for explicit named arguments, exact ordinal binding, and Int32 default 7 from Invoke. Repeat explicit bias 99, direct invocation syntax and a Boolean default. Include outside-profile CallerArgumentExpression/CallerMemberName or any attributed default, expanded params, stored delegate and direct owned helper with omitted argument. Require source admission refusal before HWIR. Repeat supported input with original pins through HWIR and cold-open. Kernel owner supplies pinned C# and independent vectors, target owner schedule and Host/Linux capture.

<a id="fg-080914--dual-root-ext03-replay-summary"></a>

## FG-08/09/14 · Dual-root EXT03 replay summary

- [ ] Core Channels/Verification, acceptance NotRun. Through `csharp-hls dual-root-inspect --include-replay-summary true`, use the pinned composition, export, expectations, trace, vectors, Host profile and capture from [distinct-root EXT03](#fg-080914--dual-elastic-ext03-v1). Request shared-slot-v4 coverage with distinct roots and unequal pipeline depths. Kernel owner supplies independent per-worker counts and both replacement directions, with accepted=retired+dropped after drain. Assert `cw.dual-elastic-ext03-inspection/v2`, ordered workers, capture pin and unchanged CandidateOnly status, matched coverage mode, grants, shared slot replacements, stall and reset totals. Repeat without coverage mode and expect coverage NotRun, then without the summary flag and expect exact v1 shape. Reject a summary request without Host/capture, an unsupported flag value, a changed capture pin and a trace that covers only one replacement direction. Target owner supplies schedules and Host/Linux supplies pinned captures and tools.

<a id="c624--mixed-proposed-sem-vectors"></a>

## C624 · Proposed mixed SEM vectors

- [ ] CPU/sample and SEM1 owner review the [two proposed Actual8080 windows](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md#c624-mixed-proposed-vectors), including exact symbol spans, all image versions and unchecked UInt16 wrap. SourceReviewed, acceptance NotRun. CPU/Host provides approved C# compiler inputs, ordered architectural expectations and 64 KiB bytes for each version. Host/HB provides pinned SEM2 lineage for one attempt. Core admission then follows the existing [C624 commands](#c624--whole-cpu--mixed-checkpoint-and-ext03) for preview, pair HWIR, retain/cold-open and RTL capture. Require 34 T-states in the four-retirement window, exactly one write to each of 2010 and 2011, and no store on CMA/NOP. Arithmetic expectations and SHA refer to the raw proposed images, not observations of execution.

<a id="fg-16m02--checked-fresh-constant-shape"></a>

## FG-16/M02 · Checked fresh constant shape

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, use `checked((int)(new int[,] { { 1, 2, 3 }, { 4, 5, 6 } }).GetLongLength(1))` plus a scalar operation. Check expected 3 against CLR, Int64 shape before conversion, and exact axis 1. Repeat total LongLength (6), SZ LongLength, and upper bound in checked conversion. Refuse invalid axis, an initializer containing a call or other nonconstant evaluation, and a checked destination too narrow for the supported shape. A shape read through a stored local or alias does not obtain a checked range from this immediate proof. Verify legacy direct initialized-array shape type and unchanged per-profile limit of 256 elements. Kernel owner supplies pinned inputs and CLR values, target owner schedule and Host/Linux capture. HWIR and cold-open acceptance NotRun.

<a id="fg-04c550--bounded-ram-overlapping-or"></a>

## FG-04/C550 · Bounded RAM overlapping OR

- [ ] Core Memory SSA/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Through `HardwareCompiler.Memory.ExtractBoundedRamAsync` run the pinned C550 64-byte 1R/1W kernel using `((r & 19) | 17) & 63` and `(17 | (w & 19)) & 63`. Repeat the exact one-argument same-type source-owned helper form, and extract/materialize with matching retained BIR pins. Assert signed Int32 AND→ADD→AND with masks 2 and 63 and offset 17. Compare independent CLR values 17 and 19 for all low-bit combinations and negative inputs. Include all input bits forced, where the normalized inner mask is zero. Keep the existing disjoint profile and refuse overlapping XOR, negative or out-of-range literals, nonliteral bit insertion and a changed helper pin. Check one guarded write and OldData/NewData collision behavior at addresses 17 and 19. Kernel owner supplies pinned C# and CLR vectors, target owner bank/ports, Host/Linux exact RTL capture.

<a id="fg-10--unsigned16-ceiling-wrap"></a>

## FG-10/T06 · unsigned16-ceiling-wrap

- [ ] Core Numerics/Verification, SourceReviewed, Release CLI BuildConfirmed (6192 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-ceiling-wrap --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly`. Kernel owner supplies two ushort operands and `unchecked((ushort)((((uint)a * (uint)b) + U32BiasLiteral) >> FInt32Literal))` with literal bias 2^F-1. Confirm exact zext/zext/mul/add/logical shift/trunc wiring and Ceiling/Wrap. Independently compute in UInt64 using division and remainder, increment when remainder is positive, then reduce modulo 65536. For F=1 use (0,65535)→0, (1,1)→1, (2,1)→1, (3,1)→2, (65535,65535)→1. For F=16 use (65535,65535)→65535 and (65535,1)→1. Refuse F=0/17, wrong bias, signed widen/shift, wrong operands or extra operations with FG10-FIXED-MUL or the earlier CLI profile refusal. Replay pinned vectors across stalls, reset priority and drain. Target owner supplies fixed schedules, Host/Linux supplies exact RTL capture and tool pins. CandidateOnly, runtime/qualification NotRun.

<a id="t29rw48--stale-fetch-restart-calendar"></a>

## T29/RW48 · Stale fetch restart calendar

- [ ] Core Verification, acceptance NotRun. Use the existing pinned STA-first `pipeline preview-cpu-step --step-bus-plan reset-stale-fetch`, native `pipeline inspect-cpu-step-rtl` and paired `pipeline reopen-cpu-step-parity` inputs from [RAM response probes](#t29rw48--ram-response-probes-v1). Verify at latency 1 and 30 that enabled reset cancels the accepted first fetch; the external byte is offered on the disabled edge and then on the next enabled edge, with no new read event. Require idle PC/A unchanged on ignore, fresh start on the next enabled edge issuing the reset PC/A fetch, one disabled hold and a second disabled reset cancelling the still-unaccepted fetch. Independently validate the one cancelled-read event and subsequent retirements, writes and image. Generate synthetic mutations with regenerated pins for omitted disabled offer, changed stale byte, wrong start, wrong request address and wrong second reset timing. Require `T29-LIVE-STEP-MEMORY` if earlier capture checks accept the fixture. CPU/Host owns SEM and image, RAM/Host events and image, target owner calendar and Host/Linux captures and tool pins. CandidateOnly.

<a id="t34rw52--retained-cpu-input-pin"></a>

## T34/RW52 · Retained CPU input pin

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use `pipeline inspect-cpu-runtime` with the [existing state, trace, RTL, receipt/context and retention report inputs](#t34rw52--cpu-runtime-receipt-v1). Add `--cpu-input <original absolute JSON> --cpu-input-sha256 <external pin>`. CPU/Host supplies exact captured CPU input bytes, approved independent initial image and retirement vector. Assert the raw CPU input SHA matches the retention report, decoded attempt/snapshot/expectations match the cold checkpoint, and exact 64 KiB initial image and both HWIR pins agree. Reject a missing report or half pin pair at option validation, a swapped input with different SHA, and independently repinned synthetic report/input with changed attempt, image, HWIR side pin, or frame digest with `FG-CPU-WINDOW-RETENTION-REPORT` where the earlier check passes. Repeat the preexisting path without optional CPU input. Host/HB supplies one-attempt receipt/context and Host/Linux supplies exact RTL capture. CandidateOnly, publication NotRun.

<a id="t31rw50--exact-physical-report-decimals"></a>

## T31/RW50 · Exact physical report decimals

- [ ] Core Orchestration/Verification, SourceReviewed, Release CLI BuildConfirmed (2204 warnings, 0 errors), acceptance NotRun. Use the pinned [CPU physical pair](#t31rw50--cpu-mapped-input-capture-v1) through `pipeline inspect-cpu-physical` with independent file, stage, plan and tool pins. Host/EDA supplies the two external raw report bundles and independently computed signed decimal values under the same SDC, TT corner, Liberty, toolchain and PDK. Keep ReportOnly and compare shared-minus-dedicated with an independent exact decimal reference. Repeat trailing fractional zeroes, 28-place representable slack and zero power. Include negative one unit at 10^-28 and require CW-INT16-TIMING-FAIL when the claimed value matches.
- [ ] In synthetic inputs, independently update the raw artifact and receipt lineage for a tiny negative slack at 10^-29 with a claimed zero, and for a 29-digit whole number plus a nonzero fraction that would round in Decimal. Require CW-INT16-WNS-MISMATCH or CW-INT16-PPA-INCOMPLETE with no delta. Duplicate a worst slack, unconstrained endpoint count, DRC/LVS, power or area field with an indented malformed occurrence on either side of the valid line. Require the corresponding field-level refusal. Overlay measurement and custody remain independent. Qualification NotRun.

<a id="t36rw54--bank-vector-declarations"></a>

## T36/RW54 · Bank vector declarations

- [ ] Core RAM/Verification, SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the existing [pinned VCD inspection route](#t36rw54--rising-slot-bank-q) for `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true`. Bring one retained BIR, two allocation plans, four separate native/CIRCT captures and approved bank cell paths. Confirm that Icarus whole-byte Q signals use reg, wire or logic, width 8 with absent range or [7:0]. Include legal shortened `b1 <symbol>` data, one-bit control changes, same-level updates, reset/hold, same-data store and both collision orders. Independently compare settled Q with the kernel owner's memory model.
- [ ] In synthetic bytes for each side independently, change one selected declaration to an event or real, change [7:0] to [0:7], [8:1] or [0], then replace a binary vector value of 1 by scalar `1<symbol>` for a selected byte and a wide write probe. Preserve settled values and all other samples. Regenerate independent capture and VCD pins and require `FG14-GUARDED-BANK-VCD` if earlier replay succeeds. Host/Linux supplies exact tool pins, Icarus traces and approved CIRCT map. Target owner supplies mapped netlists and physical sharing evidence separately.

<a id="fg-010204--sta-post-read-receivers"></a>

## FG-01/02/04 · C598 · STA post-read receivers

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (6402 warnings, 0 errors), acceptance NotRun. Through `pipeline preview-cpu-window --request <absolute-json> --request-sha256 <pin> --cpu-input <absolute-json> --cpu-input-sha256 <pin>` use the [C598](#c598--whole-cpu--sta-receivers) STA profile with `var address = cpu.Registers.ReadImmediate(memory); var r = cpu.Registers; var m = memory; int index = address; byte data = r.A; m[index] = data; r.ProgramCounter += 3; return 13;`. Also place only m or only r before the immediate call and use it in the call. CPU owner supplies independent pinned SEM1 inputs and effects for each changed source. Require low/high reads from the same backing, one A read, one write 0→1, UInt16 PC+3 and 13 T-states in retained BIR and both HWIRs. Include self-overwrite and wrap from the approved vectors when available. Compare scalar copy and store origins. Preserve direct-source pins for the original unmodified case.
- [ ] Reject a second alias of either receiver, an unused late alias, any ref or local-to-local chain, an intervening invocation or reassignment, a replaced getter or backing, and a declaration after scalar copying has begun. Verify fail-closed admission before projection and reject stale source bytes on retain/cold-open. CPU/Host owns request, image and independent pins for a single attempt. Target owner supplies serialized resource calendar. Host/Linux supplies exact RTL observations. Execution and exchange NotRun.

<a id="fg-010204--immediate-uint16-snapshot"></a>

## FG-01/02/04 · ReadImmediate UInt16 snapshot

- [ ] Core Roslyn/Verification, SourceReviewed, CLI Release BuildConfirmed (2131 warnings, 0 errors), acceptance NotRun. CPU/sample owner supplies separately pinned request and cpu-input per shape. Keep the [approved source checklist and proposed images](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md) and regenerate all changed file and compilation pins. Compare the direct expression with `var pc = this.ProgramCounter; return memory.ReadAddress(unchecked((ushort)(pc + 1)));` and `ushort address = unchecked((ushort)(this.ProgramCounter + 1)); return memory.ReadAddress(address);`. Repeat with the other allowed local spelling/type. Through `BoundedRoslynHardwareFrontend.TryEvaluateReadImmediate`, require ordered low/high reads at FFFFh and 0000h for PC FFFEh, and 0000h and 0001h for PC FFFFh. For independent low=10h and high=20h require UInt16 2010h. Through `pipeline preview-cpu-window --request <absolute-json> --request-sha256 <pin> --cpu-input <absolute-json> --cpu-input-sha256 <pin>` require one pinned receiver, common Memory._bytes and v0 before the STA write, exact source spans, PC+3 and 13 T-states in the approved STA profile. Retain and reopen with the same pins on each side.
- [ ] Reject a widened Int32 snapshot, missing UInt16 wrap, checked narrowing, ref alias, shadowed source, reassignment, dead copy, second PC read, extra call, different Memory or reversed operand order. Require FG-02/04 ReadImmediate refusal or earlier source binding denial before publishing any partial read trace. Repeat with mismatched source pins. CPU/Host owns independently approved SEM1/SEM2, target owner the RAM calendar and Host/Linux the two RTL captures. Runtime, cold-open and external exchange NotRun.

<a id="fg-010304--processop-fetch-address-copy"></a>

## FG-01/03/04 · ProcessOp fetch address copy

- [ ] C599/C600, Core Roslyn/Verification. SourceReviewed, Release CLI BuildConfirmed (6402 warnings, 0 errors), acceptance NotRun. CPU/sample owner supplies independent pinned C# request, image and expectations per form. Compare direct dispatch with `ushort saved = location; switch (memory[saved])` and `var saved = location; byte opcode = memory[saved]; return opcode switch ...;` through `pipeline preview-cpu-window --request <absolute-json> --request-sha256 <pin> --cpu-input <absolute-json> --cpu-input-sha256 <pin>`. Use independent [SEM1/SEM2 inputs](roadmap/CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md) for STA then NOP, including PC FFFFh. Require one opcode read per step at pre-step PC, exact indexer span, same backing, low/high reads before STA version 0→1, 13/4 T-states respectively, PC wrap and no second store. Compare cold-open to the corresponding pinned preview.
- [ ] Substitute a ref local, widened address, recomputed PC, dead copy, unrelated declaration, second fetch, reuse of saved in another arm or a stale source pin. Require ProcessOpBindRefusal.SemanticValidationFailed for invalid copies at TryBindEvidence or earlier typed signature/body/pin refusal. No partial projected effects. CPU owner supplies SEM for each changed source, Host owns attempt pins and Host/Linux the captures. Runtime, exchange and cold-open NotRun.

<a id="fg-15o14--direct-local-literal-default"></a>

## FG-15/O14 · Direct local literal default

- [ ] A05, Core Roslyn/Verification. SourceReviewed, CLI Release BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Kernel owner supplies pinned request and independent CLR results, target owner supplies a fixed schedule. Through `csharp-hls produce` and `pipeline qualified-candidate` compare a top-level static local `static int Mix(int a, int b, int bias = 9) => a - b + bias;` with its immediate delegate whose Invoke default is 7. Use named arguments in reverse order, a conditional explicit operand and a sibling caller. For a=11, b=4 expect 16 direct and 14 via delegate. Check explicit override, exact target and formal ordinals, source evaluation order and one typed BIR literal per omitted argument.
- [ ] With an owned scalar helper returning its parameter default of 255, check the exact range proof at checked byte narrowing. With 256 require refusal before narrowed output. Verify the same refusal for unproved range. Reject caller attributes, params expansion, captures, recursive locals, substituted type/default, stale pins and omitted arguments on ordinary direct helpers. Check mismatched target or signature before publication. Compare retained and reopened BIR per source pin where supported. Runtime, replay and qualification NotRun.

<a id="fg-16m02--checked-fresh-bounded-shape"></a>

## FG-16/M02 · Checked fresh bounded shape

- [ ] A05, Core Roslyn/Verification. SourceReviewed, CLI Release BuildConfirmed (2131 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` with independently pinned inputs, compare `checked((byte)(new byte[n & 7, 2]).LongLength)` with CLR for n = -1, 0, 1, 7, 8. Expected values 14, 0, 2, 14, 0. Check source-order evaluation of each dimension once, Int32 product, Int64 sign extension and typed byte conversion. Repeat with SZ, GetLongLength(axis), Rank, and signed upper bound of a zero extent. Use independent integer arithmetic for HWIR results and pinned target schedule.
- [ ] Refuse checked byte narrowing when total length can reach 256, checked UInt32 of upper bound -1, invalid axes, any unproved dimension even for Rank, escaping receiver and exhausted proof budget. Require HWR0404 or earlier shape rejection before an unsafe conversion. Verify an existing constant initializer and keep the original scalar value through lowering. Kernel owner supplies sources and CLR oracle, target owner schedule, Host/Linux captures. Execution, cold-open and backend parity NotRun.

<a id="fg-1516--masked-local-index"></a>

## FG-15/16 · Masked local index

- [ ] A05 M01/M02, Core Roslyn/Verification. SourceReviewed, Release CLI BuildConfirmed (2131 warnings, 0 errors), acceptance NotRun. Through pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, compare a static local `static int Index(int x) => x & 3;` in the root block with inline indexing of a fresh int table [11,22,33,44]. For inputs Int32.MinValue, -1, 0, 1, 2, 3, 4 expect 11, 44, 11, 22, 33, 44, 11. Repeat with reversed mask, named argument, conditional actual and rank-2 access with two different axis masks. Check independent CLR values, one evaluation per argument in source order, typed BIR And and unchanged row-major ROM/Select address. Check singleton mask 0 still visits the original call and rejects a forbidden argument effect.
- [ ] Reject mask 4 against four cells, -1 mask on signed input, mask outside one axis even when flattened address fits, substituted symbols, recursive or captured method, hidden call before return, dynamic mask, ref or alias escape, expired proof budget and stale request pins. Require bounded range/closure rejection for unproved access before any speculative load. Compare pinned HWIR and cold-open for the admitted target separately. Kernel owner supplies request and CLR oracle. Host supplies retention pins, Host/Linux backend captures. Execution, exchange and cold-open NotRun.

<a id="t29rw48--post-store-response-calendar"></a>

## T29/RW48 · Post-store response calendar

- [ ] A02 C554, Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use pinned STA-first C# request, 65536-byte initial image, independent SEM1/SEM2 frames and C554 calendars for latency 0, 1 and 30. Run `pipeline preview-cpu-step --step-bus-plan post-store-response`, then the [native and paired readers](#t29--independent-ram-observation) with independent captures and RAM event/image pins. Require the pending STA address/data and opcode/operands/PC/A/ordinal on each store hold. The accepted store clears request/write, applies exactly one write and precedes retirement. Every following hold/enabled pair offers the high byte without accepting a read. Check phase advance on enabled edges, held outputs, stable opcode, operands and CPU state, and retirement against the independent frame.
- [ ] Use the same entry points with reset-before-store, reset-after-store and store-stall. Keep accepted events and final image fixed in synthetic mutations, regenerate capture and observation pins, and change one pending store address, data or operand register on a hold/reset edge. In post-store-response, remove an offer on the disabled edge, substitute its data, add start, change phase before retirement or keep request asserted after acceptance. Require `T29-LIVE-STEP-MEMORY` if earlier capture checks accept the fixture. The enabled reset before/after store requires respectively zero/one accepted writes. CPU/Host owns SEM and image, RAM/Host accepted events and hashes, target owner calendar and Host/Linux captures and tool pins.

<a id="t36rw54--vcd-header-directives"></a>

## T36/RW54 · VCD header directives

- [ ] A01, Core RAM/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use the [pinned VCD inspection route](#t36rw54--rising-slot-bank-q) with `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true`. Bring one retained BIR, two allocation plans, four separate captures with exact VCD bytes and the approved signal map. Compare settled Q and accepted writes against the independent memory model. Accept Icarus date/version and multiline comments, one real 1 ps timescale (compact and split units), and real scope/declaration/terminator directives.
- [ ] For each side in isolation, wrap a selected `$var` in a comment without changing values, place `$enddefinitions` text in metadata, remove the actual timescale, declare both 1 ps and another scale, and truncate metadata. Keep all other inputs fixed and regenerate independent capture/VCD pins. Require `FG14-GUARDED-BANK-VCD` for invalid headers if earlier checks accept the fixture. A terminator in metadata followed by a valid real header must not end header parsing early. Host/Linux supplies exact tool pins and traces, kernel owner the independent Q expectation. CIRCT register mapping and physical sharing still require approved cell mapping and a mapped netlist.

<a id="t29rw48--response-latch-destination"></a>

## T29/RW48 · Response latch destination

- [ ] A02 C554, Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use the existing [native and paired readers](#t29--independent-ram-observation) with pinned STA → NOP → STA, distinct low/high bytes and the independent CPU/RAM image and events. Repeat at latency 0, 1 and 30 with disabled edges between request and response where applicable. Require opcode/low/high capture on the enabled slot assigned to that specific read, unchanged unrelated latches, and hold on disabled edges. In reset-stale-fetch an offered obsolete byte leaves all three latches unchanged on both disabled and enabled edges. Repeat ordinary prefix handling for the five fault profiles and keep their separate outcomes.
- [ ] With matched synthetic capture/observation pins, keep bus response and RAM events identical. Swap operand latches, inject a new value into an unrelated latch when there is no response due, or make the cancelled fetch overwrite opcode. Require `T29-LIVE-STEP-MEMORY` if earlier capture checks accept the fixture. CPU/Host supplies independent SEM frames and image, RAM/Host accepted events, target owner calendar and Host/Linux separate native/CIRCT captures.

<a id="fg-080914--dual-root-summary-opt-in"></a>

## FG-08/09/14 · Dual-root summary opt-in

- [ ] A03, Core Channels/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the existing [distinct-root replay summary](#fg-080914--dual-root-ext03-replay-summary) through both `csharp-hls dual-root-inspect` and the public `CSharpHlsCompileService.InspectDualRootExt03` entry. With an exact `--include-replay-summary true` and the complete pinned Host profile/capture pair, compare the v2 summary against two independent worker FIFO oracles, including worker-specific stall, drop/recovery and full drain. With the opt-in absent, compare the existing plan or v1 inspection output. Use two different worker depths and the exported ordered RootPins.
- [ ] Replace only the opt-in value with false, True or empty, and omit each side of the Host/capture pair independently. Require FG-08/09-EXT03 before decoding the replay artifacts when the option parser accepts the inputs. The CLI option parser can refuse empty values or incomplete file/pin pairs earlier. A missing or mismatched digest on either side fails the existing pin check. CLI exits 2 and the public service refuses with InvalidDataException. Kernel owner supplies pinned requests, schedules and per-worker expected tuples; Host/Linux supplies exact capture and tool pins. CandidateOnly. Capture execution, cold reopen and qualification NotRun.

<a id="fg-10t06--fixed-point-circt-mlir-v1"></a>

## A04 · FG-10/T06 · Fixed-point CIRCT MLIR

- [ ] Core Numerics/FU and Verification, SourceReviewed, CLI Release BuildConfirmed (2204 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use pinned `csharp-hls produce --result-format fixed-point-mul-v1` first to obtain the exact profile/HWIR/native RTL pins. Kernel owner supplies independent widened-integer/CLR expectations and pins `cw.fixed-point-vectors/v1`. Then use `csharp-hls produce --result-format fixed-point-circt-mlir-v1 --fixed-point-profile <profile> --fixed-point-fraction <F> --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly --fixed-point-vectors <json> --fixed-point-vectors-sha256 <pin>` with the same request, workspace and producer pins. Require identical HWIR and native RTL bytes, verified physical reservations and 16-bit operand/result data ports, successful independent arithmetic replay with retirement, and an MLIR text SHA over its exact UTF-8 bytes.
- [ ] Cover signed floor, signed toward-zero, unsigned nearest-half-up and unsigned nearest-ties-even using boundary F, negative residues for signed profiles, exact ties, both UInt16 extremes, consecutive retirement, reset drops, stall and drain. Compare the issued MLIR control and arithmetic operations to the same pinned HWIR. Repeat narrowed or re-signed physical data ports with `FixedPointMultiplyProfile.CheckPhysical` and require FG10-FIXED-MUL before replay. Also refuse missing or changed vectors and hidden incompatible choices before lowering, and require HWC0710 for an otherwise valid fixed HWIR outside the supported CIRCT emission bounds. A changed arithmetic or valid row must fail FG10-FIXED-REPLAY. Kernel owner supplies independently pinned inputs and expectations, target owner schedule and Host/Linux supplies exact RTL captures and tool pins after a dedicated SV/paired invocation is available. MLIR execution, SV export, backend parity, cold-open and qualification NotRun.

<a id="fg-10t06--fixed-point-circt-sv-v1"></a>

## A04 · FG-10/T06 · Fixed-point CIRCT SV and receipt recheck

- [ ] Core Numerics/FU and Verification, SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use the same pinned request, producer, schedule, profile/fraction, vectors and RTL stop as [MLIR preparation](#fg-10t06--fixed-point-circt-mlir-v1). Switch to `csharp-hls produce --result-format fixed-point-circt-sv-v1 --clocked-firtool <absolute-linux-path> --expected-hwir-sha256 <pin> --expected-mlir-sha256 <pin>`. On approved Linux bind the exact firtool path and qualified binary SHA in the request from preparation onward. Require the issued receipt `cw.fixed-point-circt-sv/v1` to contain the same profile, vectors, HWIR/native RTL/MLIR hashes and replay counts, exact CIRCT SV bytes, expected module/port names/directions/widths, and two matching tool audits.
- [ ] In a fresh process add `--fixed-point-check-sv <absolute-json> --fixed-point-check-sv-sha256 <pin>`. Use the same independent inputs, reconstruct the fixed pipeline and return the original canonical receipt and invocation without a new firtool call. Check signed and unsigned admitted profiles and unchanged scalar/MLIR reports. Change request, schedule, vector, HWIR and MLIR pins one at a time. Mutate receipt context, port width/direction/name, executable or release, SV bytes, tool workspace or audit invocation. Recompute the outer pin when exercising the inner refusal. Require an early pin or FG10-FIXED-CIRCT/clocked audit/ABI diagnostic. Kernel owner supplies pinned request and independent arithmetic vectors, target owner schedule and Host/Linux qualified tool path and capture bytes. Separate native/CIRCT paired plan, simulation and backend parity remain NotRun.

<a id="fg-10t06--fixed-point-circt-pair-v1"></a>

## A04 · FG-10/T06 · Fixed-point paired EXT03

- [ ] Core Numerics/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use the same pinned request, producer, schedule, profile/fraction, vectors, HWIR/MLIR/firtool and CandidateOnly RTL stop as [SV export](#fg-10t06--fixed-point-circt-sv-v1). Switch to `csharp-hls produce --result-format fixed-point-circt-pair-v1 --fixed-point-check-sv <absolute-json> --fixed-point-check-sv-sha256 <pin>`. The original numeric vector document must contain 5…4096 rising edges with enabled reset, changed load, disabled hold with changed stimulus, disabled reset, recovery and full drain. Include distinct signed/unsigned operands and consecutive retirements. Check exact ordered ports, SV receipt and both RTL digests.
- [ ] With the returned `cw.fixed-point-circt-pair/v1` file and original exact `cw.fixed-point-vectors/v1` bytes, run `csharp-hls prepare-clocked-parity --export <pair> --export-sha256 <pin> --expected <vectors> --expected-sha256 <pin>`. Reconstruct the approved Host profile from the returned plan. Host/Linux uses `CompareClockedParityAsync` and `EncodeClockedParityReceipt` with that profile, exact capture inputs and the approved ToolBridge. Then run `csharp-hls reopen-clocked-parity --export <pair> --export-sha256 <pin> --expected <vectors> --expected-sha256 <pin> --receipt <receipt> --receipt-sha256 <pin> --host-profile <profile> --host-profile-sha256 <pin>`. Require each low sample to hold preceding Q, each high sample to match independent result/valid, both capture/RTL identities and tool audits, separate invocations and the same staging attempt. Counts must match the independent numeric replay.
- [ ] Under regenerated outer pins, alter only a signed/unsigned profile field, a low/hold or high/retirement expectation, port order, native/CIRCT RTL bytes, embedded SV receipt, capture or audit stamp. Require pin, FG10-FIXED-PAIR, FG10-FIXED-REPLAY or the applicable EXT03 refusal. Reject equal RTL hashes, too-short or too-long traces, absent coverage and the legacy flat `inspect-clocked-parity` for this pair type. Kernel owner supplies independent C#/vectors, target owner fixed schedule, Host/Linux qualified SV receipt and paired Icarus captures. Actual paired simulation, cold-open and qualification NotRun.

<a id="fg-060914--elastic-pair-wrapper-custody"></a>

## A06 · FG-06/09/14 · Elastic pair wrapper custody

- [ ] Core Channels/Backend Verification, SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Reuse the pinned `csharp-hls produce --result-format elastic-core-circt-mlir-v1` wrapper pair with `--elastic-core-prepare-pair true` and independently pinned `--elastic-core-pair-expectations`. Prepare both v1 and `--elastic-core-compact-plan true` v2 plans from the same saved report and checked SV receipt. Require 5…4096 rising edges and 2N−1 samples, identical exact ordered wrapper ports/clock/reset, and both core, wrapper and combined RTL hashes. Confirm that the native and CIRCT wrapper bodies are identical after their separate core provenance lines. Reconstruct the same EXT03 scenario from either plan and use the approved Host SDK `CaptureElasticCoreCirctPairAsync`, then the standard cold inspection with both separate capture and Host pins.
- [ ] Repeat at 5 and 4096 with independent accepted/retired/reset/stall expectations and documents within the byte caps. Refuse 2–4 and 4097 rising edges in the producer and Host. In each format mutate one nested core/wrapper SHA, a core/wrapper boundary, one wrapper body with otherwise matching regenerated side pins, or the order/kind clock/reset of the wrapper interface. Re-pin the outer blobs for the negative cases. Require FG14-ELASTIC-CIRCT-PAIR or FG14-ELASTIC-CIRCT-CAPTURE before simulator execution if earlier pin checks accept the fixture. The existing cold reader must also reject different combined bytes or capture identities. Kernel owner supplies pinned request/schedule/independent expectations; Host/Linux supplies exact SV receipt, staged RTL, tools and both captures. Actual Host execution, cold exchange and qualification NotRun.

<a id="t29rw48--certified-ram-issue-calendar"></a>

## A02 · T29/RW48 C554 · Certified RAM issue calendar

- [ ] Core CLI/Verification, SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use pinned STA-first STA/NOP request, independent CPU frames and 65536-byte image, and serial C554 target calendars with read latency 0, 1 and 30. Through `pipeline preview-cpu-step`, then `pipeline inspect-cpu-step-rtl` and `pipeline reopen-cpu-step-parity` with the [existing RAM observation pins](#t29--independent-ram-observation), compare physical edges with the certified fetch, low, high, store and retirement slots. Require fetch-only RAM issue for NOP, ordered addresses including UInt16 wrap, enabled-only phase advance and FU cooldown, and independent architectural 4/13 T-states. Inspect a disabled edge with a visible request: RAM accepts no event and resumes the same slot.
- [ ] Repeat parity-reset, store-stall, reset-before-store, reset-after-store, stale-fetch, busy-start, post-store-response and all five response fault probes. Check cooldown and retirement only while the normal instruction is live; reset and the injected fault cancel it. A reset on a visible store accepts no write on that edge. Regenerate outer pins for synthetic shifts of a request or retirement by one enabled slot, early phase/gap change, an altered held read address, and advancing across a disabled edge. Preserve event order, image and architectural T-states where possible, and require T29-LIVE-STEP-MEMORY if earlier capture checks accept the fixture. CPU/Host owns pinned C# and SEM frames/image, target owner the certified calendar, RAM/Host accepted events, and Host/Linux separate native/CIRCT captures/tool pins. Execution, exchange and cold reopen NotRun.

<a id="c593--target-ram-read-latency"></a>

## C593 · RW47/T28 · Isolated target RAM read latency

- [ ] Core CLI/Verification, SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use the existing [comparison axes](#c593--rw47t28-comparison-axes-v1) with `pipeline compare-cpu-window --change target-ram-read-latency` and independently pinned baseline/candidate retained manifests. Select two valid C554 serial targets differing only in memory read latency, e.g. 0 and 1 with unchanged memory issue interval 3. Compare earlier request, BIR and semantic keys, identical CPU images/effects/architectural T-states, changed architecture/schedule/HWIR/RTL stage keys and both variants' per-frame problem and retirement cycle evidence. Use an independent calendar calculation and repeat retain/cold replay.
- [ ] Reject unchanged latency, simultaneous memory II, write latency, port count, handshake, clock, FU capacity or occupancy change, changed optional arithmetic reservation, or substituted schedule/BIR pin. Retain the former diagnostics on other axes. For invalid simultaneous changes expect FG-CPU-WINDOW-TARGET or earlier cold refusal. CPU/Host owns pinned request and SEM1/SEM2, target owner both independently configured valid schedules, Host/Linux the external RTL captures. Execution, cold-open and external exchange NotRun.

<a id="c624--cold-cma-memory-bir"></a>

## C624 · Cold CMA memory boundary

- [ ] Core Orchestration/Verification, SourceReviewed, CLI Release BuildConfirmed (1130 warnings, 0 errors), acceptance NotRun. After independent SEM1/SEM2 approval use the [mixed checkpoint and EXT03](#c624--whole-cpu--mixed-checkpoint-and-ext03) pinned STA→CMA→STA→NOP fixture, including wrap, through Store and `pipeline inspect-cpu-window`. Require the schema 3 CMA Step symbol, current image byte-for-byte, one opcode read with version mem_v0 and unchanged memory on exit; verify PC increment, A complement, both STA writes, common BIR pins and distinct HWIRs.
- [ ] Re-pin synthetic checkpoints after replacing the CMA source header, one initial memory byte (including outside the opcode address), read target/version, result or guard, introducing a write, phi or changed exit version. Expect CPU window checkpoint replay refusal before hardware replay. Full typed BIR, source admission and actual external exchange remain separate. CPU/sample owner provides approved vectors/source pins, target owner schedule and Host/Linux captures. NotRun.

<a id="c624--cold-cma-state-commit"></a>

## C624 · Cold CMA PC/A state commits

- [ ] Core Orchestration/Verification, SourceReviewed, CLI Release BuildConfirmed (1130 warnings, 0 errors), acceptance NotRun. After independent SEM1/SEM2 admission use the same [mixed cold checkpoint](#c624--cold-cma-memory-bir) through Store and `pipeline inspect-cpu-window`. Check two exact state targets PC UInt16 and A UInt8, version 0 reads, A and PC version 1 writes in effect order 7/8, selectors for a.next/pc.next and architectural PC+1/A complement in both variants. Check instruction at FFFFh wrapping to zero.
- [ ] Re-pin synthetic fixtures changing one target, width, sign, version, selector, read value or effect order, adding a write or an explicit initial value. Require CPU window checkpoint replay refusal before hardware replay. The full typed BIR check remains separately required at CLI. CPU/sample owner provides approved vectors/source pins, target owner schedule and Host/Linux captures. NotRun.

<a id="f00--hb-frozen-reader-input"></a>

## F00 · HB frozen reader input

- [ ] HardwareBridge CSharpCapture, SourceReviewed, Release BuildConfirmed (6 warnings, 0 errors), acceptance NotRun. Use the existing exact `cw.nop-reader-ready/v1` export from Core and independently held Host same-attempt pins. Through `NopReaderReadyExportReaderV1.TryRead`, `TryReadLocalStoreCapture` and `LocalPublicationScope.ValidateHostAuthorityBundle` verify canonical bytes, path→SHA and exact BIR identity; confirm stable copied payload, even when source buffers are changed after admission. The Host-owned frozen bytes are reused inside the reader.
- [ ] Check empty or over-limit buffers, incomplete local capture, malformed source maps, substituted expected path/digest, capability flags and noncanonical bytes. Require SOURCE/JSON/CAPTURE/NONCANONICAL or existing authority mismatch, no accepted bundle on refusal. Host owns approved owner/custody and context, Core owns exact producer bytes, Studio Contracts owns independent reader boundary. Actual external exchange and retention NotRun.

<a id="t34rw52--runtime-deadline-local-commit"></a>

## T34/RW52 · Runtime receipt deadline before local commit

- [ ] Core CLI/Orchestration, SourceReviewed, Release CLI BuildConfirmed (2205 warnings, 0 errors), acceptance NotRun. Use the existing [runtime receipt](#t34rw52--cpu-runtime-receipt-v1) pinned inputs of one attempt through `pipeline inspect-cpu-runtime --retain-runtime-evidence true`, with valid state/trace/paired RTL, receipt/context, and local stage store. Confirm a fresh valid manifest and exact read-back, then reopen with its independent manifest pin and the same valid context.
- [ ] Use a controlled store-lock hold until the verified deadline expires. Require FG-CPU-WINDOW-RUNTIME-RECEIPT-EXPIRED before local rename, no newly committed evidence manifest and pending file cleanup; prior immutable manifest remains readable by content identity. Repeat cancellation before commit and expiry during cold recheck. The local guard grants no Host custody. Host owns independent lease/context; CPU and Host/Linux supply pinned SEM, state/trace/RTL. Actual execution, exchange and cold reopen NotRun.

<a id="t31rw50--physical-stage-invocation-separation"></a>

## T31/RW50 · Physical stage invocation separation

- [ ] Core CLI/Verification, SourceReviewed, CLI Release BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the existing [mapped-input capture](#t31rw50--cpu-mapped-input-capture-v1) with two independently captured complete physical reports of the same retained attempt and separately pinned mapping tools. Match each report, raw mapped netlist and stage chain with common target conditions and distinct mapping/physical invocation identities. Check exact metrics in ReportOnly scope.
- [ ] Re-pin synthetic report/chain pairs with a copied stage audit InputSha256 between sides but distinct aggregate report hashes. Expect FG-CPU-WINDOW-PHYSICAL-PAIR if earlier checks pass. Mutate mapping workspaces to the root, noncanonical or the same path and expect FG-CPU-WINDOW-PHYSICAL-MAPPING. Host/Linux provides both mapped netlists, stage reports and tool/PDK/library/corner/constraint pins; execution, independent physical measurement and external exchange NotRun.


<a id="fg-060914--single-elastic-reset-input-conservation"></a>

### FG-06/09/14 · Single elastic reset input and conservation

- [ ] Core Channels/Verification, SourceReviewed, CLI Release BuildConfirmed (2205 warnings, 0 errors), acceptance NotRun. Reuse pinned `csharp-hls produce --result-format elastic-core-circt-mlir-v1 --elastic-core-prepare-pair true` with `--elastic-core-pair-expectations` and SHA as in the paired EXT03 scenario. Kernel owner supplies independent tuples and full vectors for 0/1/16 output stages, repeated equal data, stall, reset with queued data and valid input, and drain/recovery. Explicit valid reset tuple must match its exact physical input fields and widths; omission remains admitted. Ready/valid are masked and this tuple never contributes to accepted; queued transactions are dropped exactly once. Check post-edge conservation and oldest-to-newest ordinal order, including simultaneous acceptance/retirement. Mutate reset tuple width and bits independently and require edge-specific InvalidDataException or FG09 pair refusal. Host/Linux provides approved native/CIRCT exact captures with plan/clock/tool pins. Also exercise retained replay with pinned `--elastic-trace` and SHA. Core HEAD 732119683cea9148eeb76f147ec76dc433c36e6e tree b35e4167d435a0080a06f6ea31e4ca9239c61ef7; blobs e031382fdc5b2d4dcb26524097d4aa99c086da05, 668c4c388763e4bdad3437fba2c41f94e8d545ce.

<a id="fg-15--captured-static-delegate-exact-arguments"></a>

### FG-15/02 · CFG captured static delegate exact arguments

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Kernel owner supplies pinned scalar source with a capture-free static Mix and delegate D of exact scalar signature, e.g. `((D)Mix).Invoke(right:y,left:flag ? x : 0)`. Use ordinary `csharp-hls produce` semantic/BIR and schedule/RTL path. Compare independent CLR values for both branches and distinct named arguments, exact ordinal binding and source evaluation order. Include optional literal delegate defaults, and reject mismatched signatures, caller-dependent defaults, escaping/instance delegates and synthetic CFG argument ordinal/type/return substitutions before target recovery. Verify typed behavioral refusal and no body for unowned Invoke. Core HEAD 732119683cea9148eeb76f147ec76dc433c36e6e tree b35e4167d435a0080a06f6ea31e4ca9239c61ef7; ImmediateStaticDelegate.cs blob fd77cc4537502d4dcce9c7de5ffa2bb7a251a35a. Target/Host provide pinned schedule and execution observations.


<a id="fg-04c550--same-address-mask-union"></a>

### FG-04/C550 · Объединение масок одного RAM-адреса

- [ ] Core Memory/Verification, SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Владелец kernel передаёт pinned 64-byte 1R/1W C# source с read `((r & 19) | (r & 44)) & 63` и write helper, который объединяет две маски `unchecked(w + 1)` через `|=` перед финальным `& 63`. Через `HardwareCompiler.Memory.ExtractBoundedRamAsync` сверить signed Int32 источник, wrap offset и итоговую маску в HWIR, включая чтение и запись одного адреса и значения int.MinValue/int.MaxValue. Сверить Native/CIRCT RTL с независимым CLR переходом, отдельными ожиданиями адреса, записанного байта и состояния после фронта. Смена формального параметра или смещения в одной ветви, либо checked overflow, требует `CW-RAM-FE-001`. Host/Linux предоставляет approved tool pins и RTL captures; acceptance NotRun.

<a id="fg-15--user-conversion-arguments"></a>

### FG-15/02 A05 · Пользовательское преобразование аргумента

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Через `csharp-hls produce` довести pinned immediate static method group с аргументом встроенного integral widening и условием, создающим CFG capture, до typed BIR. Сверить числовой результат, source order и ordinal по независимому CLR. Для immediate delegate и direct static local предъявить user-defined implicit operator, в том числе под встроенным преобразованием, и потребовать behavioral refusal до подстановки тела; отдельно проверить обычный widening и literal optional default. Владелец kernel предоставляет pinned source и CLR vectors, target/Host — schedule и captures.


<a id="fg-10t06--fixed-replay-operand-lineage"></a>

### FG-10/T06 · Fixed-point replay operand lineage

- [ ] Core Verification, SourceReviewed, Release CLI BuildConfirmed (3949 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use pinned signed and unsigned 16-bit kernel sources, target schedule and independent quotient/remainder vectors through `csharp-hls produce --result-format fixed-point-circt-pair-v1` and `csharp-hls prepare-clocked-parity`. Confirm one promoted multiply reads two exact typed extensions in interface order after following forwarding registers, the output receives a narrow truncate, and valid/enable are not data operands. Keep both a no-forwarding and a forwarded schedule and compare outputs and retirement with the independent oracle. At the replay boundary use synthetic validated HWIR with one operand duplicated, reversed multiplier ordinals, a widened control input, or a bypassed truncate, with vectors deliberately unable to distinguish the mutation. Expect `FG10-FIXED-REPLAY` before edge execution when earlier validation succeeds. Host/Linux supplies approved firtool receipt and native/CIRCT captures for pinned `reopen-clocked-parity`. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; replay blob 2f7b971f14ec54129e9ce26df84ccd723bae6301.


<a id="fg-04c550--same-address-mask-xor"></a>

### FG-04/C550 · XOR масок одного RAM-адреса

- [ ] Core Memory/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Through `HardwareCompiler.Memory.ExtractBoundedRamAsync`, use a pinned 64-byte 1R/1W kernel with `((r & 19) ^ (r & 23)) & 63` (effective mask 4) and an exact static write helper that combines two masks of `unchecked(w + 1)` with `^=`. Compare BIR/HWIR read and write addressing, guard, resulting RAM bytes and collision policy against a separately implemented CLR transition. Include int.MinValue/int.MaxValue, fully overlapping and disjoint masks, and a final mask that discards or retains a bit with unknown carry. Require `CW-RAM-FE-001` for different source parameters, different wrapping offsets, unknown bits remaining after the final mask, and checked arithmetic with possible overflow. Kernel owner provides pinned C# and expectations; Host/Linux provides native/CIRCT RTL captures. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; frontend blob 4e9d703b715baf1c7e1babdb7be5fdcbf2849b52, including the previous mask union change.


<a id="fg-15--typed-optional-default"></a>

### FG-15/02 A05 · Exact typed optional default

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce` semantic/BIR and scheduled RTL, use an exact owned static local helper and an immediately invoked static delegate whose optional scalar declaration uses `default`. Example `delegate int D(int x, int bias = default);` and `((D)Mix).Invoke(x: flag ? a : b)` with a different default on Mix. Kernel owner records the actual Roslyn IOperation form and independent CLR results; compare source and CFG-capture forms, selected argument evaluation and the default from the invoked signature. Cover default(bool), exact signed/unsigned zeros and prior explicit-constant optional defaults. For typed default with absent or mismatched constant, changed type, attributed caller-info, or user conversion, require behavioral refusal and no helper substitution. Target/Host provide pinned schedule and execution observations. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; frontend blob 546b98d674febf19dfc7e8d32c076a7efd92b126, including previous user-conversion gate.


<a id="t29rw48--architectural-state-outside-retirement"></a>

### T29/RW48 C554 · Architectural state outside retirement

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use pinned STA-first C# request, capture, serial C554 target, 64 KiB image and independent SEM1/SEM2 frames as in [RAM observation](#t29--independent-ram-observation). Run `pipeline inspect-cpu-step-rtl` with `--expected` and `--memory-observation` plus pins, then `pipeline reopen-cpu-step-parity` with both backend RAM observations. Compare PC, A, ordinal and cycles at every rising edge. Mutate one architectural field on a nonretiring enabled edge (fetch, high-byte response, accepted store or cooldown) and restore it before the next independently checked boundary without changing the RAM event list or final image. Require `T29-LIVE-STEP-MEMORY` when preconditions and earlier capture checks pass. Include disabled hold of a previously asserted retired pulse, reset-before-store and reset-after-store, and ordinary STA/NOP retirement. CPU/Host supplies request, capture, image and independent edge expectations; target owner supplies calendar; Host/Linux supplies exact RTL and external RAM events. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; reader blob d396c93915e17db991f09c2b7d6fdb7359d0c624.


<a id="fg-0102--ref-storage-identity-refusal"></a>

### FG-01/02 · Ref storage identity refusal

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (2131 warnings, 0 errors), acceptance NotRun. Through STA source binding on the pinned `pipeline preview-cpu-step` request, compare a direct by-value STA source with separate source mutations introducing a ref local to the accumulator, a ref reassignment, and a helper receiving storage by `ref`, `in` or `out`. Require CWID032 and source span from `RequireStaIdentity` when the bound identity walk is reached. Also check the normal by-value source reaches typed STA BIR with stable receiver, memory region and effect order against independent SEM1/SEM2. CPU/Host supplies pinned original C# and independent frames; retain typed refusals if a mutation fails an earlier admission boundary. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; frontend blob fcd0ca2c9570166c28d7b69cfef765b588125def.


<a id="t36rw54--vcd-harness-port-bit-order"></a>

### T36/RW54 · VCD harness port bit order

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (2091 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use `csharp-hls inspect-guarded-ram-circt-probe-parity --probe-vcd true` with pinned plan, vectors, four independent simulator captures, four VCDs and independently approved bank map. For each native/CIRCT side, confirm top-level clock, stimulus, return/valid and packed intent/write probes reconcile with the transcript before comparing bank Q and write events. Re-pin synthetic VCDs and corresponding observation to change one declared harness range at a time to reversed or offset same-width, or change a monitored declaration to a non-logic type. Require `FG14-GUARDED-BANK-VCD` before value replay even when payload bits match. Explicit descending ranges and declarations without a range stay admitted. Kernel owner supplies pinned BIR/RAM vectors, Host/Linux supplies four captures and tool/map pins. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; reader blob c8a63deb1de4aa5cd215703c8af5f47bc13ec785.

<a id="c624--cold-cma-result-selectors"></a>

### C624 · Cold CMA result selectors

- [ ] Core Orchestration/CLI, SourceReviewed, Release CLI BuildConfirmed (1131 warnings, 0 errors), acceptance NotRun. After independent SEM1/SEM2 admission, use the same pinned STA→CMA→STA→NOP retained checkpoint pair in the Store reader and `pipeline inspect-cpu-window`. Verify CMA selectors for cycles, PC, A and opcode use exact result ordinal, entry block, value and effect order (null on cycles and opcode), with unchanged RAM image and correct state commits. Independently re-pin synthetic checkpoints that substitute one field at a time in selectors 0 or 3, preserving both state commits and canonical JSON. Expect `CPU window checkpoint replay: CMA retained state commits or result selectors differ.` before typed replay when prior checks pass. Confirm legacy STA/NOP pair compatibility. CPU/sample owner provides independent SEM, Core target owner supplies calendar, HB/Host supplies same-attempt pins and external captures. Core HEAD and tree as above; reader blob 9fb52b50c5960efcae6953db0705f63733cf3dac.


<a id="c593--target-ram-ii"></a>

### C593/RW47/T28 · Изолированный RAM issue interval

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed, CandidateOnly, acceptance NotRun. Use the same pinned STA-first request, SEM1/SEM2, BIR, image and source pins to retain two serial profiles with read latency 1 and RAM issue intervals 3 and 4. Run `pipeline compare-cpu-window --change target-ram-ii --include-calendar true` using independently pinned baseline and candidate manifests. For both dedicated and shared, compare exact C554 issue and retirement dates to an independent calendar, check three EffectOrder separations and unchanged read-transfer dependencies, and confirm stable Semantic/BIR keys plus changed Architecture/Schedule/HWIR/RTL keys. Mutate read latency, memory capacity, clock, FU II or one unrelated dependence while changing RAM II; expect `FG-CPU-WINDOW-TARGET` if earlier cold replay accepts. Same or out-of-range RAM II is a refusal. Target owner supplies two profiles; CPU/Host supplies request, independent expectations and checkpoints. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; blobs CpuWindowPhysicalAxes.cs c2e05100a5708b90184b7ca7102ebad24eb81356 and Program.cs 9046277e08e7e345cfd1278cdd14058f771871a7.

<a id="fg-080914--distinct-worker-replay-identity"></a>

### FG-08/09/14 · Distinct worker replay identity

- [ ] Core Channels/Verification, SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Use two pinned compatible but distinct scalar roots through `csharp-hls dual-root-inspect` and the distinct-root EXT03 consumer. Exercise both SDK replay overloads, with and without post-edge observer. Use independent tuples with interleaved stalls, retirement and drain. Repeat invocation ID, substitute the same issued plan on both sides, or collide core/wrapper names while keeping the port contracts equal; require `FG-DUAL-ELASTIC` before edge replay. Exercise the supported single-plan dual-worker path separately. Kernel owner supplies two roots, schedule and independent vectors; Host/Linux supplies exact captures and pins. Core HEAD/tree above; DualElasticTransferReplay.cs blob f82ed87b21c7d3e96c452ac8b5f46404e0b5f8eb.


<a id="fg-10t06--fixed-pair-canonical-profile"></a>

### FG-10/T06 · Canonical fixed-point profile in paired RTL

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance NotRun. Reuse the pinned `csharp-hls produce --result-format fixed-point-circt-pair-v1` path and `csharp-hls prepare-clocked-parity` / `reopen-clocked-parity`. Use exact producer profile bytes, signed and unsigned admitted profiles, independent quotient/remainder vectors, native/CIRCT RTL and checked firtool receipt. In synthetic packages re-pin each changed profile and matching references so the profile parser is reached. Require `FG10-FIXED-PAIR` for an omitted field, unknown field, reordered properties, duplicate property, unsupported profile/fraction, malformed digest or noncontiguous operation IDs. A canonical profile still requires HWIR/numeric replay and two independent captures. Kernel owner supplies pinned source and numeric vectors, target owner supplies schedule, Host/Linux supplies tool receipts and two captures. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; reader blob 7944dc0adabd54d0526545b8e0784bff80784fa0.


<a id="fg-16m02--owned-initialized-table-shape-range"></a>

### FG-16/M02 · Owned initialized table in extent proof

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (1171 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, submit an owned initialized scalar table used as an extent, e.g. `int[] t = { 11, 22 }; int[] z = new int[t.Length]; return z.Length;`, and a rectangular constant table using `GetLength(1)`. Verify the Roslyn direct and CFG query binding, exact local identity and shape of the new allocation against independent CLR expectations, then use an approved schedule to reach RTL. Include shape expressions combined with bounded dynamic extents, initialized values with visible effect or potential exception, alias/escape, invalid axis and volume >256. Invalid profiles must produce the existing typed behavioral refusal without inventing a memory effect. Kernel owner supplies pinned scalar sources and CLR oracle; target/Host supply schedule and captures. Core HEAD f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; frontend blob 8d7bc41452239d517f088582075fefab885fba04.


<a id="c624--cold-cma-backing-field"></a>

### C624 · Cold CMA backing field

- [ ] Core Orchestration/CLI, SourceReviewed, Release CLI BuildConfirmed (3376 warnings, 0 errors), acceptance NotRun. After independent SEM1/SEM2, retain STA→CMA→STA→NOP using the same pinned source, image, target and BIR/effect map artifacts. Reopen through Store and `pipeline inspect-cpu-window`. Check the STA effect map source-region field ID and source pin remain identical across STA frames and that the CMA memory target identifies the same field. Preserve RAM bytes and versions, PC/A transitions and accepted store count. Re-pin synthetic checkpoints mutating only the CMA backing field or the second STA source-region pin; require `CPU window checkpoint replay` refusal when previous checks pass, even with unchanged architectural values. Recheck legacy STA/NOP cold-open. CPU/sample — pinned independent vectors, target/Host — schedule and paired capture pins. Core f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; reader blob cf8e3aed7a0012f58991cff45824e79dabd3265b.

<a id="fg-0703--bounded-loop-compilation-symbol"></a>

### FG-07/03 · Bounded loop exact Compilation symbol

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (3376 warnings, 0 errors), acceptance NotRun. Route a bounded scalar for loop through the standard frontend and produce typed BIR, e.g. `static int F(){int a=0; for(int i=0;i<4;i++) a=a+i; return a;}`. Check value and iteration order against independent CLR. At the builder boundary call with the same-shaped method from a foreign syntax tree, then a different Compilation sharing the syntax tree. Expect `BIRLOOP0001` before body extraction. Kernel owner provides pinned C# and expectations; Core verification checks exact symbol. Core HEAD/tree above; loop builder blob 9fe0f78b73a31b44584dc290a15f436bdec4286c.


<a id="fg-0506c552--narrow-comparator-routes"></a>

### FG-05/06 C552 · Narrow comparator operand routes

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (3262 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use exact typed relational or constant patterns such as `pick ? a is < (short)7 : b is < (short)7` with short inputs; repeat for sbyte, byte, ushort and char. Kernel owner supplies pinned inputs and independent CLR branch results. Target owner supplies overloaded comparison or result Select pool and valid typed operand mux profiles. Compare typed BIR comparison signatures, narrow HWIR mux signedness/width, forwarding, FU assignment/latency/occupancy/II and RTL against the independent values. Recheck mixed char/ushort signatures, absent Select row and insufficient net routing capacity preserve the applicable unshared placement or refusal. Host/Linux supplies RTL captures. Core f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; allocator blob 27c030da21e0a671c1dbe74c3bb7fb76eba41e2d.

<a id="fg-16--correlated-fresh-mask-read"></a>

### FG-16 · Correlated index of a fresh bounded array

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (3262 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` give `(new int[(n & 3) + 1])[n & 3]`. Exercise both exact and CFG forms, operand order, a mask of 255, negative Int32 values, and compare with independent CLR. Confirm the original extent and index are lowered in order, and the typed zero comes from a fresh zero-initialized array with proven in-bounds read. Different formal, mismatched mask, mask >255, effectful expression or ref/write requires existing behavioral refusal when no other proof applies. Kernel owner supplies pinned C#/CLR vectors; target/Host supply schedule and captures. Core HEAD/tree above; mapper blob cd194de95391bf8df8f7636837cede357502d633 includes the earlier initialized-table shape change.


<a id="fg-0506c553--fixed-binding-certificate-join"></a>

### FG-05/06 C553 · Fixed binding certificate join

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (3376 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, use source, schedule and toolchain pins for conditional allocation with identical arm operands and a second case exercising same-cycle CSE. Confirm source operation order/signature, certified assignment, actual FU instance, ready cycle and physical node. CSE may use the representative lane rather than the unused certified lane. Repeat on cached and checkpoint-reopened HWIR, then compare RTL values against independent CLR. At validation seam mutate one report field (assignment, reservation, ready cycle, dependency, operation ordinal or omitted operation) with unchanged valid HWIR; expect InvalidDataException before RTL. Kernel owner supplies pinned C#/CLR scenarios, target supplies FU profiles, Host/Linux supplies exact RTL captures. Core f7937ebfcd82a902fb62d0ae038886025a83a244 tree 8faeaa95b4dd7f68625e35b50ef7d0ebf0871de4; blobs FixedPipelinePlan.cs 91084c0b12c6969d4e58ea10ddb5a37af33520f4 and HardwareVariantCompiler.cs debf9af1dae43bf76d89c7243502ff78f3c630d7.

<a id="fg-15--parenthesized-user-conversion"></a>

### FG-15/02 · Parenthesized user conversion

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Through `csharp-hls produce` semantic/BIR on an exact owned static local helper and an immediate static delegate, exercise a parenthesized explicit or implicit user-defined scalar conversion. Inspect real Roslyn argument shape (source and CFG capture), require existing behavioral refusal without helper substitution, and compare positive built-in integral conversion and named argument order against independent CLR. Kernel owner provides pinned sources and independent values. Core HEAD/tree above; mapper blob 47dd72f582775041530f98aca6e72196c05a553f also contains previous argument and optional default changes.


<a id="t36rw54--guarded-lane-per-commit"></a>

### T36/RW54 · Покрытие guarded lane по каждому commit

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls inspect-guarded-ram-circt-probe-parity` with both allocations, independent vectors and four captures. Compare each transaction's expected write step and phase with the physical commit path, including steps with neither guarded writer selected. In a synthetic plan exercise two writes to an unprobed declared lane on the same step, followed by an idle visit to that phase so aggregate counts still agree. Require `FG14-GUARDED-COVERAGE` when the earlier physical mux checks accept. Repeat for an out-of-range lane bank and a vector write after completion. Kernel owner supplies common BIR and independent vectors, Core RAM supplies both allocations, Host/Linux supplies exact captures and tool pins. HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e, reader blob aa8cf378b5164f72264e7fc37175007d1e133b27.


<a id="fg-10t06--unsigned16-ceiling-saturate"></a>

### FG-10/T06 · UInt16 ceiling saturate

- [ ] Core Numeric/Verification, SourceReviewed, Release CLI BuildConfirmed (6196 warnings, 0 errors), acceptance NotRun. Use the existing fixed-point produce path with `--fixed-point-profile unsigned16-ceiling-saturate` and fraction 1…16, pinned source and fixed schedule. Source shape is two UInt16 operands widened to UInt32, multiplication, addition of `(1U << F) - 1U`, logical shift by constant F, unsigned clamp at 65535, and truncation. Use independent Int64 DivRem expectations for exact division, nonzero remainder, the clamp boundary and maximum product. Exercise F=1 and F=16, refusal at F=0 or F=17, mutated bias/shift/limit and full retirement including stall/reset. Repeat with `fixed-point-circt-mlir-v1`, SV receipt and pinned pair cold-open. Kernel owner supplies C# and independent vectors, target owner supplies schedule, Host/Linux supplies approved firtool and native/CIRCT captures. Core HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e.


<a id="t29rw48--late-low-byte-response"></a>

### T29/RW48 C554 · Late low-byte response

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (1533 warnings, 0 errors), CandidateOnly, acceptance NotRun. Use `pipeline preview-cpu-step --step-bus-plan late-low-response` with the independently pinned STA-first C# request, capture, SEM frames, 64 KiB image and serial C554 calendar. Cover zero and positive RAM latency. The fetch and low-byte reads are accepted once, the low response is absent on its due enabled edge, and retry presents that byte with start while fault stays set. Require no high-byte read, write or retirement, unchanged image and architectural state, then disabled reset and an unaccepted fetch from the initial PC. Compare against independent bus vectors and RAM events through `pipeline inspect-cpu-step-rtl` and `pipeline reopen-cpu-step-parity` with both memory observations. Mutate the due slot, byte, retry, or insert another memory event and require the existing live Step or RAM refusal. CPU/Host supplies request and semantics, target owner supplies both calendars, Host/Linux supplies exact RTL captures. HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e.


<a id="fg-080914--dual-ext03-vector-diagnostics"></a>

### FG-08/09/14 · P07 · Dual EXT03 vector diagnostics

- [ ] Core Channels/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use pinned [dual-root CLI](#fg-080914--dual-root-cli-v1) with distinct C# roots, unequal depths, independent per-worker CLR FIFO expectations, trace and EXT03 vectors. Repeat using the single-root [dual EXT03](#fg-080914--dual-elastic-ext03-v1) path. Mutate one bit of a worker input tuple on a pre-edge sample, the held tag or data during a stalled post-edge sample, and ready at reset warmup, independently. Recompute only the vector file pin and omit the Host/capture pair to isolate plan validation. Expect no plan output and `FG-08/09-EXT03` identifying the zero-based rising edge, phase and exact external port. Keep a positive export/inspect and repeat cold inspect with an independent capture of the exact emitted RTL and all original pins. Kernel owner supplies sources and independent tuple/phase vectors, target owner supplies retained schedules, Host/Linux supplies approved Icarus profile, staged bytes and capture. Core HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e, reader blob cf012f6f2baafafc5b7157d1ba312a91c5b23059.


<a id="t36rw54--all-bank-reset-image"></a>

### T36/RW54 · FG-04/07/11/14 · All-bank reset image

- [ ] Core RAM/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Through `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v3`, use one pinned C# request and BIR, two retained allocations and independent initial byte arrays, transaction vectors and ordered writes for at least two banks. Put the guarded lane in the selected bank. Overwrite one cell of the unprobed bank before first retirement without reading its initial value. Through `csharp-hls prepare-guarded-ram-rtl` and [CIRCT cold parity inspection](#t36rw54--guarded-ram-circt-write-probe-parity-v1), compare both reset images by physical bank ordinal. In a separately pinned Synthetic refusal fixture change only that unprobed reset byte on one side and regenerate the side's HWIR/RTL and enclosing pins. Keep the selected-bank probes and every retirement image identical, require `FG14-GUARDED-COVERAGE` during preparation before capture consumption. Repeat the original pair with four real captures and check selected-bank reset/hold, commit intent and registered events against the independent arrays. Kernel owner supplies input and oracle, Core RAM supplies allocations, Host/Linux supplies exact native/CIRCT captures and tool pins. HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e. Coverage blob 040d157a56700c1d8f05aca2ac0504e3145f02bd, reader blob 4b57edf9b8b54397604e5128fc7d7a274334ef81.


<a id="fg-16m02--correlated-rectangular-zero-read"></a>

### FG-16/M02 · A05 · Correlated rectangular zero read

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (2131 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` with C# `return x + (new int[(n & 3) + 1, (m & 7) + 1])[n & 3, m & 7];`. Compare with independent CLR at negative, zero and maximal masked values, repeat with one constant axis and a rank-four shape whose max product is 256. Assert that lowering walks dimensions before indices using actual CFG operands, the projected element is Int32 zero and no RAM allocation reaches fixed HWIR. Repeat `--stop-after hwir` with an eligible retained schedule for the resulting scalar graph, then cold-open and replay using the same pins. For an unsafe index formal/mask swap, a zero axis, a sibling dimension/index that assigns to the correlated formal, or a max product above 256, require the existing unsupported C# admission refusal (HWR0407 for a root unsupported array access). Keep a nonzero result input to distinguish the projected element from the root output. Kernel owner supplies pinned C# and independent CLR vectors, target owner supplies schedule, Host/Linux supplies exact RTL captures if requested. Core HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e, proof blob 311da33abab88e8e71a4561edeeb9cf9443888be.


<a id="c593--compiler-axis-step-binding"></a>

### C593 · RW47/T28 · Selected Step binding for compiler axes

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Through `pipeline retain-cpu-window` and [pinned compare-cpu-window](#c593--rw47t28-comparison-axes-v1), change only source, reference or supported compiler options on the same STA-first workload, with independently retained request and snapshot pins, ordinary companions, 64 KiB image and SEM1/SEM2 frames. After cold replay require exact selected Step raw file SHA and source digest binding via the resolved symbol fingerprint in every non-null STA calendar of dedicated/shared. Verify early-key invalidation and equal architectural retirements, report remains CandidateOnly v3. In a separately pinned Synthetic comparison fixture substitute the companion declaration span, the Step file with a different SHA, or a separately resolvable Step in the same source file, one at a time. At the comparison seam keep upstream checkpoint and request pin checks valid, require `RW47-COMPILATION-AXIS` and no v3 report. CPU/Host supplies paired ordinary requests, independent companions, image and SEM; target owner supplies a fixed calendar for each compiler axis. Physical axes use their existing separate checks. Core HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e. Classifier blob 9140c0874b5fac79bfa3f7ef160035b01d5f9e20, CLI blob feab39c0742cc44798c81dbfb3ad6db5aa4ca6dc.


<a id="c624--cold-processop-fetch-origin"></a>

### C624 · T35/RW53 · Cold ProcessOp opcode-fetch origin

- [ ] Core Orchestration/Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (3377 warnings, 0 errors), acceptance NotRun. After independent mixed SEM1/SEM2 admission use ordinary pinned C# request, companion, same-attempt capture and serial schedule via `pipeline retain-cpu-window` for STA → CMA → STA → NOP. Open through Store and in a new process with `pipeline inspect-cpu-window --include-retirement-state true`. Confirm actual STA bytes carry boundary schema v3, the same exact ProcessOp symbol and matching opcode-fetch path/span/raw SHA across both STA frames and CMA. Compare PC, A, RAM image versions, one store per STA, zero stores for CMA/NOP, and architectural 34 T-states to the independent oracle. Repeat a retained STA/NOP pair with the historical v1 header and a pair with current v3 STA output. In separately re-pinned Synthetic fixtures change one component of the CMA fetch origin or only the later STA fetch origin while holding opcode/address/result and state commits fixed. Require typed checkpoint refusal before publication when upstream pin checks match, and separately require `FG03-CMA-REPLAY` from the Frontend typed replay seam for the CMA mutation. CPU/sample owner provides approved SEM and exact source; Host/HB provides pinned request/capture for one attempt; target owner supplies both calendars; Host/Linux supplies exact RTL captures for the separate EXT03 boundary. Core HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e. Store blob d841dcbfc3c4a579a9faf0c5f01c5bf7a2986709, typed readers 037356a674989f17a2fa63a106e4a5d68cc1c92e and 6330e64e862df5191fda90d5f8e62175f05957f1.


<a id="c624--distinct-ext03-tool-invocations"></a>

### C624 · T35/RW53 · Distinct tool invocations in EXT03 pairs

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (3950 warnings, 0 errors), acceptance NotRun. Use the [pinned mixed checkpoint and EXT03 path](#c624--whole-cpu--mixed-checkpoint-and-ext03) through `pipeline prepare-cpu-rtl --profile all-boundaries`, Host `CaptureRetainedCpuWindowRtlAsync` and cold `pipeline inspect-cpu-rtl`. Check two exact run transcripts with eight distinct tool invocation digests and independent STA/CMA/STA/NOP retirement and image expectations. Repeat with STA/NOP and `missing-high-response` (fault matched, zero retirement). In a separately pinned Synthetic receipt duplicate one invocation digest within a side or across sides and update the affected transcript and envelope SHA. Keep exact RTL/source/plan pins, outputs and distinct run directories. Expect HWV1044 on the affected side for the inner repetition and FG-CPU-WINDOW-RTL-PAIR across sides. Neither fixture may yield a matched pair. Exercise a blocked tool receipt separately. CPU/sample and Host/HB supply admitted checkpoint, toolchain and SEM pins, target owner supplies both schedules, Host/Linux supplies approved executable pins, exact captures and custody. Core HEAD 8725fc68acc7089a313d6858a6c0f5817999146e, tree 0c05121ecc6309cc9ffd05026559400e4f29574e. Trace reader blob cf842f3329d4d0ab8fcfc476a911c9782cd22d49, pair service blob c34dd5df6a98869ab2ef015300dd4eac827b7bcb.


<a id="fg-10t06--signed16-ceiling-saturate"></a>

### FG-10/T06 · A04 · Signed16 ceiling saturate

- [ ] Core Numeric/Verification. SourceReviewed, Release CLI BuildConfirmed (incremental build on 5dd00ecc2403e3bb470846339869f151a1f558f8, tree 3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-ceiling-saturate --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly`. C# root takes two Int16 operands and uses `int q = (((int)a * (int)b) + Bias) >> F; int lower = q < Low ? Low : q; return unchecked((short)(lower > High ? High : lower));` with compile-time Int32 Bias = 2^F−1, Low = −32768, High = 32767. Compare ten typed operations and actual FU bindings. Independent oracle divides Int64 product with DivRem, increments only on positive remainder, then clamps. At F=1 compare (−3, 1)→−1, (3, 1)→2, (−32768, 2)→−32768, (−21846, 3)→−32768, (32767, 2)→32767 and (21845, 3)→32767. At F=15 compare (−32768, −32768)→32767 and (−32768, 32767)→−32767. Mutate bias, shift, signed comparison, clamp order or bound and require `FG10-FIXED-MUL` at admission or physical verification. Refuse F=0/16 at profile admission. Through pinned vectors verify reset, stall, drain and accepted=retired+dropped. Repeat with `fixed-point-circt-mlir-v1`, SV receipt and pinned pair cold-open. Kernel owner supplies C# and independent vectors, target owner supplies schedule, Host/Linux supplies exact native/CIRCT captures and tool pins.

<a id="g0--tracked-p15-and-local-binding-inputs"></a>

### G0 · Tracked P15 and local binding inputs

- [ ] Core CI and CPU/HB binding owner. SourceReviewed, execution NotRun. Core HEAD 5dd00ecc2403e3bb470846339869f151a1f558f8, tree 3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3. P15 tracks the expected execution-packages page (blob fa48ee7d0a583bdf734388ab616528c95b8c8457). P00/P05/Golden fetch Golden source at 6946ccab9d888f7dae0a4d8e18480f436138acd9 and still reference the Core sample manifest path. The manifest and example lock are absent from Core tracked inputs. The Studio TempEnv checkout CircuitWeave-HB-Core-87d4a39 contains files with SHA-256 4b29a07a9d0f258f917bd6689bb2d630202cecfd858217af72a1117e39fdc2dc and 49bc79266cf211a76bee688177b308a3920e272305aaa303daac85763acf23e0. They differ from the historical examples and have no approval evidence in the checked handoffs. CPU/HB binding owner supplies approved bytes, origin and lock pins for Core CI to verify on a clean checkout. For P15 run the existing doc-audit job and retain commit, job, step and log/artifact. The historical failure and unavailable log remain recorded above.

<a id="fg-060914--elastic-pair-expectations-decoder"></a>

### FG-06/09/14 · A06 · Shared EXT03 expectations decoder

- [ ] Core Channels/Verification. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the pinned [elastic pair route](#fg-060914--elastic-compact-ext03-plan-v2) through `csharp-hls produce --result-format elastic-core-circt-mlir-v1 --elastic-core-prepare-pair true` with independent expectations and the checked SV receipt. Repeat with `--elastic-core-compact-plan true` at preparation and cold inspection. Compare v1/v2 plans, 5 and 4096 rising edges where both byte and token limits permit, two approved Host SDK captures and cold replay against independent FIFO expectations. Individually add an unknown member, omit a required transfer DTO member, duplicate a property or exceed the 2,000,000-token budget below 8 MiB. In a separately pinned Synthetic envelope update the affected pins and require refusal during Host preparation before tool invocation. Check a trace/vector count mismatch and altered v1 inline vector. Kernel owner supplies pinned C#, schedules and independent expectations, Host/Linux supplies exact staged RTL, approved tool pins and separate captures. Core HEAD 5dd00ecc2403e3bb470846339869f151a1f558f8, tree 3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3.

<a id="t29rw48--early-low-byte-response"></a>

### T29/RW48 · C554 · Early low-byte response

- [ ] Core CLI/Verification. SourceReviewed, Release CLI BuildConfirmed (1533 warnings, 0 errors), acceptance NotRun. Use pinned STA-first C# request, capture, independent SEM1/SEM2, 64 KiB image and serial C554 schedule with `pipeline preview-cpu-step --step-bus-plan early-low-response`. At read latency 1 the early response shares the accepted low-read edge and precedes its due slot by one enabled edge. At latency 2 and 30 the low read is already outstanding. Use C554 RAM II ≥ latency + 2 so the early probe remains before the next read issue. Require a disabled hold, fault at lowSlot + latency − 1, a sticky fault with the same low byte and start at its due slot, disabled reset, and a fresh unaccepted fetch. Check two accepted RAM reads in order, unchanged image and architectural state before reset, and zero high reads, stores and retirements. Latency 0 must refuse. Use `pipeline inspect-cpu-step-rtl` and `pipeline reopen-cpu-step-parity` with independent pinned vectors and both RAM observations. Mutate the early slot, byte, retry ordinal or RAM event and require the existing typed refusal. CPU/Host supplies request and SEM, target owner supplies the calendar, RAM/Host supplies events and image, Host/Linux supplies exact RTL captures and tool pins.

<a id="t36rw54--falling-slot-probe-output"></a>

### T36/RW54 · FG-04/07/11/14 · Falling-slot probe output

- [ ] Core CLI/Verification. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the existing [pinned bank VCD route](#t36rw54--guarded-ram-bank-vcd-map-v1) from `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v3` through `csharp-hls inspect-guarded-ram-circt-probe-parity --probe-vcd true`. Supply independent RAM vectors and four exact native/CIRCT captures. Compare the registered intent, write flags, mapped Q and result during reset, writes and holds. In a separately pinned Synthetic VCD add known wrong and restored values for one observed output such as `cw_write_intent` within one falling slot. Keep sampled stdout and mapped Q fixed and update the waveform pin and outer capture pin. Require `FG14-GUARDED-BANK-VCD` with side, port and stimulus. Repeat with an X/Z transition followed by restore. Accept same-value repeated updates and normal rising-slot output settling. Kernel owner supplies C# and independent vectors, Core RAM supplies both allocations, Host/Linux supplies capture/tool pins and the VCD map. Core HEAD 5dd00ecc2403e3bb470846339869f151a1f558f8, tree 3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3, reader blob 1212cb2676efc0845b4889a9ef67ee35c5e8438b.

- See the [named-bank v3 acceptance](#t36rw54--named-bank-history-v3) for the all-bank HWIR identity check. The VCD map covers the selected bank.

<a id="t36rw54--named-bank-history-v3"></a>

### T36/RW54 · FG-04/07/11/14 · Named HWIR bank history v3

- [ ] Core RAM/CLI and Verification. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v3` with `circuitweave.ram-guarded-vectors/v3`, the existing independent pair/vector pins and two retained allocations of one C# BIR. Add ordered `bankTargets` with 1…4 exact names and `resetBanks` with byte arrays keyed by those names. Keep source order for writes as in v2. Assert both allocations identify the same ordinal-to-target map and the producer checks named reset images before and after the aborted launch. Through `prepare-guarded-ram-rtl` and `inspect-guarded-ram-circt-probe-parity`, assert that `evidence.bankTargets` matches the independent order, then compare each named bank at reset and every retirement. Use two banks with different reset images but equal retirement histories, including an unprobed bank overwritten before the first retirement. Swap only bank names in an independently repinned vectors fixture and expect FG11-GUARDED-TRACE during produce. Swap only names in a Synthetic plan with new envelope pins and expect FG14-GUARDED-COVERAGE before capture consumption. Mutate the unprobed reset byte in both HWIRs with matching RTL and new pins while keeping independent expectations fixed. Require named reset refusal even though shared/separate agree. Verify v1/v2 output shape and ordering. Kernel owner supplies independent name/order/image vectors, Core RAM supplies allocations, Host/Linux supplies exact selected-bank observations from four captures and tool pins. All-bank cold checks apply to HWIR. Core HEAD 5dd00ecc2403e3bb470846339869f151a1f558f8, tree 3f8b55e0954c91ed244fa8dcc0a6a3c81e714ed3.

<a id="t36rw54--initial-reset-vcd"></a>

### T36/RW54 · FG-04/07/11/14 · Initial reset VCD

- [ ] Core CLI/Verification and Host/Linux. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the [pinned bank VCD route](#t36rw54--guarded-ram-bank-vcd-map-v1) with `csharp-hls inspect-guarded-ram-circt-probe-parity --probe-vcd true`. From one retained BIR, produce the shared and separate write-probe plans and collect four exact Icarus captures with their waveforms. Check that the generated initial dump gives one value per monitored VCD ID, including any permitted aliases. Compare the first reset-slot selected-bank Q with the independent reset bytes and check the usual holds and stores afterward. For separately pinned Synthetic VCDs, remove a monitored ID from the dump and supply it afterward, duplicate one ID inside the dump, or change a known Q and restore it before the end of the first slot. Keep sampled stdout fixed and update the VCD and capture pins. Require `FG14-GUARDED-BANK-VCD` before a matched-waveform receipt. Include unknown initial Q followed by one known settling transition and same-value repeats after the dump. Kernel owner supplies independent reset bytes and vectors, Core RAM supplies the two allocations, Host/Linux supplies exact captures, maps and tool pins.

<a id="t29rw48--disabled-fault-offer"></a>

### T29/RW48 · C554 · Disabled response offer and recovery reset

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use pinned STA-first C# request, CPU capture, independent SEM1/SEM2, 64 KiB image and serial C554 target through `pipeline preview-cpu-step`, `pipeline inspect-cpu-step-rtl` and `pipeline reopen-cpu-step-parity`. Compare all seven response fault profiles. The disabled edge immediately before fault presents the exact same start/valid/data as the fault edge and holds Q. Fault and retry preserve pre-edge architectural state and do not write or retire. Disabled recovery reset has start asserted and a clear response; the next enabled edge only launches a fetch. Observe RAM events and the final image separately. For early low/high include L=1 and ≥2; for missing and late responses include L=0. In a separately pinned Synthetic verification fixture that reaches the RAM reader, mutate only the disabled offer or the recovery reset inputs with Q and RAM events held fixed. Expect `T29-LIVE-STEP-MEMORY`. CPU/Host supplies request and SEM, target owner supplies the calendar, RAM/Host supplies event/image pins, Host/Linux supplies exact captures and tools.

<a id="fg-060914--elastic-pair-preedge-join"></a>

### FG-06/09/14 · A06 · Host pre-edge trace and vector agreement

- [ ] Core Channels/Verification, SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use the [pinned paired produce and cold route](#fg-060914--elastic-compact-ext03-plan-v2) and the approved Linux SDK `CaptureElasticCoreCirctPairAsync` for plans v1 and v2. Compare reset, ready/valid and valid payload at every pre-edge with independent FIFO expectations, including stalls, a reset with masked handshake and a valid reset tuple. Then capture exact native/CIRCT RTL and compare post-edge readiness, payload, drain and conservation during cold inspection with separate invocation pins. For each Synthetic mutation change only a transfer trace row's reset, handshake or valid payload, keeping scenario vectors, exact RTL and derived scenario pins fixed. Repin expectations, plan and Host envelope consistently. Require `FG09-ELASTIC-CORE-PAIR` before the first tool invocation. Repeat with a post-edge-only mismatch through ordinary produce and cold inspection, where source replay supplies the post-edge witness. Kernel owner supplies pinned C#, schedules, SV receipt and independent FIFO vectors. Host/Linux supplies exact staged RTL, approved tool pins and separate captures.

<a id="fg-10t06--fixed-pair-operation-count"></a>

### FG-10/T06 · A04 · Profile-specific operation count in paired RTL

- [ ] Core Numeric/Verification, SourceReviewed, Release CLI BuildConfirmed (6199 warnings, 0 errors), acceptance NotRun. Use the independent [signed ceiling vectors](#fg-10t06--signed16-ceiling-saturate) at F=1 and 15 and the [pinned CIRCT pair route](#fg-10t06--fixed-point-circt-pair-v1). Assert the ten ordered typed operation IDs emitted by `csharp-hls produce --result-format fixed-point-mul-v1` are accepted by `fixed-point-circt-pair-v1` and again by `prepare-clocked-parity` and `reopen-clocked-parity`. Compare arithmetic against independent Int64 DivRem and clamp, and count retirements on exact native and CIRCT captures. Repeat for F=15 signed floor saturate with nine IDs and representative five-, six-, seven- and eight-operation profiles. In separately repinned Synthetic metadata, truncate the signed ceiling list to nine sequential IDs or append a tenth to the signed floor clamp list. Keep the profile choice and RTL fixed and regenerate affected envelope and vector pins so the canonical profile reader is reached. Require `FG10-FIXED-PAIR`; a correctly sized list with a repeated or reordered ID still refuses. Kernel owner supplies pinned C# and independent vectors, target owner supplies schedule, Host/Linux supplies checked SV receipt, tool pins and separate native/CIRCT captures.

<a id="c593--cold-native-rtl-lineage"></a>

### C593/RW47/T28 · C624 · Native RTL lineage on cold open

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (6408 warnings, 0 errors), acceptance NotRun. Use the existing pinned STA-first C# request, companion, 64 KiB image and independent SEM1/SEM2, then `pipeline retain-cpu-window` and cold `pipeline inspect-cpu-window` or `pipeline compare-cpu-window` with independently pinned manifests and both dedicated/shared HWIR and RTL hashes. Confirm that the native RTL regenerated from each selected HWIR matches its issued port order and text. Repeat with a Windows-issued CRLF and Linux-issued LF pair while preserving the original raw pin in each case. Test the original STA/NOP shape and, after separate admission, the C624 mixed shape with next_accumulator/accumulator. In a separately pinned Synthetic checkpoint, change only native RTL body or positional port order on either side while preserving HWIR and replay frames. Regenerate enclosing pins and stage graph so raw-byte and store checks succeed; require `FG-CPU-WINDOW-CHECKPOINT` at cold open before a comparison or RTL preparation receipt. CPU/Host supplies request, image and SEM, target owner supplies both calendars, Host/Linux supplies separate captures for the subsequent EXT03 boundary.

<a id="fg-16--correlated-submask-index"></a>

### FG-16/M01/M02 · A05 · Submask index of a fresh bounded array

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (1172 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` with `return x + (new int[(n & 7) + 1])[n & 3];` and `return x + (new int[(n & 7) + 1, (m & 15) + 1])[n & 5, m & 10];`. Compare with independent CLR on negative, zero and maximal masked values, including mask zero, subset and equality. Check the same exact by-value Int32 formal per axis, an extent product of at most 256, dimensions evaluated before indices, and typed zero projected without a RAM allocation. Repeat through fixed HWIR and normal retained replay with pinned schedule. For a strict counterexample use extent mask 5, index mask 2, n=2; independent CLR throws IndexOutOfRangeException, and the admission must refuse rather than return zero. Also substitute the index formal or reverse the submask relation, and check the existing typed unsupported read when no other proof admits it. Kernel owner supplies pinned C# and independent CLR vectors, target owner supplies eligible schedule, Host/Linux supplies exact RTL captures if requested.

<a id="fg-15--checked-immediate-delegate-result"></a>

### FG-15/02 · A05 · Checked narrowing of an immediate delegate result

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (2132 warnings, 0 errors), acceptance NotRun. Use pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`. Define `delegate int D(int value = 42);` and `static int Echo(int input = 300) => input;`, then `return checked((byte)new D(Echo)());`. Require byte 42 from the Invoke default and compare the emitted conversion/results with independent CLR. Also use explicit `value: n & 255`, a two-argument noncommutative helper with reordered named arguments, and an eligible schedule for HWIR and retained replay. Confirm exact target in the same pinned compilation, call-site-to-target ordinal binding, checked destination width and unchanged evaluation order. Mutate only the Invoke default to 256, or use explicit `n & 511` and a CLR overflow witness with n=256. Require the existing checked conversion refusal. Confirm stored delegates and user-defined conversions remain outside admission. Kernel owner supplies pinned C# and independent CLR outputs/exceptions, target owner supplies eligible schedule, Host/Linux supplies exact RTL captures if requested.

<a id="c624--paired-ext03-preflight"></a>

### C624 · T35/RW53 · EXT03 preflight for both staged sides

- [ ] Core CLI/Verification and Host/Linux. SourceReviewed, Release CLI BuildConfirmed (3950 warnings, 0 errors), acceptance NotRun. Use the existing pinned STA/NOP pair and, after independent mixed SEM1/SEM2 admission, STA → CMA → STA → NOP. Prepare both scenarios with `pipeline prepare-cpu-rtl --profile all-boundaries`, then use `CaptureRetainedCpuWindowRtlAsync` with the approved bridge and separately pinned exact source/RTL/clock/plan for both sides. A Host verification runner should count calls to the executable bridge and confirm both staged requests pass preflight before the first tool invocation. In a separately pinned Synthetic runner fixture, use the post-staging seam to substitute only shared candidate bytes or remove the shared staged file before preflight. Require `FG-CPU-WINDOW-RTL-PREPARE` naming shared, the underlying stale/path refusal and zero bridge invocations. Verify per-side plan/harness byte boundaries through the same provider validation. With accepted inputs, retain distinct invocation audits and inspect the captured pair in a new process via `pipeline inspect-cpu-rtl`; compare retirement PC/A, ordered reads/stores and image SHA against independent SEM. CPU/Host supplies approved request/SEM/image, target owner supplies both calendars, Host/Linux supplies staged bytes, tool pins and raw captures.

<a id="t31rw50--exact-physical-deltas"></a>

### T31/RW50 · FG-13/14 · Exact paired physical deltas

- [ ] Core CLI/Verification and Host/EDA. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), acceptance NotRun. Use pinned `pipeline inspect-cpu-physical` on both reports of one retained CPU attempt under the same clock, SDC, Liberty, PDK, corner and tools. Add the independently pinned mapping capture and mapping tools for the mapped-netlist evidence route. Compare area, power, setup and hold differences in shared-minus-dedicated order with an independent arbitrary-precision integer reference at a common decimal scale. Cover distinct scales, zero delta, negative delta and an exactly representable delta of 10^-28. In separate Synthetic reports use dedicated power 0.1 and shared power 79228162514264337593543950335, then swap these two values. Keep both input values exactly representable, update all affected report and stage pins, and require `FG-CPU-WINDOW-PHYSICAL-PAIR` before a comparison report because the exact difference requires a wider coefficient. Compare with shared power 7922816251426433759354395033.5 and dedicated power 0.1, an exact difference that must remain admitted. Host/Linux supplies both exact mapped netlists, chain/report bytes, independent measurement and target/tool pins. ReportOnly and qualification NotRun.

<a id="t34rw52--runtime-receipt-admission"></a>

### T34/RW52 · FG-00/S07 · Receipt admission before replay

- [ ] Core CLI/Orchestration, SourceReviewed, Release CLI BuildConfirmed (2091 warnings, 0 errors), acceptance NotRun. Use the existing [pinned runtime inputs](#t34rw52--runtime-deadline-local-commit) through `pipeline inspect-cpu-runtime`. A separately pinned expired receipt/context must return `FG-CPU-WINDOW-RUNTIME-RECEIPT-EXPIRED` before opening the checkpoint or reading state/trace/RTL. With valid pins for the expected checkpoint but absent checkpoint payload, repeat with an expired receipt and independently with a mismatch of its artifact/context identity. Require the early typed rejection, then supply a valid receipt and require the checkpoint refusal. Restore the checkpoint and complete retain and cold open with a valid same-attempt bundle. Replace state, trace or RTL capture bytes while keeping their original pins to verify the later raw checks still refuse. Repeat the deadline-during-lock/commit scenario. At the direct `CpuWindowRuntimeEvidenceStore.Bind` seam, attempt retain and evidence-manifest reopen without a checked deadline via both overloads; require `FG-CPU-WINDOW-RUNTIME-RECEIPT-CONTEXT` before a store operation. The no-retain/no-open overload can still bind the key after matching the parent. CPU/Host supplies independent SEM state/trace and attempt, Host/Linux supplies exact RTL captures, Host/HB supplies independently held receipt/context, lease and authority. Studio exchange and publication NotRun.

<a id="fg-0506c553--fixed-boundary-inventory"></a>

### FG-05/06 · C553 · Fixed pipeline interface and register inventory

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (2205 warnings, 0 errors), acceptance NotRun. Use the existing [C553 fixed binding path](#fg-0506c553--fixed-binding-certificate-join) through `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, then RTL and cold checkpoint replay. Pin C# and schedule for a multi-stage pipeline with operand forwarding, typed ports, same-cycle CSE and conditional routing within the target profile. Verify exact port names/directions/types, one certified clock/reset domain, all forwarding paths and one valid register per enabled cycle. Retire independent CLR expectations with disabled holds and reset that clears in-flight valid tokens. At the materialization validation seam change one otherwise valid unused input port type, add one spare input or an unused reset-compatible register, or substitute one clock domain field where structural validation permits. Keep bindings and valid/data outputs fixed. Require the existing invalid fixed-materialization refusal before RTL. Repeat with dedicated forwarding and verify exact issued HWIR/RTL bytes of unchanged cases. Kernel owner supplies pinned C# and CLR expectations, target owner supplies schedule/FU profile, Host/Linux supplies exact RTL observations.

<a id="fg-04c550--inner-mask-hwir-consumer"></a>

### FG-04/C550 · Inner-mask address at the HWIR boundary

- [ ] Core Memory/HWIR and Verification, SourceReviewed, Release CLI BuildConfirmed (5838 warnings, 0 errors), execution NotRun. Through `HardwareCompiler.Memory.ExtractBoundedRamAsync`, provide a pinned 64-byte 1R/1W C# source whose read and write each need `AND → ADD → AND`, for example `((r & 19) | 17) & 63` and `((w & 31) - 2) & 63`. The source and retained BIR materializer describe the inner mask explicitly. Require the shared HWIR validator and SV emitter to accept both exact inner masks and signed offsets. Two complete address chains plus RAM and the output drive use fourteen nodes. Repeat from retained BIR with the original pins. Mutate the inner mask to the depth or the offset to Int32.MaxValue with a nonzero inner mask and require HWI0306 at the HWIR seam. Check the existing direct-port and offset-only forms. Compare addresses, ordered accepted events and the final RAM image against independent CLR expectations, including same-address read/write and invalid inner mask or offset. Kernel owner supplies pinned C# and expectations; Host/Linux supplies exact RTL captures and tool pins.

<a id="fg-04c550--retained-control-and-hold"></a>

### FG-04/C550 · Управление и hold в retained BIR

- [ ] Core RAM/Verification, SourceReviewed, CLI Release BuildConfirmed (2132 предупреждения, 0 ошибок), acceptance NotRun. Для закреплённого C# запроса RAM выполнить `csharp-hls produce --stage-store <store> --memory-bir-format snapshot-bound-v1 --stop-after bir`. В новом процессе повторить с `--resume-stage <bir-checkpoint-sha> --stop-after hwir`. Сверить прямой и холодный HWIR. Для RTL CandidateOnly runner вызывает штатный `ClockedRegisterSystemVerilogEmitter.Emit` на валидированных прямом и восстановленном HWIR. Включить одно-блочные OldData и NewData и NewData с явным CFG store/bypass, желательно с C550 адресом на обоих портах. Сверить независимые CLR адреса, значение при collision, память после фронта при writeEnable true/false и удержание ранее полученного read-data при readEnable false. Для этой последней проверки сначала выполнить разрешённое чтение с известным значением. Kernel owner поставляет pinned C#/image и независимые CLR ожидания, Verification — сверку HWIR и memory SSA, Host/Linux — захват RTL и tool pins.
- [ ] Отдельные Synthetic fixtures с корректными BIR/entry pins и валидным общим CFG/SSA. Заменить branch condition на другой точный Boolean formal при прежнем write guard, или заменить sole return/read selector на другой Byte formal. На границе `BoundedRoslynHardwareFrontend.MaterializeStraightMemoryBir` отдельно предъявить несовпадающий omitted hold formal. Требовать `CW-RAM-BIR-001` до выдачи HWIR. Для cold-open мутацию hold проводить с согласованным envelope либо отдельно проверить более ранний отказ reader на неверном port mapping. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный blob `256de3f99724ddffd182dde2c52657c314d85ae7`. Сборка `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`.

<a id="fg-16--correlated-offset-submask-index"></a>

### FG-16 · A05 · Смещения индекса и размера свежего массива

- [ ] Core Roslyn/Verification, SourceReviewed, Release CLI BuildConfirmed (2132 предупреждения, 0 ошибок), acceptance NotRun. Через `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` взять pinned C# `return x + (new int[(n & 7) + 3])[2 + (n & 3)];` и `return x + (new int[(n & 7) + 3, 2 + (m & 15)])[2 + (n & 5), (10 & m) + 1];`. Повторить внутри ветви, с checked и unchecked, с `D+d=256` и с прежним индексом без Add. Независимый CLR oracle проверяет отрицательные аргументы, ноль, максимум маски и непустой результат x. Сверить exact by-value Int32 formal на каждой оси, вычисление размеров перед индексами и typed zero без RAM. Для обоих этапов передать `--schedule <absolute-json> --schedule-sha256 <sha> --stage-store <store>`. Повторить `--stop-after hwir`, затем в новом процессе повторить HWIR с `--resume-stage <checkpoint-sha>` и теми же pins. Kernel owner поставляет pinned C#/CLR vectors, target owner — расписание, Host/Linux — захват RTL при отдельной проверке.
- [ ] За границей взять одинаковые маски и одинаковые смещения (n=0: индекс равен размеру), отрицательное смещение индекса, неподходящую подмаску, другой formal, выход суммы или произведения размеров за 256 и соседнюю ось с изменением параметра. Сверить исключение CLR там, где индекс неверен, и существующий typed отказ при отсутствии другого доказательства, включая HWR0407 для неподдержанного чтения в корне. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный blob `5574630f6b75d2e800badc86683f047e11af2a2c`. Команда сборки `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`.

<a id="fg-0506c553--fixed-valid-chain"></a>

### FG-05/06 · C553 · Точная valid-цепочка fixed pipeline

- [ ] Core Scheduling/Verification, SourceReviewed, Release CLI BuildConfirmed (2205 предупреждений, 0 ошибок), acceptance NotRun. Для закреплённого C# и schedule выполнить `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --schedule <absolute-json> --schedule-sha256 <sha> --stage-store <store> --stop-after hwir`. Сверить общий enable, reset, II=1, по одному точному valid-регистру на enabled stage и единственный драйвер valid-out, отдельно от data forwarding и сертификата FU. Повторить с C552 условным FU, CSE и отдельным forwarding. Сверить прямые HWIR/RTL bytes с ранее выданным неизменённым профилем, включая коллизии зарезервированных имён `stage0_valid` и `pipeline_valid_drive`. Для RTL использовать `--stop-after rtl --clocked-rtl CandidateOnly`, повторить из холодного процесса с `--resume-stage <checkpoint-sha>` и теми же pins. Независимые CLR-векторы должны покрывать передачу, hold при disabled edge, reset in-flight и последующее retirement. Kernel owner поставляет pinned C#/CLR oracle, target owner — FU/port/latency/occupancy/II и schedule, Host/Linux — захват.
- [ ] На границе `FixedPipelinePlan.ValidateMaterialization` предъявить Synthetic HWIR с переименованным valid-регистром и обновлённым downstream NextValue, или отдельно с переименованным valid-драйвером. Форму, число регистров, портовые имена, календарь и data graph оставить прежними. Общий HWIR-валидатор должен допускать форму, а fixed join вернуть InvalidDataException до RTL. Аналогично заменить ID и Name модуля и TopModule согласованно, сохранив порты и календарь. Для холодного чтения отдельно зафиксировать штатный ранний отказ, если изменённые байты отсечены раньше точной сверки. HEAD `8ef61832e56fc7efcbc9393846d09d16a18cda46`, tree `158770c7a36a172aa28c97656497a892f4c339de`, локальный blob `1fff83e8e569cbb08ea32046d0d14136399beb28`. Сборка `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`.

<a id="fg-0506c552--v4-operand-route-coverage"></a>

### FG-05/06 · C552/C553 · Покрытие operand routes в scalar-mapping-v4

- [ ] Core Scheduling, Studio Integration/ToolProviders и Verification. SourceReviewed, Core CLI Release BuildConfirmed (2205 предупреждений, 0 ошибок), Studio Integration и ToolProviders Release BuildConfirmed (0 предупреждений, 0 ошибок), exchange и acceptance NotRun. Через `csharp-hls produce --result-format scalar-mapping-v4 --architecture fixed --schedule <absolute-json> --schedule-sha256 <sha> --stage-store <store> --stop-after hwir` использовать pinned C# `pick ? a is < (short)7 : b is < (short)7` и профиль, принуждающий один shared comparator и один Select операнда. Сверить exact bindings bytes, schedule/certificate/HWIR/instance pins и CLR branch results. В `roots[].operations` и `mappings` должны быть только операции C# с исходным provenance. У route Select должна быть единственная запись `conditionalUnits[].operands[]`, собственная сертифицированная операция и value-dependence к shared comparator. Сверить фактическое выделение FU, width/signedness, latency, occupancy и II. Повторить с двумя slot routes, с отсутствием route (одинаковые operands), с CSE, v3 в прежней области допуска и joint roots. Передать точные bytes штатному Studio ToolProviders и сравнить live/cold результат (`--resume-stage <checkpoint-sha>` и прежние pins). Открыть согласованный результат в Studio Integration. Host/Linux для отдельного RTL-сценария предоставляет захват.
- [ ] Отдельные закреплённые Synthetic случаи подменяют или удаляют route op/dependence, повторяют слот или inputMux, заявляют обычную исходную операцию как route, меняют класс Select, назначение или слот сертификата и вводят orphan operation. Независимо сверить неизменный Hwir/certificate исходного случая и потребовать typed writer refusal или fail-closed reader до получения mapping observation при соответствующем разрыве. Kernel owner поставляет pinned C#/CLR oracle, target owner — target rows/schedule, Studio — reader revision и live/cold result. Хронология [CW-C552-OPERAND-ROUTES](roadmap/RepairPlan/handoff-core-hb.md#cw-c552-operand-routes-v4).

<a id="t29rw48--c554-next-pc-latch"></a>

### T29/RW48 · C554 · Reset Q и фронт захвата next-PC

- [ ] Core CLI/Verification, SourceReviewed, Release CLI BuildConfirmed (960 предупреждений, 0 ошибок), CandidateOnly, acceptance NotRun. Через `pipeline preview-cpu-step`, `pipeline inspect-cpu-step-rtl` и `pipeline reopen-cpu-step-parity` использовать [закреплённые RAM observations](#t29--independent-ram-observation), STA-first STA/NOP request, независимые SEM1/SEM2 кадры, 64 КиБ исходного образа и C554 target calendars с RAM latency 0, 1 и 30. Включить nonzero A и UInt16 PC wrap. На первом фронте проверить disabled reset без start/response, PC/A из первого кадра, write_data=A и нули на остальных выходах. Для STA и NOP сравнить `next_pc` с независимым NextPc на enabled фронте с pre-edge phase `Retire`, а PC и ordinal на следующем enabled фронте `Retire+1`. При hold и fault не должно быть захвата; после reset latch возвращается к нулю. Сверить write_data с pre-edge A и отдельно accepted RAM events/финальный образ. Повторить enabled reset до и после store с нулём и одной записью соответственно.
- [ ] В отдельных Synthetic run с независимо закреплёнными образцами подменить initial reset Q (например, `cycles` или `next_pc`), опередить или задержать изменение next_pc, либо изменить выход write_data вне store. Сохранить архитектурный PC на retirement, события RAM и финальный образ. Если подмена достигает общего RAM reader, требовать `T29-LIVE-STEP-MEMORY` на первом несовпадении. CPU/Host поставляет request/capture, SEM и образ, target owner — календарь, RAM/Host — события и образ, Host/Linux — exact native/CIRCT captures и tool pins. HEAD `8629f1ab49ccd652c4d71baddae740ea0155e420`, tree `d7905012ffc0237c4b5b7ff7ec335a3c82b22d23`, reader blob `ecf2a0e9b2fe3367b20befb8308f3de4731838cc`. Сборка `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`.

<a id="fg-10t06--fixed-replay-shift-scale"></a>

### FG-10/T06 · A04 · Масштаб сдвига в fixed-point replay

- [ ] Core Numerics/Verification, SourceReviewed, Release CLI BuildConfirmed (3950 предупреждений, 0 ошибок), CandidateOnly, acceptance NotRun. По [штатному вызову](#fg-10t06--fixed-point-circt-mlir-v1) через `csharp-hls produce --result-format fixed-point-circt-mlir-v1` закрепить C#, расписание и независимые Int64/DivRem ожидания. Сверить signed ASHR либо unsigned LSHR; F до маски, два F для ties-even, F и отдельный sign shift 31 от widened product для toward-zero. Проверить signed/unsigned границы F, clamp, stall, reset и drain. Повторить с [paired EXT03](#fg-10t06--fixed-point-circt-pair-v1), включая `csharp-hls prepare-clocked-parity` и `csharp-hls reopen-clocked-parity`. Kernel owner поставляет pinned C#/vectors, target owner — расписание, Host/Linux — captures и tool pins.
- [ ] На границе `FixedPointPipelineReplay.Replay` предъявить отдельно закреплённые Synthetic canonical HWIR с нулевыми retired operands. Заменить F на F+1 или F+32, изменить один ties-even count, поменять F и 31 для toward-zero или подать динамический счётчик при валидном общем HWIR. Требовать `FG10-FIXED-REPLAY` до сравнения строк. Проверить допустимый Int32 constant через bitcast и forwarding и прямой UInt32 literal. HEAD `8629f1ab49ccd652c4d71baddae740ea0155e420`, tree `d7905012ffc0237c4b5b7ff7ec335a3c82b22d23`, replay blob `57006eb5ec0f49f125f5e8f0d423690dc510c4b1`. Сборка `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`.

<a id="fg-060914--elastic-pair-host-occupancy"></a>

### FG-06/09/14 · A06 · Host replay до запуска EXT03

- [ ] Core Channels/Verification, SourceReviewed, Release CLI BuildConfirmed (2205 предупреждений, 0 ошибок), CandidateOnly, acceptance NotRun. По [штатному вызову](#fg-060914--elastic-compact-ext03-plan-v2) подготовить v1/v2 через `csharp-hls produce --result-format elastic-core-circt-mlir-v1` с сохранённым SV receipt, двумя exact RTL и независимыми expectations. В `CaptureElasticCoreCirctPairAsync` на Linux проверить согласованность core depth 1…64, output depth 0…16 и maximumInflight. До инструмента сверить pre/post-edge ready/valid/payload, accepted/retired/dropped и полный drain по независимой очереди. Включить 0 и 16 выходных стадий, stall с неизменным ожидающим tuple, reset с потерей незавершённых элементов и повторную выдачу. Повторить штатный cold import с отдельными native/CIRCT capture и Host pins.
- [ ] Для независимо перепривязанных Synthetic входов менять по одному post-edge out-valid/ready или valid payload, плановые totals, maximumInflight или заявленный depth, сохраняя разрешённые pre-edge векторы и точные RTL. Отдельно предъявить недренированную трассу и неподходящий reset/hold. Требовать `FG14-ELASTIC-CIRCT-CAPTURE` на topology/occupancy/totals или `FG09-ELASTIC-CORE-PAIR` на несовпавшем векторе до первого вызова симулятора, если вход дошёл до этой границы. Kernel owner поставляет pinned C#/schedule/expectations, Host/Linux — SV receipt, staged RTL, tools и captures. HEAD `8629f1ab49ccd652c4d71baddae740ea0155e420`, tree `d7905012ffc0237c4b5b7ff7ec335a3c82b22d23`. Сборка `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q`.

<a id="fg-080914--dual-host-boundary"></a>

### FG-08/09/14 · A03/P07 · Dual EXT03 Host preflight

- [ ] Core Channels/Verification, SourceReviewed, Release CLI BuildConfirmed (960 предупреждений, 0 ошибок), acceptance NotRun. По [dual EXT03](#fg-080914--dual-elastic-ext03-v1) и [distinct roots](#fg-080914--dual-root-ext03-v1) получить закреплённый план через `csharp-hls produce --result-format elastic-dual-v1` или `csharp-hls dual-root-inspect`. Через `CaptureDualElasticRtlAsync` сверить warmup reset, сохранение общего valid/tag/payload при stall, раздельный hold входов, retirement по тегу и отсутствие незавершённых передач после drain. Включить смену out_ready, одновременные retirement/refill, reset с двумя незавершёнными очередями и восстановление. Независимые FIFO-векторы предоставляют kernel/target, exact staged RTL и approved ToolBridge, tool pins и capture предоставляет Host/Linux. Повторить cold import с прежними pins.
- [ ] В отдельных Synthetic планах с пересчитанными pins подменить только held tuple worker 1, tag при общем stall, проинициализированный tag/payload после reset, либо указать retirement worker без принятого входа или оборвать drain. Сохранить валидную форму low/high samples. Требовать `FG-08/09-EXT03` с индексом фронта до первого вызова инструмента, если вход достиг Host preflight.

<a id="g0--p15-current-link-targets"></a>

### G0 · P15 · Ссылки на отсутствующие пути

- [ ] Core CI. На `yuriyyak23/CircuitWeave` commit `8ef61832e56fc7efcbc9393846d09d16a18cda46`, run `53252543472`, job `164912918083`, шаг `Verify current documentation links` завершился с exit 1 по check annotation. Предыдущий шаг завершился успешно. Лог вернул HTTP 403, run artifacts 0. Причина по логу не установлена. [Job](https://github.com/yuriyyak23/CircuitWeave/actions/runs/53252543472/job/164912918083)
- [ ] SourceReviewed. В дереве отказавшего commit найдены четыре отсутствующих цели в девяти входных страницах P15. Рабочий diff Core HEAD `8629f1ab49ccd652c4d71baddae740ea0155e420`, tree `d7905012ffc0237c4b5b7ff7ec335a3c82b22d23`: действующие указатели заменены на Compiler Domain и RepairPlan, C262 связан внутри очереди, архив пакетов закреплён на Git-ревизии. Повторная статическая сверка рабочих страниц с tracked путями дала ноль отсутствующих локальных целей. Core CI повторяет штатный `doc-audit` из `.github/workflows/cw-p15-doc-audit.yml` в чистом checkout новой ревизии и сохраняет commit, job, step и полный лог. Execution NotRun.
- [ ] CPU/HB binding owner передаёт утверждённые manifest/lock, origin и pins. Оба файла отсутствуют в tracked Core и по штатным локальным путям. P00/P05/Golden получают Golden source `6946ccab9d888f7dae0a4d8e18480f436138acd9` в `pinned-golden`, а manifest читают из `samples/HybridCPU`. INT-12 и net11 также читают manifest из Core. Проверку этих job вести отдельно по [G0](#g0--clean-checkout-inputs-и-p15).
