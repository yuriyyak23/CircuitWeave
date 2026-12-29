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
