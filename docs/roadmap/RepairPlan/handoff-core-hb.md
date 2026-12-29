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
