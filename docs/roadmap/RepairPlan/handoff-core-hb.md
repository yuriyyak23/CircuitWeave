> **CURRENT BASELINE (2026-12-30).** This banner supersedes older entries below for current status. Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`; HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`; Studio consumer is tracked separately at `0376e142a9f7635104bd4014ded0eb942082192e`. F00 `cw.nop-reader-ready/v1` reader/export and scheduler refusal evidence are source/build/candidate only. CW-S2 still lacks a same-AttemptId Host custody bundle with OwnerId, CustodyId, source/canonical artifacts and approved pins. `WriterReady`, `Integrated`, runtime, production admission and qualification remain unconfirmed. Older hashes and claims are historical attempt-scoped records. WinUI is excluded.
# Core/HB test handoff · active state

Historical and superseded handoff entries are archived at `docs/archive/handoff-core-hb-legacy-20261229-cleanup.md`.

## Historical test-run baseline (not current repository HEAD)

- Editor: test chat
- Test-run source revision: `a1f17d62c2f26227b9a79a20341f02dbf953eef2` (historical evidence; current baseline is the banner above)
- SDK: `11.0.101`
- Restore: not run
- WinUI: excluded
- CWINT06 latest DLL: `9EB6E1FE1E969FB5263E2CC7A38A85D4C6134AE0C814DE180377CD0042B0E089`
- HWIR smoke latest DLL: `C9E69E6FCB4A235E8AD0DCC32D79388601991CA81BBEB6C2D2519DBC7D967555`

## Latest evidence

Focused CWINT06 builds and runners pass for FG01, CWID025, FG02, FG03, FG04, FG05/06 SEM1/SEM2 and NOP source/refusal checks. The scheduler diagnostic rejects unmapped `step.next-pc` and returns no candidate. HWIR smoke passes codec syntax, digest/refusal, image and structural vectors. These results are local source, syntax, refusal or candidate evidence only.

## Open inputs

- Validator-owned v0.2 banked-RAM transition/read-enable/collision/NoChange and digest/serializer contract
- Approved scheduler resource and capacity rows for `step.next-pc`
- Accepted NOP semantic reader/export contract; Host-scope admission caller remains absent
- Host-held independent CPU/image pins with same-AttemptId custody
- Runtime BIR, RTL and qualification evidence

No current entry claims Host custody, independent oracle approval, runtime admission or qualification.

## Synthetic Studio Integration ReaderReady boundary pool

Focused project restore succeeded, then production Contracts build failed at `NopReaderReadyExportBoundaryV1.cs:36` with CS1503 on `JsonDocument.Parse(bytes.Span)`. Runner did not execute. Production and WinUI remain untouched. Synthetic checks remain NotRun.
## Latest baseline rerun
Core HEAD a1f17d62c2f26227b9a79a20341f02dbf953eef2. CWINT06 build --no-restore passed with 0 warnings/0 errors. fg05-06-sem-current exited 0. DLL DFA7F2EDA24A06F2122127D446BFA6170758C3CC473A24F25FDD846A9D83A265. Evidence remains local candidate behavior only.

## FG06 HWIR smoke latest rerun
Core HEAD `a1f17d62c2f26227b9a79a20341f02dbf953eef2`. HWIR Smoke no-restore build passed with 38 warnings/0 errors and runner exited 0. Codec SHA `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`; DLL `E6AB2D9FB36C6781538D08A6BCC8D415174B74A03475EBEDE2D26AD6BEC5447F`. Local refusal/syntax/structural evidence only.

## NOP production caller source review
Core HEAD a1f17d62c2f26227b9a79a20341f02dbf953eef2. Source search found no production caller for TryReadAndAdmitNopFetchOnly or NopStepReaderRequestV1; only the facade and focused tests exist. Caller integration and runtime remain NotRun.

## Revision clarification
Repository git HEAD is f42f6d81635301e411a8a00da7bec7e38c02070; focused evidence was recorded against source-linked Core revision a1f17d62c2f26227b9a79a20341f02dbf953eef2 with local changes. Clean-HEAD integration is not claimed.

FG-02 reader contract verification · Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070` · SourceReviewed / BuildNotRun / Runtime NotRun. The reviewed ProcessOp seam preserves typed refusal and one Compilation identity. The reader rejects mismatched call and immediate compilations with `FG04-PROOF-CALL`. No production change was needed in this review. A real semantic admission invocation and runtime result remain open.

FG-03 Turn 2 review · SourceReviewed / BuildNotRun. Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`, PinnedStep SHA-256 `018A6819ED2C94711548FE5E1DF2AA9F2E82F434B24F466DAACB83D616BDE0AC`. `TryCreateNopReaderReadyFacadeV1` is an additive facade over an already admitted fetch-only result. It checks AttemptId, compilation, owner/custody strings, canonical/source bytes, source pin hashes and canonical byte equality. The facade explicitly carries `CanScheduleSta=false` and `CanMaterializeHwir=false`, so it cannot produce STA retirement or HWIR materialization. No production caller was found. Evidence is source-level only. Build, runtime and qualification remain NotRun. Next: owner of the Core reader consumer must supply one caller and execution AttemptId.

## Current HEAD targeted refresh
Repository HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`. PinnedStep `D588CC7A5232B8675F4EC717B286ACE4DA310B0B2050DAA002690948C7395BD7`; HardwareIrStructuralPreflight `855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56`. CWINT06 and HWIR no-restore builds passed. NOP guard and HWIR smoke runners passed. Evidence remains refusal/structural only.


FG-03 ReaderReady export codec review · Core HEAD f42f6d81635301e411a8a00da7bec7e38c02070 · SourceReviewed / BuildConfirmed / Runtime NotRun. NopReaderReadyExportV1 and NopReaderReadyExportCodecV1 use schema cw.nop-reader-ready/v1, carry AttemptId, OwnerId, CustodyId, source pins with bytes/SHA, canonical bytes/SHA, refusal metadata and false STA/HWIR flags. Compilation is excluded. Codec validates schema, custody, AttemptId, digests and canonical reserialization. PinnedStep SHA 7DD95FAE4F04898095F1D91B9D4F237D08B8BC03C9D8D424EAAED8E184738BB4. Release no-restore build passed with 0 errors and 3163 warnings. Next pool is an HB adapter consuming export bytes with owner-held source snapshot and the same AttemptId.

## Synthetic CW-S2 rerun confirmation
Focused no-restore build and runner passed. Positive normalized export plus CUSTODY, SOURCE and CAPABILITY refusals passed. Program 9BB9F44B..., DLL 53449023.... Synthetic evidence only, no runtime or Integrated claim.

### Whole8080 production blocker audit · 2026-12-29
Local CW-S2 capture proves only local-store schema, AttemptId, LeaseId and deadline. It does not contain OwnerId, CustodyId, independent source snapshot pins, canonical BIR bytes/SHA or approved export. The synthetic fixture remains Synthetic=true and Status=NotRun. Runtime, Integrated and qualification remain NotRun. No CAS or admission was attempted. Machine-readable audit: C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\CW-S2\production-blocker-audit-20261229\audit.json (SHA-256 9e53e3f4c5add0091e9f886fda90c6334755b493c2cfe05645888a3cd696f922). Required owners are Host for custody and source pins, Core/HB/consumer for approved export and accepting contract. No authority claim is made.

### Host custody search and pre-CAS reconciliation · 2026-12-29
The search found local attempt a2864673-d72d-4bcc-a286-c9ec5bb8ad78 with request, snapshot, producer image/source snapshot, runtime inventory, deadline and applied-run commit. Its result is authority=Local, compilation=CandidateOnly, publication=PendingCommit, qualification=NotRequested. It has no OwnerId, CustodyId, Host custody bundle, approved export, canonical BIR or accepting consumer contract. Reconciliation: C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\CW-S2\production-blocker-audit-20261229\attempt-reconciliation.json (SHA-256 235c6af2393f9967f8d04a60cb9b022512df92bcca014db1b7bfa6c661e64119). CAS was not performed.


### New Host-attempt artifact package · 2026-12-29
Assembled a non-synthetic package for AttemptId a2864673-d72d-4bcc-a286-c9ec5bb8ad78 from the actual local capture. It includes snapshot request and pins, canonical scalar BIR bytes/SHA, runtime inventory, applied-run commit and workspace manifest. Package status is CandidateBundleRefused because OwnerId, CustodyId, Host custody, approved export, trusted producer authority and accepting consumer contract remain absent. CAS=false. Manifest: C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\CW-S2\host-attempt-artifact-package-20261229\package-manifest.json (SHA-256 d1352001b6b3fd1108606cc9209ec46fb16c68a2969d9704fe3aba2f87cb7dbc).

### Host authority transport seam · 2026-12-29
Added HostAuthorityTransportV1.cs to HardwareBridge.CSharpCapture. It validates a Host-owned bundle's OwnerId, CustodyId, same-AttemptId, source snapshot SHA, canonical BIR bytes/SHA and approved export AttemptId before admission. The type never mints authority and does not activate CAS. Release no-restore build passed with 0 warnings/errors. Runtime invocation remains NotRun until a real Host bundle is supplied.

### Host bundle blocker and admission checklist · 2026-12-29
Host confirmed the custody bundle has not been created. Status remains HostBundleMissing; no admission or CAS. Required files and fields are listed in C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\CW-S2\host-bundle-requirements-20261229\README.md (SHA-256 413c9cceb4d64273ba8074c40bf0ca22beb42f11b9f291dbacff5718d39c9586).

### LocalHost authority package generated · 2026-12-30
Generated a LocalHost-scoped authority package with Windows SID OwnerId, new CustodyId/ClaimId/LeaseId/TransferId, same AttemptId, source pin, canonical BIR and CandidateOnly approved export. All identity and BIR pin joins pass. externalAuthority=NotEstablished and casAllowed=false remain explicit. Package: C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\CW-S2\local-host-authority-package-20261230. This package is transport validation material, not production authority or Integrated admission.

### LocalHost package admission attempt · 2026-12-30
The generated LocalHost package was connected to the HostAuthority transport gate. It was refused before admission/CAS with LOCAL_AUTHORITY_NOT_PRODUCTION because authorityScope=LocalHost, externalAuthority=NotEstablished and consumer casAllowed=false. No commit or ledger was written. Refusal: C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\CW-S2\local-host-authority-package-20261230\admission-cas-refusal.json (SHA-256 f105c3f5a895e43c50c83accccd9a1f909fe47c93bd652fc0e783aadd200eabf).
Synthetic Studio Integration ReaderReady boundary rerun passed through CircuitWeaveReadOnlyBridge: valid CandidateOnly, false capability, context/source/canonical/malformed/capability refusals. Program ABBF8A5A..., DLL DEAEFC62.... Payload normalized and canonical SHA recomputed, so evidence is Synthetic/NotRun only. No runtime/Integrated/WinUI claim.
Synthetic Studio boundary canonical audit rerun passed valid, modified bytes/pin, uppercase digest, malformed, context and capability vectors. Program CBFEF275..., DLL C90443B1.... CandidateOnly/false capability preserved. Synthetic evidence only, no Integrated/runtime/WinUI claim.
PinnedStepSchedule focused pool: standalone requested mutation runner absent. Existing fg05-06-sem-current passed on current source, covering valid local STA sequence/effect order only. PinnedStepSchedule `9EB7EC0B...`, DLL `D9D081FB...`. Wrong address/opcode/accumulator/effect-order mutations remain NotRun.

### FG-05/06 scheduler seam review · Core HEAD 917faf5e3c1f62ad3e3ad536e1898cc04d2197a2 · SourceReviewed / Proposed / Blocked
`CircuitWeave.Frontend.Roslyn.csproj` already grants `InternalsVisibleTo` to `CircuitWeave.CWINT06.PublicFrontend.Tests`, while `AdmittedStepStage` remains an internal type with a private constructor and is produced only by `AdmitStepStage`. This is the available test assembly seam. Creating or changing a test project is prohibited by the current task and AGENTS.md, so no test-only helper was added. Positive scheduler evidence still requires an accepted effectful stage with the same AttemptId and approved resource/capacity rows. Runtime and target acceptance remain NotRun. Owner for the next input is Core Semantic/runtime plus FU profile caller.

## TEST CHAT · fg05-schedule-guard-mutations-current · Pass
HEAD 917faf5e3c1f62ad3e3ad536e1898cc04d2197a2, production PinnedStepSchedule SHA 9EB7EC0BC8F7773C61296FD475BF6605E68EA9F48E0B967408306002E7601E08. CWINT06 Release build --no-restore passed with 0 warnings/errors. Runner dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release --no-build --no-restore -- --fg05-schedule-guard-mutations passed. Valid admitted stage plus six guard refusals passed for three read addresses, opcode, accumulator write and effect order. Test DLL SHA AAF8F798B2251FE18CE729F8C4228952C0ED9BE5120E7C89C32D63BB415D2CC2. Boundary is internal guard only. Pair/resource rows, runtime, custody, RTL and Integrated remain open.


## CWFG-C1 · FG-01/03/04 и Ф00 · Turn 2

Редактор Codex Core/HB. SourceReviewed, локальный diff поверх Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, HybridCPU Compilers `263d395c3fdb44eeff78cc4d0113f7331197fa54`, Studio `ff83945b6e04d2b06ef5e2c5cefded4e07851c3e`. HEAD относятся к рабочим корням. Исторические ревизии в верхней записи не подтверждают этот diff. Сохранены предшествующий NOP-код в PinnedStep.cs, локальные изменения scheduler/FU и документации. Полные SHA-256 файлов после правок приведены ниже.

- Core Behavioral, FG-01. `CoreObjectIdentity.cs` 207D63BF0A34281073214F59A81685910CF841EFB00072F03675772EA13E9D42. Внутренний ключ storage различает объявляющие типы одноимённых полей, сохраняет владельца. Pair остаётся отдельной задачей.
- Core Behavioral, FG-03/04. `PinnedStep.cs` 432AFE5C68826DA54BCFF669430694B1B33D44D321EFF5D336919858F128F422, `SemanticBirAdmission.cs` 17824CE0E59648E25E39FC8670D3B73F24488CE6A4504DA6A1ADDBF39551EF23. Вызов AdmitSemanticBir → BuildIdentityBoundStepMemoryContext → AdmitSemanticBirCore сверяет сырой SHA Step с контекстом одной Compilation. После semantic reader общий ValidateStaRetirement проверяет исходный образ 65536 байт, три чтения, одну запись, PC+3, 13 T-states и весь итоговый образ до AcceptedCore. Отказы FG04-ADMISSION-STEP-SOURCE и FG04-ADMISSION-RETIREMENT. Отдельный PrepareStepSourceCandidate не требуется для этого вызова.
- HB CSharpCapture, Ф00. `HostAuthorityTransportV1.cs` 194A29579CE055F7CCAD67F9A0FEB032C1034BF83FB7C688A063EA05B350AEE6. Validate сохраняет копии проверенных BIR/export, требует SHA-256 снимка и однозначный строковый attemptId. Это проверка транспорта. `NopReaderReadyExportReaderV1.cs` 3C14BEA5688AC1D005050F5F98F33332C25533490DF47C0CF10F591A82EBE90F. TryRead требует внешние pins, уникальные SHA, явные false для обеих возможностей и согласованную пару полей отказа. Набор pins не выводится из экспорта.
- Studio Contracts, Ф00. `NopReaderReadyExportBoundaryV1.cs` C73BE25F0947ECF5FB2102D1BF751404B7D24EA2ABC678FE952DC3FD1C55A9A1. Пустые payload и список pins отклоняются. См. handoff-studio, CandidateOnly сохраняется.

### CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · Proposed / Blocked

Владелец формата Core Export. Сверить с HB и Studio Contracts точные имена, кодирование байтов и пару отказа. В локальном PinnedStep.cs NopReaderReadyExportCodecV1.Serialize использует стандартные имена PascalCase, оба reader ожидают camelCase, HB ожидает refusalDetail вместо refusalReason. Нужен согласованный wire-пример с независимым expected context, limits и политикой совместимости. Ближайший результат — два reader, принимающих одни утверждённые байты с canScheduleSta=false и canMaterializeHwir=false, и одинаковые границы отказов. До согласования версии, owners и ReaderReady writer не активировать. В этом цикле общие DTO, схема и лимиты не менялись.

Host/Deployment отдельно предоставляет OwnerId, CustodyId, lease, source snapshot, canonical BIR, approved export и pins одной попытки. FG-05/06 требует принятого effectful stage и утверждённых resource/capacity rows. Core HWIR и consumer согласуют v0.2 RAM и digest/serializer. Oracle ожидает независимый комплект ожидаемых pins и receipt. Runtime, qualification, build, restore и тесты NotRun. Integrated не заявлен.

Команды из соответствующих корней, код выхода 0 для проверки пробелов в diff. Предупреждения Git о нормализации LF/CRLF не являются проверкой компиляции.

```powershell
git diff --check -- src/CircuitWeave.Frontend.Roslyn/Behavioral/CoreObjectIdentity.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/SemanticBirAdmission.cs
git diff --check -- Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HostAuthorityTransportV1.cs Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/NopReaderReadyExportReaderV1.cs
git diff --check -- src/CircuitWeave.Studio.Contracts/NopReaderReadyExportBoundaryV1.cs
```

### Промпт Turn 1 для следующего пула

Возьми CWFG-C1-F00-WIRE как Core Export owner. Сверь HEAD, локальный diff, AGENTS, Ф00 и оба handoff. До изменения общей схемы запиши версию, владельцев, файлы, лимиты, точное JSON-представление byte arrays, имена полей отказа и ожидаемые pins. Сопоставь NopReaderReadyExportCodecV1 с HB и Studio Contracts по одной утверждённой версии. Подключай reader до writer. При отсутствии контракта сохрани типизированный отказ и укажи недостающий вход. Не выводи expected pins из проверяемого экспорта. Передай Turn 2 символы, SHA, команды и границы доказательств. Без WinUI, тестов, restore и сборок.

## CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · Proposed · профиль C2

Редактор Codex, владелец Core Export. Срез до активации writer. Core 30a0e658f172c23c8c2017a2dd99a4161f1970b5, HybridCPU Compilers 3e2572de677516de77ac6230b6b83264ed8c806f, Studio 55ca667c7471c46ce039b0616ba4e1605466f904. Целевые исходники без локальных правок при входе. Заняты Core Behavioral/PinnedStep.cs и NopReaderReadyExportCodecV1.cs, HB CSharpCapture/NopReaderReadyExportReaderV1.cs, Studio Contracts/NopReaderReadyExportBoundaryV1.cs. Сохраняем идентификатор ещё не интегрированного v1. Прежняя локальная сериализация PascalCase не считается согласованным обменом. Не принимать альтернативные написания автоматически.

Один JSON UTF-8, camelCase, глубина до 16, максимум 96 МиБ, без повторных и неизвестных свойств. Поля в порядке записи Core — schemaVersion, attemptId (непустой GUID D), ownerId, custodyId, sourcePins, canonicalBytes, canonicalSha256, canScheduleSta=false, canMaterializeHwir=false, refusalCode, refusalReason. Оба поля отказа обязательны, вместе null либо непустые строки. Никакого повышения capability. Байты в base64, SHA-256 строчными hex. От 1 байта до 16 МиБ на артефакт. Строковые идентификаторы, путь и сообщения до 4096 UTF-16 единиц, без NUL. От 1 до 3 уникальных sourcePins, каждый {path,bytes,sha256}. Относительный путь с /, без пустых, . и .. сегментов, обратной черты и двоеточия. Ordinal порядок по path. Core объединяет одинаковый путь только при совпадении байтов и SHA. Разные пути с одинаковыми байтами допустимы.

Core NopReaderReadyExportCodecV1.Serialize → HB NopReaderReadyExportReaderV1.TryRead и StudioNopReaderReadyExportBoundaryV1.TryRead. Независимые ожидания — AttemptId, OwnerId, CustodyId, canonical SHA и path→SHA, предоставленные вызывающим владельцем. HB без полного набора отказывает. Studio сохраняет прежний CandidateOnly для контекста без обоих digest-входов, при частичном наборе отказывает. Reader до writer. Нет реального Host bundle, утверждённого внешнего expected context и подтверждения совместного запуска. Активация публикации, изменение authority и Integrated исключены.

### CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · ReaderReady (исходники C2)

Редактор Codex, HB и Studio Contracts. Ревизии и пути из Proposed C2. До правки Core serializer оба TryRead используют один список обязательных свойств Wire/SourcePin, base64, отказ refusalReason, проверку path→bytes→SHA и false capability. HB требует SourcePathPins вместе с SourceSha256Pins, Studio проверяет SourcePathPins вместе с CanonicalSha256 при их передаче и остаётся CandidateOnly. Обоим reader нужен внешний владелец ожиданий. Проверка git diff --check по каждому reader завершилась с кодом 0. Статус ограничен наличием reader в исходниках. Совместное исполнение, публикация и подтверждение Host отсутствуют.

### CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · WriterReady в исходниках C2

Редактор Codex, Core Export. Ревизии совпадают с Proposed C2. Это готовность метода экспорта кандидата в рабочем дереве. Публикация не активирована. BuildConfirmed и Integrated не присваивались. Прямой вызов TryExportNopReaderReadyV1 получает owner Compilation из ReadNopStepV1 и сериализует только результат проверенного пути. Прямой Serialize публичного DTO сам по себе не подтверждает происхождение.

| Проект и файл | SHA-256 рабочего файла |
|---|---|
| Core Behavioral/PinnedStep.cs | FD70D58446C4A4670CF58D9F3FC7B463EC061CD7101156CBA482A59C203FCA65 |
| Core Behavioral/StepSourceBinding.cs | F9E2CD357D84BDC567EEBF2FF6051907884046A16B78EEAB3E2BC0D3E0C0EAC2 |
| Core Behavioral/NopReaderReadyExportCodecV1.cs, новый файл | 0F0B0764E91CEFE8B20C64536A0031C59B9341CEAC1437495F2CC85F687FBBE2 |
| HB CSharpCapture/NopReaderReadyExportReaderV1.cs | 6EEBCA96C6B1DEDB9870FE5A7979BEEC4D9595E2FF3C43EB5F7653D778B3D22E |
| Studio Contracts/NopReaderReadyExportBoundaryV1.cs | F9981CBED95500C0BF530AE7543339A8D51020B12369A3A1A0DAF30707D483A3 |

В ходе сверки оба читателя дополнены проверкой равенства входных байтов каноническому представлению Core. Изменённый порядок полей и лишние пробелы дают NONCANONICAL в HB и F00-NONCANONICAL в Studio. Общий фрагмент исходного текста от комментария CWFG-C1-F00-WIRE до конца ValidRefusal после нормализации LF совпадает во всех трёх проектах. SHA-256 UTF-8 7ECD7B39AAB2A583165ECF6E3FC037F6FA19DC971C842A18D10E5514B90ED4CB. Этот SHA относится к коду, а не к переданному артефакту. Одни реальные байты через оба читателя не проходили. Сборка, restore, тесты, runtime и qualification не запускались.

Из соответствующих корней выполнены проверки пробелов. Первые три команды дали 0. Для нового файла --no-index дал 1 из-за отличия от пустого файла, сообщений об ошибках пробелов нет. Git предупреждает о нормализации LF/CRLF.

```powershell
git diff --check -- src/CircuitWeave.Frontend.Roslyn/Behavioral/PinnedStep.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs
git diff --check -- Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/NopReaderReadyExportReaderV1.cs
git diff --check -- src/CircuitWeave.Studio.Contracts/NopReaderReadyExportBoundaryV1.cs
git diff --no-index --check -- /dev/null src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs
```

Следующий вход C2-06 принадлежит Host/Deployment и HB. Требуются доверенные OwnerId/CustodyId, независимые pins, SHA самого экспорта и действующая аренда одной попытки. Ближайший результат — получить в retain проверенную копию bundle и отказ до retain при несовпадении. Отдельно запросить проверку C2 на байтах фактического writer по TEST_TODO.

## C3-HB-01 · HostAuthorityExpectationV1 · Proposed

Редактор Codex HB, владельцы Host/Deployment (ожидания и источник) и HardwareBridge (сверка и передача). HEAD HybridCPU Compilers 3e2572de677516de77ac6230b6b83264ed8c806f, Core 30a0e658f172c23c8c2017a2dd99a4161f1970b5, Studio 55ca667c7471c46ce039b0616ba4e1605466f904. Локальный C2 уже изменил читатель HB, Core и Studio. Заняты чистые при входе CSharpCapture/HostAuthorityTransportV1.cs, LocalPublicationScope.cs и LocalProjectHost.cs. Межпроектный JSON не меняется.

Сначала HB проверяет отдельный HostAuthorityExpectationV1 с InvocationId, AttemptId, ClaimId, LeaseId, DeadlineUtc, CaptureSha256 и LocalSnapshotSha256 текущего LocalAdmissionContext. Владелец Host отдельно передаёт OwnerId, CustodyId, SourceSnapshotSha256, CanonicalBirSha256, ApprovedExportSha256 и неизменяемую карту путей и SHA. Это разные домены. HB не выводит ожидания из экспорта. Первый поддержанный профиль экспорта cw.nop-reader-ready/v1 C2 с максимумом 96 МиБ, BIR до 16 МиБ, 1–3 файлами и обоими флагами false. Иные профили требуют своего читателя. Проверка не наделяет NOP правом публикации.

Прямой вход LocalProjectHost.RunForPublicationAsync получает независимые ожидания и комплект через отдельные callback после AdmitToStore. До retain повторно сверяет живой контекст и передаёт проверенную копию. Старый вход с двумя SHA не имеет доверенного контекста и должен отказать до retain. Обычный Local без HostAuthority сохраняет прежний режим. Нет поставщика подтверждённого Host context, утверждённых pins и факта исполнения.

## C3 · FG-02/03 и C3-HB-01 v1 · результат

Редактор Codex Core/HB. HEAD Core 30a0e658f172c23c8c2017a2dd99a4161f1970b5, HybridCPU Compilers 3e2572de677516de77ac6230b6b83264ed8c806f, Studio 55ca667c7471c46ce039b0616ba4e1605466f904. Предыдущий локальный C2 сохранён. C3 не меняет Studio, формат экспорта, BIR или полномочия CAS.

Core · SourceReviewed. RoslynScalarEffectPreflight.AnalyzeCore при requireBehavioralCfg и BehavioralScalarExpressionLowerer обрабатывают scalar default, отдельные обновления локальных значений и предикаты с константами. LowerCompoundShift общий для линейного пути, CFG и packed state. Границы приведены в [матрице C3](../CWFunctionalGapPlan/matrix.md#c3). Следующий владелец Core Frontend должен связать независимую проверку исходников с выбором behavioral/direct и получить одинаковое решение по одной Compilation без расширения неподдерживаемого маршрута.

HB · ReaderReady по коду для HostAuthorityExpectationV1. Входы и пределы из Proposed выше. LocalProjectHost.RunForPublicationAsync передаёт проверенный snapshot в retain после сверки живой аренды и ревизии до и после получения входов. Прежняя Host-перегрузка и Validate с двумя SHA дают AUTHORITY_EXPECTATIONS_REQUIRED. Host/Deployment · Blocked до независимого issuer ожиданий и фактического комплекта одной попытки. Ближайший результат — вызов с внешними pins и проверяемой связью retain с тем же AttemptId. WriterReady и Integrated не присвоены.

SHA-256 рабочих файлов C3

```text
BehavioralScalarExpressionLowerer.cs D06159EB8A942E3800DE9149168BAF839F5D3B6835F77A63F74105AE25A05BD4
PackedStateSsaBuilder.cs 606665908D43521465F9CF1F24362078251F7D4181BA008203B23F1DF6494494
RoslynBehavioralScalarBuilder.cs 44BBFE17B8F8BF7D0C71DB10F4EE7D1C8E28B6E07E9B3C5DE7710F9819E70299
RoslynBehavioralScalarControlFlowBuilder.cs 9546852D16C1EC203FE0F764638C4E05F9887ACC2C548D7712E94CFCB4BD052C
RoslynScalarEffectPreflight.cs BA1C4DED0D29DB55D007CB3957DED500747364FAB5D1C743FAB0BC476C1A1EB5
HostAuthorityTransportV1.cs 32FB4AD9C841A707BA0A629540DFE41C285E0818FEC126F89563A8F44E723B38
LocalProjectHost.cs 6BDEDAE1A94AC862BF297E4B0F21CD6B0EE531586439F1AD0E649DD71F326FA4
LocalPublicationScope.cs 00B6942D8816E009EFC4FB4295F98EC1F0B90EC049090A95C83B90647E662660
```

Выборочная проверка из корня HybridCPU Compilers. Проверка diff ограничена перечисленными файлами. Restore, build, тесты, runtime и qualification NotRun.

```powershell
git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateSsaBuilder.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs docs/roadmap/CWFunctionalGapPlan/README.md docs/roadmap/CWFunctionalGapPlan/matrix.md docs/roadmap/CWFunctionalGapPlan/00-capture-studio.md docs/roadmap/CWFunctionalGapPlan/01-identity-calls.md docs/roadmap/CWFunctionalGapPlan/02-control-memory.md docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md
git diff --check -- Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HostAuthorityTransportV1.cs Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/LocalProjectHost.cs Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/LocalPublicationScope.cs
```

Пауза по указанию пользователя. Обе команды git diff --check завершились с кодом 0. Повторный Get-FileHash подтвердил восемь SHA-256 выше. Независимая сверка Core и актуализация Ф01 прерваны, начать возобновление с них.

## C4 · FG-02/03 · общий scalar и packed lowering

Редактор Codex Core. Работа возобновлена, сверка C3 в Ф01 завершена. HEAD Core 9e18755ebe27a765fc617e70087c390db0d43884, HB 423a196752c1d815eee82f699834432d41c0ebb3, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373. В начале C4 целевые файлы Core чистые. Владение Core Frontend, общий формат BIR и внешние контракты прежние. HB, Studio и статус Host custody в C4 не менялись.

[Матрица C4](../CWFunctionalGapPlan/matrix.md#c4) · SourceReviewed. Входы — полностью восстановленный root и граф из захвата для Capture, Roslyn IOperation и CFG для scalar, отдельная pinned selection и layout для AnalyzePackedState. Для расширенного корня после отказа обычного preflight требуется Admitted с boundary, без direct fallback. Прежняя положительная проверка исходников не подтверждает построение BIR. Добавлены узкие обновления, логический составной сдвиг, условные шаблоны, локальные обновления в packed CFG. Публичный packed путь прослежен независимо от scalar admission. Следующий владелец Core Frontend, нужен подставляемый helper из одной Compilation и повторный отказ для всего графа при несовместимом direct-маршруте. Проверки исполнения в [TEST_TODO](../../TEST_TODO.md) · Synthetic/NotRun. Без restore, build, тестов, runtime, RTL или qualification.

SHA-256 C4 и команды из HybridCPU Compilers

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 2947E6AE654688B4E254461473B30D4EBC5380D2FBB56897CA63550A0704A9D0
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs 891D7F2C1031A40BB0396848521E0B3DA8218140FE130D9B3BC876ADC194D1F0
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateSsaBuilder.cs 6537429C70495969944BADB8AEBB8B96F03C03FD87F5B70B7661DE2892D9AB87
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 1BA8137B687A764912CD4377986BFA1673E009A54A4C61141D32D4B8B45193AF
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 4BE1DC3C83C7B1B201673EC6379E3E7B0AE5C57D854A87DB6638AF39F7ED8147
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs A6D1643E24D7BD29EDE73CB8DCCB649104CA8461E9D091781A56286299948331
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D65127B5D1AA5ECAF6EB092E0216666DA92614A879BFA6ABEF221C32E4646EBD
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs C1C3AE0E56A76BE15CBD771B28BDA3E82EEA6132329ED8E26DA36D0D9F079BA9
```

```powershell
git -C ../CircuitWeave-main diff --name-only -- src/CircuitWeave.Frontend.Roslyn 2>$null | ForEach-Object { "$_ $((Get-FileHash -LiteralPath "../CircuitWeave-main/$_" -Algorithm SHA256).Hash)" }
git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md
```

C4 · git diff --check завершился с кодом 0, только предупреждения LF/CRLF. Все восемь SHA-256 совпали при повторной сверке. Последующие правки RoslynIndependentBindingSourceVerifier.cs относятся к C5.

## C5 · FG-02/03 · статические вызовы

Редактор Codex Core. Ревизии Core 9e18755ebe27a765fc617e70087c390db0d43884, HB 423a196752c1d815eee82f699834432d41c0ebb3, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373. Поверх C4 изменены RoslynAdmission.cs, RoslynIndependentBindingSourceVerifier.cs и BehavioralScalarExpressionLowerer.cs. Общие контракты не менялись.

[Матрица C5](../CWFunctionalGapPlan/matrix.md#c5) · SourceReviewed. Вход — граф исходников одной Compilation и чистый статический helper с одним возвращаемым выражением. Прежние диагностики helper сохранены на случай позднего перехода к direct. Для расширенного допуска Capture требует проекцию полного корня. В статическом выражении допускается Select только для чистых булевых предикатов. Независимый обзор ветвей admission и verifier выполнен по исходникам. Проверки [TEST_TODO](../../TEST_TODO.md) Synthetic/NotRun. Следующий владелец Core Frontend, нужны последовательные локальные инициализации в изолированной области одного вызова. Ближайший результат — два вызова с разными аргументами без пересечения локальных SSA. Host custody, runtime и qualification не менялись.

Итоговые SHA-256 C4+C5, команды проверки те же, что в C4.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs C840DEBE88AD63E1FEEF726EB3A24F0ACF487F3033A892207A884C80ACBDA37F
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs 891D7F2C1031A40BB0396848521E0B3DA8218140FE130D9B3BC876ADC194D1F0
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateSsaBuilder.cs 6537429C70495969944BADB8AEBB8B96F03C03FD87F5B70B7661DE2892D9AB87
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 1BA8137B687A764912CD4377986BFA1673E009A54A4C61141D32D4B8B45193AF
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 4BE1DC3C83C7B1B201673EC6379E3E7B0AE5C57D854A87DB6638AF39F7ED8147
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs 233237019E88DE732A69C191C32207FC0D344649976F8F3FA02C820DFF0EBFEB
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs 013952FB4080C4E7C5DA23D0697312A318B69DECBD8AC29AC2658B1B1ED4F5E2
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D65127B5D1AA5ECAF6EB092E0216666DA92614A879BFA6ABEF221C32E4646EBD
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs C1C3AE0E56A76BE15CBD771B28BDA3E82EEA6132329ED8E26DA36D0D9F079BA9
```

C5 · git diff --check вернул 0, только предупреждения LF/CRLF. Повторная сверка подтвердила девять SHA-256. Restore, build и тесты не выполнялись.

## C6 · FG-02/03 · локальные значения статического метода

Редактор Codex Core. HEAD Core 9e18755ebe27a765fc617e70087c390db0d43884, HB 423a196752c1d815eee82f699834432d41c0ebb3, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373. Сохранены локальные C4/C5. Вход — полностью привязанный статический метод одной Compilation с последовательными объявлениями и единственным return. [Матрица C6](../CWFunctionalGapPlan/matrix.md#c6) · SourceReviewed. Анализ и независимая расширенная проверка используют SubstitutionBody. LowerOwnedCall сохраняет отдельную область на вызов. Схема BIR не менялась. Владелец следующего среза Core Frontend, требуется обновление локальной версии после вычисления RHS. Проверки в TEST_TODO · Synthetic/NotRun. Без сборки, restore, тестов и runtime.

SHA-256 C6, команды из HybridCPU Compilers

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs D893A4C0FE4154497997B8BF85FD4D64F209A254A963A6933553D1FC8F1D088A
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 712C8E212D84E054DBBD37502693CD58FC67AF0B635BE38F1E9889CC5EE244D7
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs 140A55536E21B2F08C09CBC2DC6BC5DC1CBD56D66B0D104E34B0A74A8B475C07
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs FA8E1AA17359A06874BEDECD81C76251E694DCE86FBA08DD7C50E25E2CD79012
```

```powershell
git -C ../CircuitWeave-main diff --name-only -- src/CircuitWeave.Frontend.Roslyn 2>$null | ForEach-Object { "$_ $((Get-FileHash -LiteralPath "../CircuitWeave-main/$_" -Algorithm SHA256).Hash)" }
git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md
```

C6 · git diff --check вернул 0, предупреждения только LF/CRLF. Четыре SHA-256 подтверждены повторно.

## C7 · FG-02/03 · обновления локальных значений

Редактор Codex Core. База Core 9e18755ebe27a765fc617e70087c390db0d43884 поверх локальных C4–C6. [Матрица C7](../CWFunctionalGapPlan/matrix.md#c7) · SourceReviewed. Вход — статический метод одной Compilation с ограниченным линейным блоком. SubstitutionBody и UpdateTarget связывают цель с ранее объявленным символом, LowerHelperUpdate заменяет SSA-значение после вычисления RHS. Collect обходит полный блок и проверяет его эффекты. Независимая сверка порядка SSA и допуска выполнена по коду. Общий BIR и межпроектные контракты прежние. Следующий владелец Core Frontend, нужны групповые объявления и проверка порядка инициализаторов в пределах бюджета. TEST_TODO Synthetic/NotRun. Без restore, build, тестов, runtime и qualification.

SHA-256 C7. Команды повторены из C6, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 311F3E0B4E429BCC60B0100584B53758787B18B74920C2557CE0ABEFEA9E06C1
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs F0F94E27779EE4501027D986708FAE7A194C10DF1FC9301F2535A6588E41B148
```

## C8 · FG-02/03 · групповые объявления

Редактор Codex Core. HEAD 9e18755ebe27a765fc617e70087c390db0d43884 поверх C4–C7. [Матрица C8](../CWFunctionalGapPlan/matrix.md#c8) · SourceReviewed. Вход — группа скалярных переменных с отдельными инициализаторами. SubstitutionBody считает каждую переменную и обновление, LowerOwnedCall связывает значения по порядку, LowerLocalUpdate используется также в линейном builder. Независимый обзор исходников выполнен. Следующий владелец Core Frontend, вход — объявление без initializer с первым отдельным присваиванием. Проверяемый результат — нет чтения до определения и синтетического нуля. Без изменений DTO и внешних контрактов. TEST_TODO Synthetic/NotRun. Сборка, restore, тесты, runtime и qualification не выполнялись.

Команды из C6, git diff --check вернул 0. SHA-256 C8

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs C6487C2F89D5DCAF27215BB0A4ACE5F60A2A6300B7371290AD1B32612574C492
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs DF2B3BAC028616AB7AB01F120A6820E1C16032EDCBF38474B461FDF4DD4383F9
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 6D25C0C491B6D27E0968A70BB64F3678B478C2D6C210BFEAF78263D95DEDCFEE
```

## C9 · FG-02/03 · первая запись и выбор значения

Редактор Codex Core. HEAD 9e18755ebe27a765fc617e70087c390db0d43884 поверх C4–C8. [Матрица C9](../CWFunctionalGapPlan/matrix.md#c9) · SourceReviewed. Вход — локальное объявление без initializer, отдельная запись или два чистых присваивания в if/else. DeclareLocal и LowerLocalUpdate разделяют объявление и значение. LowerLocalChoice строит Select относительно неизменённого входа. Независимая сверка исходников выполнена для обоих случаев. Схема BIR не менялась. Владелец следующего среза Core Frontend, вход — if без else при наличии старой версии. Проверяемый результат — сохранение прежнего значения на ложном пути. TEST_TODO Synthetic/NotRun. Без restore, build, тестов, runtime и qualification.

Команды из C6, git diff --check вернул 0. SHA-256 C9

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 8EBE8192FBC09C2936E035569DE5904F849EFC1306763ACAC85628E6AE8CF357
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs E70ADF65407A5DA5795B39485B97364DC986CE184C1863AC5A996BC808DBBC0E
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 2825B49CCE532C64044C458EEA6D85C084A68EC417DC68F34BB7D59D641DE15A
```

## C10 · FG-02/03 · условные последовательности

Редактор Codex Core. HEAD 9e18755ebe27a765fc617e70087c390db0d43884 поверх C4–C9. [Матрица C10](../CWFunctionalGapPlan/matrix.md#c10) · SourceReviewed. Вход — if с обновлениями объявленных скаляров и необязательным else. TryLocalChoice и LowerLocalChoice изолируют версии ветвей. При отсутствии значения на выходе одной ветви подстановка отклоняется. Независимая сверка исходников выполнена. Повторно проверен расход бюджета в SubstitutionBody по выражению 1 + yes.Length + no.Length. Внешние контракты не менялись. Владелец следующего среза Core Frontend, вход — вложенный if с ограничением глубины. Ближайший результат — слияние внутреннего значения до внешнего выбора. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

Команды из C6, git diff --check вернул 0. SHA-256 C10

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 65C87EAEACD39682DAA6D8CC7727AC936C699366EF9E0CA6BE0C7C17EB3FD7BA
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs D16F03C88B75717A0E0BBF74A679157FDEE054E1D1ACB4FDE6E7F04EA03F05DA
```

## C11 · FG-02/03 · вложенные условные обновления

Редактор Codex Core. HEAD 9e18755ebe27a765fc617e70087c390db0d43884 поверх C4–C10. [Матрица C11](../CWFunctionalGapPlan/matrix.md#c11) · SourceReviewed. Вход — вложенный if или else if в линейном builder и подставляемом статическом методе. PlanChoice ограничивает глубину и общий расход шагов. LowerLocalChoice применяет дочернее слияние в области текущей ветви до последующих обновлений. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — объявление временной переменной внутри ветви. Проверяемый результат — временный символ доступен дочернему выбору и не попадает во внешнее слияние. Внешние контракты прежние. TEST_TODO Synthetic/NotRun. Без restore, build, тестов, runtime и qualification.

Команды из C6, git diff --check вернул 0. SHA-256 C11

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 46B9C7710D3EAC2527D86D0B134832510D6DE14530F937DEFB716C2C2FE4969A
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs E5F4D50E16C376F957A6D3B1457D5B9B763EFF3687EF813D8E111F1D90FE2DC6
```

## C12 · FG-02/03 · локальные переменные ветвей

Редактор Codex Core. HEAD 9e18755ebe27a765fc617e70087c390db0d43884 поверх C4–C11. [Матрица C12](../CWFunctionalGapPlan/matrix.md#c12) · SourceReviewed. Вход — группа объявлений в ветви с обновлением внешнего символа. DeclareGroup проверяет владельца и initializer, PlanChoice исключает частные символы из внешнего слияния, LowerLocalChoice изолирует таблицы объявлений и версий. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — обе ветви с непосредственным return. Ближайший результат — типизированный Select возвращаемого значения без временной переменной. DTO прежние. TEST_TODO Synthetic/NotRun. Без restore, build, тестов, runtime и qualification.

Команды из C6, git diff --check вернул 0. SHA-256 C12

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 03F7E9C2671E55A3A067C2D89BE3BA244044FA95061B03CD7976D51FF07495ED
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 67DE1FE11079B800A3921E5EF5D928108E597AD805F23FA79B16748F02CBAAF4
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs AA69201197A9CB8B452D59D38758F37676373AC47DF66515594436016E773120
```

## C13 · FG-02/03 · условные возвраты

Редактор Codex Core. HEAD 9e18755ebe27a765fc617e70087c390db0d43884 поверх C4–C12. [Матрица C13](../CWFunctionalGapPlan/matrix.md#c13) · SourceReviewed. Вход — завершающий if/else с чистыми выражениями точного типа на всех путях. PlanReturn и LowerReturnChoice связаны с линейным builder и подстановкой. Проверка типов сосредоточена в SubstitutionBody, прежний ResultOf удалён. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — ранние выходы с завершающим return. Ближайший результат — сохранение приоритета первого условия. Без изменения контракта BIR. TEST_TODO Synthetic/NotRun. Без restore, build, тестов, runtime и qualification.

Команды из C6, git diff --check вернул 0. SHA-256 C13

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 724470CB7B82DF17FAADF6F2CE59FEFA570761DCBDBA1C36827BBCD2A66263F5
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 8A5F4ED0B15EC31169EE096DE912C513495F618623F2316B2BC4B8256BBF6B35
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 33705BF5E6A9A0BF5F05854912F573FCABF428BE0D2368272578CCFD8F677F4F
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs FDE875025816354C90C90D0C02AAD4575BE2F09702CE3E7E4E3411E39BE0BD62
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs 47D04B568944DA18F0C2235F74FE09C3909426EA8997E74AC79B23C898501904
```

## C14 · FG-02/03 · последовательные ранние возвраты

Редактор Codex Core. HEAD d760d1fab1049bdec3bc8fa810f8c3e6f567ea87. Целевые файлы при входе чистые. [Матрица C14](../CWFunctionalGapPlan/matrix.md#c14) · SourceReviewed. Вход — до четырёх последовательных if с return и обязательным завершающим результатом. PlanGuardSequence проверяет весь остаток блока. LowerReturnChoice сохраняет приоритет первого истинного условия. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — обновление локальной версии между ранними выходами. Ближайший результат — ранее выбранный результат сохраняет старую версию. Без изменения контракта BIR. TEST_TODO Synthetic/NotRun. Без restore, build, тестов, runtime и qualification.

SHA-256 C14 и команды из HybridCPU Compilers. git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 03B75A2FD5D437556193E28FF9C86F43A5BB599E9BF1B50C59F57385031DC6C8
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 76DBC23116B41968B3741398638C19EE17B86BED118CB4879E0912966E6D10C9
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs AD3005C773F37134B2FC12F972A922F3217071841C7F42CCC64904B520B00BD0
```
```powershell
git -C ../CircuitWeave-main diff --name-only -- src/CircuitWeave.Frontend.Roslyn 2>$null | ForEach-Object { "$_ $((Get-FileHash -LiteralPath "../CircuitWeave-main/$_" -Algorithm SHA256).Hash)" }
git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md
```

## C15 · FG-02/03 · обновления между ранними выходами

Редактор Codex Core. HEAD d760d1fab1049bdec3bc8fa810f8c3e6f567ea87 поверх C14. [Матрица C15](../CWFunctionalGapPlan/matrix.md#c15) · SourceReviewed. Вход — локальные шаги между ранними выходами. PlanGuardSequence учитывает шаги ложного пути, ForkAndApply отделяет SSA-версии. Независимый обзор исходников выполнен. Сверена граница маршрутов. Behavioral preflight рассматривает if через requireBehavioralCfg, для helper применяется AnalyzeCore. В direct прежний TryGetEarlyReturnGuardSequence строже. Сквозной допуск не доказан. Владелец следующего среза Core Frontend, вход — локальные шаги перед return внутри истинной ветви. Ближайший результат — изолированный расчёт возвращаемого значения. BIR без изменения схемы. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

Команды из C14, git diff --check вернул 0. SHA-256 C15

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 9F2202B413974B34E0F7F0CCC94BA846364B4F22B4D254B835B497165E9ECBA6
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs B161AF5E157752C6FA6D3BBEE5B7487D6A5083D2486C4B459C98E5573FD964B2
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 6591AB6628C872C65FB18B92BC1889012489190B6F48687CB38CD762F4D9EE37
```

## C16 · FG-02/03 · подготовка результата внутри ветви

Редактор Codex Core. HEAD d760d1fab1049bdec3bc8fa810f8c3e6f567ea87 поверх C14–C15. [Матрица C16](../CWFunctionalGapPlan/matrix.md#c16) · SourceReviewed. Вход — блок с локальными операторами перед return. PlanSteps и ReturnTree.Prefix изолируют подготовку от продолжения OnFalse. Независимый обзор исходников выполнен. В RoslynAdmission специализированные TryGetDirectIfReturnTree и TryGetEarlyReturnGuardSequence находятся внутри !useBehavioral. Общий behavioral путь вызывает BuildPureAssignmentCfgCore. Подтверждена связь с подстановкой и линейным builder, сквозной допуск произвольного корня не установлен. Владелец следующего среза Core Frontend, вход — ранний возврат внутри возвращающего блока. Ближайший результат — ограниченное дерево приоритетов с независимыми версиями. BIR без изменения схемы. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

Команды из C14, git diff --check вернул 0. SHA-256 C16

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs AC87FAC5E2AEB7AAD1AAFEBF981FB53887A366EF10520994F34AAB6D6252DA77
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs F9115050AED689FCF7DACA09C2C22465B4E3E65E8A570EEF234350A07261D8D8
```

## C17 · FG-02/03 · вложенные ранние выходы

Редактор Codex Core. HEAD a0281916ad7624be744fff395c7976a00b71f4a1. Целевой файл при входе чистый. [Матрица C17](../CWFunctionalGapPlan/matrix.md#c17) · SourceReviewed. Вход — возвращающий блок с собственными проверками и конечным результатом. PlanSuffix и PlanReturn разделяют бюджеты дерева, глубина учитывается по пути. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — частичный выход и общее продолжение. Ближайший результат — сохранение обновлённой версии только на продолжающемся пути. Без изменений BIR и внешних контрактов. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

SHA-256 C17. Команды из C14, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 7E2F0FBD67369EC48F4801BADEB1BB8B04D40939B9A35AF0122D6AFC736A7DE1
```

## C18 · FG-02/03 · возврат из одной ветви

Редактор Codex Core. HEAD a0281916ad7624be744fff395c7976a00b71f4a1 поверх C17. [Матрица C18](../CWFunctionalGapPlan/matrix.md#c18) · SourceReviewed. Вход — if/else с полным возвратом одной ветви и локальными операторами второй. PlanSuffix ставит продолжение на нужную сторону Select. ForkAndApply удаляет локальные символы ветви до применения AfterBranch. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — вложенный частичный возврат. Ближайший результат — разделение выходов и продолжающихся путей с корректным внешним слиянием. BIR и внешние контракты прежние. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

SHA-256 C18. Команды из C14, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs AD22CD9EAA962B19AB7BCED2855739E516CE8AA1B4A1ADF48024B84607F2F404
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 1B4F1414313B3C52BDD8DA0E7595D0963708D87C542795240F6763566430EF22
```

## C19 · FG-02/03 · частичные выходы и общее продолжение

Редактор Codex Core. HEAD a0281916ad7624be744fff395c7976a00b71f4a1 поверх C17–C18. [Матрица C19](../CWFunctionalGapPlan/matrix.md#c19) · SourceReviewed. Вход — две продолжающиеся ветви и до одной внутренней проверки с возвратом в каждой. PlanPartialArm отделяет ранний результат от последующих локальных обновлений. PartialJoin объединяет версии для одной проекции общего продолжения. Независимая сверка исходников выполнена. Следующий владелец Core Frontend, вход — несколько ранних проверок одной ветви. Ближайший результат — сохранение приоритета при единой проекции продолжения. BIR и внешние контракты прежние. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

SHA-256 C19. Команды из C14, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 5B80FD1DA8D2FEC103973B1EAD4031E7975690CD2C604B6B5D1B6DCBB905C8BB
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs B8BA9C108E49F3C276F579CB13EF8BF4A1516A006BBF4575062AF12B801D78E5
```

## C20 · FG-02/03 · последовательные выходы ветвей

Редактор Codex Core. HEAD при входе a0281916ad7624be744fff395c7976a00b71f4a1 с локальными C17–C19. После обновления HEAD до c91399719e9e4a9bfc0a264af6e7a371bd995183 повторно сверены два файла C20. [Матрица C20](../CWFunctionalGapPlan/matrix.md#c20) · SourceReviewed. Вход — несколько внутренних if без else. PlanPartialArm группирует шаги по выходам, Resume сохраняет приоритет, общая часть проецируется один раз. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — внутренний if/else с одной продолжающейся ветвью. Ближайший результат — сохранение обновлений в обоих порядках ветвей. Внешние контракты прежние. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

SHA-256 C20. Команды из C14, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs A869811A308C94EEF1C322FBAF6166BFCB1B327C40E3FAABA6EF609D57E8EC61
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs C303E1FC8BCDE22311CC4129735CE2CE9A539DBDBED7EACB263A952B51AE2C0D
```

## C21 · FG-02/03 · вложенный if/else с частичным выходом

Редактор Codex Core. HEAD c91399719e9e4a9bfc0a264af6e7a371bd995183 поверх C20. [Матрица C21](../CWFunctionalGapPlan/matrix.md#c21) · SourceReviewed. Вход — внутренний if/else с одной полностью возвращающей стороной. HasReturnTail отличает частичные выходы, PlanContinuingArm проверяет противоположную сторону, Resume сохраняет порядок операндов. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — полный возврат внешней ветви и частичный внутренний выход другой. Ближайший результат — сохранение обоих результатов и отдельного пути продолжения. Внешние контракты прежние. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

SHA-256 C21. Команды из C14, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 636C25459AD53FB492694E1E51E21E171FF31A9AF0C972345B7CE00D40B8AE2D
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 317468896CE70B047D324012FD0A5D1DC89399B46574652B09BEE9913CC3E11C
```

## C22 · FG-02/03 · полный и частичный выходы

Редактор Codex Core. HEAD c91399719e9e4a9bfc0a264af6e7a371bd995183 поверх C20–C21. [Матрица C22](../CWFunctionalGapPlan/matrix.md#c22) · SourceReviewed. Вход — полный возврат одной внешней стороны и ранние выходы другой. PlanSuffix принимает PartialArm, Visit передаёт внешние символы в VisitBody и применяет Resume. Независимый обзор исходников выполнен. Владелец следующего среза Core Frontend, вход — цепочка else if с частичными выходами. Ближайший результат — сохранение приоритета и обновлений конечной ветви. BIR и внешние контракты прежние. TEST_TODO Synthetic/NotRun, без restore, build, тестов, runtime и qualification.

SHA-256 C22. Команды из C14, git diff --check вернул 0.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 7643F90277C1673924B76DF35F8DFA42F5BD7C5434DDBD61F8966615275EA0CC
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 08AADFB8CF39E14FC008EA48B89251134EDD90C540F7379E253A8A7E2F89CF80
```

## C23 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 1933fc38eb8bb2ed1e37974bedca3065d9487fdf. До правок C23 git status в Behavioral был пуст. Два изменённых исходника C23 находятся в рабочем дереве. [Матрица](../CWFunctionalGapPlan/matrix.md#c23). PlanPartialArm и LowerReturnChoice принимают цепочки чистых скалярных условий с ранними возвратами. Независимый source review подтвердил порядок Resume и изоляцию Project. Безопасность вычисления вложенных условий до Select зависит от Total. Следующий вход Core — внутреннее слияние двух продолжающихся сторон. Контракты HB/Studio без изменений. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 по команде C14.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 1E7FAAF6E65C22A92DFBEA4CA62A5789E08F40127F16A43059B79BA2BB4D4B0C
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs FCD1656B051EE87FE011894724C384C4E9D94242EA3A42827070ABD07CE52838
```

## C24 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 1933fc38eb8bb2ed1e37974bedca3065d9487fdf + рабочие правки C23. [Матрица](../CWFunctionalGapPlan/matrix.md#c24). Вход — вложенный if с двумя продолжающимися сторонами. PlanPartialArm строит NestedJoin, Merge объединяет версии локальных переменных, Resume восстанавливает приоритет ранних возвратов. Независимый source review без замечаний. Следующий вход Core — скалярный switch с константами и discard в локальном вычислении. Контракты HB/Studio без изменений. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 по команде C14.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 8A22AF15F0A1D6D2EA79DECF39D712035C0C9628235AE4DDE7D498B5061CD9A0
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 8391ADDF8CD4BF032E1F377E940628DA4A0FC88984200FC87139F861DEB56FF8
```

## C25 · FG-02/03 · Core Frontend

Редактор Codex Core · начало 1933fc38 + C23/C24, актуальный HEAD 142de2ed45e181c841cddc1c5acf6b4b24d1bbef уже содержит C23/C24. [Матрица](../CWFunctionalGapPlan/matrix.md#c25). Вход — чистый scalar switch с финальным discard в подставляемом helper. SupportsScalarSwitch и LowerSwitch используют общий профиль образцов, RoslynScalarEffectPreflight обходит значения и guards. Независимый source review проверил RequiresDirectLowering и путь verifier. Следующий вход Core — корневое локальное switch-выражение с проверкой канонической boundary. Контракты HB/Studio без изменений. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 по команде C14.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs D8347F2880D032F3AB7B65F0A306D75136B33858A8A2BC20AD0EC5F11A582E8F
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 3FC220C1C25554DA4A32A97524097D7237F34ABDD757513C29B8D8485239D9D6
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs 0E37E48E305247136A67DFB294B0D7C36C32A1681E3C3B8493E2FF72994FD194
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 0FCAE0B1B6AB1CEEC390D694A32F3396D4EE8DDD5C25D4FD54605E3BA027A9FC
```

## C26 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 142de2ed45e181c841cddc1c5acf6b4b24d1bbef + C25. [Матрица](../CWFunctionalGapPlan/matrix.md#c26). Вход — локальный switch в корне. BuildLocalSwitchBoundary создаёт проверенную скалярную проекцию, ScalarExportSymbol согласует идентификатор при Local replay и экспорте. После независимой сверки исключён лишний legacy preflight корня в verifier, полная проверка AnalyzeOwnedBody обязательна. Следующий вход Core — составной return со switch. Без изменения схемы и HB/Studio. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 изменённых в C26 файлов по команде C14.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 1B807F5C142CCCB2DA80FFC283A3DC12BB311F6E96205219F362ED278FACC720
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs B327913FAFC798278C9FA44BCBB14B877BBFE934BB2E5ED115486D719287F7AE
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs 70BC6231DF77449CEAF153B3DAF442BB1B61E735AB4B8C0B2C13A5AF5FC41611
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs 6F1AABF942FFFDE8B3A80DF21300B361620FA3E51BB5DA7D1D8DE48DE578A957
```

## C27 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 8e4c6737f7656dc189ab65daa2a1b28aaf03d41c. На входе параллельные записи TEST_TODO сохранены. [Матрица](../CWFunctionalGapPlan/matrix.md#c27). Вход — составные return и тела после =>. RequiresSourceSwitch отделяет одиночный direct switch. BuildSourceSwitchBoundary использует C26. Независимый verifier берёт BlockBody или ExpressionBody вместе с implicit return для корня и helper, в том числе без switch. Оба передаются как блоки, см. также BoundedRoslynHardwareFrontend. Следующий вход Core — switch statement с локальными обновлениями и break. Без изменения схемы и HB/Studio. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 изменённых исходников по команде C14.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 68297B03EC6C92BB2851DBE05DA78F4A6786C332545771072F27F143ED3A4CFE
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 75DA19E6114300FC580EFC57B0A9D50156683EA29E5218DD882F6EF567363251
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs FE615A5EBB6D7193EAF11F87B5E629986342DAADC8D51816F2CEDC6AF29EB8EB
src/CircuitWeave.Frontend.Roslyn/RoslynIndependentBindingSourceVerifier.cs 5A7E4B45E53706BD11232722208AFDA19AABE55FB359E98A73D49F2D7AE438FE
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 2AC8854C07953D1CDB16F9360439A8DDDC0D42D11C255092BB2F6868CFB11C94
```

### C27 · уточнение входного блока

Редактор Codex Core · 8fa4030203ef03c515332b12c3cf5b0514732f6f. При сверке возник вопрос о типе ExpressionBody. Команда PowerShell `[Microsoft.CodeAnalysis.Operations.IMethodBodyBaseOperation].GetProperty('ExpressionBody').PropertyType.FullName` показала Microsoft.CodeAnalysis.Operations.IBlockOperation в загруженной Microsoft.CodeAnalysis 5.9.0.0. В Ф02 уточнено различие входного блока и результата SubstitutionBody. Это проверка метаданных окружения, без запуска компилятора проекта. Проверка конкретных Roslyn-деревьев остаётся в TEST_TODO.

## C28 · FG-02/03 · Core Frontend

Редактор Codex Core · начало 8fa4030203ef03c515332b12c3cf5b0514732f6f, исходники вошли в 98bc7b821f426518e7f370adf5e2620e8f856666. Сохранены уточнение C27 и параллельные записи TEST_TODO. [Матрица](../CWFunctionalGapPlan/matrix.md#c28). Вход — секции switch с обновлением нескольких локальных переменных. SwitchSections проверяет метки и break, PlanSwitch ограничивает ветви, LowerLocalSwitch сливает версии. Независимая сверка исходников без замечаний. Следующий вход Core — смешанные секции return и break. Схема и HB/Studio без изменений. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check 8fa4030 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 по команде C14 с базой 8fa4030.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 1BDFE3CD726967A4C02FE79E5F09A9A2DEC786FD73ECBE5761305155855DD745
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs A3C2863AAA01F21AF8B247D9213CFA4E4D690B127DD91A22B8FC9A2FE7AABA19
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs B075DAE52035AEFC831DE42161BB0D69C481839B52118CD2062B00CF7C110350
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs 674805D3BA365616D19D2C8D72CC41DB6C54208F3F73E012D4E33E822F3B79B5
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 7FD38E3BB2C7E9ECBBDE16AF1E234E67C9B369F3C0956DB6F73AD06ED50A8114
```

## C29 · FG-02/03 · Core Frontend

Редактор Codex Core · начало 98bc7b8 с документами C28, база проверки e020bf8f1a491a74d5d1567ecfd6450617fe4d8d. Параллельные записи TEST_TODO сохранены. [Матрица](../CWFunctionalGapPlan/matrix.md#c29). Вход — switch с выходами return и break. PlanSuffix и PlanReturn ограничивают дерево, LowerLocalSwitch разделяет результаты и продолжающиеся пути. Независимая сверка исходников без замечаний. Следующий вход Core — условный return внутри секции до break. Схема и HB/Studio без изменений. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check e020bf8 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 по команде C14 с базой e020bf8.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 2856CB6218F1FE9BD9AAE6092218BA8434757BC336799015552B1E30DAC846AE
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 069264CFE3AF55E2DD881CEDE196405D6310086DE5779C555AC16393E2270D34
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 813868BF13B49B43E78FFCF69229CFDF692315796E29A2FCE9E1D26593B25AAB
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs BAC69B4F8DD43C59AF624110A4C14E767A2889395EF1EDF20B46914F3DA7103C
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 963C0880E6BCAB017103DB4E147098C9C01E7953216A0A812D74CDF4909073B2
```

## C30 · FG-02/03 · Core Frontend

Редактор Codex Core · e020bf8f1a491a74d5d1567ecfd6450617fe4d8d + рабочие правки C29. [Матрица](../CWFunctionalGapPlan/matrix.md#c30). Вход — условные возвраты перед break и return в секциях switch. PlanPartialStatements переиспользует план ветвей. LoweredArm сохраняет версии секции, SectionResult разделяет её выходы и продолжение. Следующий вход Core — реляционные метки case с чистым when и приоритетом первой подходящей секции. Схема и HB/Studio без изменений. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check e020bf8 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 изменённых в C30 файлов по команде C14 с базой e020bf8.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 2F467984017A7A7FAD688B0DB073B63947F4EB6D12F54C141C60AEDC6BF2626B
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs A8CCEB48A76821F95C8567FCC5CED839476A6C20D98CF90CBD9B48B364390311
```

## C31 · FG-02/03 · Core Frontend

Редактор Codex Core · начало e020bf8f1a491a74d5d1567ecfd6450617fe4d8d с правками C29–30. Первые изменения C31 вошли в a3aebbef1751970cd441c1d311dfb73cee140bc1, затем расширен default. Параллельные записи TEST_TODO сохранены. [Матрица](../CWFunctionalGapPlan/matrix.md#c31). Вход — пересекающиеся метки case с when и общим default. SupportsGuardedPattern, LowerGuardedPattern и SwitchSections согласуют проверку и выбор секции. Следующий вход Core — условный break до конца секции. Без изменения схемы и HB/Studio. SourceReviewed, без restore, сборки, тестов, Integrated, runtime и qualification.

`git -C ../CircuitWeave-main diff --check e020bf8 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 трёх файлов C31 по команде C14 с базой e020bf8.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs E45B44716F015968CA58ACAFEDFA59ED2A94686962D29EFB914461C59B06EAF9
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs A5DCD6B0C24CBECE52BEDDD44E2E643032D638159D9C74F50CFB20E08B97691D
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 6FAE331FCED83984B6415DFB2B7AC95D194E1F4AEEDA1B734584D247F5B3E2CD
```

## C32 · FG-02/03 · Core Frontend

Редактор Codex Core · начало a3aebbe с рабочими правками C31, база C32 73de4af608c9ea47f264d3a3fe93424d474b9fdd. [Матрица](../CWFunctionalGapPlan/matrix.md#c32). Вход — секция с условным break к ExitLabel текущего switch. PlanSwitch ограничивает ранние выходы и сохраняет область секции. LowerLocalSwitch выбирает версии внешних локальных переменных на состоявшемся break, а Resolve сохраняет порядок return и break. Следующий вход Core — вложенный условный break с путями, которые сходятся внутри секции. Ближайший результат — план слияния продолжающихся путей и версий на выходах без дублирования общего хвоста. SourceReviewed. Проверки исполнения в TEST_TODO имеют статус Synthetic/NotRun.

`git -C ../CircuitWeave-main diff --check 73de4af -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников C32.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs C98007673119F57B9316D85116175283D03B26E6A296193603EBAB864476C095
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs C017C0F68A9950DFBA3DF5E9146A4B7BD60688E041F667CFB8D8AF79ADF377A4
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 2120775794F99F05D2259EE6FEB6088EA6BFA4FD7DA1B62691EF217E75BA9D78
```

## C33 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 73de4af608c9ea47f264d3a3fe93424d474b9fdd + C32 рабочие правки. Planner OwnedScalarExpressions, LowerLocalSwitch и RoslynScalarEffectPreflight согласованы по вложенным условным выходам текущего switch. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c33). Субагенты проверили исходники, включая SSA, точный ExitLabel и приоритет ранних возвратов. Изменения условий достижения могут менять канонические байты C32, проверка replay в TEST_TODO. Следующий владелец Core Frontend, вход — switch-секции с вложенным return/break и завершением обоих плеч без явного последнего оператора секции, ближайший результат — полный выход без фиктивного хвоста и отдельные versions только для продолжающихся путей.

`git -C ../CircuitWeave-main diff --check 73de4af -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников C33 (включают предыдущий рабочий diff C32).

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 26217B6FB6F53B218621642EE55A59510696B34D3B6107BFE6AD1A9356915D08
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs F3C3E7A66F02DFC872952A4F58ECEB22EA85B2A84ED334FE01363F8C48270028
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D68FB1460E6D7549E4D0531DBB2CA71BF411EB0A6F5FAD1C1FB5C44642B88F45
```

## C34 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 73de4af608c9ea47f264d3a3fe93424d474b9fdd + C32/C33 рабочие правки. SwitchSections принимает завершающий if с обоими break текущего ExitLabel. PlanSectionSequence и LowerBody используют CanContinue для закрытых вложенных ветвей, сохраняя реальные снимки. [Матрица](../CWFunctionalGapPlan/matrix.md#c34). Независимая сверка исходников подтвердила preflight registration, первую запись и прежний маршрут C33 в scope source review. Следующий владелец Core Frontend, вход — терминальный if со смешанными return/break, ближайший результат — разделение результата return и продолжающегося снимка break в рекурсивном плане. SourceReviewed, Synthetic/NotRun.

`git -C ../CircuitWeave-main diff --check 73de4af -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников (рабочий комплект C32–C34).

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 79F77076EF1B327656B09730CAE1AFBBBFB0C9123102A68D4C297CDBAAE3ADEF
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 313258DA35287AC1372F8DBCD6886C534B78634D76073E7E0A6808E8E9D9C45C
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D68FB1460E6D7549E4D0531DBB2CA71BF411EB0A6F5FAD1C1FB5C44642B88F45
```

## C35 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 73de4af608c9ea47f264d3a3fe93424d474b9fdd + C32–C34 рабочие правки. SectionBody.ReturnedValue, CanContinue и HasBreak разделяют выходы, EndsInSectionExit/EndsInSectionReturn распознают терминальный if. LowerBody.Resolve допускает полностью возвращающуюся секцию без общего хвоста и сливает версии по реальным break. Независимая сверка исходников подтвердила приоритет, exact ExitLabel, проверки вида результата и отсутствие SSA-снимка return. [Матрица](../CWFunctionalGapPlan/matrix.md#c35). SourceReviewed, Synthetic/NotRun. Следующий владелец Core Frontend, вход — самостоятельный лексический блок внутри секции с условным выходом, ближайший результат — сохранение частных объявлений, внешних версий и одного общего хвоста без повторного планирования.

`git -C ../CircuitWeave-main diff --check 73de4af -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников (рабочий комплект C32–C35).

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs E29EE3A9C7DDCAC6DB5C456F75F95D78ED203E5E19C2FC3DABF0AA6AA0FBFC23
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 7E43372EAC3FBE8A0D5060AB7E0FCF29830C94E91814164CE260DCB596ACC3E6
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D68FB1460E6D7549E4D0531DBB2CA71BF411EB0A6F5FAD1C1FB5C44642B88F45
```

## C36 · FG-02/03 · Core Frontend

Редактор Codex Core · начало 73de4af608c9ea47f264d3a3fe93424d474b9fdd + C32–35, актуальный HEAD b7bf4e378518d23b2b1dbcf05cd4dd3e721c0f50 содержит часть C36. ScopedSectionPoint планирует самостоятельный лексический блок с отдельной областью. LowerBody проецирует внешние ILocalSymbol и сохраняет реальные выходы. RegisterConditionalSwitchBreaks обходит блок с проверкой цели. Субагенты реализовали участки и сверили исходники. [Матрица](../CWFunctionalGapPlan/matrix.md#c36). SourceReviewed, Synthetic/NotRun. Следующий владелец Core Frontend, вход — вложенный switch с частичными return перед общим продолжением внешней секции. Ближайший результат — сохранение разных ExitLabel и объединение только путей продолжения без повторного понижения хвоста.

`git -C ../CircuitWeave-main diff --check 73de4af -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 трёх исходников C36.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 59126025FDEE1820A4CDEEBAD4AD04074F94998822196DDB2BB991493E59F0A8
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs CB59D7EF71AA5A7A7BB58271873F0DC8582FA2E9F97651CC3ADCAA8700F91A9D
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 2D59FDA5755A8F8D743BD4912DA6FCE2F4BC93105FBCCCE30A8CCB348ACC35DC
```

## C37 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 47d8713c73605cf9835ac5b53d50d87524da8540. На входе рабочая запись C36 handoff сохранена. NestedSwitchPoint разделяет внутренние и внешние ExitLabel, собственные break внутреннего switch расходуются в его SSA join. LowerBody формирует его условие продолжения по упорядоченным меткам, включая shared default и ранние return до break. Planner использует общие бюджеты и допускает вложенное расположение в условии и блоке. [Матрица](../CWFunctionalGapPlan/matrix.md#c37). Независимая source review завершена. SourceReviewed, Synthetic/NotRun. Следующий владелец Core Frontend, вход — switch с локальным ходом, требующим полноценного условного перехода внутри общего скалярного CFG (вложенный return-switch в if вне switch-секции). Ближайший результат — распространить план продолжения на общий if и сохранить один хвост и SSA.

`git -C ../CircuitWeave-main diff --check 47d8713 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 изменённых исходников C37.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 791A71E057E92F97C758BA8CF0C4F071B4555C2C3CE0DAB86297081736D9A9AF
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs E666A14E43AFB33F5ED515EB548674267C7C2BC6B89158A19E84EFB22E6F1959
```

## C38 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 47d8713c73605cf9835ac5b53d50d87524da8540 + C37 рабочие правки. PartialSwitch расширяет общий PartialArm внутри обычного if. PrepareNestedSwitch совместно обслуживает C37/C38, использует реальные return и SSA продолжения, вычисляет gate по запросу. Субагенты реализовали участки и независимо сверили исходники. [Матрица](../CWFunctionalGapPlan/matrix.md#c38). SourceReviewed, Synthetic/NotRun. Независимый следующий пул Core Memory SSA C39 выполняется отдельно, вход — доказательство границ индекса через unchecked int Add/Sub и составные присваивания.

`git -C ../CircuitWeave-main diff --check 47d8713 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников (C37–C38).

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs A21D6BE74ED1D62568D5EA5E8D966FA3344EBDB238FDD52D4BECE8EB2AA0263E
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs AB30A8D824EE3AC2E13CB66F2ABD29E77B36A7F7F97D46B37A128C631F60F5AA
```

## C39 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 47d8713c73605cf9835ac5b53d50d87524da8540 + независимые рабочие правки C37–C38. LocalIndexMasks/ArithmeticMask консервативно переносят возможные биты при unchecked Int32 Add/Sub и +=/-=, включая перенос и заём по 32 битам. PureIndexValue ограничивает вычисление после обхода чистыми значениями. Прямой ref/out аргумент инвалидирует локальный факт также после обхода всех аргументов вызова. Потребитель bounds остаётся существующим RoslynMemoryAccessAnalysis. Субагенты реализовали и независимо сверили алгоритм. [Матрица](../CWFunctionalGapPlan/matrix.md#c39). SourceReviewed, Synthetic/NotRun. Следующий владелец Core Memory SSA, вход — bounds для числового сдвига и безопасного индексного преобразования, ближайший результат — доказательство границ при bounded masked shift с корректной signedness и modulo counts.

`git -C ../CircuitWeave-main diff --check 47d8713 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 изменённого исходника C39.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs AD99ECF09121FAA2CC61E539B91D0F9E9D5ADC3505276345BC575BED857C5887
```

## C40 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 47d8713c73605cf9835ac5b53d50d87524da8540 + C37–C39. LocalIndexMasks/ShiftMask поддерживают unchecked Int32 сдвиги <<, >>, >>> и identity compound с чистым RHS. Возможные младшие пять битов счётчика перечисляются консервативно, знаковый сдвиг учитывает bit31, логический заполняет нулями. Безопасные implicit small integral promotions дают верхние маски для byte/ushort/char. PureIndexValue допускает в прямом индексе чистые константные подвыражения. [Матрица](../CWFunctionalGapPlan/matrix.md#c40). SourceReviewed, Synthetic/NotRun. Следующий владелец Core Memory SSA, вход — доказательство границ после точных числовых преобразований и обновлений других ширин, ближайший результат — консервативные маски для unsigned/узких storage без изменения consumer contract.

`git -C ../CircuitWeave-main diff --check 47d8713 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходника (C39–C40).

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 55C9BC643277539670FC95BFE87CC1CE88A8A00F2AD525DC52A81540C7B88B20
```

## C41 · FG-02/03 · Core Frontend

Редактор Codex Core · та же базовая ревизия с независимым C40. PartialScope в общем PartialArm планирует лексический блок внутри обычной ветви. Arm переносит только ранее объявленные символы и объединяет ранние выходы и gate по исходному порядку. Субагенты реализовали участки и независимо сверили исходники C40/C41. [Матрица](../CWFunctionalGapPlan/matrix.md#c41). SourceReviewed, Synthetic/NotRun. Следующий владелец Core Frontend, вход — самостоятельный блок в полном возвращающем пути и в обычном локальном условии без раннего возврата. Ближайший результат — полная рекурсивная проекция блока с сохранением scope и одним продолжением.

`git -C ../CircuitWeave-main diff --check 47d8713 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников (C37–C41).

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 4957B02EE85166291750E9AE4EA03CC841BEF374B21258B2C93E01CCF555CC04
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs C7BB9063891757A5F637F6ED47F39D94E7F5DD03AE41A557D9621ED53FD7AF12
```

## C43 · FG-02/03 · Core Frontend

Редактор Codex Core · начало 47d8713 с рабочим C41, текущая база 5a006f8. Вход — самостоятельный скалярный блок в локальном вычислении или полный вложенный return. PlanLocalScope и LocalStep.Scope сохраняют лексическую область, ScopedReturn передаёт возвращаемое значение после префикса, LowerLocalScope подключён к scalar builder и helper. Независимая сверка исходников подтвердила проекцию внешних символов и маршрутизацию. SourceReviewed, Synthetic/NotRun. Следующий владелец Core Frontend, вход — самостоятельный частично возвращающий блок на верхнем уровне метода. Ближайший результат — план общего хвоста с изолированной областью до возврата. [Матрица](../CWFunctionalGapPlan/matrix.md#c43).

`git -C ../CircuitWeave-main diff --check 5a006f8 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников C43.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 7A26E431AB863F88B290D878E10624998FB82D5F67A7316D1097B62D8699013F
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs F883579BD1C87FDF01EEF0F6E7E4C62FE4650CA9C386C3149CA568A86D4AB6FC
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 7A3F342457B65ABE5126B521DFC2D8F4271545218AFDC8F325EAFDDFA0E84FFE
```

## C42 · FG-04 · Core Memory SSA

Редактор Codex Core · начало 47d8713 с рабочим C40, текущая база 5a006f8. LocalIndexMasks учитывает факты 8/16/32-битных локалов, встроенные unchecked integral casts и signedness при вычислении индекса. Нормализация применяет ширину операнда перед преобразованием и ширину назначения после него. Поддержаны чистые операции с точными типами, включая compound add/sub с identity conversions и соответствующие сдвиги. Неявное обратное преобразование результата promoted compound в узкое хранилище остаётся без точной маски. SourceReviewed, Synthetic/NotRun. Следующий владелец Core Memory SSA, вход — promoted narrow compound с известным типом операции и преобразованиями. Ближайший результат — доказательство границ после сохранения с усечением. [Матрица](../CWFunctionalGapPlan/matrix.md#c42).

`git -C ../CircuitWeave-main diff --check 5a006f8 -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходника C42.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 6F97047AFA89CD3C225CE860FB0C8C32107BD3AF5FAE188647653963F75BFB19
```

## C44 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 90c5dec. Вход — узкие локальные compound операции с проверенным продвижением в Int32. LocalIndexMasks использует имеющиеся проверки Roslyn для add/sub, побитовых операций и сдвигов, затем нормализует тип хранения. Неподдержанные операции не дают уточнённую маску сверх ширины типа. Сверка исходников подтвердила знаковую семантику и порядок RHS. Следующий владелец Core Memory SSA, вход — умножение и переиспользование доказанных границ в селекторах с несколькими путями. Ближайший результат — ограниченный перенос без потери консервативности. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c44).

`git -C ../CircuitWeave-main diff --check 90c5dec -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходника.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 0734149C7B386A1F70A22B84C5DFAC8054007573C2EE70F0188CC5FA5308C17D
```

## C45 · FG-02/03 · Core Frontend

Редактор Codex Core · та же базовая ревизия. Вход — самостоятельный блок с частичным возвратом перед продолжением метода. ScopedContinuation сохраняет вложенный план, локальные шаги после блока и общий хвост. План применяется в scalar builder и подставляемом helper. Внешние SSA-версии проецируются после блока, ранние выходы сохраняются по исходному порядку. Лексический спуск увеличивает глубину внутри блока, следующий оператор учитывает только реальные guards. Следующий владелец Core Frontend, вход — самостоятельный частично возвращающий блок с несколькими вложенными формами выхода и подтверждение публичного маршрута. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c45).

`git -C ../CircuitWeave-main diff --check 90c5dec -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходников.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs EF9A4499CB00D67920512D415933595C950C17E4395DF862616178B144AA2D90
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 87427467CEFFDFB65C03C50A72767D76CAD4D9797F456A40F7176337F16D90EE
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 4E33E86367F53BFC4B5FE1457F8827655F4305C9CD53EC3C287869E35DB808C3
```

## C47 · FG-02/03 · Core Frontend

Редактор Codex Core · HEAD 90c5dec + рабочие правки C44–C45. Вход — обычный корневой метод со скалярным лексическим блоком и частичным возвратом. Независимая сверка установила, что штатный AnalyzeOwnedBody использует BuildPureAssignmentCfgCore, обрабатывающий непустые блоки и SSA-слияния. Ранний возврат и общий хвост описываются обычными достижимыми ациклическими CFG-рёбрами. Границы профиля — до 64 исходных блоков и 128 рёбер, поддерживаемые скалярные операции и допустимые терминаторы. Маршрут и каноническое сравнение checkpoint сохранены. SourceReviewed, Synthetic/NotRun. Следующий владелец Core Frontend, вход — pinned root с таким блоком, ожидаемые результаты и каноническая проекция для повторного чтения. [Матрица](../CWFunctionalGapPlan/matrix.md#c47).

## C46 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 90c5dec с рабочим C44. Вход — чистое unchecked произведение Int32 или UInt32 и составное присваивание, включая узкий тип с подтверждённым продвижением. ProductMask учитывает возможные частичные произведения и переносы. Для неотрицательных операндов уточнение по числовой верхней границе применяется только при доказанном отсутствии переполнения в разрядности маски. Каждая строка расходует общий бюджет анализа. Источники и потребитель индекса сохранены. Независимая сверка исходников подтвердила консервативность переноса. Следующий владелец Core Memory SSA, вход — условные индексные значения и слияние доказательств на реальном CFG. Ближайший результат — доказательство границ после выбора между двумя поддерживаемыми значениями. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c46).

`git -C ../CircuitWeave-main diff --check 90c5dec -- src/CircuitWeave.Frontend.Roslyn docs/roadmap/CWFunctionalGapPlan docs/roadmap/RepairPlan/handoff-core-hb.md docs/TEST_TODO.md` вернул 0. SHA-256 исходника.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 8C2ECC6118DC9EFCD8A66761236A3594BB4B09DAC68428BF0E767A0F11D94C92
```

## C48 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 90c5dec + C44–C47 рабочие правки. LocalIndexMasks добавляет узкий flow-capture seam: единственное Int32 CaptureId раскрывается в expression mask при обходе массива. Несколько definitions, отсутствующий capture или unsupported shape остаются unknown. Consumer RoslynMemoryAccessAnalysis и его alias/span/bounds checks не менялись. Lambda/delegate и ref/out остаются fail-closed существующим route. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c48). Следующий владелец Core Memory SSA, вход — path-sensitive CaptureId liveness с exact flow regions, ближайший результат — доказательство captured index при двух CFG definitions без unsafe global substitution.

````
```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs EF9A4499CB00D67920512D415933595C950C17E4395DF862616178B144AA2D90
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 87427467CEFFDFB65C03C50A72767D76CAD4D9797F456A40F7176337F16D90EE
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarBuilder.cs 4E33E86367F53BFC4B5FE1457F8827655F4305C9CD53EC3C287869E35DB808C3
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 7436EE38C720436F7AC682DB41E53D723BBFC95B13568757DCFDE286DEEE04A8
```

## C48 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C48 ограничен безопасным same-block flow-capture seam: единственный Int32 CaptureId раскрывается только когда его definition и array index read находятся в одном CFG block. CaptureId с несколькими definitions и межблочный use остаются unknown. Consumer API и существующие alias/span/bounds checks не менялись. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c48). Следующий владелец Core Memory SSA, вход — path-sensitive must-defined captures с exact dominance/liveness, ближайший результат — безопасно расширить межблочный capture без глобальной подстановки.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs FD2FCE3625D3AB2EA0D148613580FD58F5F4BC809E068C8DAEEF10226002F971
```

## C49 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C49 расширяет C48 dominance gate. LocalIndexMasks строит predecessor sets из существующего successor graph и итеративные dominator sets. Единственный Int32 CaptureId раскрывается для индекса только если definition block доминирует read block. Ambiguous/missing definitions остаются unknown. Consumer API и существующие bounds проверки не менялись. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c49). Следующий владелец Core Memory SSA, вход — точный CaptureId liveness по LeavingRegions и path-sensitive redefinitions. Ближайший результат — повысить точность после join без глобальной подстановки.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs BB6981D17FD11341EC2CC3298F27ACDA821E25D8C6BB934055E23C0EEB311815
```

## C50 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C50 уточняет C49: capture definitions собираются предварительно по всем CFG-блокам, затем capture use раскрывается только при unique CaptureId и dominance definition block над read block. Это устраняет зависимость от порядка нумерации блоков без глобальной подстановки. Ambiguous/missing definitions остаются unknown. Consumer API не менялся. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c49). Следующий владелец Core Memory SSA, вход — exact capture liveness и LeavingRegions.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs AF816BA4CC1CA47E9CAECFB582FD128FD1F126397F984049840DFDDF486AC1F7
```

## C51 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C51 уточняет dominance C50 для CFG-блоков без предшественников: такие блоки получают только собственный dominator, и capture definition из другого блока не подставляется. Consumer API не менялся. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c50). Следующий владелец Core Memory SSA, вход — exact liveness по unreachable/LeavingRegions semantics, ближайший результат — path-safe capture facts для сложных CFG.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 36F57759EBA31A0E99FF4D6C4EE05DEAB6931E2519837BEAC8F43BCDCAD07061
```

## C52 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C52 консервативно инвалидирует capture refinements при наличии любого ref/out alias write в анализируемом CFG. Без alias write C49/C50 dominance gates сохраняют точность. Consumer API не менялся. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c52). Следующий владелец Core Memory SSA, вход — exact region liveness для capture aliases, ближайший результат — не сбрасывать независимые captures при несвязанном ref/out пути.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 583AE20D7D84AE4C859000FC32F4FF06F8E0A8FAF93742D0ABC635BA31D67902
```

## C53 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C53 сужает C52 alias invalidation. Capture refinement отклоняется только если блок ref/out write доминирует конкретный index read block. Независимые sibling paths сохраняют собственные captures. Same-block порядок считается консервативно небезопасным. Consumer API не менялся. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c53). Следующий владелец Core Memory SSA, вход — source-order liveness внутри одного блока, ближайший результат — отличать alias write до и после index read.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 3EF9088B65A04B89F026264B73716F3E0614D92B5FC91FA3439CF9311AF43261
```

## C54 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd. C54 учитывает source order для alias invalidation. Same-block ref/out write инвалидирует capture read только при source span до или на read. Alias write в dominator predecessor инвалидирует downstream reads, sibling-path write не влияет. Consumer API не менялся. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c54). Следующий владелец Core Memory SSA, вход — точный call/region liveness, ближайший результат — учёт отдельных alias effects без общего block-level conservative gate.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs ED4C2AF2412907B3C482E9DE484D4F2BB8CBE7E5F196BCD2FD8FC1FB03EA39D7
```

## C55 · FG-04 · Core Memory SSA

Редактор Codex Core · HEAD 154c3bd с рабочими правками C48–C55. C55 добавляет region-scope gate к LocalIndexMasks. Capture definition из `EnclosingRegion` допускается во вложенной области при уникальном CaptureId и dominance. Capture из nested region после выхода в parent region не раскрывается. Consumer API и schema не менялись. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c55). Следующий владелец Core Memory SSA, вход — pinned nested-region vectors с expected masks/refusals. Ближайший результат — selective source review этих vectors без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs B4E8D156CED815543712A2398856494FD80BE7DFA39F97E7F6B17BC0A615A97B
```

## External audit readback · 2026-12-29

Редактор Core. Прочитаны `C:\Users\Yuriy\Downloads\audit (1).md` и `remainingwork (1).md` как read-only внешние материалы. В документацию приняты только две критически полезные сверки, уже согласованные с текущими owner boundaries. F00 `cw.nop-reader-ready/v1` требует единого canonical wire-представления между Core, HB и Studio, включая имена полей отказа, кодирование byte arrays и проверку path identity. Same-AttemptId Host custody с независимыми OwnerId/CustodyId, source/canonical pins и lease остаётся отсутствующим входом. Эти материалы не дают новой runtime, RTL или qualification evidence и не повышают readiness. Дополнительная работа по C55 не зависит от внешнего аудита и сохраняет FG-04 fail-closed границы.

## C56 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C56. C56 расширяет C55 path-sensitive reaching-definition выбором для повторного `CaptureId` и сохраняет fail-closed при sibling ambiguity. Schema и consumer API не менялись. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c56). Следующий владелец Core Memory SSA, вход — pinned redefinition vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 647123C5DEBDB2FCC0871A984494601317E6EB33B99E4F928E37E4AC5A119897
```

## C57 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочей правкой `BehavioralScalarExpressionLowerer.cs`. Pure built-in `&&` и `||` теперь доступны во всех caller contexts после `IsPureShortCircuitBoolean` proof и понижаются в typed Select. Effects, overloaded/lifted forms и unsupported leaves сохраняют typed refusal. Schema и consumer API не менялись. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c57). Следующий владелец Core Frontend, вход — pinned root/helper/transaction vectors с expected BIR and refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 4E50DD81A1F16B63757E67B1B69419A40F88E3DCC7299878C3C07830EA58A0EB
```

## C58 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C58. Общий gate `IsSafeConstantDivisionOrRemainder` подключён к preflight, `OwnedScalarExpressions.Total` и `BehavioralScalarExpressionLowerer`. Принимаются только fault-free `x / 1`, `x % 1` и `x % -1` с exact built-in integer type. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c58). Следующий владелец Core Frontend, вход — pinned constant-divisor vectors с expected BIR/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 025058327A85C51ED801CBF5F1F5D69E15DEBFA1995F19CC3DDA727A2A6B1FE4
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 28A8AA2386B727933A2342A0F06173A29E094836D2568B03A2F46F29EC64E556
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs C8DC1474016BC56D2B04ED03F0F6AD1D0283EDE3484C21F1E1CE7EC07B3B0205
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 39565175A9DE4495775FFAEB2D545F1BE4BF4D4738F18E3C248F29AA587BBBD2
```

## C59 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C59. C59 расширяет C58 safe constant gate на exact by-value local compound division/remainder. CFG builder, preflight и `LowerLocalUpdate` используют один отказоустойчивый маршрут. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c59). Следующий владелец Core Frontend, вход — pinned compound-divisor vectors с expected SSA/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs B05F42AE7B021038DABDF579D8DB663848328BC9A8737F2DD1801DC7BD23CD36
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 1EC661B3E4FB4644C548616D741CA8A89EF6B08736228374C9E2F3E0DC148A3C
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs E0AD63E52FAB8142F4DF1DAE337D237C3405157DF7D29DBBC2601B519B8AC998
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 363D45EA54F18DB42C4DD575554320FE86D5205AAAACFC8D1C629CFC5729F3B5
```

## C60 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C60. C60 добавляет общий safe checked arithmetic identity gate в preflight и `BehavioralScalarExpressionLowerer`. Только fault-free exact-type constant identities получают identity или typed zero. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c60). Следующий владелец Core Frontend, вход — pinned checked-identity vectors с expected BIR/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs B79C97B6625676E30E3783FFAC4225775584AA237286336204533F230309FA0E
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 546FFF4A738A85E6A5BC1BE8CF01E9DEC1202E73A47A029603B67DA80EB24D09
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 83B84552F2F95BF661C1B7CE6DF8BAB43B670C7F9B0A2FAF662984F4956584B8
```

## C61 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C61. C61 расширяет C60 на checked compound local identities и подключает общий gate к planner, preflight, CFG builder и lowerer. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c61). Следующий владелец Core Frontend, вход — pinned checked-compound vectors с expected SSA/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs D8F5A702839F7384684CC67FF0D8DA852B3FD979FBADC3C8B8A9499899B6FF5A
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 9344AE7722F88E8686D3E25B380DAEBB4F22D34827DDAD1C4090628248816376
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs B67E22DCF824B12778BC6B56B6DF5E79D2D704A41721049A601D91CF23472F12
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 88615DE0966030E920E42C73F4DC31B6030408C7572259A803827EB234E5DBC5
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 4D6AAE9F5B8DF5C68BBCC346516FB6FD6B876A0CD997F58123216385255E6987
```

## C62 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C62. C62 добавляет checked safe division/remainder identities и compound local route через единые guards. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c62). Следующий владелец Core Frontend, вход — pinned checked division vectors с expected BIR/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 82135072FFCE96CD823728F8598D8F372AF023A1AAD339576D6E567A98FCFCC6
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs CC4028178330D77C62E4F8D6F99F3EE43BC594E782D45FC3DFD783FCA1189325
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 5A2D0CC3110390F6112775FB9368F55AEFA318ECADB0E9F4315BC860844D0985
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 48F9F874C71A152185CAC071951296A3A48194E844617B757BFD5565B8BEC35C
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 400F63EAADBE07B9E78A839AF5AFA0115CC19499FD6A09FA10597407E95B9CB4
```

## C63 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C63. C63 добавляет safe checked unary plus/complement gate в preflight и common lowerer. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c63). Следующий владелец Core Frontend, вход — pinned checked-unary vectors с expected BIR/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 7FEAFE381AB0DB12F90FA3B9ECDE6196F895BAC04ADEC998547D953CC47D1526
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 918671FB12AA7AEF469229E36E9A6D05342BD00E7B84BD1E45958C3B1AB9D1B8
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 93EB20077AF558D2E884C232BD8999D5AE2726F7A614C8958C8414C99995C206
```

## C64 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C64. C64 подключает ordinary scalar shifts к общему lowerer и preflight. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c64). Следующий владелец Core Frontend, вход — pinned ordinary-shift vectors с expected BIR/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 781340B4150148503E73F2513BC5324FE70DD229EA3CF5B24FD214E3569B2A93
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 0B8BFD7AC4F9609DC942CF439337E86E04C99FE41E1AEE40AD15EB357A2214DD
```

## C65 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C65. C65 устраняет stale `TryGetBinaryOpcode`-only admission в `RoslynMemoryAccessAnalysis` для ordinary shifts и связывает его с C64 gate. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c65). Следующий владелец Core Memory/Frontend, вход — pinned memory-index shift vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 1C1BC237B48E08F68F39025F4C2D65746621E864CACE17AC6FEF02C58469E7E4
```

## C66 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C66. C66 устраняет stale unchecked-only unary admission в `RoslynMemoryAccessAnalysis` и связывает его с C63 safe gate. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c66). Следующий владелец Core Memory/Frontend, вход — pinned memory-unary vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 08C02F4399C45772626617B25B6522FF58433F9D2C227D47B0028824C8A1615E
```

## C67 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C67. C67 расширяет `PureIndexValue` и `LocalIndexMasks` на pure unary `+` и `~`, сохраняя type, checked, lifted и overload gates. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c67). Следующий владелец Core Memory SSA, вход — pinned unary-index vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs B1D043DB9E26821043A70E33645562A1907D07E3B8DD238D5C61977E922662F9
```

## C68 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C68. C68 расширяет memory mask transfer безопасными checked identities C60/C62 через shared helpers. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c68). Следующий владелец Core Memory SSA, вход — pinned checked-identity index vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 2C230D7FE6B5AEBC1D6557501CD09D52BB8D3498E5AF18D6734553BD654683AF
```

## C69 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C69. C69 добавляет safe checked compound identity transfer к `LocalIndexMasks` через pre-update target mask. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c69). Следующий владелец Core Memory SSA, вход — pinned checked-compound index vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 825404AB3BDEA9BB017FF6DD3AEA3639FBBB4A05F3CFB87FCFFD265ED3DD9960
```

## C70 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C70. C70 подключает safe checked conversion masks к `PureIndexValue` и `LocalIndexMasks` через existing conversion gate. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c70). Следующий владелец Core Memory SSA, вход — pinned checked-conversion index vectors с expected masks/refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 92CFA7ECCB4FE45231D8226FDE40C87E3E791D2FD5680CF765B86614F043B1C9
```

## C71 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C71. C71 добавляет explicit `IsLifted:false` gate в `RoslynMemoryAccessAnalysis` conversion visitor. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c71). Следующий владелец Core Memory/Frontend, вход — pinned conversion traversal vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 4F54D020666FA06E9FF4EEBF2058ECBB0820C0B2B0590FCEBBCEC86AE28E27D5
```

## C72 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C72. C72 добавляет explicit `IsLifted` refusal в central `TryGetBuiltInConversion`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c72). Следующий владелец Core Frontend/Memory, вход — pinned lifted-conversion vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 2BAE6E7395758EEDA114FC5C4FD1E5474F4513C661B278A13F3EF71D74796F6D
```

## C73 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD 154c3bd с рабочими правками C57–C73. C73 закрывает identity conversion bypass для lifted operations в lowerer и preflight. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c73). Следующий владелец Core Frontend/Memory, вход — pinned lifted identity vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 7B5749BC03BCE141DDB1608314BCD057B123C55DE063EB30C482249ECE0DB3A1
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 32755A7016A6855B557DB5F9039ABEA0A45B5CCBD36343D2AB39A4412D6E70FA
```

## C74 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C74. C74 закрывает lifted identity wrapper bypasses в `TryMaskedAddress` и `IsPureIntExpression`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c74). Следующий владелец Core Memory/Frontend, вход — pinned memory bounds conversion vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 382150F1A4B1A1698314D4263F8FCCA0BFDB3D1EC3415C54A19FC8B902741E07
```

## C75 · FG-04 · Core Memory SSA

Редактор Core · HEAD 154c3bd с рабочими правками C48–C75. C75 добавляет explicit `IsLifted:false` gates в `TryWrappedUshortAddress`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c75). Следующий владелец Core Memory/Frontend, вход — pinned ushort wrapper bounds vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs AC6407F30C33103A3AF6668A0FB24B0CFA5CFB53AA15859566D426CD9C48BF7F
```

## C76 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C76. C76 добавляет `IsLifted:false` gates в CFG return и multi-result identity unwrappers. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c76). Следующий владелец Core Frontend, вход — pinned lifted return-wrapper vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs CF5495EF09DA28E5BF9883A1F8FC9743E3FAC838702A1BB0E79308222C667420
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynBehavioralMultiResultBuilder.cs F4E2F6C2B825D71474B46B1F5C6EE64F3E8A167532B377D97B2270E4489C36A3
```

## C77 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C77. C77 добавляет `IsLifted:false` gates в Boolean purity and constant lookup facts. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c77). Следующий владелец Core Frontend/Memory, вход — pinned Boolean/lookup conversion vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 5F69A2CAF48D9A552A7CB18915914831F6AB3956C3A69C0A50CE647F55A8EACB
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs F851D1A63582F29029D73286BA618447F8ADACC756DA65E082CDCC54574505B2
```

## C78 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C78. C78 добавляет `IsLifted:false` gates в transaction range, identity and span facts. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c78). Следующий владелец Core Frontend/Memory, вход — pinned transaction conversion vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs 84C630A9A2CC9A9FACBF0693273A5550761AAC6DB76091B491349B7131C2E193
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionStorageIdentity.cs 805CAC14BD16A190808D593FAAE583A20B9033CA6EADA591D92A3F2FCE1A82C6
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLocalReceivers.Spans.cs 13E09907E1556C9486F0C7AE8BDFCBF6F5353A0CE78AFC2D4F6738B10E5AC5F3
```

## C79 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C79. C79 добавляет `IsLifted:false` gates в `StepSourceBinding` и `ProcessOpSourceBinding`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c79). Следующий владелец Core Frontend, вход — pinned lifted source-edge vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs 7A90629062AFAE41207FBFFE7F7D3AD68DFB23EFCA37B1FC81A797BB310659DB
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs 84D594D534A1BF8506B9E6835E29BACC1C2163D92A637E7A806EB733B4904DAF
```

## C80 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C80. C80 добавляет `IsLifted:false` gates в tuple substitution и constant-table numeric shape facts. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c80). Следующий владелец Core Frontend/Memory, вход — pinned tuple/lookup conversion vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs E577796142459E29F1DF524C2C01C613FE2CE9B2411930CFC642E107040FE3E3
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs A336DADEB29E96F86D2C550E7604CBE3B86E644E9917B66ED45B3CDAD7AB90CF
```

## C81 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C81. C81 добавляет lifted conversion tree refusal в `ScalarWordDispatchEvidence` перед opcode shape matching. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c81). Следующий владелец Core Frontend, вход — pinned lifted ALU evidence vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/ScalarWordDispatchEvidence.cs BAB9382D289EFF20499125DD745D26305F086E30A5DF4E119BC981536AC2A749
```

## C82 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C82. C82 добавляет `IsLifted:false` gates в Boolean admission и unary lookup facts. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c82). Следующий владелец Core Frontend/Memory, вход — pinned lifted unary vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs A13AD98ECEC147F952563C4F2E7FAEF5D9844D035B600E1AD3C26CC1CBE472BD
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs 1DFF127BDACF82B91C3D32A2D5087F2DD34E44BF7160900E058E1C184BE6F1BF
```

## C83 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C83. C83 добавляет built-in non-lifted unary gate в `RoslynAdmission.FindStart`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c83). Следующий владелец Core Frontend, вход — pinned CFG unary vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs E0BF5B478E1E2463755149BE5591669646E05E871A0CFF51C57910C54091F9F7
```

## C84 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C84. C84 добавляет `IsLifted:false` gates в CFG и bounded Boolean short-circuit recognizers. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c84). Следующий владелец Core Frontend, вход — pinned lifted short-circuit vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs 72186754DB52143CEF630C60B3543E027DA06ABA2672558BF74E80047B49A2A7
```

## C85 · FG-04 · Core Memory SSA

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C85. C85 добавляет `IsLifted:false` gate в unary visitor `RoslynMemoryAccessAnalysis`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c85). Следующий владелец Core Memory/Frontend, вход — pinned lifted unary memory vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs E65587C884D73B9D9467BE0CBA60CCA32FCB1BA9423D4D233B9BABA7B786E261
```

## C86 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C86. C86 добавляет built-in non-lifted short-circuit gate в `RoslynAdmission.FindStart`. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c86). Следующий владелец Core Frontend, вход — pinned lifted short-circuit CFG vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs D3FB97C1597496BF47E0DE1C03F143700BC176036FA772F9919A05F0377F8F3A
```

## C87 · FG-02/03/04 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C87. C87 добавляет built-in unchecked non-lifted binary gates в Boolean leaf and constant lookup shape filters. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c87). Следующий владелец Core Frontend/Memory, вход — pinned lifted binary shape vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs E3D192AF6FAB6ADBD069C12365002A504624C4E8990604E343B70A9968B92AFA
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs B3931BCF8DEF141A411816EB88B9B6F83C6F1D27CF47BF0600BBCFFCB3819030
```

## C88 · FG-02/03 · Core Semantic Lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C88. C88 добавляет `IsLifted:false` gates в guarded division/remainder conversion helpers. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c88). Следующий владелец Core Frontend, вход — pinned lifted guarded-division vectors с expected refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 08DE263243D87F58367D40AFF1970DD51F7D4653C82D593596F9DE773530B198
```

## C89 · FG-02/03/06 · Core HWIR

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C89. C89 усиливает strict BIR/HWIR admission для argument coverage and explicit operation meanings. SourceReviewed, Synthetic/NotRun. [Матрица](../CWFunctionalGapPlan/matrix.md#c89). Следующий владелец Core HWIR/materializer, вход — pinned minimal CFG vectors with duplicate/missing arguments and meaning refusals. Ближайший результат — selective source review без запуска тестов/build.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarIrValidator.cs 9E3A0E2CF347C5FFD195AD70B5B21B98DD54389F0223B1104DA131EC2AD0EB68
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs BC7101BDEF1AFBC34B40D70B319C4BCB8AE0526B2BC37F274E67E32CA417D1A4
```

C89 дополнение. CFG HWIR materializer now applies the same complete-argument coverage check as expression-body materialization. SourceReviewed, Synthetic/NotRun.

C89 source-review follow-up · редактор Codex Core, reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C89. Проверены `BehavioralFunctionHwirMaterializer` expression-body и CFG routes, `seenArgumentOrdinals`, duplicate/range/type/completeness gates и strict `OperationMeanings`/stale-ID refusal. Status SourceReviewed, Synthetic/NotRun. Boundary: без HWIR profile/digest, runtime, RTL или qualification evidence.

## C90 · FG-02/03/06 · Core semantic operation admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C90. `BehavioralScalarOperationRules.IsExecutableInstruction` теперь fail-closed проверяет metadata shape для Argument, Constant и Convert. Missing/negative Argument ordinal, out-of-width constants и cross-opcode metadata получают typed refusal через общий helper. Status SourceReviewed, Synthetic/NotRun. Следующий вход — focused malformed-metadata vectors. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 325EDCF6CEC0BBD6EDAE949F9201EF93CB9163C3AD3C4E2BB2C02C3387C92088
```

C90/C91 source-review follow-up · редактор Codex Core, reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C91. Проверены `IsExecutableInstruction` consumers including HWIR materializer, ProcessOp, TransactionFrames and state paths. Metadata shape and canonical result/operand type gates are consistent, and existing producers emit canonical scalar types. Status SourceReviewed, Synthetic/NotRun. Boundary: без runtime, HWIR profile/digest, RTL или qualification evidence.

## C92 · FG-02/03/06 · Core opcode consistency

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C91. Source review сопоставил scalar opcode catalog, `IsExecutableInstruction` и HWIR emitter. Executable routes согласованы, Divide fail-closed остаётся вне materialization из-за fault profile. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

## C93 · FG-04 · Core memory index SSA

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C91. Source review `RoslynMemoryIndexDataflow.LocalIndexMasks` подтвердил conservative unknown masks, predecessor joins и pre-update compound target semantics. Production defect не найден, код не менялся. Status SourceReviewed, Synthetic/NotRun. Следующий вход — owner-approved memory vectors and runtime evidence.

## C94 · FG-02/03/04/06 · Core checked shift lowering

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C94. Built-in checked shift expressions and compound shifts теперь используют существующие masked shift routes без изменения operation schema. User-defined/lifted forms остаются refused, memory traversal сохраняет conservative `IsChecked:false` boundary. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 99A4BD6BBEAB4BF47EE7C50DBCF1C70EC6E2749A3A277259B798CEB558EF3AD4
```

## C95 · FG-04 · Core checked shift memory propagation

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C95. Checked built-in shifts теперь проходят memory visitor и index mask propagation через dedicated shift gates. Arithmetic, multiply and bitwise checked forms сохраняют refusal. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 99A4BD6BBEAB4BF47EE7C50DBCF1C70EC6E2749A3A277259B798CEB558EF3AD4
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 0AFA4931EF7D52BACA99E02DBE6EEE90BB2FCE116BB9DE096E0272E1BE9EC130
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs D9EAAC42658DBA7479E78DC95170320474BBF59FDA480E4C2EB2B2E6A4308672
```

## C96 · FG-02/03/06 · Core direct HWIR checked-shift parity

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C96. `BoundedScalarOperationLowerer` admits checked non-lifted built-in shifts through existing masked emitter routes and refuses lifted shifts. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 7108996943489DCA57BAC90453E8EFE50810C8BB38DC2D53776544273AB5D748
```

## C97 · FG-02/03/06 · Core direct HWIR lifted-operation parity

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C97. `BoundedScalarOperationLowerer.Value` теперь fail-closed для lifted conversion, unary plus, unary bitwise/minus/not и shift forms. Checked non-lifted shifts сохраняют masked emitter route. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 136F781C703E5BBAAB915D93509590F5232120721BA8CDE1324607B1E1EF6C75
```

## C98 · FG-02/03/06 · Core lifted binary parity

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C98. Common scalar binary dispatch и direct Bounded HWIR comparison/arithmetic/bitwise routes теперь fail-closed для lifted operations. Checked non-lifted shifts сохраняют dedicated masked route. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 5B867138DF72E02F53250060E4AE3DD2EAE7542A32D57A4A30771217B2E23832
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 03057A20BBB3EF9EDF43341C06C2EA51B863AADB1E761D03EFFADE70F000ED81
```

## C99 · FG-02/03/06 · Core common lifted conversion/unary parity

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C99. `BehavioralScalarExpressionLowerer` теперь fail-closed для lifted default conversion и general unary dispatch. Checked unary identities and checked shifts сохраняют dedicated safe routes. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs EA86EB4FC75F5ADE1C72595A136F44ABB31A8E8CE2238FBB73EF57E16632FB9E
```

## C100 · FG-03/06 · Core packed-state checked shift parity

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C100. `PackedStateExecutableGraph.LocalUpdateTarget` теперь использует `SupportsCompoundShift` для checked non-lifted shifts, а checked arithmetic остается под legacy `IsChecked:false` gate. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs 96B56823B4C943B6E80BA0B6A54726C45267E2AD2C0E930D150750A79C24E446
```

## C101 · FG-03/06 · Core packed-state increment parity

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C101. `PackedStateExecutableGraph.LocalUpdateTarget` теперь требует built-in unchecked non-lifted increment/decrement, matching packed SSA and local lowering. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PackedStateExecutableGraph.cs E6CEB611A968C59CFDB479D76030EFCE521252655C6168C0A0C61148DB0CAEFE
```

## C102 · FG-02/03/06 · Core direct conversion existence admission

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C102. Direct Bounded conversion lowering теперь требует `Conversion.Exists` alongside existing checked/lifted/user-defined/operator gates. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs EC2C7BD5CCB35220337046D313A58535FA1B7793EE839DC13F1677229A7E15F8
```

## C103 · FG-02/03/04 · Core central conversion existence admission

Редактор Core · reviewer Core/FU, HEAD eabc4a0 с рабочими правками C75–C103. `TryGetBuiltInConversion` теперь требует existing numeric conversion and retains non-lifted scalar source/destination gates across common callers. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs 2F705C0B8F7A4ABA1337E7272F5B0E7F052A0685B4C8A025AAD30E4F9F4C5DBE
```

## C104 · FG-02/03/04 · Core implicit literal conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C104. `IsImplicitIntegerLiteral` теперь требует non-lifted existing built-in implicit narrowing, and common lowerer/memory callers share the refusal. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs B0E74A6270C5F00122F4891BF88538B6082A9B06F93CF1A00647E78151711FF2
```

## C105 · FG-02/03 · Core guarded signed-word conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C105. `IsSignExtendedInt32Return` теперь requires non-lifted outer and inner conversions, aligning guarded division/remainder recognition with central conversion policy. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 6685C3040ACDC8DE5EF9631CA39C0C948196B7E3CB21C93D073A3A3517891340
```

## C106 · FG-02/03 · Core scalar dispatch evidence parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C106. `ScalarWordDispatchReader` opcode-cast gate теперь rejects lifted conversion at initial admission, matching inline expression evidence. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/ScalarWordDispatchEvidence.cs 94439BD7189CEC4941B3A66DDF2442D3C34BDF9D434D38EA303312C205B86C70
```

## C107 · FG-02/03 · Core opcode conversion existence parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C107. `ScalarWordDispatchReader` initial opcode cast теперь требует `Conversion.Exists`, сохраняя non-checked/non-lifted/no-operator policy without numeric-only enum restriction. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/ScalarWordDispatchEvidence.cs 733C4836F74F33D311C4ACA92E57A4676CFA54C0007027471363ECDB22EB05B6
```

## C108 · FG-02/03 · Core tuple conversion admission parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C108. `TryGetTupleValue` теперь requires existing built-in non-lifted implicit conversion with no operator method before tuple binding. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 424A2D73D665529239CBE6856B48B9C1156C24980B5541A2206AC319FCAB59E4
```

## C109 · FG-02/03/04 · Core scalar effect preflight conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C109. `RoslynScalarEffectPreflight` general conversion branch теперь requires existing non-lifted unchecked built-in conversion with no operator method, matching central/direct admission. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 448021287F7F417317B46AF2A383F4B6DF6D345BF86A79D4A6B8C5D53CC0407D
```

## C110 · FG-02/03/04 · Core default conversion preflight parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C110. Special default-value conversion early return in `RoslynScalarEffectPreflight` now requires non-lifted conversion, matching general and common lowering gates. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 563A29A29F348E6499F9A98BCF6FE9A604EB81A5763E97D52D13D3B6897DEAF
```

## C111 · FG-02/03 · Core scalar effect preflight unary parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C111. General unary preflight now requires non-lifted operation, while `IsSafeCheckedUnaryIdentity` remains the dedicated checked exception. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs D865186CC6B432E41E7E21B34AF2CCA024C97CB8913FD0F83B06519AC32E292C
```

## C112 · FG-02/03 · Core scalar effect preflight lifted binary parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C112. Preflight equality/relational and generic arithmetic/bitwise binary branches now require non-lifted operations, while checked non-lifted shifts retain helper-backed admission. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 4494A68892B4213F6113C1D769285B3912C1954303D3CF5F9829D43A909F3F65
```

## C113 · FG-03/05 · Core STA ProgramCounter update admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C113. `StaSourceBinding` now fail-closed for lifted/operator-backed PC `+= 3`, preserving exact built-in unchecked UInt16 update contract. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/StaSourceBinding.cs B2811FC677089FF9B1DD823C0143B2B1FF90A8255D8DE465B37B0A289BB5F6F3
```

## C114 · FG-04/06 · Core transaction bank conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C114. `TransactionBoundaryProjector.BankUpdate` now requires existing numeric non-user-defined in/out conversions with existing unchecked/non-lifted gates. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs C95801A436CC71A4954CBA3F678715271BA5923A12E2A37D40701EF14A2B8A67
```

## C115 · FG-04 · Core wrapped memory address conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C115. `TryWrappedUshortAddress` now requires existing numeric conversions for widening and wrapped ushort address bounds. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 4255EDFC877E97CF058733C6157C8F8BC6AF6C84EF945E10F90E12A5A93718E5
```

## C116 · FG-04 · Core memory index conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C116. `RoslynMemoryIndexDataflow` now requires existing conversion metadata before deriving identity/numeric index facts. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs 6F9C7BD81727E9649C00354459D375A09A91D364E9076C2907196959D51FFD7C
```

## C117 · FG-02/04 · Core ProcessOp address conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C117. `ProcessOpSourceBinding` now requires existing numeric implicit address conversion before pinned memory binding. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs 0BE5A2707CB2B9CF524A9667A88C3176CDD87BE708BB90EAB62624CF2A5A5FE0
```

## C118 · FG-02/04 · Core Step address conversion admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C118. `StepSourceBinding` now requires existing non-lifted built-in address conversion with no operator method before pinned Step binding. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/StepSourceBinding.cs A855334DD08E5BD90DD9918273F79D6DDC30FD49463F22C5253333209ED51069
```

## C119 · FG-03/04 · Core transaction loop-bound conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C119. `TransactionFsmBir` masked-bound and formal-range conversion recognizers now require existing implicit conversions. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs B6A6079D8AA5CAB1AFEE7C010C1141895FA7E1EEC0F9174F76D00C22FE6639FB
```

## C120 · FG-04 · Core memory traversal conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C120. Generic memory traversal conversion case now requires existing conversion metadata before lowering. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs 391D4E858A737951E94114160A25427D42E5929D0CBCC3DD6B597484033C8E8C
```

## C121 · FG-04 · Core wrapped address built-in conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C121. Wrapped address widening now requires existing non-user-defined numeric conversion metadata. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs FAD83F0A64197B20F4ABC93C27DCA66374CC23E61F0C20AF68A2DEF5257515B8
```

## C122 · FG-02/04 · Core constant lookup conversion admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C122. `OwnedConstantLookup` parent filter now requires existing non-user-defined numeric conversion metadata. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs 9E58EDB3411F3398382FC5C47D827FF05BD7A6086C2321678A7D172C43E5ADBA
```

## C123 · FG-02/04 · Core ProcessOp built-in address conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C123. ProcessOp address binding now requires existing non-user-defined conversion with no operator method. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/ProcessOpSourceBinding.cs A0043DC05FF9E0227CE90980976DC7D44F070113F5FC2C8ACE92313DE04D989C
```

## C124 · FG-04 · Core span framework conversion existence

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C124. `FrameworkView` now requires existing conversion metadata while preserving its exact intrinsic/framework operator exception. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLocalReceivers.Spans.cs 8F2CC7B15D4AE04BDC55E58B99F015D24595B44CA5A9ACAD5AD09A4D521A9CD2
```

## C125 · FG-02/03 · Core pure Boolean conversion admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C125. `IsPureBooleanValue` now requires existing non-user-defined identity conversion metadata before pure Boolean admission. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 1FDB054E7333F783B11C0164D4FFA74BE00BF8A548C55A4F1DC9356D3C29F68C
```

## C126 · FG-02/03 · Core pure Boolean lifted parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C126. `IsPureBooleanValue` now requires non-lifted unary and binary Boolean operations before shape admission. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 9F0F8E514CE3A29B4965FBB19828002FD612BA8F6ADF4D899F806076D9D08534
```

## C127 · FG-02/03 · Core Boolean selector lifted parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C127. Pruned short-circuit and conditional selector recognizers now require non-lifted operations. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs B4F864EDC1DB16FB8CED5084D1D49DA8AC8BE4FCF7A3FB3EFF006032B2940EE9
```

## C128 · FG-02/03/04 · Core scalar preflight conversion shape parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C128. General preflight now admits only identity, numeric or approved implicit literal conversions after existing built-in gates. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs EE1B17B492AE3A0C2515B421C727DEB361CDD9237E805D69558928D214817AD1
```

## C129 · FG-02/03/04 · Core safe checked numeric conversion admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C129. Scalar preflight now delegates checked numeric conversion safety to the existing built-in conversion contract, admitting only conversions proven non-overflowing. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 7753805099D53D965E6BD727B7CE38913545E549A786414982B73E5618D5D448
```

## C130 · FG-02/03/04 · Core identity conversion admission parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C130. Behavioral scalar lowering now requires existing non-user-defined built-in identity metadata before emitting Copy, matching the preflight refusal boundary. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs AB1B5BCFE6A0A6316AC997C420E192ED92DF92CCEF9E9328EF1D25250E7A47B0
```

## C131 · FG-02/03 · Core checked Boolean bitwise lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C131. Added a narrow no-overflow exception for built-in checked Boolean bitwise operations. Lowerer and preflight share `IsSafeCheckedBooleanBitwise`; numeric checked arithmetic remains refused. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs D91F179CB5AE89050723EBFE4DCCAC6925663797254DF1373D2F09EB46595314
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs C24984BDBBCEC5AE5CAE5D53B36121074B799960D9A1C52E6A3759A0F8313969
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs E7986B7A118607E43BFEC1E8D8D4FB3612753B6D80BF459626F9D39B6BD95730E
```

## C132 · FG-02/03 · Core checked comparison lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C132. Added a narrow no-overflow exception for built-in checked comparisons over equal scalar operands. Lowerer and preflight share `IsSafeCheckedComparison`; lifted, overloaded and width-changing forms remain refused. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs AB180D741E929590C0FB644415848731AB917D19233797BFE95F7AB718CB678B
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 51DB1FFEC7B842BCCCDE9D01FD2BC0AD404F4AC8E6E03913AF082B12AFD9950E
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 3AB9D34EC55694315C8077C88E712EACA503200D9532CE3FAB3DEB45855481F6
```

## C133 · FG-02/03 · Core checked Boolean logical-not lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C133. Added a narrow no-overflow exception for built-in checked Boolean logical-not. Lowerer and preflight share `IsSafeCheckedBooleanNot`; other checked unary forms remain refused or use existing safe identity helpers. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 56FA57CB2AD4261449D531CFEB13AAE57B3F25D4C769E5F5B22B1D5E5E1AC0B1
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs ED2D96230E34728D6C18E55830692405823BF2FFCEB23EF19360316E2D2B513A
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 4D8F528BF97AF1EFB88684F77D9D386CA710E30C37A3A4BDDB792C46DEF7D33A
```

## C134 · FG-04/06 · Core same-address RAM collision admission

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C134. `PersistentStraightRamMaterializer` no longer rejects a read and write that bind to the same address signal. Existing ordered operation check and `HwReadDuringWrite` contract remain authoritative for collision behavior. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/PersistentStraightRamMaterializer.cs 9592CBCA2C9DA95961E40A0DF7301A2B424B4662C99AD445E8F6C58FA3461BE6
```

## C135 · FG-02/03/04 · Core direct checked-conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C135. The direct bounded scalar lowerer now delegates checked numeric conversion admission to `BehavioralScalarOperationRules.TryGetBuiltInConversion`, matching the behavioral preflight/lowerer contract. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 42CE8AD827BE26AD4FE7D2DD641B5D430C7095690F4C07186AD09C5EEF10483B
```

## C136 · FG-02/03/04 · Core direct checked Boolean/unary parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C136. Direct bounded lowering now shares the existing checked Boolean comparison, Boolean bitwise, logical-not and safe unary identity predicates with behavioral lowering. Checked numeric arithmetic remains refused. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs 0E288B9B5B5346D8FD8CFDEC7B21EC8B5D2002B3102DC5484AE5D29AA4F68849
```

## C137 · FG-02/04 · Core memory visitor admission parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C137. `RoslynMemoryAccessAnalysis` now shares checked conversion and bounded checked Boolean operation facts with scalar lowering, while its pure-address identity conversion path requires existing non-user-defined unchecked metadata. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs B29C4DFADA0DBBA415640F26E797FDE2320FFB6F62825415611D5ED29B18483A
```

## C138 · FG-04 · Core memory index shift parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C138. `IsPureIntExpression` now delegates shift shape admission to the common `SupportsShiftExpression` predicate, aligning source memory analysis with scalar lowering and MemoryIndexDataflow. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs D3D0B63B6E1E33A6189E7C8E721B6A99BC8EA313A896BD12170F5E701031E532
```

## C139 · FG-04 · Core Memory SSA identity conversion parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C139. The MemoryIndexDataflow scan filter now rejects checked identity conversions unless the shared built-in conversion predicate proves a supported numeric conversion, preventing a candidate from entering SSA discovery and later failing common lowering. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs AD4CFEAD279B2B0CD5DBE39AA713178A66AF8AE28DA5E918688E69B3A1049C8A
```

## C140 · FG-02/03 · Core relational Boolean refusal parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C140. Shared checked-comparison facts and direct HWIR comparison admission now reject relational comparison over Boolean while retaining equality. This matches the scalar operation signature catalog. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 84E9FD0D6C2178C267A6D86D29A66D13F66D05F7F2467577C3B3F0046DCFC2A8
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs E657BA75A742AF7B51EED4ABAA197ACB693409A2BCD867FB40ACD54ACB91D2C1
```

## C141 · FG-02/03 · Core direct short-circuit purity parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C141. Direct scalar lowering now requires `RoslynScalarOperationFacts.IsPureShortCircuitBoolean` before representing `&&` or `||` as eager HWIR bitwise operations. Unsupported/effectful forms remain refused. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/BoundedRoslynHardwareFrontend.cs F20680DFA27904098E2757DBFCF61D9F53A855A00E8DE9CFCA7A50DB2D1B473C
```

## C142 · FG-02/03 · Core checked Boolean compound lowering

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C142. Added shared `IsSafeCheckedBooleanCompoundBitwise` admission for built-in checked Boolean `&=`, `|=` and `^=`. Preflight, owned-expression planning and local lowering use the same predicate. Checked numeric compound arithmetic remains refused. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs 7C8EC330419E40433C32295143E4B30AFE3782B993A494AD0C2FF2D9F010F93F
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs 56D252AFCC742BE7009D32BCD9A7F9CA3B1A1AA0CB6F5653C0B0A3A1AC3FF6D8
src/CircuitWeave.Frontend.Roslyn/RoslynScalarEffectPreflight.cs 9845A900339B1D3169397526FCEE3243E1BB13F2F4F4521DD4E02457265656ED
src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs C6F5B68CDC969DC895C21A23A84783866F463B0AC41A7F14F968FBDDCE87AD56
```

## C143 · F00 / FG-03/04 · Core-owned ReaderReady wire codec

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C143. Added `NopReaderReadyExportCodecV1` as a Core-owned explicit camelCase/base64 strict codec with bounded payloads, canonical source-pin ordering, digest checks and refusal for capability=true. This is a source-level producer codec only. HB/Studio readers are not changed or wired, and F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs EFA368D9FBB316592C729C46621C53DB62724F4D8C4738E1E838655591F792A1
```

## C144 · F00 / FG-03/04 · Core facade export wiring

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C144. `NopReaderReadyExportCodecV1.Export` now provides the Core-owned production entry from a validated `NopReaderReadyFacadeV1` to canonical bytes, preserving AttemptId, custody, source pins, digest and false capability flags. HB/Studio are unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 2F71A569B893A4A87F863B1769AD275C959E6097FBE579398495FC7DF59B795C
```

## C145 · F00 / FG-03/04 · Core canonical wire round-trip

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C145. `NopReaderReadyExportCodecV1.Deserialize` now compares input bytes with the Core canonical reserialization after strict semantic validation and refuses noncanonical JSON. HB/Studio remain unchanged and F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 7E43A5607B6FC61999118D805F4C3E42EB86CD4FAC7CB81A33442AD1C8979DF3
```

## C146 · F00 / FG-03/04 · Core codec malformed input hardening

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C146. Core ReaderReady codec now checks null source-pin objects and byte collections before constructing immutable pins, preserving typed bounded refusal for malformed payloads. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 673AAD7D83465495BE4575D916256F4495269B1D081DB4C9E5087ACE9DF6F3DA
```

## C147 · F00 / FG-03/04 · Core codec streaming preflight

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C147. `NopReaderReadyExportCodecV1` now performs a bounded UTF-8 JSON preflight for source-pin count, encoded artifact size and depth before object deserialization. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 6936722F6EA2064BD6C260151A3611854BCCA2566B11F992AB357E1519673490
```

## C148 · F00 / FG-03/04 · Core typed export entry

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C148. Added `NopReaderReadyExportCodecV1.TryExport` to return canonical bytes or typed `FG03-NOP-EXPORT` refusal from a validated facade. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 35164A8814B922B617B8B4A800AEDBEB7019BA7209528989E7E28E184AC88C27
```

## C149 · F00 / FG-03/04 · Core typed raw-byte import

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C149. Added `NopReaderReadyExportCodecV1.TryDeserialize` for typed raw-byte import/refusal while preserving strict canonical, digest, bounds and CandidateOnly checks. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 44D09F102403F6DB267EB3560D43A3BBDA6DFD0CF9C9C4D44A740CF13981937A
```

## C150 · F00 / FG-03/04 · Core independent expected context

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C150. Added an `ExpectedContext` overload to `NopReaderReadyExportCodecV1.TryDeserialize`, binding parsed bytes to caller-held AttemptId, owner/custody, canonical digest and exact source path→SHA expectations. Candidate-derived self-consistency is not used as expected context. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 09DD7583C4D742C8EF860664B9C007063D033B7E8D11CD5486E2B81B7606BE84
```

## C151 · F00 / FG-03/04 · Core independent source-byte context

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C151. `ExpectedContext` can now carry caller-held path→bytes alongside path→SHA. The codec verifies expected bytes hash to the independently supplied digest and match candidate source bytes byte-for-byte. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 03FEAA66AEB3D43ADC5C49B5CA806E8BE28C9A41D8AB0D13C8F3CA0BFD49CBE1
```

## C152 · F00 / FG-03/04 · Core independent canonical bytes

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C152. `ExpectedContext` can now carry independently held canonical bytes. The codec verifies their SHA against the expected digest and compares them byte-for-byte with the candidate canonical payload. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs AFC45C63D3D2D2B67312F9FC4222EADCE0698948449ADA3F87BFDB6F4B79FC76
```

## C153 · F00 / FG-03/04 · Core expected source-map completeness

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C153. Core expected-context import now requires an optional source path→bytes map, when supplied, to have exact key-set/cardinality parity with path→SHA expectations before byte comparisons. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs A82CE7ED6E794AA867608F62C593FD2EF56B9455A378914A80F022FB1BD17739
```

## C154 · F00 / FG-03/04 · Core/HB wire policy parity

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C154. Core codec now applies bounded text and normalized path rules aligned with the reviewed HB ReaderReady reader, reducing producer/consumer policy drift. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 14B1818F646C1510749CA646DC0AAC7E4CD636F59E897DC6B08614D623E5DEEC
```

## C155 · F00 / FG-03/04 · Core mandatory independent expected payload

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C155. `ExpectedContext` now requires canonical bytes and complete source path→bytes/path→SHA maps as non-optional constructor inputs for the independent import overload. This prevents accidental SHA-only admission. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs C65F1919FD89E69BC1F47CFAF31DEA07401F8E0165336625EAFE84322E81A1AB
```

## C156 · F00 / FG-03/04 · Core expected metadata policy

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C156. Expected-context import now validates caller-held owner/custody text, canonical SHA shape and normalized source path keys before comparing candidate bytes. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs AD30549A3A78E8FF94487856ECAB18BF4DB1269CA3E08EB13BF6C6A592ECBBD9
```

## C157 · F00 / FG-03/04 · Core expected-context snapshot custody

Редактор Core · HEAD eabc4a0 с рабочими правками C75–C157. The independent expected-context import now snapshots caller-held path/SHA dictionaries and byte arrays before comparison, preventing mutation during admission from creating mixed joins. HB/Studio unchanged; F00 remains Proposed/Blocked. Status SourceReviewed, Synthetic/NotRun. Runtime, RTL, Integrated и qualification не подтверждены.

```text
src/CircuitWeave.Frontend.Roslyn/Behavioral/NopReaderReadyExportCodecV1.cs 60443341E2F7DFA97B490A3A524F3985D3ED45584C42C45B78361AC927E17F3F
```

## CWFG Functional C158 · FG-02/03/04/05/06/10

Редактор Codex Core. Ревизия Core `b5fe14619115beb2c9c5296d08be0815acf84370` плюс рабочий diff. Сохранены предшествующие локальные правки плана. Статус SourceReviewed. Схемы обмена, pins HB/Studio, reader и writer без изменений.

Вход — связанные Roslyn выражения одной Compilation. Для встроенных `uint` и `ulong` с делителем 2^k, 1 ≤ k < ширины, checked и unchecked, BIR и прямой HWIR используют логический сдвиг или маску. Сохраняются отдельные условия для `/1`, `%±1`, преобразований и чистых сравнений в коротких условиях. Анализ диапазона индекса `int` переносит маску только через `uint`. После неконстантного `~` он допускает все биты.

`Cpu8080P0FunctionalUnitCatalog.BuildProblem` принимает чистую одноблочную проекцию BIR и явные параметры цели. Оба варианта имеют отдельные `.shift` и `.logic_and`. Неполные параметры отклоняются. Полностью пустой шаблон допустим только без привязки к операции. Для расписания нужны измерения владельца target. Допуск Step и retirement не менялись.

Файлы Core — `RoslynScalarOperationFacts.cs`, `BehavioralScalarExpressionLowerer.cs`, `BoundedRoslynHardwareFrontend.cs`, `RoslynScalarEffectPreflight.cs`, `OwnedScalarExpressions.cs`, `RoslynAdmission.cs`, `RoslynMemoryIndexDataflow.cs`, `RoslynMemoryAccessAnalysis.cs`, `TransactionLocalReceivers.cs`, `BehavioralScheduleFunctionalUnitCatalog.cs`, `Cpu8080P0ResourceCatalog.cs`. Команды сверки — `git rev-parse HEAD`, `git status --short`, `git diff --stat`, `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan`. Ошибок пробелов нет. Restore, build, [проверки C158](../../TEST_TODO.md#c158--fg-020304050610--syntheticnotrun), runtime, RTL и qualification — NotRun.

## CWFG Functional C159 · FG-02/04/06/10

Редактор Codex Core. HEAD Core `b5fe14619115beb2c9c5296d08be0815acf84370` с локальными правками C158/C159. Статус SourceReviewed. Контракты HB/Studio не менялись. Владелец [проверок C159](../../TEST_TODO.md#c159--fg-02040610--syntheticnotrun) — Core QA.

FG-04/06. Для исполняемого SSA `CheckTransactionAddresses` выводит 32-битные маски и уточняет диапазон доказанного счётчика в теле цикла с учётом знака шага. `BankLayouts`, `RamScheduleProjection` и `TransactionFsmMaterializer.Ports` исключают передачу данных от записи к чтению одной фазы только при доказанном непересечении. Граф `RamMemorySchedule` и порядок фиксации записей сохранены. Отсутствие доказательства границ банка, раннее чтение и неверный такт фиксации дают отказ.

FG-02/10. Для локальных `uint` и `ulong` в CFG и помощниках одной Compilation поддержаны `/=` и `%=` на 2^k при 1 ≤ k < ширины типа и тождественных преобразованиях. Маски индексов FG-04 ограничены `uint`.

Для STA оба пути `CreateScheduledStep` сверяют исходный образ, его SHA-256 и BIR. `ValidateStaRetirement` проверяет три чтения, PC, аккумулятор и весь образ после записи. Принятый этап дополнительно требует совпадения байтов checkpoint и эффектов. Для аппаратного календаря владелец target должен предоставить параметры памяти 1R/1W с handshake без ожидания, немедленной записью, задержкой чтения и интервалом выдачи, а также частоту и профили FU адреса и следующего PC. Ближайший результат — кандидат `CreateSerial` с проверенным календарём, без расширения production admission.

Область правок — `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`, `BehavioralStateSnapshotTransitionInterpreter.Transaction.cs`, `TransactionBlockOrder.cs`, `TransactionMemoryVersions.cs`, `RamScheduleProjection.cs`, `TransactionFsmMaterializer.cs`, `PinnedStepSchedule.cs`, `RoslynScalarOperationFacts.cs`, `RoslynScalarEffectPreflight.cs`, `BehavioralScalarExpressionLowerer.cs`, `OwnedScalarExpressions.cs`, `RoslynBehavioralScalarControlFlowBuilder.cs`, `RoslynMemoryIndexDataflow.cs`, `RoslynMemoryAccessAnalysis.cs`, `TransactionBoundaryProjector.cs` и `TransactionHelperComposer.cs`.

`git rev-parse HEAD`, `git status --short` и `git diff --stat -- src` использованы для сверки ревизии и локальных правок. `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершилась без ошибок. Restore, build, тесты, runtime, RTL и qualification — NotRun.

## CWFG Functional C160 · FG-03/04/07/11

Редактор Codex Core. Core HEAD `b5fe14619115beb2c9c5296d08be0815acf84370` с локальными изменениями после C159. Межпроектные DTO и контракты прежние. Статус SourceReviewed. [Задания Core QA](../../TEST_TODO.md#c160--fg-03040711--syntheticnotrun) имеют статус Synthetic/NotRun.

В `TransactionFsmBir.cs` корневой цикл принимает отрицательные константы шага. Поддержка вложенных методов не менялась. `RoslynMemoryAccessAnalysis.cs` и `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` проверяют одно смещение счётчика `int` в пределах банка без переполнения. `TransactionBlockOrder.cs` различает смещения одного phi внутри фазы одной итерации. В `TransactionFsmMaterializer.cs` порты используют объединение возможных адресов по фазам и итерациям до 64 ячеек. Межитерационные зависимости и момент фиксации записи сохраняются.

В `RamWritebackSchedule.cs` проверяются уникальность региона каждого банка, глубина, смещение, порядок обращений, зависимости RAW/WAR/WAW и готовность адреса, условия и данных записи. Для переносимых значений проверяются цепочки phi по обоим входам заголовка. При локальном определении требуется точный порядок производителя. Зависимость от удерживаемого значения чтения остаётся в BIR и `PhaseOperations`, отдельной проверки по имени в проекции нет. В `ModuloScheduling.cs` расчёт нижней границы II учитывает циклы внутри компонент сильной связности.

`git rev-parse HEAD` вернул указанную ревизию. `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Restore, сборка, тесты, RTL, синтез, проверка частоты и квалификация — NotRun.

## CWFG Functional C161 · FG-03/04/07/11

Редактор Codex Core. Core HEAD `b5fe14619115beb2c9c5296d08be0815acf84370` с локальным diff после C160. DTO/wire contracts не изменялись. Статус SourceReviewed, [сценарии Core QA](../../TEST_TODO.md#c161--fg-03040711--syntheticnotrun) — Synthetic/NotRun.

`RamInductionAddress` восстанавливает только одно signed offset для unfolded full-BIR из checked phase-local SSA. Для default stride +1 пара write `A[i+2]` → read `A[i]` даёт RAW distance 2. Аналогичные доказанные отношения добавляются как explicit-distance RAW/WAR/WAW edges в certificate. Неизвестный адрес сохраняет fallback, backing serialization не меняется. Whole-image capture и commit edges остаются.

Для повторной проверки полных сертификатов с новыми рёбрами требуется пересчитать pins. Путь со слиянием заголовка использует прежнюю проекцию. Для физической квалификации FG-06 владельцы профилей цели должны предоставить параметры RAM и FU.

Файлы Core этапа C161 — `RamInductionAddress.cs` и `RamWritebackSchedule.cs`. Команда `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершилась с кодом 0. Сборка, restore, тесты, RTL, синтез, проверка частоты и квалификация — NotRun.

## CWFG Functional C162 · FG-03/04/07/11

Редактор Codex Core. Начальная ревизия `21d97530b24baa18d7b0efc9cd67d1f2d9caf58f` с локальными уточнениями C161 в документации. Проверяемый код C162 находится в `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b`. Статус SourceReviewed. Межпроектные схемы прежние. Входы и ожидаемые результаты переданы Core QA. [Сценарии C162](../../TEST_TODO.md#c162--fg-03040711--syntheticnotrun)

`RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `RamInductionAddress.cs` проверяют до 32 смещений счётчика. Каждый промежуточный результат должен укладываться в `int`, итоговое значение — в банк. `RamWritebackSchedule.cs` передаёт точные расстояния тела в проверку сертификатов полного BIR со слиянием заголовка и без него. Захват и фиксация полного образа банка остаются обязательными. Для повторной проверки сертификатов с новыми рёбрами требуется пересчитать pins. Целевые параметры RAM и FU по FG-06 остаются входом владельца профиля.

`git -c core.safecrlf=false diff --check 21d97530b24baa18d7b0efc9cd67d1f2d9caf58f -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, RTL и квалификация — NotRun.

## CWFG Functional C163 · FG-03/04/07/11

Редактор Codex Core. Core HEAD `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b` с локальными уточнениями C162 в документации. Статус SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c163--fg-03040711--syntheticnotrun)

`RamWritebackSchedule.Project` после проверки SSA и исходного порядка вызывает `RefinePhaseMemoryOrder` для полного BIR. `RamInductionAddress` доказывает пересечение по константам, смещениям одного счётчика и множествам ячеек банка глубиной до 64. При неизвестном адресе сохраняется возможный конфликт. После удаления лишних рёбер проверяется достижимость всех пар с возможным конфликтом в затронутой фазе. Зависимости по значениям и расстояния между итерациями сохраняются.

Проекция использует прежние порты, захват и фиксацию полного образа банка. Сертификат требует тот же граф, который восстанавливает проверяющий путь. Если граф изменился, повторная проверка требует нового digest pin. Целевые параметры RAM и FU по FG-06 остаются входом владельца профиля.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, RTL и квалификация — NotRun.

## CWFG Functional C164 · FG-03/04/07/11

Редактор Codex Core. Core HEAD `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b` с локальными изменениями C163/C164. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c164--fg-03040711--syntheticnotrun)

`RamInductionAddress.MinimumPositiveDistance` вычисляет ближайшее положительное расстояние для обращений в теле. Для смешанных пар проверяются кратность знаковому шагу и граница итерации попадания с учётом направления эффекта. Для доказанной константы отслеживаются локальное определение, копии и переносы по подтверждённому предшественнику. Неизвестный адрес не получает точного ребра.

`RamWritebackSchedule.Project` добавляет эти зависимости к календарю полного BIR со слиянием заголовка и без него. Фиксированный II и готовность захваченного образа проверяются существующим сертификатом. Резервирование портов, фиксация и граница retirement сохраняются. Для сертификатов с изменившимся графом требуется новый digest pin. FG-06 ждёт параметров RAM и FU от владельца целевого профиля.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, RTL и квалификация — NotRun.

## CWFG Functional C165 · FG-03/04/07/11

Редактор Codex Core. Core HEAD `2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b` с локальными изменениями C163–C165. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c165--fg-03040711--syntheticnotrun)

`RamWritebackSchedule.AddCarriedBankOrders` вызывается из полной проекции BIR. Он сверяет фактические назначения по тактам и заменяет концы доказанных рёбер эквивалентными физическими событиями. RAW идёт от захвата к чтению образа, WAR от чтения образа к захвату, WAW от фиксации к следующему захвату. При положительном II из ограничений `1 − d × II` для одной пары сохраняется наиболее строгое, с наименьшим достижимым расстоянием `d`.

Проверка сертификата требует точного размещения. Несовпадение тактов BIR и банка отклоняется. Порты, переносы SSA, порядок внутри фазы, захват и фиксация сохраняются. Replay изменившегося графа требует нового digest pin. Параметры RAM и FU для FG-06 остаются входом владельца целевого профиля.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, RTL и квалификация — NotRun.

## CWFG Functional C166 · FG-03/04/07/11

Редактор Codex Core. Ревизия `3f6383ebf583b89dacb95b77674c10c84e055d05` и локальный diff для формы `c-i`. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c166--fg-03040711--syntheticnotrun)

`RoslynMemoryAccessAnalysis.TryInductionAddress` и `CheckTransactionAddresses` допускают умножение на ненулевую константу `int` и вычитание индекса из константы в цепочке до 32 преобразований. Проверяются промежуточные крайние значения и итоговые границы банка. `TransactionAddressRange` учитывает шаг адресов в одной фазе. `RamInductionAddress.MinimumPositiveDistance` сопоставляет проходы по общим ячейкам и передаёт минимальную положительную разность в `AddCarriedBankOrders`. При неизвестном индексе действуют консервативные связи банка.

Резервирование портов, такты захвата и фиксации сохраняются в обеих проекциях заголовка. При изменении графа сертификата требуется новый digest pin. У владельца целевого профиля остаются параметры RAM и FU для FG-06. `git -c core.safecrlf=false diff --check 2dcba7ff56f3afe6b2ae9cfa23b153d6e943c74b -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, RTL и квалификация — NotRun.

## CWFG Functional C167 · FG-04 · M04

Редактор Codex Core. Начальная ревизия `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальными изменениями C167. SourceReviewed. Межпроектные схемы не менялись. [Сценарии Core QA](../../TEST_TODO.md#c167--fg-04--syntheticnotrun)

`OwnedConstantLookup.TryReadTable` проверяет постоянную длину скалярного SZ-массива от 1 до 256 и тип каждого элемента инициализатора. Без инициализатора `LowerConstantLookup` выдаёт нулевое значение и сохраняет однократное вычисление динамического индекса. Точный `System.Array.Length` складывается в константу для свежего или прослеженного локального массива. `PackedStateExecutableGraph` сохраняет проверку неизменности и идентичности хранилища на входах CFG. Закрытое статическое поле может использоваться для индексированного чтения по существующей проверке ссылок.

`TryUpperBound` оценивает встроенные `>>` и `>>>` с constant count согласно ширине операнда и masked count C#. Arithmetic shift требует известную неотрицательную верхнюю границу. Signed logical shift с ненулевым count обнуляет знак. Недоказанная граница индекса приводит к отказу.

Изменены `OwnedConstantLookup.cs`, `PackedStateExecutableGraph.cs` и `BehavioralScalarExpressionLowerer.cs`. Команда `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершилась с кодом 0. Restore, сборка и проверки — NotRun.

## CWFG Functional C168 · FG-04 · M04

Редактор Codex Core. Core `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальными изменениями C167/C168. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c168--fg-04--syntheticnotrun)

`OwnedConstantLookup.TryBind` принимает доказанную `.Length` как точный диапазон по тому же словарю хранилищ, который использует скалярный lowering. Встроенные `+`, `-`, `*` без checked и маска `&` уточняют диапазон индекса. Проверка выполняется по типу каждого арифметического узла и длине массива-получателя. Недоказанные границы возвращают отказ через `LowerConstantLookup`.

`LowerConstantLookup` вычисляет неконстантный индекс один раз, использует прямое чтение при единственном достижимом значении и сужает дерево select по обеим доказанным границам. Формат ROM и проверка его нумерации прежние. Команда `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершилась с кодом 0. Сборка, restore и проверки — NotRun.

## CWFG Functional C169 · FG-04 · M08

Редактор Codex Core. Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05`, локальный production diff C169; SourceReviewed, проверки/restore/build/runtime — NotRun. Межпроектный контракт не менялся. [Сценарии Core QA](../../TEST_TODO.md#c169--fg-04--m08--syntheticnotrun).

Точка входа — циклический маршрут в `RoslynBoundedRamMaterializer.cs`. `TransactionArrayCopy.cs` связывает точные формы `System.Array.Copy` с тремя и пятью аргументами для `byte[]`. `OwnedScalarExpressions.cs` передаёт распознанный вызов анализу памяти, а `TransactionLocalReceivers.cs` сохраняет идентичность локальных представлений банков. `RoslynMemoryAccessAnalysis.cs` проверяет диапазон каждой стороны в отчёте её канонического банка. При неоднозначном хранилище, выходе за границы или неподдержанной сигнатуре возвращается диагностика.

`TransactionBoundaryProjector.cs` читает все исходные байты в SSA до первой записи. `TransactionBoundaryMemoryProjection.cs` сверяет банк, позицию и смещение каждой ячейки с отчётом. Формат BIR прежний. Команда `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершилась с кодом 0. Для нового файла отдельно проверены пробелы в конце строк.

## CWFG Functional C170 · FG-04 · M08

Редактор Codex Core. Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05`, локальный production diff C166–C170; SourceReviewed, проверки/restore/build/runtime — NotRun. Межпроектный контракт не менялся. [Сценарии Core QA](../../TEST_TODO.md#c170--fg-04--m08--syntheticnotrun).

`RoslynMemoryAccessAnalysis.ArrayCopy` проверяет диапазон каждой стороны по фактам `LocalIndexMasks` на точке вычисления аргумента или по встроенному `&` с неотрицательной константой. Операнд маски может включать уже допущенное чтение из банка. `TransactionArrayCopy.IndexArguments` задаёт единый исходный порядок для анализа и lowering, включая переставленные именованные аргументы.

`TransactionBoundaryProjector` захватывает начальные смещения до чтений копии. BIR отдельно доказывает допустимость каждого сложения с номером байта, а `TransactionBoundaryMemoryProjection` сверяет ширину и относительное смещение диапазона в отчёте. Длина остаётся константой 0–16. Неизвестный диапазон или неоднозначный банк дают типизированный отказ. `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты и квалификация — NotRun.

## CWFG Functional C171 · FG-04 · M08

Редактор Codex Core. Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05`, локальный production diff C166–C171; SourceReviewed, проверки/restore/build/runtime — NotRun. Межпроектный контракт не менялся. [Сценарии Core QA](../../TEST_TODO.md#c171--fg-04--m08--syntheticnotrun).

`TransactionArrayCopy.TryBind` принимает dynamic count как `int &` с неотрицательной константной маской ≤16 и использует маску как доказанный верхний предел числа статических lanes. `ScalarArguments` выдаёт dynamic индексы и count в порядке фактических аргументов, включая именованные. `RoslynMemoryAccessAnalysis.ArrayCopy` применяет worst-case count к доказанным возможным offset и требует вмещения в backing extent отдельно для source и destination; возможные диапазоны отмечаются `IsPossibleRange`.

`TransactionBoundaryProjector` строит условие `номер < длина` для каждого байта и читает источник до первой записи назначения. В интерпретаторе неактивное чтение даёт ноль без обращения к массиву. Неактивная запись продвигает версию SSA, сохраняя значение байта и счётчик фактических записей. `TransactionBoundaryMemoryProjection` требует от отчёта пометку возможного доступа для обеих условных операций. В HWIR используются регистровые мультиплексоры, а календарь сохраняет резервирование портов по верхней границе.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Для нового исходника отдельно проверены пробелы в конце строк. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C172 · FG-04 · M08

Редактор Codex Core. Core HEAD `3f6383ebf583b89dacb95b77674c10c84e055d05` с локальными правками C166–C172. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c172--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow.cs` фиксирует возможные биты длины в исходной позиции аргумента. `TransactionArrayCopy.cs` проверяет максимум 16. `RoslynMemoryAccessAnalysis.cs` проверяет диапазон каждого банка по этому максимуму. `RoslynBoundedRamMaterializer.cs` передаёт общий CFG и таблицу границ, ключом которой служит объект вызова Roslyn. `TransactionBoundaryProjector.cs` требует совпадающую границу и формирует условные чтения и записи. Порты и фиксация сохраняются.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Новый исходник отдельно проверен на пробелы в конце строк. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C173 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальным уточнением в `RoslynMemoryIndexDataflow.cs`. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c173--fg-04--m08--syntheticnotrun)

`LocalIndexMasks` сохраняет числовую границу от 0 до 16 для локальных значений того же типа и объединяет известные границы максимумом. При неизвестном входе факт удаляется. `RoslynMemoryAccessAnalysis.ArrayCopy` передаёт наиболее точную доказанную границу в `TransactionArrayCopy.TryResolveCount`. Оба банка проверяются в штатном маршруте по одному максимуму. Условные чтения по-прежнему предшествуют записям. Версии SSA, порты и правила фиксации сохраняются.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C180 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C180. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c180--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow` обрабатывает частичные выходы, вложенные слияния и лексические области в штатном дереве возвратов. Анализ проводит максимум ранних возвратов отдельно от фактов продолжающегося пути. В общем суффиксе сохраняется максимум только для внешних локальных переменных с доказанной границей на каждом продолжающемся пути. Неизвестный результат любого возврата снимает доказательство. Ветви `switch` пока остаются вне этого анализа. Проверки обоих банков, порты и правила фиксации сохраняются.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C179 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C179. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c179--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow.ReturnUpperBound` анализирует двоичные деревья возвратов из `OwnedScalarExpressions.PlanGuardSequence`. Порядок совпадает со штатным lowering. Сначала обрабатывается продолжающаяся ветвь с переносом фактов внешних локальных переменных, затем общий суффикс и префикс узла. Отдельные выходы получают независимые наборы фактов. Неизвестный результат хотя бы одного выхода снимает числовую границу. Частичные слияния, `switch` и продолжения с вложенными выходами пока остаются вне этого доказательства.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C178 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C178. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c178--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow.HelperBlockUpperBound` использует `OwnedScalarExpressions.PlanChoice` для продолжающихся ветвей с простыми локальными присваиваниями и условием, прошедшим `Total`. Анализ начинает обе ветви с общей копии входных фактов и объединяет только внешние затронутые переменные максимумом. Отсутствие границы на одном пути удаляет факт. Тот же максимум используется для совместимых результатов `?:` с условием, прошедшим `Total`. Деревья раннего возврата и `switch` пока остаются вне этого доказательства. Проверки банков, порядок чтений и записей, порты и правила фиксации сохраняются.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C177 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C177. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c177--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow.HelperBlockUpperBound` анализирует прямолинейное тело из допущенного набора исходных функций. Локальные объявления, чистые типизированные инициализаторы и простые присваивания обрабатываются в исходном порядке до единственного завершающего `return`. Факты параметров и локальных значений привязаны к точным символам в отдельном наборе каждого вызова. При неизвестном результате присваивания прежний факт удаляется. Для условного управления и других неподдержанных операторов тело не даёт доказательства длины. Штатный lowering, проверка обоих банков, порты и правила фиксации сохраняются.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C174 · FG-04 · M08

Редактор Codex Core. Core HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173/C174 изменениями; SourceReviewed. Межпроектный контракт и DTO не менялись. [Сценарии Core QA](../../TEST_TODO.md#c174--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow.LocalIndexMasks` сохраняет числовые границы 0..16 отдельно от masks и передаёт их в `upperBounds` на фактической позиции аргумента. `UpperBound` прослеживает чистые локалы и parentheses, identity/numeric integral conversions, unchecked built-in `int`/`uint` `+`, `*`, `&`, а также compound `+=`, `*=`, `&=` только если `TransactionBoundaryProjector.LocalUpdate` принимает точный `int` target и чистый RHS. Addition/multiplication требуют обе числовые границы и результат не выше 16; `&` ограничивается любой доказанной стороной. Значения 4/8 после join и `2*n` дают 16, 2/4 и `n+1` дают 5. Narrowing/widening сохраняет proof только при допустимых source/destination integral shapes. PureIndexValue и общий transfer budget остаются gate; неизвестные/отрицательные входы, checked/lifted/user-defined формы и >16 не получают числового proof. Существующий mask fallback остаётся отдельным консервативным путём.

`RoslynMemoryAccessAnalysis.ArrayCopy` и projector сохраняют один worst-case count для обоих банков, аргументы вычисляются по source order, все reads идут до writes, а retirement/SSA и RAM reservations не меняются. Синтетические QA случаи помечены Synthetic/NotRun; actual capture, runtime, build, restore, production admission и qualification не подтверждены. No target pins required; no schema changed.

## CWFG Functional C175 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C175. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c175--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow.UpperBound` использует существующие правила lowering для сдвигов и беззнаковых степеней двойки. Деление уменьшает доказанный максимум, остаток ограничивается меньшим из максимума операнда и делителя минус один. Для `int` и `uint` сдвиг вправо не увеличивает доказанный неотрицательный максимум. При константном счётчике учитываются младшие пять бит. Сдвиг влево уточняет диапазон при результате до 16. `Array.Copy` проверяет оба банка по общей границе и сохраняет порядок аргументов, чтение до записи, порты и правила фиксации.

Команда `git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершилась с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C176 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C176. SourceReviewed. Межпроектные схемы прежние. [Сценарии Core QA](../../TEST_TODO.md#c176--fg-04--m08--syntheticnotrun).

`RoslynMemoryAccessAnalysis` передаёт в `LocalIndexMasks` набор допущенных исходных функций. Числовой анализ принимает точные статические вызовы из той же `Compilation` с одним возвращаемым выражением. Аргументы проверяются в исходном порядке и связываются с точными формальными параметрами по символу и типу. Вызовы получают отдельные факты, рекурсивный обход ограничен. При неизвестной границе действует существующий отказ профиля. Проверки обоих банков, порты и правила фиксации сохраняются.

`git -c core.safecrlf=false diff --check -- src docs/TEST_TODO.md docs/roadmap/RepairPlan/handoff-core-hb.md docs/roadmap/CWFunctionalGapPlan` завершился с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C181 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными изменениями C173–C181. SourceReviewed. Межпроектные схемы и владельцы не менялись. Вход — `RoslynMemoryIndexDataflow.cs`, `RoslynMemoryAccessAnalysis.cs` и план `OwnedScalarExpressions.PlanSwitch`; target pins для bounded semantic lowering не требуются. [Сценарии Core QA](../../TEST_TODO.md#c181--fg-04--m08--syntheticnotrun).

`HelperBlockUpperBound` направляет switch с return через `PlanGuardSequence`. `ReturnUpperBound` анализирует допустимые arms. `ApplySwitch` собирает доказанные значения возвратов, сливает только продолжающиеся `break` пути, учитывает no-match при отсутствии `default` и переносит лишь общий диапазон внешних локалов. Вложенные секционные ветви и lexical scopes проходят через ограниченный план. `RoslynMemoryAccessAnalysis.ArrayCopy` сохраняет отказ `InvalidDataException`, если count не доказан до 16. Обычная точка потребления проверяет доказанный count для обоих банков. Snapshot reads-before-writes, visible write и retirement не переопределялись.

Проверки ожидаемых BIR/refusal, обоих банков, перекрывающегося copy и retirement переданы Core QA. Build, restore, tests, runtime, qualification и фактический обмен не выполнены, статус для них NotRun.

## CWFG Functional C182 · FG-03/07/11 · M13/A17

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными изменениями C173–C182. SourceReviewed. Межпроектные схемы и pins не менялись. Вход — `RamInductionAddress.cs`, существующие `RamPhaseTransfer` из одного preheader, header и canonical primary latch. [Сценарии Core QA](../../TEST_TODO.md#c182--fg-030711--m13a17--syntheticnotrun).

`TryGetProgression` теперь может вывести signed scalar progression для дополнительного s32 header phi по константному preheader start и direct latch `Add`/`Subtract`. Phi inputs требуют одну проверенную пару одинакового non-null ordinal без конфликта входов других phi. Latch operand разрешается через ordered phase transfers и цепочки `Copy`/`UnaryPlus`. Финальный post-body update тоже проверяется на s32 overflow. Несколько latch входов, цепная recurrence и неподдержанные формы оставляют footprint unknown, сохраняя консервативные bank conflicts.

Вход C# проверяется в `TrySecondaryInductionExtent` через первичный CFG proof, две записи локальной переменной и отсутствие escape. Поддержан один невложенный цикл с прямым ходом от header к единственному безусловному latch, ненулевым unchecked шагом и использованием до обновления. Для BIR `CheckTransactionAddresses` заново восстанавливает progression из header phi и проверенного latch update, в том числе через входы локальных аргументов блоков. Корреляция внутри итерации использует общий домен заголовка после проверки каждого phi; если маска уже доказывает адрес, сохраняется её консервативный диапазон. При неподдержанном исходном или BIR входе сохраняется отказ допуска адреса.

Штатный downstream путь остаётся `Footprint` → `MayOverlapInPhase` / `MinimumPositiveDistance` → `RamWritebackSchedule.Create`. Для доказанного пересечения календарь использует существующие RAW/WAR/WAW edges и физические endpoints. QA должен отдельно сверить same-cycle placement, capture/forwarding и retirement. Изменений DTO или межпроектного формата нет. Build, restore, tests, runtime, qualification и pins не подтверждены. C182 QA — Synthetic/NotRun.

## CWFG Functional C183 · FG-03 · C07

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C183. SourceReviewed. Межпроектные схемы и pins не менялись. [Сценарии Core QA](../../TEST_TODO.md#c183--fg-03--c07--syntheticnotrun).

`TransactionBoundaryProjector` сначала привязывает исходные отчёты памяти к точным CFG блокам, затем `NormalizeReturns` соединяет обычные раздельные возвраты общим синтетическим эпилогом. Результат и каждый persistent state slot получают входы по исходным блокам. Для каждого банка проверяются выходные версии всех возвратов. Одинаковая версия наследуется, разные версии соединяются memory phi. Ограничение 32 блока включает эпилог. Несогласованные selectors, state commits, memory exits и превышение лимита дают отказ проекции.

`RoslynBoundedRamMaterializer` пересчитывает `EdgeCeiling` по размеру нормализованного тела для capture, отложенного FSM и прямого построения. Исходные эффекты остаются в исходных блоках. Core QA должен сверить видимость памяти и state retirement, а также replay после восстановления. Build, restore, tests, runtime и qualification — NotRun. QA — Synthetic/NotRun.

Для C181–C183 на указанном HEAD и локальном diff команда `git -c core.safecrlf=false diff --check -- src docs` завершилась с кодом 0. Сверка исходников выполнена ведущим агентом и субагентами, проверки исполнения остаются NotRun.

## CWFG Functional C184 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C184. SourceReviewed. Межпроектные схемы и pins прежние. [Сценарии Core QA](../../TEST_TODO.md#c184--fg-03040711--m13a17--syntheticnotrun).

`TrySecondaryInductionExtent` проверяет один невложенный CFG цикл с несколькими безусловными latch. Для вторичного s32 локала требуется единственное начальное значение и одинаковый ненулевой unchecked шаг на каждом latch, без дополнительных записей и escape. Обращение должно предшествовать обновлению. Проверяется отсутствие переполнения последнего шага.

`CheckTransactionAddresses` независимо восстанавливает прогрессию из точных входов header phi и ordered обновлений всех latch. Общий домен итераций связывает доказанные адреса при проверке конфликтов. Портовый планировщик и FSM используют диапазоны и `RequiredReadOrders`. Фиксированная writeback-проекция по-прежнему требует один latch. Проверка физической видимости и retirement передана Core QA. Build, restore, tests, runtime и qualification — NotRun.

## CWFG Functional C185 · FG-04 · M08

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C185. SourceReviewed. Межпроектные схемы и pins прежние. [Сценарии Core QA](../../TEST_TODO.md#c185--fg-04--m08--syntheticnotrun).

`RoslynMemoryIndexDataflow` учитывает поддержанные составные обновления локалов исходных функций при доказательстве длины `Array.Copy`. Для встроенных unchecked Int32 операций применяются Add, Multiply, And, Or, Xor и Subtract с нулевым правым операндом. Сдвиги и беззнаковые деление и остаток на степень двойки сверяются с правилами lowering. Инкремент требует доказанной границы меньше 16. Декремент и неизвестное обновление снимают числовой факт. Битовый диапазон остаётся консервативным.

Штатный вызов проверяет оба банка по доказанной общей границе. При неизвестном count или выходе за 16 действует существующий отказ. Проверки BIR, перекрывающегося копирования и retirement переданы Core QA. Build, restore, tests, runtime и qualification — NotRun.

Передача результата мутации отличена от вычисления обычного выражения. Вложенное или postfix-обновление не применяется повторно к уже обновлённому локалу. При неизвестном эффекте снимаются битовый и числовой факты. QA включает вложенное деление и postfix-форму.

## CWFG Functional C186 · FG-03/07 · C06

Редактор Codex Core. Core `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C186. SourceReviewed. Межпроектная схема и pins прежние. [Сценарии Core QA](../../TEST_TODO.md#c186--fg-0307--c06--syntheticnotrun).

`TransactionFsmBir.SourceLimit` принимает ограниченный Add/Sub с константой над маской одного формального входа или расширенным byte/sbyte. Проверяется диапазон без переполнения signed Int32. Для Add поддержаны оба порядка операндов. `TransactionLoopBound.Derive` восстанавливает точный ordinal, тип и порядок из BIR. `RamControlBinding` независимо сверяет фактическую операцию HWIR и вычисленный максимум. `BoundInput` сохраняет ordinal единственного входа. Динамический убывающий цикл сохраняет прежний отказ.

Штатный путь проходит исходный CFG, BIR и проверку физического контроллера. Изменений DTO нет. QA должна сверить границы, число проходов и отказ при несогласованных входах. Build, restore, tests, runtime и qualification — NotRun.
Для C184–C186 на указанном HEAD с локальными изменениями команда `git -c core.safecrlf=false diff --check -- src docs` завершилась с кодом 0. Статус SourceReviewed, проверки исполнения остаются Synthetic/NotRun.

## CWFG Functional C187 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C187. SourceReviewed. Изменений межпроектных DTO, схем и pins нет. [Core QA](../../TEST_TODO.md#c187--fg-03040711--m13a17--syntheticnotrun).

Исходный CFG доказывает первичный и дополнительный signed Int32 счётчики одного заголовка. BIR независимо восстанавливает упорядоченные Add/Sub, умножение на литерал и Copy/UnaryPlus. Проверка крайних значений каждого узла исключает скрытое переполнение. `RamInductionAddress` передаёт прогрессии в анализ пересечений и минимального положительного расстояния. Staged поддерживает согласованные безусловные latch, fixed-II сохраняет один latch. Физические issue/capture и retirement определяют порядок видимости и forwarding.

При разных циклах, переменном множителе и недоказанном промежуточном диапазоне составное доказательство отсутствует. QA проверяет RAW/WAR/WAW и противоположные шаги. Build, restore, tests, runtime и qualification — NotRun.

## CWFG Functional C188 · FG-03/07 · C06

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a` с локальными C173–C188. SourceReviewed. Схема BoundInput и pins прежние. [Core QA](../../TEST_TODO.md#c188--fg-0307--c06--syntheticnotrun).

Штатный путь исходного CFG, BIR и комбинаторного HWIR независимо проверяет цепочку до восьми Add/Sub/Mul с константой над одним маскированным или расширенным узким входом. Проверяются интервалы каждого узла и конечный предел, порядок операндов и ordinal. Динамическое убывание и неподдержанные физические формы сохраняют отказ. Build, restore, tests, runtime и qualification — NotRun.

Для C187–C188 на указанном HEAD и локальном diff команда `git -c core.safecrlf=false diff --check -- src docs` завершилась с кодом 0. Исходники сверены ведущим агентом и субагентами, проверки исполнения остаются Synthetic/NotRun.

## C189 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C173–C190. SourceReviewed. Исходный CFG, BIR и календарь проверяют j_next=i+c, i−c, c−i или i, точный заголовок и j0=T(i0−stride). Проверяются порядок первичного обновления и signed Int32 границы последнего latch. Staged требует согласованности всех latch, fixed-II требует один latch. Физические issue/capture, forwarding и retirement определяют видимость. Отказы сохраняются для несовпадающего seed, post-update, overflow, alias и преобразования latch. [QA](../../TEST_TODO.md#c189--fg-03040711--m13a17--syntheticnotrun).

## C190 · FG-03/07 · C06

Редактор Codex Core. Тот же HEAD и локальные изменения. SourceReviewed. SourceLimit раскрывает ранее вычисленный уникальный standalone Int32 локал того же блока в цепочку C188. Мутация, ref escape, compound assignment, ветвление и другой блок сохраняют отказ. BIR/HWIR сохраняют независимые проверки формы и ordinal. [QA](../../TEST_TODO.md#c190--fg-0307--c06--syntheticnotrun).

## C191 · Proposed / Blocked · multi-formal runtime bound

Редактор Core Orchestration/Frontend. Core HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C173–C190. Studio HEAD `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, Integration/Contracts чисты. HB HEAD `4668d3c5d703f5174e45fc088645304fa18f500d`, HardwareBridge чист, прямого loop reader нет.

V1 `RamLoopBound.BoundInput int?` и `RamControlBinding` со схемой `circuitweave.ram-loop-bound/v1` представляют один ordinal. Studio `CSharpHlsRamLoopReader.Read` требует v1, `CSharpHlsRamStructuralReport.ReadLoopWitness` читает типизированный LoopWitness с UnmappedMemberHandling.Disallow. Предлагаемый v2 ещё не реализован. Нужен точный отсортированный набор различных bound input ordinals, независимая проверка диапазона BIR/HWIR по точным идентичностям и сохранение доменов digest request/snapshot/BIR/HWIR/RTL/allocation/lineage. Лимиты остаются 65536 логических шагов, 32–64 фазы и 1 MiB reader. Предлагаемый профиль содержит ограниченные выражения двух формальных входов.

Core владеет RamLoopBound.cs, TransactionFsmBir.cs, TransactionLoopBound.cs, RamControlBinding.cs и применимой схемой exporter/structural report. Studio Integration владеет указанными reader и structural report. Прямые вызовы Read(witnessBytes,allocationBytes,lineageBytes,maximumEnabledEdges) и structural Read. Недостающий вход Studio — ReaderReady для v2 и решение по совместимости/capability structural result. До согласования writer и новые флаги не активируются, v1 и типизированный отказ сохранены. C191 отделён от target pins FG-06.

Проверки C189–C190 — Synthetic/NotRun. Build, restore, tests, runtime и qualification — NotRun.

## CWFG Functional C192 · FG-03/07 · C06

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C173–C190 и C192. SourceReviewed. [Core QA](../../TEST_TODO.md#c192--fg-0307--c06--syntheticnotrun).

`TransactionFsmBir.SourceLimit`, `TransactionLoopBound.Derive` и `RamControlBinding.ValidatePhysical` проверяют Add/Sub двух выражений от одного формального входа. На каждом уровне проверяются границы Int32 и принадлежность обеих ветвей одному параметру. Схема v1 сохраняет единственный ordinal. Несовпадающие входы, переменное умножение и недоказанная форма дают штатный отказ. C191 ожидает решения Studio Integration по reader v2. Проверки исполнения Synthetic/NotRun.

Для C189, C190 и C192 команда `git -c core.safecrlf=false diff --check -- src docs` завершилась с кодом 0. Сборка, restore, тесты, runtime и квалификация — NotRun.

## CWFG Functional C193 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C193 source/BIR/calendar. SourceReviewed; `Synthetic/NotRun`. Независимые исходный анализ, BIR и календарь расширяют связанное recurrence до цепочки из максимум 8 вторичных phi. Точный заголовок, seed, transfer identity, порядок latch и signed Int32 границы остаются обязательными; циклы, overflow, невалидный seed и неоднозначное latch завершаются отказом. Профильный пример: `i=0..3`, `j0=4; j_next=i+5`, `k0=3; k_next=j`, обновление `k` → `j` → `i`. Календарь учитывает зависимости старых значений, положительное расстояние адресного конфликта, физические issue/capture, forwarding, видимость записи и retirement. [Core QA](../../TEST_TODO.md#c193--fg-03040711--m13a17--syntheticnotrun). Build, restore, tests, runtime и qualification — NotRun.

## CWFG Functional C194 · FG-03/07 · C06

Редактор Codex Core. HEAD `1be695d8634f2449c4db915860065c867899975a`, локальные C194 source/BIR/HWIR. SourceReviewed; `Synthetic/NotRun`. Один formal input и вложенная внешняя `& literal` допускаются только после доказательства полного внутреннего выражения и всех signed Int32 промежуточных диапазонов; после этого результат ограничен `[0, mask]`. Direct masks остаются поддержаны; multiple formal inputs, unsupported operation, overflow и неподходящая физическая форма сохраняют типизированный отказ. Прямой вызов проходит через source `SourceLimit`, BIR `TransactionLoopBound.Derive` и `RamControlBinding.ValidatePhysical`; schema v1 и единственный BoundInput ordinal не меняются. [Core QA](../../TEST_TODO.md#c194--fg-0307--c06--syntheticnotrun). Build, restore, tests, runtime и qualification — NotRun.

Для C193–C194 на указанном HEAD и локальном diff команда `git -c core.safecrlf=false diff --check -- src docs` завершилась с кодом 0. Независимая сверка исходников выполнена. Для C193 при отсутствии доказательства сохраняется консервативный конфликт либо отказ допуска адреса, если нет независимого доказательства маской.

## CWFG Functional C195 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `1be695d8634f2449c4db915860065c867899975a`; локальные изменения C173–C196 включают C195 source/BIR/calendar. SourceReviewed; `Synthetic/NotRun`. Межпроектный DTO и schema не менялись. Source analysis допускает отдельный trip-0 seed и affine tail, связанный с точным заголовком и latch через aligned source. `TransactionBlockOrder.TailFirst` хранит tail отдельно от `First`; calendar вычисляет точные address overlap и минимальную положительную distance. QA vectors: `j0=2, j=i, i=0..3` → `2,0,1,2`, self `d=3`; `j0=0` → `0,0,1,2`, `d=1`; one trip seed 3, latch 5, depth 4 → only cell 3. Cross vector `j=3,5,6,7`, `k=2,3,4,5` has `j[0]=k[1]=3`, `d=1`. In-bank exceptional seed is valid when source alignment is proven; out-of-bank seed, wrong latch order, overflow or a separate recurrence without alignment proof fall back conservatively. Staged requires proof for each latch; fixed-II remains single-latch. Direct path is source CFG analysis → BIR calendar → bank-conflict/dependence scheduling and retirement. Core QA inputs are recorded in [TEST_TODO C195](../../TEST_TODO.md#c195--fg-03040711--m13a17--syntheticnotrun). Build, restore, tests, runtime, qualification and physical pins remain NotRun/not required for this source-level proof.

## CWFG Functional C196 · FG-03/07 · C06

Редактор Codex Core. Тот же Core HEAD, локальные изменения включают C196 source/BIR/HWIR. SourceReviewed; `Synthetic/NotRun`. Contracts and schema unchanged. Signed Int32 `>>` preserves arithmetic semantics; a negative literal shift count is lowered as its exact signed constant, and physical validation uses `ashr32_mask5` with low five count bits. Expected bounds: `(input & 255) >> 33` → max 127; `((input & 7) >> -1) + 1` → max 1. Variable shift count, invalid signedness/type/width or opcode mismatch retains typed refusal. Direct path is `BehavioralScalarExpressionLowerer` → `TransactionLoopBound.Derive` → `RamControlBinding.ValidatePhysical`. Core QA vectors and refusals are in [TEST_TODO C196](../../TEST_TODO.md#c196--fg-0307--c06--syntheticnotrun). Build, restore, tests, runtime and qualification remain NotRun.

## CWFG Functional C198 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `3a658c45104a24dddb0474f4afb2d6c8136be53f`; commit source diff reviewed. SourceReviewed; `Synthetic/NotRun`. No schema/DTO changes. `TransactionFsmBir.SourceLimit`, `TransactionLoopBound.Derive` and `RamControlBinding.ValidatePhysical` accept signed Int32 left shift with literal count masked to five bits only when widened extrema stay within Int32. `(input & 7) << 2` gives `[0,28]`; count 32 acts as zero; count −1 masks to 31 and overflows for a nonzero input, preserving typed refusal. Physical validator checks `shl32_mask5` in the required bitcast/wrap envelope. Direct path is source bound → ordered BIR bound → physical RAM validator. See [Core QA C198](../../TEST_TODO.md#c198--fg-0307--c06--syntheticnotrun). Build, restore, tests, runtime and qualification remain NotRun.

Для C195–C198 команда `git -c core.safecrlf=false diff --check -- src docs` завершилась с кодом 0. C198 проверен read-only через `git show 3a658c45104a24dddb0474f4afb2d6c8136be53f`; whitespace проверен после записи документации.

## CWFG Functional C197 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf` и локальный C197 diff в `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `RamInductionAddress.cs`. Статус `SourceReviewed`, QA `Synthetic/NotRun`. `TransactionAddressRange.SecondSeed` хранит второе исключительное значение отдельно от `TailFirst`. `CheckTransactionAddresses` повторно доказывает диапазон по упорядоченному SSA, а `RamInductionAddress` независимо выводит конфликты из операций и переносов фаз для `RamWritebackSchedule`. Профиль ограничен одним заголовком, до восьми связанных phi и двумя исключительными начальными значениями. Staged допускает согласованные latch, fixed-II требует один. Проверяется signed Int32 результат последнего latch. В footprint входят только адреса исполняемых итераций. Вне доказанного профиля проверка адреса выдаёт типизированный отказ, а календарь сохраняет консервативный порядок банка.

Синтетический вектор `i=0..4; j0=4; k0=2; k=j; j=i` даёт `j=[4,0,1,2,3]`, `k=[2,4,0,1,2]` без совпадений внутри итерации. Ожидаемые расстояния `j→k = 1`, `k→k = 4`, `k→j = 3`. В full-BIR календаре RAW использует capture→forwarded read, WAR read→capture, WAW commit→capture. Последний latch выставляет pending, следующий разрешённый фронт записывает его в банк не позже `cw_done`. Этот порядок сверён по исходникам обычного и folded профилей. Для локального профиля целевые pins не требуются, внешние схемы и флаги не менялись. Build, restore, тесты, runtime и qualification остаются `NotRun`. [Core QA C197](../../TEST_TODO.md#c197--fg-03040711--m13a17--syntheticnotrun).

Проверка рабочего diff от ревизии до C197 командой `git -c core.safecrlf=false diff 3a658c4 --check -- src docs` завершилась с кодом 0.

## CWFG Functional C200 · FG-04 · M08

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`, локальное изменение в `src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. `SourceReviewed`; Core QA scenarios `Synthetic/NotRun`. General root CFG numeric transfer recognizes only a standalone unchecked, builtin, non-lifted Int32 `++` statement on a same-typed local. Numeric analysis reads the prior fact and may establish a post-update bound up to 16, while the possible-bit fact remains conservative. Checked increment, decrement, consumed increment expression, unknown incoming paths and alias/ref mutation do not produce this transfer. Direct path is local mask/upper-bound CFG → captured `Array.Copy` count use → bounded lane projection and guards in `TransactionArrayCopy`/`TransactionBoundaryProjector`. Source-order argument evaluation and snapshot read-before-write remain the expected consumer behavior. No DTO, schema, target pins or flags changed. No exact focused runner or command is assigned. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C200](../../TEST_TODO.md#c200--fg-04--m08--syntheticnotrun).

## CWFG Functional C199 · FG-04 · M08

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local changes in shared `OwnedScalarExpressions.cs` planner and `RoslynScalarEffectPreflight.cs` consumer. Status `SourceReviewed`; Core QA vectors `Synthetic/NotRun`. `SwitchSections` binds a terminal same-switch `goto case/default` to the exact Roslyn `ILabelSymbol` and recursively expands acyclic section chains into existing statement representation. Count analysis and scalar lowering share the planner; preflight accepts only exact branch objects returned by this proof. A pinned source-owned helper in the same Compilation is checked through its bound call as an `Array.Copy` count. Cycle, unresolved target, conditional/nested transfer outside the supported terminal form, guarded pattern destination, declarations in participating sections, and expansion-budget excess refuse. No schema, DTO or target pin changes. Exact runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C199](../../TEST_TODO.md#c199--fg-04--m08--syntheticnotrun).

## CWFG Functional C201 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`; Core QA vectors `Synthetic/NotRun`. One nonnegative signed Int32 literal is combined by OR/XOR with a recursively proven nonnegative bound from the same formal ordinal. C#, BIR and physical validation independently compute the interval envelope and enforce the loop cap. Expected examples are `(input & 3) | 8` → `[8,11]` and `(input & 7) ^ 4` → conservative `[0,7]`. Unsupported type/form, negative literal/source range, overflow or over-limit result refuse. The validator does not bind semantic OR-versus-XOR identity when both forms yield the same conservative maximum. `ClockedRegisterSystemVerilogEmitter` has `or` and `xor` lowering by source review; RTL and equivalence remain `NotRun`. No schema, DTO, flags or target pins changed. Exact focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C201](../../TEST_TODO.md#c201--fg-0307--c06--syntheticnotrun).

Combined source and documentation whitespace verification completed with exit code 0: `git -c core.safecrlf=false diff --check -- src docs`. No build, restore, tests or RTL execution ran.

## CWFG Functional C204 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `1e96f098bc13d809d5580a79049090aa5f1631bf`; local changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs`, and `RamControlBinding.cs`. Status `SourceReviewed`; QA vectors `Synthetic/NotRun`. No schema, DTO, flags, target pins or cross-project contract changed. For one signed Int32 formal and exact folded signed literal count, source analysis, ordered BIR and physical validation agree on `>>>` with five-bit masked count. Nonzero count accepts the full formal range and an earlier proven same-block local alias; count zero keeps the ordinary signed interval proof. Expected ranges: `input >>> 20` → `[0,4095]`, `input >>> -1` → `[0,1]`, `(input & 255) >>> 33` → `[0,127]`. Full signed Int32 with effective count 0 or 16 refuses at the loop cap. BIR shape is ordered `Reinterpret` → `ShiftRight` → `Reinterpret`; HWIR requires signed bitcast → `lshr32_mask5` → unsigned bitcasts with matching origin and formal ordinal. Unsupported form/count/identity or cap excess preserves typed refusal. No production admission, runtime, RTL execution or qualification claim; focused runner is not identified. [Core QA C204](../../TEST_TODO.md#c204--fg-0307--c06--syntheticnotrun).

`git -c core.safecrlf=false diff --check -- src docs` completed with exit code 0 after this documentation update. No build, restore, tests or runtime ran.

## CWFG Functional C202 · FG-04 · M08

Редактор Codex Core. Core HEAD `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d`; C202 source diff reviewed in the shared working tree. Status `SourceReviewed`; QA vectors `Synthetic/NotRun`. No schema, DTO, flags, target pins or cross-project contract changed. Root CFG numeric joins use minimum lower facts and maximum upper facts. A standalone unchecked built-in non-lifted signed Int32 decrement of a same-typed local is accepted only with incoming lower fact ≥1 and known upper fact ≤16, and uses the old fact for the transfer through `LowerLocalIncrement`. The same bound pairing is carried through source-owned helper branches, switch alternatives, early returns and lexical continuations. For `n=(input & 15)+1; --n`, the bound is `[0,15]`; return-zero paths lower the caller minimum, while a helper whose returns are all at least one preserves that lower bound. Zero/unknown lower fact, unknown/over-limit upper fact, checked decrement, ref/alias mutation and consumed decrement value retain typed refusal. A count without proof remains rejected; this is not a general rejection of standalone signed arithmetic. The direct consumer is the established `Array.Copy` count projection and lane guard; expected capture/read-before-write snapshot ordering remains. Exact focused runner is not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C202](../../TEST_TODO.md#c202--fg-04--m08--syntheticnotrun).

## CWFG Functional C203 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d`; local source diffs in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`, and `RamInductionAddress.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO, target pins or flags changed. The profile admits one recurrence dependency multiplied by a nonzero signed Int32 literal in either operand order, optionally combined with signed literal addition/subtraction. Source, BIR and calendar prove each raw multiply and final RHS against actual body endpoints and final latch; exact predecessor/old-phi order is required. Staged accepts only equal transforms across its latches; fixed-II remains single-latch. For `i=2..5`, `j0=1`, `j_next=2*i-3` before `i++`, body addresses `[1,1,3,5]` have footprint `{1,3,5}`, final latch 7 and self distance 1. Companion `q=2*i-3` produces `[1,3,5,7]`, overlap `t=0`, `q→j` distance 1 and no positive `j→q` dependence. One trip `int.MaxValue*i+3` must refuse on raw multiply overflow even if unchecked wrap gives 1. Negative multiplier, reversed subtraction, signed stage overflow and scaled C197 exceptional-source cases remain typed refusal/conservative conflict absent exact proof. Existing enabled-edge writeback visibility, forwarding and retirement checks remain in scope; this documentation does not claim their runtime verification. Exact focused runner is not identified; build, restore, tests, runtime, qualification and physical pins remain `NotRun`. [Core QA C203](../../TEST_TODO.md#c203--fg-03-04-07-11--m13a17--syntheticnotrun).
## CWFG Functional C205 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `61214961903d6f99810414956c6d39ffa3aa32b6`, with base `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d` and local C205/C206 source changes. Files are `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`, and `RamInductionAddress.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO, flags or target pins changed. The profile supports an ordered chain of up to eight dependent recurrence stages: nonzero literal multiplication, constant add/subtract and reverse subtraction. It requires the exact old phi and signed Int32 proof after each stage. Source and BIR normalized stage sequences must match, while the calendar proves the corresponding latch chain. For `i=0..4`, `j0=1`, `j_next=((2*i+1)*3)-2`, body addresses are `[1,1,7,13,19]`, footprint `{1,7,13,19}`, final latch 25 outside the footprint and self dependence distance 1. Companion `q=6*i+1` overlaps at `t=0`, with `q→j` distance 1 and no positive `j→q` dependence. The first overflowing intermediate multiply refuses even if a later unchecked stage would wrap into range. More than eight stages, reordered old phi, unequal staged latch transform chains, variable/zero factors or signed stage overflow refuse or retain conservative conflicts. Staged latches require equal transforms; fixed-II remains single-latch. Enabled-edge visibility, forwarding and retirement remain QA requirements; no runtime/qualification claim. Exact focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C205](../../TEST_TODO.md#c205--fg-03-04-07-11--m13a17--syntheticnotrun).

## CWFG Functional C206 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `61214961903d6f99810414956c6d39ffa3aa32b6`, with base `d51ffc3f30c570c6e8fe3d39fa0d58ac8a00507d` and local C205/C206 source changes. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO, flags or target pins changed. Signed Int32 unary complement and negate remain distinct in source/BIR/physical validation. `(~input) & 7` accepts a bare exact signed formal under an outer cap-proving mask and has maximum 7. `12 - ~(input & 3)` gives `[13,16]`; `-((input & 7) - 8)` gives `[1,8]` when the entire negate operand excludes `Int32.MinValue`. A possible `Int32.MinValue` at the negate input rejects before a later mask, as in `(-(((input & 1) - 2147483647) - 1)) & 7`; this is an interval proof, not an unchecked-overflow inference. Physical complement uses signed `not`; negate uses existing signed `sub(0,x)`. Unsupported shape/type/signedness or intermediate range retains typed refusal. Exact focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C206](../../TEST_TODO.md#c206--fg-03-07--c06--syntheticnotrun).

## CWFG Functional C208 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local cleanup. Source changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs`, and `RamControlBinding.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO, flags or target pins changed. Source CFG, BIR and HWIR independently support signed Int32 OR/XOR with two dynamic operands when each recursively proves a nonnegative range from the same exact formal ordinal. The result uses a mask envelope containing every bit through the highest plausible set bit. `(input & 3) | ((input & 3) << 3)` and the corresponding XOR both conservatively yield `[0,31]`; existing literal cases retain a tighter result where available. Mixed ordinals, possible negative operands, type/width/signedness mismatch, unsupported shape and cap excess preserve typed refusal. No production admission/runtime claim; focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C208](../../TEST_TODO.md#c208--fg-03-07--c06--syntheticnotrun).

Static whitespace checks passed: `git -c core.safecrlf=false diff --check -- src docs` and `git -c core.safecrlf=false diff 85e400633489891c8343d78c5da06d0d2221265f --check -- src docs`. No build, restore, tests, runtime or qualification ran.

## CWFG Functional C209 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local proof changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs`, and `RamControlBinding.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO, flags, pins or admission relaxation changed. All three source/BIR/HWIR analyzers carry optional possible-bit positions from nonnegative literal `&` through certified signed Int32 shifts `<<`, `>>`, and `>>>`, including masked counts and effective zero. OR/XOR union known positions and use the contiguous mask fallback when positional data is absent. Sign, evaluation order, intermediate overflow and exact witness `Maximum` remain checked; arithmetic and complement discard positional information. `(input & 3) | ((input & 3) << 3)` and corresponding XOR produce positions `0b00011 ∪ 0b11000`, maximum 27 (`[0,27]`) rather than the prior contiguous `[0,31]`; `((input & 2) << 33) | 1` has upper bound 5. A changed previously saved wider bound requires regenerated report/certificate under the applicable pins. No schema change. No runtime, production admission or qualification claim; focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C209](../../TEST_TODO.md#c209--fg-03-07--c06--syntheticnotrun).

## CWFG Functional C210 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local C209/C210 proof changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs`, and `RamControlBinding.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO or pins changed. Signed Int32 dynamic AND requires both operands independently proven nonnegative from the same exact formal. It intersects MayBits (or the established contiguous-mask fallback) and bounds the result maximum by both operand maxima and the numeric intersected mask value; lower bound is zero. `(input & 13) & ((input & 7) << 1)` intersects masks 13 and 14 to maximum 12; `(input & 13)` and `(13 & input)` preserve literal AND order equivalence through source/BIR/HWIR. `((input & 13) & ((input & 7) << 1)) | 2` gives maximum 14. Possibly negative operand, mixed ordinal, type/width/signedness mismatch or physical maximum mismatch retains typed refusal. No schema change, runtime or admission claim; focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C210](../../TEST_TODO.md#c210--fg-03-07--c06--syntheticnotrun).

### Core · C211–C214 · проверка исходников

Редактор Codex Core. На `2b4ab22` с локальными правками C213/C214 выполнены `git -c core.safecrlf=false diff --check -- src docs` и `git -c core.safecrlf=false diff 85e4006 --check -- src docs`, оба кода выхода 0. По исходникам `HardwareCompiler.Writeback.cs` захватывает итоговое значение на latch, подставляет pending при чтении и записывает его на следующем активном фронте. Проверка последней записи совместно с done и остановкой enable передана Core QA. Build, restore, tests, runtime и qualification — `NotRun`.

## CWFG Functional C213 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local `RamInductionAddress.cs` changes. Status `SourceReviewed`, QA `Synthetic/NotRun`. No schema, DTO or pins changed. The calendar resolves ordered signed s32 primary induction expressions through copies, unary plus and literal Add/Sub/Multiply, with a 32-node limit. Each stage checks first and last body endpoints, and the primary induction checks the next value. The final literal mask may be sparse and must be within bank depth. Finite horizon overlap and directed distances feed the existing `RamWritebackSchedule` phase and carried order consumers. For `i=0..7`, `(2*i+1)&5` gives `[1,1,5,5,1,1,5,5]` and self distance 1. `(i+1)&3` to `i&3` gives distance 1 and the reverse gives 3. Unknown sources, unbound transfers, out-of-range masks and overflow preserve conservative ordering. Capture, forwarding, commit and retirement remain QA requirements. Focused runner selection belongs to Core QA. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C213](../../TEST_TODO.md#c213--fg-03040711--m13a17--syntheticnotrun).

## Core QA build evidence · CS0136/C215 · BuildConfirmed Debug

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local C214/C215 and name-scope fixes. The Core owner ran the authorized builds with `--no-restore`. Initial Roslyn compilation reported two CS0136 errors in `TransactionLoopBound.cs` at lines 235 and 259. The enclosing arithmetic `amount` was renamed to `literalAmount` in `TransactionLoopBound.cs` and `TransactionFsmBir.cs`. The reviewed changes also use `scalarArgument` in `TransactionBoundaryProjector.cs` and `shiftAmount`, `maximumBits`, `provenRange` in `RamControlBinding.cs`.

| Command | Result |
| --- | --- |
| `dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` | Exit 0, 0 errors, 1148 warnings |
| `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` | Exit 0, 0 errors, 1047 warnings |
| `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` | Exit 0, 0 errors, 1896 warnings |
| `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225a2358a81b3ac5147fee5b93643355ae17` | Exit 0, 0 errors, 6114 warnings, 25.73 s |

`BuildConfirmed` applies to the named projects in Debug at `2b4ab22` plus local changes and to the CLI rerun at `58aa225`. CS0136 did not recur in the successful builds. C215 remains `SourceReviewed` with QA vectors `Synthetic/NotRun`. Tests, runtime, qualification and restore remain `NotRun`. [Core QA build evidence](../../TEST_TODO.md#core-qa-build-evidence--cs0136c215--buildconfirmed-debug).

## CWFG Functional C218 · FG-04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216/C217/C218 changes. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.TryGetRing` resolves ordered signed SSA through copies and transfers. Supported constant AND/OR/XOR in either operand order normalize to `((source & mask) ^ flip) + offset`. Nonnegative lane additions may sit outside the bitwise expression when the result fits the bank. Depth is at most 64 and periodic distance checks use at most 3 plus 2 periods, or 131 samples. Source range analysis and BIR mask operations preserve evaluation order. `RamWritebackSchedule` consumes same-phase overlap and positive distance for phase and carried order.

For `i=0..7`, `(i&3)+4` and `(i&3)|4` coincide in each phase and repeat at distance 4. `(i&3)^1` to `i&3` has minimum positive distance 1. `(i&3)|1` has self distance 1. Proven disjoint low/high lanes may be separated. Unknown layouts retain baseline order and do not establish disjointness. No schema or target pins changed.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216/C217/C218 changes. Exit 0, 0 errors, 2059 warnings, 9.14 s. `BuildConfirmed` applies to this CLI Debug build. Functional vectors remain `Synthetic/NotRun`. Tests, runtime, qualification and restore remain `NotRun`. [Core QA C218](../../TEST_TODO.md#c218--fg-040711--m13a17--syntheticnotrun).

## CWFG Functional C217 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216/C217 changes. Status `SourceReviewed`. `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs` independently prove dynamic signed Int32 XOR for two strictly negative operands of the same exact formal. Complementing both operands preserves XOR. The proof combines possible bits derived from complemented signed minima to give a conservative nonnegative interval. `(~(x & 7)) ^ (~(x & 3))` and `(~(x & 3)) ^ (~((x & 1) << 2))` both yield `[0,7]`. Mixed signs, mixed formals, dynamic negative OR and physical shape or maximum mismatch retain typed refusal. Existing literal and nonnegative profiles remain in force.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216/C217 changes. Exit 0, 0 errors, 2195 warnings, 8.30 s. `BuildConfirmed` applies to this CLI Debug build. Functional vectors remain `Synthetic/NotRun`. Tests, runtime, qualification and restore remain `NotRun`. [Core QA C217](../../TEST_TODO.md#c217--fg-0307--c06--syntheticnotrun).

## CWFG Functional C216 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216 changes in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`, `TransactionBlockOrder.cs` and `RamInductionAddress.cs`. Status `SourceReviewed`. The source and executable SSA proofs carry a third exceptional visit before the affine tail. `TransactionAddressRange` keeps `SecondSeed`, `ThirdSeed` and `TailFirst`. Calendar `VisitDistance` covers the finite prefix and periodic or affine tails. For periodic tails, same-phase checks use at most 3 plus one period of samples and positive-distance checks at most 3 plus two periods, each period ≤64. Sparse masks retain raw low-six-bit residue.

For `i=0..5`, `k0=3`, `j0=1`, `z0=2`, old-value updates `z=j`, `j=2*k+i`, `k=i` give `z=[2,1,6,1,4,7]` and `z&3=[2,1,2,1,0,3]`, self distance 2. One or two trips have no positive self distance. Three and four give 2. More than three exceptional visits or signed stage and final latch overflow retain refusal or conservative ordering. The existing writeback consumer uses the calendar for phase and carried order. Visibility and retirement remain QA requirements. [Core QA C216](../../TEST_TODO.md#c216--fg-03040711--m13a17--syntheticnotrun).

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local changes. Exit 0, 0 errors, 3207 warnings, 19.53 s. `BuildConfirmed` applies to the CLI Debug build. Functional vectors remain `Synthetic/NotRun`. No focused C216 runner was identified. Tests, runtime, qualification and restore remain `NotRun`. [Build evidence](../../TEST_TODO.md#c216-cli-debug-build-evidence).

The subsequent CLI Debug build with C216 and C217 local changes passed with 0 errors and 2195 warnings in 8.30 s. The command and scope are recorded in [C217](#cwfg-functional-c217--fg-0307--c06).

For an unknown carried address, `RamWritebackSchedule.Build` adds no derived `EffectOrder` edge. The baseline edges remain read→capture `Control(0,0)`, capture→read `Value(1,1)`, capture→commit `Value(1,0)` and commit→capture `Control(1,1)`. Missing proof leaves the baseline order in force. Full bank mode has no additional target pins in this local profile.

## CWFG Functional C215 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local `RamInductionAddress.cs` changes. Status `SourceReviewed`, QA `Synthetic/NotRun`. The common progression resolver proves masked secondary signed Int32 phi with up to two exceptional visits and a periodic tail. It checks ordered SSA samples and retains the raw low-six-bit residue for sparse-mask carries. Finite-horizon overlap and directed distances feed the existing `RamWritebackSchedule` ordering consumers. For `i=0..7`, `k0=3`, `k_next=i`, `j0=1`, `j_next=2*k+i` using old values, `j&3` gives `[1,2,1,0,3,2,1,0]` and self distance 2. Two trips have no positive distance. Three give 2. Unknown inputs or overflow retain conservative ordering. The C212 sparse-mask restriction describes the earlier profile. No schema or pins changed. [Core QA C215](../../TEST_TODO.md#c215--fg-03040711--m13a17--syntheticnotrun).

Core QA reviewed the CS0136 name changes in `TransactionBoundaryProjector.cs`, `RamControlBinding.cs`, `TransactionFsmBir.cs` and `TransactionLoopBound.cs`. The authorized Debug builds above succeeded without CS0136. Further functional checks remain `Synthetic/NotRun`. [QA record](../../TEST_TODO.md#cs0136--core-qa-recheck--buildconfirmed-debug).

## CWFG Functional C214 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `2b4ab221e30dbad9dd468b05cddc751a91b93cb2` plus local changes in `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`, QA `Synthetic/NotRun`. No schema, DTO or pins changed. Source, BIR and HWIR independently prove two signed Int32 operands from one exact formal. Four Int64 corner products determine the conservative interval. Each product interval must fit Int32 before an outer mask is applied. The source and BIR share the frontend `ProductBounds` helper. Physical validation independently reconstructs the interval and checks the exact witness maximum. `(x & 7) * (x & 3)` yields `[0,21]`. `((x & 7) - 4) * ((x & 3) - 2)` yields `[-6,8]` and `((x & 3) - 4) * ((x & 1) - 2)` yields `[1,8]` as intermediate ranges. Products discard positional-bit information. Mixed formals, incompatible types, intermediate overflow or mismatched physical maximum retain typed refusal. Final loop cap remains enforced. [Core QA C214](../../TEST_TODO.md#c214--fg-03-07--c06--syntheticnotrun). Build, restore, tests, runtime and qualification remain `NotRun`.

## CWFG Functional C212 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core `374378cbe755d6fa1b3adcd5c908c45c84b67678` includes the calendar change in `RamInductionAddress.cs`. Matrix and [Ф04](../CWFunctionalGapPlan/04-loop-banking.md#c212--fg-03-04-07-11--m13a17--finite-low-mask-induction-rings) landed at `2b4ab221e30dbad9dd468b05cddc751a91b93cb2`, plus local example corrections and QA intake. Core internal, existing schema and pins. SourceReviewed. Exact primary s32 phi AND a low constant mask, either operand order, certified continuing body, checked ordered transfers/copies and signed induction through final latch. Ring capacity is a power of two within bank depth ≤64. The finite calendar compares two periodic sequences or one ring with a constant/affine footprint and up to two prefix exceptions. `RamWritebackSchedule.RefinePhaseMemoryOrder` preserves unknown conflicts, `AddCarriedBankOrders` assigns the nearest positive distance to physical endpoints when proven. Existing capture, forwarding and pending commit timing apply. FG-06 target pins remain with Core HWIR validator and target consumer. [Core QA C212](../../TEST_TODO.md#c212--fg-03-04-07-11--m13a17--syntheticnotrun) owns Synthetic/NotRun vectors. Build, restore, tests, runtime and qualification NotRun.

## CWFG Functional C211 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `0a840f90349ec17604135c120ff9fa3b59b9fa06` plus local BIR/HWIR proof changes in `TransactionLoopBound.cs` and `RamControlBinding.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO or pins changed. Signed Int32 dynamic AND admits two operands independently bound to one exact formal when at least one is proven nonnegative. It intersects MayBits; when a negative-capable operand lacks positional precision, use `uint.MaxValue`, not its signed maximum. Cap the result maximum by the intersected mask and every nonnegative operand maximum; the lower bound is 0. `(~input) & (input & 7)` yields `[0,7]`; `((input & 7) - 4) & ((input & 3) << 1)` yields `[0,6]`. Two possibly negative operands, mixed formal ordinals, intermediate overflow or a changed physical envelope/maximum retain typed refusal. Literal AND and strict OR/XOR remain unchanged. No schema or runtime claim; focused runner not identified. Build, restore, tests, runtime and qualification remain `NotRun`. [Core QA C211](../../TEST_TODO.md#c211--fg-03-07--c06--syntheticnotrun).

Static whitespace checks passed: `git -c core.safecrlf=false diff --check -- src docs` and `git -c core.safecrlf=false diff 0a840f90349ec17604135c120ff9fa3b59b9fa06 --check -- src docs`. No build, restore, tests, runtime or qualification ran.

Static whitespace checks passed: `git -c core.safecrlf=false diff --check -- src docs` and `git -c core.safecrlf=false diff 85e400633489891c8343d78c5da06d0d2221265f --check -- src docs`. No build, restore, tests, runtime or qualification ran.

## CWFG Functional C207 · FG-03/04/07/11 · M13/A17

Редактор Codex Core. Core HEAD `85e400633489891c8343d78c5da06d0d2221265f` plus local C207 source/BIR/calendar changes in `RoslynMemoryAccessAnalysis.cs`, `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`, and `RamInductionAddress.cs`. Status `SourceReviewed`; QA `Synthetic/NotRun`. No schema, DTO, flags or target pins changed. The aligned bounded postfix admits at most two distinct signed Int32 old phi values from one header and at most eight ordered Add/Sub/Mul stages total; multiplication requires a nonzero literal, reverse subtraction is allowed, and each path has recursion depth at most 8. Slope stages are capped at ±`uint.MaxValue`. Signed Int32 is checked at actual first, second, penultimate and last input samples; the last sample is the RHS for the final latch. Source exceptional samples are limited to one and destination samples to two. Exact source IDs and ordered expression identity must match across staged latch transforms; BIR compares computed prefix samples across staged latches too. Fixed-II keeps the existing one-latch rule. For `i=0..4; k0=3; k_next=i; j0=1; j_next=2*k+i` before both updates, `k=[3,0,1,2,3]`, `j=[1,6,1,4,7]`, footprint `{1,4,6,7}`, final j latch 10 outside the footprint and j self distance 2. Reverse-subtraction form `j_next=7-(2*k+i)` is also an expected synthetic vector. Companion `q=3*i+1` has `[1,4,7,10,13]`, overlaps at `t=0`, `q→j` minimum positive distance 2, and no positive `j→q` dependence. Third phi, variable/zero factor, two-prefix source, signed overflow, reordered old phi, reassociation or unequal staged latch transform refuses or retains a conservative conflict. Calendar visibility, delayed latch/writeback, forwarding and retirement remain QA requirements; no runtime claim. Exact focused runner not identified. Build, restore, tests and runtime remain `NotRun`. [Core QA C207](../../TEST_TODO.md#c207--fg-03-04-07-11--m13a17--syntheticnotrun).

## CWFG Functional C219 · FG-04/06/11 · M11/M13

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216–C219. Status `SourceReviewed`, QA `Synthetic/NotRun`. `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` propagates Must/May bits across nonwrapping nonnegative constant addition using carry bounds, and across XOR using guaranteed and possible bits. `TransactionBlockOrder.PossibleCells` and `MayOverlap` provide the proof to `TransactionFsmMaterializer.Ports` and `RequiredReadOrders`. Unknown addresses retain baseline ordering. Full bank scheduling remains separate.

`((i&3)+4)` gives {4,5,6,7}; `((i&1)|4)^5` gives {0,1}. `((i&3)+1)` gives a conservative mask without an exact set or distance claim. QA includes negative inputs, overflow, competing guards, phi widening and pending commit visibility. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216–C219. Exit 0, 0 errors, 1148 warnings, 5.36 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C219](../../TEST_TODO.md#c219--fg-040611--m11m13--syntheticnotrun).

## CWFG Functional C220 · FG-04/06/07/11 · M11/M13/A17

Редактор Codex Core. Core HEAD `58aa225a2358a81b3ac5147fee5b93643355ae17` plus local C216–C220. Status `SourceReviewed`, QA `Synthetic/NotRun`. The executable address analysis transfers Must/May bits through literal ShiftLeft with count masked by 31. The RAM ring resolver composes shifts with masks and fixed suffix bits, retaining no original bits after 32 cumulative positions. Unknown counts retain conservative baseline ordering.

For `i=0..7`, `(i&3)<<1` and `((i&3)<<1)|1` occupy disjoint even/odd cells and each repeats at distance 4. `(i<<1)&6` matches the first layout. Counts 33 and -31 act as 1, and 32 acts as 0. The overlap and distance proof feeds the existing scheduling path. Full bank scheduling, visibility and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216–C220. Exit 0, 0 errors, 3207 warnings, 11.78 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C220](../../TEST_TODO.md#c220--fg-04060711--m11m13a17--syntheticnotrun).

## CWFG Functional C221 · FG-04/06/07/11 · M11/M13/A17

Редактор Codex Core. Core HEAD `58aa225` plus local C216–C221 at build time. Current source review at `6c02fa2` plus working changes. Status `SourceReviewed`, QA `Synthetic/NotRun`. Executable address analysis propagates Must and May independently through signed Int32 right shift, including sign replication. Literal counts are masked by 31. The RAM ring resolver admits projections into bits 0..5 with a proved in-bank result. Unknown counts and unsupported projections retain baseline ordering.

For `i=0..7`, `(i>>1)&3` visits [0,0,1,1,2,2,3,3] with self distance 1. `((i>>1)&3)<<1` and `i&6` agree in this profile. The existing overlap and distance consumers remain in place. Full bank scheduling, visibility and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `58aa225` plus local C216–C221. Exit 0, 0 errors, 6114 warnings, 13.27 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C221](../../TEST_TODO.md#c221--fg-04060711--m11m13a17--syntheticnotrun).

Повторная инкрементальная сборка той же командой на Core `6c02fa2` с локальными правками документации завершилась за 1,21 с. Код выхода 0, ошибок 0, предупреждений в этом запуске 0. Счётчик относится к повторной сборке. Сценарии зависимостей, forwarding и retirement остаются `Synthetic/NotRun`.

## CWFG Functional C222 · FG-04/06/07/11 · M11/M13/A17

Редактор Codex Core. Core HEAD `6c02fa2` plus local C222/C223. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress` projects signed right-shift bits through the mask when they refer to actual operand bits. It preserves three exceptional visits, folds invariant tail bits and replays affine stride modulo 2^32. Periods ≤1024 are supported, or the entire finite tail must fit within 1024 visits. Sign replication and unsupported projections retain baseline ordering.

For `i=0..1023`, `(i>>6)&3` and `(i>>8)&3` have self distance 1 and periods 256 and 1024. Overlap and directed distances feed the existing scheduling path. Full bank scheduling, visibility and retirement require separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `6c02fa2` plus local C222/C223. Exit 0, 0 errors, 2059 warnings, 4.71 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C222](../../TEST_TODO.md#c222--fg-04060711--m11m13a17--syntheticnotrun).

## CWFG Functional C223 · FG-03/07 · C06

Редактор Codex Core. Core HEAD `6c02fa2` plus local C222/C223. Status `SourceReviewed`, QA `Synthetic/NotRun`. `TransactionFsmBir.cs`, `TransactionLoopBound.cs` and `RamControlBinding.cs` prove dynamic signed Int32 left/right shifts from the same formal. A direct signed Int32 count formal is supported. Check interval endpoints for at most 32 masked count residues and discard possible-bit precision. Mixed formals, left-shift overflow and dynamic unsigned right shift refuse.

`(x&7)<<(x&3)` gives [0,56]; `(x&7)>>x` gives [0,7]. The authorized CLI Debug build and its limits are recorded under C222. [Core QA C223](../../TEST_TODO.md#c223--fg-0307--c06--syntheticnotrun).

## CWFG Functional C225 · FG-03/07 · C06

Редактор Codex Core. Код C222–C225 находится в `a79896303e7582dae8211d38c5a969fbb762d657`. `TransactionFsmBir.cs` и `TransactionLoopBound.cs` используют общий расчёт диапазонов сдвига, а `RamControlBinding.cs` независимо повторяет его по физическим входам. Динамический `>>>` требует один и тот же формальный вход. Проверяются выравнивание типов, порядок SSA и физический максимум. В C224 пропуск длинного участка проверяет длину оставшегося блока до сложения индексов. Календарь проверяет отмену на границах блоков и периодически внутри обхода.

Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` для `6c02fa2` с правками C222–C225 завершилась с кодом 0, 0 ошибок, 4188 предупреждений, 11,10 с. `BuildConfirmed` относится к CLI Debug. Функциональные сценарии, runtime, qualification и restore остаются `NotRun`. [Core QA C225](../../TEST_TODO.md#c225--fg-0307--c06--syntheticnotrun)

Повтор той же команды на `a79896303e7582dae8211d38c5a969fbb762d657` с локальными правками документации завершился с кодом 0, 0 ошибок, 6114 предупреждений, 13,30 с.

## CWFG Functional C224 · FG-04/06/07/11 · M11/M13/A17

Редактор Codex Core. Core HEAD `6c02fa2` plus local C222–C224. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.BlockEnd` bounds runs of constant projected cells in a monotone signed affine tail. `TryGetRing` admits long periods when at most 64 aligned blocks are crossed. Three exceptional visits remain separate. `VisitDistance` examines the first two partner periods and last partner period in each block to preserve directed distances. Other profiles retain baseline ordering.

For `i=0..4095`, `A=(i>>10)&3` and `B=A^2` have no same-phase overlap. Both directed minimum positive distances are 1025 at 2049 or more visits, with no cross-access distance at 2048. Check descending and negative inputs, the 64/65-block boundary and prefix transitions. Visibility, forwarding and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `6c02fa2` plus local C222–C224. Exit 0, 0 errors, 2059 warnings, 4.63 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C224](../../TEST_TODO.md#c224--fg-04060711--m11m13a17--syntheticnotrun).

## CWFG Functional C226 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226/C227. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress` retains sign-replicated address bits separately for terminal signed right shifts. It folds a constant tail sign or includes bit 31 in the bounded period/block proof. Existing finite horizon and 64-block limits remain. Unknown profiles retain baseline ordering.

For `i=0..7`, `A=(((i-5)>>31)&3)` and `B=A^3` have no same-phase overlap and both directed distances are 1. Check also a sign-only threshold at 2048 over 4096 visits. Visibility, forwarding and retirement need separate evidence. [Core QA C226](../../TEST_TODO.md#c226--fg-04060711--m13a17--syntheticnotrun).

## CWFG Functional C227 · FG-04/06/07/11 · M11

Редактор Codex Core. Core HEAD `a798963` plus local C226/C227. Status `SourceReviewed`, QA `Synthetic/NotRun`. `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` enumerates allowed low-five-bit shift counts from Must/May and combines per-residue bit transfers. Signed right shifts replicate sign bits independently. `PossibleCells`, `MayOverlap` and materializer ports consume conservative bounds. Unknown proofs retain baseline.

`((x&7)<<(x&3))` gives Must=0, May=63; `((x&7)<<((x&1)|2))` gives May=60. These bounds do not prove exact modulo distances. QA covers phi widening and pending last writes. No schema or target pin changes. [Core QA C227](../../TEST_TODO.md#c227--fg-04060711--m11--syntheticnotrun).

The authorized `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226/C227 returned exit 0, 0 errors, 3207 warnings, 7.87 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`.

## CWFG Functional C228 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C229. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.PeriodicShift.cs` resolves ordered value/count SSA and exact same-phase logical reinterpret nodes. Optional outer literal AND/OR/XOR is applied before checking bank depth ≤64. Three prefix visits remain explicit. The common power-of-two tail period must fit 1024, or the full horizon must fit 1027. Unknown layouts retain baseline.

For `i=0..7`, `A=(i&3)<<(i&1)` visits [0,2,2,6,0,2,2,6], `Q=i&3`. A→Q has distance 1, Q→A distance 3 and A self distance 1. Full bank scheduling and retirement require separate evidence. [Core QA C228](../../TEST_TODO.md#c228--fg-04060711--m13a17--syntheticnotrun).

## CWFG Functional C229 · FG-04/06/07/11 · M11

Редактор Codex Core. Core HEAD `a798963` plus local C226–C229. Status `SourceReviewed`, QA `Synthetic/NotRun`. Roslyn CountMust follows Int32 literal AND/OR/XOR within depth 8 and the existing budget. Together with May it limits shift residues, feeding address cell proofs and materializer read orders. `(x&63)>>((x&1)|4)` has residues 4 and 5 and fits depth 4. No exact distance follows from these masks alone.

The same enabled clock holds live/pending/PC/`cw_done` on stalls. The forwarded image may be visible pending commit. Fused exit PC may assert with capture, whereas `cw_done` is on the return-to-idle edge. Physical commit may coincide with done, not the earlier exit PC. Last-write, stall and reset behavior remain QA work. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C229. Exit 0, 0 errors, 2196 warnings, 5.71 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C229](../../TEST_TODO.md#c229--fg-04060711--m11--syntheticnotrun).

The final incremental run of the same CLI Debug command after removing the duplicate using returned exit 0, 0 errors, 1047 warnings, 2.63 s. The 2196 warnings above belong to the preceding build. `BuildConfirmed` applies to the final CLI Debug configuration only. Functional vectors remain `Synthetic/NotRun`.

## CWFG Functional C230 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C231. Status `SourceReviewed`, QA `Synthetic/NotRun`. The periodic resolver collects tail count residues before projecting observed value bits. Signed right shift retains sign dependency only for selected replicated bits. Logical right shift has no sign fill. Prefix visits remain explicit. The common period must fit 1024 or the entire finite horizon must fit 1027.

For `i=0..2047`, `A=((i>>(i&3))&7)` has count period 4, low-six-bit value demand, common period 64 and self distance 1. [Core QA C230](../../TEST_TODO.md#c230--fg-04060711--m13a17--syntheticnotrun).

## CWFG Functional C231 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C231. Status `SourceReviewed`, QA `Synthetic/NotRun`. Literal addition and subtraction, including reverse subtraction, expand the observed bits for carries and borrows. The resolver replays wrapping Int32 operations and checks final bank bounds. Existing operand range proof and baseline fallback remain required.

A and A+8 are disjoint at depth 16 for the C230 vector. For `i=0..7`, `((A+1)&2)` visits [0,0,0,0,0,2,2,0]. Full bank scheduling, visibility and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C231. Exit 0, 0 errors, 1047 warnings, 3.44 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C231](../../TEST_TODO.md#c231--fg-04060711--m13a17--syntheticnotrun).

## CWFG Functional C232 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C232. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.PeriodicShift.cs` recursively resolves shift values and counts up to four levels, sharing 512 walk nodes and 32×(3+1024) samples. Prefix visits remain exact and only tail values may be masked. Signed inner values are Int32. The period is bounded by 1024 or the whole finite horizon by 1027. Final cells must fit depth ≤64. Unknown proofs retain baseline.

`((i >> ((i>>1)&3))&7)` has common period 64 for `i=0..2047`. `((i>>(1<<(i&1)))&7)` visits [0,0,1,0,2,1,3,1] for `i=0..7` and has period 32 over the longer profile. `(((i-4) >>> ((i&1)|30)) << (i&1)) & 7` visits [3,2,3,2,0,0,0,0]. Visibility and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C232. Exit 0, 0 errors, 2059 warnings, 6.23 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C232](../../TEST_TODO.md#c232--fg-04060711--m13a17--syntheticnotrun).

## CWFG Functional C233 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C233. Status `SourceReviewed`, QA `Synthetic/NotRun`. `TryGetPeriodicExpression` composes signed SSA operands through Add/Subtract/Multiply and AND/OR/XOR. Arithmetic observes lower bits for carry, borrow and partial products. Replay wraps Int32 and preserves operand order. Three prefix visits remain exact. The tail period must fit 1024 or the entire finite horizon must fit 1027. Shared recursion and work limits and final bank depth ≤64 remain in force. Unknown proofs retain baseline.

For `i=0..7`, `A=(i&3)<<(i&1)`, `B=(i&1)<<(i&1)`, `R=(A+B)&15`, `Q=(i+1)&3`: R=[0,4,2,8,0,4,2,8], no same-phase overlap, R→Q distance 3 and Q→R distance 1. `(B-A)&15` repeats [0,0,14,12]; `(A*B)&15` repeats [0,4,0,12]. Full bank scheduling, visibility and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C233. Exit 0, 0 errors, 1047 warnings, 2.27 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C233](../../TEST_TODO.md#c233--fg-04060711--m13a17--syntheticnotrun).

## CWFG Functional C234 · FG-04/06/07/11 · M11/M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C234. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.PeriodicCondition.cs` resolves Boolean constants, copies, negation and six signed Int32 comparisons. The Select proof combines the condition and both signed arms using the maximum period. Three prefix visits remain exact, with the existing work budgets and 1024-period/1027-horizon bounds. Unknown conditions and unsupported phases retain baseline.

Roslyn memory index analysis uses the existing same-Compilation exact owned-helper binding and numeric proof for nonnegative intervals with upper bound ≤16. It intersects the dense envelope with the existing mask. For `static int Pick(int i) => (i&1)==0 ? (i&3) : ((i&3)|4);`, `bank[Pick(i)]` at depth 8 yields A=[0,5,2,7] repeating. With Q=(i+1)&3 for i=0..7, no same-phase overlap occurs; A→Q distance is 3 and Q→A distance is 1. Direct ternary may become a CFG phi. General diamonds, visibility and retirement need separate evidence. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C234. Exit 0, 0 errors, 2046 warnings, 8.07 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C234](../../TEST_TODO.md#c234--fg-04060711--m11m13a17--syntheticnotrun).

## CWFG Functional C235 · FG-04/06/07/11 · M13/A17

Редактор Codex Core. Core HEAD `a798963` plus local C226–C235. Status `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.PeriodicCondition.cs` proves signed affine relational comparisons through ordered SSA and finds a single tail switch by binary search. Three prefix visits remain exact. Both Select arms must pass the existing unsegmented proof. The segmented calendar checks periodic, moving affine and aligned-block windows across boundaries, retaining directed ordering. General CFG diamonds and equality extensions remain outside this profile.

For `Pick(i) = i<2048 ? (i&3) : ((i&3)|4)` and the opposite lane over `i=0..4095`, no same-phase overlap occurs and both directed distances are 4. Check descending and short-prefix cases, stalls and pending-write retirement separately. No schema or target pin changes.

The Core owner ran `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Debug --no-restore -clp:ErrorsOnly -v:minimal` at `a798963` plus local C226–C235. Exit 0, 0 errors, 2059 warnings, 6.02 s. `BuildConfirmed` applies to this CLI Debug build only. Functional vectors, tests, runtime, qualification and restore remain `NotRun`. [Core QA C235](../../TEST_TODO.md#c235--fg-04060711--m13a17--syntheticnotrun).

## C236 · FG-04/06/07/11 · M01/M11/M13/A17

Редактор Codex Core. Core HEAD `a79896303e7582dae8211d38c5a969fbb762d657` с локальными C226–C235 и C236. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns Roslyn index proof and `RamInductionAddress` calendar. Pure conditional indices preserve both arms in the source bound. The calendar supports seven segmented Select nodes and 32 Boolean nodes per predicate, including affine equality and nested Boolean predicates. Both arms must have independent footprint proofs. General CFG diamonds retain baseline ordering. No schema, pins or writer activation changes. FG-06 replay remains blocked on target/certificate pins owned by target and verification owners.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree only. Build, restore, tests, runtime, integration and qualification remain `NotRun`. [C236 QA](../../TEST_TODO.md#c236--fg-04060711--m01m11m13a17--syntheticnotrun).

## C237 · FG-02/04/10 · T11/M01

Редактор Codex Core. Core HEAD `a79896303e7582dae8211d38c5a969fbb762d657` с локальными C226–C237. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns Roslyn scalar facts, behavioral lowering, transaction composition, bounded HWIR lowering and index bounds. Positive power-of-two signed Int32/Int64 division and remainder preserve truncation toward zero through sign bias. Local compound updates require identity conversions and initialized by-value locals. Nonnegative Int32 masks provide a tighter index transfer. No cross-project schema, pins or writer activation changes. General division and MinValue/-1 remain outside this extension.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree only. Build, restore, tests, runtime and qualification remain `NotRun`. [C237 QA](../../TEST_TODO.md#c237--fg-020410--t11m01--syntheticnotrun).

## C238 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `a79896303e7582dae8211d38c5a969fbb762d657` с локальными C226–C238. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns `RamInductionAddress.cs` and `RamInductionAddress.PeriodicShift.cs`. The footprint composes bounded signed operations and Select arms, with 12 operation nodes and 7 segmented Select nodes. Calendar windows preserve both directions and validate final cells at the actual depth. Missing proofs retain conservative ordering. FG-06 replay requires approved target and certificate pins. No external schema, writer or target pin changes.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C238 QA](../../TEST_TODO.md#c238--fg-0711--a12m13a17--syntheticnotrun).

## C239 · FG-04/07/11 · M01/A12/M13/A17

Редактор Codex Core. Core HEAD `a79896303e7582dae8211d38c5a969fbb762d657` с локальными C226–C239. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns Roslyn index Must/May transfer, transaction address interpretation and `RamInductionAddress` demand propagation. Constant products, carries and borrows retain conservative bounds. A wide affine intermediate may feed a bounded masked address with nested Select. Actual final depth remains checked. Existing proof budgets and baseline refusal remain. No schema, writer or target pin changes. FG-06 replay remains blocked on approved target and certificate pins.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C239 QA](../../TEST_TODO.md#c239--fg-040711--m01a12m13a17--syntheticnotrun).

## C240 · FG-04/07/11 · M01/A12/M13/A17

Редактор Codex Core. Core HEAD `a79896303e7582dae8211d38c5a969fbb762d657` с локальными C226–C240. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns Roslyn ProductMask, transaction MultiplyBits and the composed RAM footprint. Signed Int32 dynamic multiplication retains conservative Must/May bits with up to eight possible multiplier row bits in the transaction proof. Wider dynamic input returns unknown. Final depth and calendar proof remain required. FG-06 replay remains blocked on approved target and certificate pins. No external schema or writer activation changes.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C240 QA](../../TEST_TODO.md#c240--fg-040711--m01a12m13a17--syntheticnotrun).

## C241 · FG-07/11 · M13/A12/A17

Редактор Codex Core. Core HEAD `554982b57a80610b81a678cdd92e13d28d5b587f` с локальными изменениями документации. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns `RamInductionAddress.cs` and its dependent phi proof. Unique-predecessor transfers and ordered copies are checked by Peel with 32 steps. The transform supports four sources and eight stages, with 256 calls per expanded phi tree. Cycles, unsupported arithmetic and signed overflow retain conservative ordering. No external schema, writer or target pin changes. FG-06 replay remains blocked on approved target and certificate pins.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C241 QA](../../TEST_TODO.md#c241--fg-0711--m13a12a17--syntheticnotrun).

## C242 · FG-04/07/11 · M01/A12/M13/A17

Редактор Codex Core. Core HEAD `548001531b3daa05a8d3af6598be100de55e64a1` с локальными изменениями. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns Roslyn index bit bounds, transaction address interpretation and RAM footprint. Complement exchanges inverted May/Must; unchecked Int32 negation wraps. Final depth and proof budgets remain enforced. No external schema or target pin changes. FG-06 replay remains blocked on approved pins.

## C243 · FG-10/02/04 · T11/M01

Редактор Codex Core. Core HEAD `548001531b3daa05a8d3af6598be100de55e64a1` с локальными изменениями. `SourceReviewed`, QA `Synthetic/NotRun`. Signed Int32/Int64 negative constant powers of two, including MinValue, use magnitude bias and quotient sign reversal. BIR, transaction and bounded HWIR paths require built-in matching types; compound updates require identity conversions. Masked nonnegative index transfer applies to remainder only. Zero, -1 and general division retain existing rules. No external schema or writer activation changes.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C242 QA](../../TEST_TODO.md#c242--fg-040711--m01a12m13a17--syntheticnotrun) and [C243 QA](../../TEST_TODO.md#c243--fg-100204--t11m01--syntheticnotrun).

## C244 · FG-04/07/11 · M01/A12/M13/A17

Редактор Codex Core. Core HEAD `548001531b3daa05a8d3af6598be100de55e64a1` с локальными C242–C244. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryAccessAnalysis and transaction address interpretation. Both secondary induction proofs now permit four sources and 256 calls per tree, matching the C241 calendar profile. Depth below eight, cycle rejection, signed bounds and existing calendar limits remain. No schema or writer activation changes. FG-06 replay requires approved target and certificate pins.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. `git diff --check a798963 -- src/CircuitWeave.Orchestration/RamInductionAddress.cs src/CircuitWeave.Frontend.Roslyn/Behavioral` returned exit 0. Build, restore, tests, runtime and qualification remain `NotRun`. [C244 QA](../../TEST_TODO.md#c244--fg-040711--m01a12m13a17--syntheticnotrun).

## C245 · FG-04/07/11 · M01/A12/M13/A17

Редактор Codex Core. Core HEAD `548001531b3daa05a8d3af6598be100de55e64a1` с локальными C242–C245. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns Roslyn dependent transforms, transaction address interpretation and RAM phi progression. Unary negation and complement normalize to subtraction from 0 and -1, consuming one stage. Affine predicates check all five signed points without wrapping. Four sources, eight stages, 256 calls and 32-step Peel remain bounded. MinValue negation overflow retains conservative refusal. No external schema or writer activation changes. FG-06 replay requires approved target and certificate pins.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C245 QA](../../TEST_TODO.md#c245--fg-040711--m01a12m13a17--syntheticnotrun).

## C246 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `31171a0f7f7b42bb753e78604b44d787606a68f9` с локальными изменениями. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns `RamInductionAddress.cs` and `.PeriodicCondition.cs`. Mixed affine and periodic Boolean guards preserve absolute trip boundaries and periods. Both Select arms constrain alternating calendar windows. Unknown proofs retain baseline ordering. General CFG diamond writeback still refuses InitiationInterval. No external schema or writer activation changes. FG-06 replay requires approved target and certificate pins.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C246 QA](../../TEST_TODO.md#c246--fg-0711--a12m13a17--syntheticnotrun).

## C248 · FG-02

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными изменениями документации. `SourceReviewed`, QA `Synthetic/NotRun`. OwnedScalarExpressions.PlanChoice допускает чистые ограниченные ветви без внешних целевых переменных. LowerLocalChoice сохраняет отдельные кадры и удаляет значения без определения на обеих ветвях до последующего присваивания. Чтение без определения сохраняет отказ. [C248 QA](../../TEST_TODO.md#c248--fg-02--syntheticnotrun).

## C249 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными изменениями документации. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamInductionAddress.PeriodicCondition.cs. Signed affine comparisons against bounded 0..63 operands support both orientations. Windows stop at possible envelope entry and replay moving values within the envelope. Both arms and final depth require proof. General CFG diamond writeback still refuses InitiationInterval. FG-06 replay requires approved target and certificate pins. No external schema or writer activation changes.

Source review and `git diff --check` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C249 QA](../../TEST_TODO.md#c249--fg-0711--a12m13a17--syntheticnotrun).

## C247 · FG-03/04

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C247/C250. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryIndexDataflow. Direct Int32 index capture snapshots follow CFG regions and predecessor joins. Writes invalidate facts. Unknown captures retain conservative bounds. [C247 QA](../../TEST_TODO.md#c247--fg-0304--syntheticnotrun).

## C250 · FG-01/04

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C247/C250. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns TransactionLocalReceivers.BindArrayCaptures, RoslynMemoryAccessAnalysis and TransactionBoundaryProjector. A unique direct by-value byte-array formal capture retains its identity through conditional index evaluation. Uses must be receiver references with a dominating definition. Unknown aliases, ambiguous captures and general CFG diamond writeback retain refusal. No external schema or writer activation changes. FG-06 replay remains blocked on approved target and certificate pins.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C250 QA](../../TEST_TODO.md#c250--fg-0104--syntheticnotrun).

## C251 · FG-04 · M01

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C247/C250/C251. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryIndexDataflow. PureIndexValue admits bounded captured references under pure index uses. Capture definitions remain capture-free. BoundCapture checks region and safe uses; Mask joins overapproximated bits. Writes and missing incoming facts invalidate the snapshot. Final SSA address and depth remain independently checked. No external schema or writer activation changes. General CFG diamond writeback remains unsupported.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C251 QA](../../TEST_TODO.md#c251--fg-04--m01--syntheticnotrun).

## C252 · FG-06/07/11 · A12/M11/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C247/C250–C253. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamWritebackSchedule and HardwareCompiler.Writeback. Dedicated full-BIR writeback permits balanced paths with equal enabled-edge offsets and a unique latch. Shared binding, header fusion and mapping retain the straight-line restriction. Both branch edges and canonical phi transfers are checked. Unequal lengths, side exits and nonperiodic entries retain refusal.

## C253 · FG-06/07/11 · A12/M11/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C252/C253. `SourceReviewed`, QA `Synthetic/NotRun`. Same-offset mutually exclusive phases share a whole-bank forwarded image issue. Logical BIR identities, guards, order and memory versions remain distinct. FG-06 replay remains blocked on approved target and certificate pins. No external schema or writer activation changes.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C252 QA](../../TEST_TODO.md#c252--fg-060711--a12m11a17--syntheticnotrun) and [C253 QA](../../TEST_TODO.md#c253--fg-060711--a12m11a17--syntheticnotrun).

## C254 · FG-07/11 · M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C247/C250–C254. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamInductionAddress and PeriodicShift. RamWritebackSchedule passes validated balanced offsets into address analysis. Body phases are conservatively possible on all trips. Join transfers require a common SSA origin or identical signed Int32 literal on every incoming edge. Unknown or mismatched origins retain baseline ordering. No external schema or writer activation changes. FG-06 replay requires approved target and certificate pins.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C254 QA](../../TEST_TODO.md#c254--fg-0711--m13a17--syntheticnotrun).

## C255/C257/C258 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C255/C257/C258. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamWritebackSchedule and RamInductionAddress. Dedicated full-BIR accepts one direct two-arm split, distinct incoming address values and a bijective ordinal/id mapping at the join. TraceSplit follows synchronized linear arms through at most 32 phases. Boolean phi and Select conditions use the checked branch witness. Unknown branch values retain conservative both-arm address coverage. Shared, folded-header and mapping profiles retain their earlier limits. Unequal arms, nested splits, malformed phi mappings and unsupported predecessor traces refuse. No external schema or writer activation changes. FG-06 replay requires approved target and certificate pins.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C255/C257/C258 QA](../../TEST_TODO.md#c255c257c258--fg-0711--a12m13a17--syntheticnotrun).

## C256 · FG-04 · M01

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C256/C259. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryIndexDataflow. Nested pure capture dependencies discharge leaf-to-root. Cycles, missing inputs, unsafe uses and region mismatches leave roots unbound. Index masks stay overapproximated.

## C259 · FG-06/07/11 · A12/M11/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C256/C259. `SourceReviewed`, QA `Synthetic/NotRun`. Unfused full-BIR balanced placement supports dedicated allocation and checks shared combinational lanes by ResourceId, instance and cycle. A collision reports ProfileLimit. Missing exact memory refinement retains conservative ordering and is recorded separately. Shared combinational allocations require distinct lane reservations at each offset. Fusion and mapping remain straight-line. No external schema or writer activation changes. Target and certificate pins still block replay integration.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C256 QA](../../TEST_TODO.md#c256--fg-04--m01--syntheticnotrun) and [C259 QA](../../TEST_TODO.md#c259--fg-060711--a12m11a17--syntheticnotrun).

## C260 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C255–C260. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamInductionAddress and its RefinePhaseMemoryOrder consumers. Traced split arms carry activity predicates into footprint cells, same-phase overlap and directed VisitDistance. Producer and consumer activity are intersected with local Select guards. Required common control and memory edges remain. Unknown activity stays conservative. No external schema or writer activation changes. FG-06 replay requires approved target and certificate pins.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C260 QA](../../TEST_TODO.md#c260--fg-0711--a12m13a17--syntheticnotrun).

## C261 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C255–C261. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamInductionAddress. Nested balanced joins intersect required branch facts, derive two-input diamonds only from opposite outcomes of one split, and attach path activity to footprint and distance analysis. Missing facts retain conservative ordering. Common required control and memory edges remain.

## C262 · FG-04 · M01

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C256/C262. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryIndexDataflow. Pure captured references can initialize by-value Int32 locals used in index expressions when value identity and capture provenance match. Captures elsewhere remain unsafe. Unknown dependencies, writes and region exits invalidate the transfer.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C261 QA](../../TEST_TODO.md#c261--fg-0711--a12m13a17--syntheticnotrun) and [C262 QA](../../TEST_TODO.md#c262--fg-04--m01--syntheticnotrun).

## C262 · точность capture assignments

Редактор Codex Core. Capture reference считается допустимым через assignment или initializer только при точном соответствии правой части, чистом выражении и by-value Int32 назначении. Другие uses помечают snapshot unsafe. Уточнение сохранено в [C262 vectors](../../TEST_TODO.md#c262--fg-04--m01--syntheticnotrun).

## C263 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C261–C263. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RamInductionAddress and PeriodicCondition. Recursive phi reconstruction accepts up to eight incoming edges when a shared branch fact partitions the entire current subset into nonempty sides. Leaves retain actual transfer identities. Boolean phi guards use the same tree. Invalid multi-input phi mappings reject the schedule. Unresolved or over-budget trees retain conservative ordering. Common required control and memory dependencies remain.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C263 QA](../../TEST_TODO.md#c263--fg-0711--a12m13a17--syntheticnotrun).

## C264 · FG-04 · M08

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C262–C264. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryIndexDataflow and Array.Copy admission in RoslynMemoryAccessAnalysis. IndexCaptureFact carries mask, upper and lower facts into a matching by-value Int32 local before invalidation. Existing TryResolveCount decides the bounded copy length. The result depends on Roslyn emitting the expected capture/initializer CFG. Unknown or absent facts preserve refusal.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C264 QA](../../TEST_TODO.md#c264--fg-04--m08--syntheticnotrun).

## C265 · FG-04 · M08

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C264/C265. `SourceReviewed`, QA `Synthetic/NotRun`. Core owns RoslynMemoryIndexDataflow and RoslynMemoryAccessAnalysis.ArrayCopy.OffsetRange. Pure scalar capture arguments retain exact-point bounds. Dynamic offsets use upper bounds in 0..16 intersected with possible bits, then the prior mask fallback. Argument evaluation stays in source order. Count validation precedes extent checks. Array receiver captures do not use this path. Unknown values and unresolved backings retain refusal.

Source review and `git diff --check 31171a0` (exit 0, tracked changes) cover the local tree. Build, restore, tests, runtime and qualification remain `NotRun`. [C265 QA](../../TEST_TODO.md#c265--fg-04--m08--syntheticnotrun).

## C266 v1 · FG-07/11 · A12/M13/A17 · Proposed

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C252–C266. Core Scheduling owns `RamWritebackSchedule.cs`, `RamWritebackMemoryMapping.cs` and `HardwareCompiler.Writeback.cs`. Core-only `PipelineFullBirRamWritebackMappingAsync` and `ReplayFullBirRamWritebackMappingAsync` support unfused dedicated and combinational shared full-BIR. Both retain request, snapshot, BIR, allocation, plan, certificate, lowered HWIR and mapping identities. Dedicated mapping reuses v1, shared combinational mapping reuses v2. One logical BIR row is kept per access and one forwarded bank image per enabled cycle. Replay requires independent certificate, HWIR and mapping SHA-256 pins, with optional RTL. Unfused, single latch, balanced equal-length paths and no staged ports. C266 mapping supports balanced paths; folded behavior is untouched. No CLI/HB/Studio call, external exchange or publication. Host and target owners still owe FG-06 target and replay pins. Status remains Proposed.

Source review and `git diff --check 31171a0 -- src/CircuitWeave.Orchestration/RamWritebackSchedule.cs src/CircuitWeave.Orchestration/RamWritebackMemoryMapping.cs src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs` returned exit 0. No build, restore or tests run. [C266 v1 QA](../../TEST_TODO.md#c266-v1--fg-0711--a12m11a17--proposed-syntheticnotrun).

## C267/C268 · FG-06/07/11 · A12/M11/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C267/C268. `SourceReviewed`, QA `Synthetic/NotRun`. C267 (FG-05 A04/A05) shares one physical combinational FU issue across distinct phases only when retained `unit.Id` and offset are equal in unfused full-BIR. Existing shared allocation, PC one-hot, lane and unit are retained; different retained unit at same lane/offset remains `ProfileLimit`. This is a placement conflict, separate from missing exact address refinement. C268 validates ordinary v4/v5 with internal `BindIssues`; `Encode` runs only for optional mapping export, and Row does not serialize the internal guard. Image ID ownership is the minimum phase for each bank/cycle, including rows with unavailable source origin. C266 owns the balanced-path mapping extension; no CLI mapping fields, HB/Studio writer activation, external exchange or publication. FG-06 target/replay pins remain blocked on Host/target owners.

Source review and `git diff --check 31171a0 -- src/CircuitWeave.Orchestration/RamWritebackSchedule.cs src/CircuitWeave.Orchestration/RamWritebackMemoryMapping.cs src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs` returned exit 0. No build, restore or tests run. [C267/C268 vectors](../../TEST_TODO.md#c267c268--fg-060711--a12m11a17--syntheticnotrun).

## C269-C271 · FG-01/04 · M01/M08

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальными C269-C271. `SourceReviewed`, QA `Synthetic/NotRun`. C269 binds exact captured Array.Copy receivers, including implicit System.Array upcasts, to a dominating by-value byte[] formal. C271 (M10) permits multiple definitions only within one declaring region, with identical captured type and canonical backing, and definitions covering every incoming path. C270 preserves an immutable local byte[] view as that same canonical backing without a new bank or independent SSA chain. Source analysis and transaction projection use the canonical identity. Unknown paths/backings, unsupported uses, reassignment, escape or aliases retain refusal. C265 scalar offset/count bounds stay a separate path.

Source review and `git diff --check 31171a0 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionArrayCopy.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLocalReceivers.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs` returned exit 0. No build, restore or tests run. [C269-C271 vectors](../../TEST_TODO.md#c269-c271--fg-0104--m01m08--syntheticnotrun).

## C272 · FG-07/11 · A12/M13/A17

Редактор Codex Core. Core HEAD `de965d382f4bd3f9914a2058f99c4d5d428609be` с локальным C272. `SourceReviewed`, QA `Synthetic/NotRun`. `RamInductionAddress.PeriodicCondition` proves Boolean equality/inequality between two Boolean SSA conditions, including nested Select/phi resolution, polarity and intersected windows, under the shared 32-step budget. Unknown or over-budget leaves retain conservative dependencies and common required edges.

Source review and `git diff --check 31171a0 -- src/CircuitWeave.Orchestration/RamInductionAddress.PeriodicCondition.cs` returned exit 0. No build, restore or tests run. [C272 vectors](../../TEST_TODO.md#c272--fg-0711--a12m13a17--syntheticnotrun).

## C273-C275 v1 | FG-05/07/11 | Proposed

Editor Codex Core. Core Scheduling/HWIR owns src/CircuitWeave.Orchestration/{HardwareCompiler.Writeback,HardwareCompiler.FoldedSearch,RamWritebackSchedule,RamWritebackHeaderFusion,RamWritebackMemoryMapping}.cs at de965d382f4bd3f9914a2058f99c4d5d428609be plus local C252-C272 including balanced full-BIR offsets, bank images and shared FU coalescing. Existing PipelineRamWritebackHeaderFusionMappingAsync and shared equivalent, folded search and replay. Permit equal-length acyclic body alternatives with one unconditional latch, pure header, no header shared issue, no staged ports, latch-only writes. Fold the header only. Preserve existing certificate v6/v8, mapping v1/v2, stage and pin domains, source identities, selection, parent and lowered HWIR checks. No change to external readers, flags, writer schemas, publication or custody. No HB or Studio exchange. Approved target and independent replay pins remain external inputs from target owner and Host. Synthetic/NotRun.

## C273-C275 · FG-05/07/11 · A04/A05/A12/M11/M13/A17

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальными C273–C275. SourceReviewed, QA Synthetic/NotRun. Core Scheduling/HWIR owns RamWritebackSchedule.cs, RamWritebackHeaderFusion.cs, RamWritebackMemoryMapping.cs, HardwareCompiler.Writeback.cs and HardwareCompiler.FoldedSearch.cs. C273 permits balanced full-BIR folded paths with dedicated or existing shared allocation. Equal-offset distinct phases share a physical FU only for the same retained unit.Id. C274 checks complete HWIR phi mux chains against predecessor sets and uses balanced offsets for mapping. C275 admits the balanced shape in folded search. Only the header is folded. Single latch, pure header, no header shared issue, latch-only writes and no staged ports remain the profile. Unequal paths, side entries or exits, mismatched phi identities and conflicting units retain refusal. Existing certificate v6/v8 and mapping v1/v2 schemas and pin domains remain. No external writer, publication or custody change. Host and target owners still owe independent replay and target pins.

Source review and scoped git diff --check returned exit 0. See the command and boundaries in [C273-C275 QA](../../TEST_TODO.md#c273-c275--fg-050711--a04a05a12m11m13a17--syntheticnotrun). Build, restore, tests, runtime and qualification remain NotRun.

## C276 · FG-03/04 · C03/C04/C06/M01

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C276. SourceReviewed, QA Synthetic/NotRun. TransactionFsmBir.cs, TransactionLoopBound.cs and RamControlBinding.cs preserve promoted signed short and unsigned ushort/char formal ranges and exact extension identity. PromotedRange uses TryGetBuiltInConversion for 8-bit and 16-bit non-bool integer conversion to Int32, including checked explicit widening. Helper for/while use FormalRange with their separate expansion budget of 256. Range proofs retain depth/work limits, IterationLimit 65534 and EdgeCeiling. A raw 65535 maximum is not admitted. A masked input such as n & 15 can fit with matching source and hardware proofs. No schema or writer activation changes. [C276 vectors](../../TEST_TODO.md#c276--fg-0304--c03c04c06m01--syntheticnotrun).

## C277 · FG-07/11 · A12/A17

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C277. SourceReviewed, QA Synthetic/NotRun. BehavioralStateSnapshotTransitionInterpreter.Transaction.cs and RamWritebackHeaderFusion.cs admit exact sampled BoundInput and pure negate, complement, multiply and shifts within the 16-operation header proof. The translation checks cw_arg_n sample mux, type, clock, enable and reset against latch control. Effects, other inputs, shared header issue and unsupported register shapes retain refusal. Existing folded schemas, pins and external ownership remain unchanged. [C277 vectors](../../TEST_TODO.md#c277--fg-0711--a12a17--syntheticnotrun).

C276/C277 source review at Core HEAD `357c26c4b09a63a1360a57a5e8f618927a842015` plus local changes. From Core, `git diff --check 357c26c -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs src/CircuitWeave.Orchestration/RamControlBinding.cs src/CircuitWeave.Orchestration/RamWritebackHeaderFusion.cs` returned 0. No build configuration was exercised. Restore, build, tests, RTL replay, runtime and qualification remain NotRun.

## C278 v1 | FG-03/04/07 | Proposed

Editor Codex Core. Core CFG/FSM and HWIR own src/CircuitWeave.Frontend.Abstractions/RamLoopBound.cs, src/CircuitWeave.Frontend.Roslyn/Behavioral/{TransactionFsmBir,TransactionLoopBound}.cs and src/CircuitWeave.Orchestration/RamControlBinding.cs. HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus C273-C277 balanced folding and promoted 8/16-bit limits. Existing BoundInput and Induction.LowerInclusive fields, no new schema or flags. For a negative constant stride the minimum of one proved nonnegative input expression bounds the longest run. Apply the strict comparison adjustment once. Keep trip and edge ceilings. Check the hardware reader before enabling source derivation. Direct path TransactionFsmBir.Build -> TransactionLoopBound.Derive -> RamControlBinding.ValidatePhysical, retained parent pins and replay unchanged. Core candidates only. No HB or Studio exchange. Approved independent target and replay inputs remain with Host and target owner. Synthetic/NotRun.
C278 v1 ReaderReady (Core only, SourceReviewed). RamControlBinding independently checks minimum for descending and maximum for ascending. RamLoopBound checks ordinal sign and structural trip consistency. No external reader claim. Scoped git diff --check 357c26c -- src/CircuitWeave.Orchestration/RamControlBinding.cs src/CircuitWeave.Frontend.Abstractions/RamLoopBound.cs returned 0.

## C278 v1 WriterReady · FG-03/04/07 · Core only

Редактор Codex Core. HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C273–C280. SourceReviewed, QA Synthetic/NotRun. Core source derivation now uses the minimum proved nonnegative dynamic floor for descending induction. RamControlBinding independently checks that minimum and RamLoopBound checks structural trips and BoundInput. The reader was reviewed before activating the source derivation. Existing BoundInput and LowerInclusive fields, schema, flags and pin domains remain. Direct path TransactionFsmBir.Build → TransactionLoopBound.Derive → RamControlBinding.ValidatePhysical. Trip limit 65534 and EdgeCeiling remain. No HB or Studio exchange or publication. Host and target owner still owe independent replay and target pins.

## C280 · FG-03/04 · C03/C04/C06/M01

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C280. SourceReviewed, QA Synthetic/NotRun. TransactionFsmBir.LoopComparison selects a candidate counter using latch direction when both operands are locals. TransactionLoopBound independently checks the induction carry and invariant bound on every latch. Nested affine operands require unique earlier standalone same-block definitions. Escapes, ambiguous definitions and unproved paths refuse. [C278/C280 vectors](../../TEST_TODO.md#c278c280--fg-0304--c03c04c06m01--syntheticnotrun).

## C279 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C279. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress.PeriodicCondition follows Boolean Select, bitwise operators and equality/inequality with independently proved Boolean operands under the shared work budget. Unknown or over-budget inputs retain conservative dependencies. [C279 vectors](../../TEST_TODO.md#c279--fg-0711--a12m13--syntheticnotrun).

C278–C280 source review used git diff --check 357c26c4b09a63a1360a57a5e8f618927a842015 -- src/CircuitWeave.Frontend.Abstractions/RamLoopBound.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmBir.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionLoopBound.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs src/CircuitWeave.Orchestration/RamControlBinding.cs src/CircuitWeave.Orchestration/RamInductionAddress.PeriodicCondition.cs. Exit 0. Scoped documentation diff check also returned 0. Build, restore, tests, runtime and qualification remain NotRun.

## C281 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C281. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress.PeriodicShift and PeriodicCondition resolve Boolean and signed Int32 periodic SSA joins through the existing complete split proof for two to eight incoming values. Negate and complement propagate demanded bits through masked suffixes, including a suffix ending at the induction header. Shared proof budgets and period bounds remain. Unknown or over-budget values retain conservative ordering. No schema, external writer or qualification change. [C281 vectors](../../TEST_TODO.md#c281--fg-0711--a12m13--syntheticnotrun).

## C282 · FG-03/04 · C03/C04/C06/M01

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C282. SourceReviewed, QA Synthetic/NotRun. TransactionFsmBir, TransactionLoopBound and RamControlBinding allow intermediate nonnegative Int32 masks through int.MaxValue in bounded range proofs. Final extremum must remain within 65534 and pass trip and edge ceilings. Descending i > (n & 65535) can use floor zero. Ascending i < ((n & 65535) & 7) can use the outer mask. i < (n & 65535) still refuses. No schema or writer change. [C282 vectors](../../TEST_TODO.md#c282--fg-0304--c03c04c06m01--syntheticnotrun).

## C283 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C283. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress.PeriodicShift and PeriodicCondition sample Boolean guards in the two-value domain without requiring signed comparison operands to fit bank depth. Local and arm activity, Select and phi predicates use the fallback. The selected address still passes bank bounds. Node, sample and period budgets remain. Boolean/phi recursion rejects depth 32 or greater. Unknown or over-budget proofs retain conservative ordering. No schema or writer change. [C283 vectors](../../TEST_TODO.md#c283--fg-0711--a12m13--syntheticnotrun).

## C284 · FG-03/04 · C03/C04/C06/M01

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C284. SourceReviewed, QA Synthetic/NotRun. TransactionFsmBir, TransactionLoopBound and RamControlBinding retain the full signed Int32 formal range before a proved shift. A later mask bounds the expression, including (n >> 8) & 255 and (n >> (n & 31)) & 7. Shift counts use low five bits and 0/32 both give zero shift. Same-formal identity, overflow checks, bounded proof work and final extrema and trip and edge limits remain. No schema or writer change. [C284 vectors](../../TEST_TODO.md#c284--fg-0304--c03c04c06m01--syntheticnotrun).

## C285 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C285. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress.PeriodicCondition and PeriodicShift compare full signed periodic SSA samples against a proved affine progression in either orientation. The proof uses the exact prefix, bounded period and threshold windows. Selected addresses still require bank bounds. Unknown values and exhausted budgets retain conservative ordering. No schema or writer change. [C285 vectors](../../TEST_TODO.md#c285--fg-0711--a12m13--syntheticnotrun).

## C286/C288 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C286/C288. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress propagates exact observed bit demands through constant shifts, bitwise operations and unary transforms. Count demand uses five bits and signed right shifts include sign replication. PeriodicCondition samples numeric comparison leaves within compound affine conditions, preserving outer threshold windows. Bank bounds, shared work and period limits remain. Unknown proofs retain conservative ordering. No schema or writer change. [C286/C288 vectors](../../TEST_TODO.md#c286c288--fg-0711--a12m13--syntheticnotrun).

## C287 · FG-03/04 · C03/C04/C06/M01

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C287. SourceReviewed, QA Synthetic/NotRun. TransactionFsmBir, TransactionLoopBound and RamControlBinding accept negative mask literals only with a proved nonnegative source. C290 supplies the signed BIR constant for unary literal masks. For (n & 255) & ~7 the possible bits are intersected with the outer mask. Same-formal identity, expression budgets, final extrema and trip and edge limits remain. No schema or writer change. [C287 vectors](../../TEST_TODO.md#c287--fg-0304--c03c04c06m01--syntheticnotrun).

## C289 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C289. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress recognizes segmented logical right shift through exact 32-bit reinterpret pairs and an unsigned shift in defining order. The example ((i < 3000 ? -1 : 0) >>> 30) retains logical shift semantics. Count masking, final bank bounds and proof budgets remain. Unsupported shapes retain conservative ordering. No schema or writer change. [C289 vectors](../../TEST_TODO.md#c289--fg-0711--a12m13--syntheticnotrun).

## C290 · FG-03/04 · C03/C04/C06/M01

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C290. SourceReviewed, QA Synthetic/NotRun. BehavioralScalarExpressionLowerer emits the exact Roslyn signed Int32 constant for unary complement or minus on an Int32 literal directly under built-in unchecked AND, in either operand order. C287 then sees the negative mask as a BIR constant and independently proves the nonnegative source. Other expressions retain their existing lowering. No schema or writer change. [C290 vectors](../../TEST_TODO.md#c290--fg-0304--c03c04c06m01--syntheticnotrun).

## C291 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 plus local C291. SourceReviewed, QA Synthetic/NotRun. RamInductionAddress and PeriodicCondition use TryCompositeComparison and PredicateBudget for numeric comparisons across one Boolean SSA tree, including nested Select and bitwise predicates. The shared budget allows seven selects, twelve operations and 32 Boolean steps. Internal arm guards use existing affine and periodic proofs with segmented comparison reopening disabled. Exact reinterpret pairs preserve logical shift semantics for ((i < 3000 ? -1 : 0) >>> 30) == 3. Bank bounds and conservative refusal remain. No schema or writer change. Core C285–C291 source review: git diff --check 357c26c4b09a63a1360a57a5e8f618927a842015, exit 0, SourceReviewed. [C291 vectors](../../TEST_TODO.md#c291--fg-0711--a12m13--syntheticnotrun).

## C292-C297 · FG-04/06/07/11 · C11/M11/A08/A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальными C292-C297. Изменены/добавлены src/Shared/RamGuardExclusion.cs, src/CircuitWeave.Orchestration/RamInductionAddress.cs, оба Core .csproj, Behavioral/TransactionBlockOrder.cs, BehavioralStateSnapshotTransitionInterpreter.Transaction.cs, Behavioral/RamScheduleProjection.cs и Behavioral/TransactionFsmMaterializer.cs. SourceReviewed, QA Synthetic/NotRun. C292 applies guard disjointness only to same-phase calendar overlap. C293 uses the shared resolver in validated transaction ordering. NeedsForwarding(writeOrder, readOrder) validates an ordered write/read pair in one bank and reads both guards from Effects. Snapshot projection and RAM schedule projection omit the earlier write's forwarding dependency when the guards cannot coincide or the active addresses are proved distinct. The materializer uses the same decision. Disabled reads retain hold selection. Port reservations and atomic commit are unchanged. C294 correlates all six comparison operators over exact SSA operand pairs, including reversed order and identical SSA operands; different pairs remain independent. C295 decodes signed/unsigned 8/16/32/64-bit literals and correlates repeated thresholds on one SSA value. C296 handles signed s32 Select address trees with at most seven split visits; each jointly active pair must prove distinct addresses by constants or the comparison facts in C297. C297 reuses exact SSA comparisons from the guard proof to separate address leaves. The resolver is bounded to 64 SSA visits and six opaque Boolean atoms. Unknown, unsupported, out-of-order or over-budget cases preserve conservative overlap or forwarding. No cross-iteration proof or distance is added. No certificate/schema or writer change; FG-06 replay remains blocked on target and certificate pins.

git diff --check 357c26c4b09a63a1360a57a5e8f618927a842015 -- src/Shared/RamGuardExclusion.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Transaction.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RamScheduleProjection.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionFsmMaterializer.cs src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj returned exit 0 for tracked changes. The untracked shared source was inspected separately. No build, restore, tests, WinUI, runtime or qualification ran. [C292-C297 vectors](../../TEST_TODO.md#c292-c297--fg-04060711--c11m11a08a12m13--syntheticnotrun).

## C298 · FG-04/06/07/11 · C11/M11/A08/A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C298. Reviewed source: untracked src/Shared/RamGuardExclusion.cs, src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs and src/CircuitWeave.Orchestration/RamInductionAddress.cs. The shared resolver adds TryBit for same-phase signed Int32 address expressions. It compares all six low bits under the shared Boolean assignment masks and correlates repeated uses of the same SSA value/bit. Supported nodes include constants, Copy, UnaryPlus, OnesComplement, Select, literal shifts, bitwise AND/OR/XOR, Add and Subtract with carry/borrow propagation. The proof is capped at 256 bit evaluations and depth below 32. Thus i & 7 versus (i + 1) & 7 is proved disjoint for same-phase bank overlap. TransactionBlockOrder supplies the same mechanism to NeedsForwarding, and RamInductionAddress uses it for the calendar. Unknown bits, unsupported forms and exhausted budgets preserve conservative overlap/forwarding. No admission changes, port or commit changes, or cross-iteration dependency refinement. FG-06 replay stays blocked. Status SourceReviewed, QA Synthetic/NotRun.

Command: git diff --check 357c26c -- src/Shared/RamGuardExclusion.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs. Exit 0 for tracked changes; the untracked shared source was inspected separately. No build, restore, tests, WinUI, runtime or qualification ran. [C298 vectors](../../TEST_TODO.md#c298--fg-04060711--c11m11a08a12m13--syntheticnotrun).

## C299/C301 · FG-04/06/07/11 · C11/M11/A08/A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальными C299/C301. C299 extends TryBit with low-six-bit Multiply partial rows, Negate carry propagation and fixed-result pruning for AND/OR. C301 extends the shared resolver and adapters through signed/unsigned 32-bit words and reinterpret conversions, plus dynamic shifts partitioned by the five C# count bits. Arithmetic right shift propagates sign and logical right shift zero-fills; negative counts use their masked low bits, including 0/32 equivalence. Example C299 ((i * 3) & 7) versus ((i * 3 + 2) & 7). The C301 vector checks i >>> (k & 1), masked by & 7, against an XOR-1 address form. Shared limits remain 256 bit evaluations and depth below 32. Unknown assignments and unsupported trees preserve conservative same-phase overlap/forwarding. No admission change, no port or commit change, no inter-iteration dependence refinement and no FG-06 replay. Status SourceReviewed, QA Synthetic/NotRun.

Command: git diff --check 357c26c -- src/Shared/RamGuardExclusion.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs. Exit 0 for tracked changes; untracked shared source reviewed separately. No build, restore, tests, WinUI, runtime or qualification ran. See [C299 vectors](../../TEST_TODO.md#c299--fg-04060711--c11m11a08a12m13--syntheticnotrun) and [C301 vectors](../../TEST_TODO.md#c301--fg-04060711--c11m11a08a12m13--syntheticnotrun).

## C302 · FG-04/06/07/11 · C11/M11/A08/A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C302. TryBit intersects candidate low-bit address equality with the Boolean assignment masks established by the guards. This permits guard facts such as x == 2 to separate ((x + 1) & 7) from 2 and x == y to constrain (x & 7) against ((y + 1) & 7). The resolver examines corresponding low bits under the shared bit budget. If all six low bits agree for any feasible assignment, it retains possible overlap; matching low bits never prove full Int32 equality. Only same-phase overlap and same-block forwarding are refined. Admission, hold, port, commit and loop-carried dependencies are unchanged. Unsupported or exhausted proofs keep conservative overlap. SourceReviewed, QA Synthetic/NotRun. [C302 vectors](../../TEST_TODO.md#c302--fg-04060711--c11m11a08a12m13--syntheticnotrun).

## C300/C303/C304 · FG-04 · M01/C11

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальными C300/C303/C304. C300 BehavioralStateSnapshotTransitionInterpreter.Addresses.TryBoundedSelection resolves finite same-block Select/Copy/UnaryPlus cell unions before calling TransactionLoopBound.Derive. Leaves must independently be confined to the bank; unmatched or unproved cases continue through the existing path. C304 propagates possible-cell sets through Add/Subtract/Multiply after Select, requires both sets in 0..63, tests at most 4096 pairs per access and accepts only when every pair result fits the target bank. At supported depth eight, flag ? 3 : 4 yields {3,4}, (flag ? 1 : 2) * 2 yields {2,4}, and (flag ? 3 : 4) - 2 yields {1,2}. Bank depth five is rejected. RoslynMemoryAccessAnalysis.TrySliceRange C303 adds a depth-four composed helper slice envelope for conditional indices and nonnegative Add/Subtract/Multiply ranges, preserving branch conditions and validating overflow and final extent. Example (i & 3) * 4 for extent 16. The source range is an envelope; executable BIR address safety is checked independently. Unknown, negative, overflowing, over-depth or out-of-range cases retain the prior fallback/refusal. Status SourceReviewed, QA Synthetic/NotRun.

Command: git diff --check 357c26c -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs. Exit 0. No build, restore, tests, WinUI, runtime or qualification ran. [C300/C303/C304 vectors](../../TEST_TODO.md#c300c303c304--fg-04--m01c11--syntheticnotrun).

## C305 · FG-04 · M01/C11

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C305. RoslynMemoryAccessAnalysis.IsPureIntExpression now admits built-in unary plus, unchecked minus and complement, and exact built-in widening from 8/16-bit scalar locals or formals to Int32. TryBit maps signed and unsigned 32-bit words and preserves the low byte through admitted widening, sufficient for the six bank bits. It does not admit arbitrary conversions, mutable references, calls or faulting expressions. Address envelopes remain independently checked in executable BIR. Supported bank depths remain powers of two 2..64. SourceReviewed, QA Synthetic/NotRun. [C305 vectors](../../TEST_TODO.md#c305--fg-04--m01c11--syntheticnotrun).

## C306 · FG-04 · M01/C11

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C306. RoslynMemoryAccessAnalysis.IsPureIntExpression now accepts a non-ref conditional with a Boolean local or formal condition by value when both Int32 branches are pure. BehavioralStateSnapshotTransitionInterpreter.Addresses.TryBoundedSelection propagates cell sets through bitwise AND/OR/XOR above Select. At supported depth eight, ((flag ? 3 : 4) ^ 1) & 7 yields {2,5}. Source ranges remain conservative envelopes and executable BIR address validation remains independent. Unsupported branch expressions, invalid ranges or exhausted budgets retain the existing fallback. SourceReviewed, QA Synthetic/NotRun. [C300/C303/C304/C305/C306 vectors](../../TEST_TODO.md#c306--fg-04--m01c11--syntheticnotrun).

## C307 · FG-04/06/07/11 · C11/M11/A08/A12/M13

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C307. RamGuardExclusion.StrictChain reuses exact comparison rows around a common intermediate SSA value. A strict path x < y and y <= z excludes x == z and filters incompatible outcomes of a direct comparison between x and z. Two non-strict relations x <= y and y <= z do not exclude equality. This constraint only filters same-phase low-bit collision assignments and same-block forwarding. If any feasible low-bit collision remains, it does not prove disjointness. Unknown or over-budget chains retain conservative behavior. Existing atom and 64-step bounds remain; admission, ports, commit and loop-carried dependencies are unchanged. SourceReviewed, QA Synthetic/NotRun. [C307 vectors](../../TEST_TODO.md#c307--fg-04060711--c11m11a08a12m13--syntheticnotrun).

## C308 · FG-04 · M01/C11

Редактор Codex Core. Core HEAD 357c26c4b09a63a1360a57a5e8f618927a842015 с локальным C308. BehavioralStateSnapshotTransitionInterpreter.Addresses seeds 32-bit May masks for validated ZeroExtend/SignExtend conversions from 1/8/16-bit values. ZeroExtend bounds possible bits to Mask(width), while SignExtend conservatively uses uint.MaxValue. This covers narrow byte/ushort formals, locals and block arguments when represented by those conversions. Unsigned 32-bit state reads also receive the full-word mask seed. Narrow value & 7 can retain a useful low-bit bound through SSA; a Select containing an unmasked out-of-bank branch still fails. Example flag ? (byteValue & 7) : 255 is not admitted for depth eight. Existing executable BIR address validation remains authoritative. SourceReviewed, QA Synthetic/NotRun. [C308 vectors](../../TEST_TODO.md#c308--fg-04--m01c11--syntheticnotrun).

Редактор Codex Core. Сверка C298–C308 после смены HEAD на `d5171a54539c933109fcb0d54bd11379aa16cc02`. В этой ревизии уже есть исходники C308 и общий файл `src/Shared/RamGuardExclusion.cs`. Локально дополнена документация C308. Команды `git diff --check 357c26c d5171a5` и `git diff --check d5171a5` завершились с кодом 0. Статус SourceReviewed. Входы Synthetic, сборка, restore, тесты, runtime и qualification остаются NotRun.

## C309/C311 · FG-04/06/07/11 · C11/M11/A08/A12/M13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальными C309/C311. BehavioralStateSnapshotTransitionInterpreter.Addresses resolves complete immediate forward joins with two to eight predecessors. It records an address cell map for each parent only when every incoming partition resolves. TransactionAddressRange and TransactionBlockOrder pair maps by the same JoinBlock and predecessor ID; IntersectsInPhase declares disjoint only if every corresponding partition has empty intersection. Backedges, incomplete/mismatched maps and unresolved arms fall back to the existing conservative path. The current NeedsForwarding consumer uses this paired result and retains hold, port and atomic commit behavior. C311 RamInductionAddress constructs a guard resolver per parent for the same complete balanced join, and projects exact incoming constants from that parent. Guard disjointness succeeds only if every parent proves it. Any uncertain parent retains overlap. These are same-phase facts; no cross-iteration dependency or distance is removed. No admission, schema or writer changes. SourceReviewed, QA Synthetic/NotRun.

Source review command: git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBlockOrder.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs. Build, restore, tests, WinUI, runtime and qualification remain NotRun. [C309/C311 vectors](../../TEST_TODO.md#c309c311--fg-04060711--c11m11a08a12m13--syntheticnotrun).

## C310/C312 · FG-04/07/11 · M01/A12/M13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальными C310/C312. RoslynMemoryIndexDataflow добавляет bounded finite value sets 0..63 для чистых локальных индексов и сохраняет conservative fallback для неизвестных или выходящих за профиль значений. RoslynMemoryAccessAnalysis использует только доказанный hull. BehavioralStateSnapshotTransitionInterpreter и RamInductionAddress принимают неизменный secondary phi и constant latch reseed, сохраняя различие между первым body value и tail. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs src/CircuitWeave.Orchestration/RamInductionAddress.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C313 · FG-07/11 · A12/M13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C313. Guard resolver для каждого полного incoming parent может пройти bounded цепочку Copy/UnaryPlus до константы, сохраняя порядок определений и тип. Неполный или неподдержанный путь остаётся opaque. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Orchestration/RamInductionAddress.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C314 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C314. Roslyn index finite-set transfer добавляет безопасный built-in unary minus в профиль 0..63 и сохраняет отказ за его границей. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C315 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C315. Finite index transfer принимает pure built-in shifts с константным count и строгой проверкой профиля 0..63. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C316 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C316. Finite index transfer связывает чистые значения и конечные shift counts, сохраняя bounds и conservative fallback. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C317 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C317. Finite index transfer связывает pure division/remainder с конечными operand sets и отказывает при возможном нулевом divisor. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C318 · FG-04/07/11 · C11/M13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C318. BIR address proof зеркалит конечное division-доказательство источника для `BehavioralOpcode.Divide`, с zero-divisor отказом и сохранением loop-carried, port и commit invariants. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C319 · FG-04/07/11 · C11/M13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C319. BIR address proof зеркалит конечные shift sets источника и сохраняет count, bank, loop-carried, port и commit invariants. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C320 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C320. CFG index transfer сохраняет конечные клетки через unchecked increment/decrement и очищает доказательство за профилем. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C321 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C321. Roslyn memory scan сохраняет evaluation order для postfix/prefix array indexes и не меняет storage identity или BIR contract. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C322 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C322. CFG finite-set transfer принимает bounded compound index updates и сохраняет старый target, RHS, overflow и zero-divisor checks. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C323 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C323. Capture finite-set path расширен на UInt32 без изменения alias, region, signedness и refusal rules. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C324 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C324. Memory index scan расширен на UInt32 read snapshots без изменения storage identity или BIR contract. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C325 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C325. UInt32 increment подключён к bounded memory visitor после C323/C324, без изменения storage identity или region schema. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryAccessAnalysis.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C326 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C326. UInt32 increment теперь проходит scanner update transfer, сохраняя finite index facts до memory access consumer. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C327 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C327. Finite CFG transfer расширен на pure unchecked local compound shifts `<<=`, `>>=` и `>>>=`; shift counts 0..31 и bank cells 0..63 проверяются по каждой паре. BIR/HB контракт, storage identity и region schema не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C328 · FG-04 · M01

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C328. Boundary projector admits the already-proved built-in unchecked compound shift forms and maps unsigned right shift to the existing `ShiftRight` opcode. Scalar conversion and refusal guards remain authoritative. BIR/HB schema, storage identity and RAM contract не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C330 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C330. Immutable constant-array length/index proof расширен на bounded `LeftShift` с эффективным count и explicit result-type bound. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C331 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C331. Immutable constant-array index range proof расширен на safe nonnegative Divide/Remainder с strictly positive divisor interval и explicit result bounds. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C332 · FG-05 · A04/A05

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C332. HWIR exact expression sharing расширен на generated fixed-width shift nodes при полном совпадении opcode/type/operands и wrapping fault-free contract. Physical unit, latency, issue interval, storage identity и HB schema не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C333 · FG-05 · A04/A05

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C333. Exact shift sharing доведено до generated multi-node envelope: совпадающие physical shift opcode/operands/types переиспользуют первый final signal, лишние bridge nodes удаляются. Signedness conversion, masked count, timing and physical resource contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C334 · FG-05 · A04/A05

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C334. Exact HWIR sharing расширен на multi-node comparison envelopes с source/physical opcode, operand, type, fault и overflow guards. Observable comparison polarity и result type сохраняются. Physical resource, latency, storage identity и HB schema не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.

## C335 · FG-05 · A04/A05

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C335. Existing `ShareSingleUseArithmetic` теперь mux-ит branch-exclusive same-opcode bitwise operations `and/or/xor` при прежних one-use/type/wrapping/fault guards. Physical resource, latency, storage identity и HB schema не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C337 · FG-05 · A04/A05

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C337. HWIR materializer exact-shares generated negate envelopes только при zero-constant plus wrapping `sub`, совпадении physical operation type, operand и final result type, а также fault-free/two-state guards. Physical resource, latency, storage identity и HB schema не менялись. Контракт BIR/HB не менялся. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C338 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C338. Immutable constant-array index proof расширен на non-ref conditional arm hull при чистом Boolean predicate, точном типе arms и bounds каждой ветви. Unsupported/effectful predicate, mismatched type, negative или overflowing arm сохраняют typed refusal. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C339 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C339. Immutable constant-array index proof сохраняет bounded range через built-in non-lifted unary plus при совпадении operand/result type. Lifted, overloaded, mismatched и out-of-range forms сохраняют typed refusal. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C340 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C340. Immutable constant-array index proof допускает checked built-in `+`, `-` и `*` только после exact BigInteger interval check внутри signed/unsigned type limits. Возможный overflow, lifted или overloaded operation сохраняет typed refusal. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C341 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C341. Immutable constant-array index proof допускает checked built-in `/` и `%` только при nonnegative dividend, strictly positive divisor interval и exact result bounds, что исключает checked min/-1 overflow. Zero, negative, lifted и overloaded forms сохраняют typed refusal. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C342 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C342. Immutable constant-array index proof перечисляет built-in `|` и `^` только при одном nonnegative integer constant, bounded variable range до 4096 cells и оставшемся work budget. Каждый candidate проверяется против signed/unsigned type limit, поэтому overflow и over-budget forms сохраняют typed refusal. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C343 · FG-04 · M04

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C343. Bounded constant bitwise enumeration расширена на `&` и вычисляет exact candidate min/max перед общим mask fallback. Type limits, remaining budget и conservative handling неизвестных форм сохранены. Shape DTO, storage identity и BIR/HB contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedConstantLookup.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C344 · FG-10/02 · T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C344. Scalar lowerer routes built-in identity conversions through the existing `Copy` BIR path even when Roslyn marks the conversion checked. Exact type identity, non-user-defined conversion and existing scalar admission remain required. Value-changing checked conversions, user-defined and lifted forms retain prior rules. BIR/HB schema, storage identity and timing contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C345 · FG-10/02 · T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C345. Scalar lowerer admits checked built-in integral `&`, `|` and `^` through the existing binary opcode path because these operators do not introduce arithmetic overflow. Width, signedness, literal alignment handling and fault order remain unchanged. Other checked arithmetic, lifted and overloaded forms retain prior gates. BIR/HB schema and timing contracts не менялись. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


### C345 consumer extension · FG-04/M01

C345 также подключает checked integral bitwise expressions к `RoslynMemoryIndexDataflow.PureIndexValue` и существующему finite-cell evaluator. Exact cell analysis remains bounded, while mask-only paths retain conservative fallback. No BIR/HB schema or storage contract changed. SourceReviewed, QA Synthetic/NotRun.


## C346 · FG-04/10 · M01/T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C346. `RoslynMemoryIndexDataflow.PureIndexValue` admits checked built-in local `&=`, `|=` and `^=` and reuses existing finite-cell/mask transfer. Target identity, evaluation order, visibility and storage contracts remain unchanged. Other checked compound arithmetic, lifted and overloaded forms retain prior gates. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/RoslynMemoryIndexDataflow.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C347 · FG-02/04/10 · M01/T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C347. Checked integral local compound `&=`, `|=` и `^=` проходят validated scalar lowering только при exact target/value/result types и identity in/out conversions. Existing BIR opcode, local identity and update order remain authoritative. Other checked arithmetic, lifted and overloaded forms retain prior behavior. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarExpressionLowerer.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C348 · FG-03/04/10 · M01/T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C348. Transaction boundary consumes C347 checked integral local bitwise assignments through `LocalUpdate` only for exact Int32/UInt32 targets and identity conversions. Existing BIR opcode, local identity and update order remain unchanged. Byte-bank and arithmetic forms retain prior gates. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C349 · FG-04/10 · M01/T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C349. Transaction boundary admits checked byte-bank `&=`, `|=` и `^=` only for a promoted Int32 constant RHS in 0..255. Existing zero-extend, binary opcode, truncate, storage identity and commit ordering remain unchanged. Dynamic/out-of-range RHS and other checked operators retain refusal. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


## C350 · FG-04/10 · M01/T13

Редактор Codex Core. Core HEAD d5171a54539c933109fcb0d54bd11379aa16cc02 с локальным C350. Checked byte-bank `+= 0`, `-= 0` and `*= 0/1` are admitted because the zero-extended result is provably byte-safe. Existing update, storage and commit behavior remain unchanged. Other checked arithmetic and dynamic forms retain refusal. SourceReviewed, QA Synthetic/NotRun.

Source review command: `git diff --check d5171a5 -- src/CircuitWeave.Frontend.Roslyn/Behavioral/TransactionBoundaryProjector.cs`. Build, restore, tests, WinUI, runtime and qualification remain NotRun.


### C351 · FG-04/10 · M01/T13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C351. RoslynMemoryIndexDataflow различает pure index expressions и прямые обновления local. Prefix/postfix сохраняют разные snapshots, finite pairs расходуют общий бюджет. SourceReviewed, Synthetic/NotRun.


### C352 · FG-04 · M04

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C352. OwnedConstantLookup вычисляет extrema по максимум 16 tight-bound состояниям на бит при ширине 1–64 и общем бюджете 2048. Single-known AND сохраняет консервативную границу. SourceReviewed, Synthetic/NotRun.


### C353 · FG-02/10 · T01/T13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C353. Общие RoslynScalarOperationFacts используются в preflight, memory analysis, scalar admission и прямом BoundedRoslynHardwareFrontend. Compound bitwise требует identity in/out conversions. SourceReviewed, Synthetic/NotRun.


### C354 · FG-02/03/04/10 · C12/M01/T01

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C354. Transaction local updates и helper composition передают shifts в существующий scalar path. Signed logical shift использует unsigned reinterpretation с восстановлением типа. Byte-bank имеет отдельные ограничения. SourceReviewed, Synthetic/NotRun.


### C355 · FG-05 · A04/A05

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C355. Expression-body materializer разделяет точные deterministic multi-node envelopes по typed inputs до generated bridges. Требуются wrapping, fault-free и two-state операции. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C356 · FG-04/06/07/11 · M01/C11/A08/M13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C356. RoslynMemoryIndexDataflow и BehavioralStateSnapshotTransitionInterpreter.Addresses используют ShiftAddressCell с маской 31 для конечных неотрицательных клеток. Int32/UInt32 Select, phi и reinterpret допускаются при сохранении границ и бюджета доказательства. RAM timing и commit остаются прежними. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun.


### C357 · FG-04/07 · M01/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальный C357. Direct Int32 constant shift counts are masked with 31 in source finite-cell transfer and independent BIR address proof. Negative, 64 and Int32.MinValue counts follow C# masking. Source captures do not guarantee retention of these facts. Ordinary address 64 remains outside the 0..63 cell profile and must never be treated as address 0. Unknown values retain conservative behavior. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun.


### C358 · FG-04/07 · M01/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C358. CountCells tracks possible low-five-bit shift counts through locals, flow captures, conditional expressions and supported arithmetic. Unknown counts retain all residues. Ordinary address cells remain bounded separately. SourceReviewed, Synthetic/NotRun.


### C359 · FG-04 · M04

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C359. OwnedConstantLookup bounds dynamic shifts by enumerating masked count residues for 32/64-bit types within the shared budget. Left shift rejects wrap and out-of-bank intervals; right shift follows signed or logical semantics. SourceReviewed, Synthetic/NotRun.


### C360 · FG-04/07 · M01/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C360. BIR TryBoundedSelection reduces only shift-count operands modulo 32 through supported operations. Address and data operands retain full bounds. Unsupported operations and exhausted budgets retain fallback. SourceReviewed, Synthetic/NotRun.


### C361 · FG-04/06/07/11 · M01/A08/M13/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C361. BIR records per-arm cells for one exact local Select predicate and block. TransactionAddressRange.IntersectsInPhase feeds NeedsForwarding through the existing ordering path. Only disjoint matching arms remove same-phase intersections. Search and proof budgets are bounded; no binding crosses predecessor edges or loop recurrences. FG-06 target pins remain missing for qualification. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C362 · FG-04/07 · M01/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C362. UpdatedCounts transfers low-five-bit residues after admitted local increments, decrements and compound updates. CombineCounts handles both pure binary expressions and compound assignments, including 32-bit left shifts. Addition, subtraction, multiplication, bitwise operations and left shift use bounded residue products. Unsupported updates retain unknown counts. Full address cells remain separate. SourceReviewed, Synthetic/NotRun.


### C363 · FG-02/03/04/10 · C12/M01

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C363. WordUpdate shares the identity-conversion 32-bit update gate for locals and Int32 helper fields. Shift updates use the existing bound left operand and count lowering. Storage identity and evaluation order remain unchanged. Checked arithmetic without proof retains refusal. SourceReviewed, Synthetic/NotRun.


### C364 · FG-02/04/10 · T01/T13/M01

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C364. IsSafeCheckedNarrowUpdate proves checked 8/16-bit storage updates before scalar truncation or byte-bank commit. Arithmetic right shift is safe for any count. Unsigned right shift and AND admit dynamic Int32 RHS for unsigned storage. For signed logical right shift the masked constant must be zero or at least 25 for sbyte and 17 for short. Left shift permits only a zero masked count. Other accepted constants must preserve the storage range. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C365 · FG-02/03/10 · T01/T13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C365. PackedStateExecutableGraph.LocalUpdateTarget admits standalone checked narrow updates through C364 and exact checked integral or Boolean bitwise updates. PackedStateSsaBuilder.LowerAssignedValue handles exact checked bitwise operations with identity conversions. Checked overflow, lifted and unsupported forms retain refusal. Packed storage identity and evaluation order remain unchanged. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C366 · FG-04 · M04

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C366. OwnedConstantLookup correlates arithmetic on paired conditionals with the same stable selector and pure arms. It combines matching arms within the proof budget. SourceReviewed, Synthetic/NotRun.


### C367 · FG-04/07 · M01/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C367. RoslynMemoryIndexDataflow records bounded stable Boolean diamond captures. Loop handling admits only stable parameters. Unknown or unstable selectors retain the union. SourceReviewed, Synthetic/NotRun.


### C368 · FG-04/06/07/11 · M01/A08/M13/C11

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C368. BIR records immutable address partitions for one to three local predicate roots. Same-block compatible assignments are compared in IntersectsInPhase. Unknown or over-budget cases retain overlap. SourceReviewed, Synthetic/NotRun.


### C369 · FG-06/11 · A08/M13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C369. Scheduled RAM ports use proved sparse cell unions for read defaults and fixed-cell lanes. Unknown ranges retain the full bank. Timing and guards remain unchanged. SourceReviewed, Synthetic/NotRun.


### C370 · FG-04/11 · M01/M13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C370. Direct storage image materialization and VerifyStorage replay use the same proved sparse cells. Effect muxes remain explicit through preserveEffect. Invalid cell proofs are rejected. SourceReviewed, Synthetic/NotRun.


### C371 · FG-04/07/11 · M01/C11/M13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C371. SelectorRoot normalizes typed Argument ordinals, Copy, LogicalNot and Boolean equality, inequality or XOR with constants. Other values retain exact SSA identity. Local SSA bindings remain block-scoped. C372 separately follows latched argument roots through complete forward diamonds. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Для FG-06 target pins отсутствуют, владелец целевого профиля должен предоставить их для qualification. Межпроектный контракт не изменён.


### C372 · FG-04/07/11 · C11/M01/M13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C372. SelectorRoot and forward-diamond reconstruction carry latched argument identity across complete phi predecessors. Local SSA selectors remain block-scoped. Incomplete diamonds or exhausted budgets retain conservative proof. SourceReviewed, Synthetic/NotRun.


### C373 · FG-04/06/07/11 · A08/M01/M13

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C373. TransactionGuard flows through TransactionMemoryVersions to NeedsForwarding. Only simultaneously enabled write/read cells constrain same-phase overlap. Full ranges remain for storage. Canonical dependency graph and WAR/WAW remain unchanged. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C374 · FG-04 · M04

Редактор Codex Core. HEAD d3935856841d82533adf6beaddd9219705b54df3 плюс локальные изменения C374. OwnedConstantLookup correlates paired AND, OR and XOR conditional operands for the same stable Boolean selector, including inversion. Pure arms and exact types are required. The shared proof budget is 2048. On exhaustion, one independent-operand pass gets a separate budget of 2048. Unproved bounds retain refusal. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C375 · FG-04/07/11 · C11/M13

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 are in HEAD, C378–C381 are local. Periodic address proofs retain UInt32 identity across supported shifts and composed operations. The path checks operand types, bounded SSA traversal, progression/sample limits and final bank depth. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C376 · FG-04/07/11 · C11/M13

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 are in HEAD, C378–C381 are local. Periodic comparisons distinguish s32 and u32 and use signed or unsigned comparison semantics. Mixed word types retain refusal. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C377 · FG-04/07/11 · C11/M13

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 are in HEAD, C378–C381 are local. WordType and TryReadWordConstant preserve exact 32-bit signed/unsigned identity through composed operations and reinterpretation. Footprint derivation validates the resulting tree and final depth. TryReadWordConstant is capped at 32 steps, WordType at 64 steps, and TryResolveProgression at 256 SSA resolution nodes. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C378 · FG-04/07/11 · C11/M13/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 are in HEAD, C378–C381 are local. TryUnsignedWindows handles affine progressions reinterpreted as UInt32 by splitting at each operand zero crossing and the signed-difference crossing. TryOperand traversal is bounded to 32 steps. TryReadWordConstant has a separate 32-step bound, WordType has a 64-step bound, and TryResolveProgression is capped at 256 SSA resolution nodes. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.


### C379 · FG-04/07/11 · C11/M13/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 are in HEAD, C378–C381 are local. TryUnsignedWindows supports affine-versus-periodic comparisons in either operand order and affine-versus-affine comparisons. It splits at zero and at crossings against periodic tail samples, preserves the first three visits, and uses periods up to MaximumRingPeriod (1024). Unknown profiles fall back to bounded composite comparison or conservative refusal. Same-phase and carried scheduling remain candidate evidence only. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. A17 writeback остаётся full-BIR candidate only, подтверждённого runtime/qualification нет. Межпроектный контракт не изменён.


### C380 · FG-04/07/11 · C11/M13/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, локальные изменения C378–C381 в RamInductionAddress. C375–C377 входят в HEAD. TryNarrowWord traces ordered Copy/phase transfers to a typed 8/16-bit Truncate followed by matching SignExtend or ZeroExtend to 32 bits. It preserves low-bit demand and adds the narrow sign bit when observed high bits can depend on it. Traversal is bounded to 16 links and rejects order/type disagreement. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun. A17 writeback остаётся full-BIR candidate only. Межпроектный контракт не изменён.


### C381 · FG-04/07/11 · C11/M13/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 входят в HEAD, C378–C381 локальны. ComparisonWindows and MixedWindows serve signed and unsigned mixed comparisons. The proof splits where the affine operand crosses zero or a periodic tail sample, then evaluates each residue within the resulting windows. Both operand orders are supported. Directed distance calculation keeps its existing semantics. Unknown comparisons retain bounded composite fallback or conservative refusal. Full-BIR candidate only. SourceReviewed, Synthetic/NotRun.

Source review command: `git diff --check HEAD`. Build, restore, tests, WinUI, runtime и qualification — NotRun.

C375–C381 проверил по исходникам редактор Codex Core. В HardwareCompiler.Writeback при fullBirSchedule вызовы RamWritebackSchedule.Create и Verify используют один BIR. RefinePhaseMemoryOrder сверяет пересечения в фазе, AddCarriedBankOrders передаёт минимальные положительные расстояния по каждому банку. RAW связывает capture с чтением, WAR связывает чтение с capture, WAW связывает commit с capture. Базовые ограничения портов и фиксации сохраняются. Сверены git diff --check HEAD и git diff --check d393585 -- src/CircuitWeave.Orchestration, код возврата 0. Конфигурация сборки не выбиралась. Статус SourceReviewed, календарь CandidateOnly. Сценарий с расстояниями 3 и 1 передан в TEST_TODO под C381.


### C382 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 входят в HEAD, C378–C386 локальны. Check coupled periodic recurrence closure with up to eight header arguments, shared old-state updates, 128 expression nodes, depth below 32, caller sample budget, period limit, and complete short finite horizon. SourceReviewed, Synthetic/NotRun, CandidateOnly для A12/A17.


### C383 · FG-04 · M01/M04

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 входят в HEAD, C378–C386 локальны. Check paired conditional shifts for same and inverted selectors, 32/64-bit widths, masked count residues, overflow refusal, shared budget 2048 and one independent fallback budget 2048. SourceReviewed, Synthetic/NotRun.


### C384 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 входят в HEAD, C378–C386 локальны. Check same-snapshot Select and PhiSplit predicates, pure typed branches, full 32-bit cycle comparison, narrow truncation/extension, and conservative fallback. SourceReviewed, Synthetic/NotRun, CandidateOnly для A12/A17.


### C385 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 входят в HEAD, C378–C386 локальны. Check Boolean header phi with direct seed 0/1, toggling and coupled word state. Verify same-snapshot control use and reject invalid seed or bool-as-address. SourceReviewed, Synthetic/NotRun, CandidateOnly для A12/A17.


### C386 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d, C375–C377 входят в HEAD, C378–C386 локальны. Check literal and closed preheader word expression seeds, evaluation once before latch, type/order constraints, 128-node budget, missing definition refusal, and direct-only Boolean seed. SourceReviewed, Synthetic/NotRun, CandidateOnly для A12/A17.

Штатные пути Core в C382–C386

- Roslyn C383. `BehavioralScalarExpressionLowerer.LowerConstantLookup` вызывает `OwnedConstantLookup.TryBind`. Индекс сохраняет однократное вычисление. Если диапазон не доказан, остаётся `BehavioralExpressionRefusalException`.
- Orchestration C382 и C384–C386. `RamWritebackSchedule` получает исходные операции и передачи фаз BIR. `RamInductionAddress.TryGetPeriodicSamples` использует `TryPeriodicRecurrence` для адресов и предикатов. `RefinePhaseMemoryOrder` и `AddCarriedBankOrders` используют проверенные посещения банка глубиной 1–64. После трёх посещений допускается повтор всех значимых битов состояния с периодом 2^k ≤ 1024 либо полный конечный горизонт до 1027 посещений. Неизвестный адрес сохраняет исходные ограничения.
- FG-06 остаётся за Core Scheduling и владельцем target. Нужны согласованные pins BIR, target, constraints и architecture для replay сертификата. Нового обмена с HB или Studio нет.

`git diff --check HEAD` завершился успешно. Новый файл проверен отдельно командой `git diff --no-index --check -- /dev/null src/CircuitWeave.Orchestration/RamInductionAddress.PeriodicRecurrence.cs`. Для untracked файла штатный exit 1 без сообщений является ожидаемым. Build, restore, tests, WinUI, runtime и qualification — NotRun. Межпроектный контракт не изменён.


### C387 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. Цикл из нескольких связанных `phi` может иметь любой период от 1 до 1024. Первые три посещения обрабатываются отдельно. Длинный хвост требует совпадения всех значимых битов состояния с началом хвоста. До 1027 посещений достаточно полной последовательности. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C388 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. `SampleIndex` использует остаток от деления после префикса. `CombinePeriods` вычисляет НОК для ветвей `Select`, сдвига, сравнения и Boolean-выражений. Значение 1025 отмечает превышение лимита таблицы и не используется как период повторения. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C389 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. `Footprint` проверяет границы итоговой ячейки и учитывает активность обращения. `TryVisitDistance` пересекает окна адресов и предикатов. Для одного обращения сверх лимита допустим полный просмотр окна до 1024 посещений. Без доказательства сохраняется консервативный порядок. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C390 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. Для периодов p и q с НОК больше 1024 `WindowDistance` группирует активные ячейки по остаткам от деления на НОД. При длине окна больше p + 2q для совпадения достаточно полного общего цикла. Для положительного расстояния требуется ещё НОД посещений, иначе используется анализ неполного окна. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C391 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. При большом НОК и неполном общем цикле `PartialWindowDistance` объединяет только достижимые повороты последовательности потребителя. Каждый сгруппированный блок из p посещений оставляет q посещений на поиск следующего потребителя. Прямой просмотр первых q и последних p + q посещений сохраняет зависимости между окнами. Окно длиной до p + 2q просматривается целиком. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.


### C392 · FG-04/07/11 · C11/M13/A12/A17

Редактор Codex Core. HEAD 976de9a305a5470f63477c85eb29d8393b5fbe7d и локальные C378–C392. `ObservablePeriod` сокращает период до наименьшего делителя, для которого совпадают наблюдаемые биты на всём доказанном цикле. После преобразований проверяются все слова готовой таблицы. Совпадения нескольких первых адресов недостаточно. SourceReviewed. Входы Synthetic, проверки NotRun. Full-BIR A12/A17 остаётся CandidateOnly.

Путь Core C387–C392 проходит от `RamInductionAddress.TryGetPeriodicSamples` через `Footprint` и `TryVisitDistance` к `RamWritebackSchedule.RefinePhaseMemoryOrder` и `AddCarriedBankOrders`. Проверены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD` и `git diff --check HEAD` (код 0). Для нового файла `git diff --no-index --check -- /dev/null src/CircuitWeave.Orchestration/RamInductionAddress.PeriodicRecurrence.cs` вернул 1 без сообщений о пробелах. Сборка, restore, тесты, runtime и qualification — NotRun. Обмен, pins и схемы не менялись.

## C393–C404 · FG-04/07/11 · Core Roslyn и Scheduling

Редактор Codex Core. HEAD `755bfe426337c221aaf74ecb1955d09de6537384` и локальные C393–C404. SourceReviewed. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Для full-BIR A12/A17 сохраняется CandidateOnly.

Для штатной транзакции `RamLoopBound.TripCapacity(phases)` ограничивает число итераций величиной `floor(65535 / phases) − 1`. При четырёх фазах это 16382 итерации. Предел 65536 относится к внутреннему анализу. Прежние сценарии с большими горизонтами проверяют только алгоритм на синтетических входах. Они не подтверждают допуск транзакции.

Владельцы Core Roslyn и Core Scheduling. C394 и C400 затрагивают `OwnedConstantLookup.cs`. Остальные изменения относятся к `RamInductionAddress.cs` и его частям `PeriodicShift`, `PeriodicCondition`, `PeriodicRecurrence`. На входе остаются операции Roslyn либо исходные операции, передачи и ветвления фаз BIR. Схемы, флаги, pins и межпроектный обмен не изменены.

- **C393**. `TryGetPeriodicSamples` хранит первые три посещения и таблицу хвоста до 1024 слов. Для длинного составного периода или полного конечного хвоста возвращается функция номера итерации. `TryGetRing` сначала проверяет разбиение на ≤64 выровненных блока. На счётчики сдвига выделено 131072 посещения на выражение. C404 расширяет и сами рекуррентные состояния.
- **C394**. `BehavioralScalarExpressionLowerer.LowerConstantLookup` вызывает `OwnedConstantLookup.TryBind`. `LeftShiftRange` учитывает усечение результата до 32 или 64 бит для знаковых и беззнаковых слов, включая `checked`. Для фиксированного сдвига границы определяются арифметически. Динамический счётчик требует до 32 или 64 остатков. Сохраняются однократное вычисление адреса, проверка длины и `BehavioralExpressionRefusalException` при недоказанном диапазоне.
- **C395**. Периодические условия используют тот же вычислитель, что и адреса. `TryMixedWindows` сопоставляет периодическое слово с меняющейся аффинной величиной. После 2050 различных внутренних границ доказательство отклоняется. Для постоянной величины разбиение не требуется. Неизвестный предикат не исключает обращение.
- **C396**. `Footprint` проверяет итоговые ячейки и активность. `TryVisitDistance` вычисляет НОК в `Int64`. Для окон с периодом больше 1024 бюджет одного обращения равен 262144, пары — 524288. При исчерпании бюджета сохраняется возможное пересечение в той же итерации и базовый порядок между итерациями. Банк ограничен 64 ячейками.
- **C397**. При неполном общем цикле с p ≤ 1024 и q > 1024 `PartialWindowDistance` меняет роли обращений и направление времени. Расстояние сохраняется. При длине больше q + 2p и НОК больше 1024 массивы поворотов используют p элементов. Первые q + p и последние p посещений просматриваются в прямом порядке для связей с соседними окнами.
- **C398**. `WindowDistance` обходит классы остатков по НОД по очереди. Для каждой ячейки сохраняются последний производитель и первый потребитель в двух массивах по 64 позиции. При совпадении остатков положительное расстояние учитывает переход через границу. Условия полного цикла сохраняются, включая дополнительные НОД посещений для переноса.
- **C399**. Для неполного общего цикла `PartialWindowDistance` использует меньший период q потребителя. При необходимости меняет роли обращений и обращает время, сохраняя положительное расстояние. Для каждого остатка по НОД маска хранит ячейки, достижимые за целые блоки производителя. Счётчик ячейки учитывает повторные обращения. Два рабочих массива `ulong` и `byte` растут до ближайшей степени двойки по меньшему периоду. Начало и конец окна проверяются отдельно для связей с соседними окнами.
- **C400**. `OwnedConstantLookup.RightShiftRange` переносит границы знакового диапазона в беззнаковое представление перед `>>>`. Счётчик маскируется по ширине слова. При нулевом сдвиге сохраняется исходное значение. Фиксированный счётчик не расходует дополнительный бюджет. Для неизвестного операнда и ненулевого `>>>` сохраняется общая граница по числу оставшихся битов. `TryBind` требует доказанного попадания в таблицу.
- **C401**. Для окна после префикса `Footprint` сравнивает стоимость прямого просмотра с p + 2q, где p — период адреса, q — период активности. Если прямой просмотр требует больше 1024 посещений и дороже, `TryGuardedCells` проходит последовательность остатков с шагом −p по модулю q. Каждая ячейка проходит проверку глубины даже при выключенном доступе. В маску входят только ячейки с разрешённым посещением до конца окна.
- **C402**. В `TryVisitDistance` P обозначает НОК двух адресных периодов, Q — НОК двух периодов активности. Если длина окна и больший из периодов обращений превышают 1024, а P + 2Q меньше обоих значений, `TryGuardedCells` проверяет совпадение адресов при одновременной активности. Неизвестный предикат сам по себе не исключает обращение.
- **C403**. При тех же условиях `TryShortGuardedDistance` один раз проверяет расстояния от 1 до 64 до уже найденного кандидата. Для каждого расстояния пересекаются окна производителя и сдвинутые окна потребителя по всему горизонту. Бюджет равен меньшему из числа итераций и половины оставшегося бюджета пары. Если поиск не доказал минимум, продолжается общий расчёт. Число 64 не подставляется как расстояние.
- **C404**. `TryPeriodicRecurrence` после первых 1027 посещений сохраняет до восьми слов состояния перед каждым блоком из 64 посещений. `Replay` восстанавливает один блок по снимку для произвольного порядка чтения. На поиск продолжения выделено до 65536 обновлений слов на выражение. Допустим повтор всех значимых битов состояния либо полностью просмотренный конечный горизонт. Без повтора экстраполяция запрещена.

Потребители `RamWritebackSchedule.RefinePhaseMemoryOrder` и `AddCarriedBankOrders` сохраняют физические точки чтения, захвата и фиксации записи. FG-06 ожидает от Core Scheduling и владельца target согласованные BIR, target, constraints и architecture pins для воспроизведения сертификата. Статусы HB и Studio не менялись.

В Core выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD` и просмотр diff исходников. Проверка пробелов прошла. Конфигурация сборки не выбиралась. [Сценарии C393–C404](../../TEST_TODO.md) переданы в очередь.

## C405–C410 · Core Roslyn · SourceReviewed

Редактор Codex Core. HEAD `755bfe426337c221aaf74ecb1955d09de6537384`, локальные C393–C410; исходники и рабочий diff просмотрены. Входы Synthetic, build/restore/tests/runtime/qualification — NotRun. Изменения не вводят контрактов, pins, флагов или межпроектных передач. Full-BIR A12/A17 остаётся CandidateOnly.

Затронутая область: Core Roslyn `Behavioral/OwnedConstantLookup.cs`, `OwnedConstantLookup.Shape.cs`, `BehavioralScalarExpressionLowerer.cs`, `RoslynScalarEffectPreflight.cs`, `RoslynBehavioralScalarControlFlowBuilder.cs`, `RoslynAdmission.cs`, `OwnedScalarExpressions.cs`, `PackedStateExecutableGraph.cs` и owned-closure/source-verifier consumers. C405/C406 ограничивают rectangular scalar tables рангом 2–4, размерами >0 и произведением ≤256; каждая координата доказывается отдельно до row-major lowering в typed BIR ROM/Select. C407 принимает только принадлежащую методу неизменяемую локальную таблицу без escape, максимум 65536 operations при сканировании, depth 256 и максимум 16 таблиц в CFG. C408 связывает Rank/Length и dimension intrinsics только с доказанной таблицей и constant Int32 axis. C409 (FG-02 T01/T02, потребитель FG-04) переносит интервал по built-in unchecked conversion, если отображённый диапазон не пересекает destination wrap; BIR Convert сохраняется. C410 допускает shared table identity в ациклическом single-result scalar CFG при точном symbol/tree/span/type совпадении с `cfg.OriginalOperation`; binding проходит join только при `ReferenceEquals` identity на всех predecessor. Для array нет phi. Различные branch creations, циклы, escape, превышение лимитов и неполное range proof сохраняют typed refusal.

Сверка выполнена командами `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, просмотром исходного diff и `git diff --check HEAD`. Последняя проверяет только whitespace. Результаты поведения — NotRun; конкретные Synthetic сценарии C405–C410 внесены в [TEST_TODO](../../TEST_TODO.md). Handoff Core/HB обмена не активирует и не заявляет Integrated.

## C411–C417 · Core Roslyn · SourceReviewed

Редактор Codex Core. В HEAD `4620abaf9ea7eb022c0dab6111505d30ec4bcbc0` вошли C393–C410 и промежуточный код C411–C414. Проверенный комплект C411–C417 включает локальные исправления обработки `null`, запрета передачи строк и проверки границ. Входы Synthetic. Сборка, restore, тесты, runtime и qualification — NotRun. Межпроектные схемы, pins и обмен не менялись. A12/A17 остаются CandidateOnly.

Владелец Core Roslyn. Проверены `OwnedConstantLookup.Jagged.cs`, `OwnedConstantLookup.Shape.cs`, `OwnedConstantLookup.cs`, `BehavioralScalarExpressionLowerer.cs`, `RoslynScalarEffectPreflight.cs`, обход вызовов, `PackedStateExecutableGraph.cs` и `PackedStateSsaBuilder.cs`. Для FG-04 M03/M04 путь `TryJaggedRead` → `LowerJagged` принимает свежие неизменяемые `T[][]` до 256 слов с доказанной строкой и столбцом. C413–C416 учитывают форму строки, связанные условные индексы и отсчёт от конца. Пустые строки, `null`, дополнительные уровни вложенности, передача ссылок, неверная ось и недоказанная безопасность чтения сохраняют отказ.

Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD` и `git diff --check HEAD`. Ошибок форматирования нет. C417 в M05 выбирает константу для одинаковых слов, арифметику для равномерных смещений и ROM или `Select` для нерегулярных. Выбор целевой RAM по бюджету открыт. Сценарии переданы в [TEST_TODO](../../TEST_TODO.md). Статус SourceReviewed, подтверждения Integrated нет.

## C418–C423 · Core CIRCT · SourceReviewed

Редактор Codex Core. На ревизии `949e20ea63d0d87d1cdc6c4c8f7032039a90ab54` сверены изменения `RomDecisionPlan.cs`, `RomHwirExpansion.cs`, `ScalarCirctMlirLowerer.cs`, `HierarchicalCirctMlirLowerer.cs` и `ClockedRegisterSystemVerilogEmitter.cs`. C418–C421 выбирают реализацию ROM по числу узлов с сохранением нулевого ответа за границей. Пределы составляют 257 узлов для скалярного модуля и 4096 узлов вместе с экземплярами для иерархии. Отказы — `HWC0702` и `HWC0712`. C422 объединяет точные метки `case` в SystemVerilog. C423 сохраняет отдельные идентификаторы одинаковых чтений через `bitcast` в комбинационном экспорте.

Входы Synthetic, статус SourceReviewed. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD` и `git diff --check HEAD`. Полный срез проверен через `git diff --check 9c2b62d43246c49294fce268e566daa0b87486cb`. Ошибок форматирования нет. Сборка, restore, тесты, runtime и qualification — NotRun. Сценарии переданы в [TEST_TODO](../../TEST_TODO.md). Расписание, контракты и pins не менялись. Выбор физической RAM, задержка и площадь не подтверждены. Межпроектный обмен не выполнялся.

## C424–C431 · Core Scheduling · SourceReviewed

Редактор Codex Core. HEAD `949e20ea63d0d87d1cdc6c4c8f7032039a90ab54`, локальные изменения C424–C431. Владелец Core Roslyn и Scheduling. В `RamInductionAddress.KnownBits.cs`, `RamInductionAddress.cs` и `RamInductionAddress.PeriodicShift.cs` C424–C427 уточняют адреса из проверенных операций BIR `s32/u32`. Анализ ограничен 128 посещениями и глубиной 32, кэш вмещает 4096 запросов. Маски, младшие нули множителей и допустимые сдвиги ограничивают значимые биты промежуточного слова. C430 переносит множества остатков по модулю 64 для не более 64 пар. Итоговый индекс требует проверки всех 32 бит и глубины банка до 64 ячеек.

C428 в `RamWritebackSchedule.cs` различает отсутствие пересечения, точное минимальное расстояние и недостаточное доказательство. В последнем случае `AddCarriedBankOrders` требует исходные рёбра чтения, захвата записи, передачи значения следующему чтению и commit. Неполный порядок приводит к отказу. C429 учитывает противоположные биты общего слова SSA только в одной фазе. Число портов и такт commit остаются прежними.

C431 меняет `TransactionBlockOrder.cs`. Метод `NeedsForwarding` сопоставляет одновременно активные строки двух таблиц одного блока с одинаковыми значениями общих селекторов. До трёх селекторов на таблицу. Решение используют `BehavioralStateSnapshotTransitionInterpreter.Transaction.cs`, `RamScheduleProjection.cs` и `TransactionFsmMaterializer.cs`. Сохраняются обязательные зависимости и атомарная фиксация записи.

Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD` и `git diff --no-index --check -- /dev/null src/CircuitWeave.Orchestration/RamInductionAddress.KnownBits.cs`. Проверка оформления не выявила замечаний. Для нового файла код 1 отражает наличие отличий от пустого файла. Входы Synthetic, конфигурация сборки не выбиралась. Сборка, restore, тесты, runtime и qualification — NotRun. [Запросы QA](../../TEST_TODO.md#cw-functional-gap-acceptance) переданы отдельно. Схемы и межпроектный обмен не менялись. Для FG-06 владелец Core Scheduling ожидает целевые pins ресурсов и задержек для проверки сертификата. До этого full-BIR остаётся CandidateOnly.

## C432–C433 и CS0266 · Core Roslyn/Scheduling · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. В `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` C432 прослеживает до 16 промежуточных блоков на каждой ветви. Допускается прямой переход к слиянию. Оба пути должны вести к одному слиянию с разными непосредственными предшественниками. Боковой вход, развилка или обратное ребро внутри пути исключают прямое доказательство `TraceArm`; C434 отдельно может вывести только необходимые edge facts, если все рёбра остаются forward и условия доказаны.

C433 в `ResolveSelector` восстанавливает логический параметр по полному набору входов phi с одинаковым типом, номером параметра и полярностью. Вторая допустимая форма использует противоположные константы из двух проверенных предшественников с учётом инверсии ветвления. При превышении 32 посещений или 8 шагов в блоке сохраняется локальная идентичность SSA. В FG-04/06/11 решение `NeedsForwarding` используют BIR, календарь и FSM. Межпроектный обмен, схемы и pins не менялись.

В `RamInductionAddress.cs` исправлено CS0266. При отсутствии `ProducerOrder` анализ возвращает `null`. Статус SourceReviewed, входы Synthetic, full-BIR CandidateOnly. Для FG-06 отсутствуют целевые pins. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff HEAD -- src` и `git diff --check HEAD`. Сборка, restore, тесты, runtime и qualification — NotRun.

## C434–C436 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`, локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. C434 переносит до семи предыдущих условий и текущее условие по рёбрам CFG. После слияния наследуются только общие условия. C435 учитывает до трёх селекторов и исключает вход phi лишь при доказанном противоречии. Для неполных таблиц проверяются более короткие наборы селекторов. C436 восстанавливает параметр или его инверсию по логическому phi с 2–8 входами, если оба значения представлены константами непосредственных родителей и полярность подтверждена на каждом ребре.

Предел `TraceArm` в 16 блоков сохраняется. На более длинных путях обязательные условия доказываются отдельно. При нехватке данных действуют прежние проверки SSA. Контракты и схемы не менялись. Входы Synthetic, full-BIR CandidateOnly, целевые pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD`.

## C437–C439 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`; просмотрены локальные изменения `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. C437 нормализует Boolean BIR-формулы над не более чем тремя стабильными входами в таблицу истинности; применяются пределы 32 посещения на разбор и 4096 записей кэша. Поддерживаются типизированные `Copy`, `LogicalNot`, bool `BitwiseAnd/Or/Xor`, `Equal/NotEqual` и `Select`. C438 разрешает использовать нормализованную формулу как стабильный selector через CFG и phi при точных типах, доступности определений и доказанных edge facts. C439 сравнивает строки адресных таблиц под общими назначениями входов формул и guard, чтобы пропускать передачу только при доказанном отсутствии совпадающих адресов. Неизвестные формулы и связи остаются возможными, бюджеты и максимум три входа ограничивают доказательство. Контракт, порядок фиксации записи и число физических портов не менялись. Входы Synthetic; full-BIR CandidateOnly, target pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD`.

## C440 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`; проверена локальная реализация в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. Boolean phi восстанавливается по формулам предшественников в последовательности полных forward joins с 1–8 предшественниками. Общий набор ограничен тремя стабильными входами; обязательные edge conditions ограничивают возможные строки. Пересекающиеся области двух предшественников должны согласовываться, и доказательство принимается только при покрытии всех восьми строк таблицы. Несогласованное или неполное покрытие оставляет прежнюю SSA identity/fallback. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют; сборка, restore, тесты, runtime и qualification — NotRun.

## C441 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`; проверен `TransactionBlockOrder.cs`. `TransactionGuard.Exclusive` сразу доказывает несовместимость одинакового selector с противоположными полярностями, а для формульных guards проверяет пересечение активных наборов по максимум трём общим входам. `FillModels` и `EnabledCells` ограничивают адресную partition активностью записи и чтения даже когда одна сторона — литерал без таблицы. Это ограничение применяется только к паре одновременных эффектов; полная таблица остаётся для банковских границ, steering чтения и writeback. Unknown formula сохраняет все возможные строки. Схемы и межпроектный контракт не менялись. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют; сборка, restore, тесты, runtime и qualification — NotRun.

## C442–C446 · FG-04 M01 / FG-06 M11 / FG-11 M13 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. В `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs` C442–C443 связывают сравнения целого параметра с константами по номеру, ширине и знаковости. C444 учитывает выполнимые строки на входах phi и при передаче данных между записью и чтением. C445 переносит пороги через расширение без потери значения. C446 выбирает ветвь вложенного `Select` при однозначном результате на всей выполнимой строке. При неоднозначности учитываются обе ветви. Межпроектный контракт не менялся. Входы Synthetic, full-BIR CandidateOnly, целевые pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD`.

## C447–C450 · FG-04 M01 / FG-06 M11 / FG-11 M13 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. В `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs` C447 связывает сравнение с двумя исходными параметрами. C448 проверяет до трёх условий над шестью параметрами через ограничения разностей в `Int128`. Для неравенства проверяются оба строгих порядка. C449 переносит смещение на константу только при отсутствии переполнения во всём исходном диапазоне на каждом шаге. C450 принимает числовой phi вне входного блока при полном наборе 1–8 прямых входов с одинаковыми номером параметра, исходным типом и смещением. Общее ограничение разбора составляет 32 посещения. При недоказанном отношении путь остаётся возможным. Контракты не менялись. Входы Synthetic, full-BIR CandidateOnly, целевые pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD`.

## C451–C456 · FG-04 M01 / FG-06 M11 / FG-11 M13 · SourceReviewed

Редактор Codex Core. HEAD `2ab1854fa49c88eead713ff20bffff2abe103ecd`. В `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs` C451–C453 вычисляют диапазон индекса по условиям выбора адреса. Учитываются оба порядка неравенства и смещения в обе стороны. C454 использует обязательные условия на входах блоков, C455 заполняет невозможные строки общим объединением после проверки всех возможных строк. C456 проверяет разность параметров по прямым и обратным ограничениям. Весь диапазон должен помещаться в банк глубиной до 64 ячеек. Решение о передаче данных остаётся общим для BIR, расписания и FSM. Контракты не менялись. Входы Synthetic, full-BIR CandidateOnly, целевые pins FG-06 отсутствуют. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`, `git diff --check HEAD`.

## C457–C460 · FG-04 M01 / FG-06 M11 / FG-11 M13 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная реализация в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. C457 проецирует арифметику над двумя источниками SSA в таблицу адресов. C458 ограничивает перебор совместными отношениями и бюджетом 4096 назначений. C459 проверяет каждый промежуточный результат 32-битных сложения, вычитания и умножения. C460 переносит сравнение через умножение на константу при доказанном отсутствии переполнения, учитывая знак, нулевой множитель, делимость и округление границы. При исчерпании бюджета или отсутствии доказательства сохраняется консервативный порядок. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`; исходники просмотрены.

## C461–C463 · FG-04 M01 / FG-06 M11 / FG-11 M13 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. C461 распознаёт 32-битные аффинные цепочки сложения, вычитания и умножения на скалярную константу. Для каждой операции проверяются обе границы до сокращения выражений. C462 сравнивает разные источники с одинаковым коэффициентом, учитывая знак коэффициента, строгую границу и делимость. C463 сводит разные коэффициенты одного источника и сравнения с нулевой стороной к одному порогу. При недостаточном доказательстве сохраняется консервативный порядок. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`; исходники просмотрены.

## C464 · FG-04 M01 / FG-06 M11 / FG-11 M13 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. C464 переносит `Copy`, `UnaryPlus`, `Negate` и `OnesComplement` в аффинную форму 32-битного сравнения. Дополнение отражает ранг знакового и беззнакового слова. Знаковое отрицание требует доказательства недостижимости Int32.MinValue. Без доказательства сохраняется консервативный порядок. В `RamInductionAddress.cs:681` проверка `edge.ProducerOrder is not int before` уже исключает nullable-преобразование. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --stat HEAD`; исходники просмотрены.

## C465–C467 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs`. C465 расширяет проекцию индекса битовыми и унарными операциями, C466 учитывает сдвиги 32-битного слова и маску счётчика, C467 добавляет деление с проверкой нуля и переполнения знакового минимума при делении на −1. Проекция использует до двух источников SSA, 32 посещений и общий бюджет 4096 назначений. Неподтверждённое вычисление исключает проекцию целиком. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C468–C471 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. C468 выбирает вложенный Select по доказанному условию и полярности. C469 разрешает единственный возможный вход полного forward phi с учётом области входного блока. C470 использует факты ребра и необходимые условия входа для маски родителя и допускает выбранное константное дерево. C471 добавляет числовому источнику вне условий полный диапазон при свободном слоте. Максимум шесть числовых источников, общий бюджет 4096 назначений. Неоднозначный выбор или превышение лимита сохраняют консервативный порядок. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C472–C474 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. C472 поддерживает до шести общих числовых слотов для условий и выражения. C473 замыкает разности через все слоты и перебирает совместные ранги с учётом отношений. C474 предварительно проверяет ёмкость независимых диапазонов и ограничивает посещение префиксов шестикратным бюджетом назначений. При превышении лимита маска обнуляется целиком. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C475–C477 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `BehavioralStateSnapshotTransitionInterpreter.Addresses.cs` и `TransactionBlockOrder.cs`. C475 повторяет проекцию корня с общим выбором родителя для вложенных phi. C476 повторяет Select с учётом инверсии и области селектора. C477 добавляет локальные условия альтернатив и объединяет только полные маски. На обращение выделено до 64 альтернатив, бюджеты назначений и префиксов остаются общими. При неполной проекции сохраняется консервативный порядок. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C478–C480 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `RamGuardExclusion.cs`, `TransactionBlockOrder.cs` и `RamScheduleProjection.cs`. C478 учитывает беззнаковое деление на степень двойки через логический сдвиг. C479 учитывает знаковые делители ±2^k, кроме −1, с поправкой к нулю для отрицательного делимого и ненулевого остатка. C480 использует общее доказательство конфликта RAW для локальных WAR/WAW одного блока. Публичный граф памяти, физические порты и commit сохранены. Сертификат проверяется для фактической проекции расписания. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C481–C483 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `RamInductionAddress.cs` и `RamInductionAddress.PeriodicRecurrence.cs`. C481 добавляет типизированное деление на доказанную ненулевую константу s32/u32, исключая знаковый делитель −1. C482 разбивает монотонный хвост знакового частного на окна постоянного значения. C483 требует полного 32-битного состояния при рекуррентной проверке деления. Для беззнаковой степени двойки учитываются наблюдаемые биты. При отсутствии доказательства сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C484–C486 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `RamInductionAddress.cs` и `RamInductionAddress.PeriodicCondition.cs`. C484 распознаёт линейную арифметику u32 с непрерывным знаковым представлением хвоста. C485 разбивает окна unsigned деления при смене знакового представления. C486 использует общую прогрессию составного индекса для наблюдаемых битов. Проверяются промежуточные типы, границы и бюджет обхода. При неподтверждённом представлении сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C487–C489 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `RamInductionAddress.cs`. C487 группирует периоды операций адреса и guards в две согласованные группы. C488 вычисляет конечную маску по орбитам со счётчиками повторов и неполным хвостом. C489 сравнивает пару адресов со сдвигом в `TryShortGuardedDistance` с учётом активности. При превышении бюджета или неподтверждённой маске сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C490–C492 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `RamInductionAddress.cs`. C490 разделяет вложенные операции со сверхдлинным периодом. C491 учитывает SegmentedSelect и границы окон. C492 поддерживает до восьми изменяющихся частей двух адресов и guards с раздельными началами. Константы окна не занимают слоты. Нулевой период допускается как константа только после проверки BlockEnd на всём окне. При нехватке слотов, бюджета или подходящего разбиения частичная маска отбрасывается. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C493–C495 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальные изменения в `RamInductionAddress.cs`. C493 перечисляет редкие активные обращения в окне и хранит упорядоченные offsets по ячейкам. C494 находит строго соседние обращения на положительном расстоянии, включая расстояния свыше 64. C495 сохраняет последнее активное обращение производителя к каждой ячейке на границах окон и использует отдельный бюджет 4 × 65536. При незавершённом перечислении остаётся прежний консервативный путь. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходники просмотрены.

## C496 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C496 ограничивает быстрый residue-путь `WindowDistance` случаем `p == q`. При разных периодах остаточная позиция не равна реальной дистанции итераций, поэтому сохраняется консервативный replay-путь. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C497 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C497 обрабатывает один изменяющийся лист за один полный период вместо бездоказательного отказа. Каждая ячейка и активность проверяются перед публикацией маски, а второй адрес проверяется на совпадение. При пустом результате или выходе за глубину сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C498 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C498 для неравных периодов с общим циклом до 65536 выполняет точный скан одного цикла и периодического хвоста перед консервативным residue-путём. Проверяются границы ячеек, ActiveAt, sameIteration и carried latest. При отсутствии полного цикла или выходе за глубину сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C499 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C499 передаёт carried latest в ExactWindowDistance, переводит входные timestamps в относительные координаты окна и возвращает обновлённые последние активные записи. Для sameIteration latest не изменяется. Граница окна и выход за диапазон ячейки дают консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C500 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C500 объединяет период адреса и guard перед построением WindowEvents. При AddressPeriodAt == 0 используется полный конечный диапазон окна, без ложного периодического расширения. События остаются ограничены span и проверкой глубины ячейки. При превышении бюджета сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C501 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C501 перед публикацией маски одного изменяющегося листа проверяет и списывает полный период из общего бюджета. При нехватке бюджета, выходе за depth или пустом результате сохраняется консервативный отказ. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C502 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `ade24d33805cee0325ae763f7e2fba3ca7756389`; локальная правка в `RamInductionAddress.cs`. C502 отключает оптимизированный skip для carried-проходов, сохраняя latest при посещении всех итераций. Skip остаётся для sameIteration, где latest не требуется. При отказе сохраняется консервативный полный проход. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C503 · FG-04 M01 / FG-11 M13 / FG-06 M11 · SourceReviewed

Редактор Codex Core. Базовый HEAD `f08741cd8e75d6bef3610373d339ab9fb5b42ee0`; локальная правка в `RamInductionAddress.cs`. C503 добавляет `TryReplaySkippedEvents` для carried-режима. Перед переходом через skipAt/resumeAt полностью строится таблица событий пропущенного окна, строгая последовательность consumer-after-producer сохраняется, latest переносится по каждой ячейке, nearest обновляется минимумом. При неполной таблице или исчерпании бюджета сохраняется полный консервативный проход. SameIteration использует прежний быстрый skip. Входы Synthetic, full-BIR CandidateOnly, target pins FG-06 отсутствуют. Межпроектный контракт не менялся. Сборка, restore, тесты, runtime и qualification — NotRun. Исходник просмотрен; выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`.

## C505 · FG-05 / FG-06 · Scheduling → HWIR · SourceReviewed

Редактор Codex Core. Базовый HEAD `f08741cd8e75d6bef3610373d339ab9fb5b42ee0`; локальная проверка `AdmittedStepHwirMaterializer.cs`. Материализатор после проверки четырёх effects, трёх reads, NextMemory длиной 65 536, SHA-256 и target pins всегда возвращает typed refusal. Валидированный admitted Step schedule не имеет HWIR consumer. Это сохраняет отказ за границей профиля и не создаёт неподтверждённый экспорт. Входы Synthetic, full-BIR CandidateOnly. Сборка, restore, тесты, runtime и qualification — NotRun. Межпроектный контракт не менялся. Выполнены `git rev-parse HEAD`, `git status --short`, `git diff --check HEAD`; исходник просмотрен.

## C509 · FG-03 C06 · RamLoopBound/v2 · Proposed

Редактор и владелец Core (Codex), HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b` с локальными C506–C508. Заняты Frontend.Abstractions/RamLoopBound.cs, Frontend.Roslyn/Behavioral/{TransactionFsmBir,TransactionLoopBound,BehavioralStateSnapshotTransitionInterpreter.Transaction}.cs и Orchestration/{RamControlBinding,RamWritebackHeaderFusion}.cs. Прямой путь TransactionLoopBound.Derive → RamControlBinding.ValidatePhysical. Предложено необязательное поле SecondBoundInput (при null отсутствует), ровно два разных номера по возрастанию, оба Int32 из одной транзакции. Типы проверяются по параметрам BIR и регистрам cw_arg, сохраняются BirSha256, маски, проверка переполнения, глубина 8, 256 узлов и исходный лимит тактов. Сначала читатели Core, затем вывод пары. Новых флагов и внешнего writer нет. Для внешней передачи отсутствует подтверждение поддержки v2 владельцами потребителей HB/Studio, обмен не заявляется. Поведение NotRun.

C509 · RamLoopBound/v2 · ReaderReady (Core, SourceReviewed). Редактор Codex Core. Проверены HasCanonicalLoop, интерпретатор снимка, ValidatePhysical и RamWritebackHeaderFusion. Пара требует обоих регистров Int32, старый путь без второго поля сохраняется. Внешние читатели не подтверждены.

C509 · RamLoopBound/v2 · WriterReady внутри Core. Редактор Codex Core. Roslyn связывает символы одного метода, BIR выводит упорядоченную пару Int32, Orchestration проверяет использование обоих регистров. SourceReviewed и BuildConfirmed для Core Frontend.Roslyn и Orchestration Release --no-restore на указанной ревизии с локальными C506–C509. Команды и ограничения в [C509](../../TEST_TODO.md#c509--fg-03--c06--syntheticnotrun). Поведение NotRun. Внешний обмен и Integrated не подтверждены.

## C510 · FG-03 C06 · RamLoopBound/v2.1 · Proposed

Редактор и владелец Codex Core. HEAD `82309f11ad4e4fe646ae20a2805c8074104cbe7b`, локальные C506–C509. Заняты Frontend.Abstractions/RamLoopBound.cs, Frontend.Roslyn/Behavioral/{TransactionFsmBir,TransactionLoopBound,BehavioralStateSnapshotTransitionInterpreter.Transaction}.cs и Orchestration/{RamControlBinding,RamWritebackHeaderFusion}.cs. Прямой вызов TransactionLoopBound.Derive → RamControlBinding.ValidatePhysical. Для пары с узким входом добавляется необязательное поле InputPairTypes (FirstWidth, FirstSigned, SecondWidth, SecondSigned в порядке номеров). Домены 8/16 со знаком или без, 32 только со знаком. По умолчанию для пары оба Int32, у одиночного входа поле запрещено. Прежние BirSha256, глубина 8, 256 узлов и тактовый бюджет. Новых флагов нет. HB/Studio не подтверждали чтение v2.1, внешняя передача не активируется.

C510 · RamLoopBound/v2.1 · ReaderReady (Core, SourceReviewed). Редактор Codex Core. MatchesBoundInput проверяет типы пары, физический анализ требует sext или bitcast(zext) от соответствующего регистра. Читатели снимка и объединения заголовка подключены. Внешняя передача не подтверждена.

C510 · RamLoopBound/v2.1 · WriterReady внутри Core. Редактор Codex Core. При наличии узкого параметра BIR записывает обе исходные ширины и оба знака по возрастанию номеров. Для пары Int32 и одного параметра описание типов не публикуется. Core Frontend.Roslyn и Orchestration Release --no-restore BuildConfirmed на указанной ревизии с C506–C510. [Команды и ограничения C510](../../TEST_TODO.md#c510--fg-03--c06--syntheticnotrun). Обмен с HB/Studio, runtime и квалификация не подтверждены.

### CW-C549-RAM-ADDR · FG-04 · Proposed

Редактор Codex Core. Владелец Core HWIR/CIRCT. Версия формата `hwir/v0.1`, профиль `hwp-bounded-ram-1r1w-v1`; расширяется грамматика графа адреса существующих узлов. HEAD Core `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальный C547 меняет закрепление исходников BIR, C548 меняет доказательство маски по локальным переменным; оба порождают прежние AND-адреса. Файлы текущего этапа: `src/CircuitWeave.HWIR/HwBoundedRamAddress.cs`, `src/CircuitWeave.HWIR/BoundedHwirSemanticValidator.cs`, `src/CircuitWeave.Backend.Circt/ClockedRegisterSystemVerilogEmitter.cs`.

Предложение для потребителей: прямой порт с шириной адреса либо знаковый 32-битный порт и завершающий AND с 32-битной константой в диапазоне от 0 до depth−1. Перед AND допускается один встроенный ADD с 32-битной константой и модульным переполнением без ошибок. Глубина от 2 до 4096, максимум 10 узлов модуля; геометрия, порядок чтения/записи, исходные pins, флаги, схема и профиль прежние. Прямой вызов: `FailClosedHardwareIrValidator.Validate` и штатный SystemVerilog-генератор CIRCT для данного профиля. Недостающий вход для активации writer: проверенные положительные и отрицательные входы для HWIR/RTL и передача адресного вычисления из BIR, включая повторную проекцию закреплённого снимка. Передача HB/Studio остаётся вне этого этапа.

ReaderReady на уровне SourceReviewed и BuildConfirmed для Core HWIR/CIRCT. `dotnet build src/CircuitWeave.Backend.Circt/CircuitWeave.Backend.Circt.csproj -c Release --no-restore -v:q` завершился с 0 ошибок и 643 предупреждениями. Общий разбор проверяет конечную маску, точный знаковый порт, модульный ADD и принадлежность узлов адресным цепочкам. Генератор `ClockedRegisterSystemVerilogEmitter.Emit` потребляет проверенный HWIR. Поведение HWIR и RTL — NotRun, [C549](../../TEST_TODO.md#c549--fg-04--m01--syntheticnotrun). Для WriterReady владельцу Core Roslyn нужно обновить `PersistentStraightRamMaterializer` и сохранить арифметику адреса в исходном BIR. Integrated требует фактического обмена закреплёнными артефактами.

C550 · подключение производителя Core Roslyn по той же грамматике и версии. HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C549 закрепляют снимок v2, расширяют доказательство маски и подготавливают HWIR/CIRCT. Владельцы файлов: Core Roslyn ведёт `RoslynBoundedRamMaterializer.cs` и `PersistentStraightRamMaterializer.cs`; прежние файлы потребителей C549 остаются за Core HWIR/CIRCT. BIR использует существующие типизированные `Add`, `BitwiseAnd` и константы Int32, без изменения формата или флагов. Лимиты и доказательство конечной маски C549 сохраняются. Прямые вызовы `ExtractBoundedRam`, `ExtractMemoryBir` и `MaterializeMemoryBir` с повторной проекцией закреплённого снимка v2. До завершения этапа состояние передачи ReaderReady. Для Integrated требуется фактический обмен BIR/HWIR и сопоставление RTL с независимым ожиданием.

C550 · WriterReady на уровне SourceReviewed и BuildConfirmed для Core Roslyn. Производитель выводит существующие инструкции BIR Add и BitwiseAnd; `PersistentStraightRamMaterializer` проверяет типы, аргумент, смещение и границу конечной маски перед построением HWIR. Повторная проекция снимка v2 выполняет те же проверки исходников. Release Roslyn frontend собрался с 0 ошибок и 1150 предупреждениями. Сценарии через штатные вызовы и независимое сравнение RTL — NotRun, [C550](../../TEST_TODO.md#c550--fg-04--m01--syntheticnotrun). Для Integrated ещё требуется проверить фактический обмен на закреплённых артефактах.

### CW-C553-FU-ROUTE · FG-05/06 · Proposed

Редактор Codex Core. Владелец Core Orchestration. HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальный C552 выравнивает один общий операнд коммутативных ветвей и публикует один маршрут. Код текущего этапа — `ConditionalUnitAllocation.cs`. Читатели Core — `ArchitectureCheckpointCodec.cs`, `HardwareScheduleComposition.cs` и `FixedCompositionMapping.cs`. Проверка исходников читателей: массив `ConditionalUnitBinding.Operands` может быть пустым, логические связи с двумя исходными операциями и исходным условием идут по другим полям. Для этого среза Core читатели SourceReviewed, ReaderReady на уровне формы исходников.

Схемы и версии существующие: `circuitweave.architecture-checkpoint/v1`, `circuitweave.fixed-bindings/v2…v4`. Пустой массив маршрутов означает отсутствие физических входных мультиплексоров при точном равенстве двух чистых ветвей. Исходные операции имеют прежние идентификаторы, ссылки на условие и исходные стороны; физический результат один. Действуют прежние флаги, ограничения задачи и pins источника, новый граф и массив маршрутов входят в существующий дайджест распределения. Штатный вход Core — `HardwareVariantCompiler` через `HardwareScheduleComposition.PrepareAsync`. Для Integrated требуются повторное открытие закреплённого checkpoint, перестроенный сертификат и независимая сверка результата. Внешние читатели HB/Studio в этом этапе не проверяются.

C553 · WriterReady внутри Core на уровне SourceReviewed и BuildConfirmed. Release Orchestration через `dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -v:q` собрался с 0 ошибок и 1048 предупреждениями. При совпадении вычислений распределитель оставляет одну физическую операцию под исходным идентификатором результата, без входного мультиплексора, и учитывает освобождение ресурсов до построения расписания. Проверки фактического checkpoint, сертификата и RTL — NotRun, [C553](../../TEST_TODO.md#c553--fg-0506--a06--syntheticnotrun). Для Integrated ещё требуется сквозная проверка закреплённых артефактов. Внешний допуск не заявлен.

### CW-C554-STA-LANES · FG-05/06 · Proposed

Редактор Codex Core. Владелец Core Verification/Scheduling. HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C553 оставляют структуру сертификата Step/STA прежней; C552–C553 расширяют независимый путь чистых скалярных операций. Файл текущего этапа `src/CircuitWeave.Verification/Scheduling/StepStaScheduleContract.cs`, штатный источник явных параметров — `PinnedStepSchedule.CreateScheduledStep`. Версия `StepStaScheduleV1`, существующая схема `ScheduleAssignment.ResourceInstance`: экземпляры [0, Capacity), без новых полей, флагов или форматов. BIR, образ, точный символ и привязка попытки сохраняются. Общая память 1R/1W, одно обращение, нулевое ожидание, задержка чтения 0…30, запись немедленная, заданный II 1…32 с проверкой нижней границы, завершение не позднее 1 000 000 тактов.

Читатель `CheckMemoryCalendar` повторно проверяет сертификат и воспроизводит детерминированное размещение. Прежнее допустимое размещение на экземпляре 0 остаётся допустимым при повторной проверке. После готовности этого пути `CreateSerial` может назначать следующий PC второму явно разрешённому экземпляру, когда ранний запуск конфликтует с занятостью или II первого. Независимые входы для Integrated: реальные параметры цели и проверенная пара календаря и эффектов закреплённой попытки. Профиль перехода памяти для HWIR `Cpu.Step` остаётся отдельной открытой передачей.

C554 · ReaderReady → WriterReady внутри Core на уровне SourceReviewed и BuildConfirmed. `CheckMemoryCalendar` сверяет календарь нового детерминированного размещения либо прежнее точное расписание на экземпляре 0. `CreateSerial` использует экземпляр 1 только при объявленной цели с ёмкостью не менее двух и конфликте раннего запуска с первым. Release Roslyn frontend собрался с 0 ошибок и 1633 предупреждениями. После добавления диагностического отказа для отсутствующего списка портов финальная инкрементальная сборка завершилась с 0 ошибок и 483 предупреждениями. Сценарии сертификата, закреплённой попытки и календаря — NotRun, [C554](../../TEST_TODO.md#c554--fg-0506--a07--syntheticnotrun). Для Integrated ещё нужны подтверждённый профиль цели и проверенный обмен для этой попытки.

<a id="cw-c555-fg"></a>

### CW-C555-FG · FG-02…06/10 · Proposed

Редактор Codex Core. Владелец Core Roslyn/Orchestration/Verification. HEAD Core `825e9a46842ed6210ebbd93aa4b2da5814bd162a`, локальные C547–C554 дают закрепление помощников, ADD/AND в RAM, checked lowering, разделение FU и второй экземпляр STA. HB `4668d3c5d703f5174e45fc088645304fa18f500d`, Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, изменений HB и Studio от этого пакета нет. Заняты C555 (RoslynBoundedRamMaterializer.cs), C556 (RoslynScalarOperationFacts.cs), C557 (ConditionalUnitAllocation.cs) и C558 (StepStaScheduleContract.cs, PinnedStepSchedule.cs).

C555–C557 сохраняют BIR, снимок v2, hwir/v0.1 и fixed-bindings/v2…v4. Потребители прежних ADD/AND, Select и маршрутов проверяются до расширения производителя. Входы через ExtractBoundedRam, ExtractMemoryBir/MaterializeMemoryBir и HardwareVariantCompiler. Для C558 предлагается дополнительная проверка StepStaScheduleV1 по внешним параметрам цели перед возвратом CreateScheduledStep. Семь операций, общая память 1R/1W, immediate write, zero wait, read latency 0…30, II памяти от latency+2 до 32, до 31 строки FU, retirement ≤ 1 000 000. Проверяются точные clock/period, delay, профили address/next-PC и строки capacity/II, включая occupancy и latency операций. Схема сертификата, флаги, pins попытки, исходников и BIR прежние. Для Integrated нужны независимый комплект SEM1/SEM2, подтверждённая цель и фактический обмен одной попытки. Внешняя публикация и effectful Step HWIR остаются закрыты.

C558 · ReaderReady внутри Core Verification. `CheckTargetCalendar` проверяет полный профиль вызывающей стороны поверх проверки C554, включая совместимость прежней дорожки 0. SourceReviewed и BuildConfirmed через Release Orchestration с зависимостями. C555–C557 используют прежние читатели BIR, HWIR/CIRCT и fixed mapping без изменения схем. Для C558 следующий шаг Core Roslyn — передать в проверку те же явные параметры цели на обоих путях кандидата.

C555–C558 · WriterReady внутри Core на уровне SourceReviewed и BuildConfirmed. Редактор Codex Core. Адресный вызов с одним переменным аргументом и до двух констант сводится к прежнему ADD/AND. Скалярные условия принимают деление и остаток на +1. Для пары унарных `not` разделение FU сохраняет исходные операции в привязке. Обе ветви `EvaluateStepScheduleCandidate` передают профиль цели в `CreateScheduledStep → CheckTargetCalendar`. По пяти файлам Actual8080 SHA-256 совпали с [SEM1/SEM2](../CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md). [Сборки и границы C555–C558](../../TEST_TODO.md#c555--fg-0204--m01--syntheticnotrun).

Integrated не заявлен. Владелец CPU должен утвердить исходники и ожидаемые векторы, Host/HB — передать закреплённые байты одной попытки, владелец цели — подтвердить память и характеристики FU. Core Verification сверяет независимые ожидания с наблюдаемыми эффектами и календарём. Core HWIR отвечает за отсутствующий профиль перехода памяти и состояния. До его появления `AdmittedStepHwirMaterializer` сохраняет отказ. Runtime и квалификация NotRun.

### C559 · FG-02/04 M01 · SourceReviewed

Редактор Codex Core Roslyn, HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с C547–C559. В RoslynBoundedRamMaterializer.cs разрешено смещение после маски при доказательстве всех битов итогового индекса. Через вызовы передаются и недоказанные биты, выдача BIR требует их полного исключения. Штатные пути C555 и форматы ADD/AND, снимка, HWIR и RTL прежние. Release Roslyn BuildConfirmed. Core Verification предстоит независимое сравнение прямой и сохранённой проекций по [C559](../../TEST_TODO.md#c559--fg-0204--m01--syntheticnotrun).

### C560 · FG-02/04/10 M01/T13 · SourceReviewed

Редактор Codex Core Roslyn. HEAD `825e9a46842ed6210ebbd93aa4b2da5814bd162a` с C547–C560. RoslynBoundedRamMaterializer.cs проверяет checked-операцию по исходному дереву до свёртки смещений, затем применяет доказательство C559. Отдельные обновления локального Int32 не публикуют результат префикса или постфикса. Схемы BIR, HWIR, снимка, лимиты и pins C555 прежние. Release Roslyn BuildConfirmed. Core Verification сверяет прямой индекс, вызов и повторную проекцию до RTL по [C560](../../TEST_TODO.md#c560--fg-020410--m01t13--syntheticnotrun).

C560 · При завершении этапа HEAD сменился на `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b`. Код C560 вошёл в эту ревизию, повторная сборка Roslyn подтверждена. Редактор Codex Core.

### CW-C561-CMP · FG-05/06 A06 · Proposed

Редактор Codex Core Orchestration. HEAD `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b`, локальная документация C560. Файл ConditionalUnitAllocation.cs. Штатный вход HardwareVariantCompiler → HardwareScheduleComposition.PrepareAsync. Схемы architecture-checkpoint/v1 и fixed-bindings/v2…v4 прежние. Для двух прямых сравнений одного Select сохраняются логические ветви, 0…2 входных маршрута и один физический компаратор. Тип входного mux определяется операндом сравнения. Требуются явные timing и ресурс соответствующего Select, когда нужен маршрут. Прежние лимиты 128 строк timing и 32 ресурса, pins и флаги без изменений. Читатели Core используют типы узлов HWIR и перепроецированный граф расписания. Для Integrated нужны закреплённый checkpoint и независимая сверка сертификата и RTL.

C561 · ReaderReady → WriterReady внутри Core на уровне SourceReviewed и BuildConfirmed. ScheduleProblemBuilder потребляет точную сигнатуру каждого входного Select и строит рёбра с задержкой производителя. FixedPipelinePlan и DescribeRoots сохраняют типы и связь ветвей с результатом. Распределитель поддерживает прямые Equal и LessThan для 32/64-битных целых и Equal для bool. Расход входных мультиплексоров учитывается в их собственном пуле после освобождения исходного Select. Для профиля Actual8080 P0 владелец цели ещё должен предоставить явные строки сравнений и мультиплексоров. Новые строки автоматически не назначаются. Core Verification отвечает за [проверки C561](../../TEST_TODO.md#c561--fg-0506--a06--syntheticnotrun). Integrated и runtime не подтверждены.

### CW-C562-P0 · FG-05/06 A03/A06/A18 · Proposed

Редактор Codex Core Roslyn. HEAD `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b`, локальные C560 и C561 добавляют документацию и размещение компараторов в ConditionalUnitAllocation.cs. Файлы C562 — Cpu8080P0ResourceCatalog.cs, Cpu8080P0FunctionalUnitCatalog.cs. Для обоих вариантов `cw.cpu8080.p0.fu/v1` добавляются именованные необязательные шаблоны сравнения и выбора. Параметры только от владельца цели, без значений по умолчанию. Прежние схемы TimingBindings/Resources и pins, до 128 операций и 32 ресурсов при планировании, occupancy и II 1…32. Прямые вызовы BuildProblem и BindForAllocation для чистого BIR. ReaderReady по C561 внутри Core — HardwareScheduleRequest.Timing/Resources и ConditionalUnitAllocation принимают типизированные строки Select. Путь STA использует прежнее связывание по задействованным операциям. Для Integrated нужны параметры цели и проверенный обмен с планировщиком.

C562 · WriterReady внутри Core на уровне SourceReviewed и BuildConfirmed. Обе ветви P0 содержат отдельные шаблоны equal, less_than и select с суффиксом типа. BuildProblem использует задействованные строки, а BindForAllocation добавляет закреплённый Select данных при наличии булевого Select и сравнения соответствующего типа. Вызывающая сторона передаёт TimingBindings и Resources в HardwareScheduleRequest. Связывание STA и проверка его формы прежние. Для Integrated владелец цели предоставляет параметры, Core Verification сверяет физический граф по [C562](../../TEST_TODO.md#c562--fg-0506--a03a06a18--syntheticnotrun).

### CW-C563-ALLOC · FG-05/06 A18 · Proposed

Редактор Codex Core. HEAD `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b`, локальные C560–C562 включают типизированные маршруты и каталог P0. Владелец общих типов Core Verification (ScheduleAllocationCatalog.cs), потребитель Core Orchestration (HardwareVariantCompiler.cs), производитель Core Roslyn (BehavioralScheduleFunctionalUnitCatalog.cs и Cpu8080P0FunctionalUnitCatalog.cs). Контракт IScheduleAllocationCatalog v1 принимает проекцию одного корня, возвращает прежний BehavioralScheduleCatalogBindingResult с перенаправлением типа из Roslyn. Прямой вызов CompileWithCatalogAsync для графа до 16 корней с пустыми Timing и Resources. Объединение только совпадающих параметров по сигнатуре и ресурсу, до 128 строк и 32 ресурсов. RequestSha256, snapshot, target, флаги, календарь и сертификат проверяются прежним путём после подстановки строк. Внешние схемы не меняются. Для Integrated требуется цель владельца и наблюдаемая передача проекций в физический граф.

C563 · ReaderReady внутри Core Verification/Orchestration. Release Orchestration BuildConfirmed. Обработчик принимает только явно пустые списки на входе, требует покрытие каждого корня, отвергает конфликты и подставляет отсортированные строки до ValidateVariant и вычисления ключей. Владелец запроса обязан закрепить в нём вариант и исходные параметры цели.

C563 · WriterReady внутри Core на уровне SourceReviewed и BuildConfirmed. Редактор Codex Core. Cpu8080P0AllocationCatalog вызывает BindForAllocation из Roslyn. CompileWithCatalogAsync сначала проверяет контекст с пустыми списками, затем передаёт каталогу неизменяемые копии проекций и повторно проверяет развёрнутые ограничения до поиска checkpoint. Прежний CompileAsync требует явные строки. Тип результата перенаправлен из Roslyn в Verification. Владелец запроса отвечает за исходный RequestSha256 и закрепление цели. Core Verification проверяет совместимость, конфликтующие строки и фактический обмен по [C563](../../TEST_TODO.md#c563--fg-0506--a18--syntheticnotrun). CLI и режимы допуска не изменены.

### CW-C564-CATALOG-BATCH · FG-05/06 A18 · Proposed

Редактор Codex Core Orchestration. HEAD `ac57510ca6c49f03bc13dd036ac6acc26f94ab2b` с C560–C563, файл HardwareVariantCompiler.cs. Читатели C563 IScheduleAllocationCatalog v1, CompositionKey и ArchitectureInputs принимают развёрнутые ограничения до поиска и подготовки. Входы CompileVariantBatchWithCatalogAsync (1…64 пары запроса и каталога, параллелизм 1…4) и CompileCompatibleWithCatalogAsync (один запрос и каталог). Схемы, флаги, RequestSha256 и снимок прежние. Владелец запроса закрепляет исходную цель и вариант. До Integrated необходимы независимые сертификаты, сохранённый checkpoint и сопоставление исполнения одного и нескольких вариантов.

C564 · ReaderReady → WriterReady внутри Core. Редактор Codex Core Orchestration. Ревизия `c564826c512bf230dbc9d128b35a7d6047d1187b`, SourceReviewed и BuildConfirmed для Release Orchestration. Пакет проверяет все запросы до обращения к каталогу, разворачивает ограничения по каждому корню и проверяет сертификаты до выдачи результатов. Совместимый поиск сверяет ключ архитектуры с развёрнутыми строками. Core Verification отвечает за [C564](../../TEST_TODO.md#c564--fg-0506--a18--syntheticnotrun). Для Integrated необходимы фактический обмен и подтверждённые параметры цели.

### CW-C565-CMP · FG-05/06 A06 · Proposed

Редактор Codex Core Orchestration и Roslyn. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные изменения документации C564. Core Orchestration ведёт ConditionalUnitAllocation.cs, Core Roslyn ведёт Cpu8080P0ResourceCatalog.cs и Cpu8080P0FunctionalUnitCatalog.cs. Профиль `cw.cpu8080.p0.fu/v1` расширяет точные сигнатуры Equal/LessThan на NotEqual, GreaterThan, LessThanOrEqual и GreaterThanOrEqual. Читатели Core используют прежние HWIR eq, lt_signed, lt_unsigned и вспомогательный not, привязки fixed-bindings/v2…v4 и architecture-checkpoint/v1. До двух маршрутов, однобитный результат, тип входа bool для равенства либо int/uint/long/ulong. Для инверсии нужен приватный узел сравнения с одним потребителем, задержка всего выражения задаётся явно. Лимиты и pins C563, вызов CompileWithCatalogAsync с Cpu8080P0AllocationCatalog. Для Integrated нужны параметры владельца цели и независимая сверка закреплённого checkpoint, расписания и RTL.

C565 · ReaderReady внутри Core. Редактор Codex Core Orchestration. Release Orchestration BuildConfirmed. Распределитель проверяет порядок операндов, тип и приватность внутреннего сравнения. FixedPipelinePlan назначает внутреннему узлу такт владельца. Слот маршрута соответствует физическому входу, а BIR сохраняет исходный порядок. Следующий шаг Core Roslyn добавляет строки каталога для полного выражения с собственными параметрами.

C565 · WriterReady внутри Core. Редактор Codex Core Roslyn. Оба каталога публикуют отдельные параметры для каждого сравнения. BindForAllocation выбирает входной Select соответствующего типа. Core Orchestration проверяет приватные цепочки и сохраняет исходные операции в привязке. Release Roslyn и Orchestration BuildConfirmed, [C565](../../TEST_TODO.md#c565--fg-0506--a03a06--syntheticnotrun). Для Integrated владельцу цели предстоит закрепить параметры всего сравнения, включая инверсию, а Core Verification — сверить физические маршруты, сертификат и RTL.

### CW-C566-ORDER · FG-05/06 A06/A18 · Proposed

Редактор Codex Core. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальный C565 содержит инверсии и раздельные строки сравнения в ConditionalUnitAllocation.cs, Cpu8080P0ResourceCatalog.cs и Cpu8080P0FunctionalUnitCatalog.cs. Core Orchestration ведёт первый файл, Core Roslyn два остальных. Для `cw.cpu8080.p0.fu/v1` предлагаются явные общие пулы `fu8080.shared.order_<тип>` и `fu8080.shared.order_inverted_<тип>` для int, uint, long, ulong. Первый обслуживает LessThan и GreaterThan, второй LessThanOrEqual и GreaterThanOrEqual. Сочетание общего пула с одной из его отдельных строк отклоняется. Параметры, pins, флаги, лимиты C563 и схемы checkpoint/v1 и fixed-bindings/v2…v4 прежние. Вызовы CompileAsync и CompileWithCatalogAsync через HardwareScheduleComposition. Для Integrated нужны параметры всего выражения от владельца цели и независимая сверка привязки, календаря и RTL.

C566 · ReaderReady внутри Core Orchestration. Редактор Codex Core. Release Orchestration BuildConfirmed. Распределитель проверяет обе сигнатуры, одинаковые физический opcode, инверсию и полный профиль FU. Ориентация каждого плеча проверяется независимо. Checkpoint хранит исходный граф и маршруты, а описание корней связывает обе операции с общим результатом. Core Roslyn может подключить явные общие пулы.

C566 · WriterReady внутри Core. Редактор Codex Core Roslyn. SharedOrderPools публикует восемь необязательных строк. При явном выборе общего пула BindTarget заменяет две соответствующие строки до проверки уникальности и связывания. Release Roslyn и Orchestration BuildConfirmed. Для Integrated владелец цели предоставляет параметры выбранного пула и мультиплексоров. Core Verification сверяет исходные ветви, физические слоты, расписание и RTL по [C566](../../TEST_TODO.md#c566--fg-0506--a06a18--syntheticnotrun).

### CW-C567-SHIFT · FG-05/06 A06/T12 · Proposed

Редактор Codex Core Orchestration и Roslyn. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C566 добавляют сравнения, их маршруты и общие пулы. Файлы ConditionalUnitAllocation.cs, Cpu8080P0ResourceCatalog.cs, Cpu8080P0FunctionalUnitCatalog.cs. Для двух одинаковых сдвигов одного Select предлагается общий FU с исходным кодом операции shl, ashr или lshr с маской 5/6 бит. Тип данных int/uint/long/ulong, счётчик Int32, максимум два маршрута с отдельными профилями Select. Профиль `cw.cpu8080.p0.fu/v1`, существующие схемы fixed-bindings/v2…v4 и architecture-checkpoint/v1, лимиты и pins C563. Вызовы CompileAsync и CompileWithCatalogAsync с явными параметрами. Для Integrated нужны параметры цели, независимая сверка BIR, маршрутов, checkpoint и RTL.

C567 · ReaderReady внутри Core Orchestration. Редактор Codex Core. Release Orchestration BuildConfirmed. Распределитель сверяет приватные цепочки bitcast и zext с точной сигнатурой сдвига, сохраняет маску количества битов и учитывает ресурсы каждого входного Select. Core Roslyn может подключить профили Int64 и маршрутизацию счётчика.

C567 · WriterReady внутри Core. Редактор Codex Core Roslyn. Оба каталога P0 включают ShiftLeft и ShiftRight для long. BindForAllocation дополняет явно закреплённый Select счётчика при наличии сдвига и выбора данных его типа. Данные и счётчик учитываются в соответствующих пулах, включая случай одного общего пула. Release Roslyn и Orchestration BuildConfirmed. Core Verification сверяет [C567](../../TEST_TODO.md#c567--fg-0506--a06t12--syntheticnotrun). Для Integrated требуются подтверждённые характеристики цели и фактическое сопоставление маршрутов, календаря и RTL.

### CW-C568-CONVERT · FG-02/05/06 A06/T01/T02 · Proposed

Редактор Codex Core Orchestration и Roslyn. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C567 добавляют сравнения, сдвиги и типизированные маршруты. Файлы ConditionalUnitAllocation.cs, Cpu8080P0ResourceCatalog.cs, Cpu8080P0FunctionalUnitCatalog.cs. В профиле `cw.cpu8080.p0.fu/v1` предлагается общий FU для пары одинаковых встроенных целочисленных преобразований в двух ветвях Select. Обязательны точные сигнатуры, совпадающий профиль FU, приватность промежуточного расширения, один входной Select исходного типа при разных входах. Входы 8/16/32/64 бит, существующие HWIR sext, zext, trunc и bitcast. Вызовы CompileAsync и CompileWithCatalogAsync с явными параметрами, прежние pins и лимиты C563, схемы checkpoint/v1 и fixed-bindings/v2…v4. Для Integrated нужны параметры владельца цели и независимая сверка BIR, сертификата и RTL.

C568 · ReaderReady внутри Core Orchestration. Редактор Codex Core. Release Orchestration BuildConfirmed. Реализована проверка точной сигнатуры, типа исходного Select и приватного расширения с последующим bitcast. Общий узел сохраняет исходный порядок данных и оба идентификатора ветвей. Core Roslyn может подключить строки каталога для преобразований и маршрутизации исходных значений.

C568 · WriterReady внутри Core. Редактор Codex Core Roslyn. Оба каталога P0 получили явный пул .wide_conversion для новых сочетаний Int32/UInt32/Int64/UInt64 и строки выбора byte и ushort. BindForAllocation добавляет закреплённый Select исходного типа для выбранного преобразования и Select его результата. Core Orchestration проверяет обе цепочки и размещает одно преобразование при совпадении полного профиля. Release Roslyn и Orchestration BuildConfirmed. Владелец цели предоставляет параметры преобразования и маршрутов, Core Verification сверяет [C568](../../TEST_TODO.md#c568--fg-020506--a06t01t02--syntheticnotrun). Для Integrated необходимы фактические данные исполнения.

### CW-C569-UNARY · FG-02/05/06 A06/T10/T12 · Proposed

Редактор Codex Core Orchestration и Roslyn. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C568 расширяют сравнения, сдвиги и преобразования. Владелец Core Orchestration ведёт ConditionalUnitAllocation.cs, Core Roslyn ведёт Cpu8080P0ResourceCatalog.cs. Для двух приватных Negate предлагается общий sub с нулевым первым входом и одним маршрутом данных. Для обоих каталогов `cw.cpu8080.p0.fu/v1` предлагаются отдельные явные строки Negate для int/long, OnesComplement для 32/64-битных целых и LogicalNot для bool. Прямые вызовы CompileAsync и CompileWithCatalogAsync, прежние схемы checkpoint/v1 и fixed-bindings/v2…v4, pins, лимиты и флаги C563. Для Integrated нужны параметры цели и независимая сверка BIR, узлов, сертификата и RTL.

C569 · ReaderReady внутри Core Orchestration. Редактор Codex Core. Release Orchestration BuildConfirmed. Распределитель проверяет точный нулевой литерал, отсутствие других потребителей, signed Int32/Int64 и исходные операнды. Для Negate маршрут слота 1 выбирает единственный логический операнд. Корень sub сохраняет первый нуль. Core Roslyn может подключить явные строки унарных операций.

C569 · WriterReady внутри Core. Редактор Codex Core Roslyn. Оба каталога P0 допускают явные строки Negate, OnesComplement и LogicalNot. Входы и исходные проверки checked сохраняются. Release Roslyn и Orchestration BuildConfirmed. Core Verification сверяет [C569](../../TEST_TODO.md#c569--fg-020506--a06t10t12--syntheticnotrun). Для Integrated владелец цели предоставляет параметры унарных операций, а Core Verification подтверждает фактический обмен и результаты RTL.

### C570 · FG-04/06/11 M01/M11/M13 · SourceReviewed

Редактор Codex Core Orchestration. HEAD `c564826c512bf230dbc9d128b35a7d6047d1187b` с локальными C565–C570. RamInductionAddress.cs проверяет цепочку между усечением слова и расширением узкого значения. При Reinterpret проверяется смена знаковости на той же ширине. Итоговый узкий тип определяет расширение и требуемые биты. Путь GetPhaseOperations → RamWritebackSchedule → TryNarrowWord сохраняет схему фаз и входные pins. Release Orchestration BuildConfirmed. Core Verification сверяет календарь по [C570](../../TEST_TODO.md#c570--fg-040611--m01m11m13--syntheticnotrun). Для Full-BIR владелец цели должен предоставить параметры и сертификат. Статус CandidateOnly.

### CW-C571-WHOLE-CPU · FG-01…06 · Proposed

Редактор Codex Core. Владелец Core Verification, Core Roslyn и Orchestration. HEAD Core `c564826c512bf230dbc9d128b35a7d6047d1187b`, локальные C565–C570 расширяют FU и анализ адресов. Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, образец Actual8080 без локальных правок. SHA-256 ClockedCpuExecute.cs `0b06884749885d6f51b7b16bc139e826696e5f9fae07f45c8a6f1e11ffe6e960`, ClockedCpuBusAdapter.cs `c5d7fa9ee9aaaae33b924a2696c631bb8245983def079c1f90c26e6972053585`. Пять файлов Step совпадают с [SEM1/SEM2](../CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md). Редактор Core Verification ведёт HwScalarReferenceEvaluator.cs и ClockedStateEvaluator.cs, Core Roslyn ведёт AdmittedStepOracleBridge.cs, Core Orchestration ведёт HardwareClockedCompilation.cs. Core Verification ведёт также IndependentLadder/ClockedStaReplay.cs.

Предложение внутри Core v1. Читатель ClockedStateEvaluator.Open принимает точные байты hwir/v0.1 и SHA-256, проверяет профиль hwp-clocked-per-register-reset-v1, один модуль, до 4096 узлов, одно синхронное состояние, общие reset и enable. Состояние задаётся полным набором выходных портов регистров, входы задаются по именам, ширина до 64 бит. Прямой вызов от ClockedCandidate после ExtractPackedClockedTransition и HardwareClockedCompilation. Следующий потребитель сопоставляет одну нормальную STA на ClockedCpuExecute.Tick с PinnedStaOracleResult и AdmittedStepAttemptResult. Требуются AttemptId, точные pins BIR, source, effect map, исходного образа и HWIR, явно заданное начальное состояние, ограниченный календарь ready. Для внешнего обмена Host/HB нужны custody одной попытки и подтверждение владельцем CPU соответствия двух корней. Studio и HB не получают новых форматов. Для Integrated нужны независимые ожидания, approved pins и наблюдаемый обмен. Режим CandidateOnly.

### CW-C571-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core Verification. ClockedStateEvaluator.Open проверяет профиль toolchain, точные канонические байты и общие управляющие сигналы. Порядок вычисления фиксируется при открытии. Release Verification BuildConfirmed. Владелец Core Orchestration подключает выдачу через CompilationResult.cs, Core Roslyn подключает PinnedStep.cs и AdmittedStepOracleBridge.cs. Передача внутри Core. Для наблюдения нужны исходный образ, pins попытки и HWIR, явные начальные регистры и ответы шины. Проверка обмена NotRun.

### CW-C572-WHOLE-CPU v1 · Proposed → ReaderReady

Редактор Codex Core. Тот же HEAD и C571 в рабочем дереве. Владелец Roslyn ведёт PackedClockedTransition.cs, Core CLI ведёт CSharpHlsCompileService.ClockedPair.cs. Внутренний вызов ExtractPackedClockedPair повторно использует одну typed SSA, одну карту полей и общие ports/reset/enable. Два CandidateOnly через HardwareCompiler.CompileAsync. Читатель C571 готов к двум входам одного Step с отдельными pins HWIR и одним календарём. Профиль v1 ограничен общей packed границей, понижением combined и resource-shared, фактическим сокращением числа двоичных операторов. Владельцы CPU и target должны выдать входы захвата и календаря. Для внешней квалификации нужны receipts RTL, PPA и раздельные сертификаты.

### CW-C571-WHOLE-CPU v1 и CW-C572-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. Ревизии и локальные SHA находятся в [C571–C572](../../TEST_TODO.md#c571c572--whole-cpu--fg-0106131415--candidateonly--notrun). Прямой вызов Core CLI ComparePackedStaPairAsync сверяет оркестрацию issued result, отдельные HWIR pins и один независимый Step для обеих компиляций. C571 читает frontend admission и bus observations, C572 передаёт две схемы и проверяет совпадение календаря запросов и итога. Release CLI BuildConfirmed. Выполнение CandidateOnly NotRun. CPU owner выдаёт approved capture и HWIR A/B, Host/HB — custody попытки, Core QA — SEM1/SEM2 и независимые receipts RTL. Связь между Tick и Step здесь наблюдаемая для STA. Для общей материализации Step Core Semantic нужен единый исполнимый граф dispatch с версиями памяти. Внешняя публикация и квалификация ожидают входов.

### CW-C573-WHOLE-CPU v1 · Proposed

Редактор Codex Core. Ревизии C571–572, поверх текущего diff. Владелец Core Roslyn ведёт AdmittedStepHwirMaterializer.cs и новый PinnedStepBus.cs, Core CLI ведёт CSharpHlsCompileService.StepBus.cs. Владельцу Core Verification передан отдельный файл StepBusReplay.cs. Внутренний вызов AdmitStepStage → EvaluateStepScheduleCandidate → MaterializeBus → FailClosedHardwareIrValidator → HardwareCompiler.CompileAsync → OpenStateEvaluator. Профиль clocked per-register reset, shared enable. На входе 64 КиБ, immutable reader pins и попытка, STA, независимая цель с memory II 2…32 и latency 0…30, zero wait, 1-cycle address и PC. Команда до фронта, RAM принимает ровно при enable и !reset и valid, ответ приходит через ReadLatencyCycles включённых тактов. Реальная память внешняя. Reset отменяет управление и требует восстановления исходного образа перед следующим запуском. Step owner отвечает за точный approved capture, target за настройки FU и RAM. Без target нет выдачи. Профиль v1 локальный, внешняя схема без изменений.

### CW-C573-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core. Согласованы порты v1. start/response_valid/read_data подаются до включённого фронта. После reset фаза 0, после start фаза 1 соответствует выдаче fetch в такте 0. На такте c фаза c+1, до retirement сохраняется исходный PC. Сброс выше enable, внешняя запись ровно на enable && !reset && request && write. Calendar.RetirementCycle ограничен 254. Завершение возвращает phase=0, PC+3, cycles=13 и retired. Читатель Core Verification использует закреплённый граф и целевой календарь, отказ при изменении порядка, данных и результата.

### CW-C573-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. Внутренний CompileAdmittedStepBusAsync → ExtractPinnedStepBus → AdmitStepStage → EvaluateStepScheduleCandidate → MaterializeBus → FailClosedHardwareIrValidator → HardwareCompiler → StepBusReplay.Observe. Перенос в HWIR использует внешнюю память, один старт до reset, разные однократные ресурсы адреса и PC на instance 0, общую блокировку enable. Регистры next_pc и cycles удерживают результат до сброса. Frontend.Roslyn и CLI Release BuildConfirmed. CPU owner и поставщик цели должны дать снимок и календарь, Core QA проверяет фактические байты. CandidateOnly. Обмен NotRun.

### CW-C574-WHOLE-CPU v1 · Proposed → ReaderReady

Редактор Codex Core. Внутреннее соединение C571…573 в CLI CSharpHlsCompileService.StepBus.cs и CSharpHlsCompileService.ClockedPair.cs. Core Verification ведёт ClockedStaReplay.cs и StepBusReplay.cs. Читатель получает один независимый SEM1-вектор и один выданный Step, сопоставляет по attempt и артефактам, три аппаратные реализации сверяет по упорядоченным эффектам и окончательному состоянию. Календари допускают разное число физических тактов между Step и Tick. Владельцам Host/HB нужны байты и custody попытки. Внешний формат прежний.

### CW-C574-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. Текущий набор ревизий C573, файлы и команды [C573–C574](../../TEST_TODO.md#c573c574--whole-cpu--fg-0106131415--candidateonly--notrun). CompareWholeCpuStaAsync передаёт один и тот же объект допуска из ExtractPinnedStepBus в CompareAdmittedPackedPairAsync. Перед открытием StepBusReplay закрепляет semantic id по digest проблемы и сопоставляет символ и checkpoint. Выпуск кандидатов требует независимых SHA для Step, combined и resource-shared, один SEM1/SEM2 образ, попытку, BIR/source/effect map и расписание. Release CLI BuildConfirmed. Обмен, независимое RTL и target admission ожидают входов, перечисленных в очереди. Следующий потребитель Core Semantic — переход с одной версии памяти между двумя retirement и общей диспетчеризацией. Владелец CPU должен выдать разрешённый независимый trace нескольких инструкций.

### CW-C575-WHOLE-CPU v1 · Proposed

Редактор Codex Core. Текущий HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и diff C565–574, Studio прежний capture без изменений. Единственный владелец внутрипроектных записей Core Verification (редактор Codex) ведёт CpuWindowContracts.cs, Core Roslyn — PinnedCpuWindow.cs, CpuWindowHwirMaterializer.cs, Core CLI — CSharpHlsCompileService.CpuWindow.cs. Владельцам Verification делегированы ClockedStaReplay.cs и отдельный читатель. Вход — 2…64 нормальных Step в одном AttemptId, начальная память 65536 байт по независимому вектору SEM1, PC, A, disabled IRQ, exact source/checkpoint/effect map pins, заранее закреплённые ожидания каждого retirement и итоговые digest. Новая внутренняя ветвь dispatch читает opcode из текущей версии памяти, PC и версия переходят между итерациями. 00 требует нового допуска с проверкой owner Compilation и фактического тела. Fetch-only capability F00 сохраняет запреты. Шина 1R/1W C573, общий enable, статически ограниченный календарь. Для нескольких инструкций Actual8080 нужны независимые ожидания владельца CPU и Host-подтверждение той же попытки, без них только CandidateOnly, публичного DTO для HB/Studio нет.

### CW-C575-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core. Verification ведёт CpuWindowContracts.cs (единственный владелец редактор Codex Core), ClockedStaReplay.cs, ClockedCpuWindowReplay.cs. Сигнатура CpuWindowPlan.ExpectationDigest кодирует в порядке ordinal AttemptId и поля наблюдения, закрепляется извне. Начало только через SEM1, затем только явно предъявленные ожидания с независимыми pins. ClockedCpuWindowReplay.Observe принимает отдельные ready на каждое retirement, переносит состояние Tick и образ одной попытки. Профиль 2…64. Первое ожидание проходит прежний SEM1. Внешнего writer утверждённых ожиданий нет.

### CW-C576-WHOLE-CPU v1 · Proposed → ReaderReady

Редактор Codex Core. Предыдущий HEAD с C575. Файлы Core Roslyn PinnedCpuWindow.cs, AdmittedStepHwirMaterializer.cs, Core CLI CSharpHlsCompileService.CpuWindow.cs, Core Verification CpuWindowBusReplay.cs. Читатель Observe проверяет фазы, PC, opcode, ordinal и цепочку исходного/конечного образов в едином графе. Вход STA по календарю C573, 00 с одним чтением и границей max(II,L+2), где L — задержка готовности. Первое retirement выдаёт следующий fetch на той же границе, перенос PC и памяти без reset. Для A/B нужен наблюдаемый обмен на утверждённой попытке. Новых схем Host/HB/Studio нет.

### CW-C575-WHOLE-CPU и CW-C576-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. PinnedCpuWindow.ExtractPinnedCpuWindow и CompareWholeCpuWindowAsync принимают один owner Step, аппаратный Tick, календарь и внешние ожидания. CpuWindowPlan.SemanticId раскрывает binding поверх immutable цепочки ожиданий и digest календарей, Peek DMA/IRQ не входят. При существующей записи controller принимает следующий fetch после commit с интервалом до освобождения FU. CLI Release BuildConfirmed. Квалификация и передача actual ожидают независимых входов CPU owner и target.

### CW-C577-WHOLE-CPU v1 · Proposed → ReaderReady

Редактор Codex Core Verification, те же ревизии и рабочее дерево. Core Verification ведёт ScheduleCertificateVerifier.cs, CpuWindowContracts.cs и CpuWindowSchedule.cs. Потребитель CompileService получает проверенный план с расписанием управления на все границы. Локальная серийная проверка ограничена 448 узлами с общей RAM, ресурсами адреса/PC, заданными календарями, упорядоченными эффектами и отдельными enabled gaps. Общая проверка v1 для сторонних профилей сохраняет прежний лимит. Владелец цели предоставляет утверждённые характеристики ресурсов.

### CW-C577-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. Ревизия, точные SHA и очередь [C575–C577](../../TEST_TODO.md#c575c577--whole-cpu--fg-0106131415--candidateonly--notrun). CpuWindowPlan.CertifyDispatch потребляется при построении HWIR и в CpuWindowBusReplay. Порт проверяется по индексу физического фронта с учётом gap. Переход на новый fetch при последнем такте удержания, при нулевом gap — одновременно с retirement. Календарь покрывает порт памяти и сохранение II на единицах адреса и PC. Допуск общей версии расписания за пределами окна прежний. Межрепозиторного обмена нет. До Integrated необходимы первые независимые capture и продолжение, custody одной попытки от Host/HB, выданные байты, pins, target и receipts независимой лестницы. CandidateOnly.

### CW-C578-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. HEAD прежний с C575…577. MaterializeBus и PinnedCpuWindow.cs получают две схемы адреса/PC из одной принятой цепочки. Core Verification ведёт CpuWindowTopology.cs и CpuWindowContracts.cs, Core CLI CSharpHlsCompileService.CpuWindow.cs, Orchestration consumer остаётся CompilationResult.OpenStateEvaluator. Контракт внутренний. Вход — один approved trace, attempt и один target, ресурс ADD16, задержка и занятость 1, два доступных экземпляра, разные одобренные затраты на mux, старый порт памяти. Назначение A использует свободный второй экземпляр при конфликте, B резервирует только 0 и сдвигает PC с retirement. Читатель проверяет нормализованную структуру, захват результата, обе FX-календаря и наблюдения. При отсутствии изменившейся топологии или непроверяемом timing — отказ. Target owner выдаёт delay, PPA и clock. Внешних DTO нет.

### CW-C578-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core. Одна утверждённая таблица использует общий консервативный delay обоих профилей с mux. Отдельная policy shared ограничивает доступную ёмкость на 0. Исходная ёмкость цели 2. A занимает №1 для PC при конфликте, B выдаёт на №0 после освобождения команды адреса. Версионируются оба календаря и binding, источник и BIR общие. Renderer Verification ожидает выбор между zext(low)/PC и сдвинутым high/дельтой по одному select, затем один U16 add и две точки capture. Ранее описанная выдача A с адресом OR сохраняет прежний профиль.

### CW-C578-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. Ревизии, SHA и команды в [C578](../../TEST_TODO.md#c578--whole-cpu--fg-0506131415--candidateonly--notrun). CompareScheduledCpuWindowPairAsync принимает одну цепочку BIR/источника, один общий target и два независимых HWIR pins. ExtractPinnedCpuWindowPair передаёт один admitted window в оба понижения, ReserveSingleAdder проверяет исходную конфликтную пару, перестраивает сертификаты на lane 0. CpuWindowTopology сверяет ADD16, mux и точки capture независимо от сдвига календаря. CpuWindowBusReplay сверяет каждую выдачу памяти, адрес и PC по issue, полный образ и retirement для обоих вариантов. SemanticId связывает общий binding и точные placements. Release CLI BuildConfirmed. CPU/sample owner, target owner, Host/HB и QA предоставляют входы выше. CandidateOnly, runtime/RTL/PPA NotRun, внешний обмен не активирован.

### CW-C579-WHOLE-CPU v1 · Proposed

Редактор Codex Core Orchestration. HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–578, Actual8080 Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без локальных правок. Владелец единственной внутренней схемы CpuWindowCheckpointContracts.cs и CpuWindowCheckpointCodec.cs — редактор Core Orchestration. Читатель CpuWindowCheckpointReader.cs, writer CpuWindowCheckpointStore.cs, Core CLI CSharpHlsCompileService.CpuWindow.cs. Схема cw.cpu-window-checkpoint/v1, агрегат идёт через CompilerStageStore существующим DAG Semantic → Bir → Architecture + Schedule → Hwir → Rtl, без Publication. Стороны обязаны закрепить AttemptId, request/snapshot, binding, expectation, две invocation, raw SHA HWIR/RTL и SHA начальной памяти. Payload содержит одно окно 2…64, source/BIR/effect map pins, точные байты BIR и источника, оба расписания и артефакты. Поддерживаемый payload ≤36 MiB. Reader повторно открывает обе HWIR, проверяет topology, целевой календарь, точные read/write и retirement. Отсутствие pins или несовместимый retained record дают отказ. Core CLI вызывает writer лишь после наблюдения выданной пары, reader до writer. Повторное открытие локального кандидата не выдаёт новый compiler-issued result. Host/HB/Studio не получают нового контракта, для доверенного обмена нужны approved pins и custody владельцев.

### CW-C579-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core Orchestration. CpuWindowCheckpointCodec и CpuWindowCheckpointReader принимают только точную каноническую схему v1 и внешний handle. Reader проверяет контрольные суммы артефактов и планы, повторно создаёт календарь B из A, проверяет topology и обе HWIR-трассы с архитектурным expectation. RTL связывается по raw SHA. Recovery использует прежний content address и полностью повторную проверку. WriterReady после сборки и подключения прямого вызова, фактическое исполнение NotRun.

### CW-C580-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. Файлы PinnedCpuWindowReplay.cs и CLI CSharpHlsCompileService.CpuWindow.cs. Внутренний reader принимает immutable bytes из результата CpuWindowCheckpointStore.Open, план и независимый SHA ожидания. Восстанавливает memory boundary checkpoint каждого STA, карту эффектов, точные BIR/источник pins, проверяет текущий образ памяти, запускает typed interpreter, передаёт новый образ следующему fetch. Для NOP читает ранее допущенный canonical fetch-only BIR с точным 00, PC+1 и 4. Не повышает F00 reader и не создаёт новый source-issued result. Прямой вход CLI OpenScheduledCpuWindowCheckpoint. Лимиты C579, проверка runtime NotRun, owner допуска исходника и target прежние.

### CW-C579-WHOLE-CPU v1 · WriterReady

Редактор Codex Core. CompareAndRetainScheduledCpuWindowPairAsync формирует один payload через CpuWindowCheckpointStore.Retain только из двух compiler-issued результатов с точным inventory и pins. Codec канонический, reader повторно проверяет topology/календарь/образы. CompilerStageStore сохраняет полный DAG до RTL и читает точный immutable manifest перед выдачей handle. При RequireRetainedOwnership необходимы callbacks и RenewRunLease, проверка текущего владения при Open. Open отдаёт отдельный diagnostic snapshot с BIR и обеими HWIR/RTL, без повторного compiler-issued envelope. Release Orchestration и CLI BuildConfirmed. Cold/restore, retained Host-обмен и qualification NotRun.

### CW-C580-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. Текущие SHA и команды [C579–C580](../../TEST_TODO.md#c579c580--whole-cpu--fg-000106131415--candidateonly--notrun). Внутренняя wire schema circuitweave.cpu-window-checkpoint/v1, domain DAG cw.cpu-window-checkpoint/v1. ReplayRetainedCpuWindowBir повторно проверяет canonical bytes с MemoryBoundaryCheckpointCodec, карту эффектов, backing/версию образа и typed ProcessOp interpreter, для 00 — ранее принятый BIR bound Step/ProcessOp. CompareAndRetainScheduledCpuWindowPairAsync использует этот reader до записи; OpenScheduledCpuWindowCheckpoint связывает cold BIR с наблюдениями обеих HWIR и перепроверяет адрес после него. Release CLI BuildConfirmed. До Integrated необходимы разрешённые CPU ожидания продолжения, approved capture, target и Host custody, отдельные runtime/RTL receipts. CandidateOnly. Обмен, повторное исполнение и квалификация NotRun.

### CW-C581-WHOLE-CPU v1 · Proposed

Редактор Codex Core Verification, HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–580. Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 Actual8080 без локальных правок. Единственный владелец изменений DTO ExternalSimulationModels.cs — редактор Core Verification; provider IcarusVectorSimulationProvider.cs, transport ToolBridgeSimulationTransport.cs. Core CLI потребляет C580 через отдельный reader. Существующий EXT03 single-output сохраняет прежний формат и bounds. Новая явно заданная clock contract `posedge-clk;active-high-synchronous-reset=reset;sample=1ns;cw-cpu-window/v1` включает exact port set clk/reset/enable/start/response_valid/read_data плюс 15 outputs CW window, 116 бит aggregate sorted ordinal, до 32768 samples, output cap до 2MiB. Canonical vectors и clock hash отдельно. Схема plan-v1 прежняя, raw sample ActualHex/ExpectedHex — конкатенация по sorted ports; X/Z отказ, invariant padded hex. Reader независимой трассы проверяет реальные transcript/hash/steps, не повышает qualification. ToolBridge должен иметь утверждённые Linux tool pins и бюджет, CW-INT-14 approval, рабочие пути и custody. Фактических pins нет, запуск tools/тестов в этом промпте не выполняется. Writer нового режима после проверки consumer. Никаких внешних форматов Studio/HB.

### CW-C581-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core Verification. ExternalSimulationDigests.CpuWindowPorts и CpuWindowClockContract задают точный профиль без изменения прежнего single-output. CpuWindowRtlScenario.Build по независимому ожиданию и CertifyDispatch строит до 32768 samples, включая reset, один stall общего enable, 1R/1W, delayed response, общий image, FU capture, retirement и idle. IcarusVectorSimulationProvider для данного профиля принимает 21 порт, агрегат 116 бит, CPU pins source/RTL до 8 MiB, plan 32 MiB, harness 16 MiB, bytecode 64 MiB, stdout VVP 2 MiB. VCD не запрашивается для этого профиля. Transport передаёт точный повышенный бюджет только vvp. CW-INT-14 и ToolBridge preflight сохраняются. Release Verification BuildConfirmed. Реальный tool run NotRun.

### CW-C582-WHOLE-CPU v1 · Proposed

Редактор Codex Core Verification/CLI. CpuWindowRtlTraceReader.cs и CSharpHlsCompileService.CpuWindowRtl.cs. Внутренний потребитель повторно открывает C579, получает BIR/HWIR observations, строит два отдельных сценария с независимым expectation и проверяет заранее предъявленные TestPlanDigest, TimingContractDigest, raw retained source/RTL SHA, версии/бинарники. На фактическом matched stdout проверяет framing, все sample values, ordered memory effects по pre-edge и retirement с переносом image. Два запуска могут иметь разное число enabled edges. Внешний approval и independent attestation отсутствуют, результат unqualified raw observation и не создаёт Verified binding. Reader сначала, writer только при явно вызванном approved transport. Не активировать runtime, RTL/PPA qualification в плане.
### CW-C581/C582-WHOLE-CPU v1 · WriterReady

Редактор Codex Core Verification/CLI. CompareRetainedCpuWindowRtlAsync открывает cold checkpoint C579/C580 и принимает две закреплённые версии сценария, timing, исходника, RTL и один набор tool pins. CpuWindowRtlTraceReader сверяет четыре фактических transcript, harness hash, aggregate samples и реконструирует принятые read/write и retirement по enabled edges. Release CLI BuildConfirmed (итоговая инкрементальная сборка 0 ошибок, 530 предупреждений). Точные SHA и очередь проверки в [C581–C582](../../TEST_TODO.md#c581c582--whole-cpu--fg-0506131415--candidateonly--notrun). Для Integrated отсутствуют independent CPU capture/expectation, target pins, CW-INT-14 Linux tools и Host custody, отдельная независимая квалификация. Actual tool exchange, runtime, qualification NotRun, CandidateOnly.
### CW-C583-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–582. Владелец CSharpHlsCompileService.CpuWindowRtl.cs и отдельного staging reader/writer CpuWindowRtlInputStage.cs — Core CLI. Из сохранённой пары C579/C580 через OpenScheduledCpuWindowCheckpoint извлекаем точные source и две RTL, сверяем pinned SHA и помещаем каждый набор в уникальную папку разрешённого Linux workspace. Папка и файлы только под явно выделенным working directory, исключены ссылки и перезапись. Принимаются два ExternalSimulationRequest с independently supplied pins сценария/clock/source/RTL/version, без supplied SourcePath/RtlPath; C582 вызывает существующий провайдер и повторно проверяет custody. Схема EXT03 без изменения, 8 MiB каждое исходное/RTL, 2 варианта, до 32768 samples; raw diagnostic only. Необходимы approved CW-INT-14 Linux, workspace/custody, independent expectations. Внешний reader/DTO Studio/HB без изменений.
### CW-C583-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. CompareRetainedCpuWindowRtlFromCheckpointAsync проверяет оба scenario/clock/source/RTL/version pins до staging и использует C580 reader. CpuWindowRtlInputStage проверяет обе стороны, создаёт атомарные приватные каталоги Linux 0700, записывает точные байты CreateNew и проверяет readback. Прямой вызов IcarusVectorSimulationProvider через предоставленный approved IHardwareToolBridge и ToolBridgeSimulationTransport; прежний C582 reader и recheck custody сохраняются. Release CLI BuildConfirmed, 0 ошибок, 908 предупреждений. SHA и QA в [C583](../../TEST_TODO.md#c583--whole-cpu--fg-0506131415--candidateonly--notrun). Для Integrated отсутствуют approved CW-INT-14 tool/host pins, independent CPU expectations, target и actual Host lease. Actual tool execution, runtime, qualification NotRun, CandidateOnly.
### CW-C584-WHOLE-CPU v1 · Proposed

Редактор Codex Core Verification/Roslyn/Orchestration. HEAD c564826c512bf230dbc9d128b35a7d6047d1187b, локальные C565–C583. Цель FG-05/06: учесть оба адреса чтения STA (PC+1, PC+2), ранее реализованные отдельными вспомогательными ADD16 без reservation. Владелец внутреннего плана CpuWindowContracts.cs/CpuWindowSchedule.cs — Core Verification; владелец lowering PinnedCpuWindow.cs/AdmittedStepHwirMaterializer.cs — Core Roslyn; topology и replay — Core Verification. Новый opt-in CpuWindowTarget.OperandAddress и CpuWindowPlan.OperandAddress (nullable ScheduleOperationProfile, отсутствующее поле при null сохраняет прежний checkpoint v1); отдельно утверждённый ресурс ADD16, ID sta.operand-address, capacity=1, latency/occupancy=1, II<=memory interval, не совпадает с ресурсом памяти, assemble или PC. Две операции sta.low-address/sta.high-address на предыдущем enabled edge перед read issue, зависимости на fetch/предыдущий read, единый mux/add16 и захват адреса. Максимум 576 операций. Старые семь per-STA операций и checkpoint schema сохраняются. SemanticId закрепляет расширенный глобальный сертификат, обе схемы используют один вспомогательный FU; reader сверяет capture, и физическую топологию. Вход target owner, exact BIR/SEM1/SEM2, HWIR pins и независимая проверка как C583. Без профиля сохраняется прежний путь; при частичном или несовместимом target — отказ. HB/Studio wire не меняется.
### CW-C584-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. CpuWindowPlan.OperandAddress сохраняется в прежнем canonical checkpoint v1 при наличии явного профиля; null опускается. CertifyDispatch/Compose проверяют отдельную lane 0 capacity=1, latency/occupancy=1, II<=memory interval, delay и обе новые операции с capture→read зависимостями, carried availability; bounds 576/1280. CpuWindowBusReplay проверяет захват обоих адресов, CpuWindowTopology и CpuWindowCheckpointReader требуют один вспомогательный ADD16 с mux(1,2), используемый только адресным регистром. PinnedCpuWindow передаёт target property через общий штатный путь сборки двух схем, AdmittedStepHwirMaterializer выдаёт один ADD16 для обоих PC-relative reads. SemanticId содержит точный расширенный календарь. Release CLI BuildConfirmed 0 ошибок, 3770 предупреждений. [C584](../../TEST_TODO.md#c584--whole-cpu--fg-05061314--candidateonly--notrun) хранит SHA и QA. CPU/sample owner, target owner и Host/Linux CW-INT-14 предоставляют входы, actual runtime/RTL/PPA/qualification NotRun. Integrated не подтверждён.
### CW-C585-WHOLE-CPU v1 · Proposed

Редактор Codex Core Verification/CLI. HEAD c564826c512bf230dbc9d128b35a7d6047d1187b, локальные C565–C584. CpuWindowRtlScenario.cs добавляет сценарий с остановкой при выставленных request/write на первом SEM1 STA. CpuWindowRtlTraceReader.cs проверяет удержание всех выходов и единственный принятый store на следующем enabled edge. CSharpHlsCompileService.CpuWindowRtl.cs выбирает вариант по двум независимо переданным TestPlanDigest. Схема EXT03, clock, pins и предел 32768 samples сохраняются, дополнительный сценарий добавляет два samples. Оба варианта A/B требуют одинаковую политику остановки, прежние plan pins остаются действительными. C583 передаёт exact RTL через approved ToolBridge. Для исполнения нужны независимые scenario pins, CW-INT-14 и Host custody. Внешние форматы HB/Studio без изменений.
### CW-C585-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Verification/CLI. CpuWindowRtlTraceReader сверяет две дополнительные выборки вокруг первого disabled write edge и реконструирует запись по следующему enabled edge. CpuWindowBusReplay повторяет hold в штатном HWIR replay. CompareRetainedCpuWindowRtlCoreAsync выбирает сценарий по внешнему TestPlanDigest каждого варианта до staging, отказывает при смешанном режиме A/B. Enable общий для контроллера и приёма записи моделью RAM. Release CLI BuildConfirmed, 0 ошибок. [C585](../../TEST_TODO.md#c585--whole-cpu--fg-040613--candidateonly--notrun) хранит SHA и QA. Actual execution, runtime и квалификация NotRun. Для Integrated нужны CPU capture/expectations, target pins, CW-INT-14 и Host custody.
### CW-C586-WHOLE-CPU v1 · Proposed

Редактор Codex Core Orchestration/CLI. HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–C585. Владелец metrics reader (ExternalTargetReportImporter.cs, Sky130HdStageReceiptInspector.cs) — Core Orchestration; вход пары CSharpHlsCompileService.CpuWindowPhysical.cs — Core CLI. CompareRetainedCpuWindowPhysicalReports открывает C579/C580 и читает два существующих CW-INT-16 raw stage chains/physical bundles, закреплённых внешними pins profile plan/chain/invocation и точным checkpoint (attempt, manifest и две invocation, raw RTL). Общие ограничения, TT/25C/1.8V, collateral и tools для обоих вариантов, clock совпадает с периодом планов. Existing report bounds: 13 roles, до 32 MiB на роль и 64 MiB на вариант. Area um2, power mW и setup/hold WNS читаются из тех же замороженных байтов после проверки полного stage chain. Raw ReportOnly, отказ/NotRun без входов, без native launch, без выпуска signoff или Accepted. Исходный mapped netlist CW-INT-16 и его происхождение от RTL требуют независимого physical capture/receipt; stage chain связывает входные пины и raw report, не доказывает эту трансформацию. HB/Studio wire не меняется.
### CW-C586-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Orchestration/CLI. CompareRetainedCpuWindowPhysicalReports проверяет C579/C580, точные pins пары и общие условия измерения. CW-INT-16 importer выдаёт area, power и WNS из проверенных байтов. Stage receipt inspector возвращает эти метрики после проверки всех стадий и audit index. Дельты shared-minus-dedicated доступны при обоих ReportOnly. Release CLI BuildConfirmed, 0 ошибок. [C586](../../TEST_TODO.md#c586--whole-cpu--fg-1314--reportonly--notrun) хранит SHA и команды. Для реального обмена нужны pinned physical inputs/reports, подтверждённая цепочка RTL→mapped netlist и Host custody. Native EDA, actual PPA и квалификация NotRun.
### CW-C587-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–C586. Владелец CpuWindowInspectCommand.cs — Core CLI reader, отдельный редактор Program.cs/ProductionPipelineCommand.cs. Штатный pipeline inspect-cpu-window принимает локальный существующий абсолютный stage store, независимые manifest SHA и JSON CpuWindowCheckpointPins (PascalCase, строгие обязательные свойства, SHA над точными байтами, <=16 KiB). По C580 читает BIR/HWIR/RTL и одну цепочку retirement с сертификатами расписания. Вывод stdout diagnostic cw.cpu-window-inspection/v1, до 64 retirement, pins каждого варианта, enabled edges/gaps и SHA календаря. 0 — успешно только diagnostic replay, 2 — отказ, 3 — отмена. Без Host custody, approved external scenarios и physical reports. Никаких внешних wire изменений HB/Studio.
### CW-C587-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. ProductionPipelineCommand вызывает CpuWindowInspectCommand, help зарегистрирован в Program. Независимые pins и адрес передаются раздельно, reader проверяет ограничение 16 KiB, SHA и строгий JSON, затем C580 cold replay. Выводит CandidateOnly diagnostic с retirement, schedule digest, gaps и enabled edges двух схем, итоговый custody scope локальный read-only store. Release CLI BuildConfirmed 0 ошибок, 908 предупреждений. [C587](../../TEST_TODO.md#c587--whole-cpu--fg-00010613--candidateonly--notrun) хранит команду, SHA и проверки. Actual CLI invocation, RTL/PPA и qualification NotRun.
### CW-C588-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–C587. Владелец CSharpHlsCompileService.CpuWindowCapture.cs и managed DTO — Core CLI. Вход CompareAndRetainCapturedCpuWindowPairAsync принимает existing ordinary CSharpHlsRequestV2 wire (лимит существующего reader), его внешний SHA, отдельно ожидаемый snapshot SHA, Step/ProcessOp/STA/NOP source+symbol bindings, independent SEM1/SEM2 frames, raw image/BIR/effect map, target, HWIR pins и CompilerStageStore. Сверяет Step с выбранным companion и одной frozen Roslyn compilation, exact loaded compiler и происхождение всех helpers. Generated/attested snapshots требуют отдельного штатного authority и получают отказ в этом входе. Локальный pipeline retain-cpu-window читает отдельно hashed request и CPU input JSON PascalCase (<=48 MiB, 2…64 кадра, raw BIR в base64) и вызывает C579 writer. Вывод адрес и pins C587, CandidateOnly; local configured store, no HB/Studio wire changes. Реальные approved capture/target/HWIR pins и Host custody остаются внешними входами.
### CW-C588-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. CSharpHlsRequestReaderV2.ReadForProduction открывает точные входные байты, snapshot и companion; CompareAndRetainCapturedCpuWindowPairAsync сверяет загрузившуюся Roslyn, Step и pinned helpers одной компиляции и ведёт в C579. CpuWindowRetainCommand принимает независимые request/CPU JSON SHA и отдаёт CandidateOnly handle для C587. Release CLI BuildConfirmed 0 ошибок, 908 предупреждений. [C588](../../TEST_TODO.md#c588--whole-cpu--fg-000106--candidateonly--notrun) хранит SHA и команды. Для проверки и Integrated нужны подтверждённые CPU capture/trace, цель/HWIR pins и Host custody. Фактическое исполнение и квалификация NotRun.
### CW-C589-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD c564826c512bf230dbc9d128b35a7d6047d1187b и локальные C565–C588. Владелец CSharpHlsCompileService.CpuWindowCapture.cs — Core CLI. PreviewCapturedCpuWindowPair принимает те же independently pinned ordinary C# request и CPU input JSON, пустые DedicatedHwirSha256/SharedHwirSha256 или точную пару для сверки. Использует тот же reader/Step binding/SEM1/SEM2, выделенную и общую схемы, canonical raw HWIR до 8 MiB каждое, SHA, перепроверку обеих трасс и точный формат отчёта CLI cw.cpu-window-preview/v1. pipeline preview-cpu-window использует существующие request/CPU input bounds и не принимает stage-root. Выдаёт байты для отдельной сверки владельцем цели. retain-cpu-window продолжает требовать оба входных независимых HWIR SHA. PreviewOnly, без создания checkpoint, квалификации или внешних HB/Studio контрактов. Фактические CPU/target inputs и независимое подтверждение принадлежат прежним владельцам.
### CW-C589-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. Preview и retain разделяют чтение independently pinned запросов, compiler snapshot/Step companion binding и normal STA/NOP admission. Preview проверяет собственные canonical byte snapshots обеих HWIR и сопоставляет actual HWIR retires с внешним expectation, печатает bytes и SHA для независимого review до C588. Сохраняется PreviewOnly, без создания checkpoint. Release CLI BuildConfirmed 0 ошибок, 908 предупреждений. [C589](../../TEST_TODO.md#c589--whole-cpu--fg-050613--previewonly--notrun) хранит команду и SHA. Actual execution, RTL/PPA и квалификация NotRun.
### CW-C590-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn/CLI. HEAD fa2f10273d3e184d4239c7e52a4eb0bd3b57d67f, локальный итоговый C589 (общий CLI reader и заморозка артефактов). Владелец нового PinnedCpuWindowArtifacts.cs — Core Roslyn; отдельные редакторы PinnedStep.cs и CSharpHlsCompileService.CpuWindowCapture.cs. Явное Artifacts:[] в прежнем CpuWindowCapturedInput разрешает получение exact STA memory checkpoint/effect map и 00h fetch-only BIR из закреплённой Compilation, отдельных ожиданий SEM1/SEM2, исходного образа и непрерывной цепочки 2…64 кадра. Каждый восстановленный byte SHA должен совпасть с внешним canonical pin и все эффекты с внешним trace, до продвижения версии памяти. Prepared STA повторно проходит обычный reader. Новый приватный режим NOP требует независимого SHA результата и прежних source/image pins; публичный reader без supplied bytes сохраняет отказ. Source/image/map и общие лимиты C588 сохраняются. Штатные C589 preview / C588 retain вызывают существующий lowering с полученными байтами. Ни одного нового внешнего DTO или HB/Studio writer. CPU/target owner предоставляют approved pins и capture, Host — custody.
### CW-C590-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Roslyn/CLI. DerivePinnedCpuWindowArtifacts вызывается для Artifacts:[] в retained/preview CLI и использует одну source compilation. Prepared STA и NOP проверяют independent frame pins и эффекты до продвижения PC/памяти. Для NOP приватный reader сверяет canonical SHA, публичный требует canonical bytes. Лимиты 36 MiB raw, 16 MiB source/BIR, 64 KiB map. Release CLI BuildConfirmed 0 ошибок, итоговая инкрементальная сборка 1157 предупреждений. [C590](../../TEST_TODO.md#c590--whole-cpu--fg-0104--candidateonly--notrun) хранит команду и SHA. Реальный capture/target/Host lease требуются для Integrated, actual CLI/RTL/PPA execution и qualification NotRun.
### CW-C591-WHOLE-CPU v1 · Proposed

Редактор Codex Core Verification/CLI. HEAD fa2f10273d3e184d4239c7e52a4eb0bd3b57d67f, локальные C589/C590. Владелец Linux transcript path reader — CpuWindowRtlTraceReader.cs, вход Core CLI — CSharpHlsCompileService.CpuWindowRtl.cs. Локальный pipeline inspect-cpu-rtl принимает C587 manifest/independent pins и отдельно точный PascalCase JSON CpuWindowRtlCapture с SHA (до 24 MiB). JSON связывает AttemptId, ManifestSha256 и compiler invocation каждой стороны, содержит существующие EXT03 request pins (без Scenario; восстанавливается по pin) и raw observations, без новых DTO для HB/Studio. Для reader Linux path/argv сверяются лексически также на Windows. Reader проверяет source/RTL/clock/test/tool pins и exact raw transcripts, сравнивает retirement и rechecks checkpoint. Два Matched относятся к raw report, внешняя authority и qualification отдельно. Использует прежние limits до 32768 samples на схему; потребитель без native launch. Вход выдаёт Linux/Host CW-INT-14, независимые pins CPU, approved target и custody всё ещё необходимы.
### CW-C591-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Verification/CLI. InspectRetainedCpuWindowRtlAsync связывает raw capture с AttemptId, manifest и двумя compiler invocation, фиксирует steps/samples и передаёт их тому же C582 reader. Linux run path и argv проверяются как строки, без файлового доступа. Штатный pipeline inspect-cpu-rtl открывает exact SHA CPU pins и capture JSON и выводит CandidateOnly diagnostic; успех требует обе совпавшие retirement traces. Release CLI BuildConfirmed 0 ошибок, 908 предупреждений. [C591](../../TEST_TODO.md#c591--whole-cpu--fg-061314--candidateonly--notrun) хранит команду и SHA. Linux/Host owner предоставляет фактическую raw пару и custody, CPU/target owners — independent expectations/pins; runtime и квалификация NotRun.
### CW-C592-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD fa2f10273d3e184d4239c7e52a4eb0bd3b57d67f, локальные C589–C591. Владелец CpuWindowRtlCaptureCodec.cs и reader вызова — Core CLI codec editor; владелец CSharpHlsCompileService.CpuWindowRtlCapture.cs — Core CLI coordinator editor. CaptureRetainedCpuWindowRtlAsync вызывает одобренный C583 IHardwareToolBridge и существующий C582 reader. Отдаёт прежний C591 CpuWindowRtlCapture как точные JSON bytes (PascalCase, до 24 MiB, SHA поверх raw bytes) после recheck checkpoint. Байтам соответствуют один AttemptId, manifest, две compiler invocation и оставленные request source/RTL/clock/test/tool pins, Linux working directory и raw observations. Scenario и staged input paths не передаются. При отсутствии любой raw observation — typed refusal; Match остаётся raw diagnostic. Штатный C591 reader должен использовать тот же bounded codec до подключения writer. Никакого native launch без утверждённого Bridge, новых HB/Studio контрактов, независимой attestation или публикации. Host владеет custody и переносом точных bytes, CPU/target owners — внешними ожиданиями/pins, Linux owner — CW-INT-14.
### CW-C592-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. C591 reader использует CpuWindowRtlCaptureCodec с тем же лимитом 24 MiB и strict PascalCase. CaptureRetainedCpuWindowRtlAsync вызывает approved C583 bridge, сохраняет все raw steps/samples и точные request pins внутри capture одной попытки, выпускает bytes + SHA после проверки custody. C591 читает тот же DTO, raw matched не даёт qualification. Release CLI BuildConfirmed 0 ошибок, 908 предупреждений. [C592](../../TEST_TODO.md#c592--whole-cpu--fg-1314--candidateonly--notrun) хранит команду и SHA. Linux CW-INT-14, Host custody, approved CPU/target inputs и реальный обмен остаются внешними зависимостями. Actual tool execution/runtime/qualification NotRun.

### CW-C593-WHOLE-CPU v2 · RW-47 / T28 · Proposed

Редактор и владелец Core Roslyn/Orchestration, Codex. HEAD 3938e24567d1414000d515f31356effbb5b16b5d, исходное дерево чистое, параллельно Core Verification меняет только ClockedCpuWindowReplay.cs (порядок тактов). Заняты PinnedCpuWindow.cs и CpuWindowCheckpointStore.cs. Внутренние домены binding и ключа Semantic v2, формат manifest и DTO pins без изменений. Один snapshot, точные символы, 2…64 кадра, образ 65536 байт, прежние лимиты checkpoint. BIR закрепляет попытку, ожидания и байты, Schedule — сертификаты A/B, HWIR — полный request и обе выдачи. Retain/Open через CompilerStageStore, отказ при устаревшем графе. Нет изменений обмена HB/Studio. Для исполнения CPU предоставляет capture и ожидания, target — параметры и новые HWIR pins, Host/Linux — custody и инструменты.

### CW-C593-WHOLE-CPU v2 · ReaderReady

Редактор Codex Core Orchestration. Open восстанавливает ключи v2 из replayed checkpoint с независимыми pins. RequireGraph сравнивает порядок, digest и зависимости. Старый граф v1 требует повторного retain. SourceReviewed.

### CW-C593-WHOLE-CPU v2 · WriterReady

Редактор Codex Core. PinnedCpuWindowArtifacts.cs и PinnedCpuWindow.cs используют ResolveCpuWindowOwner для явного и выводимого BIR. Binding v2 включает ComputeInputsDigest и точные символы. CpuWindowContracts.cs проверяет STA и неизменность NOP до вычисления expectation. CpuWindowBusReplay.cs проверяет удержание выходов обоих HWIR, ClockedCpuWindowReplay.cs — монотонность тактов. Retain пишет граф v2 через прежний CompilerStageStore, Open повторно строит его из проверенных данных. Схема manifest остаётся v1. Release CLI BuildConfirmed, фактическое исполнение и обмен NotRun. См. [C593](../../TEST_TODO.md#c593--whole-cpu--rw-47--t28).

### CW-C594-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, владелец CSharpHlsCompileService.CpuWindowRtl.cs. Core Verification reader и writer владеют соответственно CpuWindowRtlTraceReader.cs и CpuWindowRtlScenario.cs. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальный C593. FG-06/12/14. Третий профиль EXT03 для обеих схем ставит один disabled edge на каждый valid response, запись и retirement. Выбор только по независимому TestPlanDigest. Сохраняются оба прежних профиля, clock contract, формат и лимиты 32768 samples и 24 MiB capture. Входы CaptureRetainedCpuWindowRtlAsync и inspect-cpu-rtl через общий reader. Без новых HB/Studio DTO. CPU и target закрепляют ожидания и pins, Host/Linux предоставляет approved Bridge и custody.

### CW-C594-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. ReadWithBoundaryHolds сверяет оба отсчёта остановки и фиксирует запись после разрешённого фронта. BuildWithBoundaryHolds формирует те же границы. Выбор в CompareRetainedCpuWindowRtlCoreAsync по независимым pins обеих схем до запуска. SourceReviewed и Release BuildConfirmed. Реальный обмен и исполнение NotRun, см. [C594](../../TEST_TODO.md#c594--whole-cpu--ext03).

### CW-C595-WHOLE-CPU v1 · Proposed

Редактор Codex Core Orchestration/CLI, HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C594. FG-00/05/06 RW-47. Заняты CpuWindowCheckpointStore.cs, CSharpHlsCompileService.CpuWindow.cs, CpuWindowInspectCommand.cs, ProductionPipelineCommand.cs, Program.cs. Локальный pipeline compare-cpu-window читает из одного stage-root два manifest с отдельными файлами pins и SHA по лимитам inspect. Режим target требует одну попытку, общий Semantic/Bir, те же эффекты и изменённое расписание, compilation — смену snapshot и ранних ключей. Вывод cw.cpu-window-comparison/v1 с ключами и инвалидированными стадиями. Без изменения manifest, HB/Studio DTO и authority. Для исполнения CPU и target предоставляют два комплекта независимых pins.

### CW-C595-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core. OpenWithGraph возвращает проверенный граф, общий CLI reader дополнительно проверяет typed BIR. Compare использует InvalidatedBy и отдельные отказы для target и compilation. SourceReviewed.

### CW-C595-WHOLE-CPU v1 · WriterReady

Редактор Codex Core CLI. pipeline compare-cpu-window выдаёт проверенные ключи, зависимости, ресурсы, период, invocation и HWIR/RTL pins обеих схем каждого checkpoint после повторной сверки адресов. Release BuildConfirmed. Сравнение на фактических входах NotRun. [C595](../../TEST_TODO.md#c595--whole-cpu--rw-47).

### CW-C596-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C595. FG-01/02/03/15. Заняты ProcessOpSourceBinding.cs, PinnedStep.cs и NopSourceBinding.cs. ReadNopStepV1 проверяет до трёх локальных привязок Cpu, Registers и копии UInt16 PC перед одним обновлением PC. Сохраняются формат fetch-only-bir/v1, точные символы, исходные pins, opcode 00, четыре цикла, один fetch, ноль записей памяти. Потребители уже проверяют этот переход. Без изменения контракта HB/Studio. Для исполнения CPU предоставляет закреплённые исходники и независимые ожидания, target — новые pins.

### CW-C596-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Roslyn. Существующие читатели fetch-only-bir/v1 сохраняют PC + 1 и 4 цикла. ReadNopStepV1 вызывает NopSourceBinding после точной привязки Step и ProcessOp. Изменён только допуск C# для эквивалентного перехода. Общий путь для явного и выводимого BIR. SourceReviewed и Release BuildConfirmed. Сверка поведения NotRun, см. [C596](../../TEST_TODO.md#c596--whole-cpu--nop).

### CW-C597-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C596. FG-01/02/04/15. Заняты StaSourceBinding.cs и PinnedSta.cs. Bind проверяет тело STA по операциям той же Compilation с локальными копиями UInt16 адреса и Byte A, одной записью и прежним PC += 3. Сохраняются исходные pins, BIR, карта эффектов и границы перехода, новый origin чтения A при локальной копии. Внешние DTO без изменений. CPU и target закрепляют входы и ожидания.

### CW-C597-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Roslyn. Существующий BIR reader получает прежние адрес и sta.a. Bind и BuildStaWithEvidence проверяют один вызов и точные локальные значения. Для прямого чтения A сохранён origin store, как в HEAD. При копии origin указывает на чтение поля. Расширение UInt16 до Int32 разрешено в копии или в индексаторе. Release CLI BuildConfirmed, исполнение NotRun. [C597](../../TEST_TODO.md#c597--whole-cpu--sta).

### CW-C598-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C597. FG-01/02/04/15. Владелец StaSourceBinding.cs, CoreObjectIdentity.cs и StepMemoryBirProjection.cs. До ReadImmediate разрешить не более одной локальной ссылки на переданную Memory и одной на закреплённое свойство Cpu.Registers. Только точные символы, без ref, преобразований, escape и переприсваивания. Проекция проверяет исходный формальный параметр записи. Тот же формат BIR, backing, версии 0 → 1 и pins. Без изменения контракта HB/Studio. Для исполнения CPU и target предоставляют закреплённые входы.

### CW-C598-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Roslyn. RequireStaIdentity повторно связывает локальную ссылку с исходным объектом Registers. StepMemoryBirProjection сверяет формальный параметр записи с ProcessOp и сохраняет проверки backing и версии памяти. StaSourceBinding.Bind разрешает только прямые ссылки в начале линейного STA и проверяет точный аргумент ReadImmediate. SourceReviewed, Release BuildConfirmed. Выполнение NotRun. [C598](../../TEST_TODO.md#c598--whole-cpu--sta-receivers).

### CW-C599-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C598. FG-01/02/03/15. Заняты StepSourceBinding.cs и CoreObjectIdentity.cs. BindProcessEdge допускает до одной копии UInt16 PC после проверок interrupt и halt и одной копии Int32 результата ProcessOp. Сохраняются короткое замыкание, порядок задержки включения прерываний, единственный вызов и точная передача результата. Прежние source pins и span вызова, BIR и DTO без изменения. Для исполнения CPU и target закрепляют входы и ожидания.

### CW-C599-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Roslyn. RequireStepEdge проверяет точные параметры ProcessOp и разрешает копию PC до исходного поля Registers. BindProcessEdge сохраняет точный span вызова и проверяет возврат результата с однократной проверкой задержки прерываний. Этот путь используют STA и NOP. SourceReviewed и Release BuildConfirmed. Выполнение NotRun. [C599](../../TEST_TODO.md#c599--whole-cpu--step).

### CW-C600-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C599. FG-02/03/04/15. Владелец ProcessOpSourceBinding.cs, StepSourceBinding.cs и StepMemoryBirProjection.cs — координатор Core, PinnedProcessOp.cs — редактор проекции. RequireDispatch возвращает switch и фактическую выборку byte из memory[location]. Разрешить один локальный opcode перед return switch. Те же исходные pins, span вызова и индексатора, один fetch, прежние BIR и DTO. CPU и target закрепляют входы и ожидания.

### CW-C600-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Roslyn. RequireDispatch связывает точное значение локального opcode и чтение memory[location]. StepSourceBinding, STA/NOP и обе проекции используют общий результат. PinnedProcessOp и StepMemoryBirProjection берут origin из операции индексатора. Release BuildConfirmed. Реальный обмен и исполнение NotRun. [C600](../../TEST_TODO.md#c600--whole-cpu--processop).

### CW-C601-WHOLE-CPU v1 · Proposed

Редактор Codex Core. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C600. FG-05/06. Заняты CpuWindowContracts.cs, CpuWindowBusReplay.cs и AdmittedStepHwirMaterializer.cs. Для Whole CPU задержка результата ADD16 остаётся 1, занятость допускается 1…32. Общее расписание, HWIR и холодное чтение используют прежние profiles и сертификаты. Для двух запросов operand address общий ресурс должен освободиться до второй выдачи. Пара A/B требует конфликт на двух экземплярах и допустимое расписание на одном. DTO, формат checkpoint и pins без изменения. CPU и target закрепляют входы и новые ожидаемые HWIR, Host/Linux предоставляет custody и EXT03.

### CW-C601-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. Сертификат общего календаря проверяет занятость экземпляров. CpuWindowBusReplay сверяет занятость ADD16 для адресов операндов с закреплённым профилем. MaterializeBus допускает занятость 1…32 для окна при однотактном результате. Release CLI BuildConfirmed. Выполнение и обмен NotRun. [C601](../../TEST_TODO.md#c601--whole-cpu--fu-occupancy).

### CW-C602-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C601. FG-05/06. Заняты CpuWindowInspectCommand.cs и Program.cs. Inspect и compare принимают опцию --include-calendar true. В отчёте v2 раскрывается проверенный календарь каждого варианта с тактами разрешённой работы от первой выборки, портами, зависимостями, размещением, latency, II и occupancy. Без опции возвращается прежний v1. Лимиты входов и независимые pins прежние. HB, Studio и формат checkpoint не меняются. Для прогона CPU и target закрепляют входы C601.

### CW-C602-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. Inspect и compare открывают прежние закреплённые checkpoint. При --include-calendar true каждая схема в v2 получает summary и calendar. Календарь содержит профили портов, назначения и зависимости общего сертификата. earliestReuseCycle указывает конец резервирования конкретной операции. Следующая операция может начаться позже из-за других ограничений. Перед выводом повторно проверяются адреса checkpoint. Release BuildConfirmed. Выполнение NotRun. [C602](../../TEST_TODO.md#c602--whole-cpu--calendar-report).

### CW-C603-WHOLE-CPU v1 · Proposed

Редактор Codex Core. HEAD 3938e24567d1414000d515f31356effbb5b16b5d плюс локальные C593–C602. FG-05/06/14. Core Scheduling владеет CpuWindowContracts.cs и CpuWindowSchedule.cs, Core Roslyn — AdmittedStepHwirMaterializer.cs, Core Verification — CpuWindowBusReplay.cs, CpuWindowRtlScenario.cs и CpuWindowRtlTraceReader.cs. PC ADD16 получает задержку результата 1 или 2 с занятостью не ниже задержки. Контроллер удерживает зарегистрированные PC и opcode, захватывает результат перед retirement. STA form-address и адреса операндов однотактные. Сохраняются ограничения периода, формат checkpoint, порты и схема EXT03. Выполнение требует независимо закреплённых входов CPU и target, для RTL также Host custody и ToolBridge.

### CW-C603-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. Bus replay проверяет PC и opcode на выдаче и захват на CompletionCycle. EXT03 читает тот же NOP retirement и при двухтактном PC проверяет остановку перед захватом в профиле boundary holds. MaterializeBus откладывает захват до фронта из сертификата. Однотактная комбинационная проверка периода действует для обоих профилей. Release BuildConfirmed. Выполнение NotRun. [C603](../../TEST_TODO.md#c603--whole-cpu--pc-latency).

### CW-C604-WHOLE-CPU v1 · Proposed

Редактор Codex Core. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 с локальной сверкой C603. FG-05/06/14. Владельцы: Core Scheduling — CpuWindowContracts.cs, Core Roslyn — AdmittedStepHwirMaterializer.cs и PinnedCpuWindow.cs, Core Verification — CpuWindowTopology.cs и EXT03, Core Orchestration — CpuWindowCheckpointReader.cs. Для STA form-address разрешена задержка 1 или 2 при занятости не меньше задержки. Общий ADD16 выбирает операнды STA с выдачи до захвата. Запись появляется после захвата. Сохраняются формат checkpoint, порты, схема EXT03 и проверка задержки по периоду. CPU и target закрепляют входы, Host/Linux предоставляет ToolBridge и custody.

### CW-C604-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. Топология HWIR сверяет выдачу и захват двухтактного адреса с календарём при компиляции и холодном чтении. Bus replay проверяет удержание байтов и адреса до захвата. EXT03 использует тот же фронт и добавляет остановку перед ним в профиле boundary holds. Release BuildConfirmed, исполнение NotRun. [C604](../../TEST_TODO.md#c604--whole-cpu--sta-address-latency).

### CW-C605-WHOLE-CPU v1 · Proposed

Редактор Codex Core. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 с локальными C603–C604. FG-05/06/12/14. Владельцы Core Scheduling, Roslyn, Orchestration и Verification. Заняты CpuWindowContracts.cs, CpuWindowSchedule.cs, AdmittedStepHwirMaterializer.cs, PinnedCpuWindow.cs, CpuWindowCheckpointReader.cs, CpuWindowTopology.cs и EXT03. Выделенный operand ADD16 резервируется за 1 или 2 такта до чтения с проверкой готовности предыдущего ответа, II и занятости. Операнды удерживаются до захвата. Действуют прежние порты, pins и схема EXT03. CPU/target закрепляют входы, Host/Linux предоставляет ToolBridge и custody.

### CW-C605-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. Verification и Core Orchestration проверяют фазы вычисления и захвата адресов в обеих схемах при холодном открытии. Roslyn строит те же условия в HWIR. Календарь учитывает задержку результата, зависимость от предыдущего ответа и резервирование экземпляра. EXT03 проверяет остановку перед захватом. Release BuildConfirmed, исполнение NotRun. [C605](../../TEST_TODO.md#c605--whole-cpu--operand-address-latency).

### CW-C606-WHOLE-CPU v1 · Proposed

Редактор Codex Core Verification, HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные C603–C605. FG-04/06/12. Занят CpuWindowBusReplay.cs. От текущего состояния до записи проверяются пропуск и подмена ответа, один лишний ответ на кадр и сохранение отказа при повторном start. На фронте принятия STA проверяется, что лишний ответ не отменяет уже выданную запись. Штатный retain и холодное чтение проходят проверки на обеих схемах. Схемы BIR, HWIR, EXT03 и pins не меняются. CPU и target закрепляют входы, внешняя проверка требует Host/Linux.

### CW-C606-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Verification. CpuWindowBusReplay проверяет обе схемы при первом сравнении, retain и холодном открытии. Ответы подменяются в независимых вычислениях из текущего состояния, основная трасса и образ памяти сохраняются. Несовпадение даёт HWV1041. Release BuildConfirmed, исполнение NotRun. [C606](../../TEST_TODO.md#c606--whole-cpu--bus-response-refusal).

### CW-C607-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI/Verification, HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс C603–C606. FG-04/06/12/14. Владельцы: EXT03 builder — CpuWindowRtlScenario.cs, reader — CpuWindowRtlTraceReader.cs, CLI — CSharpHlsCompileService.CpuWindowRtl.cs и CpuWindowInspectCommand.cs. Четвёртый профиль закрепляет пропуск ответа на чтение старшего байта первого STA, включая остановку, активный фронт отказа и попытку повторного start. TestPlanDigest должен выбрать тот же профиль обеих схем. Для диагностики отдельный признак успеха и ноль retirement. Формат capture, точные pins и существующие лимиты сохраняются. CPU и target закрепляют входы, Host/Linux предоставляет approved Bridge и custody.

### CW-C607-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core. ReadMissingHighResponse сверяет точные сырые отсчёты и отдельно проверяет отказ на ожидаемом фронте, удержание при остановке и повторный start. BuildWithMissingHighResponse завершает сценарий после проверки отказа. Capture и inspect выбирают профиль по внешним pins. CLI выдаёт отдельный отчёт с BothFaultResponsesVerified. Release BuildConfirmed, исполнение NotRun. [C607](../../TEST_TODO.md#c607--whole-cpu--rtl-missing-response).

### C608 · FG-07/11 · A12/M13 · Proposed

Редактор Codex Core Orchestration. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 плюс локальные C603–C607. Занят RamInductionAddress.PeriodicShift.cs. В Full-BIR RAM анализ периодических индексов и условий принимает деление Int32/UInt32 на точную допустимую константу внутри выражения со сдвигом. Для UInt32 и степени двойки переносятся только нужные биты числителя, прочие формы требуют точного представления числителя. При недоказанной периодичности действует прежний консервативный порядок. Формат BIR, PA и checkpoint сохраняется. Владелец цели закрепляет RAM layout и timing, Core Verification сверяет независимые адреса, версии памяти и сертификат.

### C608 · FG-07/11 · A12/M13 · SourceReviewed

Редактор Codex Core Orchestration. Full-BIR RAM использует периодический анализ числителя при построении множества адресов и зависимостей RAW/WAR/WAW. Общий TryDivision проверяет точный тип и константу делителя. Бюджеты развёртки и консервативная проверка физического порядка сохраняются. Release CLI BuildConfirmed, исполнение NotRun. [C608](../../TEST_TODO.md#c608--fg-0711--периодическое-деление-адреса).

### CW-C609-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 с локальными C603–C608. FG-13/14. Заняты CpuWindowInspectCommand.cs, Program.cs, ProductionPipelineCommand.cs, CpuWindowPhysicalInspect.cs. Добавляется локальный pipeline inspect-cpu-physical с входом checkpoint, двумя независимыми SHA-256 файлов CpuWindowPhysicalReportInput и прежними pins попытки. Предел 256 MiB на сторону, глубина 32, точные имена JSON, raw bytes base64. Предусмотрен вызов CompareRetainedCpuWindowPhysicalReports с повторной проверкой manifest. Вывод cw.cpu-window-physical-inspection/v1, только ReportOnly, без запуска EDA. Согласование обмена Host/Studio отдельно. Владельцы CPU, target и EDA закрепляют соответствующие входы и происхождение mapped netlist.

### CW-C609-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. Строгий reader в CpuWindowPhysicalInspect.cs использует два отдельных файла с независимыми pins. CompareRetainedCpuWindowPhysicalReports проверяет профиль, аудит и цепочку стадий каждой стороны. CLI публикует метрики после повторной сверки manifest. При отсутствии общей дельты выводит Blocked и код 2. Связь RTL и входной сети синтеза помечена Unverified. Release BuildConfirmed, обмен NotRun. [C609](../../TEST_TODO.md#c609--whole-cpu--physical-inspection).

### CW-C610-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI/Verification. HEAD 02041665de79adf148bd51e60d8f8e2d6e858b30 с локальными C603–C609. FG-00/01/03/04/14. Ответственные Core Verification — CpuWindowRuntimeEvidence.cs, CLI — CpuWindowRuntimeInspect.cs, ProductionPipelineCommand.cs, Program.cs. Диагностическое повторное открытие pipeline inspect-cpu-runtime читает закреплённый checkpoint и два отдельно закреплённых файла JSON. cw.cpu-window-state/v1 задаёт AttemptId, RequestSha256, SnapshotSha256, CpuId, RegistersId, MemoryId (различные Guid), State и Image (65536 байт). cw.cpu-window-step-trace/v1 задаёт те же идентификаторы, StateSha256, StepSourceSha256, Steps и FinalImage. Состояние ProgramCounter ushort, Registers ulong (A в старшем байте), StackPointer ushort, IsHalted, InterruptEnabled, InterruptQueueDepth, InterruptEnableDelay, PortsSha256. Шаг Ordinal, Before, After, Reads, Write, Cycles, InitialImageSha256, ResultImageSha256. Лимит 256 KiB на файл, глубина 16, 2…64 кадра. Только локальный диагностический reader, CandidateOnly. Production HB и Studio вне области. CPU владеет исходными наблюдениями и ожиданиями, Host — независимыми pins и custody.

### CW-C610-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core Verification. CpuWindowRuntimeEvidence.Compare принимает только замороженные наблюдения с контролем входа и выхода каждой инструкции. Повторное открытие сверяет обе схемы с независимым replay. Регистры, SP, порты и идентификаторы владельца имеют область сверки исходной трассы. Reader не предоставляет полномочий Host. Release BuildConfirmed. [C610](../../TEST_TODO.md#c610--whole-cpu--runtime-observations).

### CW-C611-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI, HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46. FG-00/04/12/14. Заняты CpuWindowRuntimeInspect.cs и Program.cs. Тот же reader принимает опциональную пару --rtl-capture и --rtl-capture-sha256 с ограничениями C591. До публикации сверяет обе восстановленные EXT03 трассы с тем же входом C610. Для полного сравнения нужны штатные retirement каждой стороны. Отчёт v2 публикует pins наблюдений. Host/Linux предоставляет approved Bridge и custody, CPU/target закрепляют независимые ожидания.

### CW-C611-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. Общий reader C610 сравнивает штатные завершения выделенной и общей схем из C591 с одним файлом наблюдений Step. Отдельный C607 не допускается для полной сверки. Код 2 при отказе. Release BuildConfirmed, фактическое исполнение NotRun. [C611](../../TEST_TODO.md#c611--whole-cpu--source-and-rtl).

### CW-C612-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс рабочее дерево C611. FG-00/03/04/14. Владелец CpuWindowRetainCommand.cs, CpuWindowRuntimeInspect.cs и Program.cs — Core CLI. Внешние наблюдения C610 поступают единой группой из четырёх опций runtime-state/step-trace с двумя SHA-256 по 256 КиБ и глубиной 16 до PreviewCapturedCpuWindowPair и CompareAndRetainCapturedCpuWindowPairAsync. Для отчётов v2 отдельное поле runtimeEvidence, прежние входы v1 без расширения. Схемы checkpoint, HB и Studio сохраняются. CPU поставляет наблюдения и независимые pins, Host закрепляет владение и попытку, target закрепляет обе схемы.

### CW-C612-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI. До материализации HWIR проверяются ExpectationDigest и наблюдения C610, один reader обслуживает ранний и холодный входы. Reader C610 открывает состояние и trace по независимым pins. Для полного комплекта preview и retain публикуют v2, где candidate содержит прежний объект v1, а runtimeEvidence — SHA исходных файлов и результат сравнения с ожидаемыми кадрами. HB и Studio потребляют v1 до согласования обмена. Параметры отсутствуют в manifest. Владение и live execution остаются за CPU и Host. Release BuildConfirmed. [C612](../../TEST_TODO.md#c612--whole-cpu--runtime-admission).

### CW-C613-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI/Verification. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс локальные C611–C612. FG-00/03/04/14. Владелец CpuWindowRuntimeEvidence.cs, CpuWindowRuntimeInspect.cs, CpuWindowExpectationCommand.cs, ProductionPipelineCommand.cs, Program.cs — Core. Новый локальный pipeline prepare-cpu-expectations принимает исходные файлы C610 и отдельный одобренный набор cw.cpu-window-artifact-pins/v1 с AttemptId, RequestSha256, SnapshotSha256, StepSourceSha256, Frames[{Ordinal,CanonicalBirSha256,EffectMapSha256}]. Три абсолютных пути с внешними SHA, 256/256/16 КиБ, глубина 16. Возвращает cw.cpu-window-expectations/v1 с Frames и ExpectationSha256 для проверки CPU до preview. Для STA требуется карта, для NOP явный null. Внешние артефакты и наблюдения предоставляет CPU, независимое одобрение и custody остаются у SEM/Host. Формат checkpoint, HB и Studio сохраняется.

### CW-C613-WHOLE-CPU v1 · ReaderReady → WriterReady

Редактор Codex Core CLI/Verification. Prepare читает входы C610 без checkpoint, сверяет отдельно закреплённый список SHA и порядок эффектов каждой версии памяти, затем вызывает RequireSemVector для входного STA. CLI выдаёт кадры и digest только для рассмотрения CPU. Компилятор проверяет внешние SHA при preview и retain. Владелец CPU проверяет байты до их использования. Обмен, исполнение и квалификация NotRun. [C613](../../TEST_TODO.md#c613--whole-cpu--independent-expectations).

### CW-C614-WHOLE-CPU v1 · Proposed

Редактор Codex Core Roslyn. FG-02/03/04/15. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс C611–C613 CLI/Verification и документы. Заняты Behavioral/{ProcessOpSourceBinding,StepSourceBinding,StepMemoryBirProjection,PinnedProcessOp}.cs и очередь C614. Внутренний RequireDispatch → RequireCall для 00/32 по одному byte fetch, константным меткам и прямому return без guard. Проверяются Compilation, символы, PC, memory, this, span и SHA исходника. Внешняя схема прежняя. Для исполнения нужны векторы CPU, custody Host и Linux/EDA.

### CW-C614-WHOLE-CPU v1 · Core source path

Редактор Codex Core Roslyn. Общий выбор вызовов для Step, STA BIR, NOP admission и standalone ProcessOp. Reader использует точный span и прежние pins. Новый способ записи switch подключён внутри Core. Внешний writer и схема прежние. SourceReviewed, CLI BuildConfirmed. CandidateOnly. Обмен, выполнение и квалификация NotRun. [C614](../../TEST_TODO.md#c614--whole-cpu--processop-dispatch).

### CW-C615-WHOLE-CPU v1 · Proposed

Редактор Codex Core Orchestration/CLI/Scheduling. FG-00/05/06/14. HEAD 2841af3f584ffc382a34d6a41f9594938c3e8c46 плюс C611–C614. Заняты CpuWindowCheckpoint{Contracts,Reader,Store}, CSharpHlsCompileService.CpuWindow, CpuWindowRuntimeInspect, CpuWindow{Contracts,Schedule}. Холодный reader сохраняет оба потока HWIR из той же попытки, runtime сверяет оба с независимо закреплёнными state и trace (2…64 кадра). В календаре отдельного operand ADD16 возможна выдача старшего адреса до ответа младшего чтения при сохранении opcode readiness, занятости, latency и сериализации RAM. Checkpoint, JSON и внешние pins прежние. Штатные пути preview/retain и inspect-cpu-runtime. Для исполнения нужны CPU, target и Host/Linux.

### CW-C615-WHOLE-CPU v1 · Core reader path

Редактор Codex Core Orchestration/CLI. На HEAD dfc9ce087c6b399b889d34edaf40e30ef16c2403 холодный reader передаёт независимые наблюдения обоих HWIR в inspect-cpu-runtime. Выход CandidateOnly после проверки обоих потоков относительно закреплённых state/trace. Схема checkpoint и отчётов прежняя. BuildConfirmed, исполнение и обмен NotRun. Вариант ранней выдачи из Proposed недостижим при штатном RAM календаре, перенос в FG-05/06 с обязательным учётом спекулятивного резерва operand ADD16 для STA и NOP. [C615](../../TEST_TODO.md#c615--whole-cpu--dual-hwir-replay).

### CW-C616-WHOLE-CPU v1 · Proposed

Редактор Codex Core Scheduling/HWIR. FG-05/06. HEAD 379f89265a87163e57cb650929e3c8525fbb2676, рабочее дерево чистое на входе. Заняты CpuWindow{Contracts,Schedule,Topology}, AdmittedStepHwirMaterializer, PinnedCpuWindow и CpuWindowCheckpointReader. При II RAM = L+2 и двухтактном отдельном operand ADD16 резервируем чистый PC+1 на фронте ответа opcode, включая NOP. Захват адреса и выдача RAM только при подтверждённом STA. Старший адрес может стартовать на фронте ответа младшего чтения, захват позже. Нет нового поля запроса, формат checkpoint прежний. Reader проверяет сертификат, pin обоих HWIR и точный selector. Штатный вход preview/retain, холодное чтение и EXT03. Внешние входы CPU, target и Host/Linux по C615.

### CW-C616-WHOLE-CPU v1 · Core reader and writer

Редактор Codex Core Scheduling/HWIR. Preview/retain выводят ранний operand ADD16 только для точного RAM календаря и отдельного ресурса. Холодный reader повторно проверяет topology и обе HWIR трассы, EXT03 сверяет отсутствие захвата на NOP и удержание состояния. Формат checkpoint прежний. SourceReviewed, CLI BuildConfirmed на HEAD 379f89265a87163e57cb650929e3c8525fbb2676 с C616. CandidateOnly. Обмен, исполнение и квалификация NotRun. [C616](../../TEST_TODO.md#c616--whole-cpu--early-operand-address).

### CW-C617-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI/Roslyn. FG-00/01/03/14. HEAD 379f89265a87163e57cb650929e3c8525fbb2676 плюс C616 scheduling/HWIR. Заняты CpuWindowRuntimeInspect, Program и StepSourceBinding/StepControlStateBinding. Reader принимает прежний неизменённый cw.cpu-window-retention/v2 до 16 КиБ с отдельным pin, сверяет manifest, весь checkpoint pins, attempt/request/snapshot/binding, state/trace и ожидаемые retirement. Опциональный прямой вызов inspect-cpu-runtime с парой --retention-report/--retention-report-sha256. Кандидат и внешний writer прежние. Для владения receipt нужен Host, сквозной runtime требует CPU, target и утверждённые Linux/EDA.

### CW-C617-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core CLI/Roslyn. Reader принимает исходные bytes retention/v2 с отдельным pin и выдаёт CandidateOnly runtime inspection/v3 после сверки попытки, manifest, обоих вариантов и независимо закреплённых state/trace. Retain writer уже выдаёт используемый v2, схема checkpoint прежняя. Step доказывает прямые control storage и receiver перед BIR. SourceReviewed, CLI BuildConfirmed на HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617. Для Integrated требуется точный обмен с CPU/Host и утверждённые инструменты для RTL/PPA. [C617](../../TEST_TODO.md#c617--whole-cpu--control-storage-and-retention-report).

### CW-C618-RAM-WRITE-LANES v1 · Proposed

Редактор Codex Core RAM. FG-07/11. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617 CLI/Roslyn и документация. Владелец модели Frontend.Abstractions RamMemorySchedule/IRamTransactionState. Заняты Shared/RamGuardExclusion, Roslyn TransactionBlockOrder, TransactionProgram, RamAllocationPlanner, RamScheduleProjection, TransactionFsmMaterializer, Orchestration RamExecutionState. Используем действующий ram-structural-v3 с r1wN и ram-compilation-v2 для холодной компиляции. Схема прежняя. Только при переполнении банка группируем смежные по source order записи этой фазы с попарно доказанной несовместимостью guard на один lane. Неизвестный proof или различие только адресов не допускают общий lane. Рёбра hazard и версии сохраняются. Лимиты 512 доступов, 32 фазы, 4 write lanes, точные pins BIR/plan/HWIR. Cold reconstruction получает proof из закреплённого BIR, HWIR reader повторяет gated mux. Последний потребитель EXT/EDA требует независимый target и инструменты.

### CW-C618-RAM-WRITE-LANES v1 · Core reader and writer

Редактор Codex Core RAM. Пересборка из закреплённого BIR восстанавливает исключение guards и подтверждает HWIR mux. Planner создаёт один reservation на общий lane и сохраняет отдельные intent и hazard graph. Detached сравнение без BIR выдаёт FG11-WRITE-LANE-PROOF. SourceReviewed и CLI BuildConfirmed на HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C618. Исполнение и обмен NotRun. [C618](../../TEST_TODO.md#c618--fg-0711--guarded-ram-write-lanes).

### CW-C619-WHOLE-CPU v1 · Proposed

Редактор Codex Core Scheduling/HWIR. FG-05/06/12/14. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C618. Заняты StepStaScheduleContract, Pinned{StepSchedule,CpuWindow}, AdmittedStepHwirMaterializer, CpuWindowTopology и CpuWindowBusReplay. Опциональный true OverlapNextPc в закреплённом CPU target. Dedicated PC резервируется на lane 1, результат временный до принятия записи и retirement, shared lane 0 использует serial. Точные прежние байты для профилей без нового параметра, схема checkpoint прежняя. Reader восстанавливает точный граф и календарь, отказ при отсутствии конфликтующего двухканального резерва. Штатные пути preview/retain, inspect и EXT03. Отдельно проверяем стабильность спекулятивного PC+1 на NOP при C616. Для сквозного исполнения нужны независимые входы CPU, цели и Host/Linux.

### CW-C619-WHOLE-CPU v1 · Core reader and writer

Редактор Codex Core Scheduling/HWIR. Preview/retain принимают OverlapNextPc с действительным перекрытием в пуле из двух ADD16. Shared сохраняет serial. Холодный reader восстанавливает сертификаты и проверяет capture, store и отдельный retirement, EXT03 сверяет тот же порядок. CandidateOnly. C616 с ранним operand требует обновлённых HWIR pins после исправления стабильности PC+1 на NOP. SourceReviewed и CLI BuildConfirmed на HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C619. Исполнение, обмен и квалификация NotRun. [C619](../../TEST_TODO.md#c619--whole-cpu--overlapped-pc).

### CW-C620-WHOLE-CPU v1 · Proposed

Редактор Codex Core CLI/Verification. FG-00/12/14. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C619. Заняты CSharpHlsCompileService.CpuWindowRtl, CpuWindowRtlPreparation, CpuWindowInspectCommand, ProductionPipelineCommand и Program. Read-only pipeline prepare-cpu-rtl принимает pinned checkpoint, manifest, pins и явный профиль EXT03. Выдаёт PreviewOnly v1 с обоими неизменяемыми планами (до 32768 samples на схему), точными plan/clock SHA, source SHA и invocation/HWIR/RTL pins. Импорт и подготовка используют один router профилей. Для исполнения Host отдельно закрепляет утверждённые plan/clock и tool pins, custody и Linux workspace. ABI, checkpoint и профили RTL прежние. Studio не затрагивается.

### CW-C620-WHOLE-CPU v1 · Core preparation path

Редактор Codex Core CLI/Verification. Read-only prepare-cpu-rtl выдаёт JSON PreviewOnly для просмотра канонических планов EXT03 из одного проверенного checkpoint. Общий выбор профилей подключён к импорту и Host capture. Исполнение, approval и квалификация отдельные. SourceReviewed и CLI BuildConfirmed на HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C620. Дальнейший обмен зависит от утверждённых Host/CPU/target pins, custody и Linux инструментов. [C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation).

### CW-C621-CPU-CMA v1 · Proposed

Редактор Codex Core Roslyn/CLI. FG-01/02/03/04/15. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C620. Заняты ProcessOpSourceBinding, CmaSourceBinding, CmaStepBir, PinnedCmaStep, CpuWindowCapture/CPU CMA CLI routing и docs. Отдельный preview-cpu-cma принимает обычный capture compiler request с exact Step companion и отдельно закреплённый normal-entry snapshot/ожидаемый один Step. Точный opcode 0x2F, byte complement с Int32 promotion/unchecked truncate, wrapping UInt16 PC, четыре цикла, одна выборка, ноль записей памяти, две версии состояния. Канонический BIR v2 существующего codec и generic snapshot runtime, отказ на неподдержанную семантику или stale pins. Whole CPU STA/NOP pair сохраняет свой профиль. Результат PreviewOnly, без RTL/лимитов цели. Для включения CMA в окно нужны отдельные независимые CPU expectations, carry A, scheduler/hardware и Host.

### CW-C621-CPU-CMA v1 · Core source path

Редактор Codex Core CLI/Roslyn. Preview принимает точный Step capture и отдельное ожидание одного CMA, строит canonical BIR v3 с одной выборкой и двумя commit состояния, повторно открывает его через codec, вызывает generic snapshot interpreter и сверяет итог с ожиданием. SourceReviewed, CLI BuildConfirmed. Выполнение, обмен и квалификация NotRun. Для продолжения к A/B требуются независимые CPU expectations, carry A, scheduler/HWIR и Host. [C621](../../TEST_TODO.md#c621--cpu--typed-cma-preview).

### CW-C622-CPU-MIXED v1 · Proposed

Редактор Codex Core CLI/Roslyn. FG-01/03/04/15. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C621 и текущие локальные правки. Владельцы: Core Roslyn semantic entry (dispatch), Core CLI capture wrapper (capture), Core CLI routing (parent). Отдельный preview смешанного bounded окна STA/CMA/NOP использует один закреплённый capture и последовательное состояние PC/A/image. Независимые ожидания и request/snapshot/source/BIR pins проверяются до выдачи PreviewOnly; граница 2–64 retirement, 65536 bytes, normal-entry, отказ при unsupported opcode или discontinuity. Existing STA/NOP checkpoint и RTL ABI остаются на прежнем профиле до согласованного расширения reader и scheduling/HWIR. Для A/B необходимы CPU owner expectations, target pins, Host custody и Linux tools. Studio не затрагивается.

### CW-C622-CPU-MIXED v1 · Core source path

Редактор Codex Core CLI/Roslyn. `pipeline preview-cpu-mixed` читает отдельно закреплённые request и CPU input, открывает одну Compilation, применяет reader STA/NOP и typed CMA BIR, переносит PC/A/image и сверяет ожидаемую полную архитектурную запись каждого retirement. PreviewOnly. SourceReviewed и CLI BuildConfirmed на HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c плюс C617–C622 (0 ошибок, 2111 предупреждений), первая ошибка CS0246 исправлена. После случайного перезаписывания незакоммиченного CmaSourceBinding.cs proof проверен и усилен, прежний hash заменён. Исполнение, обмен и квалификация NotRun. Для сквозного A/B нужны reader/checkpoint, точный target CMA FU, CPU expectations, Host custody и Linux tools. [C622](../../TEST_TODO.md#c622--cpu--mixed-semantic-window).

### CW-C623-WHOLE-CPU v1 · Proposed

Редактор Codex Core. FG-03/04/05/06/15. HEAD 78767a6519c13f8c4738aed1c45ad0bd4662bc5c с локальными C617–C622, включая mixed preview. Core Verification владеет CpuWindowContracts и CpuWindowSchedule. Core Roslyn владеет CmaStepBir и холодным повтором. Опциональные NextAccumulator только на 2F и CmaComplement для отдельного NOT8 FU. STA/NOP digest v1, mixed digest v2 закрепляет A после каждой команды, 2–64 кадра, первый STA. Latency 1/2, occupancy и II до 32, один lane. Прямой вызов CertifyDispatch, без активации writer и checkpoint. Для подключения материального потребителя нужны HWIR, RTL и checkpoint reader с проверкой CMA BIR, а для исполнения внешние ожидания CPU, target pins, Host custody и Linux tools.

### CW-C623-WHOLE-CPU v1 · Core implementation in progress

Редактор Codex Core. HEAD 89c129a0e31b3f93640a57da5a307a76ee474f37 плюс локальный C623. Добавлены mixed expectation digest, CMA FU calendar, typed cold replay и перенос архитектурного A через HWIR/bus. В HWIR отдельный временный результат, A меняется на retirement одновременно с PC. CLI BuildConfirmed на промежуточном срезе (0 ошибок, 2112 предупреждений). Source admission, A/B topology, checkpoint и EXT03 требуют стыковки. Исполнение, обмен и квалификация NotRun. [C623](../../TEST_TODO.md#c623--whole-cpu--cma-calendar-and-replay).

C623 preview scope. Core CLI owns CSharpHlsCompileService.CpuWindowCapture.cs. Existing `preview-cpu-window` accepts an optional exact CMA source pin with the mixed expectation and independently specified target profile. Its last consumer is dual HWIR bus replay. `retain-cpu-window` refuses mixed input until the checkpoint reader contract is ready.

Core preview path now joins exact CMA binding, verified ordered BIR pins, target profile, topology and both HWIR candidate replays under `pipeline preview-cpu-window`. CLI build after wiring passed with 0 errors and 2114 warnings. Mixed retention refuses pending the checkpoint reader contract. Addressed execution NotRun.

### CW-C624-WHOLE-CPU v1 · Proposed

Редактор Codex Core. FG-00/12/13/14. HEAD 89c129a0e31b3f93640a57da5a307a76ee474f37 плюс локальный C623 (CLI BuildConfirmed). Core Orchestration владеет checkpoint codec/store/reader, Core Verification владеет EXT03 scenario и reader. Mixed checkpoint требует явной версии, exact attempt/request/BIR/target/HWIR/RTL pins, 2–64 кадра и две проверенные схемы. EXT03 проверяет A, временный результат, PC и сохранение шины на enabled/disabled edges. Старые STA/NOP assets сохраняют прежнюю схему. Прямые вызовы CpuWindowCheckpointReader и CpuWindowRtlTraceReader. Writer включается после reader. Для исполнения требуются CPU oracle, target pins, Host custody и Linux tools.

### CW-C624-WHOLE-CPU v1 · Proposed · уточнение Core

Редактор Codex Core, владелец внутреннего формата Orchestration. Core 1a29fc77befe9542d190e833a6a545c1377841fe, tree c449a361ef82ffcec81d19970749f62504859113. HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без изменений контракта с нашей стороны. На входе локальные правки плана README, фаз 00/04 и промпта. Заняты CpuWindowCheckpointCodec/Reader.cs, CSharpHlsCompileService.CpuWindow{,Capture}.cs и Verification CpuWindowRtlScenario/TraceReader, CocotbScenarioDriver. CpuWindowCheckpointStore.OpenWithGraph → OpenScheduledCpuWindowCheckpoint. Внутренний circuitweave.cpu-window-checkpoint/v2 только для CMA (NextAccumulator, общий CmaComplement), v1 STA/NOP. Прежние pins attempt/request/snapshot/binding/expectation/image и invocation/HWIR/RTL A/B, внешний manifest SHA, без новых флагов. 2–64 кадра с первым STA, образ 65536, source/BIR до 16 MiB каждый, карта 64 KiB, HWIR/RTL по 8 MiB, всего 36 MiB, глубина 48 и 200000 токенов. CandidateOnly. Нет независимого mixed oracle CPU, параметров цели, Host lease и захвата Linux EXT03.

### CW-C624-WHOLE-CPU v1 · ReaderReady

Редактор Codex Core. Тот же HEAD и локальный C624. Codec проверяет соответствие v1/v2 обоим профилям, reader пересчитывает переход из фактического opcode и предыдущих PC/A, сверяет topology с CmaRetirementCycle, сравнивает A/B по digest. Штатный CLI после OpenWithGraph отдельно повторяет typed BIR через ReplayRetainedCpuWindowBir. Release CLI --no-restore для reader до снятия запретов записи прошёл (6275 предупреждений, 0 ошибок). Только SourceReviewed/BuildConfirmed, cold-open NotRun.

### CW-C624-WHOLE-CPU v1 · WriterReady (Core local) · Blocked (Actual8080)

Редактор Codex Core. Ревизии Proposed выше. Локальный diff включает также CpuWindowTopology.cs и IcarusVectorSimulationProvider.cs. После ReaderReady сняты два запрета CLI, проверяется соответствие CMA binding кадрам. Codec v1/v2, topology, scenario, provider, driver и trace reader собраны вместе. Release CLI BuildConfirmed, 3850 предупреждений, 0 ошибок. Штатный retain остаётся CandidateOnly, подготовка RTL ReviewOnly. Обмен не подтверждён.

Блокер до preview пары и retain — ClockedStaReplay.RequireSemVector (HWV1022) в PinnedCpuWindow и PinnedCpuWindowArtifacts. После STA в трёх закреплённых образах идут нули. CPU/SEM1 должен предоставить независимые 65536 байт с CMA, входной и первый выходной SHA, состояние и ordered trace, Core сверяет и явно допускает этот вектор. Ожидания из самого capture не заменяют SEM. Затем нужны target pins и отдельные Linux-захваты обоих RTL с Host custody. [C624](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03). Integrated, runtime и квалификация не заявлены.

### T29/RW48 · FG-01…06/15 · Core preview

Редактор Codex Core. HEAD 1a29fc77befe9542d190e833a6a545c1377841fe, tree c449a361ef82ffcec81d19970749f62504859113. На входе открыт локальный diff C624 и правки плана. Core владеет PinnedCpuWindow, AdmittedStepHwirMaterializer, LiveCpuStepReplay и CLI preview. Профиль STA/NOP, обычный вход без IRQ, источник и BIR закреплены существующим CpuWindowCapturedInput и SEM1/SEM2, 64 KiB, 2–64 кадра для сверки. Команда pipeline preview-cpu-step. Контракты HB/Host/Studio не затронуты.

T29/RW48. Редактор Codex Core. SourceReviewed и Release CLI BuildConfirmed на указанном HEAD и локальном diff. `preview-cpu-step` материализует один HWIR, принимает opcode и операнды от памяти и сверяет наблюдённые эффекты с независимым вектором. Адресный прогон NotRun. Владелец CPU предоставляет pinned STA/NOP capture, владелец цели предоставляет допустимый серийный календарь. [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

T29/RW48 · занято Codex Core. Поиск закреплённых STA/NOP и серийной цели, сверка обеих ветвей и повторного старта на 1a29fc77 с локальными C624/T29.

T29/RW48 · Blocked · редактор Codex Core. Core 1a29fc77befe9542d190e833a6a545c1377841fe с локальными C624/T29, HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373. Пять исходных SHA совпадают с SEM1/SEM2. Найденный Actual8080CycleV1 закрепляет packed Tick. CPU/Host требуется ordinary request с корнем Cpu.Step и независимый CpuWindowCapturedInput одной попытки. Владелец цели предоставляет серийный CpuWindowTarget с подтверждёнными FU, памятью и clock. Ветви STA/NOP, gap/start и границы response fault сверены по коду. Адресное исполнение NotRun. [Подробности проверки](../../TEST_TODO.md#t29rw48--сверка-входов-и-ветвей).

### T29/RW48 · FG-05/06 · серийный operand ADD16 и проверка отказа

Редактор Codex Core. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c, чистый tree на входе. Core Roslyn владеет PinnedCpuWindow и AdmittedStepHwirMaterializer. Core Verification владеет LiveCpuStepReplay. Штатный вход pipeline preview-cpu-step, прежние request/attempt/BIR pins и ограничения. Допускается существующий CpuWindowTarget.OperandAddress для серийного issue после готовности fetch. Анализ отказа выполняется на копии состояния HWIR. CPU/Host capture и проверенный target остаются открытыми входами.

T29/RW48 · Codex Core. Серийный OperandAddress и проверка отказов на копии состояния подключены. BuildConfirmed для Release CLI с 0 ошибок. Фактическое исполнение NotRun. CPU/Host capture и подтверждённая цель остаются внешними входами. [Очередь](../../TEST_TODO.md#t29rw48--operand-add16-и-отказ-при-ответе).

T19 · FG-07/10/14 · редактор Codex Core Backend. Core 73715063556625088ccc72b14353d7d6816ae343 с локальными T29 и T19. RomDecisionPlan и RomHwirExpansion расширяют внутренний выбор CIRCT для ROM с шагом в степень двойки. Проверка всех слов и строгий выигрыш по узлам обязательны. Release Backend BuildConfirmed, 0 ошибок. Исполнение и PPA NotRun. [Очередь](../../TEST_TODO.md#t19--rom--power-of-two-stride).

### FG-09 · elastic ready/valid replay · Proposed

Редактор Codex Core Orchestration. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. На входе локальные T29/T19 и сверка очереди. Владелец новых ElasticTransferReplay.cs и дополнения ElasticHandshakePlan в FixedPipelineElastic.cs — Core Orchestration. Внутренний вызов на выданном HandshakePlan принимает независимые ожидания входных и выходных tuple и наблюдения сигналов перед фронтом. Передаются invocation и точный SHA wrapper. Модель повторяет общий enable ядра и 0–16 elastic slots, проверяет reset, backpressure, порядок и счётчики. Формат checkpoint и контракт Host/Studio сохраняются. Для адресной приёмки нужны независимые наблюдения в одной попытке и закреплённые ожидания CPU либо владельца kernel.

FG-09 · Codex Core Orchestration. ReplayTransfers доступен в выданном HandshakePlan. Release CLI BuildConfirmed на указанном HEAD с локальными T29/T19/FG-09. Проверка наблюдений NotRun. Владелец kernel предоставляет независимые expected tuples, владелец RTL capture — pre-edge трассу и pins одной попытки. [Очередь](../../TEST_TODO.md#fg-09--elastic-readyvalid-replay).

### FG-09 · retained elastic observation import · Proposed

Редактор Codex Core. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. На входе локальные T29/T19 и ReplayTransfers. Core CLI владеет опциями compile и отчётом, Core Orchestration владеет проверкой оригинального invocation. Добавляется opt-in импорт закреплённого JSON до 16 MiB только вместе с resume-elastic на выданном stage store. Вход связывает исходный invocation, wrapper SHA и точные байты трассы/ожиданий с закреплённым manifest. Свежий invocation после re-emission сохраняется отдельно. Ни один wire checkpoint и ни один контракт Host/Studio не изменяется. Для внешней приёмки нужны независимые ожидания владельца kernel и трасса Host/Linux от точных RTL.

FG-09 · retained elastic observation import · редактор Codex Core. Opt-in CLI и SDK собраны вместе. Release CLI BuildConfirmed, 0 ошибок. Штатный импорт сверяет оригинальный invocation в проверенном sidecar после повторного выпуска RTL. Отчёт CandidateOnly закрепляет checkpoint и SHA трассы. Независимый capture остаётся входом Host/Linux, expected tuples предоставляет владелец kernel. [Очередь](../../TEST_TODO.md#fg-09--импорт-наблюдений-после-холодного-открытия).

### FG-06/14 · Architecture 4.0+ и CIRCT

Редактор Codex Core. Ревизия Core 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c, рабочее дерево с T29, T19 и FG-09. Принято расширение плана на одиннадцать направлений P0–P2. Статус SourceReviewed относится к границам существующих scalar/hierarchical lowering, SSP и native clocked SV. Первое сквозное наблюдение FG-14 — один регистр с синхронным reset и enable на одном validated HWIR. Для него нужны clocked lowering владельца Core Backend, C# и ожидаемая таблица фронтов владельца kernel, закреплённые инструменты и обе трассы Host/Linux. Parity NotRun. Решение плановое, обмен SDK/HB/Studio в этом этапе отсутствует. [Решение](../CWFunctionalGapPlan/architecture-4-circt.md) · [Очередь](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity)

### T29/RW48 · такты шины и retirement в live replay

Редактор Codex Core Verification. HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. Для локального LiveCpuStepReplay.cs blob b0707606d85c9947be0e83aeedd28ab823bedbc2. Штатный pipeline preview-cpu-step сверяет фазы, выдачу команд и точный фронт retirement относительно фактического opcode и календаря. Ширины, адреса, данные, итоговые эффекты и проверка fault остаются в том же replay. SourceReviewed и Release CLI BuildConfirmed. Команда из корня Core: dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 562 предупреждений. Адресное исполнение NotRun. Для CPU/Host остаётся вход одной попытки с ordinary Cpu.Step request и CpuWindowCapturedInput с независимым expectation, для владельца цели — точный серийный профиль. [Сценарии и отказы](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

### FG-06/14 · clocked MLIR v1 · Proposed

Редактор Codex Core. Владельцы — Backend.Circt (допуск, повторная валидация HWIR и выдача MLIR) и CLI (опциональный запрос через штатный transition stage). HEAD 73715063556625088ccc72b14353d7d6816ae343, tree b01194becfb4c514c8f37eb57d1349edc3bdb72c. На входе рабочий diff T29, FG-09, T19 и документации Architecture 4.0+. Заняты CirctBackend.cs, новый clocked lowerer и CLI обработка transition-stage. Повторно используется IHardwareMlirLowerer.LowerToMlir(HwValidatedDesign, HardwareBackendOptions, CancellationToken) и HardwareMlirModule(Text, ContentDigest). Профиль ограничен одним регистром, rising edge, синхронным active-high reset и enable. Сначала backend reader проверяет профиль, топологию, ширины и canonical HWIR SHA. Затем CLI выдаёт опциональный CandidateOnly результат с request/snapshot, HWIR SHA, точным MLIR и его SHA. Точные флаги, лимиты и совместимый shape фиксируются по итоговому diff. Внешние входы — независимые ожидания владельца kernel и pinned инструменты/наблюдения Host/Linux. Область передачи — внутри Core.

### FG-06/14 · clocked MLIR v1 · ReaderReady / WriterReady

Редактор Codex Core. Внутренний reader CirctMlirLowerer повторно валидирует canonical HWIR и допускает один direct synchronous register 1–64 бита, profile hwp-clocked-sync-enable-v1 или per-register-reset, пять портов, reset dominates enable. Writer подключён через csharp-hls produce --result-format clocked-mlir-v1 с обычным transition-stage request и hwir либо rtl stop. CandidateOnly response содержит request/snapshot, invocation, HWIR bytes/SHA, MLIR text/SHA и native SV bytes/SHA на rtl stop. Исходный HEAD/tree из Proposed; к завершению HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267 и локальный diff. Release CLI BuildConfirmed: 0 ошибок, 6276 предупреждений. Индивидуальные subagents прерваны лимитом, финальный код и документацию сверил основной агент. Адресное исполнение, внешний export и parity NotRun. Нужен ordinary C# transition request владельца kernel и утверждённые tool pins/две трассы Host/Linux. [Очередь](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity)

### FG-06/14 · clocked MLIR v1 · комбинационный next-state

Редактор Codex Core Backend. HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267; локальный diff сохраняет предшествующий clocked CLI и plan. Backend blob 67b06379fd5d681948510da13e5eb0bfec0fd4cb. Один register с direct Q, 4–16 портов, 2–258 узлов, 1–64 bit; constants, mux, wrap add/sub/mul/and/or/xor/not, eq/lt_signed/lt_unsigned, trunc/sext/zext/bitcast, feedback через SSA регистра. Повторный canonical validation и отказ HWC0710. Штатный csharp-hls produce --result-format clocked-mlir-v1, hwir либо rtl stop, без смены wire schema. SourceReviewed и Release CLI BuildConfirmed (0 ошибок, 944 предупреждения). Адресный запуск, внешняя выдача CIRCT SV и parity NotRun. Владелец kernel — ordinary transition request и независимые edge expectations; Host/Linux — закреплённый pass pipeline и обе RTL traces. [Очередь](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity).

### FG-06/14 · clocked MLIR v1 · несколько регистров

Редактор Codex Core Backend. HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267; локальный diff сохраняет предыдущий next-state. Backend blob d81785e7b958160ea90718e6a63c9ac1e8ee3a07. 1–16 registers, 4–64 ports, 2–512 nodes, 1–64 bits, единый rising clock и synchronous active-high reset signal, индивидуальные reset bits и enable в допущенных профилях. Все Q доступны как прежние значения до формирования next-state, каждый direct Q связывается с выходом по исходному порядку портов. CLI ordinary transition stage clocked-mlir-v1, wire schema та же. Packed CLI остаётся отдельной границей. Release CLI BuildConfirmed, dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 0 ошибок, 71 предупреждение (инкрементальная финальная сборка); предыдущая сборка 0 ошибок, 1015 предупреждений. SourceReviewed, адресный запуск/внешний export/parity NotRun. Владелец kernel — ordinary request с двумя уравнениями и независимые edge expectations, Host/Linux — tool pins и обе трассы. [Очередь](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity).

### FG-06/14 · packed clocked MLIR и закреплённый CIRCT export · Proposed

Редактор Codex Core. HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267, локальные изменения multi-register lowering, CLI и plan. Владение CLI packed_route, Backend.Circt pinned_export. Штатный clocked-mlir-v1 с packed transition, существующий ToolBridge и exact HWIR/MLIR/SV SHA, CandidateOnly. Согласовать explicit tool pins, pass pipeline и границы временного workspace до активации writer. Внешняя приёмка требует независимые ожидания владельца kernel и Host/Linux traces.

### FG-06/14 · clocked-circt-sv-v1 · ReaderReady → WriterReady

Редактор Codex Core. Ревизия Proposed 4d4502624df9bbabeaac7fd435aac6311b207a25, tree 7fed834618a3d51d0f4282e40d973fea31c76267. Итоговый редактор CLI и Backend — основной агент с exportreview2. Reader — clocked-mlir-v1, canonical roundtrip, обычный либо direct packed request с companion SHA. Reader принимает 1–17 прямых Q, включая зарегистрированный return, до 64 портов и 512 узлов. Writer — csharp-hls produce --result-format clocked-circt-sv-v1 --stop-after rtl --clocked-rtl CandidateOnly с --expected-hwir-sha256, --expected-mlir-sha256 и --clocked-firtool. Только Linux. Входные path/SHA toolchain сверяются с явным путём и QualifiedExecutableSha256. EmitClockedCandidateAsync повторно выводит MLIR, сверяет обе суммы перед первым процессом. Два запуска с аудитами и пределами 120 секунд каждый, 16384/1048576 символов. Выдача circuitweave.clocked-circt-sv-result/v1 содержит точные входы, обе версии SV и SHA, publication/verification NotRun. Integrated требует фактического запуска Host/Linux и таблицы независимых наблюдений kernel. [Очередь](../../TEST_TODO.md#fg-0614--packed-clocked-circt-export).

### FG-14 · clocked parity v1 · Proposed

Редактор Codex Core CLI, HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25 tree 7fed834618a3d51d0f4282e40d973fea31c76267 с локальным packed export из предыдущей записи. Core владеет Program.cs и ClockedParity*.cs. csharp-hls inspect-clocked-parity принимает четыре внешних SHA-256 и абсолютные пути (export clocked-circt-sv-v1 до 8 MiB, expectations и native/CIRCT capture до 16 MiB каждый), pin симулятора. Один export SHA, HWIR, top, одинаковая таблица входов и независимые наблюдения Q на rising edge, 1–17 регистров до 64 бит. Только CandidateOnly. Нужны независимые expected edges kernel и два отдельных запуска Host/Linux с точными RTL и tool pins. Внешний writer у Host.

### FG-14 · clocked parity v1 · ReaderReady

Редактор Codex Core CLI на ревизии Proposed, Core HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25. Рабочие blobs ClockedParityCommand a05bc1e36827ef32ed37646f9e20c5ab461909e6, ClockedParityEdges d49f6bee6ff41f2d99a9a98fda3fa4641c3b05d6, ClockedParityExport 08f63adb7888c23a7f18af6641bbbbfcf3af8294, dispatch Program.cs, общий parser CpuWindowInspectCommand.cs. Reader принимает точный stdout circuitweave.clocked-circt-sv-result/v1 по внешнему SHA, audit, HWIR и оба SV, повторно строит MLIR и native SV. Сверка 5–4096 фронтов по [clocked-expectations и двум clocked-capture v1](../CWFunctionalGapPlan/architecture-4-circt.md#холодная-сверка-парных-sv). Отчёт CandidateOnly с observation=Matched ограничен предъявленными наблюдениями. Release CLI BuildConfirmed. Host/Linux владеет двумя запусками, pins симулятора и внешними SHA, владелец kernel — таблицей ожиданий. Холодный обмен NotRun. [Долг FG-14](../../TEST_TODO.md#fg-14--inspect-clocked-parity-v1).

### FG-06/14 · clocked paired execution v1 · Proposed

Редактор Codex Core. HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25 tree 7fed834618a3d51d0f4282e40d973fea31c76267 с ReaderReady clocked parity v1 и локальным packed export. Владение Core CLI ClockedParity*.cs, Program.cs и Verification/External/Simulation IcarusVectorSimulationProvider.cs, ExternalSimulationModels.cs. Прямой вызов csharp-hls prepare-clocked-parity принимает ранее закреплённые export и expectations v1, внешние SHA, profile clocked-pair/v1, rising edge и удержание между фронтами, 4–64 порта 1–64 бита, 1–17 Q. Host/Linux владеет изолированным approved ToolBridge, SHA/версиями iverilog и vvp и отдельными workspace. Core принимает только одни и те же независимые ожидания и точные SV для каждой стороны. Нужен вход kernel и два запуска Host/Linux. CandidateOnly. Без изменения прежних схем capture и профилей CPU.

### FG-06/14 · clocked paired execution v1 · ReaderReady → WriterReady

Редактор Codex Core. Ревизия Proposed, HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25 tree 7fed834618a3d51d0f4282e40d973fea31c76267. Локальный diff включает packed export, clocked masked shifts и следующие blobs. ClockedParityCommand.cs 27c5b19545760406548855a5f6f192085be5f22c, ClockedParityEdges.cs ba4e5bd7b11830fb70c72ab19d58b63eeaee152b, ClockedParityExecution.cs fe72f6cf8c9934996e4f0eba8db213c7995e1761, ClockedParityExport.cs 08f63adb7888c23a7f18af6641bbbbfcf3af8294, ClockedParityObservation.cs 780e7d26f7cb8a59c7309295e87bf0a54d9f3ea2, ClockedParityWorkspace.cs 338ff44a8efce82acb83673646672dced92f4fd1, ClockedSeqCirctMlirLowerer.cs 92f391a2974ab04c19f42665afcbe7333a6d388b, ExternalSimulationModels.cs 530ecffc32df441ac120e456bd42aaa44fe05775, IcarusVectorSimulationProvider.cs 7a51f6c2f52c11d04af3ac174019c21f51344bcd, Program.cs 83851df9340db3c84f62326a6a2912a1e5451928.

Core читает прежний clocked export и отдельно закреплённые expectations. CLI prepare-clocked-parity выдаёт circuitweave.clocked-pair-plan/v1. Host передаёт этот план в CSharpHlsCompileService.CompareClockedParityAsync с утверждёнными Linux рабочей областью, ToolBridge и pins binary/version/transcript для iverilog и vvp. В Core EXT03 reader закрыт по clocked-pair/v1, SHA плана и timing, 5–4096 rising, 9–8191 samples. Рабочий профиль требует clk и до 256 суммарных выходных бит. Два запуска с отдельными каталогами сверяются с одной независимой таблицей на каждом rising и intervening low. Результат ограничен CandidateOnly. SourceReviewed, Release CLI BuildConfirmed. Integrated ожидает точные запросы и независимую таблицу владельца kernel, закреплённые firtool, Icarus и фактическую пару наблюдений Host/Linux. [Приёмка](../../TEST_TODO.md#fg-0614--clocked-paired-execution-v1).

### FG-14 · clocked paired receipt v1 · Proposed

Редактор Codex Core. Ревизия и существенный diff clocked paired execution v1 WriterReady, HEAD 4d4502624df9bbabeaac7fd435aac6311b207a25 tree 7fed834618a3d51d0f4282e40d973fea31c76267. Владение Core CLI ClockedParityReceipt.cs, ClockedParityExecution.cs, ClockedParityObservation.cs, Program.cs и ToolBridge/ToolInvocationFingerprint.cs. Cold reader csharp-hls reopen-clocked-parity принимает ранее закреплённые export и expectations до 8 MiB, парный receipt v1 до 32 MiB и независимый host profile v1 до 32 KiB. Для каждого файла внешний SHA-256. План одной invocation, оба observation, две отдельные папки, восемь audit digests, approved Linux root и абсолютные пути с SHA и версиями iverilog/vvp. Повторный расчёт по плану и точному stdout без процессов, CandidateOnly. Host закрепляет точные байты receipt вне пакета; подтверждённое исполнение, custody и независимые ожидания владельца kernel отсутствуют. Reader до writer.

### FG-14 · clocked paired receipt v1 · ReaderReady

Редактор Codex Core. Ревизия Proposed, локальный CLI Release BuildConfirmed. Reader csharp-hls reopen-clocked-parity --export --expected --receipt --host-profile с отдельным --<имя>-sha256 для каждого абсолютного пути. Владелец Host независимо одобряет circuitweave.clocked-pair-host/v1 с approved (весь plan включая invocation), workspace, iverilogPath/iverilog и vvpPath/vvp. Receipt schema circuitweave.clocked-pair-receipt/v1, hostProfileSha256 и result. Холодная проверка в CLI ClockedParityReceipt и ClockedParityObservation использует реальные аргументы, digest ToolBridge и stdout обеих ветвей, профиль EXT03 timeout 20 с, лимит 262144 символа и 2097152 для vvp-execute. Разные Linux cwd одной staging-папки. Режим frozen JSON camelCase, внешние SHA, до 32 MiB/160000 tokens. Профиль до 32 KiB. Доступ Host и фактический обмен NotRun.

### FG-14 · clocked paired receipt v1 · WriterReady

Редактор Codex Core. Первоначальный HEAD Proposed 4d4502624df9bbabeaac7fd435aac6311b207a25, реализация в Core 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0 с локальным diff документации этого этапа. ClockedParityReceipt.cs 2515b81355e7e383bbb451a7bf1d27649e8ee872 и ClockedParityObservation.cs 136fda5f393f55e19aaa3c0b63eb48370bd28201. Writer CSharpHlsCompileService.EncodeClockedParityReceipt принимает результат CompareClockedParityAsync, закреплённые export, expectations и Host profile, выдаёт точный UTF-8 после проверки тем же reader. Host сохраняет и независимо закрепляет SHA. Cold CLI заново формирует plan, harness и driver, сверяет восемь fingerprints и отсчёты обоих SV по внешним pins, не запускает процессы. Доказательство происхождения зависит от Host custody, bytecode bytes вне формата. Release CLI BuildConfirmed. Обмен, холодное открытие и parity NotRun, ожидают точные входы владельца kernel и утверждённые инструменты Host/Linux. [Приёмка](../../TEST_TODO.md#fg-14--clocked-paired-receipt-v1).

### FG-06/14 · EXT03 именованный clock · Proposed

Редактор Codex Core. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff только TEST_TODO и предыдущий handoff. Core CLI владеет ClockedParityExecution, Core Verification владеет IcarusVectorSimulationProvider. Расширить clocked-pair/v1 на имена clock из pinned HWIR. План и timing уже содержат точное имя, limits и схемы остаются прежними. Прямой вызов prepare-clocked-parity → CompareClockedParityAsync → reopen-clocked-parity. Старый clk должен давать те же plan, clock и harness SHA, общий и CPU профили сохраняют поведение. Для внешней проверки остаются kernel/Host входы.


### FG-06/14 · EXT03 именованный clock · ReaderReady → WriterReady

Редактор Codex Core. Ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84, рабочие blobs ClockedParityExecution.cs f4240fbf74aa9cdc8f32028d4a3c3dcd2d17e2f6 и IcarusVectorSimulationProvider.cs 3668a8beed2291bf051215314e354c93a823f0d8. Reader перестраивает один clocked-pair plan с точным именем порта HWIR; provider сверяет входную карту и задаёт этот clock после прочих входов. Cold-open использует тот же генератор для SHA. Старые clk, CPU и generic сценарии используют прежний порядок по исходникам. Схемы и пределы прежние. Release BuildConfirmed, внешнее исполнение и обмен NotRun. [Приёмка](../../TEST_TODO.md#fg-0614--ext03-именованный-clock).

### T36/RW54 · FG-07/11/14 · guarded RAM pair replay v1 · Proposed

Редактор Codex Core CLI. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff FG-06/14 named clock и документация. Владение CSharpHlsCompileService.cs и CSharpHlsCompileService.GuardedRamPair.cs. Reader через штатный csharp-hls produce --result-format ram-guarded-pair-replay-v1 --architecture temporal --clocked-rtl CandidateOnly --stage-store <store> --memory-bir-format <bound> --ram-pair-pins <json> --ram-pair-pins-sha256 <sha>. Один закреплённый request/snapshot/BIR и ровно две стороны v1-r1w1/v1-r1w2 с независимыми pins Architecture/HWIR checkpoint, raw HWIR/RTL. Повторить BIR replay и materialization через CompileExactRamAsync, сравнить C618 write effects обеих схем. Без публикации, CandidateOnly. JSON pins до 32 KiB. Для приёмки нужны закреплённое задание RAM владельца kernel, pins ресурсов цели и независимые наблюдения владельца Verification/Host. Действующий отказ compare без BIR сохраняется.


### T36/RW54 · FG-07/11/14 · guarded RAM pair replay v1 · ReaderReady

Редактор Codex Core CLI и Orchestration, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs CSharpHlsCompileService.cs a4a29d618cb00fabf2c36152b4c1a687c4f23150, CSharpHlsCompileService.GuardedRamPair.cs 9bafabf18644527219f7f51a50dcf73f4da877db, HardwareCompiler.cs 2835704f01716d0c41fe9982bca76a188f009281, GuardedRamPairComparison.cs 5a2c4a8939e923d9a1f1f46daa21a792ee28bcd4. csharp-hls produce --result-format ram-guarded-pair-replay-v1 --architecture temporal --clocked-rtl CandidateOnly --stop-after rtl с independently pinned circuitweave.ram-guarded-pair-pins/v1 и snapshot-bound BIR store. Только точные HWIR checkpoints обеих сторон. Один BIR, общие логические эффекты и зависимости, две физические раскладки и raw HWIR/RTL SHA. Ответ circuitweave.ram-guarded-pair/v1, CandidateOnly. Подтверждены исходники и Release CLI сборка. Формат RAM-публикации не менялся. Для фактического холодного обмена и парного RTL остаются pinned kernel input, target и Host/Linux observation. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-pair-replay).

### T29/RW48 · FG-03/05/06/14 · live Step bus plan v1 · Proposed

Редактор Codex Core. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff FG-06/14 named clock и T36 RAM replay. Core Verification владеет LiveCpuStepReplay.cs, Core CLI владеет CpuWindowRetainCommand, CSharpHlsCompileService.CpuWindowCapture и bus plan builder. Штатный pipeline preview-cpu-step --step-bus-plan <sta-nop|missing-fetch-response|unsupported-opcode|unsolicited-response> после прежней admission. Те же request/capture/attempt/expectation и canonical HWIR, точный native SV и внешний запуск Host/Linux. План из HWIR replay содержит именованные порты, 5–4096 rising samples, plan/timing SHA, reset, disabled hold и повторный start. Сценарий fault останавливается на первой подходящей развилке и не изменяет нормальный прогон. Базовый v1 preview без флага прежний. План наблюдений HWIR отдельно от RTL-трассы и независимых ожиданий STA/NOP. Нужен прежний CPU capture и утверждённые Host инструменты.


### T29/RW48 · FG-03/05/06/14 · live Step bus plan v1 · ReaderReady

Редактор Codex Core Verification и CLI. Ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs LiveCpuStepBusPlan.cs 9634fa486eb2888fc1630091d11965a4c9afefc4, CSharpHlsCompileService.CpuWindowCapture.cs c1dd28cd2ce760b21c88d089e3a2f5953f85004b, CpuWindowRetainCommand.cs d71bc66ba6efd83e6e09091e7dc26703b27568c2, LiveCpuStepReplay.cs de558e87af4ddffc9d512261ff6599512285597c. Штатный pipeline preview-cpu-step --step-bus-plan выдаёт cw.cpu-live-step-preview/v2 с candidate v1 и circuitweave.live-cpu-step-bus-plan/v1. Один canonical HWIR, exact native RTL base64 и SHA, EXT03 scenario, clocked-pair plan/clock/harness/driver SHA и 5–4096 rising edges. Прежний независимый normal replay сохраняется; fault план использует синтетический ответ на копии состояния и показывает reset recovery. Host/Linux потребляет план через существующий EXT03; импорт самостоятельного live Step capture отсутствует. Release CLI BuildConfirmed. Фактическое исполнение и обмен NotRun. От CPU/Host требуется ordinary request и same-attempt capture, от владельца цели — serial target, от Host/Linux — проверенные инструменты и raw observations. [Очередь](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1).

### T29/RW48 · FG-03/05/06/14 · live Step EXT03 capture v1 · Proposed

Редактор Codex Core CLI, HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff named clock, RAM replay и Live Step bus plan v1. Владение CSharpHlsCompileService.CpuWindowCapture.cs, LiveCpuStepBusPlan.cs, ClockedParityObservation.cs, CpuLiveStepInspectCommand.cs, ProductionPipelineCommand.cs, Program.cs. Штатный pipeline inspect-cpu-step-rtl принимает request, cpu-input, host-profile и rtl-capture с четырьмя внешними SHA. Host profile связывает attempt/request/capture/snapshot/expectations, HWIR/RTL, профиль сценария, plan/clock SHA, staging cwd и пути/версии/бинарники iverilog/vvp. Capture хранит raw ExternalSimulationObservation одной ветви. Core повторно строит тот же native SV и сценарий, проверяет независимый положительный replay, точные stdout/Q и четыре auditable invocations без запуска инструментов. Пределы 8 KiB Host profile, 16 MiB raw capture, 5–4096 rising, 9–8191 samples. CandidateOnly. Требуются прежний закреплённый CPU input и действительный RTL capture Host/Linux. Reader до writer.


### T29/RW48 · FG-03/05/06/14 · live Step EXT03 capture v1 · ReaderReady

Редактор Codex Core CLI, ревизия Proposed. pipeline inspect-cpu-step-rtl повторно выполняет admission request/capture и HWIR replay, восстанавливает точный план и проверяет raw наблюдение по независимому Host profile. Профиль выбирает cwd и exact path/version/SHA инструментов. Из raw stdout проверяются все port samples, из plan проверяются clock, harness и driver. Общая проверка одной ветви с FG-14 сверяет четыре tool audit fingerprints. Reader локально собран Release CLI. Вход SourceSha256 для EXT03 — точные исходные байты файла Step из binding; request SHA отдельно связывает admission. Адресный запуск NotRun. Host writer подключается после этого reader.


### T29/RW48 · FG-03/05/06/14 · live Step EXT03 capture v1 · WriterReady

Редактор Codex Core CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs CpuLiveStepInspectCommand.cs 9eeffc09e97c898e735804d8e397c9f6d8cdc7f7, CSharpHlsCompileService.LiveCpuStepRtl.cs c72bf1c98fecbc9aa8bb9e6d5380992012c25f5a, CSharpHlsCompileService.CpuWindowCapture.cs 394d1e5513b1cefafc219b33fcac6aaa11b5a1f7, ClockedParityObservation.cs f037571d726f522bc79d0c8f721e02d0dd4dc8a2, LiveCpuStepBusPlan.cs 0fd0acbaeac245d68d661d3bdcc8e499d9b79f90. На approved Linux workspace Host закрепляет step.cs и candidate.sv. CSharpHlsCompileService.CaptureLiveCpuStepRtlAsync заново проверяет request, capture, host profile и план, вызывает Icarus через approved ToolBridge, сверяет точный stdout и 4 fingerprints, возвращает до 16 MiB circuitweave.live-cpu-step-rtl-capture/v1. Host закрепляет raw SHA вне пакета. pipeline inspect-cpu-step-rtl читает эти bytes без запуска инструментов и без Linux staging files. CandidateOnly. Release CLI BuildConfirmed. Integrated требует ordinary Cpu.Step request и вход same attempt с независимыми ожиданиями CPU/Host, serial target владельца ресурсов, реальный capture Host/Linux. [Приёмка](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1).

### C593 · RW-47/T28 · FG-01…06/15 · сравнение осей CPU checkpoint v1 · Proposed

Редактор Codex Core CLI. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff named clock, RAM replay и Live Step EXT03. Владение CpuWindowInspectCommand.cs, CpuWindowCompilationAxes.cs, CpuWindowPhysicalAxes.cs, Program.cs. Штатный pipeline compare-cpu-window открывает оба прежних checkpoint по внешним pins, добавляет --change source|reference|options с --request и --baseline-request, закреплёнными request SHA из независимых checkpoint pins. Для target-clock и target-fu-budget исходные request/BIR/attempt совпадают, меняется только выбранная физическая характеристика. Ответ v3 фиксирует выбранную ось, детерминированные digests и оба набора stage keys и raw HWIR/RTL pins. Прежние target/compilation и схемы остаются доступны. CandidateOnly. Нет опубликованной частной authority. Реальное сравнение требует independently pinned baseline и повторных CPU capture/cold checkpoint.

### C593 · RW-47/T28 · FG-01…06/15 · сравнение осей CPU checkpoint v1 · ReaderReady

Редактор Codex Core CLI, ревизия Proposed. Рабочие blobs `CpuWindowInspectCommand.cs` 0b55c9a8444a16acb4cb6daa41cd02f0220b2ff8, `Program.cs` ac9098a2b23f02059a349f257f78f59dd4c111df, `CpuWindowCompilationAxes.cs` e25560987fbbbde8c2065bd552a342f89a4c1c57, `CpuWindowPhysicalAxes.cs` 1e318351402065a1a8bc083a18bc9bf9459ac64b. Core открывает оба существующих checkpoint и принимает оба ordinary request до 384 MiB каждый по уже удерживаемым SHA для compiler axes. Проверяет точные snapshot, неизменные наблюдаемые параметры цели и одинаковые эффекты. Physical axes проверяют период или non-memory capacity/issue interval, остальное сверяется по cold replay. Release CLI BuildConfirmed, CandidateOnly. Другие writer и изменения schema checkpoint не требуются. Фактический обмен NotRun. Для него CPU/Host предоставляют пары raw request/companion, независимые ожидания, checkpoint pins и custody, владелец цели предоставляет допустимые раздельные варианты. [C593](../../TEST_TODO.md#c593--rw47t28-comparison-axes-v1).
### FG-06/14 · clocked-circt-sv-v2 · Proposed

Редактор Codex Core CLI, владельцы Core Backend/ToolBridge и Core Verification. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0; рабочий diff C593, T36 и T29, clocked named clock и HWC0710 для зарезервированных имён. Файлы CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs, ClockedParityExport.cs, CirctScalarCandidateEmitter.cs, ToolInvocationFingerprint.cs. Опциональный csharp-hls produce --result-format clocked-circt-sv-v2 с теми же expected HWIR/MLIR pins и Linux firtool 1.160.0. Схема circuitweave.clocked-circt-sv-result/v2 добавляет к v1 firtoolPath и firtoolWorkingDirectory (canonical Linux, до 4096 символов каждый), firtoolVersionStdout (UTF-8, до 16384 символов); полный экспорт для parity до 8 MiB. Reader до writer повторяет два audit fingerprints для фиксированных argv, empty env, 120 s и прежних пределов stdout, связывает имя MLIR с его точным SHA. Оба SV, HWIR и MLIR по прежним pins. Приём v1 сохраняется. Холодный reader требует внешнего SHA всего экспорта, парная проверка также требует закреплённых независимых kernel ожиданий и Host/Linux. CandidateOnly. Нет фактического запуска в указанной ревизии.
### FG-06/14 · clocked-circt-sv-v2 · ReaderReady

Редактор Codex Core Verification, ревизия Proposed. ClockedParityExport.Open из prepare-clocked-parity, inspect-clocked-parity и reopen-clocked-parity опознаёт v2, требует прежние pins и canonical HWIR/native SV/MLIR, проверяет версию и два вызова по детерминированным fingerprints из закреплённых полей. Старый v1 поддерживается без расширения. ReaderReady относится к сверке исходника; итоговая сборка и фактический обмен фиксируются отдельно. От Host/Linux требуется точный независимый pin внешнего пакета и от kernel — таблица фронтов.

### FG-06/14 · clocked-circt-sv-v2 · WriterReady

Редактор Codex Core CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs CSharpHlsCompileService.cs 7c592a57b00d80330d1a70a7cf307806425745fb, CSharpHlsProduceCommand.cs 3c514b282cefb4046443a5e2feccea86d619668a, ClockedParityExport.cs 6bb26806e80e2373e1998dd74cdf38c92387fe5f, ClockedSeqCirctMlirLowerer.cs 71b33fe40706c128a6ecdd125ee4074cb2e13818, CirctScalarCandidateEmitter.cs 3fecc3c2baa78e44fa7183ad6f0ffbb4cb4c38e6, ToolInvocationFingerprint.cs 9fb3c5735f4d63d9228311bdef59f6be3d1d14b4. Штатный produce включает v2 после reader. Backend и cold reader формируют один план вызовов firtool. Writer перед возвратом проверяет сериализованный v2 тем же reader. Clocked lowering отказывает с HWC0710 при непригодных именах SV. Release CLI BuildConfirmed. Установленный в Ubuntu WSL firtool SHA подтверждён без запуска. Фактический export, независимая парная трасса и холодное открытие внешнего receipt NotRun. Для Integrated kernel предоставляет pinned packed request и независимые Q edges, Host/Linux утверждает инструменты и закрепляет exact stdout и два captures. [Очередь](../../TEST_TODO.md#fg-0614--clocked-circt-sv-v2).

### T34/RW52 · FG-00/S07 · CPU runtime receipt v1 · Proposed

Редактор Codex Core CLI, владельцы Core Orchestration/CLI (reader и локальная CandidateOnly retention), Host (receipt и независимо закреплённый контекст), HB (публикация через live lease), Studio Integration/UIv2 (будущий согласованный reader). HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, рабочие diff C593, T29, T36 и clocked export v2. Файлы CpuWindowRuntimeReceipt.cs, CpuWindowRuntimeInspect.cs, CpuWindowRuntimeEvidenceStore.cs, CompilerStageGraph.cs и Program.cs. UTF-8 PascalCase JSON глубина 16, до 16 KiB на файл, без неизвестных и повторных свойств. Receipt cw.cpu-window-runtime-receipt/v1: Schema, Scope=whole-cpu-window-runtime, AttemptId, OwnerId, CustodyId, LeaseId, DeadlineUtc, ManifestSha256, RequestSha256, SnapshotSha256, RuntimeStateSha256, StepTraceSha256, RtlCaptureSha256, RetentionReportSha256 (явный null при отсутствии), Dedicated/Shared как {Invocation,RtlSha256}. Independently pinned cw.cpu-window-runtime-context/v1: Schema, Scope, AttemptId, OwnerId, CustodyId, LeaseId, DeadlineUtc, ReceiptSha256. DeadlineUtc в UTC и строго после проверки. Owner/Custody по 1–256 символов без пробелов по краям и управляющих символов. Guid непустые, SHA lowercase hex.

Штатный pipeline inspect-cpu-runtime с парами --runtime-receipt и --runtime-context и их --sha256 требует совпадающий парный --rtl-capture. Сначала семантический replay и обе внешние RTL retirement трассы, затем сверка receipt по этому же checkpoint и независимо закреплённым исходным файлам, полям контекста и deadline. RuntimeEvidence — отдельный терминальный потомок Rtl, ключ связывает родительский manifest, точные SHA receipt/context. При --retain-runtime-evidence true локально сохраняются точные байты receipt; --runtime-evidence-manifest-sha256 вместо retain проверяет сохранённые bytes и полный граф с повторно предъявленными внешними входами. Без обоих флагов только проверка, без receipt прежние ответы v1–v3. Новый ответ v4 остаётся CandidateOnly. CLI проверяет контекст и срок, право публикации требует live HB lease и отдельного согласования Studio. Фактический комплект same-attempt CPU/capture и независимого Host receipt отсутствует.

### T34/RW52 · FG-00/S07 · CPU runtime receipt v1 · ReaderReady

Редактор Codex Core CLI. Receipt reader сверяет две пары raw bytes/SHA, scope, attempt, OwnerId/CustodyId, непустой Guid LeaseId и явный UTC deadline, manifest/request/snapshot, state/trace/парный RTL capture и оба compiler invocation/RTL SHA. При наличии сверяет также retention report. Штатный runtime инспектор использует прежний replay CPU/HWIR и обе независимые RTL retirement streams. Reader получает подготовленный Host контекст с отдельным pin, публикационные callbacks не подключены. Фактический Host input и запуск NotRun.

### T34/RW52 · FG-00/S07 · CPU runtime receipt v1 · WriterReady Core local

Редактор Codex Core Orchestration/CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs CpuWindowRuntimeReceipt.cs 1af755563d858ec8927feb56244025921084a766, CpuWindowRuntimeInspect.cs d229fba56d2bc153c5427a40dda22106cfb6778c, Program.cs d22efaec23c0df845e164f67d925bb51e0f23ed3, CpuWindowRuntimeEvidenceStore.cs 9de61c6da1f8c8e8cd92d8975f8755cb9777a164, CompilerStageGraph.cs 34b1fdba7c52e9ddbca2ce8cea994b178e6cefbd, CompilerStageStore.cs fc9fcc29e100c6c980c2f844f8cd2577038659c4. После reader штатная команда может сохранить точные receipt bytes отдельным leaf RuntimeEvidence или открыть leaf с повторно предъявленными внешними входами. Хранилище с внешними callback отклоняется. Release CLI BuildConfirmed. Фактический обмен, повтор после перезапуска и публикация NotRun. Host writer и Studio reader остаются открыты до согласованного live bundle и подтверждения Core/HB. [Очередь](../../TEST_TODO.md#t34rw52--cpu-runtime-receipt-v1).

### T31/RW50 · FG-13/14 · CPU mapped input capture v1 · Proposed

Редактор Codex Core CLI, владельцы Core ToolBridge/CLI (описание и reader), EDA/Host Linux (запуск и независимый pin capture), target (условия и PDK), Studio Integration (потребление после согласования). HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, diff T34/RW52, clocked CIRCT v2, C593, T36 и T29. Файлы ToolInvocationFingerprint.cs, CpuWindowPhysicalMapping.cs, CpuWindowPhysicalInspect.cs, Program.cs. Capture cw.cpu-window-mapping-capture/v1: строгий UTF-8 PascalCase JSON до 32 KiB, глубина 16, без неизвестных и повторных свойств. Поля Schema, AttemptId, ManifestSha256, LibertySha256, AbcExecutablePath, AbcExecutableSha256, Dedicated, Shared. На сторону CompilerInvocation, RtlSha256, PhysicalInputSha256, MappedNetlistSha256, WorkingDirectory, Audit (ToolAuditRecord без вычисляемого DeterministicDigest). Guid непустой, SHA lowercase, канонические абсолютные Linux paths. Одна ABC пара для обоих, путь для Yosys -exe только из букв ASCII, цифр, /._-. Два рабочих каталога и два audit InputSha256. Независимый владелец сверяет exact staged RTL/Liberty, ABC executable и удерживает SHA исходного JSON.

ToolAuditReplay.Sky130HdMappingInvocation строит один фиксированный Yosys план (cwd, empty env, 120 s, 8 MiB stdout chars, -Q -T -q -p, digest-labelled RTL и Liberty filenames, top cw_cpu_window, synth -noabc, dfflibmap, abc -exe, clean, write_verilog -noattr -noexpr /dev/stdout). SHA stdout равен SHA точных байтов input-netlist, который существующая CW-INT-16 цепочка потребляет в synth. Yosys executable/path сверяется с тем же proposed pin утверждённого профиля. Указанный ABC SHA удерживает внешний наблюдатель. Штатный pipeline inspect-cpu-physical с опциональной парой --mapping-capture/--mapping-capture-sha256 требует полный C609 report pair. Ответ cw.cpu-window-physical-inspection/v2, ReportOnly, PinnedMappingCaptureMatched, signoff и qualification прежние. Ветки без capture сохраняют v1. Нет исполнения EDA из inspector. Missing input: сопоставимые Sky130HD TT 1.8V/25C PDK/SDC, наблюдения Yosys/ABC и обе CW-INT-16 captures одной попытки, разрешение Linux tools и custody Host. План, импорт и независимые измерения имеют разные статусы.

### T31/RW50 · FG-13/14 · CPU mapped input capture v1 · ReaderReady

Редактор Codex Core CLI. Ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs CpuWindowPhysicalMapping.cs 05b264835addcb03b9171ec328011def30984f3e, CpuWindowPhysicalInspect.cs acd66b0c1a9b7ea5a702e4f83d4ae9127c83fdf9, Program.cs fe9851863a2968c29126372d42950bc6fd02127d, ToolInvocationFingerprint.cs fe184d981d816e1635bbe64dfa9eb9f1e90a9c32. PhysicalInputSha256 связывает raw bytes всего соответствующего C609 JSON; MappedNetlistSha256 связывает exact input-netlist bytes и synth consumption. Reader принимает capture только после полного ReportOnly сравнения обеих цепей и сверяет фиксированный Yosys audit по тому же профилю. Публичный Sky130HdMappingInvocation описывает вызов для Host/EDA. Release CLI BuildConfirmed, внешнее исполнение NotRun. Host/EDA writer требует отдельной утверждённой среды, исходных файлов, PDK, Yosys/ABC pins и отчётов. [Очередь](../../TEST_TODO.md#t31rw50--cpu-mapped-input-capture-v1).

### FG-08/09 · dual elastic workers v1 · Proposed

Редактор Codex Core Orchestration/CLI. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff T31/T34/C593/clocked export. Владение DualElasticWorkers.cs, CSharpHlsCompileService.Elastic.cs и CSharpHlsCompileService.cs. Новый opt-in csharp-hls produce --result-format elastic-dual-v1 использует существующий fixed pipeline из одного Roslyn request и pinned schedule, --elastic-module именует wrapper, --elastic-stages 0…16. Два экземпляра одинакового elastic worker, независимые входы/ready и внутренняя регистровая занятость, общий зарегистрированный выход ready/valid и worker tag, round-robin при двух готовых worker, выбор меняется только при принятии результата в выходной слот. Common rising clock, synchronous active-high reset; reset flush обоих workers и слота. Stall удерживает весь выходной tuple/tag. Неподдержанные интерфейсы дают отказ. Отчёт CandidateOnly содержит exact core SV, worker SV, top SV и SHA, ordered ports и source/schedule pins. Профиль не выдаёт общий behavioral multi-root или CDC; внешние kernel expectations и EXT03 нужны от владельцев kernel/Host. Не меняет прежние elastic-v1/v2.

### FG-08/09 · dual elastic workers v1 · WriterReady Core local

Редактор Codex Core Orchestration/CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs DualElasticWorkers.cs 1a900c71c7d6fae0dc7129098e6ea7d857cf2097, CSharpHlsCompileService.Elastic.cs 62d3b66aa4c73b28b13d006d57300b2c7cce0744, CSharpHlsCompileService.cs 5e83e5668b66472f28b0a25953da6da4a8b3925a, CSharpHlsProduceCommand.cs b7f58acb0a99a186d62da84e0e3b0b735046a3e3. Локальный emitter через штатный fixed kernel, новый result-format CandidateOnly, exact core/worker/top SV, sidecar и ports. Release CLI BuildConfirmed. Внешний reader/trace receipt ещё не согласованы; фактическое исполнение NotRun. Для интеграции kernel даёт pinned source и независимые tuple expectations; target — schedule; Host/Linux — captures обеих ветвей и общего арбитра. [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-workers-v1).

### FG-08/09 · dual elastic replay v1 · Proposed

Редактор Codex Core Orchestration/CLI. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, diff dual elastic emitter, T31/RW50 и предыдущие пакеты. Файлы DualElasticTransferReplay.cs, CSharpHlsCompileService.DualElasticReplay.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs. Дополнительные пары --dual-elastic-export, --dual-elastic-expectations, --dual-elastic-trace и соответствующие --…-sha256 в прежнем elastic-dual-v1. Все три обязательны вместе. Export до существующего producer лимита, expectations/trace до 16 MiB каждый, camelCase UTF-8 depth 32, no duplicates/unknown. Fresh admission той же request/schedule, re-emission exact core/worker/top/sidecar. Сопоставление прежнего export разрешает различаться только invocation и зависимым от invocation sidecar pin (полностью пересчитывается с прежним Invocation). Остальные поля и bytes точны.

Expectations: schema cw.dual-elastic-expectations/v1, invocation, exportSha256, topSha256, workers [{acceptedInputs,expectedOutputs},...] ровно 2, tuple {fields:[MSB-first binary strings]} в порядке портов worker. Trace: schema cw.dual-elastic-trace/v1, invocation, exportSha256, topSha256, expectationsSha256, edges [{reset,workers:[{inValid,inReady,input},...],outValid,outReady,outWorker,output}]. 1…65536 pre-rising rows начиная с reset; outWorker 0/1 при outValid, иначе null, output/input null когда соответствующий valid false или при reset. Replay моделирует отдельно оба globally-stalled core, 0…16 elastic output slots, общий зарегистрированный RR slot. Проверяет ready/valid/tag, порядок и значения каждого потока, удержание входа, reset drop, полный drain; результат cw.dual-elastic-inspection/v1 CandidateOnly. Нет нового RTL execution, Host и kernel поставляют независимо закреплённые наблюдения и expectations; publication/qualification NotRun.

### FG-08/09 · dual elastic replay v1 · ReaderReady

Редактор Codex Core Orchestration/CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs DualElasticTransferReplay.cs dafc777dbeba28c05bd80e71e7aa12cf9647300f, FixedPipelineElastic.cs bc52af0ab0c73e563f71c839b170ba7c3f50369a (narrow MatchesCheckpoint), CSharpHlsCompileService.DualElasticReplay.cs bffdc0010b22e0d56fea1c9c51424bb95c5a08ee, CSharpHlsCompileService.Elastic.cs 4707711319eab2d27da1e9c2d884e64db95d6d52, CSharpHlsCompileService.cs 9c091358e8874137f4a91c202787472f0abe1a81, CSharpHlsProduceCommand.cs 261c4d1f52b68e1ba6bb57409f4dcd529d97052b. Независимые raw export/expectations/trace pins; после fresh admission сравниваются exact artefacts и sidecar первоначального invocation, считаются отдельные accepted/retired/dropped для двух workers, ContendedGrants, SharedStallEdges, ResetEdges. CandidateOnly. Release CLI BuildConfirmed, реальный захват и холодное исполнение NotRun. Владелец Host/Linux выдаёт trace из exact трёх SV, владелец kernel — independently computed tuples. [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-replay-v1).

### FG-08/09/14 · dual elastic EXT03 v1 · Proposed

Редактор Codex Core Verification/CLI. HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, diff dual elastic replay и предыдущие пакеты. Файлы ExternalSimulationModels.cs, IcarusVectorSimulationProvider.cs, CSharpHlsCompileService.DualElasticExt03.cs, CSharpHlsCompileService.DualElasticReplay.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs. EXT03 opt-in ClockedPair.PreEdgeHandshake=true, отдельный digest domain clocked-handshake-plan-v1, clock text cw-clocked-handshake/v1. Сохраняет прежние bounds: 5…4096 rising, 9…8191 samples, до 64 ports, 17 outputs и 256 output bits; прежние clocked pair требуют hold всех low outputs. Handshake low может отличаться от предыдущего high, nonclock inputs остаются стабильными low/high. Raw outputs без масок. Первый sample reset high, далее low/high; первые pre-reset значения не наблюдаются.

Штатный dual replay с дополнительными --dual-elastic-vectors и SHA (до 16 MiB) принимает cw.dual-elastic-vectors/v1 {schema,traceSha256,vectors} с точными flat hex inputs/expectedOutputs. Low samples и первый reset inputs связываются с independently pinned pre-edge trace, включая оба ready, valid/tag/payload когда valid, без игнорирования raw invalid output bits в simulator. High full output words задаёт независимый владелец kernel. Новый ответ cw.dual-elastic-ext03-plan/v1 содержит original invocation, всех pins, combined exact core+worker+top RTL bytes SHA, plan/clock/harness/driver digests и canonical plan. Опциональные --dual-elastic-host и --dual-elastic-capture с SHA добавляют холодный импорт одной EXT03 observation: Host profile cw.dual-elastic-ext03-host/v1 связывает plan/clock/RTL/vectors SHA, canonical Linux workspace, iverilog/vvp paths и tool pins. Capture до 32 MiB, profile 16 KiB, строгий camelCase JSON. Reader проверяет provider raw stdout, exact tool invocations и all vectors. Отчёт CandidateOnly, независимая authority и фактический запуск остаются NotRun. Host/Linux владеет staging exact combined RTL и vectors file, approved tools и capture; kernel даёт independent vectors.

### FG-08/09/14 · dual elastic EXT03 v1 · ReaderReady

Редактор Codex Core Verification/CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0. Рабочие blobs ExternalSimulationModels.cs c763c9c1b5341824ba49a80ef3d697a6bdef8bd0, IcarusVectorSimulationProvider.cs f7f155b269d4365d67a0d116fb14d7985cf8c662, CSharpHlsCompileService.DualElasticExt03.cs 6bb11aa2a7c0eabebd2aeca7e39e930d2a1e40d7, CSharpHlsCompileService.DualElasticReplay.cs ad3a94072aab004ce938fc25141fb09dcecfcdce, CSharpHlsCompileService.cs 6c09cd87a66ec7ac314da7c2b590479ce2af3cd9, CSharpHlsProduceCommand.cs 2685176fa14d7731e169ea3c902c89205c57f313. Reader проверяет exact joined RTL и независимые vectors вместе с dual replay. Фактический лимит vectors file 8 MiB из provider, combined RTL также 8 MiB. Компактный plan содержит ports/clock text/digests, canonical plan повторно выводится из этих полей и independently pinned vectors; это удерживает producer response до 512 KiB. PreEdgeSamples отдельно от первого reset high. ReplaySingle проверяет raw stdout и четыре tool audits в том же профиле. Release CLI BuildConfirmed (полная затронутая сборка 3874 warnings, затем incremental 0). Host/Linux передаёт actual vectors/candidate staging и capture через существующий IcarusVectorSimulationProvider. Writer фактических observations внешний, NotRun. [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-v1).

### FG-08/09/14 · dual elastic EXT03 v1 · Host writer Proposed

Редактор Codex Core CLI/Verification, HEAD 7c04aa9e377b3e36194546488525775f5fb3db84 tree 442945423cfa29badaf68cb0d1b3161f425a2ed0, локальный diff dual replay и EXT03 ReaderReady. Файлы CSharpHlsCompileService.DualElasticExt03.cs и CSharpHlsCompileService.DualElasticCapture.cs. Публичный CaptureDualElasticRtlAsync(planPath,planSha256,vectorsPath,vectorsSha256,hostProfilePath,hostProfileSha256,approvedBridge,token) принимает уже утверждённые raw plan response до 512 KiB, vectors до 8 MiB и host profile до 16 KiB, проверяет schema/pins, exact joined RTL bytes, порты/clock/plan/harness/driver digests, sample counts и tool pins. Использует общий с cold reader builder ExternalSimulationRequest. Linux-only, caller stages exact vectors.json/candidate.sv в утверждённом cwd, provider хеширует до/после запуска. Через approved IHardwareToolBridge запускает только существующий IcarusVectorSimulationProvider. Возвращает strict camelCase raw ExternalSimulationObservation до 32 MiB после того же ReplaySingle; Host отдельно удерживает raw SHA, старый reader принимает неизменённый capture. Не выдаёт authority. Фактический independent plan/vector и Host profile, custody, approved tools и захват отсутствуют.

### FG-08/09/14 · dual elastic EXT03 v1 · Host writer WriterReady

Редактор Codex Core CLI, ревизия Proposed 7c04aa9e377b3e36194546488525775f5fb3db84. Во время работы checkout обновился внешним commit 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, содержащим предыдущий рабочий пакет. Финальные рабочие blobs CSharpHlsCompileService.DualElasticCapture.cs e8f6c251f236b1af7e0424ff87bc2fdeedd8aedc, CSharpHlsCompileService.DualElasticExt03.cs d8de3d48bf9afe62d6ee0a67b78d5e8ec8979aec. CaptureDualElasticRtlAsync проверяет pinned plan/vectors/profile и exact заранее staged bytes (без записи), общий с reader builder, provider через approved bridge и ReplaySingle. Возвращает raw ExternalSimulationObservation <=32 MiB, внешний pin удерживает Host. Release CLI BuildConfirmed. Фактический запуск, custody и холодный обмен NotRun. [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-host-writer).

### FG-10/T06 · fixed-point multiply floor-wrap v1 · Proposed

Редактор Codex Core Numeric/Orchestration и CLI. HEAD 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальный diff dual EXT03 Host writer. Файлы FixedPointMultiplyProfile.cs, CSharpHlsCompileService.FixedPoint.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs. Штатный csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-floor-wrap|unsigned16-floor-wrap --fixed-point-fraction F --architecture fixed --schedule <json> --schedule-sha256 <pin> --stop-after rtl --clocked-rtl CandidateOnly. Один exact Roslyn source root, 2 аргумента short либо ushort и такой же результат. BIR: два SignExtend:int(short) либо ZeroExtend:uint(ushort), Multiply:int/uint, ShiftRight на точный int constant F, Convert.Truncate к исходному 16-bit. signed F 1…15, unsigned F 1…16. Floor для отрицательных (arith shift), точный 32-bit product; wrap low16 на выходе. Неявный scale или иной rounding, saturate, checked fault, иной graph/constant, не подтверждённый FU отклоняются. Source projection и physical binding report проверяются через существующие HWIR/FixedPipelinePlan; все пять логических операций связаны с checked issue, FU resource, width, latency/occupancy/II. Отчёт cw.fixed-point-mul-result/v1 CandidateOnly содержит exact HWIR/SV и hashes, source/BIR/profile/schedule pins и physical report. Старые форматы без флагов сохраняются. Независимые kernel/target владельцы должны предъявить ordinary request и schedule, bit-exact Q vectors; P00 MultiplyWord не является Q-profile. Внешнее исполнение NotRun.

### FG-10/T06 · fixed-point multiply floor-wrap v1 · WriterReady Core local

Редактор Codex Core Numeric/CLI, ревизия Proposed 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52. Рабочие blobs FixedPointMultiplyProfile.cs 8d5a96a8132e4755eb1cbd69b1f2b59e73208978, CSharpHlsCompileService.FixedPoint.cs 7d97bea37ed1d7a73622064a99205e6217a90d04, CSharpHlsCompileService.cs f81393d219b92259d890875ef27641281b7f9443, CSharpHlsProduceCommand.cs 75cad6b90af7bc075f26e2224f6a199d4d64a285. Штатный fixed profile через exact Roslyn/BIR admission, source HWIR, normal schedule certificate и checked physical binding/HWIR. Результат с exact bytes и explicit scale, rounding Floor и overflow Wrap, CandidateOnly. Release CLI BuildConfirmed. Владелец kernel должен предоставить exact short/ushort Q source request и независимый numeric oracle, target owner — pinned Timing/Resources для двух widen, mul, shift, truncate, Host — external observations. Fixed-point saturation, standalone replay и DSP measurement открыты. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-mul-v1).

### FG-10/T06 · fixed-point HWIR replay v1 · Proposed

Редактор Codex Core Verification/CLI. HEAD 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальный diff fixed-point profile и dual Host writer. Файлы FixedPointPipelineReplay.cs, CSharpHlsCompileService.FixedPoint.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs. Дополнительная пара --fixed-point-vectors <absolute-json> --fixed-point-vectors-sha256 <pin> в fixed-point-mul-v1. JSON cw.fixed-point-vectors/v1 строгий camelCase до 16 MiB, глубина 16, поля schema, requestSha256,snapshotSha256,scheduleInputSha256,profileSha256,hwirSha256,rtlSha256,rows. До 65536 post-rising rows {reset,enable,inValid,left,right,expectedValid,expectedResult}; left/right/result — ushort bit patterns 0…65535 для обоих профилей; первая строка reset. Независимый владелец kernel закрепляет full outputs на каждом фронте, включая invalid и stall. Fresh admission, exact HWIR/SV pins, выполненный физический report перед replay. Verification открывает canonical validated fixed HWIR и вычисляет actual scalar ops через HwScalarReferenceEvaluator, старые значения всех регистров, симметричный commit, reset priority, independent valid chain/latency; математическая Q floor-wrap проверка для valid result, independent expected words для всех rows. Full drain, counters accepted/retired/dropped/reset/stall; bounded node×edge evaluation. Результат cw.fixed-point-inspection/v1 CandidateOnly, отдельный HWIR replay, внешние RTL/qualification NotRun. Владелец kernel предоставляет independent vectors и source, target — pinned schedule, Host — external observations.

### FG-10/T06 · fixed-point HWIR replay v1 · ReaderReady

Редактор Codex Core Verification/CLI. HEAD 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальный fixed-point профиль и dual Host writer. Рабочие blobs FixedPointPipelineReplay.cs 697947243594f1242a2b26ed3d0e4e05e5ac867c, CSharpHlsCompileService.FixedPoint.cs b27b0ea09a768f6268255ea5dd754ee1ecddefb3, CSharpHlsCompileService.cs 6a30429a1442c05b5a2e5e93bd95c439208dbd60, CSharpHlsProduceCommand.cs f780dffb61d13cf42b2a20b4038d413e369458e6. Штатный fixed-point-mul-v1 заново проверяет исходник и расписание, связывает external vectors с request/snapshot/schedule/profile и точными HWIR/RTL, проверяет actual post-edge HWIR words и независимо вычисленную floor-wrap арифметику valid транзакций. Лимит replay 16 777 216 node×edge. Release CLI BuildConfirmed. Фактический playback, Host RTL и квалификация NotRun. Владелец kernel должен закрепить независимые post-edge vectors, владелец цели — schedule. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-hwir-replay-v1).

### FG-12/T29 · live Step late high response · Proposed

Редактор Codex Core Verification/CLI. HEAD 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальные пакеты dual EXT03 и FG-10. Файлы LiveCpuStepReplay.cs, LiveCpuStepBusPlan.cs, CpuLiveStepInspectCommand.cs, CpuWindowRetainCommand.cs, Program.cs. Новый профиль late-high-response в существующих v1 plan/host/capture. Preview и reader используют тот же STA/NOP admission. На certified high operand response в первом STA подать response_valid=0, затем точный байт памяти на следующем enabled фронте с start=1. Проверяются disabled hold, sticky fault без store/retirement, reset recovery и повторный fetch. Формат, лимиты, pins и прежние profiles сохраняются. Штатные пути preview-cpu-step --step-bus-plan late-high-response и inspect-cpu-step-rtl с pinned host profile. CPU/target дают независимый STA/NOP capture и serial target, Host/Linux даёт EXT03 capture. CandidateOnly.

### FG-12/T29 · live Step late high response · ReaderReady → WriterReady Core local

Редактор Codex Core Verification/CLI. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52. Рабочие blobs LiveCpuStepReplay.cs 00608f3124a77b837d1314a5e9799b291a6146f1, LiveCpuStepBusPlan.cs 5d5db051c2db4acab48b060fdf80bcc92ab8dfb7, CpuLiveStepInspectCommand.cs 2c993ce8d7e3e26dc8655b7f23cc22677d4dc5d7, CpuWindowRetainCommand.cs 7b3f10dcc38e8d9420ce5dcdc83dee6e5f861165, Program.cs 50bf36fdd04ca74b87772f4f3cb4add3b50dc13b. Общий profile guard, холодный importer и Host capture принимают профиль по прежнему контракту. Replay привязывает пропуск к highSlot+read latency и предъявляет фактический байт memory[PC+2] со start на следующем enabled фронте. Release CLI BuildConfirmed. Реальный EXT03 и холодный обмен NotRun. [Очередь](../../TEST_TODO.md#fg-12t29--late-high-response).

### FG-12/T29 · live Step post-store response · Proposed

Редактор Codex Core Verification/CLI. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальные изменения FG-10, dual EXT03 и late-high-response. Файлы LiveCpuStepReplay.cs, Program.cs. Новый post-store-response в существующих plan/host/capture v1. На первом STA после фактического принятия записи и до retirement предъявить повторный точный старший байт с response_valid=1 на каждом фронте, включая stall и retirement. Сравнить переход с чистым входом и независимо закреплённые retirement/image для всей последовательности. Прежние схемы и лимиты. Штатные preview-cpu-step --step-bus-plan post-store-response и inspect-cpu-step-rtl. CPU/target дают STA/NOP expectation и serial target; Host/Linux — захват. CandidateOnly.

### FG-12/T29 · live Step post-store response · ReaderReady → WriterReady Core local

Редактор Codex Core Verification/CLI. Ревизия Proposed 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, blobs LiveCpuStepReplay.cs 637d175b46782baf6fd4dcab35ac1c5f95fd415d, Program.cs 3b3aeb0d11949d1abebd48eb930c487bda77d680. Общий профиль подключён к preview, Host capture и cold reader. Replay подтверждает отсутствие outstanding request после единственной записи STA и сравнивает каждый enabled переход с чистым входом при повторе байта. Disabled hold и итоговая независимая сверка всей последовательности сохранены. Release CLI BuildConfirmed. CPU/target/Host inputs и внешнее исполнение NotRun. [Очередь](../../TEST_TODO.md#fg-12t29--post-store-response).

### FG-15 · immediate static delegate v1 · Core source scope

Редактор Codex Core Roslyn. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальные изменения FG-10/12 и dual EXT03. Штатный scalar Behavioral BIR и fixed schedule. Поддержать непосредственный Invoke свежесозданного delegate из статической method group с точным совпадением параметров и результата, без receiver, capture или escape, цель в той же Compilation с прежними pins и лимитами helper closure. Roslyn admission и lowering используют общий resolver. Wire schema и межпроектный профиль не меняются. Родственные поля, локальные delegate, несколько целей, варианты сигнатур, project graph и recursive calls сохраняют отказ. Внешнее выполнение NotRun.

### FG-15 · immediate static delegate v1 · SourceReviewed

Редактор Codex Core Roslyn. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, blobs ImmediateStaticDelegate.cs d239ae79e760667a29bb55d3e5273599004a3c4a, BehavioralScalarExpressionLowerer.cs 411e9e9e4d040cb0808757c44a2da75c2388fb8e, OwnedScalarExpressions.cs 66f87eb74579cf7657b9869b92d418cf9f483719, RoslynAdmission.cs 24953e4993882e9250b621402a8fa801f8901730, RoslynOwnedBodyClosureAnalyzer.cs 1830c7e9739e23776dea5882061b5cd3eb74c6fc, RoslynScalarEffectPreflight.cs abdd9705cc1ec2cb7c6c64739594b1185b5bc4d9. Точная цель включается в same-compilation source closure, effect preflight сверяет аргументы, lowering расширяет существующий typed helper. Release CLI BuildConfirmed. Выполнение NotRun, внешний формат сохранён. [Очередь](../../TEST_TODO.md#fg-15--immediate-static-delegate-v1).

### FG-16 · fresh bounded zero-array v1 · Core source scope

Редактор Codex Core Roslyn. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальные изменения FG-15, FG-12 и fixed-point. Штатный scalar Behavioral BIR принимает свежий одномерный zero-filled scalar array с динамической длиной int, доказанной в диапазоне 1…256, только в выражении Length или непосредственного чтения с index в диапазоне [0,min length). Длина и индекс остаются в исходном порядке типизированных вычислений. Явная запись, escape и свободно адресуемая куча остаются вне этого профиля. Wire schema не меняется. Файлы OwnedConstantLookup.FreshBoundedArray.cs, BehavioralScalarExpressionLowerer.cs, RoslynScalarEffectPreflight.cs. Адресный запуск отложен в TEST_TODO по AGENTS.md.

### FG-16 · fresh bounded zero-array v1 · SourceReviewed

Редактор Codex Core Roslyn. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, blobs OwnedConstantLookup.FreshBoundedArray.cs 1db605209878a1b0ad7d4fb25c9c473f50323439, BehavioralScalarExpressionLowerer.cs b68d7e5b1eb8d5b0ad3fb4ada24cb3e46d4386be, RoslynScalarEffectPreflight.cs 96a689a7ac911bb800328d79d47498c12e0cd0f4. Общая range proof для preflight и scalar BIR; динамическая длина int 1…256 в немедленном Length или zero read, индекс меньше минимальной длины. Release CLI BuildConfirmed. Выполнение NotRun. Для allocator всё ещё нужны identity/lifetime, free/allocate transitions и отказ на exhaustion до эффектов. [Очередь](../../TEST_TODO.md#fg-16--fresh-bounded-zero-array-v1).

### FG-16 · owned local bounded zero-array v1 · Core source scope

Редактор Codex Core Roslyn. Core 45d36695e7a60a21cddc70fcceed049f9341fba2 tree 260f92c95b9f60841de47d36e319b31cd0849b52, локальные изменения FG-15/16, FG-12 и fixed-point. Расширить предыдущий fresh profile на одно точное объявление локального массива без escape, alias, reassignment, записи и передачи ref. Динамическая длина int 1…256 захватывается при объявлении в typed SSA; последующие Length читают этот SSA, чтение проверяет индекс ниже минимальной длины. Через CFG join проходит только идентичная dominating декларация без array phi. Файлы OwnedConstantLookup.Shape.cs, OwnedConstantLookup.FreshBoundedArray.cs, RoslynScalarEffectPreflight.cs, BehavioralScalarExpressionLowerer.cs, RoslynBehavioralScalarControlFlowBuilder.cs. Штатный scalar Behavioral BIR и HWIR. Wire schema unchanged. Stateful allocate/free и exhaustion остаются открытыми.

### FG-16 · owned local bounded zero-array v1 · SourceReviewed

Редактор Codex Core Roslyn. В ходе работы checkout перешёл на 9655d885af884790d828e2667dd20344f0c71b51 tree 318a27ca1183ae6e21a91417ccf1ecccda2006de, содержащий базовую CFG интеграцию. Локальные blobs OwnedConstantLookup.Shape.cs 35f479f7d927672bb3b8eb7b93e4512b54b0b6a8 и BehavioralScalarExpressionLowerer.cs afd629eba15b31f2e4516c2cfe364fb7f0117abd. Линейный source path также захватывает extent в DeclareLocal, включая исходные выражения, направляемые через RequiresSourceSwitch. Scope forks сохраняют предыдущие bindings; CFG join сравнивает точный extent SSA. Release CLI BuildConfirmed командой dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 2120 предупреждений, 0 ошибок. Фактический playback/RTL NotRun. Владелец kernel предоставляет pinned source и oracle, target — schedule. CLR allocation failure, stateful allocate/free и exhaustion остаются открытыми. [Очередь](../../TEST_TODO.md#fg-16--owned-local-bounded-zero-array-v1).

### FG-06/14 · clocked ROM lowering · Proposed

Редактор Codex Core Backend. Core HEAD `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de`. В рабочем дереве отдельно идут FG-16 и его документация. Область Backend `ClockedSeqCirctMlirLowerer.cs` (`71b33fe40706c128a6ecdd125ee4074cb2e13818`), повторно используется `RomHwirExpansion.cs` (`93543c7ab7a47eabb9c77dff048dcf9999356ff9`). Штатный вход `csharp-hls produce --result-format clocked-mlir-v1`, экспорт `clocked-circt-sv-v2` с HWIR/MLIR pins и прежним firtool. Схемы и flags сохраняются. ROM разворачивается после валидации canonical HWIR в пределах общего лимита 512 узлов. Переполнение бюджета возвращает HWC0710. Последний потребитель `ClockedParityExport.Open` пересчитывает MLIR тем же lowerer. Для внешней проверки владелец kernel предоставляет pinned packed request/companion и ожидаемые Q edges с таблицей, Host/Linux предоставляет парный capture из exact SV.

Фактическая передача Core. ReaderReady и WriterReady на blob `2881234358c178c3953f0c169a4f0f479fea9fa5`. Cold reader и producer используют одно развёртывание канонически проверенного ROM для MLIR. Canonical HWIR с ROM используется для прежних pins и native SV. Release CLI BuildConfirmed. Реальный export, фактическое холодное открытие и обмен Host/Linux остаются NotRun. [Запуск и входы](../../TEST_TODO.md#fg-0614--clocked-packed-rom).

### FG-06/14 · идентичность clocked export v1/v2 · Proposed

Редактор Codex Core CLI. Core HEAD `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de`. Сохраняется рабочий diff FG-16 и clocked ROM. Область `ClockedParityExport.cs` blob `6bb26806e80e2373e1998dd74cdf38c92387fe5f` и `ClockedParityCommand.cs` blob `9c4bbac53c683d5515d4f1ea18940e3415a203c8`. Схемы v1/v2, flags, предел 8 MiB и pins артефактов сохраняются. Общий reader требует равенства двух пар SHA запроса и snapshot, которые штатный produce заполняет из одной попытки. Потребители prepare/inspect/reopen-clocked-parity и writer v2 проверяют один контракт. Для внешней проверки нужны точный экспорт под внешним SHA от Host/Linux и независимый oracle владельца kernel.

ReaderReady. Общий reader требует совпадения пар SHA до декодирования артефактов. В производственном v1 и v2 обе пары происходят из аргументов одного `HardwareCompiler`. WriterReady для самопроверки v2 через существующий вызов общего reader. Release CLI BuildConfirmed на blobs `4122650b0163d2fab937ee23e8c8e64ab549b89a` и `b95b87f9eba9c6feedf72f7025ba36e7fcbdf2f2`. Независимый обмен и cold-open после перезапуска NotRun. [Очередь](../../TEST_TODO.md#fg-0614--clocked-export-identity).

### FG-06/14 · форма clocked CIRCT SV v1/v2 · Proposed

Редактор Codex Core Backend/CLI. Core HEAD `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de`. Рабочий diff включает clocked ROM, пары SHA запроса/снимка и FG-16. Область `CirctScalarCandidateEmitter.cs` blob `3fecc3c2baa78e44fa7183ad6f0ffbb4cb4c38e6`, `ClockedParityExport.cs` blob `4122650b0163d2fab937ee23e8c8e64ab549b89a`. Схемы v1/v2, flags, SHA и лимиты вывода сохраняются. Один Core predicate закрепляет прежнюю проверку формы stdout clocked firtool и применяется тем же reader в prepare/inspect/reopen-clocked-parity и SDK CompareClockedParityAsync. Scalar CIRCT сохраняет собственные условия допуска. Фактический обмен ждёт закреплённый packed request и независимые фронты от владельца kernel, exact stdout и два закреплённых захвата от Host/Linux.

ReaderReady и WriterReady на blobs `ClockedParityExport.cs` `9891e2e99be982252931249003fc0a64821158aa` и `CirctScalarCandidateEmitter.cs` `d34e447425b4659cb28df2543821e54f225ae031`. Общая проверка формы требует один заголовок с именем HWIR и соответствующее окончание после заголовка; отклоняет лишний токен module, NUL и U+FFFD. При отказе writer сохраняет HWC0707 и счётчики заголовков и окончаний. Release CLI BuildConfirmed. Внешний экспорт, cold-open и парное наблюдение остаются NotRun. [Очередь](../../TEST_TODO.md#fg-0614--clocked-sv-output-shape).

### FG-10/T06 · signed16-toward-zero-wrap · Proposed

Редактор Codex Core Numeric/FU. HEAD `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de`. Сохраняются локальные FG-16 и FG-06/14. Владельцы участков Core Orchestration `FixedPointMultiplyProfile.cs`, Core Verification `FixedPointPipelineReplay.cs`, Core CLI `CSharpHlsCompileService{,.FixedPoint}.cs` и `CSharpHlsProduceCommand.cs`. Новый профиль в штатном `fixed-point-mul-v1` принимает два Int16, точный Int32 product, знаковое деление на положительную степень 2 от 2 до 32768, unchecked Int16 wrap. Typed BIR и physical HWIR обязаны содержать коррекцию знака до арифметического сдвига. Схемы результата и векторов v1, SHA и лимиты существующего reader сохраняются. Результат указывает режим TowardZero. Replay использует независимое знаковое деление. Для исполнения требуются закреплённый kernel request и ожидания от владельца kernel, pinned schedule/target от владельца цели и Host/Linux RTL-наблюдения.

ReaderReady для pinned vectors replay. WriterReady для `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-toward-zero-wrap`. Рабочие blobs `FixedPointMultiplyProfiles.cs` `b983410fa037f0f64f73b28df6f2e655a5787220`, `FixedPointMultiplyProfile.cs` `801ca54581919a46a91f95a2ce18789eed732a99`, `FixedPointPipelineReplay.cs` `add273acb705cf242f4ae74ae74dc1d5ed593dd2`, `CSharpHlsCompileService.FixedPoint.cs` `575ef34d78e1c37292f68f0abccabbff63b8ca83`, `CSharpHlsCompileService.cs` `e91296f4b7c389211910231b7a06a2c31f28c68a`, `CSharpHlsProduceCommand.cs` `3ef03aa61955dac75d1fc8bcdacd4f69d39fd9db`. Release CLI BuildConfirmed. Реальный обмен и исполнение NotRun. [Очередь](../../TEST_TODO.md#fg-10t06--signed16-toward-zero-wrap).

### FG-16/T19 · запросы формы bounded zero array · Proposed

Редактор Codex Core Roslyn. HEAD `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de`. Сохраняются локальные FG-06/14, FG-10 и FG-16, в том числе захват extent в `BehavioralScalarExpressionLowerer.cs` и анализ использования в `OwnedConstantLookup.Shape.cs`. Область Core Roslyn — preflight, exact System.Array shape queries и scalar lowering. Штатный вход scalar `csharp-hls produce` с существующей схемой typed BIR. Для свежего или точно связанного local SZ массива с доказанным Int32 extent 1..256 принимаются Length, Rank, GetLength(0), GetLowerBound(0), GetUpperBound(0). Длина вычисляется один раз при создании, rank/lower — константы, upper — extent − 1. Неявные receiver conversions, непостоянная или ненулевая ось, ref/escape и запись остаются вне допуска. Новые форматы и flags отсутствуют. Для исполнения нужны закреплённые scalar request, schedule/target и внешние наблюдения от владельцев kernel, target и Host.


### C593 · RW-47/T28 · изоляция режима расписания · Proposed

Редактор Codex Core CLI. HEAD `9655d885af884790d828e2667dd20344f0c71b51`, tree `318a27ca1183ae6e21a91417ccf1ecccda2006de`. Рабочий diff включает FG-06/14, FG-10 и FG-16. Область `CpuWindowPhysicalAxes.cs`, штатный вызов `pipeline compare-cpu-window --change source|reference|options`. Cold reader сверяет общую цель всех STA-кадров и восстанавливает каждый его Step/STA календарь из закреплённых параметров. В сравнении compiler axes дополнительно закрепляются режим, зависимости и назначения первого календаря в каждой схеме. Прежняя схема отчёта, keys, pins и пределы сохраняются. Открытый вход — исходные CPU request и сравнимые cold checkpoint пары от Core Verification и владельцев CPU/target.


### FG-16/T19 · запросы формы bounded zero array · SourceReviewed

Редактор Codex Core Roslyn. Линейный `SubstitutionBody` использует проверку точной декларации и отсутствия escape перед допуском bounded arrays, CFG сохраняет тот же extent SSA. Общий recognizer вызывается из closure inventory, preflight и lowering. Рабочие blobs `OwnedConstantLookup.FreshBoundedArray.cs` `322c9cfda9d71e54eda3b074034bfbbbb4958e3f`, `OwnedConstantLookup.Shape.cs` `7ee04bf70d28d825d3796eadd3ae05856a497547`, `OwnedConstantLookup.cs` `10decc6d9c363120ede2ee7234c3a5c6f191560c`, `OwnedScalarExpressions.cs` `a877cb221aa1d76526e6ed72071f32d9ec234710`, `RoslynAdmission.cs` `d0b451d0e7d9905435ad39d6b66e2a3d58271aee`, `RoslynIndependentBindingSourceVerifier.cs` `adbb9d03e8b50f325241066373d6f7c82e7fe0e1`, `BehavioralScalarExpressionLowerer.cs` `bf0e1dec6c8550a86a2f3cbf9203b9d5a532a3e7`, `RoslynScalarEffectPreflight.cs` `b4771415d49d8fd0b18dff69ac475f6ad4b44802`. Release CLI BuildConfirmed 6321 предупреждение, 0 ошибок. Фактический playback/RTL NotRun. [Очередь](../../TEST_TODO.md#fg-16--bounded-zero-array-shape-queries).

### C593 · RW-47/T28 · изоляция режима расписания · SourceReviewed

Редактор Codex Core CLI. Рабочий blob `CpuWindowPhysicalAxes.cs` `67f281247cdeadc03820aa5e05ffdc82a7d30f55`. Compiler-axis сравнение дополнительно проверяет зависимости и назначения первого календаря в dedicated/shared, после общего target сравнения и уже выполненного cold-open. При смене режима возвращает FG-CPU-WINDOW-TARGET. Release CLI BuildConfirmed 6321 предупреждение, 0 ошибок. Адресные проверки NotRun. [Очередь](../../TEST_TODO.md#c593--compiler-axis-schedule-mode).

### FG-15 · immediate static delegate capture verification · Proposed

Редактор Codex Core Roslyn. Core HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. В рабочем дереве сохранены FG-16 и C593, в том числе передача cancellation в `RoslynIndependentBindingSourceVerifier.cs`. Область Core — `RoslynIndependentBindingSourceVerifier.cs` и существующий exact resolver `ImmediateStaticDelegate`. Штатная цепочка `QualifiedBridgeCandidatePipeline` → `RoslynIndependentBindingSourceVerifier.Verify` → полная behavioral admission использует те же исходные Csc/PE/PDB, source pins и digest owned closure. Reader разрешает только существующий exact immediate ordinary static delegate из того же Compilation и сводит его к исходной цели. Формат binding/capture, поля, лимиты и статус кандидата сохраняются. Нужны закреплённые source/capture/binding одной попытки от kernel и HB/Host и независимые наблюдения от владельца проверки.

ReaderReady для `pipeline qualified-candidate` на рабочем blob `RoslynIndependentBindingSourceVerifier.cs` `892f4476dc19f222f8a3747f742e4421d7cde5b5`. Independent capture reader идёт к точному ordinary static target и требует полную typed behavioral admission корня. Writer и capture schema сохраняются. Release CLI BuildConfirmed 1170 предупреждений, 0 ошибок. Фактический захват, обмен и RTL NotRun. [Очередь](../../TEST_TODO.md#fg-15--immediate-static-delegate-capture-review).

### FG-15 · immediate static local delegate · Proposed

Core Roslyn, редактор Codex. HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. Сохраняются C593, FG-16 и проверка capture FG-15. `ImmediateStaticDelegate`, owned closure, admission, scalar builder и независимый capture reader используют точный static local symbol внутри вызывающего ordinary метода. Локальная цель должна иметь одну закреплённую декларацию и монотонно ограниченную closure с прежними бюджетами. Схемы CLI/capture и лимиты сохраняются. Новая строка closure для локальной цели включает лексическую идентичность. Прямые вызовы local functions, захват и escape получают отказ. Штатные пути `csharp-hls produce` и `pipeline qualified-candidate`. Владелец kernel предоставляет source и ожидания, target владеет fixed schedule, HB/Host предоставляет отдельный capture той же попытки.


ReaderReady по исходникам Core на ревизии Proposed. Общее перечисление вызовов исключает операции из вложенных деклараций, а тело локальной цели проверяется отдельно. Символ Methods и Calls включает внешний метод и позицию локальной декларации. Проверена сборка Release CLI, 0 ошибок и 2121 предупреждение. Рабочие blobs `ImmediateStaticDelegate.cs` `675951866e2fb4e566d95ee83eccbb5b20dcb7ef`, `RoslynOwnedBodyClosureAnalyzer.cs` `fe8b64f406bfecadaa37fefaff4e806c37d535f7`, `RoslynIndependentBindingSourceVerifier.cs` `452179f3c08003db779a5fd109ce09a4bca9fd7c`, `RoslynAdmission.cs` `bc8c441ad8ab667eec84ef2382778e765fcdc64a`, `RoslynScalarEffectPreflight.cs` `1d183b96d1010a31120ccc4b2db27b82a3ac2db3`, `OwnedScalarExpressions.cs` `8110b0959bb36d1d7f6b9543bed7f348de0d70a5`, `RoslynBehavioralScalarBuilder.cs` `e5e75688a001f0074a2f0915a6f3df29fc987a78`, `BehavioralScalarExpressionLowerer.cs` `0e49d4d55e9a3791f1e0e50443b66e030a8308c5`. Реальный обмен и исполнение NotRun. [Очередь](../../TEST_TODO.md#fg-15--immediate-static-local-delegate).

### FG-08/09/14 · Dual elastic EXT03 post-edge consistency · Proposed

Редактор Codex Core Orchestration/CLI. HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. Сохранены локальные FG-15, FG-16 и C593. `DualElasticTransferReplay.cs`, `CSharpHlsCompileService.DualElasticReplay.cs` и `CSharpHlsCompileService.DualElasticExt03.cs`. В штатном `csharp-hls produce --result-format elastic-dual-v1` с закреплёнными EXT03 vectors после каждого фронта сверяются valid, worker tag и действительный payload общего слота с той же моделью арбитража и независимыми worker tuples, что уже сверяет pre-edge trace. Неактивный payload остаётся входом внешнего oracle. Форматы export/trace/plan/host/capture, raw pins и лимиты сохраняются. Владелец kernel предоставляет exact request и независимые наблюдения, владелец цели закрепляет fixed schedule, Host/Linux предоставляет approved profile и независимый EXT03 capture.

ReaderReady по исходникам Core на ревизии Proposed. Рабочие blobs `DualElasticTransferReplay.cs` `3448b48a8d1be85c756a07f90de39969d561af14`, `CSharpHlsCompileService.DualElasticReplay.cs` `f4a0920e82f489072a411d31f96eff0226697506`, `CSharpHlsCompileService.DualElasticExt03.cs` `cc07b3bdc6438490a62f2976e6bcd8a16ec558bf`. High sample `2*i` сверяется до выдачи плана и до импорта наблюдения. При несовпадении возвращается причина с индексом фронта и именем порта. Release CLI BuildConfirmed 951 предупреждение, 0 ошибок. Фактический обмен с Host и cold reopen NotRun. [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-post-edge).

### FG-08/09/14 · Dual elastic EXT03 post-edge ready · Proposed

Редактор Codex Core Orchestration/CLI. HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. Сохранены FG-15, FG-16, C593 и прежняя post-edge сверка. `DualElasticTransferReplay.cs` и `CSharpHlsCompileService.DualElasticExt03.cs`. Штатный `csharp-hls produce --result-format elastic-dual-v1` с закреплёнными EXT03 vectors сверяет оба `in_ready` после фронта по новому состоянию pipelines, общего слота и очередности. Между low/high сохраняются non-clock inputs. При reset оба ready равны нулю. Форматы JSON, pins и пределы сохраняются. Для прогона kernel закрепляет независимые worker tuples и полный вектор, target поставляет fixed schedule, Host/Linux — утверждённые инструменты и capture.


### FG-16 · нулевая длина bounded array · SourceReviewed

Редактор Codex Core Roslyn. HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. Изменение в `OwnedConstantLookup.FreshBoundedArray.cs` не требует новой схемы. Существующий scalar `csharp-hls produce` допускает доказанную динамическую длину 0..256 для shape queries свежего или точно связанного локального SZ массива. Чтение элемента по-прежнему требует положительной доказанной нижней границы и индекса ниже неё. Владельцы kernel и target передают закреплённые scalar request, ожидания и schedule; Host/Linux поставляет RTL-наблюдения. [Очередь](../../TEST_TODO.md#fg-16--zero-length-array-shape).
Release CLI BuildConfirmed на указанной ревизии для обеих правок. 0 ошибок, 3322 предупреждения. Рабочие blobs `DualElasticTransferReplay.cs` `8bfd3a35906e72e0d07fd2543cabeb6154992a1e`, `CSharpHlsCompileService.DualElasticExt03.cs` `df940eab8d2f5e960252ddd22ec7833175257513`, `OwnedConstantLookup.FreshBoundedArray.cs` `dfeef80e10b6bbe223e98b24bb087612d74ab759`. Dual EXT03 reader сверяет high ready до выдачи плана или импорта, scalar shape использует существующий extent SSA. Внешний обмен и адресное исполнение NotRun. [Очередь EXT03](../../TEST_TODO.md#fg-080914--dual-elastic-post-edge-ready) · [Очередь FG-16](../../TEST_TODO.md#fg-16--zero-length-array-shape).

### FG-16 · Int64 shape bounded array · SourceReviewed

Редактор Codex Core Roslyn. HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. Рабочий diff включает C593, FG-15, FG-16 и Dual EXT03. В штатном scalar `csharp-hls produce` допуск `System.Array.LongLength` и `GetLongLength(0)` для свежего или точно связанного local SZ массива с доказанной длиной 0…256. `OwnedConstantLookup{,.Shape,.FreshBoundedArray}.cs` проверяют exact member и лексическое владение. `BehavioralScalarExpressionLowerer.cs` выдаёт signed Int32→Int64 в typed BIR из существующего extent SSA. Схемы и параметры CLI сохраняются. Владелец kernel поставляет запрос и независимые ожидания, владелец цели — fixed schedule, Host/Linux — захват RTL. [Очередь](../../TEST_TODO.md#fg-16--int64-bounded-array-shape).
Release CLI BuildConfirmed на blobs `OwnedConstantLookup.cs` `5c7874731481d76c8c12bc48a00a2a5518f4c438`, `OwnedConstantLookup.Shape.cs` `7409f448164babd6db4ee5b827b79dfdced09b80`, `OwnedConstantLookup.FreshBoundedArray.cs` `b146277020334a5504475eaf8eb35d583294d874` и `BehavioralScalarExpressionLowerer.cs` `1bf720477a2becb64adfeec57bc0c15a2e4b1158`. Closure исключает вызов System.Array из графа внешних вызовов только после доказательства exact receiver и допустимого создания массива. Фактический playback и RTL остаются NotRun.

### T29/RW48 · FG-03/06/12/14 · Live Step busy-start · Proposed

Редактор Codex Core Verification/CLI. HEAD `339d9647f3ffb45c3c6c0b6c2ce633e087b673c9`, tree `feaa01af59d01a1b37947b73dc2fe822cee63bf5`. Сохраняются C593, FG-15/16 и Dual EXT03. `LiveCpuStepReplay.cs` и `Program.cs`. Новый профиль `pipeline preview-cpu-step --step-bus-plan busy-start` удерживает start на enabled/disabled активных фронтах STA/NOP, сверяет каждый переход с чистым start=0, проверяет cooldown и следующий запуск обычным образом. Ожидается неизменный порядок bus requests, один store для STA и один retirement на запуск. Схемы bus plan, Host profile/capture, raw pins и лимиты существующего EXT03 сохраняются. `inspect-cpu-step-rtl` реконструирует этот же профиль. Для внешнего обмена CPU/Host предоставляет ordinary request, same-attempt capture и независимые ожидания STA/NOP, владелец цели — серийный target, Host/Linux — утверждённые инструменты и capture.


ReaderReady и WriterReady по исходникам Core на `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`. За время этапа HEAD включил профиль и прежний рабочий diff. Blobs `Program.cs` `49f4e04fb69850ecfc8e3a5bd488628c9bbdd634`, `LiveCpuStepReplay.cs` `10734929165aa09a5681bfae5b0ec67f93c2a4d2` с удержанием при ненулевом gap и разрешённым idle после снятия start. CLI и Host reader используют одну проверку SupportsBusProfile. Release CLI BuildConfirmed 6324 предупреждения, 0 ошибок. Сквозная попытка, обмен и холодный импорт NotRun. [Очередь](../../TEST_TODO.md#t29rw48--busy-start).

### T29/RW48 · FG-03/06/14 · Live Step CIRCT v1 · Proposed

Редактор Codex Core CLI. HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`. Сохраняются локальные busy-start и документация. Область `CpuWindowRetainCommand.cs`, `ProductionPipelineCommand.cs`, `Program.cs`, `CSharpHlsCompileService.CpuWindowCapture.cs`, `CSharpHlsCompileService.cs`, `CSharpHlsCompileService.ClockedExport.cs`, `ClockedParityExport.cs`. Штатный `pipeline inspect-cpu-step-mlir` с request и cpu-input raw SHA и `--step-bus-plan` возвращает кандидат clocked MLIR v1 и pins. `pipeline export-cpu-step-circt` повторяет admission и требует те же --expected-hwir-sha256, --expected-mlir-sha256, --expected-plan-sha256, --clocked-firtool, --workspace, --producer-image-sha256, --producer-source-snapshot-sha256. Reader v2 сверяет дополнительную привязку live Step к CPU input, expectation, attempt, profile и plan. Прежние clocked-circt-sv-result/v1/v2 для ordinary и packed сохраняются. Один контрольный пакет 8 MiB, один validated HWIR и штатные pins firtool. До записи подключается reader. Внешние входы CPU/Host — ordinary request и STA/NOP oracle, target — серийный календарь, Host/Linux — утверждённые firtool и отдельные парные наблюдения.


### T29/RW48 · FG-03/06/12/14 · Live Step CIRCT v1 · ReaderReady → WriterReady

Редактор Codex Core CLI/Verification. Та же база Proposed `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`. Фактический parser находится в новом `CpuStepCirctCommand.cs`, используется существующий CpuWindowRetainCommand без изменения. Локальные blobs CpuStepCirctCommand `09ee8ef7c6a5000b9af5127c85b63a2c69c6403a`, CSharpHlsCompileService.ClockedExport `2b5748cffb4977cc676ab36a1b770ef325da9725`, ClockedParityCommand `c3b67bae39a70fb3b8ea48a1cfb043c427962c20`, LiveCpuStepReplay `2db53ae8823ddb6068aa327d6dd754386c382e48`. Изменения capture, dispatch, help, общего writer, ClockedParityExport и документации в рабочем дереве вместе с busy-start. Межрепозиторного изменения HB/Studio нет.

ReaderReady по исходникам. `ClockedParityExport.Open` проверяет v2 и контекст `circuitweave.live-step-circt-context/v1`. Холодный `pipeline inspect-cpu-step-circt` заново связывает request, raw CPU input, snapshot, attempt, profile, expectation, plan, producer и firtool, сверяет точные HWIR/native SV. Профиль parity-reset требует пару expected и SHA. Общий ClockedParityCommand.Open при liveStep связывает полный план независимой таблицы, включая hold, с planSha256. Без таблицы для других профилей доступно только чтение кандидата с expectations NotRun.

WriterReady по исходникам. `pipeline inspect-cpu-step-mlir` и `pipeline export-cpu-step-circt` повторяют replay STA/NOP и сверяют native SV с bus plan до lowering. Общий clocked writer открывает audited v2 до вывода. CandidateOnly. CLI Release BuildConfirmed 951 предупреждение, 0 ошибок. Фактическая передача, Linux firtool, независимые наблюдения и холодный запуск NotRun. CPU/Host предоставляет pinned ordinary request, capture одной попытки и независимые expectations. Владелец цели предоставляет серийное расписание, Host/Linux — утверждённые инструменты, профили и две трассы. [Команды и отказы](../../TEST_TODO.md#t29rw48--live-step-circt-v1).

### T29/RW48 · FG-03/06/12/14 · Live Step paired replay v1 · Proposed

Редактор Codex Core CLI. HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`, локальный diff Live Step CIRCT v1 и busy-start из предыдущей записи. Файлы CpuStepCirctCommand.cs, ProductionPipelineCommand.cs, Program.cs, LiveCpuStepReplay.cs. Существующий ClockedParityReceipt.Read и Host profile v1 подключаются к `pipeline reopen-cpu-step-parity` после реконструкции входа Step и проверки независимых expected. Те же 8 MiB export/expected, 32 KiB profile, 32 MiB receipt и 4096 фронтов. Обязательны все pins inspect-cpu-step-circt и пары --receipt и --host-profile с внешними SHA. Вывод `circuitweave.live-step-parity-replay/v1` связывает контекст, SHA, обе симуляции и число фронтов. Отдельный профиль reset с запоздалым ответом реализует Core Verification. CPU владеет expectations, Host/Linux предоставляет approved profile и независимые наблюдения в одной попытке. Квалификация и публикация NotRun.

### T29/RW48 · FG-03/06/12/14 · Live Step paired replay v1 · ReaderReady → WriterReady

Редактор Codex Core CLI и Verification. HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`, локальные blobs CpuStepCirctCommand `9f69b3ffdd5939174204aa599aac0ee15fd07246`, LiveCpuStepReplay `183ae48306a82c9cd33f704956488031261432ac`. Сохранены предыдущие правки CIRCT, busy-start, общий reader и writer. ReaderReady по коду существующего ClockedParityReceipt.Read v1. Теперь `pipeline reopen-cpu-step-parity` реконструирует HWIR/native SV и сверяет Host approval, независимые ожидания, план, clock, количество фронтов и обе записи инструментов по одним закреплённым входам в одном процессе. WriterReady для вывода CandidateOnly при успешной сверке. Профиль reset-stale-fetch использует положительную задержку памяти, hold и сброс до приёма данных. При отсутствии независимой таблицы обе reset-пробы закрыты для inspect. Отдельная CLI-команда replay всегда требует таблицу, Host profile и receipt вместе с SHA. Пределы из Proposed действуют. Фактический обмен, старт Linux и повтор после перезапуска NotRun. CPU/Host и владелец цели предоставляют тот же request, снимок, независимые ожидания и расписание, Host/Linux предоставляет approved profile и receipt обоих RTL. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1).

В той же сборке Core Frontend FG-16 локальный blob OwnedConstantLookup.FreshBoundedArray `0d701130d4b9b8ac66ea8cc57725efa2c1763bf5` для формы пустого массива, FG-07/11 RW54 RamAllocationPlanner `57ff480c19cbbc367f6d74abb804a878bd72872b` для общей линии записи. Release CLI без restore BuildConfirmed, 2694 предупреждения, 0 ошибок. Приёмка NotRun. Контракты HB и Studio прежние. [FG-16](../../TEST_TODO.md#fg-16--constant-empty-array-shape) · [RW54](../../TEST_TODO.md#rw54--shared-write-lane-recheck).

### T29/RW48 · FG-03/06/12/14 · Live Step store-stall v1 · Proposed

Редактор Codex Core Verification. Тот же HEAD и tree из Live Step paired replay v1, локальный diff контекста CIRCT v1, двух reset-профилей, общий post-bind RAM и shape FG16. Владение LiveCpuStepReplay.cs, CpuStepCirctCommand.cs и Program.cs. Добавляется профиль `store-stall` в существующую таблицу SupportsBusProfile. Используются bus plan v1, контекст liveStep v1, reader EXT03 и paired v1 с прежними лимитами 4096 rising, 8191 samples. Прямой вызов `pipeline preview-cpu-step --step-bus-plan store-stall` через закреплённые request и CPU input STA/NOP. Владелец CPU предоставляет независимые ожидания одного принятого store при stall до и после записи, Host/Linux предоставляет независимые наблюдения. При недостижимой записи или превышении лимита штатный отказ.

### T36/RW54 · FG-04/07/11/14 · Guarded pair trace v1 · Proposed

Редактор Codex Core CLI/Orchestration. HEAD и tree из paired replay v1, поверх локальных изменений Step/CIRCT, post-bind RAM, GuardedRamPairComparison, Roslyn shape. Файлы CSharpHlsCompileService.GuardedRamPair.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs, RamHwirTrace.cs и новый GuardedRamTrace.cs. Штатный `csharp-hls produce --result-format ram-guarded-pair-trace-v1` потребляет прежние pins парного replay и обязательные `--ram-pair-vectors <absolute-json> --ram-pair-vectors-sha256 <pin>`. Профиль `circuitweave.ram-guarded-vectors/v1` связывает pinsSha256 и 1..64 последовательных транзакций, входы по ABI, независимые ожидаемые result, banks и поля. Максимум 256 KiB и 4096 физических фронтов на вариант. Перед выдачей `circuitweave.ram-guarded-pair-trace/v1` Core воспроизводит BIR/HWIR каждой схемы с hold/reset и сверяет независимые ожидания, физический выбор адреса, данных и линий. Требуются обе альтернативы общего lane и оба guard false в одной группе на набор. Неполное покрытие даёт FG11 отказ. Владелец kernel передаёт независимые входы и oracle, Host/Linux предоставляет отдельные RTL traces. Текущий v1 pair replay сохраняет прежний вызов и статус.

Уточнение формы до реализации reader. `transactions[]` содержат `inputs` (0..64 беззнаковых битовых значений UInt64 в порядке портов), `resultBits` UInt64, `banks` (по target ID массивы байтов в виде JSON чисел), `fields` (по ID поля UInt64) и `writes` (0..4096 упорядоченных объектов `step, phase, bank, order, address, data`). Step — номер зафиксированного логического блока с единицы внутри транзакции. В одном блоке сортировка по bank и BIR order. Ожидания имеют отдельный внешний SHA и привязку к паре через pinsSha256. Контроль полноты на одной фазе и банке для одного набора векторов, cancellation и отказ при превышении лимита. Наблюдение относится только к HWIR/BIR.

ReaderReady → WriterReady по исходникам Core на HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`. GuardedRamTrace `e1ade125378c932de4d5534201228336842f0b53`, RamHwirTrace `ddbbee94c88910fcfbab420e607656190e24c444`. Reader принимает отдельные закреплённые vectors, повторяет HWIR двух схем и проверяет каждый активный write mux, цепочку версий, CFG и oracle перед выдачей. Writer выдаёт CandidateOnly с birHwir Matched только при совпадении. RTL и внешний обмен NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-pair-trace-v1).

В том же рабочем дереве LiveCpuStepReplay `36f535646f0211071997f3f47e68ab1ac7302099` подключает store-stall к имеющимся reader preview/EXT03/CIRCT. Framework shape FG-16 использует OwnedConstantLookup.FreshBoundedArray `0b56482718f189de339ec6b5586269de3cfb3ad6`. Paired SDK и receipt reader используют одну проверку pins инструментов. Release CLI BuildConfirmed, 951 предупреждение, 0 ошибок. Целевые проверки NotRun. [Store stall](../../TEST_TODO.md#t29rw48--live-step-store-stall) · [FG-16](../../TEST_TODO.md#fg-16--framework-empty-array-shape).

### T36/RW54 · FG-07/11/14 · Guarded RAM RTL plan v1 · Proposed

Редактор Codex Core CLI. HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`, локальный diff Guarded pair trace v1. Файлы GuardedRamTrace.cs, GuardedRamRtlPlan.cs, CSharpHlsCompileService.GuardedRamPair.cs, CSharpHlsCompileService.cs и CSharpHlsProduceCommand.cs. Новый `--result-format ram-guarded-pair-rtl-plan-v1` использует прежние pins и vectors. Отчёт v1 содержит для каждой схемы точные RTL bytes и pins, top, plan/clock/harness/driver SHA и сценарий EXT03. Пределы предыдущего trace, 8191 samples и 16 MiB отчёта. Наблюдаются только штатные return/valid ports. Ожидаемые результаты транзакций поступают из независимых vectors, расписание и hold из проверенной схемы. Владелец Host/Linux предоставляет approved iverilog/vvp и captures, внутренние записи RTL требуют отдельного наблюдаемого контракта.

ReaderReady → WriterReady по исходникам Core, база Proposed. Локальные blobs GuardedRamRtlPlan `c8219da8d3d1af93a4e2216701ded3c77ec2435e`, GuardedRamTrace `15560d342599ca2f3735406594c760738645a172`, RamHwirTrace `2c425dfc1b8b7e3b4c9b7d6d278540088325149f`. Reader повторяет прежний trace с независимыми vectors; writer возвращает точные RTL bytes и сценарии return-valid после проверки границ штатным EXT03 provider. Report CandidateOnly, максимум 16 MiB. Release CLI BuildConfirmed, 951 предупреждение, 0 ошибок. Фактический запуск, обмен и RTL-наблюдение внутренних записей NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-rtl-plan-v1).

### T36/RW54 · FG-11/13/14 · Guarded RAM RTL receipt reader v1 · Proposed

Редактор Codex Core CLI. HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`, локальный diff Guarded RAM RTL plan v1. Файлы GuardedRamRtlInspectCommand.cs, Program.cs. `csharp-hls prepare-guarded-ram-rtl` и `inspect-guarded-ram-rtl` принимают --plan/--plan-sha256 и --host-profile/--host-profile-sha256, inspect дополнительно --shared-capture/--shared-capture-sha256 и --separate-capture/--separate-capture-sha256. Host profile `circuitweave.ram-guarded-rtl-host/v1` содержит planSha256, абсолютный Linux workspace, iverilogPath/vvpPath и два существующих tool pin объекта iverilog/vvp. Рабочие каталоги workspace/shared и workspace/separate, в каждом точный plan.json и RTL candidate.sv своего варианта. Captures используют существующий EXT03 ExternalSimulationObservation JSON (camelCase, числовые enum), 16 MiB каждый; профиль 32 KiB, план 16 MiB. Reader повторяет штатный ReplaySingle для обеих схем, проверяет независимые tool invocations и выводит CandidateOnly / return-valid. Host/Linux владеет утверждением рабочей области и двумя реальными запусками; согласование и внешний обмен NotRun.

Уточнение до открытия writer: EXT03 ограничивает каждый source и RTL 8 MiB, поэтому SourcePath использует `vectors.json` в каждом каталоге, SourceSha256 берётся из внешнего pins поля vectorsSha256 утверждённого плана. `--vectors` и `--vectors-sha256` обязательны при prepare и inspect, проверяются точные bytes до 256 KiB и равенство с plan. Файл плана остаётся до 16 MiB. В профиле vectors/v2 порядок записей внутри commit определяется BIR Order между всеми банками. v1 сохраняет порядок bank, затем BIR Order.

ReaderReady → WriterReady по исходникам Core, база Proposed. Локальные blobs GuardedRamRtlInspectCommand `8267922ddff016c96be9552b4026a71134402549`, GuardedRamTrace `273b570a377b438c965ae2444e8e46e18aefb3b9`, CSharpHlsCompileService.GuardedRamPair `cd0463420005026eb2a8e14852292e33667d6f17`. Подготовка выдаёт два запроса из одобренных bytes и проверяет результат каждой транзакции по независимому вектору. Холодный reader связывает два raw наблюдения с разными каталогами, точными RTL/vectors, планами и инструментами, затем сверяет все samples и восемь tool invocation digests. Область return-valid. Release CLI BuildConfirmed, 951 предупреждение, 0 ошибок. Фактический обмен и запуски NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-rtl-receipt-reader-v1).

### T36/RW54 · FG-11/13/14 · Guarded RAM RTL Host capture v1 · Proposed

Редактор Codex Core CLI. HEAD `00703808ed4066f8951ac486e9692d66fec6dd68`, tree `320981aff7b4503f124a8f8b1c5eceecc65173be`, локальный diff Guarded RAM RTL receipt reader v1. Файлы GuardedRamRtlInspectCommand.cs и CSharpHlsCompileService.GuardedRamRtl.cs. SDK `CSharpHlsCompileService.CaptureGuardedRamRtlAsync` принимает planPath/planSha256, vectorsPath/vectorsSha256, hostProfilePath/hostProfileSha256, явный approvedBridge и cancellation. Host предварительно размещает точные vectors.json и candidate.sv в утверждённых Linux каталогах shared/separate. Core проверяет обе пары bytes до вызова инструментов, запускает штатный IcarusVectorSimulationProvider через bridge, принимает обе записи через тот же reader ReplaySingle и возвращает (SharedCapture, SeparateCapture) в формате существующего ExternalSimulationObservation JSON, до 16 MiB каждая. Host закрепляет возвращённые bytes и передаёт их в inspect-guarded-ram-rtl. При несовпадении pins, запуске вне Linux, повторном использовании tool invocation или неполной паре SDK отказывает, CandidateOnly. Нет изменений в HardwareBridge и Studio. Необходимы approved bridge, независимые векторы и две реальные трассы от kernel/Host/Linux.

ReaderReady → WriterReady по исходникам Core, база Proposed. Локальные blobs GuardedRamRtlInspectCommand `fb390f7d8d1d4bda05ac111ad6febd4da840d1d6`, CSharpHlsCompileService.GuardedRamRtl `34a9251028fdd62378d84f96b0857fdcfc4e6708`, GuardedRamTrace `00f8d5aa146f3e0de9e78f97d945d5617f1f2514`. Reader использует ту же схему vectors, требует одинаковый ABI обеих схем, проверяет launch arguments, reset, hold, return/valid и край окна. SDK проверяет staged bytes обеих сторон перед EXT03 и возвращает точные observation JSON после того же ReplaySingle/cross-run reader. Release CLI BuildConfirmed, 2122 предупреждения, 0 ошибок. Фактический Linux запуск, обмен и квалификация NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-rtl-host-capture-v1).

В той же сборке FG-16 OwnedScalarExpressions `d523c4c4e5eb2436b3796781446e951e14a89321` подключает доказанный Empty<T> shape к структурному анализу скалярных ветвей. Приёмка NotRun. [Очередь](../../TEST_TODO.md#fg-16--framework-empty-array-structured-helpers).

### T36/RW54 · FG-07/11/14 · Guarded RAM RTL write probe v1 · Proposed

Редактор Codex Core CLI. HEAD `020251c17d7f6f556b672d2aeea271dcd9df9126`, tree `3d2a369dc8919a9b190feaa78fb5b170f057380c`; параллельно локальный FG-16. Файлы GuardedRamWriteProbe.cs, GuardedRamRtlPlan.cs, GuardedRamTrace.cs, GuardedRamRtlInspectCommand.cs, CSharpHlsCompileService.GuardedRamPair.cs, CSharpHlsCompileService.cs и CSharpHlsProduceCommand.cs. Штатный формат `ram-guarded-pair-write-probe-plan-v1` использует прежние vector и pair pins, сохраняет исходные native SV bytes как точный префикс RTL и добавляет wrapper `cw_guarded_ram_probe`. Выбирается банк первой общей линии, максимум 16 ячеек. На rising edge wrapper наблюдает mux по каждому байту и регистрирует бит разрешённой записи, бит повторной активной ступени и данные (10 бит на ячейку, по 6 ячеек в порте cw_write_N). При reset или disabled событие нулевое на фронте, low сохраняет предыдущую выборку. Область `return-valid-write-probe`, только выбранный банк. Схема плана `circuitweave.ram-guarded-pair-write-probe-plan/v1` содержит probeBank/probeCells и длину native префикса каждой стороны, полные RTL/plan/audit pins. Reader проверяет SHA префикса, коллизии и упорядоченные записи по независимым vectors, обе схемы через штатный Host SDK и cold inspect. Пределы 16 MiB отчёта, 8 MiB RTL на сторону и 4096 фронтов. Нужен независимый oracle и Host/Linux запуск обеих обёрток. Native RTL вне wrapper остаётся исходным кандидатом.

Уточнение до проверки: сторона probe содержит `hwirBytes` с точным canonical HWIR и SHA из side pins. Reader восстанавливает порядок портов из сценария, валидирует и повторно издаёт исходный native SV и wrapper из checked HWIR. Проверка полного совпадения байтов не позволяет заменить инструкцию probe или дописать иной модуль при неизменном native префиксе.

ReaderReady → WriterReady по исходникам Core на базе Proposed. Локальные blobs GuardedRamWriteProbe `9a932644114d654b69b373bcd3d92f948525a95a`, GuardedRamRtlInspectCommand `7118f40a43df65bc29dc9f1674dfebce9d5a6ddb`, CSharpHlsCompileService.GuardedRamPair `b6d81663882da012bf18fa2f988e90049f12ee3d`. Reader заново валидирует канонический HWIR, воспроизводит native SV и wrapper, сверяет весь selected-bank event stream с независимым вектором и штатным EXT03. Producer добавляет wrapper после точного префикса, сохраняет legacy return-valid и общий SDK. Release CLI BuildConfirmed, 951 предупреждение, 0 ошибок. Фактический Linux запуск и внешний обмен NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-write-probe-v1).

В той же сборке FG-16 локальный blob OwnedConstantLookup.FreshBoundedArray `e33bbd91a227f7efc09508ee6822906182c8ea66` принимает доказанные постоянные размеры до 256 без инициализатора. Приёмка NotRun. [Очередь](../../TEST_TODO.md#fg-16--constant-zero-initialized-array).

### T36/RW54 · FG-06/11/14 · Guarded RAM CIRCT MLIR v1 · Proposed

Редактор Codex Core CLI/Backend, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c`, рабочие изменения write-probe и FG-16. Файлы ClockedSeqCirctMlirLowerer.cs, CirctBackend.cs, CSharpHlsCompileService.GuardedRamPair.cs, CSharpHlsCompileService.cs и CSharpHlsProduceCommand.cs. Допуск `HwClockedProfiles.TransactionFsm` только после штатной validation, общий rising clock и synchronous reset с приоритетом над enable, приватные Q и два прямых результата valid/return. Пределы 512 HWIR узлов, 128 регистров, 64 порта, 1..64 бита, штатные операции без faults, прочие профили прежние. `csharp-hls produce --result-format ram-guarded-pair-circt-mlir-v1` повторяет прежний trace с pins и независимыми vectors, затем выдаёт два MLIR, точные HWIR/native SV и их SHA. Результат `circuitweave.ram-guarded-pair-circt-mlir/v1` до 16 MiB, CandidateOnly. Firtool export и native/CIRCT RTL parity отдельны и остаются NotRun. Владелец kernel предоставляет независимые векторы и пару, Host/Linux предоставляет утверждённые инструменты для последующей проверки.

Reader до активации CLI writer: `csharp-hls inspect-guarded-ram-circt-mlir --report <absolute-json> --report-sha256 <pin> --pair-pins-sha256 <pin> --vectors-sha256 <pin>` принимает отчёт до 16 MiB. На каждой стороне `portOrder` перечисляет исходный ABI для восстановления native SV и MLIR после канонической сортировки. Reader независимо проверяет canonical HWIR, native SV, MLIR и их точные SHA, разные физические side pins и отсутствие внешней верификации. Результат `circuitweave.ram-guarded-pair-circt-mlir-inspection/v1`. При фактическом обмене требуются точные файлы от kernel/Host и отдельный EDA прогон.

Уточнение до открытия writer: cold inspect также требует `--pair-pins <absolute-json>`. Точные байты прежней схемы `circuitweave.ram-guarded-pair-pins/v1` до 32 KiB читаются по внешнему SHA. Reader сверяет request/snapshot/BIR и оба комплекта stage/native pins напрямую с этим файлом.

ReaderReady → WriterReady по исходникам Core, база Proposed. Локальные blobs ClockedSeqCirctMlirLowerer `b4d77c9102592cea8811d277e15bd607c50b5bfb`, GuardedRamCirctInspectCommand `64911f499e16e93cd5696c1776d006d494d2a22b`, CSharpHlsCompileService.GuardedRamPair `231c69c388c2e6cf9383c3631c8dcf4340862f2f`. CLI writer после guarded trace строит два отличающихся MLIR. Reader заново валидирует и воспроизводит HWIR/native SV/MLIR из отдельных pair pins и ABI, проверяет сырые bytes и SHA. Release CLI `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` BuildConfirmed, 951 предупреждение, 0 ошибок. Фактическое холодное чтение с входами владельца kernel, firtool и parity NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-circt-mlir-v1).

### T36/RW54 · FG-06/11/14 · Guarded RAM CIRCT SV v1 · Proposed

Редактор Codex Core CLI/Backend, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c`, рабочие изменения guarded RAM probe и CIRCT MLIR. Файлы CirctScalarCandidateEmitter.cs, ClockedParityExport.cs, GuardedRamCirctInspectCommand.cs, CSharpHlsCompileService.GuardedRamPair.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs и Program.cs. Штатный `ram-guarded-pair-circt-sv-v1` повторяет прежние аргументы guarded MLIR, дополнительно требует `--ram-circt-mlir-report <file> --ram-circt-mlir-report-sha256 <pin> --clocked-firtool <absolute-linux-path>`. Проверяет точные HWIR/native SV/MLIR обеих сторон по отдельно закреплённому прочитанному отчёту до первого запуска. Использует общий ClockedResultAsync и прежний qualified firtool SHA и путь из request. Вывод `circuitweave.ram-guarded-pair-circt-sv/v1` до 16 MiB, две существующие записи audited v2 до 8 MiB с контекстом `guardedRam` (schema: circuitweave.ram-guarded-circt-context/v1, side: shared|separate, mlirReportSha256, pairPinsSha256, vectorsSha256). Root содержит status CandidateOnly, mlirReportSha256, pinsSha256, vectorsSha256, requestSha256, snapshotSha256, producerImageSha256, producerSourceSnapshotSha256, shared/separate (v2), rtlSimulation/publication NotRun. Холодный reader сначала открывает обе отдельные v2 и связывает их с первоначальным отчётом и независимыми pins. Путь `inspect-guarded-ram-circt-mlir` принимает пару `--sv-export <file> --sv-export-sha256 <pin>` для дополнительной сверки. Команды не утверждают parity или квалификацию; необходимы Host/Linux и независимые traces. Старые форматы прежние.

ReaderReady → WriterReady по исходникам Core на базе Proposed. Локальные blobs CSharpHlsCompileService.GuardedRamPair `f3d887589940cee6349639e8758a3eda12d5914b` и GuardedRamCirctInspectCommand `df3fc9adc272ec71099597f5212c62743580c643`. Проверка обеих схем предшествует первому запуску. Общий ClockedParityExport.Open сверяет audited v2 и контекст каждой стороны, связанный с независимым MLIR-отчётом. Путь firtool общий, invocation и рабочие каталоги разные. Release CLI BuildConfirmed, 1023 предупреждения, 0 ошибок. Фактический экспорт, перезапуск, parity и публикация NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-circt-sv-v1).

### T36/RW54 · FG-06/11/14 · Guarded RAM native/CIRCT observation v1 · Proposed

Редактор Codex Core CLI, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c`, рабочий diff guarded RAM audited SV. Файлы GuardedRamCirctParityCommand.cs, CSharpHlsCompileService.GuardedRamCirctParity.cs, Program.cs. Команды `csharp-hls prepare-guarded-ram-circt-parity` и `inspect-guarded-ram-circt-parity` читают прежние --plan/--vectors/--host-profile и --report/--pair-pins/--sv-export с отдельным SHA каждого файла. Повторяют native return-valid plan и audited SV bundle, связывают request/snapshot/BIR/side pins, используют одинаковые сценарии native/CIRCT внутри каждой схемы с четырьмя рабочими каталогами, двумя существующими shared/separate и двумя shared-circt/separate-circt. Inspect читает четыре pinned raw EXT03 captures: --shared-capture, --separate-capture, --shared-circt-capture, --separate-circt-capture со своими SHA. Пределы прежние: 16 MiB планы и отдельный захват, 32 KiB профиль и pair pins, 256 KiB vectors. CandidateOnly, область return-valid. Host/Linux утверждает bridge и staged bytes обеих схем/backend, выполняет четыре раздельных запуска. Владелец kernel передаёт независимые vectors и pinned пару.

ReaderReady → WriterReady по исходникам Core на базе Proposed. `GuardedRamCirctParityCommand` повторно открывает native plan, MLIR report и audited SV bundle и проверяет каждую схему по независимым pins. `CaptureGuardedRamCirctParityAsync` проверяет staged bytes всех четырёх сторон до вызова bridge и возвращает точные сырые captures. Reader сверяет область return-valid по одному сценарию для native и CIRCT каждой аллокации. Release CLI BuildConfirmed, 951 предупреждение, 0 ошибок. Фактический обмен, Linux запуск и холодное открытие записей NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-nativecirct-parity-v1).

### T36/RW54 · FG-06/11/14 · Guarded RAM CIRCT write probe MLIR v1 · Proposed

Редактор Codex Core CLI/Backend, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` с локальным diff parity. Файлы ClockedSeqCirctMlirLowerer.cs, CirctBackend.cs, GuardedRamCirctProbeCommand.cs и Program.cs. `csharp-hls prepare-guarded-ram-circt-probe --plan <json> --plan-sha256 <pin> --vectors <json> --vectors-sha256 <pin> --host-profile <json> --host-profile-sha256 <pin> --report <json> --report-sha256 <pin> --pair-pins <json> --pair-pins-sha256 <pin>`. Сначала cold reader воспроизводит native write-probe, canonical HWIR и обычный MLIR с независимыми pins. Затем CIRCT lowering явно выводит события того же полного банка 1..16 байт через Q наблюдения, 10 бит на ячейку, по 6 ячеек в cw_write_N. События получают mux condition/data до фронта, сброс или disabled edge дают ноль. Схема `circuitweave.ram-guarded-circt-probe-mlir/v1` до 16 MiB закрепляет plan/report/pair/vectors/host и MLIR обеих сторон, CandidateOnly. Область return-valid-write-probe. Firtool export и четыре внешних наблюдения NotRun. Нужны закреплённые артефакты владельца kernel и Host/Linux.

ReaderReady → WriterReady по исходникам Core на базе Proposed. Локальные blobs ClockedSeqCirctMlirLowerer `95cddf1ab42e2ad9108a0ef31e37e9d27cafe8b8` и GuardedRamCirctProbeCommand `2fff6b0bfcc085a647ebc6bc5b18905d81980811`. Reader реконструирует native probe и обычный MLIR с теми же BIR, stage и RTL pins. Writer добавляет только порты наблюдения и их регистры в MLIR, закрепляет план, ABI и отдельный harness CIRCT с исходным top. Release CLI BuildConfirmed, 1023 предупреждения, 0 ошибок. Фактические экспорт SV, парный запуск и обмен NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-circt-write-probe-mlir-v1).
### T36/RW54 · FG-06/11/14 · Guarded RAM CIRCT write probe SV v1 · Proposed

Редактор Codex Core CLI/Backend, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c`, рабочие изменения native probe, parity и probe MLIR v1. Файлы GuardedRamCirctProbeCommand.cs, GuardedRamCirctProbeExport.cs, Program.cs и CirctScalarCandidateEmitter.cs. Предлагаемый `csharp-hls export-guarded-ram-circt-probe` повторяет входы prepare и добавляет pinned probe MLIR JSON и исходный request JSON, путь firtool и каталог выполнения. Холодный reader повторяет MLIR обеих сторон и сверяет точные байты probe, request и фиксированный Linux tool pin до запуска. Отдельная схема `circuitweave.ram-guarded-circt-probe-sv/v1` до 16 MiB закрепляет probe, MLIR/HWIR и SV обеих сторон, команду и аудиты версий/экспорта, CandidateOnly. Область return-valid-write-probe. Host/Linux предоставляет то же закреплённое окружение firtool. Владелец kernel предоставляет независимые векторы и пару. Выполнение и обмен подлежат отдельной проверке.
ReaderReady → WriterReady по исходникам Core на базе Proposed. `inspect-guarded-ram-circt-probe` повторяет probe и проверяет canonical JSON, SV SHA и два аудита firtool для обеих сторон. `export-guarded-ram-circt-probe` применяет тот же reader к выдаваемому результату. Локальный blob GuardedRamCirctProbeExport `151b78659d34f211e38211bb795a7279624302d2`. Release CLI BuildConfirmed, финальная сборка 952 предупреждения, 0 ошибок. Фактический firtool export, перезапуск, обмен с Host и независимые EXT03 наблюдения NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-circt-write-probe-sv-v1).
### T36/RW54 · FG-06/11/14 · Guarded RAM CIRCT write probe parity v1 · Proposed

Редактор Codex Core CLI / Host capture, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` с локальным diff write probe MLIR/SV v1 и прежним return-valid parity. Файлы GuardedRamCirctParityCommand.cs, GuardedRamCirctProbeCommand.cs, GuardedRamCirctProbeExport.cs, CSharpHlsCompileService.GuardedRamCirctParity.cs, Program.cs. Команды `csharp-hls prepare-guarded-ram-circt-probe-parity` и `inspect-guarded-ram-circt-probe-parity` принимают входы `inspect-guarded-ram-circt-probe`; последняя дополнительно принимает четыре отдельных pinned EXT03 capture, как прежний parity. Схемы `circuitweave.ram-guarded-circt-probe-parity-preparation/v1` и `circuitweave.ram-guarded-circt-probe-parity-inspection/v1`, CandidateOnly, область return-valid-write-probe. Точные native wrapper и CIRCT SV используют одни независимо закреплённые vectors и календарь для каждой пары, собственные top / harness pins и четыре отдельных каталога. План, SV receipt и каждый capture до 16 MiB, прежние лимиты profiles/pair/vectors. Host вызывает `CaptureGuardedRamCirctProbeParityAsync` с одобренным bridge на Linux и четырьмя заранее размещёнными RTL и vectors; владелец kernel поставляет запрос, пару и independent vectors/v2. Внешний экспорт, выполнение, прямой обмен и холодное открытие NotRun.
ReaderReady → WriterReady по исходникам Core на базе Proposed. Probe reader повторно открывает native plan, воспроизводит MLIR, закрепляет каноническую SV запись и два firtool аудита на сторону до подготовки EXT03. Host capture проверяет точные staged bytes всех четырёх вариантов до первого запуска, затем возвращает четыре raw capture. Холодный reader повторяет все образцы, включая cw_write_N, и сверяет уникальность 16 tool invocation pins. Локальные blobs GuardedRamCirctParityCommand `6b9253043332d3c830c15eb2e9a7fad3800f2c16`, Host capture `1c0d33853c8dc118cac783183e8324b2a845dd94`. Release CLI BuildConfirmed, 952 предупреждения, 0 ошибок на этапе parity. Фактический Host обмен и независимые наблюдения NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-circt-write-probe-parity-v1).
### T29/RW48 · FG-03/12/14 · early high-byte response · Proposed

Редактор Codex Core Verification/CLI, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` и локальный diff live fault replay. Файлы LiveCpuStepReplay.cs, CpuStepCirctCommand.cs и Program.cs. Дополнительный `pipeline preview-cpu-step --step-bus-plan early-high-response` в существующей схеме bus plan v1 и Host profile v1. Положительная latency серийного STA календаря, high slot из сертификата, ранний ответ за один enabled edge до срока. На disabled edge полный hold. На enabled edge sticky fault до записи, on-time retry отбрасывается, reset и restart с исходного PC. Прежние лимиты 64 KiB, 2..64 кадра, до 4096 rising sample, те же request/capture/expectation/RTL/tool pins. Native inspect и CIRCT reopen используют общий reader; для нового CIRCT profile независимо закрепляется таблица наблюдений. CPU/Host передают ранее допущенный STA-first capture и независимые expectations; владелец цели предоставляет serial calendar с положительной latency. NOP-first требует отдельной SEM admission и остаётся вне этого профиля.
### T36/RW54 · FG-06/11/14 · Guarded RAM CIRCT probe SV ABI · Proposed

Редактор Codex Core CLI, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c`, рабочий diff probe SV/parity v1. Файл GuardedRamCirctProbeExport.cs и отдельный bounded SV ABI reader при необходимости. `inspect-guarded-ram-circt-probe` и все потребители существующей схемы v1 дополнительно сверяют точный CS/RTL ABI: имя top, направления, ширины и полный набор ports, включая packed cw_write_N, с перегенерированным native scenario. Лимиты SV 1 MiB на сторону, receipt до 16 MiB, существующие pins и qualified firtool release. Writer использует тот же reader. Host/Linux должен предоставить фактический pinned экспорт и четыре независимых наблюдения; статус CandidateOnly.
ReaderReady → WriterReady по исходникам Core для T29/RW48 early-high-response и T36/RW54 probe SV ABI. T29 повторяет shared replay для preview, Host native и CIRCT reopen с independent expectation pin. T36 writer и cold reader используют один exact port validator для обеих сторон перед EXT03. Release CLI BuildConfirmed, 952 предупреждения, 0 ошибок. Фактический firtool ABI, paired capture и реальный обмен NotRun. [Очередь T29](../../TEST_TODO.md#fg-12t29--early-high-byte-response) · [Очередь T36](../../TEST_TODO.md#t36rw54--guarded-ram-circt-probe-sv-abi).
### T36/RW54 · FG-07/11/14 · Guarded RAM probe cold timing receipt v1 · Proposed

Редактор Codex Core CLI, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` с локальным diff write probe ABI/parity v1. Файлы CSharpHlsCompileService.GuardedRamPair.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs, GuardedRamProbeTiming.cs, GuardedRamCirctParityCommand.cs, CSharpHlsCompileService.GuardedRamCirctParity.cs, Program.cs. В `csharp-hls produce --result-format ram-guarded-pair-write-probe-plan-v1` новый опциональный pinned --ram-pair-check-plan (16 MiB) требует исходный request, обе retained allocations/HWIR и общий BIR, связывает producer и independently pinned vectors. Cold повтор сравнивает весь артефакт с новой генерацией по восстановленному календарю, учитывая свежие invocation GUID. Receipt `circuitweave.ram-guarded-pair-write-probe-timing/v1` до 32 KiB закрепляет raw plan, request/snapshot, pair/vector, BIR, оба side HWIR/RTL/stage/plan/clock pins, producer pins, CandidateOnly. Probe parity опционально принимает --probe-timing с независимым SHA receipt до подготовки или приёма захвата, сверяет весь контекст и указывает timing scope. Host должен получить receipt и его SHA от отдельного Core cold replay; проверяемые inputs остаются за владельцем kernel и Core stage store. Внешний EXT03 и обмен NotRun.
### T29/RW48 · FG-03/12/14 · Live Step native edge expectation v1 · Proposed

Редактор Codex Core CLI, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` с локальным diff early-high-response. Файл CpuLiveStepInspectCommand.cs, Program.cs. `pipeline inspect-cpu-step-rtl` опционально читает --expected с независимым SHA, до 8 MiB и прежних границ образцов/портов. Схема `circuitweave.live-cpu-step-native-expectations/v1` связывает attempt/request/input/HWIR/native RTL/profile/plan/clock/top и полное independently supplied scenario. Reader повторяет штатный Live Step план, сверяет весь сценарий и потом raw EXT03 samples и audits. Прежний вызов и схемы Host/capture сохраняются. Результат с независимыми ожиданиями указывает их SHA и CandidateOnly. Владелец CPU предоставляет pinned independent edges, Host/Linux предоставляет raw observation. Фактический обмен NotRun.
ReaderReady → WriterReady по исходникам Core для T36/RW54 cold timing receipt и T29/RW48 native edge expectations. T36 reader проверяет independently pinned receipt и полный plan context до parity, writer холодно повторяет обе stage chain из исходного запроса и сравнивает целые сценарии с независимыми векторами. T29 reader связывает full scenario с исходным capture, физическими pins и raw EXT03. Blobs GuardedRamProbeTiming `d564e3937dafb47e1bb199fc18c0570be1b9f21f`, CpuLiveStepInspectCommand `2d21fe088bba578c4b7288811ee21a150876c719`. Release CLI BuildConfirmed, 1171 предупреждение, 0 ошибок в последней сборке. Передача Core ↔ Host/Linux, внешний запуск и фактическое холодное открытие NotRun. [Очередь timing](../../TEST_TODO.md#t36rw54--guarded-ram-probe-cold-timing-receipt) · [Очередь native edges](../../TEST_TODO.md#fg-12t29--native-edge-expectations).
### C593 · RW-47/T28 · FG-01/06/15 · Compiler-axis full calendars

Редактор Codex Core CLI, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` плюс рабочий diff из предыдущих FG-итераций. В `pipeline compare-cpu-window --change source|reference|options` CpuWindowPhysicalAxes.cs сверяет все cold-open календарные кадры обеих схем, нормализуя только BIR intent. Схема сравнения v3, лимиты и pins прежние. Другой вид кадра, профиль операции, зависимость, ресурс, слот, календарь occupancy или retirement даёт FG-CPU-WINDOW-TARGET до классификации оси. CPU/Host поставляет independently pinned BIR/requests/captures, владелец цели — отдельные clock/FU profiles. Фактически измеренные ключи и внешний прогон NotRun.
### FG-06/09/14 · Elastic fixed pipeline core CIRCT MLIR v1 · Proposed

Редактор Codex Core CLI/Backend, база `020251c17d7f6f556b672d2aeea271dcd9df9126` tree `3d2a369dc8919a9b190feaa78fb5b170f057380c` с локальным diff clocked CIRCT probe. Файлы CirctBackend.cs, ClockedSeqCirctMlirLowerer.cs, CSharpHlsCompileService.cs, CSharpHlsCompileService.Elastic.cs и CSharpHlsProduceCommand.cs. `csharp-hls produce --result-format elastic-core-circt-mlir-v1 --architecture fixed --schedule <json> --schedule-sha256 <pin> --elastic-module <top> --elastic-stages <0..16> --stop-after rtl --clocked-rtl CandidateOnly` повторяет штатный fixed kernel и native ready/valid wrapper. Собственная схема `circuitweave.elastic-core-circt-mlir/v1` закрепляет request/snapshot/schedule, canonical HWIR, native core/wrapper pins и отдельный CIRCT MLIR ядра. HW/Comb/Seq использует валидированный FixedPipeline и общие synchronous reset/global enable, выводы от registered Q. Лимиты MLIR 512 nodes, 128 регистров, 64 порта, в пределах общего inline response. Export SV, wrapper parity и Host/Linux observation NotRun. Владелец kernel передаёт pinned multi-stage request/schedule и independent ready/valid expectations.
ReaderReady → WriterReady по исходникам Core для Elastic fixed pipeline core CIRCT MLIR v1. Writer использует валидированный FixedPipeline и выдаёт MLIR вместе с HWIR и native wrapper pins. Текущий HEAD `d38521f22770cca437ebddb990a4979229842ebe`, tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, Release CLI BuildConfirmed (6325 предупреждений, 0 ошибок). Отдельный SV export, внешнее исполнение и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-060914--elastic-core-circt-mlir).
### FG-06/09/14 · Elastic core MLIR cold replay v1 · Proposed

Редактор Codex Core CLI, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальные изменения документации. Файлы CSharpHlsCompileService.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsProduceCommand.cs. Штатный `elastic-core-circt-mlir-v1` принимает пару --elastic-core-check-report и --elastic-core-check-report-sha256 с прежним лимитом producer receipt. С исходным request/schedule/producer pins повторяет fixed pipeline и wrapper, сверяет весь отчёт, включая exact HWIR, RTL, MLIR и sidecar исходного invocation через MatchesCheckpoint. Новый ответ `circuitweave.elastic-core-circt-mlir-replay/v1` связывает старый report pin с текущим invocation и physical pins, CandidateOnly. Kernel owner поставляет исходный request/schedule и ранее выданный MLIR отчёт. Внешний экспорт и parity остаются NotRun.
ReaderReady → WriterReady по исходникам Core для Elastic core MLIR cold replay v1. Повторный штатный produce восстанавливает FixedPipeline metadata после OpenDesign, сравнивает original invocation sidecar через MatchesCheckpoint и полный pinned report с новой компиляцией. Release CLI BuildConfirmed (952 предупреждения, 0 ошибок, повторная инкрементальная сборка 0/0). Фактический cold-open и внешний экспорт NotRun. [Очередь](../../TEST_TODO.md#fg-060914--elastic-core-mlir-cold-replay).
### FG-06/09/14 · Elastic core CIRCT SV v1 · Proposed

Редактор Codex Core CLI/Backend, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff pinned MLIR replay. Файлы CirctScalarCandidateEmitter.cs, CSharpHlsCompileService.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsProduceCommand.cs, ElasticCoreCirctSv.cs. Для штатного `elastic-core-circt-mlir-v1` с --elastic-core-check-report и SHA добавляется --clocked-firtool, --expected-hwir-sha256 и --expected-mlir-sha256. Reader повторяет source/schedule/core/wrapper до экспорта. Linux export проверяет точный executable pin из исходного request, выдаёт отдельный `circuitweave.elastic-core-circt-sv/v1` с report/request/snapshot, HWIR/MLIR/native/wrapper pins, SV (до 1 MiB) и два pinned tool audit. Опциональные --elastic-core-check-sv и SHA переводят вызов в холодный reader без запуска tool, проверяющий тот же report и полный core ABI. CandidateOnly. Host/Linux предоставляет approved firtool и независимый захват. Wrapper SV parity отдельно.
ReaderReady → WriterReady по исходникам Core для Elastic core CIRCT SV v1. Explicit FixedPipeline emitter повторяет metadata/identity validation, cold reader сверяет исходный report, canonical receipt, полный ABI, два firtool audit и точные SV bytes. Writer использует тот же reader. Release CLI BuildConfirmed, 1024 предупреждения, 0 ошибок. Фактический firtool, cold-open и Host exchange NotRun. [Очередь](../../TEST_TODO.md#fg-060914--elastic-core-circt-sv-v1).
### FG-06/09/14 · Elastic native/CIRCT wrapper pair v1 · Proposed

Редактор Codex Core CLI, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff pinned MLIR/SV cold reader. Файлы ElasticCoreCirctSv.cs, ElasticCoreCirctPair.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsCompileService.cs и CSharpHlsProduceCommand.cs. Дополнительный --elastic-core-prepare-pair true допускается только с independently pinned --elastic-core-check-sv и исходным report. После полного холодного открытия core SV и повторного native wrapper, создаются две combined RTL пары с общей topology и top. Для CIRCT заменяется только единственная закреплённая строка комментария core-rtl-sha256, остальные байты wrapper совпадают. Схема `circuitweave.elastic-core-circt-wrapper-pair/v1` до 8 MiB с report/receipt/request/snapshot/architecture/handshake pins, обоими core/wrapper/combined RTL SHA и exact combined bytes. CandidateOnly. Подготовка EXT03 independent scenario и фактические наблюдения отдельные. Владелец kernel предоставляет pinned source/schedule/report, Host/Linux предоставляет approved firtool receipt и независимые expectations.
ReaderReady → WriterReady по исходникам Core для Elastic native/CIRCT wrapper pair v1. Пара выдаётся после полного холодного открытия receipt. Новый SDK ReplayTransfersWithPostEdges повторяет прежнюю occupancy модель и добавляет ready/valid/valid payload после каждого фронта. Release CLI BuildConfirmed (952 предупреждения, 0 ошибок). Фактический paired EXT03, холодное открытие и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-060914--elastic-core-circt-wrapper-pair).
### FG-06/09/14 · Elastic native/CIRCT paired EXT03 plan v1 · Proposed

Редактор Codex Core CLI, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff core SV и wrapper pair. Файлы ElasticCoreCirctPair.cs, ElasticCoreCirctScenario.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsCompileService.cs и CSharpHlsProduceCommand.cs. Дополнительная пара --elastic-core-pair-expectations и SHA при --elastic-core-prepare-pair true обязательна для EXT03 plan. Независимый файл `circuitweave.elastic-core-pair-expectations/v1` до 8 MiB закрепляет report/SV receipt, исходный invocation, native wrapper SHA, `ElasticTransferInputs` и полный массив EXT03 vectors (3..8191 отсчётов, 2..4096 фронтов). Reader сверяет pre-edge inputs/ready/valid/valid payload и post-edge результаты по occupancy, полные port/hex/clock ограничения через EXT03. План `circuitweave.elastic-core-circt-ext03-plan/v1` содержит общие scenario/plan/clock/harness/driver pins, обе combined RTL и hashes, counts, independently pinned expectations SHA, CandidateOnly. Kernel owner поставляет независимые tuples и full vectors, Host/Linux предоставляет approved tool profiles и raw capture. Внешний запуск и импорт остаются NotRun.
### FG-06/09/14 · Elastic native/CIRCT paired EXT03 capture v1 · Proposed

Редактор Codex Core CLI/Host capture, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff core pair/independent scenario. Файлы ElasticCoreCirctCapture.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs. SDK CaptureElasticCoreCirctPairAsync получает independently pinned EXT03 plan, expectations и Host profile `circuitweave.elastic-core-circt-host/v1` (16 KiB). Profile закрепляет plan artifact SHA, expectations SHA, обе RTL SHA, canonical Linux workspace и paths+pins Icarus/vvp. Host проверяет точные staged bytes в native/circt и возвращает два отдельных pinned raw observations. Cold reader штатного produce с --elastic-core-pair-plan/sha256, --elastic-core-pair-host/sha256, --elastic-core-native-capture/sha256, --elastic-core-circt-capture/sha256 повторяет исходный план и сравнивает весь артефакт с исключением нового invocation. ReplaySingle проверяет все samples и восемь независимых tool audit, scope CandidateOnly. Plan/report limit прежний, independent expectations 8 MiB, каждый capture до 32 MiB. Реальное исполнение требует approved Host/Linux и independent kernel expectations.
ReaderReady → WriterReady по исходникам Core для Elastic native/CIRCT paired EXT03 plan/capture v1. Независимые inputs и full vectors проходят pre/post occupancy replay, provider validation и common scenario pins. Host SDK проверяет staged bytes обеих сторон перед запуском. Cold produce сравнивает целый заново построенный план и raw captures, восемь независимых tool audit. Release CLI BuildConfirmed, 954 предупреждения, 0 ошибок. Фактический Host обмен, внешний запуск и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-060914--elastic-core-circt-paired-ext03).
### FG-08/09 · Dual elastic instance lineage v1 · Proposed

Редактор Codex Core Orchestration/CLI, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff elastic CIRCT parity. Файлы DualElasticWorkers.cs, CSharpHlsCompileService.DualElasticReplay.cs, CSharpHlsCompileService.Elastic.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs и DualElasticLineage.cs. Typed map выводится одним штатным Wrap одновременно с named RTL instances, содержит точные пути/имена обоих worker и core, ordinal/tag, child port→top/wire connections со свойствами типа/направления, именованный grant/slot/preference. Опциональный --dual-elastic-lineage true в `elastic-dual-v1` с independently pinned --dual-elastic-export и SHA выполняет cold повтор полного native export и выдаёт `circuitweave.dual-elastic-instance-lineage/v1` (до 256 KiB) с request/snapshot/semantic/BIR/schedule/core/worker/top/sidecar pins, исходным invocation и canonical mapping SHA. --dual-elastic-check-lineage и SHA проверяет этот артефакт перед обычным replay/EXT03. Прежние форматы без новых флагов сохраняются. CandidateOnly. Kernel owner передаёт request/schedule/independent expectations; Host/Linux поставляет raw trace. Общая multi-root RAM и CDC отдельно.
ReaderReady → WriterReady по исходникам Core для Dual elastic instance lineage v1. Wrap формирует typed map из тех же именованных соединений SV. CLI повторно открывает полный исходный export, отдельно выдаёт canonical lineage либо проверяет pinned lineage перед штатным replay/EXT03. Release CLI BuildConfirmed (3350 предупреждений, 0 ошибок). Фактический cold-open, внешний Host capture и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-instance-lineage).

Уточнение лимитов ElasticCoreCirctPair и EXT03: inline producer receipt ограничен `CSharpHlsProducerReceiptContractV1.MaximumBytes - 2` (512 KiB − 2 bytes), а не верхним лимитом independently pinned expectations 8 MiB или отдельных RTL файлов. Выход большого сценария за inline budget даёт отказ до внешнего запуска. Это относится также к записи wrapper pair v1 выше. Отдельный потоковый artifact contract остаётся открытым.
### T29/RW48 · FG-03/12/14 · Live Step reset-store profiles · Proposed

Редактор Codex Core Verification/CLI, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff native independent edge expectations и прочих FG. Файлы LiveCpuStepReplay.cs, CpuStepCirctCommand.cs и Program.cs. Дополнительные `pipeline preview-cpu-step --step-bus-plan reset-before-store|reset-after-store` используют прежнюю STA-first admission и серийный календарь. External RAM acceptance по ограниченному synchronous bus contract требует enable && !reset && request && write на pre-edge; reset не отменяет уже принятый commit. Первая реально наблюдаемая STA: до commit отменить запрос reset (enabled и isolated disabled check), показать отсутствие retirement и restart; после accepted write применить reset до retirement, проверить no extra request/write, restart с исходного PC. Изолированные ветви не изменяют чистый архитектурный replay и исходные pins. Captured EXT03 scope ограничен сигналами controller; память/atomic acceptance требует независимой Host RAM model. Прежняя схема bus plan и лимиты; независимые full edge expectations нужны в CIRCT inspect. CPU/Host предоставляют pinned STA/NOP request/capture/image и SEM expectations, target owner serial calendar.
### FG-06/09/14 · Elastic compact paired EXT03 plan v2 · Proposed

Редактор Codex Core CLI, база `d38521f22770cca437ebddb990a4979229842ebe` tree `05e94df3dea2251b273f48f5be59a58435ce14fa`, локальный diff v1 paired capture. Файлы ElasticCoreCirctPair.cs, ElasticCoreCirctCapture.cs, CSharpHlsCompileService.cs, CSharpHlsProduceCommand.cs. Дополнительный --elastic-core-compact-plan true требует прежние paired plan flags и независимые expectations. Схема `circuitweave.elastic-core-circt-ext03-plan/v2` хранит scenarioContract (ports, clocked, clockContractText, clockedPair) и vectorCount, полный массив vectors остаётся только в independently pinned expectations до 8 MiB. Оба RTL и все pins прежние. Host reader восстанавливает полный scenario из contract и exact vectors, пересчитывает plan/clock/harness/driver, проверяет bound 2..4096 rising / 3..8191 samples. Смешанные v1/v2 поля отказывают. Inline receipt limit 512 KiB − 2 bytes. Host profile v1 закрепляет raw plan pin, cold reader сравнивает целый v2 report. Kernel owner поставляет ожидания и source/schedule, Host/Linux поставляет captures. Выполнение NotRun.
ReaderReady → WriterReady по исходникам Core для T29 reset-store profiles и FG-06/09/14 compact paired EXT03 plan v2. T29 сохраняет clean architecture replay, reset probe проверяет state/PC/A restart и boundary RAM acceptance. v2 producer выдаёт scenarioContract и vectorCount, Host reader восстанавливает полный scenario из independently pinned expectations и проверяет прежние digests. Release CLI BuildConfirmed (6352 предупреждения, 0 ошибок). Внешний запуск, cold-open и фактический обмен NotRun. [T29](../../TEST_TODO.md#fg-12t29--reset-store-profiles) · [EXT03](../../TEST_TODO.md#fg-060914--elastic-compact-ext03-plan-v2).
### T29/RW48 · FG-03/12/14 · Live Step independent RAM observation v1 · Proposed

Редактор Codex Core CLI, база `2bc3393f0b8612e1bad34b69b7bd3e1a125264da` tree `0ebd55b100b0654114e87583c8071a3d233bfc92`, локальный diff reset-store/compact EXT03/ROM. Файлы CpuLiveStepInspectCommand.cs, LiveCpuStepMemoryObservation.cs, Program.cs. `pipeline inspect-cpu-step-rtl` с уже закреплёнными --expected и --rtl-capture дополнительно принимает --memory-observation и SHA, до 1 MiB. Схема `circuitweave.live-cpu-step-memory-observation/v1` закрепляет attempt, request/input/snapshot/architectural expectation/profile/HWIR/native RTL/plan/clock/top, host/capture/expected SHA и initial/final image SHA, ordered accepted read/write events (risingEdge, kind, address, data), reset policy accept-on-enable-without-reset. Только reset-before-store/reset-after-store. Reader повторяет pre-edge Q из предыдущего high sample, acceptance при enable && !reset, exact actual image read, write once и final image SHA; controller raw capture независимо проходит ReplaySingle. Scope CandidateOnly. RAM/Host предоставляет отдельное наблюдение событий и образа, CPU/Host — исходный pinned 64 KiB и SEM input. Фактическое внешнее наблюдение и обмен NotRun.
### FG-10 · unsigned16 nearest-half-up-wrap · Proposed

Редактор Codex Core Contracts/Orchestration/Verification/CLI, база `2bc3393f0b8612e1bad34b69b7bd3e1a125264da` tree `0ebd55b100b0654114e87583c8071a3d233bfc92` с локальным diff reset-store/compact EXT03/ROM. Файлы FixedPointMultiplyProfiles.cs, FixedPointMultiplyProfile.cs, FixedPointPipelineReplay.cs, CSharpHlsCompileService.FixedPoint.cs, CSharpHlsProduceCommand.cs. Дополнительный `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-nearest-half-up-wrap --fixed-point-fraction 1..16` допускает точное UInt32 product + bias 2^(F−1) перед logical shift и unchecked UInt16 wrap. Source/BIR/HWIR проверяют typed add и constant, точную проводку и физический schedule, independent replay проверяет целочисленную формулу. Прежняя схема результата/expectations и pins сохраняется, rounding metadata half-up. Kernel owner поставляет pinned source, independent numeric vectors, target owner fixed schedule. Внешняя приёмка NotRun.

### T29/RW48 · FG-03/12/14 · CIRCT RAM observation v1 · Proposed

Редактор Codex Core CLI. Core 600cc585c276501cf8a290956779b190df493f26 tree c9433ae7c5d92edff9f9d3fa9de75dc439bf3d22, до этапа 15 правок документации и untracked audit-5-review.md. HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без изменений этого этапа. Core владеет CpuStepCirctCommand.cs, LiveCpuStepMemoryObservation.cs, Program.cs. RAM/Host владеет независимым наблюдением, Host/Linux парным receipt, CPU/Host STA-first входом, target owner серийным календарём. Для pipeline reopen-cpu-step-parity с прежними pins и reset-before-store либо reset-after-store предложен опциональный --memory-observation и --memory-observation-sha256. До 1 MiB, depth 16, 160000 tokens, до 4096 фронтов. circuitweave.live-step-circt-memory/v1 содержит receiptSha256, circtRtlSha256, circtInvocationSha256 и observation прежней circuitweave.live-cpu-step-memory-observation/v1. Вложенный rtlCaptureSha256 закрепляет точные UTF-8 bytes объекта result.circt канонического receipt, hostProfileSha256 и expectedSha256 относятся к паре. Native CLI без изменений. Требуются реальные pins и оба независимых RAM захвата событий и SHA образа для двух границ reset. CandidateOnly, обмен NotRun.

### T29/RW48 · FG-03/12/14 · CIRCT RAM observation v1 · ReaderReady

Редактор Codex Core CLI, ревизии и границы из Proposed выше. Локальные Git blobs CpuStepCirctCommand.cs 07349985cf5f664e80d2d59e1a05a51abc259d79, LiveCpuStepMemoryObservation.cs 68352140aa823da2b0f8ccceff416b397c08a295, Program.cs 543b2cfb0a256af85a2a5c3498266cd5f4d6e40f. SourceReviewed от BindCpuWindowCapture и ExtractLiveCpuStep через ObserveWithBusPlan, независимые expected и ClockedParityReceipt.Read до CheckCirct. Только после проверки канонического receipt и обеих симуляций reader связывает RAM с CIRCT. С наблюдением результат circuitweave.live-step-parity-replay/v2 с circtMemoryObservation, без него остаётся v1. Расхождение binding даёт T29-LIVE-STEP-CIRCT / T29-LIVE-STEP-MEMORY, exit 2. Scope CandidateOnly. SDK 11.0.101, dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, BuildConfirmed, 6353 предупреждения, 0 ошибок. WriterReady и Integrated не заявлены. Входы CPU/Host, target, RAM/Host и Host/Linux из Proposed отсутствуют, исполнение, повторное открытие и обмен NotRun. [Очередь](../../TEST_TODO.md#t29--independent-ram-observation).

### T29/RW48 · FG-03/06/12/14 · RAM retirement v1 · Proposed

Редактор Codex Core CLI, Core 600cc585c276501cf8a290956779b190df493f26 tree c9433ae7c5d92edff9f9d3fa9de75dc439bf3d22. Локально поверх CIRCT RAM observation v1 ReaderReady и предыдущей документации. HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без изменений пакета. Файлы LiveCpuStepMemoryObservation.cs и Program.cs. Для pipeline inspect-cpu-step-rtl и pipeline reopen-cpu-step-parity с --expected, --memory-observation и отдельными SHA добавить профили sta-nop, busy-start, parity-reset, store-stall, post-store-response. Прежние схемы observation и CIRCT envelope v1, лимиты 1 MiB, 4096 фронтов, 2…64 кадра. RisingEdge остаётся физическим индексом с нуля, read latency 0…30 отсчитывается по enabled без reset. CPU/Host предоставляет STA-first capture, 64 КиБ и независимые ожидания по кадрам, target owner серийный календарь, RAM/Host отдельные события и итоговый SHA, Host/Linux захваты. Задача Core reader — связать однократное принятие store и версию образа с каждым retirement. Фактических входов для обмена нет.

### T29/RW48 · FG-03/06/12/14 · RAM retirement v1 · ReaderReady

Редактор Codex Core CLI. Ревизии и pins по Proposed. Git blobs LiveCpuStepMemoryObservation.cs e08304140fa444cf509a03c0d4cdd8fd9a96a27d, Program.cs a4d512e562de516e9d9b51bd9b0f3e291d7b6e09. Оба reader используют CheckCore. Физический risingEdge задаёт точку принятия, enabled slot задаёт срок ответа и исправляет случай с положительной latency и hold даже в двух прежних reset-store профилях. Для пяти полных профилей сверяются независимые чтения, однократная запись каждой STA, PC, ordinal и цепочка SHA на каждом retirement. Ошибка контракта T29-LIVE-STEP-MEMORY. Профиль post-store-response учитывает дополнительный ответ только в первом кадре. SourceReviewed и Release CLI BuildConfirmed. CPU/Host, RAM/Host, target owner и Host/Linux пока не предоставили закреплённый комплект одной попытки. [Проверки](../../TEST_TODO.md#t29rw48--ram-retirement-v1) NotRun, CandidateOnly, WriterReady и Integrated не заявлены.

### FG-11/15/16 · Core · ROM и Roslyn · SourceReviewed

Редактор Codex Core. База Core 600cc585c276501cf8a290956779b190df493f26 tree c9433ae7c5d92edff9f9d3fa9de75dc439bf3d22 с локальным T29 и документацией. Межпроектные схемы без изменений. CIRCT RomDecisionPlan.cs f798aa74b551cd71bbdeed37528d7c5634378aed проверяет все слова перед выбором scaled XOR, потребитель RomHwirExpansion. Roslyn ImmediateStaticDelegate.cs f4a9f8a0993cc9b778045bb631dee43fbc0553cd связывает sibling caller в одном владельце для immediate и direct. OwnedConstantLookup.cs b9bbc9b536f8f72d4f67cde9ac4d174138d70e04, OwnedConstantLookup.Shape.cs 1454ebd6486d1e0eea7e160e0711e44c13d080a1, OwnedConstantLookup.FreshBoundedArray.cs 484220f9068f1224f9a7935d2467a266657e06fa допускают Int64 внешней длины проверенной ступенчатой таблицы. Потребители — closure, BehavioralScalarExpressionLowerer и независимый source verifier. SDK 11.0.101, dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly, 2125 предупреждений, 0 ошибок. Исполнение, CLR и RTL NotRun. Входы и владельцы в очереди [FG-11](../../TEST_TODO.md#fg-11--scaled-xor-rom), [FG-15](../../TEST_TODO.md#fg-15--immediate-sibling-delegate), [FG-16](../../TEST_TODO.md#fg-16--jagged-outer-int64).

### T29/RW48 · FG-03/12/14 · RAM response probes v1 · Proposed

Редактор Codex Core CLI. Core 600cc585c276501cf8a290956779b190df493f26 tree c9433ae7c5d92edff9f9d3fa9de75dc439bf3d22, HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373. Локально поверх RAM retirement v1 и FG-11/15/16, документации и начатого OwnedConstantLookup.Jagged.cs. Core владеет LiveCpuStepMemoryObservation.cs и Program.cs. Добавить reset-stale-fetch, missing-fetch-response, unsupported-opcode, unsolicited-response, early-high-response, late-high-response к pipeline inspect-cpu-step-rtl и pipeline reopen-cpu-step-parity с --expected, --memory-observation и отдельными SHA. Схемы native observation и CIRCT envelope v1 без изменения, 1 MiB, до 4096 фронтов, исходный образ 65536 байт. Events отражают только принятые запросы по pre-edge Q при enable без reset. Введённые ошибочные ответы относятся к контроллеру и не являются данными RAM. Нужны независимые события и SHA от RAM/Host, STA-first SEM и ожидания от CPU/Host, календарь от владельца цели и захваты от Host/Linux. CandidateOnly.

### T29/RW48 · FG-03/12/14 · RAM response probes v1 · ReaderReady

Редактор Codex Core CLI. Во время работы база сменилась с Proposed на ccd68cf70e46aac7def879c031fb38c7cd0dc08b tree 96c2273e0da953c9ff3069fe230552df96586cb9, куда вошли прежний diff, Proposed и начатый jagged reader. Семь production blobs после Release-сборки совпадают с 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3. HB и Studio по Proposed. LiveCpuStepMemoryObservation и Program подключают шесть дополнительных профилей в обоих CLI reader. Внешний журнал сверяется по pre-edge Q и образу. В fault-сценариях последний fetch ещё не принят. В reset-stale-fetch первое принятое чтение сохраняется в журнале, после второго reset проверяются штатные кадры. Ошибка T29-LIVE-STEP-MEMORY, exit 2. SourceReviewed и Release CLI BuildConfirmed, SDK 11.0.101, 6354 предупреждения, 0 ошибок. CandidateOnly. Нет независимых комплектов CPU/Host, RAM/Host, target и Host/Linux из Proposed. WriterReady и Integrated не подтверждены. [Приёмка](../../TEST_TODO.md#t29rw48--ram-response-probes-v1) NotRun.

Для того же набора ревизий Core CIRCT RomDecisionPlan и RomHwirExpansion передают проверенные маски AND и OR в scalar, clocked и hierarchical lowering. Roslyn OwnedConstantLookup, OwnedConstantLookup.Jagged и BehavioralScalarExpressionLowerer допускают Int64 длину выбранной строки с Int32 адресом. Внешние схемы без изменений. Независимые CLR и RTL наблюдения запрошены у владельца kernel и Host/Linux для [FG-11](../../TEST_TODO.md#fg-11--rom-address-masks) и [FG-16](../../TEST_TODO.md#fg-16--jagged-row-int64).

### FG-10/T06 · signed16-nearest-ties-positive-wrap · Proposed

Редактор Codex Core. Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения только очередь, матрица и handoff предыдущего этапа. Владение Core FixedPointMultiplyProfiles.cs, FixedPointMultiplyProfile.cs, FixedPointPipelineReplay.cs, CSharpHlsCompileService.FixedPoint.cs и CSharpHlsProduceCommand.cs. Дополнительный явный профиль csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile signed16-nearest-ties-positive-wrap --fixed-point-fraction F. Схема cw.fixed-point-mul-result/v1, rounding NearestTiesPositive, F 1…15, два Int16, точный Int32 product + 2^(F−1), арифметический сдвиг, unchecked Int16. Kernel owner передаёт независимые request, vectors и SHA, target owner schedule и SHA, Host/Linux producer pins и RTL capture. Прежние режимы сохранены, CandidateOnly, обмен NotRun.

FG-10/T06 signed16-nearest-ties-positive-wrap · ReaderReady по исходникам Core на базе Proposed. Admission проверяет тип Add и константы, replay использует независимые Int64 quotient/remainder и направление tie. HB 4668d3c5d703f5174e45fc088645304fa18f500d и Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без изменений пакета. Редактор Codex Core.

### FG-10/T06 · signed16-nearest-ties-positive-wrap · WriterReady

Редактор Codex Core. Ревизии по Proposed. Reader и явный writer подключены по исходникам, прежние профили сохранены. Сумма и сдвиг Int32, независимый replay использует Int64 DivRem. Неверный тип, bias или связь операций дают FG10-FIXED-MUL при admission. С тем же комплектом Core подключены FG-11 masked XOR ROM и FG-16 fresh row totality. Release CLI BuildConfirmed, SDK 11.0.101, 6355 предупреждений, 0 ошибок. CandidateOnly. Обмен, CLR, внешнее исполнение и квалификация NotRun, Integrated не подтверждён. Входы и владельцы в [очереди](../../TEST_TODO.md#fg-10--signed16-nearest-ties-positive-wrap). Git blobs сборки

- src/CircuitWeave.Backend.Circt/RomDecisionPlan.cs b5079c85b1acad61104209d4603f6c945f78d42e
- src/CircuitWeave.Backend.Circt/RomHwirExpansion.cs c00529307ead735da51b5ffb4bd833a6e8e7a63f
- src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs bd2ce78e958b8a04316690ffdaa6ffc9fa9bdeef
- src/CircuitWeave.Cli/CSharpHlsProduceCommand.cs 2a96240524cca70bf2ac2fa7ae03708b7bec6cc1
- src/CircuitWeave.Contracts/FixedPointMultiplyProfiles.cs f2820c9fa89da856a73d97fdfb3604c5251a8bb4
- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 268436c0db117932cb58adc64c94e2e3f285fd0a
- src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs 04790352f9bed4291ad80d2892925ed68033c2ae
- src/CircuitWeave.Verification/FixedPointPipelineReplay.cs 74cd2b84aecad451156a0dc1bfcb9a3fabead56d

### FG-08/09 · Dual elastic coverage v1 · Proposed

Редактор Codex Core. База 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения FG-10/11/16 и план. HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без изменений. Core владеет DualElasticTransferReplay.cs, CSharpHlsCompileService.cs, CSharpHlsCompileService.DualElasticReplay.cs и CSharpHlsProduceCommand.cs. Дополнительный --dual-elastic-require-coverage true в csharp-hls produce --result-format elastic-dual-v1 требует закреплённые export, expectations, trace и SHA. Схемы без изменений, 2 экземпляра, до 65536 фронтов, EXT03 до 4096. Требуются отдельные stalls при принятии соседом, удержание общего выхода каждого тега, reset с потерей и последующее завершение каждого worker, конкуренция и полный drain. Kernel owner передаёт независимые очереди, Host/Linux — захват и pins. CandidateOnly.

### FG-08/09 · Dual elastic coverage v1 · ReaderReady

Редактор Codex Core. Ревизии по Proposed. Replay сверяет непрерывную последовательность ordinal от shared к выходным слотам и ядру каждого worker после каждого фронта. FG-08/09-CONSERVATION означает нарушение порядка или количества. CLI после replay проверяет опциональное покрытие перед обычным результатом и EXT03, отказ FG-08/09-COVERAGE. Обязательные признаки не распространяются на вызов без флага. Writer формата трассы не изменялся. Release CLI BuildConfirmed, 2179 предупреждений, 0 ошибок. CandidateOnly. Нет независимых очередей kernel owner и Host/Linux capture, [приёмка](../../TEST_TODO.md#fg-0809--dual-elastic-coverage-v1) NotRun. Git blobs после сборки

- src/CircuitWeave.Backend.Circt/RomDecisionPlan.cs b5079c85b1acad61104209d4603f6c945f78d42e
- src/CircuitWeave.Backend.Circt/RomHwirExpansion.cs c00529307ead735da51b5ffb4bd833a6e8e7a63f
- src/CircuitWeave.Cli/CSharpHlsCompileService.DualElasticReplay.cs 9a3ad4f47259b5622fbfaa0754e708a5e40e0b83
- src/CircuitWeave.Cli/CSharpHlsCompileService.FixedPoint.cs bd2ce78e958b8a04316690ffdaa6ffc9fa9bdeef
- src/CircuitWeave.Cli/CSharpHlsCompileService.cs e5469c997b2146f2dee81d9b3a588a635ac77ba4
- src/CircuitWeave.Cli/CSharpHlsProduceCommand.cs dfccb89979dff28685915fbb4badc35c1333e9b2
- src/CircuitWeave.Contracts/FixedPointMultiplyProfiles.cs f2820c9fa89da856a73d97fdfb3604c5251a8bb4
- src/CircuitWeave.Frontend.Roslyn/Behavioral/OwnedScalarExpressions.cs 268436c0db117932cb58adc64c94e2e3f285fd0a
- src/CircuitWeave.Orchestration/DualElasticTransferReplay.cs 258e922c3aea58b24f3495de8c801ff085810bd2
- src/CircuitWeave.Orchestration/FixedPointMultiplyProfile.cs 04790352f9bed4291ad80d2892925ed68033c2ae
- src/CircuitWeave.Verification/FixedPointPipelineReplay.cs 74cd2b84aecad451156a0dc1bfcb9a3fabead56d

### FG-08/09 · Dual distinct roots v1 · Proposed

Редактор Codex Core Orchestration. Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения FG-10/11/16 и dual coverage. Core владеет DualElasticWorkers.cs, DualElasticTransferReplay.cs и DualElasticRootPair.cs. SDK DualElasticRootPair.CreateAsync принимает две независимо выданные fixed RTL compilation с разными RootId, их compiler domains и 0…16 выходных стадий, одинаковые порты и разные имена модулей. Общий ресурс — один выходной слот с round-robin. Каждый worker хранит собственные request/snapshot, HWIR/RTL и wrapper pins. Replay по двум планам до 65536 фронтов. Старый CLI elastic-dual-v1 без изменения. Kernel owner передаёт независимые очереди и две закреплённые сборки, Host/Linux — захват пяти модулей. Общей попытки Host и shared RAM нет.

### FG-08/09 · Dual distinct roots v1 · ReaderReady

Редактор Codex Core Orchestration. Ревизии по Proposed. SDK replay использует отдельные глубины и одинаковые ordered ports. DualElasticRootPair.CreateAsync связывает два результата fixed RTL через LowerElasticAsync или LowerBufferedElasticAsync с двумя wrapper и общим DualElasticWorkers.Wrap. Корни и invocation различны. Сохраняются обе копии core RTL и pins, wrapper и топология. Release CLI BuildConfirmed, 2190 предупреждений, 0 ошибок. Штатный CLI v1 и EXT03 остаются для двух экземпляров одного worker. Отсутствуют независимые очереди от kernel owner и Host/Linux захват пяти модулей. Обмен, исполнение, общий RAM и квалификация не подтверждены. [Очередь](../../TEST_TODO.md#fg-0809--dual-distinct-roots-v1). Git blobs этапа

- DualElasticRootPair.cs 25e8509ac4a5fbffc273c2a0242553849deec63d
- DualElasticTransferReplay.cs a78feedcb4f041ee812f94b6f5c2e73fd6818834
- DualElasticWorkers.cs c94266f02c4936f62aea044657a15ec755e9d086

### FG-08/09/14 · Dual root EXT03 v1 · Proposed

Редактор Codex Core. База 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения dual roots, coverage, FG-10/11/16 и план. HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373 без изменений пакета. Файлы Core DualElasticRootPair.cs, DualElasticTransferReplay.cs, DualElasticPairRtl.cs, CSharpHlsCompileService.DualElasticExt03.cs и CSharpHlsCompileService.DualRootExt03.cs. SDK ExportDualRootIdentity и InspectDualRootExt03. Новый cw.dual-root-identity/v1 содержит идентификатор композиции, два упорядоченных RootId с invocation и точным handshake каждого, top module/SHA и общий RTL SHA. Прежние dual expectations, trace, vectors, EXT03 plan и capture v1 связаны через export SHA. Пять модулей до 8 MiB, 5…4096 фронтов, до 64 портов. Владелец kernel передаёт независимые очереди и vectors, Host/Linux закрепляет attempt, identity, trace, profile и capture. CandidateOnly.

FG-08/09/14 Dual root EXT03 v1 · ReaderReady по коду Core на ревизиях Proposed. Редактор Codex Core CLI. InspectDualRootExt03 сверяет закреплённый ID композиции, канонические байты identity, обе исходные invocation и handshake, top/RTL SHA, затем независимые expectations/trace и post-edge обеих глубин до общего EXT03 reader. Формат плана Host без изменения.

### FG-08/09/14 · Dual root EXT03 v1 · WriterReady

Редактор Codex Core. Ревизии по Proposed. ExportDualRootIdentity выпускает до 1 MiB канонического JSON. После проверки identity и обеих очередей InspectDualRootExt03 строит прежний cw.dual-elastic-ext03-plan/v1 для CaptureDualElasticRtlAsync и сверяет повторно предъявленный захват через ReplaySingle. SDK-only. CLI elastic-dual-v1 сохраняет прежний профиль. Release CLI BuildConfirmed, 2193 предупреждения, 0 ошибок. CandidateOnly. Нет независимых очередей kernel owner и Host/Linux захвата пяти модулей, фактическое открытие и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-080914--dual-root-ext03-v1). Blobs этапа

- Orchestration/DualElasticPairRtl.cs 797b7c9048b89eb7a1a8c99ecb0210065967b558
- Orchestration/DualElasticRootPair.cs 0235a49da3ba182077c8fa6bb8b4e82cbe8631e2
- Orchestration/DualElasticTransferReplay.cs aee77878b97fffdd41d0ece2faa4f26d71c0e7bc
- Cli/CSharpHlsCompileService.DualElasticExt03.cs f82afadd9f0430a76eef46db928648e3ae04275f
- Cli/CSharpHlsCompileService.DualRootExt03.cs ee487fb7e8bfc481cf6eb60e4995231204805f26

### FG-08/09/14 · Dual root CLI v1 · Proposed

Редактор Codex Core CLI. Core 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, HB 4668d3c5d703f5174e45fc088645304fa18f500d, Studio af339ae12977c6fcb56a3b25c65c63a3f19c9373. Локальный diff двух SDK roots, EXT03, FG-10/11/16, документация. Program.cs, CSharpHlsCompileService.cs и CSharpHlsCompileService.DualRootCommand.cs принадлежат Core. csharp-hls dual-root-export и dual-root-inspect принимают --composition и --composition-sha256. cw.dual-root-request/v1 до 64 KiB, invocation, topModule, producerImageSha256, producerSourceSnapshotSha256, first и second с request, requestSha256, schedule, scheduleSha256, workspace, outputStages 0…16. Два обычных fixed RTL stop в одной команде. Выход cw.dual-root-identity/v1 и прежний dual EXT03 plan или inspection. Для inspect обязательны четыре пары --dual-elastic-export/expectations/trace/vectors и SHA, опционально host и capture с pins. Kernel owner поставляет два запроса и эталон, Host/Linux закрепляет composition, tool pins и захват пяти модулей. Публикация исключена.
FG-08/09/14 Dual root CLI v1 · ReaderReady. Редактор Codex Core CLI, ревизии Proposed. Строгий reader composition и уже подключённый SDK reader проверяют pins до публикации stdout.
Уточнение Proposed FG-08/09/14 Dual root CLI v1. Редактор Codex Core CLI, ревизии без изменений. Дополнительно CSharpHlsCompileService.DualRootExt03.cs. Для CLI identity cw.dual-root-identity/v2 обязательна compositionSha256 по точным байтам manifest, включая schedule и producer pins. SDK v1 сохраняет прежние байты и отдельный reader. Остальные схемы прежние.

### FG-08/09/14 · Dual root CLI v1 · WriterReady

Редактор Codex Core CLI, ревизии по Proposed. Общий reader различает SDK identity v1 и CLI v2 по профилю и SHA манифеста. После проверки двух RTL stop внутри активных compiler sessions CLI выпускает v2 или заново строит пару для EXT03. Экспорт и инспекция пишут UTF-8 без добавленного LF. CandidateOnly. Release CLI BuildConfirmed, 954 предупреждения, 0 ошибок. Нет независимого комплекта kernel/target и Host/Linux capture, повторный запуск и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-080914--dual-root-cli-v1). Git blobs этапа

- Program.cs b0bd2f3c5964a614172d0bb227696aa2d0fff377
- CSharpHlsCompileService.cs efccc07812267bead2234b5f65429c97c92d2dab
- CSharpHlsCompileService.DualRootCommand.cs bfaf8f6520e9c769ff00b06ab21b23d2f6ba9cd6
- CSharpHlsCompileService.DualRootExt03.cs 2feca0075d54dd2e3d59f5e7dce48e63bda7203d

### FG-08/09/14 · Dual root coverage and slot v1 · Proposed

Редактор Codex Core CLI. База 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения dual roots SDK/CLI, coverage, FG-10/11/16 и план. HB и Studio без изменений пакета. Файлы CSharpHlsCompileService.DualElasticReplay.cs, DualElasticExt03, DualRootCommand, DualRootExt03 и Program.cs. Для csharp-hls dual-root-inspect вводится опциональный --dual-elastic-require-coverage true как в elastic-dual-v1. В обоих EXT03 reader сверять физические регистры тега и payload при out_valid=0, включая sync reset. Схемы и pins неизменны, 5…4096 фронтов. Kernel owner поставляет независимые очереди, Host/Linux — vectors и захват. CandidateOnly.
FG-08/09/14 Dual root coverage and slot v1 · ReaderReady. Редактор Codex Core CLI, база Proposed. Общий reader сверяет регистры при invalid и принимает только true при явном запросе покрытия.

FG-08/09/14 Dual root coverage and slot v1 · WriterReady. Редактор Codex Core CLI. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 плюс локальный diff Proposed. Git blobs CSharpHlsCompileService.DualElasticReplay.cs 69d82513d4c8718005c8bc549b85d8d41b923fd8, CSharpHlsCompileService.DualElasticExt03.cs 7d196fac3d71cd1e27673b7b6dadaecffc42b96a, CSharpHlsCompileService.DualRootCommand.cs fb6d641fcba5b6724b57e5af4dd0a13e27c447a1, CSharpHlsCompileService.DualRootExt03.cs 42c217f1c217b8ce3554f6f605ca7743b2cfbd0b, Program.cs 1bb0bef7df3bdef5cb9affe3f2f23be2675926ce. csharp-hls dual-root-inspect --dual-elastic-require-coverage true, отказ FG-08/09-COVERAGE при неполном покрытии. CLI отклоняет неверный TopModule и cw_ext03_tb до компиляции с exit 2. Первый warmup показывает только post-reset, далее low/high. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly повторно 0 ошибок, 0 предупреждений (incremental). CandidateOnly, обмен и cold-open NotRun. Нужны независимые FIFO от kernel owner и точный захват Host/Linux с pins. [Очередь](../../TEST_TODO.md#fg-080914--dual-root-coverage-and-slot-v1).
### FG-08/09/14 · Dual root module admission v1 · Proposed

Редактор Codex Core CLI, база и локальный diff предыдущего WriterReady. Только CSharpHlsCompileService.DualRootCommand.cs. Для csharp-hls dual-root-export и dual-root-inspect с --composition и --composition-sha256 проверить два retained-schedule/v1 (до 1 MiB каждый, SHA и request pin), пять различных имён без cw_ext03_tb, передать те же bytes в CompileCoreAsync. Без смены DTO, pins и схем. Host/Linux capture и независимые ожидания kernel owner отсутствуют.
FG-08/09/14 Dual root module admission v1 · ReaderReady. Редактор Codex Core CLI. Уточнение списка файлов Proposed — также CSharpHlsCompileService.Elastic.cs и CSharpHlsCompileService.cs. ValidElasticOptions и ReadSchedule требуют ровно один источник (путь или OwnedSchedule) с обязательным SHA.

FG-08/09/14 Dual root module admission v1 · WriterReady. Редактор Codex Core CLI. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, blobs CSharpHlsCompileService.DualRootCommand.cs b001af6f080679210bb48890575359204c8a0283, CSharpHlsCompileService.Elastic.cs a7422dfaf3f30f0a245d3f3b19986bc5de92edf9, CSharpHlsCompileService.cs ecfd0931c425863cf9ed95910fea4ec6fadd8edf. Обе команды передают artifact.Bytes из ReadSchedule в CompileCoreAsync после проверки имён, иначе FG-DUAL-ELASTIC / exit 2. Порты и выданные планы сверяет DualElasticPairRtl.Assemble. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly — 954 предупреждения, 0 ошибок. CandidateOnly, runtime и обмен NotRun. Входы и владельцы по Proposed. [Очередь](../../TEST_TODO.md#fg-080914--dual-root-module-admission-v1).
### FG-10/T06 · Fixed-point independent oracle

Редактор Codex Core Numeric/FU. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения пяти fixed-point профилей и replay. FixedPointPipelineReplay.cs blob 26e14d2315afa3c53974bff3c11488b49ef5e0d0. В csharp-hls produce --result-format fixed-point-mul-v1 с pinned vectors все пять профилей используют Int64 DivRem. FG10-FIXED-REPLAY различает расхождение valid, арифметики и pinned vector, указывает фронт. Потребитель Core CLI cw.fixed-point-inspection/v1, CandidateOnly. Release CLI с --no-restore — 3936 предупреждений, 0 ошибок. SourceReviewed и BuildConfirmed, acceptance/RTL NotRun. Для приёмки нужны закреплённые CLR-векторы владельца kernel, расписание владельца цели и RTL capture Host/Linux. [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-independent-oracle).
### T36/RW54 · Guarded RAM probe port names

Редактор Codex Core CLI. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения других FG по git status. GuardedRamRtlInspectCommand.cs blob bfcce80c286e99477af3085d77d3ac59ede56928. Общий reader prepare/inspect для native и CIRCT parity использует точный набор cw_write_N выбранного банка (1…16 ячеек). При отсутствующем или неоднозначном native result типизированный отказ CLI с причиной. Схемы и pins прежние. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. SourceReviewed, BuildConfirmed, CandidateOnly, acceptance NotRun. Состояние Q после фронта требует отдельного наблюдения от Host/Linux. Четыре захвата и независимые vectors остаются входами приёмки, mapped netlist и отчёт привязки — входами проверки sharing. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-probe-port-names).
### T36/RW54 · FG-07/11/14 · Bank observation v1 · Proposed

Редактор Codex Core CLI. Core HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения reader имён probe и другие FG по git status. Core владеет GuardedRamRtlInspectCommand.cs, GuardedRamCirctParityCommand.cs, GuardedRamBankObservation.cs и Program.cs. Host/Linux владеет внешним наблюдением Q. csharp-hls inspect-guarded-ram-circt-probe-parity с парой --bank-observation и --bank-observation-sha256. Опциональный документ circuitweave.ram-guarded-bank-observation/v1 до 2 MiB. Plan SHA связывает банк и четыре сценария. Для каждой стороны обязательны raw capture SHA, RTL SHA, tool invocation SHA и массив post-edge снимков в порядке ячеек, 1…16 байт на фронт до 4096. Reset берётся из pinned HWIR. События проходят прежнюю проверку с независимыми stores до сверки Q. Reader сообщает совпадение предъявленных снимков. Для запуска и custody нужен Host/Linux источник фактического Q и исходные закреплённые vectors владельца kernel. Схемы plan/capture v1 остаются прежними.
T36/RW54 Bank observation v1 · ReaderReady. Редактор Codex Core CLI. База Proposed плюс blobs GuardedRamRtlInspectCommand.cs 8dd849512707583b98afd83ee297ea5750f68e31, GuardedRamCirctParityCommand.cs 7e8fcb7b090c06689acd1ce1a43ed51b2869be84, GuardedRamBankObservation.cs 36a8ee2f9695b01aa9a918ea4befb385fcd37a28, Program.cs 4d0e2caa8e79627d93c413dd05cf60e4c878bf93. Reader после сверки четырёх captures сравнивает каждый postEdge с моделью из точного reset HWIR и принятых write events. При подмене стороны, pins, числа фронтов или байта отказывает FG14-GUARDED-BANK. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. CandidateOnly. Host/Linux writer и фактический обмен NotRun. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-bank-observation-v1).
### T36/RW54 · FG-07/11/14 · Probe waveforms v1 · Proposed

Редактор Codex Core CLI/Verification. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3 плюс локальный ReaderReady Bank observation и параллельные FG. Core владеет ClockedParityObservation.cs, IcarusVectorSimulationProvider.cs, GuardedRamCirctParityCommand.cs, CSharpHlsCompileService.GuardedRamCirctParity.cs, GuardedRamBankObservation.cs и Program.cs. Явный --probe-vcd true для prepare/inspect-guarded-ram-circt-probe-parity. SDK overload по approved Linux bridge запрашивает vcd для всех четырёх RTL и возвращает точные waveform bytes (до 4 MiB на запуск) рядом с capture receipts. Cold reader связывает harness digest, report, waveform pin и отдельный bank observation. Нужен Host/Linux для capture и закреплённого извлечения Q. При отсутствии флага прежний профиль без waveform.
T36/RW54 Probe waveforms v1 · ReaderReady. Редактор Codex Core CLI/Verification. CLI проверяет vcd harness и точные pins, а bank observation связывает свой waveformSha256 с observation.

T36/RW54 Probe waveforms v1 · WriterReady. Редактор Codex Core CLI/Verification. База Proposed, blobs ClockedParityObservation.cs 12a51642bc7ba5f4e0bec5c2c25b4f8c625a8d44, GuardedRamCirctParityCommand.cs a2a232c86415e961bdc4120dc7f453acde88ada3, CSharpHlsCompileService.GuardedRamCirctParity.cs f8a4e7c90029663d0096a8ec875ca563a9f779d6, GuardedRamBankObservation.cs 96e71562f6a1685b0404cfa12e0e7dfd8b5bee4a, Program.cs 7cf15f393faae6a335fc8b364242208e06664fe9, IcarusVectorSimulationProvider.cs 0cfa01f124fa40c315699e4e0a3190d58ee0a9bc. captureVcd: true возвращает четыре SHA-проверенных .vcd в дополнение к четырём JSON captures. UTC и абсолютные пути в VCD не нормализуются. Release CLI с --no-restore — 573 предупреждения, 0 ошибок. CandidateOnly. Обмен, извлечение и приёмка NotRun. Нужен Host/Linux запуск и закреплённая привязка Q к физическим именам для четырёх RTL. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-probe-waveforms-v1).
T36/RW54 Probe waveforms v1. Редактор Codex Core CLI. Уточнена справка prepare, Program.cs blob 5a4ffeb362341d7a475ef1e67c29c8a959937fde. Итоговый Release CLI — 954 предупреждения, 0 ошибок.

### T36/RW54 · FG-07/11/14 · Bank VCD map v1 · Proposed

Редактор Codex Core CLI. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные ReaderReady Bank observation, WriterReady Probe waveforms и параллельные FG. Core владеет GuardedRamBankObservation.cs, GuardedRamBankVcd.cs, GuardedRamCirctParityCommand.cs и Program.cs. Штатный inspect-guarded-ram-circt-probe-parity --probe-vcd true с --bank-waveform-map, четырьмя --<side>-vcd и собственными SHA каждого файла. circuitweave.ram-guarded-bank-vcd-map/v1 закрепляет plan, выбранный bank, RTL каждой стороны и упорядоченные полные пути Q. Карта до 32 KiB, VCD до 4 MiB на сторону, 1…16 восьмибитных ячеек и до 4096 фронтов. Сверка после обновлений каждого момента стимулов с проверкой чередования clock. Host/Linux предоставляет фактические waveforms и map по pinned RTL. Предыдущий режим sidecar поддерживается отдельно.
T36/RW54 Bank VCD map v1 · ReaderReady. Редактор Codex Core CLI. База Proposed плюс blobs GuardedRamBankVcd.cs 35d8ad449c35b62d8d5122634d9884914b6d9e30, GuardedRamBankObservation.cs 199038ab4571e59642f6e0c86ed28531fc6898da, GuardedRamCirctParityCommand.cs afccdf29ee8a5fbaea027c6c2b0c5f015c2f5b35, Program.cs 47e16026824d6f40dd8fcb236b0a536e3b71fd2c. Reader привязывает VCD pins к проверенным captures, проверяет 1 ps timescale и settled Q в каждом 1 ns stimulus slot. Native пути фиксированы, CIRCT пути предъявляет Host/Linux с exact RTL pin. Oracle общий с bank observation. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. CandidateOnly, обмен и приёмка NotRun. Входы Host/Linux — VCD и карта реальных Q четырёх RTL, владелец kernel — independent vectors. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-bank-vcd-map-v1).
T36/RW54 Bank VCD map v1 · ReaderReady. Редактор Codex Core CLI. Уточнение без смены схемы. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, GuardedRamBankVcd.cs blob 389bc7881a7f9cf3dbec5834415d73ff8c87de4a. csharp-hls inspect-guarded-ram-circt-probe-parity с --probe-vcd true и --bank-waveform-map сравнивает top-level входы с планом и выходы VCD с проверенным stdout capture на всех интервалах, затем сверяет Q. FG14-GUARDED-BANK-VCD при несовпадении портов. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. CandidateOnly, фактический обмен NotRun. Host/Linux предоставляет четыре точных VCD/receipts и подтверждённую карту CIRCT Q. [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-vcd-port-reconciliation).
### FG-16 · Fresh bounded array helper totality

Редактор Codex Core Roslyn. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, OwnedScalarExpressions.cs blob d83521359e0ce27597e8f096327797b37a7e53a3, локальные изменения предыдущего fresh row и других FG по git status. Штатный csharp-hls produce использует Total при подготовке Select. Fresh shape и reads допускаются по существующему доказательству extent 0…256 и index внутри положительной минимальной длины. Total отдельно проходит каждый операнд. Typed scalar lowering прежний. Release CLI с --no-restore — 1171 предупреждение, 0 ошибок. CandidateOnly, acceptance NotRun. Владелец kernel передаёт независимые CLR vectors, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16--fresh-bounded-array-helper-totality).

### G0/P15 · Execution packages index

Редактор Codex Core. Тот же HEAD/tree, локальная новая страница 07_EXECUTION_PACKAGES.md blob fa48ee7d0a583bdf734388ab616528c95b8c8457, обновлена ссылка в roadmap README. Проверены восемь целей ссылок этой страницы. Штатный P15 NotRun. Core CI/P15 владеет повтором и полным логом, CPU/HB binding owner — утверждёнными manifest/lock для CPU source. [Очередь](../../TEST_TODO.md#g0p15--execution-packages-index).
### FG-11 · Shifted masked XOR ROM

Редактор Codex Core CIRCT. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения прежнего Masked XOR и других FG по git status. Blobs RomDecisionPlan.cs aeee87d23dd99c303052c029cbc72d7fe5737e41, RomHwirExpansion.cs eb3d068a16e3dd53fe9625e0cf3938163a47f879. RomDecisionPlan проверяет каждое слово и выбирает basis XOR ((index AND selector) shift s) только при меньшем числе узлов. RomHwirExpansion сохраняет исходный unsigned guard, масштабирует результат маски внутри ширины слова и передаёт узлы в scalar, clocked и hierarchical CIRCT lowering. При неприменимой формуле сохраняется штатный план, превышение лимита даёт типизированный отказ HWC0702/HWC0712 или отказ контекста lowering. Release CLI с --no-restore — 73 предупреждения, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner передаёт pinned request/CLR oracle, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#fg-11--shifted-masked-xor-rom).
### T29/RW48 · FG-03/06/12/14 · Paired RAM observation v1 · Proposed

Редактор Codex Core CLI. Core HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения FG-11, FG-16, T36 и других задач по git status. Core владеет LiveCpuStepMemoryObservation.cs, CpuStepCirctCommand.cs и Program.cs. На pipeline reopen-cpu-step-parity с прежними pins и --memory-observation добавить opt-in --native-memory-observation с отдельным SHA. Native envelope circuitweave.live-step-native-memory/v1 содержит receiptSha256, nativeRtlSha256, nativeInvocationSha256 и observation v1 с SHA canonical native capture из receipt. CIRCT envelope прежний. Оба JSON до 1 MiB и 160000 tokens, исходный RAM 64 KiB, latency C554 0…30 и до 4096 фронтов. Результат с двумя observations использует circuitweave.live-step-parity-replay/v3. RAM/Host владеет независимыми событиями и SHA образа для каждой реализации, CPU/Host — signed inputs SEM, владелец цели — календарь, Host/Linux — захват и custody. Нужны оба набора точных bytes для сквозной приёмки.
T29/RW48 Paired RAM observation v1 · ReaderReady. Редактор Codex Core CLI. База Proposed плюс blobs LiveCpuStepMemoryObservation.cs e9fc05f653f792876fdbcf017dc0ad09adf4963e, CpuStepCirctCommand.cs 6471601220b79a1d05829b1cd65e3f5f9029504f, Program.cs f07f550d7c8b8e112ea8b95afb5bf6db35ab0c8c. pipeline reopen-cpu-step-parity принимает две независимо закреплённые RAM observations и проверяет каждую по собственным capture identity и общему serial calendar/SEM frame. Сверяет counts и initial/final image SHA, v3 scope accepted-events-and-image-hash. Отказ T29-LIVE-STEP-MEMORY. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. CandidateOnly. RAM/Host writer и сквозной обмен NotRun. [Очередь](../../TEST_TODO.md#t29rw48--paired-ram-observation-v1).
T29/RW48 Paired RAM observation v1. Редактор Codex Core CLI. Уточнена диагностика события с видом операции, rising edge и индексом несовпавшего события. LiveCpuStepMemoryObservation.cs blob e5e1201bd0de5f23477cb6378f4f07c51842419a. Повторный Release CLI — 954 предупреждения, 0 ошибок.

### C593 · RW47/T28 · Isolated FU capacity and II

Редактор Codex Core CLI. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения T29, FG-11/16 и других направлений по git status. Blobs CpuWindowPhysicalAxes.cs 2daf9c432f376ae3d81b0cbb49290f57ed115750, CpuWindowInspectCommand.cs a4efc2020a937bfa362fb4edf22a8a4ff9250819, Program.cs c651045d8eed58b5aef2bb5d1d39d9e825cc0c3b. pipeline compare-cpu-window --change target-fu-capacity или target-fu-ii открывает обе pinned пары и допускает изменение только указанного non-memory FU поля. Сравнение каждого schedule problem нормализует только выбранное поле, память и остальные поля закреплены. Новый режим использует comparison v3 и axisEvidence, нарушенная ось даёт FG-CPU-WINDOW-TARGET. Legacy target-fu-budget поддерживается. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. CandidateOnly, acceptance NotRun. Нужны baseline/candidate checkpoint pins CPU/Host, подтверждённые цели C552–C554 и SEM oracle. [Очередь](../../TEST_TODO.md#c593--isolated-fu-capacity-and-ii).
### C624 · FG-03/06/12/14 · Retirement state inspection v1 · Proposed

Редактор Codex Core CLI. Core HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения C593, T29, T36 и других FG по git status. Core владеет CpuWindowInspectCommand.cs и Program.cs. Явный --include-retirement-state true в pipeline inspect-cpu-window и inspect-cpu-rtl. Cold v3, RTL v2 (и fault v2) добавляют независимые dedicated/shared списки проверенных retirement до 64 кадров. Поля ordinal/opcode/PC/A/nextPC/nextA, ordered reads/write, initial/final image SHA и BIR/effect pins. RTL связывает исходный capture SHA. Прежние режимы сохраняют свои версии. CPU owner предоставляет независимые смешанные SEM1/SEM2, Core владеет admission, Host/Linux — захватом RTL.
C624 Retirement state inspection v1 · ReaderReady. Редактор Codex Core CLI. База Proposed плюс blobs CpuWindowInspectCommand.cs 3fb40713e4d5d5a7a06f8640c5795b4f186c903a, Program.cs 1822c0109eeebdd92d0e07bbcbbdcbc7da97fc2a. Cold и RTL readers проецируют каждый уже проверенный retirement в собственную последовательность dedicated/shared. Cold v3, RTL/fault v2 при явном флаге. Отчёт различает хеши образа модели и физические RTL/capture pins. Release CLI с --no-restore — 954 предупреждения, 0 ошибок. CandidateOnly, acceptance NotRun. Нужны mixed SEM1/SEM2, согласованный Core admission и фактические Host/Linux captures. [Очередь](../../TEST_TODO.md#c624--retirement-state-inspection-v1).
### FG-15 · CFG static local source model

Редактор Codex Core Roslyn. HEAD 207c2fa72db42948187e9baf31bd611ab7454ee6 tree f2375e529c3175bd98d3ecd8e74e6f6480e63db3, локальные изменения FG-16, T29, C593, C624 и других пакетов по git status. Blobs ImmediateStaticDelegate.cs 15ecbd73e4f087d865a6938d689544aa1d40aebf, Behavioral/BehavioralScalarExpressionLowerer.cs 3fb8e71dfeafa22ebb7d1dbb80a32a22b5ef2baf, Behavioral/RoslynBehavioralScalarControlFlowBuilder.cs 4c88eac6dc5b008b3b25d6ad6da26647deb9974e. Штатный csharp-hls produce передаёт проверенную модель исходника CFG нижнему scalar lowering. Для операции без SemanticModel local resolver заново связывает точный вызов из той же syntax tree и сравнивает символы source/CFG и resolved local target перед дальнейшим lowering. Прямой вызов и immediate delegate используют ту же проверку. Захват и escape остаются вне допуска. Release CLI с --no-restore — 6370 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner передаёт CLR vectors, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-15--cfg-static-local-source-model).
### FG-04/C550 · Bounded RAM single-bit XOR address

Редактор Codex Core Roslyn. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные документы FG-15 и текущего пакета по git status. RoslynBoundedRamMaterializer.cs blob f8f9808b1ea6d78a366efe6b94f1d76fb5ccbddf. Штатный ExtractBoundedRam/ExtractMemoryBir допускает переключение одного доказанно сохранённого бита signed Int32, если конечная маска исключает все неопределённые старшие переносы. PersistentStraightRamMaterializer и потребители HWIR/CIRCT используют прежнюю форму wrapping ADD → AND. Неподтверждённая форма сохраняет отказ адресного профиля. Release CLI с --no-restore — 6370 предупреждений, 0 ошибок. SourceReviewed, acceptance NotRun. Владелец kernel передаёт pinned request/CLR vectors, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#fg-04--bounded-ram-single-bit-xor-address).
### T31/RW50 · FG-13/14 · Mapping tool pins v1 · Proposed

Редактор Codex Core CLI. Core HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения FG-04 и документации FG-15. Core владеет CpuWindowPhysicalInspect.cs, CpuWindowPhysicalMapping.cs и Program.cs. pipeline inspect-cpu-physical с прежними --mapping-capture и --mapping-capture-sha256 принимает отдельно закреплённый --mapping-tools и --mapping-tools-sha256. cw.cpu-window-mapping-tools/v1 до 8 KiB, attempt/manifest/Liberty SHA, точные path/SHA для Yosys и ABC. Host/EDA владеет независимым утверждённым списком инструментов и обеими цепочками, Core reader связывает их с ожидаемыми pins и предъявленными audits. v3 ReportOnly, прежние v1/v2 поддерживаются. Для фактического измерения нужны Host/Linux результаты, PDK, runtime closure и custody.
T31/RW50 Mapping tool pins v1 · ReaderReady. Редактор Codex Core CLI. База Proposed плюс blobs CpuWindowPhysicalMapping.cs 18e243c6e61775fbd001a6b2b557e4c24fcea00d, CpuWindowPhysicalInspect.cs 78efd433a810e314a19fe490257aa5d12a1618d9, Program.cs 712fff31933a77fa81b8308e212f8dd0865f38d6. Отдельный Host tool manifest сверяет ABC из mapping capture и Yosys из обоих профилей с путями и SHA. Добавляет mappingToolIdentity= PinnedToolDeclarationMatched в v3 ReportOnly. Release CLI с --no-restore — 952 предупреждения, 0 ошибок. Фактический обмен и измерения NotRun. Входы — утверждённые Host/Linux Yosys/ABC, runtime closure, PDK, точные mapped netlists, отчёты и custody. [Очередь](../../TEST_TODO.md#t31rw50--mapping-tool-pins-v1).
### T31/RW50 · FG-13/14 · Mapping capture SDK v1 · Proposed

Редактор Codex Core CLI/ToolBridge. Core HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения Mapping tool pins ReaderReady, FG-04 и план. Core владеет CSharpHlsCompileService.CpuWindowMapping.cs, CpuWindowPhysicalMapping.cs, CpuWindowPhysicalInspect.cs и ToolInvocationFingerprint.cs. CaptureRetainedCpuWindowMappedNetlistsAsync на Linux принимает exact checkpoint, независимый mapping-tools v1, два staged workspace и утверждённый ToolBridge. Проверяет RTL/Liberty bytes и root-owned ABC dependency до и после запуска. Возвращает два bounded mapped netlists как UTF-8 bytes stdout, аудит и pins. BindRetainedCpuWindowMappedReports принимает те же pins и два независимо закреплённых physical input JSON, сверяет их с mapping outputs и выдаёт mapping-capture/v1 после прогона того же холодного reader. Host/EDA владеет staging, фактическим запуском, runtime closure, downstream measurements и custody.
T31/RW50 Mapping capture SDK v1 · WriterReady. Редактор Codex Core CLI/ToolBridge. База Proposed плюс blobs CSharpHlsCompileService.CpuWindowMapping.cs 679b060468972d0ff826ad468d42c5b5d7088d0e, CpuWindowPhysicalMapping.cs 0803dd9ae4aed466b28389b52a30e753f1840d44, CpuWindowPhysicalInspect.cs a4468ecf1dac07ae8b235c9850721e00deecce12, ToolInvocationFingerprint.cs cf8abc841cb11575ddf46ce6436100e103768160. CaptureRetainedCpuWindowMappedNetlistsAsync сверяет Yosys audit с точным stdout и повторяет проверку staged pins и ABC. BindRetainedCpuWindowMappedReports сверяет exact input-netlist bytes и тот же CheckPhysicalMapping до выдачи capture/v1. Выход — UTF-8 представление декодированного stdout ToolBridge, до 4 MiB на сторону. Release CLI с --no-restore — 4232 предупреждения, 0 ошибок. ReportOnly при холодном импорте. Host execution, измерения, runtime closure/custody и сквозной обмен остаются отдельными входами приёмки. [Очередь](../../TEST_TODO.md#t31rw50--mapping-capture-sdk-v1).
### FG-08/09/14 · Round-robin coverage v2

Редактор Codex Core CLI/Orchestration. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения T31/FG-04 и план по git status. Blobs DualElasticTransferReplay.cs 2f21c1e44228705e7d575d277746d10d4ddfad90, CSharpHlsCompileService.DualElasticReplay.cs e86b987c4ac5d4db217cb64c92fdc3682924fbcd, CSharpHlsCompileService.DualRootCommand.cs 386c2ec79c587d6521c74ae4b7062e26b13187e8, CSharpHlsCompileService.DualRootExt03.cs fbe8e9761475322e037f57b828cd25c5afc8d278, CSharpHlsCompileService.cs 246fc02fcf0c999e0a11765b32543a982a4adc48, Program.cs da5571b33812cf257b0f6a67035956cfee17f9cd. Для legacy dual inspect и csharp-hls dual-root-inspect добавлен --dual-elastic-require-coverage round-robin-v2 с отказом FG-08/09-COVERAGE при отсутствии чередования в последовательной конкуренции. Replay ведёт счёт grant по каждому worker, streak очищается на reset и при grant без конкуренции. Прежний true и wire/report schemas прежние. Release CLI с --no-restore — 2200 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner передаёт независимые queues, Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-080914--round-robin-coverage-v2).
### FG-08/09 · Reset input observation

Редактор Codex Core CLI/Orchestration. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальный round-robin-v2 и изменения T31/FG-04. Blobs replay 48426199c34fdd14c72f5fad59b87b39cdba7194, EXT03 e075b219f5c6f0b9e184ead9c4f00eab78d961b5. Legacy dual inspect и dual-root-inspect допускают явный reset-valid tuple с проверкой shape и физического входа в vectors. Reset не принимает транзакцию, очищает очередь и учитывает прежнюю occupancy. Legacy null сохраняется. Release CLI с --no-restore — 2086 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Нужны independent queues и Host/Linux capture. [Очередь](../../TEST_TODO.md#fg-0809--reset-input-observation).
### FG-10/T06 · Signed16 ceiling wrap

Редактор Codex Core Numeric/FU. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения FG-04, FG-08/09, T31 по git status. Blobs FixedPointMultiplyProfiles.cs be958f92a17b8fdf7dd91acf73633f756e1b74d9, FixedPointMultiplyProfile.cs 4c9f55a74a72df25a3670d4f2887263b2b7406bb, FixedPointPipelineReplay.cs 9dcde77aa52edff7407c3bb50e2853c607b7d097, CSharpHlsCompileService.FixedPoint.cs 67a35d0f6191735b9715d244d37e88381d0bbe5e, CSharpHlsProduceCommand.cs 97cd3801cc070256d5b12d5920718b4db6393add. Штатный fixed-point-mul-v1 допускает signed16-ceiling-wrap F=1…15. Typed BIR и physical HWIR проверяют bias 2^F−1; независимый Int64 DivRem увеличивает частное только при положительном остатке. Отказ FG10-FIXED-MUL при неверной форме. Release CLI с --no-restore — 6169 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Нужны pinned kernel/CLR, schedule цели и Host/Linux capture. [Очередь](../../TEST_TODO.md#fg-10--signed16-ceiling-wrap).
### FG-10/T06 · Signed Q15 floor saturate

Редактор Codex Core Numeric/FU. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальный diff ceiling, T31, FG-04 и dual elastic. Blobs FixedPointMultiplyProfiles.cs 674807c22232cfd9624a9566b1cfc6b5a3310edc, FixedPointMultiplyProfile.cs 6e37777c68323a06a2fbb915ca473661b4a63098, FixedPointPipelineReplay.cs 04e8af7ef9baf0be865e06624001807e1a1f1dd8, CSharpHlsCompileService.FixedPoint.cs 63659235d1ae600856e014d2a465072860d9cc06, CSharpHlsProduceCommand.cs f62e0de4a731139d9823945bafd00b4919704e83. fixed-point-mul-v1 с signed16-q15-floor-saturate F=15 проверяет exact seven operations, signed shift, eq(q,32768), mux(32767,q), trunc; результат CLI overflow=Saturate. Independent HWIR replay использует floor и clamp Int64. Потребители existing fixed pipeline, native и CIRCT seq logic. Release CLI с --no-restore — 6170 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner предоставляет источник и CLR vectors, target owner — schedule, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-10--signed-q15-floor-saturate).
### FG-10/T06 · Signed16 floor saturate

Редактор Codex Core Numeric/FU. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения Q15, ceiling, T31, FG-04 и dual elastic. Blobs FixedPointMultiplyProfiles.cs 1afeefa17a9aeae97562d2b0531083c843a66c63, FixedPointMultiplyProfile.cs a347b796c0dfc2d858a091b9e234cd7930d3de78, FixedPointPipelineReplay.cs 110d39e0ecaa8e40add4d1a7c7d77e69b1876c49, CSharpHlsCompileService.FixedPoint.cs b953eb8ce4d1a47b145a3cf9874d878709004eaf, CSharpHlsProduceCommand.cs 0c61aa9a470d483b6b447010cd60c456e7be4d78. fixed-point-mul-v1 с signed16-floor-saturate F=1…15 допускает nine typed operations, signed lower and upper clamp с точными Int32 bound constants и конечным trunc. CheckPhysical сверяет lt_signed/mux и оба значения констант; independent Int64 replay floor+clamp. Отказ FG10-FIXED-MUL при отличии формы. Release CLI с --no-restore — 1127 предупреждений, 0 ошибок в итоговой сборке. CandidateOnly, acceptance NotRun. Нужен exact kernel source с CLR vectors, schedule владельца цели и Host/Linux capture. [Очередь](../../TEST_TODO.md#fg-10--signed16-floor-saturate).
### T36/RW54 · FG-07/11/14 · Public state probe v2 · Proposed

Редактор Codex Core CLI/CIRCT. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения FG-10, T31, FG-04, dual. Core CLI владеет guarded RAM plan/reader/export, Core CIRCT владеет ClockedSeqCirctMlirLowerer, CirctBackend, CirctScalarCandidateEmitter. Новый format ram-guarded-pair-write-probe-plan-v2, plan/v2 scope return-valid-write-state-probe. ABI прежние 10 bits/cell, flags [9:8] с pre-edge event/duplicate, [7:0] реальное post-edge Q для каждого адреса. 1…16 cells, исходный HWIR reset, 4096 edges, тот же набор pins. Host/Linux reader получает public output без внутренних имён. Старый v1 сохраняет event data. Внешние vectors/captures и mapped netlists отсутствуют.
T36/RW54 Public state probe v2 · ReaderReady. Редактор Codex Core CLI. Холодная проверка реконструирует v2 wrapper, связывает exact scope с plan/MLIR/SV, проверяет события и Q после каждого фронта по independent stores и reset HWIR. v1 прежний.

T36/RW54 Public state probe v2 · WriterReady. Редактор Codex Core CLI/CIRCT. База Proposed, blobs GuardedRamWriteProbe.cs 2407f48751620db8a9f272c841157831882c34eb, GuardedRamRtlPlan.cs d6ba00579fce4b9191c918b4590bd488d41a0e73, GuardedRamRtlInspectCommand.cs 37c6ecf4f94f6da1bc0d707fb2351bd2aef2a95a, GuardedRamCirctProbeCommand.cs 52ef3c8c2e6f90850a593344a545d9386ee7dea7, GuardedRamCirctProbeExport.cs f72cdd6ebdb4e711c827db4cda81d928f0899e65, GuardedRamProbeTiming.cs a8939e3a20635bcb75eb337c627ac6976d2c2205, GuardedRamBankObservation.cs b16cf49d526a95647a6e71a229642139a8fe4a5a, GuardedRamBankVcd.cs 6d01be63db985a80f821fb3f2871adcfab676453, CSharpHlsCompileService.GuardedRamPair.cs 4e6ce4fd198ea9e59c62027454d5654e46532c9c, CSharpHlsCompileService.cs ee733010c5463c00798bcbdc7f3aa00266b2d713, CSharpHlsProduceCommand.cs e88277c4bee64dac205b2cef08e45664a5e92f20, ClockedSeqCirctMlirLowerer.cs cf8d4f8c738f7b81fdfc2d58bd6e4875f49c0207, CirctBackend.cs cfd502969142c812b7b579534eae04940301f14d, CirctScalarCandidateEmitter.cs 59d16eb8b5dca3d049b1dea2cf95581a1646b553. Штатный producer и обе backend ветви используют scope return-valid-write-state-probe при v2 plan. Release CLI с --no-restore — 1032 предупреждения, 0 ошибок. CandidateOnly. External captures и mapped sharing NotRun; нужны exact pinned vectors, четыре Host/Linux captures и отдельный mapped netlist. [Очередь](../../TEST_TODO.md#t36rw54--public-state-probe-v2).
T36/RW54 Public state probe v2. Редактор Codex Core CLI. Уточнён ранний отказ на store в reset/disabled при построении v2 плана. GuardedRamRtlPlan.cs blob e351fd8c2c65dd12b438efdfb27d63f6fdf13460. Итоговый Release CLI — 959 предупреждений, 0 ошибок.

### T36/RW54 · Public state capture report v2

Редактор Codex Core CLI. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальный public state probe v2 и параллельные FG. Blobs GuardedRamCapturedState.cs ed6379124efa26c290d26c29ed658fb5bfaa4238, GuardedRamRtlInspectCommand.cs 9fb6f0214f1def20512b89618c5c81206ba9a844, GuardedRamCirctParityCommand.cs 8cc26c08a6601fc1bd809f053631ffe47bc3c02f. После ReplaySingle штатные inspect-guarded-ram-rtl и inspect-guarded-ram-circt-probe-parity проецируют actual high sample packed bits в capturedBankState (inspection/v2), resetBank, ordered Q и registered writeEvents отдельно по стороне. Scope registered-write-flags-and-post-edge-q. Pins и v1 профиль прежние. Release CLI с --no-restore — 959 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Нужны независимые vectors и Host/Linux captures, для physical sharing отдельный mapped netlist. [Очередь](../../TEST_TODO.md#t36rw54--public-state-capture-report-v2).
### T36/RW54 · FG-07/11/14 · Public intent and state probe v3 · Proposed

Редактор Codex Core CLI/CIRCT. HEAD 6f92e69bd0d40c8f0dd35187dfa8a505a8561502 tree 4660295fcda8001b76e781c2720870059e0fdd3c, локальные изменения public state v2 и capturedBankState, FG-10/T31/FG-04/dual. Core CLI владеет plan/reader/export, native wrapper отдельный редактор sta, CIRCT backend редактор rom. Новый ram-guarded-pair-write-probe-plan-v3, scope return-valid-write-intent-state-probe. ABI v2 плюс cw_write_intent 14 бит, [7:0] selected pre-edge data, [11:8] cell, [12] valid, [13] collision. При reset/disabled ноль; при коллизии отказ независимо от данных. 1…16 cells, до 4096 edges, ≤239 output bits с 64-bit result. Все четыре захвата и независимые vectors используют тот же план и exact pins. v1/v2 сохраняются. Host/Linux внешние captures и mapped netlist ещё отсутствуют.
T36/RW54 Public intent and state probe v3 · ReaderReady. Редактор Codex Core CLI. Reader связывает v3 scope, exact regenerated wrapper и CIRCT plan, проверяет intent, events и каждый post-edge Q по independent stores; v3 inspection проецирует preEdgeData/postEdgeData из actual capture.

T36/RW54 Public intent and state probe v3 · WriterReady. Редактор Codex Core CLI/CIRCT, native wrapper sta, CIRCT backend rom. База Proposed, blobs GuardedRamWriteProbe.cs 30a1515094ce65ee2d70b29f63c1e711d2daf425, GuardedRamRtlPlan.cs e8ce1ca12a8185319dca168ea25ec1262ba5e48f, GuardedRamRtlInspectCommand.cs 44906e8f451694fc2fb3ba897cfa51916d8b4c3d, GuardedRamCirctProbeCommand.cs 989c8362c447dfad1add4e0860540b71adfaf2a3, GuardedRamCirctProbeExport.cs 4b44ba45ef4b06de1f75774019fc510128de220d, GuardedRamProbeTiming.cs d31098a79d112b8b177162c132c7cd6c2cb9e7a1, GuardedRamCapturedState.cs d3053ef2dbe77da9e3cfb7e852374711d1a1e941, GuardedRamCirctParityCommand.cs 4f9d318777817c165aeb851f65fbb8328d24845c, CSharpHlsCompileService.GuardedRamPair.cs e1b4124d7987757db259adf836152fc445ad9aa7, CSharpHlsCompileService.cs ea9b9151b81cae17906af5b20ab21f55cc203a18, CSharpHlsProduceCommand.cs ae9cc5af74575c2d769bc591b0134f4effe5ec9c, ClockedSeqCirctMlirLowerer.cs e95bd1ffbcca71dc840051322dd6a282f6aa3948, CirctBackend.cs cafb505a90f02325e38417f3692a8f454a400d81, CirctScalarCandidateEmitter.cs f069fda4fa43a51b96508421133ab0cbe3350c2f. Штатный v3 producer и обе backend ветви используют 14-bit public intent и v2 bank Q, reset/disabled clear. Release CLI с --no-restore — 6381 предупреждение, 0 ошибок. CandidateOnly, external execution и обмен NotRun. Нужны independent vectors, four captures Host/Linux и отдельный mapped netlist. [Очередь](../../TEST_TODO.md#t36rw54--public-intent-and-state-probe-v3).
### FG-02/11/16 · Fresh table helper ROM

Редактор Codex Core Roslyn. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8, локальные изменения public intent state probe T36 и план. Blobs OwnedScalarExpressions.cs 752f972eb24a9e5468ba81b020fa482db36e2859, BehavioralScalarExpressionLowerer.cs cbcb32b4c7a7e0acfbdb672db48b0e39d61c2c35. Штатный csharp-hls produce допускает fresh initialized table read в Total только после existing TryBind proof и повторной проверки индексов. ForkAndApply сохраняет emitRom в отдельном scalar SSA frame. Неподтверждённые операции сохраняют штатный отказ. Release CLI с --no-restore — 1171 предупреждение, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner предоставляет independent CLR vectors, Host/Linux — RTL capture. [Очередь](../../TEST_TODO.md#fg-021116--fresh-table-helper-rom).
### FG-01/02 · Tuple bidirectional copy update

Редактор Codex Core Roslyn. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8, локальные изменения public intent state probe T36 и fresh table helper. Blobs RoslynScalarOperationFacts.cs df1a4f14ad57737436da34cf039262d7db584d42, BoundedRoslynHardwareFrontend.cs 5c128f9c963f119bca0550a8d82bbb89bc0c14f4. Штатный direct HWIR lowering допускает обновление одного из двух exact ValueTuple2 locals. Две RHS читают старые lane snapshots, затем изменяется только Reassigned symbol. Return выбирает точный receiver. Typed BIR вне текущего профиля. Release CLI с --no-restore — 2130 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner предоставляет CLR vectors, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-0102--tuple-bidirectional-copy-update).
### FG-01/02 · Tuple scalar BIR projection

Редактор Codex Core Roslyn. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8, локальные изменения tuple bidirectional, fresh table и T36. Blobs Behavioral/RoslynBehavioralScalarBuilder.cs 21e3a655159f50f8f9e8f56c0669cba2870f7181, RoslynAdmission.cs 243a5f64aacb6ac88f6ff9bf37afefe4aceb2cf2. Штатный scalar admission выбирает source projection для exact tuple shape и проверяет canonical retained BIR. Builder сохраняет обе lane SSA, обновляет только выбранный символ, downstream BehavioralFunctionHwirMaterializer. Independent binding verifier использует тот же gate. Release CLI с --no-restore — 2130 предупреждений, 0 ошибок. CandidateOnly, acceptance/retain execution NotRun. Kernel owner передаёт CLR vectors, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-0102--tuple-scalar-bir-projection).
### FG-01/02 · Tuple sequential copy updates

Редактор Codex Core Roslyn, direct/preflight редактор rom. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8, локальные изменения tuple scalar BIR, fresh table и T36. Blobs RoslynScalarOperationFacts.cs 88f467758c6c6d4861ff8d34d35b18cd7295fb12, RoslynScalarEffectPreflight.cs 4f9bcaa64c1c6c4dfc9825d9a07e539c2998e748, BoundedRoslynHardwareFrontend.cs ab39a1391188600b9427da6ba77f5491abe6c662, Behavioral/RoslynBehavioralScalarBuilder.cs 0a54fc4fc4b54adf635399fbabab6eb1b73ba472. Штатный source projection допускает 1…16 точных tuple replacements двух локалов. Preflight проверяет только узлы Updates, direct и builder обновляют обе lane bindings выбранного target после вычисления RHS. Сохраняется canonical retained BIR gate. Release CLI с --no-restore — 2130 предупреждений, 0 ошибок. CandidateOnly, acceptance NotRun. Kernel owner предоставляет CLR vectors, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-0102--tuple-sequential-copy-updates).
### FG-04/C550 · Bounded RAM inner mask address

Редактор Codex Core Roslyn, persistent consumer rom. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8 плюс worktree T36 и FG-01/02/11/16. Producer blob 8da726826fd4175c4fca4b24977ea9feaad8c0a7, persistent consumer blob 8b764b1b7c205a0026335590e15efe51cf04a5e0. ExtractBoundedRam и ExtractMemoryBir / MaterializeMemoryBir допускают прямой signed Int32 AND→ADD→AND одного формального входа. Маски меньше глубины, положительный шаг до Int32.MaxValue минус внутренняя маска. Проверяемый ADD не может переполниться в доказанном диапазоне. Изменения внешней схемы отсутствуют. dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly — 1171 предупреждение, 0 ошибок. SourceReviewed, acceptance NotRun. Kernel owner передаёт независимые CLR-векторы, Host/Linux предоставляет RTL-захваты. [Очередь](../../TEST_TODO.md#fg-04--bounded-ram-inner-mask-address).
### FG-04/C550 · Bounded RAM inner mask helper

Редактор Codex Core Roslyn. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8 плюс предыдущий inner-mask diff и правки других FG. RoslynBoundedRamMaterializer.cs blob df26bf4aac1999ddaf9ba005410ba19b6632a0f4. Штатный ExtractBoundedRam / ExtractMemoryBir сверяет точный символ одного pinned helper с одним выражением или return и подставляет только точный Int32 formal. Повторно использует доказательство диапазона и прежний потребитель AND→ADD→AND. Shell build Release CLI --no-restore — 1171 предупреждение, 0 ошибок. SourceReviewed, acceptance NotRun. Kernel owner передаёт независимые CLR-векторы, Host/Linux предоставляет captures. [Очередь](../../TEST_TODO.md#fg-04--bounded-ram-inner-mask-helper).

### FG-03/C01 · Ternary short-circuit operands

Редактор Codex Core CFG/FSM. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8. Рабочий diff включает T36 v3, FG-01/02 tuple, FG-02/11/16 fresh table и FG-04 C550. RoslynScalarOperationFacts.cs blob 7acc99d882726287ae34fbff0e70ad6e74b14ed3 включает отдельный diff tuple. IsPureShortCircuitBoolean проверяет selector и обе exact typed arms без ref и в существующем depth budget. RoslynAdmission и effect preflight применяют общий gate, BehavioralScalarExpressionLowerer и direct HWIR Value потребляют Select/mux. Диагностический отказ для недоказанного операнда сохраняется. Межпроектная схема, pins и публикация прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2130 предупреждений, 0 ошибок. SourceReviewed, acceptance NotRun. Kernel owner передаёт независимые CLR-векторы, Host/Linux предоставляет захваты. [Очередь](../../TEST_TODO.md#fg-03c01--ternary-short-circuit-operands).

### FG-08/09/12/14 · P07 · Dual-root named port compatibility

Редактор Codex Core Orchestration. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8 и локальные T36 v3, FG-01/02 tuple, FG-02/11/16 fresh table, FG-03 C01, FG-04 C550. Заняты DualElasticWorkers.cs, DualElasticTransferReplay.cs и DualElasticPairRtl.cs. План Core — принять перестановку по точному имени и полному HwPortContract при прежних лимитах и порядке полей top/worker 0. Прямые вызовы `csharp-hls dual-root-export` и `csharp-hls dual-root-inspect` с закреплёнными composition, request и schedule для каждого root. Форматы composition v1, identity v1/v2 и EXT03 v1, точные sidecar/RTL pins и пределы Host прежние. Для acceptance kernel owner передаёт независимые ожидания, Host/Linux — захват и custody.

SourceReviewed, CandidateOnly. WrapCore, ReplayCore и Assemble применяют общую проверку уникальных exact-case имён и полных контрактов. Top соединяет child ports по имени. Обе очереди replay и CheckDualExt03Samples используют порядок worker 0. Экспорт и холодный reader продолжают сверять два исходных упорядоченных sidecar отдельно. Blobs DualElasticWorkers.cs 37ec6fab6b13ca494794a82a19e87f5be5993118, DualElasticTransferReplay.cs 68e08b90f04677547c7387e5607d92446fb04322, DualElasticPairRtl.cs 3dda3d848e461bb41649fcda702ce2c9c67e65b8. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2200 предупреждений, 0 ошибок. Acceptance, capture и cold-open execution NotRun. [Очередь](../../TEST_TODO.md#fg-08091214--dual-root-named-port-compatibility).

### FG-04/C550 · Bounded RAM signed inner mask offset

Редактор Codex Core Roslyn, retained Consumer rom. Core HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8. Локальный diff включает предшествующий C550 helper, FG-03 C01, P07, T36 v3, FG-01/02 tuple и FG-02/11/16 fresh table. Blobs RoslynBoundedRamMaterializer.cs 8ded2c5d9015f3598f8cd391f88a7f3f967db596, PersistentStraightRamMaterializer.cs a04e59e75b4c77db6214696aeede09177963f31e. ExtractBoundedRam и ExtractMemoryBir / MaterializeMemoryBir допускают signed literal ADD и SUB с литералом справа при доказанном диапазоне `[delta, delta + innerMask]`. Если прежний summary уже принимал исходник, сохраняется прежняя форма BIR. Новый явный профиль канонизирует арифметику в ADD с UInt32 bits смещения, consumer проверяет эти биты как signed Int32 и выводит исходный битовый шаблон в HWIR. Pin и порядок операндов retained BIR сверяются прежним профилем. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2130 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. Kernel owner передаёт независимые CLR-векторы, Host/Linux предоставляет RTL-захваты. [Очередь](../../TEST_TODO.md#fg-04c550--bounded-ram-signed-inner-mask-offset).

### FG-10/T06 · Signed16 nearest-ties-even wrap

Редактор Codex Core Numeric/FU. Core HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8. Локальный diff включает T36 v3, FG-01/02 tuple, FG-02/11/16 fresh table, FG-03 C01, FG-04 C550 и P07. Core владеет FixedPointMultiplyProfiles.cs, FixedPointMultiplyProfile.cs, FixedPointPipelineReplay.cs, CSharpHlsCompileService.FixedPoint.cs и usage в CSharpHlsProduceCommand.cs. Дополнительное значение `signed16-nearest-ties-even-wrap` для `csharp-hls produce --result-format fixed-point-mul-v1` с `--fixed-point-fraction` 1…15. План и отчёты сохраняют текущие схемы, ограничения и точные request, snapshot, schedule, HWIR, RTL и vector pins. Независимый replay проверяет Int64 частное и остаток. Для acceptance kernel owner передаёт исходник и независимые векторы, target owner — расписание, Host/Linux — захват.

SourceReviewed, CandidateOnly. Core Numeric/FU matcher rom проверяет девять операций typed BIR, оба signed shift, parity mask, bias, связи и физические FU reservations. Core Verification replay sta использует Int64 DivRem и корректирует знаковое частное на половине только при его нечётности. CLI выдаёт `NearestTiesEven` и `Wrap` и принимает прежние pinned vector options. Blobs каталога b193766632054e1d795524a7848e5b8117af39cf, matcher 005b307cd403fe4afedd9343b202cf76a746f249, replay 52a286db7544cd9c1fa1b97ccbf583c83e6f0c84, CLI report a5e93b98d341221a6cb172f6ef0ee8b6d920357e, CLI usage f4abfb14a79ebccf0a2f3e5c0765da4a5b96558a. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 6173 предупреждения, 0 ошибок. Acceptance, replay execution и RTL capture NotRun. [Очередь](../../TEST_TODO.md#fg-10t06--signed16-nearest-ties-even-wrap).

### FG-15/O14 · Immediate delegate identity conversion

Редактор Codex Core Semantic. HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8. Рабочий diff включает T36 v3, FG-01/02 tuple, FG-02/11/16 fresh table, FG-03 C01, FG-04 C550, P07 и T06 ties-even. ImmediateStaticDelegate.cs blob c89df62b305599eec7c044556dfa98e74623c500. Штатные `csharp-hls produce` и source verifier `pipeline qualified-candidate` используют один resolver. Он проходит только скобки и точные встроенные identity conversions того же delegate type вокруг свежего method group. Путь от local method reference к enclosing invocation использует ту же проверку. Точный target той же Compilation и прежние ограничения source closure проверяются до scalar BIR/HWIR. Внешние схемы и pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2130 предупреждений, 0 ошибок. SourceReviewed, acceptance и внешнее исполнение NotRun. Kernel owner передаёт независимые CLR-векторы, Host/Linux предоставляет захват. [Очередь](../../TEST_TODO.md#fg-15o14--immediate-delegate-identity-conversion).

### FG-16/M02 · Fresh bounded rectangular shape

Редактор Codex Core Memory SSA, binder sta, effect preflight и totality rom. Core HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8. Рабочий diff включает T36 v3, FG-01/02 tuple, FG-02/11/16 fresh table, FG-03 C01, FG-04 C550, P07, T06 ties-even и FG-15 O14. Blobs OwnedConstantLookup.FreshBoundedArray.cs e29d4e54c9c8d3b4dad596df3ca9e912535f83b4, OwnedConstantLookup.cs 9172538d9e397f3993479dd2ba21384f98efbe4e, OwnedScalarExpressions.cs 184d45e9c78c48be35ea63f7b600623a6dce5b0a, RoslynScalarEffectPreflight.cs 707538f0958d922a3e4789aaa962503c3cd6ee5a, BehavioralScalarExpressionLowerer.cs b851fd8254d2f26983791b0f5cb5c7cbace7d835. Штатный `csharp-hls produce` допускает точный fresh rectangular receiver ранга 2…4 без initializer для scalar shape queries. Каждая размерность Int32 в 0…256, верхняя граница произведения до 256. Закрытая семантическая проверка и lowering проходят все размеры по порядку. Typed BIR формирует произведение для Length/LongLength, возвращает выбранную ось или вычисляет границу. Прежняя положительная constant shape сохраняет свой BIR. HWIR потребляет обычные скалярные операции. Схемы и pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 1171 предупреждение, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. Kernel owner передаёт исходник и независимые CLR-векторы, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m02--fresh-bounded-rectangular-shape).
### FG-16/M02 · Owned local rectangular shape

Редактор Codex Core Memory SSA, preflight и declaration planning rom. Core HEAD 00bcd68a4fb3c8033a46dcb3a39138d854a3d25a tree 6a96aced7653df61fd4e707980e1661916d830b8. Рабочий diff включает предыдущий fresh rectangular, T36 v3, FG-01/02 tuple, FG-02/11/16 fresh table, FG-03 C01, FG-04 C550, P07, T06 ties-even и FG-15 O14. Blobs OwnedConstantLookup.FreshBoundedArray.cs 255d602bcb1492a6dc842b3fe559d931412bdeea, OwnedConstantLookup.Shape.cs 906a2b0154cf62541687bf1e988cfbea2fbc1af7, OwnedConstantLookup.cs 3433ec8ea4889181457ece026e0ce92997552121, OwnedScalarExpressions.cs 474883d939aeabeb4ff750666919c334a9db6096, RoslynScalarEffectPreflight.cs 61f9a57359f49266792d70a7f0f2f9643fa53340, BehavioralScalarExpressionLowerer.cs bf28b3d13ce8552792ed75840695c63d99226a67, RoslynBehavioralScalarControlFlowBuilder.cs 34b26691c741dd5d08fcfd9df011962dfde518c2. Штатный `csharp-hls produce` проверяет точный локальный символ, первоначальное объявление и все использования. Размерности закрепляются один раз по порядку исходника, CFG merge заимствует только неизменную привязку со всех предшественников. Shape-only scalar BIR и обычный HWIR, прежние pins и форматы. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 6382 предупреждения, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m02--owned-local-rectangular-shape).
### FG-05/06/A06 · Net FU route capacity

Редактор Codex Core Allocation. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular. ConditionalUnitAllocation.cs blob 4df6d7d135b321cbe5ccb52967550617424b6dc9. Штатный fixed planner учитывает освобождение одной резервации FU и результирующего mux при добавлении typed operand routes. Перепись должна уменьшить demand хотя бы одного перегруженного пула. Рост других пулов ограничен их capacity. Rebuild фактического графа, проверка сертификата, FixedPipelinePlan и checkpoint сохраняют прежние схемы и pins. C554 просмотрен отдельно. Для него нужны pinned CPU capture, независимые SEM и серийная цель. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2200 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-0506a06--net-fu-route-capacity).
### FG-05/06/T12 · Unsigned logical shift BIR

Редактор Codex Core Roslyn/Allocation. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular и A06 net route capacity. RoslynAdmission.cs blob af926a64a2746134faaac65978dfca66e584f6c2. При штатном `csharp-hls produce` точно типизированный UInt32/UInt64 `>>>` выбирает тот же behavioral ShiftRight, что и unsigned `>>`. Count остаётся Int32, consumer FixedPipeline связывает существующий логический сдвиг с ресурсом цели. ConditionalUnitAllocation может объединять равнотипные взаимоисключающие плечи. Прежняя signed форма сохраняет direct профиль. Схемы и правила pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 1171 предупреждение, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-0506t12--unsigned-logical-shift-bir).
### FG-06/A07 · Fixed value dependence reconciliation

Редактор Codex Core Scheduling. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular, A06 net capacity и T12 unsigned shift. FixedPipelinePlan.cs blob bdb5671356732785267668a0df60ab02347a0967. Штатный fixed planner сверяет наборы operation IDs и точные Value dependencies BIR и schedule problem. Затем обход фактических HWIR operands через вспомогательные узлы сверяет пары ближайших запланированных производителей и потребителей до CSE/forwarding. Прежние схемы, pins, лимиты и правила готовности. Несовпадение даёт диагностический отказ до регистрации результата. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2200 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. Kernel owner передаёт независимые CLR-векторы, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-value-dependence-reconciliation).
### FG-06/A07 · Fixed direct operand identity

Редактор Codex Core Scheduling. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular, A06 net capacity, T12 unsigned shift и предыдущую сверку Value edges. FixedPipelinePlan.cs blob 7c707445a949a88ca2b634a40a86b7fcfe9b6562. Штатный fixed planner сверяет opcode и порядок идентификаторов операндов для прямой арифметики, побитовых операций, Select и RomRead. Formal привязан по ordinal, ROM проверяется по адресу и числу слов из сигнатуры. Ошибка даёт диагностический отказ до CSE/forwarding. Схемы, limits и pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 1127 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-direct-operand-identity).
### FG-06/A07 · Fixed comparison identity

Редактор Codex Core Scheduling. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular, A06 net capacity, T12 unsigned shift и предыдущие проверки fixed BIR/HWIR. FixedPipelinePlan.cs blob f2d6bfd4c1a29fa19ffd80dd208303a478430b26. Штатный fixed planner сверяет шесть typed BIR сравнений с exact physical eq/lt_signed/lt_unsigned, порядком входов и Boolean NOT для инвертируемых форм до CSE/forwarding. Тип входа сверяется с сигнатурой BIR. C552 сохраняет тот же путь после rewritten projection. Схемы и правила pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2200 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-comparison-identity).
### FG-05/06/T12 · Fixed shift wiring

Редактор Codex Core Allocation/Scheduling. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular, A06 net capacity, T12 unsigned shift и предыдущую сверку fixed BIR/HWIR. Blobs ConditionalUnitAllocation.cs 4e94f511bc476711a9a82d556db1ca64e6a56aad, FixedPipelinePlan.cs ecbf4021e82937dbd0918a55e6293ab0b72f1382. Одна проверка shift chain применяется в подборе C552 и перед CSE/forwarding штатного fixed planner. Она сверяет UInt32/UInt64 представление сдвига, typed data, signed Int32 count, приводящие узлы и opcode с маской 5/6. Аллокатор дополнительно требует эксклюзивные вспомогательные узлы, fixed planner требует их принадлежность вспомогательной логике вне scheduled roots. Схемы и правила pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2200 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-0506t12--fixed-shift-wiring).
### FG-05/06/A06 · Fixed conversion wiring

Редактор Codex Core Allocation/Scheduling. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает FG-16 local rectangular, C552 net capacity, T12 и прежние проверки fixed BIR/HWIR. Blobs ConditionalUnitAllocation.cs 2c01a16e5a5e1dc09c92c36b9deb51d54efb8935, FixedPipelinePlan.cs cc2724d81dc666c5205cb5a4d2bbd74ec080fdc8. Штатный fixed planner сверяет integral Convert с физическим sext/zext/trunc/bitcast, источником, точными типами и порядком расширения и bitcast при смене signedness. C552 использует ту же проверку и дополнительно требует эксклюзивный вспомогательный узел. CLR char и ushort продолжают различаться в сигнатуре. Форматы и правила pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2200 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-0506a06--fixed-conversion-wiring).
### FG-16/M02 · Fresh rectangular zero read

Редактор Codex Core Memory SSA, preflight и totality rom. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает local rectangular shape и правки fixed BIR/HWIR. Blobs OwnedConstantLookup.FreshBoundedArray.cs 080742a03d16fabc18ea9b853c6e58f35578f784, BehavioralScalarExpressionLowerer.cs c6e96d62a56922466ca74c519906b4ecd205e324, OwnedScalarExpressions.cs 2595f5d61d127b02a0807312154464a78c64405f, RoslynScalarEffectPreflight.cs 8e776efee36f22edb1a1e2a5e16a57cb18ca371a. Штатный scalar `csharp-hls produce` допускает чтение свежего прямоугольника без initializer при доказанной положительной минимальной длине каждой оси и координате в её пределах. Проверка и lowering обходят размеры, затем координаты, возвращая typed zero в BIR. HWIR потребляет обычную константу. Прежняя constant-table и local shape привязки сохраняют область допуска. Форматы и правила pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2130 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-16m02--fresh-rectangular-zero-read).
### FG-16/M02 · Owned local rectangular zero read

Редактор Codex Core Memory SSA, preflight rom. Core HEAD 5564d5ed5e4ce634a6fa7e1391455e8e9030b14d tree ac8ce7a1fd40d16cf71ff351fea425a1a4ac670d. Рабочий diff включает fresh rectangular read, local rectangular shape и правки fixed BIR/HWIR. Blobs OwnedConstantLookup.FreshBoundedArray.cs 1a157dbf8dbda451ce94f09edc881a86e8fd2be2, OwnedConstantLookup.Shape.cs 2a1a7e5a407134b87d82ca0ddce8e621bb2f8a64, BehavioralScalarExpressionLowerer.cs 4c7286b6993447054e431fa524fdd3cb8f58d830, RoslynScalarEffectPreflight.cs fe852d0b03f9498dcef1543ab1894eeb308769fd. Штатный scalar `csharp-hls produce` проводит только точный невыходящий за область локальный символ. Все чтения доказаны относительно минимальных размеров в объявлении при общем ограниченном бюджете. Нижняя стадия сохраняет первичный захват extent SSA и вычисляет координаты каждого доступа в заданном порядке перед typed zero. Путь BIR/HWIR остаётся скалярным. Форматы и правила pins прежние. `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly` — 2130 предупреждений, 0 ошибок. SourceReviewed, acceptance и cold-open NotRun. [Очередь](../../TEST_TODO.md#fg-16m02--owned-local-rectangular-zero-read).

### FG-04/07/14 · T36/RW54 · Guarded probe phase reachability

Редактор Codex Core CLI, ревью rom и ram. Core HEAD 152ac25ba3b50dde8c20c86573bd2dff5861d9a9 tree 731fa5acd0e0ed6d54afdc645d8249ebed785df4. До этапа diff пуст. GuardedRamRtlInspectCommand.cs blob efbd7df491ecd64bd32897ab1148a7ae2be26d3d. В `csharp-hls prepare-guarded-ram-rtl` и обоих inspect для write probe v1…v3 каждая сторона сверяет достижимость pre-edge Store.Phase и завершения по своему каноническому HWIR, включая enabled launch и переход в idle. Disabled hold сохраняет множество фаз. Невозможный путь либо превышение границы даёт InvalidDataException до replay. Обе ветви допускаются структурно. Совпадение конкретного предиката требует cold replay. Общие схемы, ABI и pins прежние. SourceReviewed до CheckSequence и потребителя ReplaySingle. BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6382 предупреждения, 0 ошибок. Acceptance и обмен NotRun. Kernel owner передаёт pinned BIR, два плана и vectors, Host/Linux — четыре capture, mapped netlist для sharing. [Очередь](../../TEST_TODO.md#t36rw54--guarded-probe-phase-reachability).

### T36/RW54 · FG-04/07/11/14 · Guarded HWIR edge replay

Редактор Codex Core CLI, ram ведёт общий расчёт фронта, rom ведёт фазу 04 и M13. Core HEAD и tree 152ac25ba3b50dde8c20c86573bd2dff5861d9a9 731fa5acd0e0ed6d54afdc645d8249ebed785df4. Исходный diff этой итерации включал ProbeCalendar, фазу 04, матрицу, очередь и журнал предыдущего этапа. Blobs GuardedRamRtlInspectCommand.cs 9567e0a24bea7fe39e9aecf9bac993193e2b4612, GuardedRamWriteProbe.cs 055bbdcd79054d98778a6876b97161c0b817a6a4, RamHwirEdge.cs e9be88cfdb71284f672d1d9325dbd582c97f95a1 (новый файл), RamHwirTrace.cs b7356a78bb9ee03cab19e5c25d47e41318aaf038. Локальная библиотека Core, формат обмена прежний.

В `csharp-hls prepare-guarded-ram-rtl`, `inspect-guarded-ram-rtl` и `inspect-guarded-ram-circt-probe-parity` probe v1…v3 reader связывает проверенные plan/vectors/host SHA с двумя HWIR, RTL и ABI wrapper. Вместо множества достижимых ветвей reader вычисляет фактические mux выбранного банка и следующий набор регистров по stimulus. При расхождении фазы, события, байта, completion или результата — InvalidDataException. Предельный размер сценария 8191 sample, 16 ячеек, глубина выражения 512. SourceReviewed до CheckSequence и ReplaySingle, BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Acceptance, cold replay и обмен NotRun. CPU предоставляет pinned BIR, планы и vectors, Host/Linux предоставляет четыре захвата и mapped netlist для sharing. [Очередь](../../TEST_TODO.md#t36rw54--guarded-hwir-write-selection).

### T29/RW48 · FG-03/05/06/12/14 · STA reset image binding

Редактор sta, ревью Codex Core Verification. Та же база и сборка. LiveCpuStepMemoryObservation.cs blob e2455c8a7dc3a31cb9155fbb0c760e3ef766f776. При reset до или после записи reader в `inspect-cpu-step-rtl` и `reopen-cpu-step-parity` сравнивает SHA всех 65536 байт с независимым кадром на границе reset и после последнего фронта. Счётчик принятых записей различает 0/1 даже при совпадающем байте. Отказ T29-LIVE-STEP-MEMORY. Профиль STA-first и схемы прежние. SourceReviewed, BuildConfirmed, acceptance и обмен NotRun. CPU/Host предоставляет STA request, capture, SEM и образ, владелец цели — календарь, RAM/Host — события и image SHA. [Очередь](../../TEST_TODO.md#t29rw48--reset-image-binding).

### FG-04/07/11/14 · T36/RW54 · Guarded all-bank commit replay

Редактор Codex Core CLI, ram ведёт извлечение цепочек записи, rom обновил фазу 04 и M13. Core HEAD и tree 152ac25ba3b50dde8c20c86573bd2dff5861d9a9 731fa5acd0e0ed6d54afdc645d8249ebed785df4. Входящий diff содержал предыдущие правки общего фронта HWIR, probe calendar, reset-image STA, фаз 03/04, матрицы, очереди и handoff. Итоговые blobs GuardedRamRtlInspectCommand.cs 415c50b04e6eb8e2ac3ac85de9cdb185cbeed53e, GuardedRamBankWrites.cs 0ab8e7777c75b5f94bf41b5b9e02c6e77bb2089e, GuardedRamProbeCoverage.cs cdecbf371f587c6f76f516f16280c3a2fd473021. Параллельная правка G0/P15 касается только локальной сверки аудита. Контракты обмена, profile pins и права на публикацию прежние.

От `csharp-hls produce` и GuardedRamTrace через `prepare-guarded-ram-rtl`, `inspect-guarded-ram-rtl` и `inspect-guarded-ram-circt-probe-parity` reader сопоставляет выбранные write mux всех банков с группой независимых записей. PC ожидания подтверждаются непосредственно mux регистров чтения. Два пути после удаления wait сравниваются по commit, фазе и Step. Проверяются числа транзакций, фронтов и записей, coverage объявленных lanes, порядок vectors/v1 или v2 и истории целых банков при каждом завершении. До четырёх банков, 256 пар writers, 64 транзакции. При расхождении InvalidDataException до replay, включая FG14-GUARDED-BANK-WRITES и FG14-GUARDED-COVERAGE. External probe наблюдает один банк. Независимый cold replay связывает BIR symbols, schedule и полноту lane list. SourceReviewed и BuildConfirmed CLI Release `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, обмен и acceptance NotRun. Kernel owner передаёт независимые vectors и BIR, Host/Linux — четыре capture, target owner — mapped netlist для sharing. [Очередь](../../TEST_TODO.md#t36rw54--guarded-all-bank-commit-replay).

### FG-16/M02 · Fresh shape in index ranges

Редактор arrays, ревью Codex Core Roslyn. Те же HEAD, tree и конфигурация. OwnedConstantLookup.cs 7a733e6e03236349534c3bc29134ffef1d9c6227, OwnedConstantLookup.FreshBoundedArray.cs 2013d3b923434fe367f17a15c90bb126998fa46a. В штатной скалярной ветви `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir` доказательство индекса принимает shape queries свежего нулевого массива ранга 1…4. Все оси проверяются с общими budget 2048 и depth 32, каждая длина 0…256, объём до 256. UpperBound на пустой оси равен −1. При недоказанной границе сохраняется отказ профиля. Штатный lowering проходит размеры слева направо, затем индекс. SourceReviewed, BuildConfirmed, acceptance и cold-open NotRun. Kernel owner передаёт CLR значения и порядок эффектов, target owner — расписание, Host/Linux — capture. [Очередь](../../TEST_TODO.md#fg-16--fresh-index-acceptance).

### FG-10/T06 · A04 · unsigned ties-even · Proposed

Редактор Codex Core Numeric/FU. HEAD и tree 152ac25ba3b50dde8c20c86573bd2dff5861d9a9 731fa5acd0e0ed6d54afdc645d8249ebed785df4. В рабочем diff уже есть T36/RW54, T29/RW48 и FG-16/M02 с фазами и очередью. Core ведёт FixedPointMultiplyProfiles.cs, FixedPointMultiplyProfile.cs, FixedPointPipelineReplay.cs, CSharpHlsCompileService.FixedPoint.cs и usage CSharpHlsProduceCommand.cs. Дополнительный локальный профиль `unsigned16-nearest-ties-even-wrap` в `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-nearest-ties-even-wrap --fixed-point-fraction F --architecture fixed --stop-after rtl --clocked-rtl CandidateOnly`. F 1…16, ushort → uint, маска чётности 1u, смещение 2^(F−1)−1, два сложения, логический сдвиг и unchecked ushort. Reader Core Verification принимает закреплённые vectors/v1 после проверки request, snapshot, schedule, profile, HWIR, RTL и файла vectors. Формы JSON и границы передачи между проектами прежние. Kernel owner передаёт независимые CLR значения, target owner — расписание, Host/Linux — захват. Исполнение и обмен NotRun.

### FG-10/T06 · A04 · unsigned ties-even · Core candidate

Редактор Codex Core Numeric/FU, rom ведёт Core Verification и фазу 06. HEAD 152ac25ba3b50dde8c20c86573bd2dff5861d9a9, tree 731fa5acd0e0ed6d54afdc645d8249ebed785df4. Локальная ревизия дополняет запись Proposed выше. Blobs FixedPointMultiplyProfiles.cs a3741ac44373da7320a15548d0c9f6902fdee9e4, FixedPointMultiplyProfile.cs a3cc55c09c48737f26be18a2e0dee942910e4b4b, FixedPointPipelineReplay.cs 591165f2a5b3764d6f506293865cf6f6ec044ac8, CSharpHlsCompileService.FixedPoint.cs a7d1a50818a95a2e3fc5525a89ded08269328f36, CSharpHlsProduceCommand.cs 60740cec9e6c696258d6c6305637cbc89c2df15a. Профиль проверяется в IsSupported, typed admission и повторно в физическом binding. Оба widening имеют zero extension. Счётчики остаются Int32, оба bias operands имеют тип UInt32. Сумма ограничена 65535²+32768. CLI выдаёт NearestTiesEven и Wrap. Подмена знака, маски, shift pin или порядка сложений даёт FG10-FIXED-MUL, несовпадение транзакции — FG10-FIXED-REPLAY. Последний проверенный потребитель по исходникам FixedPointPipelineReplay при передаче vectors. Выдача CandidateOnly. Обмен, захват и квалификация NotRun. [Очередь](../../TEST_TODO.md#fg-10--unsigned16-nearest-ties-even-wrap).

### FG-08/09/14 · A03 · P07 · Joint reset coverage

Редакторы sta и Codex Core Architecture, фаза 05 — sta. Та же база. Blobs CSharpHlsCompileService.DualElasticReplay.cs e480a221351818ee97819e9e7108eccd9383a672, CSharpHlsCompileService.DualRootCommand.cs ba5093e184e3a41cdbe06cf302910f7c8972d789, CSharpHlsCompileService.DualRootExt03.cs 35dea1a285508e6e154b30df369b2cb569832bfb, CSharpHlsCompileService.cs 7643ebbe8bd7eebdb726ef6534ee1193f813bfbe, Program.cs 64bc58f133de5e0728e5006eace483305a9ea89c. CLI принимает `--dual-elastic-require-coverage joint-reset-v3` при инспекции обычной пары и через `dual-root-inspect`. Обязателен stall общего выхода прямо перед синхронным reset при наличии pending обоих workers. До следующего reset каждый должен завершить хотя бы одну передачу. Режимы true и round-robin-v2 сохраняются. Coverage после conservation и до проверки EXT03, отказ FG-08/09-COVERAGE. Владелец kernel передаёт независимые очереди и vectors, Host/Linux — RTL capture и tool pins. Report schema прежняя, обмен и приёмка NotRun. [Очередь](../../TEST_TODO.md#fg-080914--joint-reset-coverage-v3).

### FG-16/M02 · Owned local shape in index ranges

Редактор Codex Core Roslyn, review arrays. Та же база. Blobs OwnedConstantLookup.FreshBoundedArray.cs e5cfabd9307f60df19fd72a82b94a4827e627a56, OwnedConstantLookup.cs eda0694a6641309c902050bad3452239ad84d461, OwnedConstantLookup.Shape.cs 47ad17bece18da472ee9efedd01e0e46ec8d31c2, BehavioralScalarExpressionLowerer.cs 03cc88a6517f1d88056bd99b9307d0e0491bec24. От штатного scalar produce через TryIndexRange проверяется единственное объявление формы точного локального символа в исходном SemanticModel. Исходные extent intervals используются при доказательстве, в typed BIR опускается текущее чтение ранее захваченных SSA значений. CFG read связывается по дереву, символу, типу и span. Анализ использований делит оставшийся бюджет с доказательством индекса. Неподдержанный выход ссылки, недоказанный индекс или исчерпание бюджета сохраняют штатный отказ до HWIR. Владельцы независимого CLR oracle, schedule и захвата указаны в [очереди](../../TEST_TODO.md#fg-16--local-shape-index-range).

Все три изменения SourceReviewed. Release CLI BuildConfirmed на указанном рабочем дереве по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение и 0 ошибок. Фактическое исполнение, приёмка, cold reopen и внешние захваты NotRun. Тесты не создавались и не запускались. P15 на той же ревизии имеет tracked страницу у штатного reader, Host/CI передаёт полный лог. G0 ждёт утверждённые binding manifest/lock CPU/HB, SEM1/SEM2 для STA ждут независимые ожидания владельца CPU.

### T29/RW48 и C624 · Стимулы RAM и привязка NOP

Редактор Codex Core Verification, чтение sta и rom. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff пуст. Blobs LiveCpuStepMemoryObservation.cs 6cedb614494e87f981c10868e6ccf987e17f28e2 и CpuWindowCheckpointReader.cs 835074f6751823c373c5c5756681af53319d6bb0. Reader RAM в `inspect-cpu-step-rtl` и `reopen-cpu-step-parity` сверяет входы трёх hold перед первым store, hold после него, idle после busy и весь reset Q. При отклонении T29-LIVE-STEP-MEMORY. `inspect-cpu-window` сверяет Step с закреплёнными расписаниями STA, полноту строк NOP и идентичность BIR всех NOP. Точную привязку ProcessOp проверяет последующий Roslyn replay. Контракты и pins прежние. SourceReviewed и CLI Release BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2202 предупреждения, 0 ошибок. Исполнение, обмен и приёмка NotRun. SEM1/SEM2 ожидает утверждённые CPU/Host кадры, RAM/Host передаёт независимые события и образ, target owner — календарь, Host/Linux — захваты. [T29](../../TEST_TODO.md#t29rw48--store-hold-and-busy-start-stimulus) · [C624](../../TEST_TODO.md#c624--retained-nop-symbol-binding).

### C624 · FG-03/06/12 · ProcessOp identity in retained NOP

Редактор Codex Core Orchestration. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал T29 stimulus и первый C624 Step/NOP reader, соответствующие фазу 03, матрицу, очередь и журнал. CpuWindowCheckpointReader.cs blob 307a9b11262958f90884410e3a44d670b91d8267. В окне с NOP Store Retain/Open после проверки pins читает exactSymbol заголовка STA BIR schemaVersion 1 с ограничением глубины 48 и запретом дублирующих свойств. Сверяет один ProcessOp во всех STA и NOP наряду с установленной привязкой Step. Заголовок читается на границе Orchestration, полный typed decode, effect map и Cma replay остаются в CLI через Roslyn. Новые поля или межпроектные зависимости не добавлены. При расхождении InvalidDataException. SourceReviewed, CLI Release BuildConfirmed с 2202 предупреждениями и 0 ошибок по штатному `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`. Acceptance и cold-open NotRun. CPU/Host передаёт независимые SEM и retained checkpoint обеих схем. [Очередь](../../TEST_TODO.md#c624--retained-nop-symbol-binding).

### C593 · RW47/T28 · FU axis bound resource

Редактор Codex Core CLI, ревью arrays. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff T29, C624 и соответствующая документация. CpuWindowPhysicalAxes.cs blob b3e68f927e6dc5dd4bed8b9f5a75bef952b72a37. После cold-open обеих пар `pipeline compare-cpu-window --change target-fu-budget|target-fu-capacity|target-fu-ii` проверяет, что каждый изменённый non-memory ресурс привязан к операции STA либо к отдельному слоту OperandAddress/CmaComplement в подтверждённом календаре. Смешанная ось или неиспользуемая строка даёт FG-CPU-WINDOW-TARGET. Сравнение прочих полей и существующие схемы прежние. SourceReviewed, CLI Release BuildConfirmed с 959 предупреждениями и 0 ошибок. Фактическое сравнение и acceptance NotRun. CPU/Host передаёт независимые SEM и закреплённые пары, владелец цели — календари C552–C554. [Очередь](../../TEST_TODO.md#c593--fu-axis-bound-resource).

### C624 и T29/RW48 · Shared calendar и restart после store reset

Редактор Codex Core Orchestration/Verification, ревью g0 и arrays. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff содержал C624 ProcessOp identity, C593 FU resource, T29 stimulus и их документацию. Итоговые blobs CpuWindowCheckpointReader.cs 80af4569c69708002bdc95bbd533e9fc58d720a2, LiveCpuStepMemoryObservation.cs dd3253121754ade6b383465d4f53d430edccef6f. При Retain/Open shared сопоставляется с ReserveSingleAdder по отдельным операциям OperandAddress/CmaComplement и полному календарю каждого кадра. При несовпадении InvalidDataException. В `inspect-cpu-step-rtl` и `reopen-cpu-step-parity` оба store-reset профиля требуют непосредственно следующий разрешённый start и один fetch в Q на последнем фронте, с исходными PC/A, без приёма в RAM, fault или retirement. При несовпадении T29-LIVE-STEP-MEMORY. Схемы и правила pins прежние. SourceReviewed, CLI Release BuildConfirmed с 959 предупреждениями и 0 ошибок в итоговой инкрементальной сборке. Исполнение, обмен и acceptance NotRun. CPU/Host передаёт утверждённые SEM и retained пары, target owner — расписание, RAM/Host — независимые события, Host/Linux — захваты. [C624](../../TEST_TODO.md#c624--rebuilt-shared-frame-calendar) · [T29](../../TEST_TODO.md#t29rw48--store-reset-restart-boundary).

### T36/RW54 · FG-07/11/14 · VCD input transitions

Редактор Codex Core CLI, ревью g0 и arrays. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал C593, C624, T29 и документацию. GuardedRamBankVcd.cs blob 3c9d7bc07beb0a15cd9802de8c21244cc0873e32. `inspect-guarded-ram-circt-probe-parity --probe-vcd true` после ReplaySingle и сверки четырёх VCD pins проверяет не только финальный уровень, но и записанные изменения clock и входных портов каждого 1 ns слота. Изменение допускается к запланированному уровню, повтор того же уровня допустим. Отказ при лишнем переходе с возвратом, при X/Z после установленного входа или при незакрытом начальном dumpvars. Диагностика FG14-GUARDED-BANK-VCD. Схемы, max VCD 4 MiB и pins прежние. SourceReviewed, CLI Release BuildConfirmed с 959 предупреждениями и 0 ошибок. Исполнение, обмен и acceptance NotRun. Host/Linux передаёт четыре exact captures, карту Q и VCD, target owner — mapped netlist для sharing. [Очередь](../../TEST_TODO.md#t36rw54--vcd-input-transitions-within-a-stimulus-slot).

### FG-16/M02 · CFG source-owned array index proof

Редактор Codex Core Roslyn, review arrays. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал C593/C624, T29 и T36 VCD с фазами и очередью. Blobs OwnedConstantLookup.cs fa915bf2dcdfdcc5700d4d27b782c51b4e0e0e6a, OwnedConstantLookup.FreshBoundedArray.cs 191f6c5106d4ebce93619a7dfda473de3cb12f15, BehavioralScalarExpressionLowerer.cs 03b9a5d2559d8a22a384fc602cec444fb18c6f64. Штатный scalar produce при CFG lowering использует исходный SemanticModel для proof выражений индексов immutable table и fresh zero reads, если совпадают дерево, spans и типы координат и exact receiver. Сравнение receiver использует ILocalSymbol, static field symbol или точный site свежего new. В typed BIR используются операции текущего CFG, с порядком размеров и координат. Вне доказанного диапазона сохраняется штатный отказ. SourceReviewed, CLI Release BuildConfirmed с 1171 предупреждением и 0 ошибок. Исполнение, cold reopen и acceptance NotRun. Kernel owner передаёт CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m02--cfg-source-owned-array-index-proof).

### FG-16/M03 · CFG jagged index proof

Редактор Codex Core Roslyn, review arrays. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал FG-16/M02 proof, T36, T29, C593/C624 и документацию. Blobs OwnedConstantLookup.Jagged.cs 3f209424f8b791685c96cb53d905eb8a47f743fd, OwnedConstantLookup.FreshBoundedArray.cs 7d62503d4c42749beb629d73fac0981ee2ebf4dd, BehavioralScalarExpressionLowerer.cs 6eeabbc8004d8b3c8c2b948f0774fbe09c53b225. В штатном scalar produce CFG-вызовы LowerJagged и LowerRowProperty используют исходную форму только для проверки диапазона и корреляции. Сопоставляются координаты, точный символ таблицы или site аллокации и не более одного вложенного доступа к строке. Возвращаемый JaggedRows.Index остаётся текущим CFG operand. Захват полного array receiver остаётся вне допуска. При нарушении доказательства штатный отказ до HWIR. SourceReviewed, CLI Release BuildConfirmed с 2130 предупреждениями и 0 ошибок по штатному `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`. Acceptance, cold-open и исполнение NotRun. Kernel owner передаёт CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m03--cfg-jagged-index-proof).

### FG-15/O14 и FG-16/M02 · CFG delegate receiver и dimension proof

Редактор Codex Core Roslyn, review delegates и arrays. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал T29, C624, C593, T36 и FG-16/M02/M03. Blobs ImmediateStaticDelegate.cs 837e10021d94b6912d53ea4dfbae86e8ddbaa519, RoslynBehavioralScalarControlFlowBuilder.cs 16f93975d0a7989b0cc943f0ca5ce58ee442bea3, BehavioralScalarExpressionLowerer.cs 4fe991b6525c050c8f0f5b13810e081121fd2fec, OwnedConstantLookup.FreshBoundedArray.cs a9366440a57de280185d6628072f4aca597d4dfd. При штатном scalar produce CFG хранит exact static method group только для того же immediate invocation. Join требует одну definition по всем predecessor; scalar capture не может заменить delegate binding. LowerOwnedCall использует текущие аргументы. Для fresh массивов доказательство размеров может использовать source allocation того же дерева, типа и spans координат; lowering сохраняет CFG размеры. Ограничения scalar profiles прежние. SourceReviewed, CLI Release BuildConfirmed с 2130 предупреждениями, 0 ошибок. Исполнение, cold reopen, acceptance NotRun. Kernel owner передаёт независимые CLR векторы, target owner — расписание, Host/Linux — capture. [FG-15](../../TEST_TODO.md#fg-15o14--cfg-immediate-delegate-capture) · [FG-16](../../TEST_TODO.md#fg-16m02--cfg-fresh-dimension-proof).

### FG-15/O14 · CFG method-reference identity

Редактор Codex Core Roslyn, review delegates. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал предыдущие CFG receiver и array proofs, T29/T36/C624/C593. Blobs ImmediateStaticDelegate.cs ec42904acfa8b7520ac83afe3e5e143932bdeae9, RoslynBehavioralScalarControlFlowBuilder.cs ba4b7107f3a829aac70f37fa507c58409896a386. Штатный scalar produce связывает receiver по точному символу и tree/span method reference внутри исходного immediate invocation с тем же типом делегата. Join проверяет непересечение scalar/receiver slots и общий предел 64. LowerOwnedCall и исходная admission сохраняются. SourceReviewed, Release CLI BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение, 0 ошибок. Исполнение, cold reopen, acceptance NotRun. Kernel owner передаёт независимые CLR значения, target owner — schedule, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-15o14--cfg-immediate-delegate-capture).

### FG-10/T06 · unsigned16 floor saturate

Редактор Codex Core Numeric/FU, replay delegates. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный локальный diff 16 файлов (CPU Step, C624/C593, T36, array/delegate CFG и документация), сохранён. Новые blobs FixedPointMultiplyProfiles.cs 0493fbe11fb29e99bfa2e432165b1056afb52e21, FixedPointMultiplyProfile.cs a130a3d703038842cadd790f58f5bfadbb5d0318, FixedPointPipelineReplay.cs 7b1efb9e164b1822c81af610ef45b8b42f2c2ed4. Core-only профиль существующего fixed-point-mul-v1 (F=1..16), без новой межрепозиторной схемы. Штатный produce и reader fixed-point-inspection/v1, закреплённые request/snapshot/schedule/profile/HWIR/RTL, проверка 7 операций и unsigned clamp, отказ FG10-FIXED-MUL. SourceReviewed, Release CLI BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6177 предупреждений, 0 ошибок. Исполнение и обмен NotRun. Kernel owner — независимые pinned request и vectors, target owner — fixed schedule, Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-10--unsigned16-floor-saturate).

### FG-08/09/14 · A03 · shared-slot-v4

Редактор Codex Core Architecture, проверка и документация delegates. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный локальный diff 20 файлов включал CPU Step, C624/C593, T36, CFG массивов и делегатов, fixed-point и документацию. Blobs DualElasticTransferReplay.cs 14aa46a8d86b8573453369d17e15207edd05a781, CSharpHlsCompileService.DualElasticReplay.cs 462cf6eb5702302338c5e7a4f105a188eb0d738c, DualRootCommand.cs f2b08627e7367502c85b6584a727cc2196964813, DualRootExt03.cs e594a0b356b451bcf6f2df195578da3fd336fa9d, CSharpHlsCompileService.cs f8f1c3cf1d80d84f400c13577c83fd8daf41053d, CSharpHlsProduceCommand.cs 4c125bcce6bdad626f9329a1d34d40a5e58faaba, Program.cs 7969c809c80a01cabf2390c5f75c69b8fc293ac0. Штатные `csharp-hls produce --result-format elastic-dual-v1` и `csharp-hls dual-root-inspect` принимают `--dual-elastic-require-coverage shared-slot-v4` с прежними pins и лимитами 5…4096 фронтов для EXT03. Модель считает обе смены владельца занятого слота на фронте retirement. Неполное покрытие даёт FG-08/09-COVERAGE. Core-only расширение опции, схемы обмена прежние. SourceReviewed, Release CLI BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, после обновления help 959 предупреждений, 0 ошибок. Приёмка, Host launch и cold reopen NotRun. Kernel owner передаёт независимые tuples и pre/post-edge vectors, target owner — schedules, Host/Linux — captures и tool pins. [Очередь](../../TEST_TODO.md#fg-080914--shared-slot-coverage-v4).

### T36/RW54 · FG-07/11/14 · Falling slot bank Q

Редактор Codex Core RAM, документация g0. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный локальный diff 28 файлов включал T36 clock/input transition checks, CPU Step, C624/C593, CFG массивов и делегатов, fixed-point и dual elastic. Blob GuardedRamBankVcd.cs 193940bc8d4f58ff966c28f927b14d98bd4b0377. `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true` проверяет обновления Q выбранного банка во всех четырёх VCD. Изменение на low slot отклоняется как FG14-GUARDED-BANK-VCD до сохранения нового значения, даже если следующий update его восстановит. High snapshots по-прежнему проверяются через независимую модель памяти по зарегистрированным write events. Схема map v1, pinned plan/capture/RTL/VCD и предел 4 MiB прежние. SourceReviewed, Release CLI BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, Host exchange и cold reopen NotRun. Host/Linux передаёт captures и CIRCT cell map, kernel owner — независимые ожидания, для вывода о physical sharing требуется mapped netlist. [Очередь](../../TEST_TODO.md#t36rw54--falling-slot-bank-q).

### FG-04/C550 · Bounded RAM disjoint address bits

Редактор Codex Core Memory SSA, документация g0. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff включал T36 VCD, dual elastic, T29/C624/C593, CFG массивов и делегатов, fixed-point и документацию. Blob RoslynBoundedRamMaterializer.cs 9a5cfafe628a087a922579252169d3e0dd78d8ac. Штатный SDK `HardwareCompiler.Memory.ExtractBoundedRamAsync` и retained Memory BIR используют прежнюю signed 32-bit форму AND→ADD→AND для встроенных OR/XOR с непересекающейся положительной константой в пределах глубины RAM. Exact helper остаётся в пределах существующей pin/closure проверки. Retained reader, порты, memory versions и схемы прежние. За пределами доказанного адреса применяется существующий профильный отказ. SourceReviewed, Release CLI BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение, 0 ошибок. Исполнение, cold reopen, Host capture NotRun. Kernel owner предоставляет C# и независимые CLR адреса и байты, target owner — bank/port config, Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-04c550--bounded-ram-disjoint-address-bits).

### FG-03/C01 · Nested Boolean short-circuit

Редактор Codex Core CFG/FSM, документация delegates. Core HEAD 317f7d0801f64d3cac83db420aa959e1af3e461f, tree 9c0933a8ea9acf71ddb83115b178bc43ea111681. Исходный diff 30 файлов включал C550, T36, T29/C624/C593, CFG массивов и делегатов, fixed-point и dual elastic. Blob RoslynScalarOperationFacts.cs 4170e37a2ef0eb4b6d95ed7ff8b7ded34d48d69c. Штатный pinned `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed` применяет прежний рекурсивный анализ тотальности к Boolean-операндам точного сравнения и допускает typed integral default как ноль в behavioral пути. CFG/SSA lowering, лимит глубины 64 и retained typed BIR comparison сохраняются. Недоказанный short-circuit даёт HWR0405, включая вызовы helper в операнде. SourceReviewed, Release CLI BuildConfirmed `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение, 0 ошибок. Исполнение, cold reopen и acceptance NotRun. Kernel owner передаёт независимые CLR ожидания, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-03c01--nested-boolean-short-circuit).

## FG-16/M01 · Framework Empty shape in index bounds

Core Roslyn, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Рабочие blobs `OwnedConstantLookup.FreshBoundedArray.cs f635e2c5d104997f004311d5666cc6d658417e14`, `OwnedConstantLookup.cs aa04260bcac23875da0f353972f90d17baf7e951`, `BehavioralScalarExpressionLowerer.cs d7633c7ce90d91d9e9e4a8a213a7ff27138be8e9`. Локальное изменение в Core делит одно значение shape между range proof и scalar BIR emission. Действующие exact symbol, scalar SZ-array и axis-0 ограничения сохраняются. Общая схема и межпроектный контракт прежние.

Штатный entry `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, далее range proof таблицы или bounded массива и типизированный lowering. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2130 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m01--framework-empty-shape-index).

## T29/RW48 · RAM reader CPU frame

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs 90e60715c27866904b978d43056ee5efe67120a0` включает ранее записанные локальные правки reader и новую сверку reset/retirement с независимым CPU кадром. Общий CheckCore используется в `pipeline inspect-cpu-step-rtl` и обоих RAM наблюдениях `pipeline reopen-cpu-step-parity` после pinned STA-first `pipeline preview-cpu-step`. Условия сверки, schema и pins описаны в существующем профиле. Новый типизированный отказ `T29-LIVE-STEP-MEMORY` при расхождении reset с первым кадром или A/cycles на retirement. Межпроектный контракт прежний.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, обмен и cold reopen NotRun. CPU/Host — утверждённые SEM кадры и образ 64 КиБ, RAM/Host — наблюдения событий и итогового образа, target owner — календарь, Host/Linux — captures, receipt и tool pins. [Очередь](../../TEST_TODO.md#t29rw48--ram-reader-cpu-frame).

## FG-05/06/A06 · Fixed negation wiring

Core Orchestration, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Рабочие blobs `ConditionalUnitAllocation.cs 5bee08c8843b3e888035f09afc272c80702d9c11`, `FixedPipelinePlan.cs 52a6891801b8ee4d49d50b87ef5cef26781603a9`. Локальная сверка fixed signed Int32/Int64 negation использует общий matcher с allocation. Проверяются точный BIR operand, нулевая константа того же типа, wrapping subtraction и отсутствие fault. Перед forwarding несоответствие даёт `Fixed HWIR negation differs from the BIR projection`. Общая схема, pins и межпроектный контракт прежние.

Штатный entry `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, потребитель `FixedPipelinePlan.Build`. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2203 предупреждения, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — отдельные расписания, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#fg-0506a06--fixed-negation-wiring).

## FG-06/A07 · Fixed ROM image

Core Roslyn/Orchestration, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Рабочие blobs `BehavioralScheduleProjection.cs 176fdd137a766440cb1d93a58ed4705d2176e5bd`, `BehavioralScheduleProblemBuilder.cs d97f79fc1b21aa8ccf31bd2bed5c4be447927859`, `BehavioralFunctionHwirMaterializer.cs 72c5ca1df1bdb9da3f4b47b15c52f5268f27961d`, `SemanticCheckpointCodec.cs 1e3818aff2e23f5a97a7d65fb64a06e005b5296e`, `ArchitectureCheckpointCodec.cs 66bf9126f76dbc74154bfac40192d00cab7a1170`, `FixedPipelinePlan.cs 289650674379537d13bfc8cfd10af97907e2ee8c`. Рабочий FixedPipeline blob включает предыдущую сверку negation и новую сверку ROM. Поле RomImage используется внутри Core и исключено из serialization. При reopen тип и слова приходят из свежего admission после штатного сравнения checkpoint bytes. Схемы и межпроектные pins прежние.

Штатный entry `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, потребитель `FixedPipelinePlan.Build`. Адрес, тип результата и упорядоченные слова сверяются до forwarding, отказ `Fixed HWIR ROM differs from the BIR projection`. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6183 предупреждения, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-rom-image).

## FG-06/A07 · Fixed literal payload

Core Roslyn/Orchestration, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Рабочие blobs `BehavioralScheduleProjection.cs d16765ec87036fb3e6bc7570e7df4b87c700ed6d`, `BehavioralScheduleProblemBuilder.cs d0d72826e3a133abded77a35fccb4cb8594735a6`, `BehavioralFunctionHwirMaterializer.cs 690e041d49cbf0b4ad925e111cbdbd3b1bdbfde6`, `HardwareScheduleComposition.cs 81a6160e5d668ff68815e8c118d36e5d15970fd5`, `FixedPipelinePlan.cs 430adcd3e1a861f8eb8a9b90edcaa216edbbf102`. Рабочие blobs включают предыдущую сверку ROM и текущий literal payload. Совместное расписание сохраняет literal evidence по scoped SSA. Поле InputLiterals используется внутри Core и исключено из сериализации. При повторном открытии evidence берётся из свежего admission после штатного сравнения checkpoint bytes. Схемы и межпроектные pins прежние.

Штатный entry `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, потребитель `FixedPipelinePlan.Build`. Тип и биты каждого BIR-литерала сверяются до forwarding, отказ `Fixed HWIR literal differs from the BIR projection`. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6187 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-literal-payload).

## FG-06/A07 · Fixed port types

Core Roslyn/Orchestration, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Рабочие blobs `BehavioralScheduleProjection.cs f20153b44d56090344479ee032efbe07b6ac13c5`, `BehavioralScheduleProblemBuilder.cs e26c73cef27200420300b646e23869c77ced5318`, `BehavioralFunctionHwirMaterializer.cs c558ff00e76c80c0194da018f29725858d1c7b48`, `HardwareScheduleComposition.cs d5a8800fd36e92215a3c49ce2528fe68dc73317b`, `FixedPipelinePlan.cs 69bfec569cca52b3e1a896225e4eb62e5d4ee366`. Рабочие blobs включают предыдущие ROM/literal проверки и текущую проверку formal/return types. Типы хранятся внутри Core, исключены из сериализации и восстанавливаются из свежего admission после штатного сравнения checkpoint bytes. Схемы и межпроектные pins прежние.

Штатный entry `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, потребитель `FixedPipelinePlan.Build`. Тип формала по ordinal и порядок/типы выходов сверяются до forwarding. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6189 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-port-types).

## FG-10/T06 · Fixed replay stage conservation

Core Verification, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `src/CircuitWeave.Verification/FixedPointPipelineReplay.cs 63b76b602e9ce45fd840480ab4a0fd37d451f351` включает прежние unsigned clamp изменения и новую проверку. При каждом фронте valid каждой стадии сверяется с независимой моделью, выполняется accepted=retired+dropped+inFlight. Выходной valid относится к уже завершённому retirement. Потребитель отказывает при scalar operation вне конуса результата. Схемы профилей и pins прежние.

Штатный entry `csharp-hls produce --result-format fixed-point-mul-v1 --architecture fixed --stop-after rtl --clocked-rtl CandidateOnly` с pinned vectors, потребитель `FixedPointPipelineReplay.Replay` после `FixedPointMultiplyProfile.CheckPhysical`. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 3947 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые arithmetic vectors, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-10--fixed-replay-stage-conservation).

## G0 · Исторические binding inputs

Core CI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. SourceReviewed. Новая запись фиксирует исторические blobs и job P15, production diff этого этапа отсутствует. Исторический manifest содержит proposed AddWord для Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`. Исторический lock example имеет статус NOT_QUALIFIED, null digests и пустые bindings. Штатные потребители нужного sample path — P00, P05, Golden AddWord, INT12 и net11 architecture. Блокер G0 на стороне CPU/HB binding owner — подтверждённые manifest/lock bytes, origin и внешние pins для этих потребителей. Core CI связывает inputs с workflow после подтверждения. P15 отдельно имеет ожидаемую страницу в tracked tree. Текущий clean-checkout запуск и обмен NotRun. [Точные blobs, SHA256 и job](../../TEST_TODO.md#g0--historical-binding-inputs).

## T36/RW54 · Rising slot bank Q

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `GuardedRamBankVcd.cs 0787531179bea61ddd9f3527853f7c225c4632e0` содержит ранее записанную проверку falling slot и новую сверку rising slot. Штатный вызов `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true`. После начального reset reader четырёх VCD требует не более одного перехода к известному значению на ячейку за rising slot и сверяет итоговый Q по модели памяти. Повторный переход или unknown даёт `FG14-GUARDED-BANK-VCD`. Схемы и pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение и обмен NotRun. Kernel owner передаёт независимые ожидания, target owner — два плана для единого pinned BIR, Host/Linux — четыре утверждённых захвата, CIRCT cell map и tool pins. Mapped netlist остаётся отдельным входом для доказательства physical sharing. [Очередь](../../TEST_TODO.md#t36rw54--rising-slot-bank-q).

## T29/RW48 · RAM reader response fault state

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `LiveCpuStepMemoryObservation.cs f6d2c38c3574cce3903a7cdb77be44e980f8b35f`. Общий reader `pipeline inspect-cpu-step-rtl` и `pipeline reopen-cpu-step-parity` сверяет fault и sticky retry с независимым CPU кадром и pre-edge Q. Проверяет phase, A, cycles, opcode и operand latches; после disabled reset проверяет PC и A при выдаче fetch до его принятия. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. Формат и pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, обмен и cold reopen NotRun. CPU/Host предоставляет независимые STA-first кадры и образ 64 КиБ, RAM/Host — события и образ, target owner — календарь, Host/Linux — захваты и tool pins. [Очередь](../../TEST_TODO.md#t29rw48--ram-reader-response-fault-state).

## FG-16/M01 · Checked framework Empty shape

Core Roslyn, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `RoslynScalarOperationFacts.cs c3b29da3ad07907791e892bc26a837a6b6c0a78c` включает прежнюю проверку Boolean short-circuit и новое singleton range для exact immediate framework Empty shape. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`. Checked destination range proof используется в preflight и typed lowerer. Int64 length сохраняет исходный тип до преобразования. Выход за диапазон даёт HWR0404. Схемы и межпроектные pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m01--checked-framework-empty-shape).

## FG-06/A07 · Fixed direct operation types

Core Roslyn/Orchestration, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Рабочие blobs `BehavioralScheduleProjection.cs a1eedf9d864cf6c5d5ca34f702edeb96688dc187`, `BehavioralScheduleProblemBuilder.cs 7dc08bf5e946dd58c8107ff5359bf159d270fc7a`, `ConditionalUnitAllocation.cs 50539d72a73dcd34d0f720a642dd7eb8d945eaa0`, `FixedPipelinePlan.cs fa3fff1ae8a78c05cc0936e79544247495aa2819` включают предшествующие проверки и новое связывание exact result type. Синтетический routing Select получает тип своего маршрута. FixedPipeline сверяет direct nodes до forwarding и требует Wrap/None. Поле ResultType исключено из serialization и восстанавливается из свежего admission после штатного сравнения checkpoint bytes.

Штатный entry `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after hwir`, потребитель `FixedPipelinePlan.Build`. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1130 предупреждений, 0 ошибок в финальной инкрементальной сборке. Исполнение, cold reopen и обмен NotRun. Kernel owner — pinned C# и CLR-векторы, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-06a07--fixed-direct-operation-types).

## C593/RW47/T28 · Paired retirement comparison

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `CpuWindowInspectCommand.cs f85c81c489c16c9fb014a06c657e11311ca5f1ad`. Штатный вход `pipeline compare-cpu-window`. После cold replay reader сопоставляет по отдельности streams dedicated и shared для осей source/reference/options и target/isolated physical. Сравнивает ordinal, PC/A, architectural cycles, ordered reads/write и SHA образа до и после кадра. Отказ указывает сторону и ordinal. Схемы и pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. CPU/Host предоставляет независимые SEM и образ 64 КиБ, target owner — расписания, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#c593--paired-retirement-comparison).

## FG-15/O14 · Immediate delegate literal default

Core Roslyn, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочие blobs `ImmediateStaticDelegate.cs f24db500848486c6a27fae8decb12f8a609069c5`, `BehavioralScalarExpressionLowerer.cs fadae724e6906e3a63865a3ef80fc1b61e7f1660`. Для exact immediate static delegate допускается implicit DefaultValue только как типизированный литерал с точным совпадением explicit default параметра Invoke без атрибутов. Явные аргументы вычисляются в исходном порядке и связываются по ordinal. SDK/CLI вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`, потребители exact admission и typed lowering. Схемы и межпроектные pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2130 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner предоставляет pinned C# и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-15o14--delegate-literal-default).

## FG-08/09/14 · EXT03 dual-root replay summary

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Файлы текущего этапа `CSharpHlsCompileService.DualRootCommand.cs`, `CSharpHlsCompileService.DualRootExt03.cs`, `CSharpHlsCompileService.DualElasticExt03.cs` и `Program.cs`. Прямой вызов `csharp-hls dual-root-inspect --include-replay-summary true` с существующими Host/capture pins. Opt-in CLI stdout v2 добавляет replay summary для двух workers после сверки захвата. Запланированы accepted/retired/dropped, edge counters и результат запрошенного coverage. Входные схемы, pins, лимиты и stdout v1 остаются прежними. Это результат для прямого CLI вызова Core, без подключения writer или reader HB/Host/Studio. Для приёмки нужны независимые ожидания и Host capture.

### FG-08/09/14 · EXT03 dual-root replay summary · реализация

Core CLI, редактор Codex. Рабочие blobs `CSharpHlsCompileService.DualRootCommand.cs 74f78fc5b07bc3d5ba10887edc755b834c79a431`, `CSharpHlsCompileService.DualRootExt03.cs 50ae9325e26b5556c09f92d07235755db7314894`, `CSharpHlsCompileService.DualElasticExt03.cs 0a0d916ae0b25d1b3b9731900a62d5b3701145b3`, `Program.cs 9eb40b70f01b940b2b736f855da79d1c83be408f`. CLI проверяет запрошенное покрытие и совпадение edge count модели и захвата до выдачи v2. Отказ без Host/capture или при неверном значении флага — `FG-08/09-EXT03`, при недостаточном покрытии — `FG-08/09-COVERAGE`. Обычный вызов сохраняет stdout v1. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner предоставляет независимые ожидания, target owner — расписания, Host/Linux — захват и tool pins. [Очередь](../../TEST_TODO.md#fg-080914--dual-root-ext03-replay-summary).

## C624 · Proposed mixed SEM vectors

Core/CPU, редактор Codex. Core HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Studio HEAD `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, tree `aa4bac7003e4d3c6e14aa0531b6f83c4ab65c5df`. Пять файлов Actual8080 совпадают с опубликованными SHA, локального diff в sample source нет. SourceReviewed, Proposed, execution NotRun. В SEM записаны два варианта STA → CMA → STA → NOP, normal 0100 и wrap FFFC, с ordered bus effects, PC/A на каждой границе и тремя SHA образа для каждого варианта. Разрешение допуска и схемы прежние. CPU/sample owner утверждает raw bytes и configuration, Host/HB передаёт независимые SEM2 pins одной попытки. Ближайший наблюдаемый результат после допуска — `pipeline preview-cpu-window` для закреплённых request и cpu-input. [Векторы](../CWFunctionalGapPlan/SEM1-SEM2-independent-vectors.md#c624-mixed-proposed-vectors) · [Очередь](../../TEST_TODO.md#c624--mixed-proposed-sem-vectors).

## FG-16/M02 · Checked fresh constant shape

Core Roslyn, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `RoslynScalarOperationFacts.cs ca9679b00089aa7d0e47dd3b7b0357d245d34b16`. General promoted range proof использует существующие shape binders без SSA table map только для immediate constant allocation. Сохраняются точные framework symbols, scalar type, axis и проверка initializer. Checked conversion uses destination bounds in preflight and typed BIR. Штатный вход `csharp-hls produce --result-format scalar-stage-v2 --architecture fixed --stop-after bir`. Схемы и межпроектные pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR значения, target owner — расписание, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-16m02--checked-fresh-constant-shape).

## FG-04/C550 · Bounded RAM overlapping OR

Core Roslyn, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `RoslynBoundedRamMaterializer.cs cd43febe1ad5d0008abc4f060a38615e89acdf4b`. В signed Int32 bounded 1R/1W профиле OR с positive literal меньше bank depth удаляет из inner mask заведомо установленные биты. Канонический AND→ADD→AND записывает уменьшенную маску и исходные offset/outer mask. XOR с перекрытием сохраняет отказ. Штатный вход `HardwareCompiler.Memory.ExtractBoundedRamAsync`, затем retained BIR extraction/materialization по исходным pins. Схемы и межпроектные pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 1171 предупреждение, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет pinned исходник и независимые CLR адреса, target owner — bank/ports, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-04c550--bounded-ram-overlapping-or).

## FG-10/T06 · unsigned16-ceiling-wrap

Core Numerics, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`. Предлагаемый opt-in профиль только для штатного Core CLI `csharp-hls produce --result-format fixed-point-mul-v1 --fixed-point-profile unsigned16-ceiling-wrap --fixed-point-fraction F` и Verification replay. Схемы результата и vectors прежние, диапазон F=1…16, шесть typed операций UInt16→UInt32, multiply, bias add, logical shift и truncate. Владение Core Contracts, Orchestration, Verification, CLI. Kernel owner поставляет pinned исходник и независимые арифметические ожидания, target owner — расписание, Host/Linux — захват. Межпроектный reader/writer не подключается.

### FG-10/T06 · unsigned16-ceiling-wrap · реализация

Core Numerics, редактор Codex. Рабочие blobs `FixedPointMultiplyProfiles.cs 720042e89ed33910aca35715c9b02708eb2fb2ef`, `FixedPointMultiplyProfile.cs 5b9a2decc00f477b37021636af3c0a9867435e5b`, `FixedPointPipelineReplay.cs 1fe3e361c68c03392f1f2e71ccb06094bad67cb0`, `CSharpHlsCompileService.FixedPoint.cs 789fb8b1b4086612c998bbe04137886fa08d53f3`, `CSharpHlsProduceCommand.cs 91a33809b9dc4e0b478bbd379b81a9ac7ac2ad52`. Шесть typed операций используют UInt32 bias 2^F−1 и UInt16 wrap. Независимый replay применяет DivRem и увеличивает частное при положительном остатке. Штатный потребитель `FixedPointPipelineReplay.Replay` после проверки physical bindings. SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6192 предупреждения, 0 ошибок. Исполнение, cold reopen и обмен NotRun. [Очередь](../../TEST_TODO.md#fg-10--unsigned16-ceiling-wrap).

## T29/RW48 · Stale fetch restart calendar

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `LiveCpuStepMemoryObservation.cs 06d615491183e2287ece5d7dcc81e9da3a4d97ae`. Общий reader native и paired native/CIRCT сверяет точные edges stale response, fresh start, disabled hold и второго reset. Запоздалый byte берётся из календаря принятого fetch, игнорируется CPU с сохранением idle/PC/A, новый fetch сверяется до его RAM acceptance. Несовпадение даёт `T29-LIVE-STEP-MEMORY`. Формат и pins прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 959 предупреждений, 0 ошибок. Исполнение, обмен и cold reopen NotRun. CPU/Host — независимые STA-first кадры и образ 64 КиБ, RAM/Host — события и образ, target owner — календарь, Host/Linux — захваты и tool pins. [Очередь](../../TEST_TODO.md#t29rw48--stale-fetch-restart-calendar).

## T34/RW52 · Retained CPU input pin

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочие blobs `CpuWindowRuntimeInspect.cs 6090e554f4f112bc376c2539818d6e6e0993ddde`, `CpuWindowRetentionReport.cs d62b6f69860326943b7c3081cb7be69894374604`, `Program.cs 88835ddd5d13dd15c2775aa8955336bbf0af22d4`. Штатный вход `pipeline inspect-cpu-runtime` с opt-in `--cpu-input` и `--cpu-input-sha256` вместе с retention report. Reader сверяет exact bytes до 48 MiB, SHA из отчёта, decoded attempt/snapshot/expectation, образ 64 КиБ и оба HWIR pins с холодным checkpoint. Несовпадение отказывает с `FG-CPU-WINDOW-RETENTION-REPORT`. Схемы и Host/Studio authority прежние.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 960 предупреждений, 0 ошибок. Исполнение, обмен и cold reopen NotRun. CPU/Host — исходные CPU input/state/trace, HB/Host — receipt/context, Host/Linux — захват и tool pins. [Очередь](../../TEST_TODO.md#t34rw52--retained-cpu-input-pin).

## T31/RW50 · Exact physical report decimals

Core Orchestration, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `ExternalTargetReportImporter.cs dff4f715ed7b65a719a08868a55bcd408898bc70`. Штатный вход `pipeline inspect-cpu-physical`, потребители `Sky130HdStageReceiptInspector.Inspect` и `CompareRetainedCpuWindowPhysicalReports`. Импортёр проверяет уникальность поля независимо от корректности второй записи, значащие дробные цифры и точную шкалу после разбора. Не представимые точно величины дают CW-INT16-WNS-MISMATCH или CW-INT16-PPA-INCOMPLETE. Схемы и межпроектные pins прежние. Верхняя граница результата ReportOnly.

SourceReviewed, Release CLI BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2204 предупреждения, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Host/EDA поставляет два exact mapped netlists, утверждённые PDK/Liberty, SDC и raw reports с tool pins одной попытки. [Очередь](../../TEST_TODO.md#t31rw50--exact-physical-report-decimals).

## T36/RW54 · Bank vector declarations

Core CLI, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочий blob `GuardedRamBankVcd.cs 6a8d9c3f36b1aee7fa2476b10a0ca778a963ab21` включает прежние проверки переходов Q и сверку объявлений и кодировки. Штатный вход `pipeline inspect-guarded-ram-circt-probe-parity --probe-vcd true` с bank-waveform-map и четырьмя независимыми pins. Reader проверяет 8-bit reg/wire/logic с порядком [7:0] при наличии range и отклоняет scalar changes выбранных многобитных сигналов с `FG14-GUARDED-BANK-VCD`. Формат и межпроектные pins прежние. Верхняя граница CandidateOnly.

SourceReviewed, CLI Release BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 960 предупреждений, 0 ошибок. Исполнение, cold reopen и обмен NotRun. Kernel owner поставляет независимые адреса, данные и post-edge Q, Host/Linux — захваты и CIRCT cell map, target owner — отдельное подтверждение physical sharing. [Очередь](../../TEST_TODO.md#t36rw54--bank-vector-declarations).

### Core QA quick-check reservation · HEAD 28c9e88984a7c974bde286de40767dcba210f2bb

Редактор Codex Test. Занятые queue pools FG-02/03/04, FG-05/06 и F00 для запуска только уже существующих локальных focused commands из docs/TEST_TODO.md. Проверяемый проект — tests/CircuitWeave.CWINT06.PublicFrontend.Tests с Release и --no-restore. Тестовые и production файлы не редактирую. Scope локальных evidence остаётся ровно за named command vectors. Host same-AttemptId inputs, approved resource rows, F00 shared bytes/cross-reader runner и runtime/qualification этим reservation не закрываются. WinUI исключён.

## FG-01/02/04 · C598 · STA post-read receivers

Core Roslyn, редактор Codex. HEAD `317f7d0801f64d3cac83db420aa959e1af3e461f`, tree `9c0933a8ea9acf71ddb83115b178bc43ea111681`, рабочие blobs `StaSourceBinding.cs 4effe1a2a599295a27aab14623bb9e1d47f6909c`, `CoreObjectIdentity.cs a36646eb5a8abffc4cd783d0c23bcd3b9f8a0d47`. Прямые алиасы исходных Memory и Cpu.Registers разрешены также непосредственно после чтения адреса до скалярных копий. Точный символ свойства проверяется с обеих сторон. Один alias на владельца. Сохраняются исходный backing, отдельные storage для PC и A и единственная запись через версию 0→1. Схемы и межпроектные pins прежние.

Штатный entry `pipeline preview-cpu-window` с request и cpu-input под независимыми pins. Потребители — StaSourceBinding.Bind, PinnedSta и StepMemoryBirProjection, затем существующий CPU reader с SEM-допуском. SourceReviewed, CLI Release BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6402 предупреждения, 0 ошибок. Исполнение, cold reopen и обмен NotRun. CPU/Host предоставляет отдельные pinned исходники, образы и SEM для изменённого тела, target owner — календарь, Host/Linux — захват. [Очередь](../../TEST_TODO.md#fg-010204--sta-post-read-receivers).

## FG-01/02/04 · ReadImmediate UInt16 snapshot

Core Roslyn, редактор Codex. HEAD `28c9e88984a7c974bde286de40767dcba210f2bb`, tree `794eaa78f457955859d5cfaaf5dee3f1d5cf9463`. Рабочие blobs `ImmediateReadProjection.cs 68453466c77a9d3c83de7cb86cba101009960a4e`, `ImmediateReadSourceEvidence.cs 2a60932d06b76f7c8cc428c0beaa56299e1acf41`. Прямой вход `BoundedRoslynHardwareFrontend.TryEvaluateReadImmediate` и штатный `pipeline preview-cpu-window` через STA и Step используют единый допуск формы метода. Разрешена одна локальная копия UInt16 до или после unchecked narrowing адреса. Результат читается по точному символу в аргументе того же Memory.ReadAddress. Projection сохраняет origin сложения, low/high v0 и семантический pin трёх helper files. Потребитель StepMemoryBirProjection повторно сверяет spans, compilation и backing. Схемы и межпроектные pins прежние.

Studio `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, tree `aa4bac7003e4d3c6e14aa0531b6f83c4ab65c5df`. Сверены только raw SHA пяти файлов samples/Actual8080/source/emu8080.Core по SEM и исходные оба unchecked перехода. Для изменённых форм нужны новые независимые pins от CPU owner. SourceReviewed, CLI Release BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 2131 предупреждение, 0 ошибок. Исполнение, обмен и cold reopen NotRun. CPU/Host поставляет SEM1/SEM2, target owner — календарь, Host/Linux — захваты. [Очередь](../../TEST_TODO.md#fg-010204--immediate-uint16-snapshot).

## FG-01/03/04 · ProcessOp fetch address copy

Core Roslyn, редактор Codex. HEAD `6675799d703256c5a62cb5bffeea58b973463046`, tree `a2648d9f5e8c13e4168219042bf92d2ef3e49f35`. Blob `ProcessOpSourceBinding.cs 98a8801d311213eeb6e3791cff762b6b2fdf2f70`. Параллельная актуализация pins в TEST_TODO учитывается отдельно. Штатный `pipeline preview-cpu-window` принимает request и cpu-input с независимыми SHA. RequireDispatch связывает точную by-value копию location UInt16 с одним чтением memory через неявное расширение до Int32, затем допускает отдельную копию byte. Повторное использование сохранённого адреса в switch отклоняется. PinnedProcessOp и StepMemoryBirProjection получают исходный indexer и сверяют Memory, span и call edge. NOP и CMA используют общий reader, для CMA требуется собственный SEM-допуск. Контракты обмена прежние.

SourceReviewed, CLI Release BuildConfirmed по `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -v:q -clp:ErrorsOnly`, 6402 предупреждения, 0 ошибок. Исполнение, обмен и cold-open NotRun. CPU/sample owner предоставляет независимо закреплённые версии исходников и SEM1/SEM2, Host — контекст попытки, Host/Linux — captures. [Очередь](../../TEST_TODO.md#fg-010304--processop-fetch-address-copy).
