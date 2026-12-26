# 04 · Изолированный host и typed stage

## X1/X2 · локальная приёмка после ADR-0031

**X1.** Владелец Host вводит внутреннюю фабрику ограниченной invocation lease перед [CompileCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.cs). Реестр связывает одноразовый challenge, attempt, request, workspace root, права чтения и записи, поколение, deadline и CancellationToken. Не принимать полномочия из JSON. Для доверенного вызова в процессе передавать непрозрачный handle. Для отдельного процесса использовать приватный канал с ограничением доступа и привязкой к запущенному child. Передать только handles, нужные конкретной стадии. Отклонить повторное подключение. Сначала подтвердить Local в процессе, затем отдельно подтвердить WSL.

Studio ToolProviders сохраняет WslCgroupProcessRunner, bubblewrap, минимальные mounts, лимиты и очистку дерева. Host наблюдает завершение, сверяет фактические runtime и exit status. На timeout, отмене или разрыве закрыть право публикации, остановить дерево, дождаться cleanup и пометить незавершённый результат. Если доступен только PID посредника без контроля lifecycle, не объявлять такой маршрут поддержанным. Независимая аттестация конечного гостя вынесена в [PQ-08](../QualificationTrustPlan/04-protected-host.md).

**X2.** После H3/R1 взять из [Reopen](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) неизменённые bytes retained-stage/v1. Версию authority указать во внешнем envelope. Проверить лимиты всей стадии, run, revision, origin, stage SHA и фактическую policy. Обновить lease до передачи и проверить срок после последнего чтения. Получатель сверяет с контекстом host, удерживает lease до решения U2 и освобождает его при любом исходе. Повторная доставка читает прежний outcome. Запрещены повторное выполнение и новый claim из-за потери ответа.

Приёмка требует наблюдаемого lifecycle, bounded delivery и отказа при чужом attempt, истёкшем lease и подмене stage. Далее сохранены требования защищённой версии и история.

<a id="x1"></a>
<a id="x2"></a>
Для Local host scope удерживать request/attempt/root, разрешения, generation и deadline. In-process использует непрозрачный handle, child — приватный IPC, привязанный к наблюдаемому процессу. Отмена/expiry/disconnect закрывают право commit. Проверить остановку дерева и cleanup. Подтверждение Windows посредника не подтверждает конечный Linux guest. Protected GuestPeerLease и независимые pins относятся к PQ-07/08/12.


## Актуальность и оставшаяся работа

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/04-host.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.

## Confirmed delivery · BuildConfirmed · 2026-12-25

HB retains the delivery task only after `ReadConfirmedCommit` succeeds. Each call rechecks live authority and receipt. Sequential calls observe the same terminal result, including failure, and concurrent calls remain refused. The existing applied-run/v2 contract remains. HB Release build succeeded with 5 warnings and 0 errors. Runtime NotRun for this change. See [build inventory](</C:/Users/Yuriy/Desktop/CW-S2/repair-delivery-20261225/inventory.json>).

## X2 approved callback completion · BuildConfirmed · 2026-12-25

The approved X2 retained callback now requires confirmed commit and then awaits the existing cached single consumer-delivery outcome before returning. Prior observation routes and wire/bounds remain unchanged. HB Release build on SDK 11.0.101 (`dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:/Users/Yuriy/Desktop/CW-S2/repair-x2-caller-outcome/hb`) exited 0 with 0 errors and 5 warnings. Source and DLL pins plus inventory are in [evidence](</C:/Users/Yuriy/Desktop/CW-S2/repair-x2-caller-outcome/inventory.json>). Studio adapter source still awaits compilation against approved pins and a real caller invocation. Runtime NotRun; this build does not prove consumer acceptance or publication. H2 external `.editorconfig` staging remains pending separately.
# X2 cleanup outcome preservation — 2026-12-25

HB `37dea556c717784a505d071c0334b58d8eb9e88d` plus local changes: `LocalPublicationScope.Dispose` attempts both predecessor and admission lease cleanup and preserves the first failure if both fail, attaching the second to exception data. This is diagnostic preservation, not proof of durable cleanup. The implementation was recorded after the code change; no wire contract was changed. The retained callback is also bounded by its live token, although cancellation does not stop callback code itself.

Production build: SDK 11.0.101, `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CW-S2\repair-x2-retain-lifetime\hb`, exit 0, five platform warnings. Source, project, assets and DLL lengths/SHA are in `C:\Users\Yuriy\Desktop\CW-S2\repair-x2-retain-lifetime\inventory-final.json`. Runtime failure cases, fresh/resume comparison, CAS receipt and recovery remain NotRun. X2 is not Integrated; approved producer/actor, independent selection approval and live predecessor remain required.

# X2 Host-generated staging entry — 2026-12-25

Editor HB. ID `x2-host-generated-staging-entry-20261225-01` v1. HB HEAD `37dea556c717784a505d071c0334b58d8eb9e88d`, Core HEAD `f6135c1948c24f0b5303e5c3e34f0b6ec7a976ed`, Studio HEAD `1b1b075efc9cd47fdb8cc1d21a917f5fea08dd52`. HB LocalMsBuildCompiler and LocalPublicationScope have concurrent local changes. This editor owns LocalProjectHost.cs and this section of 04-host.md.

Contract scope recorded after the small source edit. Approved scalar entry previously rejected the existing HostGeneratedStagedWorkspace sentinel while ordinary publication accepted it. Accept only the same sentinel or an absolute path, preserving claim checks and the independently supplied approval delegate. RunCoreAsync maps the sentinel to the current attempt's capture/scalar-stage.json.design-workspace before forwarding the resolved path and approval callback to PrepareScalarResumeApproval. No schema, bounds, flags, authority or reader changes. Missing independent approval, original claim, policy and producer pins remain refused. Runtime NotRun.
## X2 Host-generated staging entry · BuildConfirmed · 2026-12-25

`x2-host-generated-staging-entry-20261225-01` v1. SDK 11.0.101, net11.0, RID unset, `EnableBridgeHwirLegacyFixtures=false`. From HardwareBridge: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CW-S2\repair-x2-host-stage-20261225\hb` exited 0, 0 errors, 5 CA1416 warnings. Runtime, tests and restore NotRun. Build confirms compilation only. Approval issuance, resume, CAS and consumer acceptance remain unobserved for this binary.

Post-build inventory (length bytes, SHA-256). Source paths relative to HardwareBridge/CSharpCapture.

| File | Bytes | SHA-256 |
|---|---:|---|
| LocalProjectHost.cs | 24734 | 71F2B985DB17889CE23240CF1A082784FF592A02396731711CD1FA1287D01747 |
| LocalMsBuildCompiler.cs | 152768 | AB1D651E6E0588AF77AD461BF057A9185EE205116ABAF5B452C1E140DEF09DF5 |
| LocalPublicationScope.cs | 78981 | 9C1D3A3B6A7CDCA35F331384D3917D653AECB3C56BF3E29A029030C570D4D6A3 |
| HardwareBridge.CSharpCapture.csproj | 1982 | FE2A956D62E9BC58B1C538E73BD296EB5B8A805F476DA57E6E8096A99D0815AF |
| project.assets.json | 24318 | 79F5AB9215EA3B28987FE97F4221177FA316F0A5E92538BD0365B0770F511BA4 |
| HardwareBridge.CSharpCapture.dll | 1543680 | 363B3B29414E4B77CA7D252830AAA40BD4B5C533AB20124E80CC0480DF27CE07 |

Assets: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\obj\HardwareBridge.CSharpCapture\project.assets.json`. DLL: `C:\Users\Yuriy\Desktop\CW-S2\repair-x2-host-stage-20261225\hb\HardwareBridge.CSharpCapture.dll`. Assets location and flags observed via MSBuild property evaluation. Rollback: retain the ordinary route and absolute staging path support, disable approved invocation on missing independent inputs.
## Local admitted lease renewal no-op · proposed · 2026-12-25

Editor HB. ID `local-admitted-lease-noop-20261225-01` v1. HB HEAD `cac5c4c68cf426b48ae632655fd2913c24eb97f3`, Core `6313e59d8be88631ef40a9c2087cefa4f1a8423d`, Studio `1698e92b8ce92a1183b4e3cf277bc8620a0dfe41`. HB source `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs` clean, SHA E712B89A4283A96C9A9E95702E235971F52CB7BB2CF0D7C464741F67A50550C9. Earlier X2 changes committed at this HEAD. Other workers own their respective changes.

`LocalPublicationScope.RenewStoreLease` calls `RenewLocalLease`; admission already pins `Lease.Until` to the immutable Host deadline. The current call advances the ledger even though it cannot extend that deadline, invalidating other live revisions. Under AuthorityLock, retain exact admission, capture, lease, deadline, head and live scope validation, including the prohibition on renewal after authorization starts. Return the existing deadline without a ledger advance. No wire, bounds, flags or writer changes. The direct caller remains RenewStoreLease. Missing or expired authority remains refused. Runtime NotRun.
## Local admitted lease renewal no-op · BuildConfirmed · 2026-12-25

`local-admitted-lease-noop-20261225-01` v1. `RenewLocalLease` now validates the exact existing live admission, capture, head and authorization state under AuthorityLock and the scope gate. It returns the existing Host deadline without an authority advance. The lease already equals that deadline. Expired, revoked, stale and post-authorization requests remain refused. No schema or flag change.

From HardwareBridge, SDK 11.0.101, net11.0, RID unset, `EnableBridgeHwirLegacyFixtures=false`: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-admitted-lease-noop-20261225\hb --nologo` exited 0, 0 errors, 5 CA1416 warnings. No runtime, tests or restore. Live ledger unchanged and refusal behavior remain unobserved.

| File | Bytes | SHA-256 |
|---|---:|---|
| SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs | 418629 | 1C29747E0F5D2FBD23D4D65BB93D831319281FE3E344D7E8AA3831F051150345 |
| CSharpCapture/HardwareBridge.CSharpCapture.csproj | 1982 | FE2A956D62E9BC58B1C538E73BD296EB5B8A805F476DA57E6E8096A99D0815AF |
| project.assets.json | 24318 | 79F5AB9215EA3B28987FE97F4221177FA316F0A5E92538BD0365B0770F511BA4 |
| HardwareBridge.CSharpCapture.dll | 1543168 | 139C50042F37F8062DEDF60ABFE09DF7851046E04B1F065C653719DBC67BD3BF |

Assets: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\obj\HardwareBridge.CSharpCapture\project.assets.json`. DLL: `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-admitted-lease-noop-20261225\hb\HardwareBridge.CSharpCapture.dll`. Rollback: revert this scoped source change if a future contract introduces independently extendible admission deadlines.
## Lease removal machine-head readback · proposed · 2026-12-25

Editor HB. ID `local-lease-removal-machine-readback-20261225-01` v1. HB HEAD `cac5c4c68cf426b48ae632655fd2913c24eb97f3`, Core `6313e59d8be88631ef40a9c2087cefa4f1a8423d`, Studio `1698e92b8ce92a1183b4e3cf277bc8620a0dfe41`. `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs` contains the preceding local renewal no-op, SHA 1C29747E0F5D2FBD23D4D65BB93D831319281FE3E344D7E8AA3831F051150345. This editor owns the file and section.

`ReleaseLocal` and expiry cleanup call `CommitLeaseRemoval`. Its uncertainty handler recognizes remote authority only; machine-head installs can also return an uncertain outcome. The existing `ReadLeaseAdvance` checks the exact proposed machine head and the handler verifies clock and removed rows. Extend its ownership guard to `OwnsMachineAdvance`, as the predecessor cleanup already does. Preserve the original commit, bounded readback, failure and no second write. No schema or flag changes. Runtime NotRun.
## Lease removal machine-head readback · BuildConfirmed · 2026-12-25

`local-lease-removal-machine-readback-20261225-01` v1. `CommitLeaseRemoval` now recognizes the exact machine-head uncertain advance as well as remote authority. Existing bounded readback verifies the proposed head, clock and removed rows without another write. Failed readback preserves the uncertain exception. This applies to callers of the shared removal helper, including Local cleanup and expiry. No wire changes.

From HardwareBridge, SDK 11.0.101, net11.0, RID unset, `EnableBridgeHwirLegacyFixtures=false`: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-lease-removal-machine-readback-20261225\hb --nologo` exited 0, 0 errors, 5 CA1416 warnings. Runtime, tests and restore NotRun. Lost-ACK behavior for this binary remains unobserved.

| File | Bytes | SHA-256 |
|---|---:|---|
| SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs | 418660 | 7384673321FCBDDA30E7561A0042DA95CCD980BD6638249884D0F10D1FBCB58F |
| CSharpCapture/HardwareBridge.CSharpCapture.csproj | 1982 | FE2A956D62E9BC58B1C538E73BD296EB5B8A805F476DA57E6E8096A99D0815AF |
| project.assets.json | 24318 | 79F5AB9215EA3B28987FE97F4221177FA316F0A5E92538BD0365B0770F511BA4 |
| HardwareBridge.CSharpCapture.dll | 1543680 | B4E086A743AFD6DCC34ADF6C04B5A85E20A7374E1F747FEB714EAB59B88B4579 |

Assets: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\obj\HardwareBridge.CSharpCapture\project.assets.json`. DLL: `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-lease-removal-machine-readback-20261225\hb\HardwareBridge.CSharpCapture.dll`.
## Local admission orphan sweep · proposed · 2026-12-25

Editor HB. ID `local-admission-orphan-sweep-20261225-01` v1. HB HEAD `cac5c4c68cf426b48ae632655fd2913c24eb97f3`, Core `49486cb19de3f6bef5b3d384505da91d0b384ddf`, Studio `1698e92b8ce92a1183b4e3cf277bc8620a0dfe41`. Owned SourceSnapshot file has prior local renewal and lease-removal changes, SHA 7384673321FCBDDA30E7561A0042DA95CCD980BD6638249884D0F10D1FBCB58F.

`AdmitLocal` can stage unique capture and run-key files before a failed commit. Unlike legacy admission it does not clean prior orphans, allowing repeated interruptions to exhaust the bounded orphan inventory. Before `ConsumeRun` and file writes, invoke the existing `RemoveOrphans` under AuthorityLock using the loaded committed inventory. The helper confirms the exact head before unlinking, preserves ledger-pinned files and refuses unresolved preparation. No schema, bounds, authority or flag changes. Missing/changed authority remains refused; no new publication is implied. Runtime NotRun.
## Local admission orphan sweep · BuildConfirmed · 2026-12-25

`local-admission-orphan-sweep-20261225-01` v1. The Local admission path sweeps the committed inventory before staging new files. Independent review found no material additional defect. Refusal or cancellation can still remove already orphaned files; the sweep does not advance the ledger. An external remote advance after the head check remains a shared boundary of the existing cleanup helper. Runtime NotRun.

From HardwareBridge, SDK 11.0.101, net11.0, RID unset, `EnableBridgeHwirLegacyFixtures=false`: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-admission-orphan-sweep-20261225\hb --nologo` exited 0, 0 errors, 5 CA1416 warnings. No tests or restore. Build confirms compilation only.

| File | Bytes | SHA-256 |
|---|---:|---|
| SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs | 418862 | E4706ECA078EB22F5BEA3F781CAB6BC1500C95521851209E4BBA10F9292BAA9D |
| CSharpCapture/HardwareBridge.CSharpCapture.csproj | 1982 | FE2A956D62E9BC58B1C538E73BD296EB5B8A805F476DA57E6E8096A99D0815AF |
| project.assets.json | 24318 | 79F5AB9215EA3B28987FE97F4221177FA316F0A5E92538BD0365B0770F511BA4 |
| HardwareBridge.CSharpCapture.dll | 1543680 | 8344CDAC0A90B1255A37C36307427C1FB1BDA7966C36F514D48FED74B63402F2 |

Assets: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\obj\HardwareBridge.CSharpCapture\project.assets.json`. DLL: `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-admission-orphan-sweep-20261225\hb\HardwareBridge.CSharpCapture.dll`.
## Local readback length confirmation · proposed · 2026-12-25

Editor HB. ID `local-readback-length-confirmation-20261225-01` v1. HB HEAD `c91aed8d2610457c394840b5e2dea79e6973829a`, Core `250a293dc7be20419360eb50af10869794cab434`, Studio `36bd3b9e54bd5a98952a2ed5aa2ca1ad3244fabe`. Owned `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs` SHA E4706ECA078EB22F5BEA3F781CAB6BC1500C95521851209E4BBA10F9292BAA9D. Previous lifecycle changes are in HEAD.

The Local capture and predecessor BIR readbacks check file length before reading and hash the expected prefix, but lack the final length/EOF check already used by admission. Recheck both immediately after the bounded read, before accepting SHA. Preserve existing lease/head validation, bounds and typed refusals. No wire or authority change. Runtime NotRun.
## Local readback length confirmation · BuildConfirmed · 2026-12-25

`local-readback-length-confirmation-20261225-01` v1. Both Local capture copy and predecessor BIR extraction now confirm the file length and EOF after bounded reading, before accepting the SHA. These checks complement the existing pinned handles and live authority checks. They do not prove an immutable filesystem against subsequent changes.

From HardwareBridge, SDK 11.0.101, net11.0, RID unset, `EnableBridgeHwirLegacyFixtures=false`: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-readback-length-confirmation-20261225\hb --nologo` exited 0, 0 errors, 5 CA1416 warnings. Runtime, tests and restore NotRun.

| File | Bytes | SHA-256 |
|---|---:|---|
| SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs | 419205 | EE50145FDC833D184F0ACA1119B09F44B6CB203962DD28E432EC7169AB768954 |
| CSharpCapture/HardwareBridge.CSharpCapture.csproj | 1982 | FE2A956D62E9BC58B1C538E73BD296EB5B8A805F476DA57E6E8096A99D0815AF |
| project.assets.json | 24318 | 79F5AB9215EA3B28987FE97F4221177FA316F0A5E92538BD0365B0770F511BA4 |
| HardwareBridge.CSharpCapture.dll | 1543680 | 91FC9E8C9CAC2174C31406CDD2D87DF8D56F35EF749012C6D6430D6D547883E8 |

Assets: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\artifacts\HardwareBridge\BuildCache\obj\HardwareBridge.CSharpCapture\project.assets.json`. DLL: `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-readback-length-confirmation-20261225\hb\HardwareBridge.CSharpCapture.dll`.
X2 retained callback has the same quiescence requirement: `LocalMsBuildCompiler` awaits the original retained task to completion after signaling the live token rather than detaching it via `WaitAsync`. The callback can delay termination if it ignores cancellation. Direct caller RunForPublicationAsync; no wire change. This supersedes the earlier bounded-wait-only statement.

## Local admission lost-ACK live-scope reconciliation · pre-change · 2026-12-25

Editor HB, owner x2_scope_check. Contract candidate `local-admission-lost-ack-scope-reconcile-20261225-01` v1. HB HEAD `1086a7eeec2be5c9edad1f8be0ebbe54bb76236e`; existing current deltas are in CSharpCapture/CscCaptureHost.cs, CSharpCapture/LocalCompilerHost.cs, and CSharpCapture/LocalMsBuildCompiler.cs only. Candidate source files needed to provide a complete exact outcome are `CSharpCapture/LocalPublicationScope.cs`, `CSharpCapture/CoreHlsCaptureEngineV1.cs`, and `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs`; no code change has been made for this candidate.

Direct path: `LocalMsBuildCompiler.RunVerifiedAsync` → `LocalPublicationScope.AdmitToStore` → `CoreHlsCaptureEngineV1.AdmitLocal` → `CoreHlsSdkProjectCaptureAdapterV1.AdmitLocal`. If the durable lease advance returns `CoreHlsAdvanceUncertainException`, the exception retains original LocalAdmission proposal pins; the store exposes exact readback in `ReconcileLocalAdmission`. Current `LocalPublicationScope` keeps `_admissionStarted` single-use and clears `_cleanupLease` on uncertain advance; no live-scope method restores an exact `StoreAdmission`, while the existing reconciliation API returns only a `CoreHlsProjectPinV1`.

Candidate contract is a same-scope, read-only reconciliation of that original uncertain admission under the exact existing recovery pin, returning or installing Host admission context only after exact attempt/claim/lease/capture/snapshot/predecessor/deadline/head validation. It must not issue another ledger advance or a replacement lease. Missing adapter result data: the current readback API does not return the exact `StoreAdmission.PredecessorManifestSha256`; any implementation must retrieve it from authenticated current store state rather than infer null or synthesize it. No schema, bounds, authority or writer change proposed. Runtime NotRun.

Ownership limit is unresolved for the candidate: current assignment authorizes HB CSharpCapture, while the exact atomic adapter readback path is in `../SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs`. Do not modify that file unless its ownership is explicitly assigned. The alternative is to keep the exception as bounded refusal and leave the Host active lease to expire under its original deadline. No build/test/restore/runtime action was performed.

Ownership resolution: root assigned `CSharpCapture/LocalPublicationScope.cs`, `CSharpCapture/CoreHlsCaptureEngineV1.cs`, and `SourceSnapshot/CoreHlsSdkProjectCaptureAdapterV1.cs` to x2_scope_check for this candidate after the pre-change entry. Current Core HEAD `364aeae34c6ac2ba55509861e739def6c33d70fa`; Studio HEAD `d39f0c647271cbb77cefeef142a0584d2fc30251`. All three candidate production files are clean at HB working tree HEAD above. Proceed only with exact original readback; existing adapter reconciliation semantics were inspected and perform no second ledger advance.

## Local admission lost-ACK live-scope reconciliation · BuildConfirmed · 2026-12-25

`local-admission-lost-ack-scope-reconcile-20261225-01` v1. `LocalPublicationScope.AdmitToStore` now catches only an uncertain advance carrying the original `LocalAdmission` attempt, calls read-only exact reconciliation through the snapshot-store wrapper, and restores `_admission` plus the original lease cleanup identity in the same live Host scope if the original proposal is proven. Reconciliation checks the exception's original recovery ledger/head and validates attempt, invocation, claim, lease, capture, snapshot, predecessor, deadline and request pins against the retained Host scope. The predecessor manifest pin is read from the same authenticated recovered state. Scope and deadline are checked before and after readback and while installing the result. Any refusal/expiry/ambiguous recovery preserves the original `CoreHlsAdvanceUncertainException` and attaches the reconciliation failure; no retry or second ledger advance is performed. Existing scope one-shot behavior remains. This does not prove a runtime lost-ACK case; Runtime NotRun.

HB Release build used SDK 11.0.101, target `net11.0`, RID unset, `EnableBridgeHwirLegacyFixtures=false`, project `CSharpCapture/HardwareBridge.CSharpCapture.csproj`, command from HardwareBridge: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-admission-lost-ack-scope-reconcile-20261225\hb --nologo`. The first run failed CS1501 because the snapshot-store forwarding overload had not been added; the wrapper was added under the existing snapshot gate. Repeating the same command exited 0, 0 errors, 5 CA1416 warnings. `git diff --check` passed. No tests or restore. Exact source, assets and DLL inventory: [inventory.json](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/local-admission-lost-ack-scope-reconcile-20261225/hb/inventory.json>).

The behavior is a readback path only for the existing uncertain Local admission proposal. A refusal or lost/unreadable proposed head leaves the original uncertainty intact and does not retry `AdmitLocal`; an active lease whose fate cannot be confirmed remains subject to its original deadline and existing GC/recovery. Publication CAS and Studio acceptance are unchanged. Rollback by reverting the scoped reconciliation overloads and catch path; the existing uncertain admission remains a bounded refusal with no repeated write.

Follow-up correction: after exact readback installs the original admission and its cleanup identity, a cancellation/expiry during the final live check is surfaced as ordinary cancellation (the confirmed admission remains registered for scope cleanup), not rewrapped as an uncertain ledger outcome. Inventory pins above correspond to the final successful build after this refinement.

## Local original Host attempt deadline · pre-change · 2026-12-25

Editor HB, owner `/root/review` after coordination with `x2_scope_check` (completed; no edits). ID `local-original-attempt-deadline-20261225-01` v1. HB HEAD `f5d4d5f43f554265799f630459f4d05fba6cecbd`, clean at registration. Core HEAD `ff281a6dc17aeb2b49638304d69e68047b483a4e`; Studio HEAD `d39f0c647271cbb77cefeef142a0584d2fc30251` with existing unrelated local changes. Owned HB files: `CSharpCapture/LocalProjectHost.cs`, `CSharpCapture/LocalCompilerHost.cs`, `CSharpCapture/LocalMsBuildCompiler.cs` only.

Direct caller: Studio ToolProviders `CSharpHlsProducerHost.RunLocalPublicationAsync` → `LocalProjectHost.RunForPublicationAsync` → `RunCoreAsync` → `LocalMsBuildCompiler.RunVerifiedAsync`; the same Host attempt scope is used by approved scalar resume/X2. Current `RunCoreAsync` creates `Scope` without absolute deadline; `RunVerifiedAsync` sets `DeadlineUtc = UtcNow + Timeout` unconditionally, so an earlier deadline cannot survive the handoff.

Contract: internal lifecycle-only change; no wire/schema/bounds/flags/provider changes. Start one fixed 3-minute deadline immediately after `RunCoreAsync` input guards and initial cancellation check, before pinned policy reads or per-attempt filesystem staging. Bind its UTC deadline and monotonic start timestamp to the original immutable Scope once. Carry both unchanged into `RunVerifiedAsync`, `LocalPublicationScope`, admission, session, and applied-run ExpectedContext. Cancel using only the remaining monotonic budget; refuse if it is exhausted. Do not reset or extend on X2 resume, authorization, retention, or delivery. Preserve existing cancellation and typed refusal behavior; no retry or second CAS.

Inputs: the existing Host-selected 3-minute timeout and `Stopwatch` are sufficient; no external approvals, trusted hashes, authority keys, schema, bounds, or new assets are required. The semantic change is that setup/staging time after the attempt boundary consumes the same budget. Acceptance evidence must show one identical UTC deadline across original scope/admission/expected context, monotonic expiry during setup or resume, and refusal without publication when exhausted. Build command must use the pinned HB production project/configuration with `Release --no-restore` after assets/reference verification; no tests, restore, CPU, WinUI, or runtime claims.

## Local original Host attempt deadline · BuildConfirmed · 2026-12-25

`local-original-attempt-deadline-20261225-01` v1. `LocalProjectHost.RunCoreAsync` establishes the existing three-minute attempt budget once after input guards and the initial cancellation check, before pinned policy reads and per-attempt staging. It binds the UTC deadline and `Stopwatch` start timestamp to `LocalCompilerHost.Scope`. `LocalMsBuildCompiler.RunVerifiedAsync` rejects one-sided deadline pins, carries the original UTC timestamp forward, starts cancellation with the remaining monotonic budget, and checks elapsed time against the original monotonic start. The X2 approval and all retained/publication callbacks therefore share the same attempt deadline. No wire, schema, bounds, flags, authorization policy or CAS behavior changed.

HB HEAD `f5d4d5f43f554265799f630459f4d05fba6cecbd` with only the three scoped local source changes; Core HEAD `ff281a6dc17aeb2b49638304d69e68047b483a4e`; Studio HEAD `d39f0c647271cbb77cefeef142a0584d2fc30251`. `git diff --check` passed.

From HardwareBridge, SDK 11.0.101 selected by `global.json`, target `net11.0`, RID unset, `EnableBridgeHwirLegacyFixtures=false`, project `CSharpCapture/HardwareBridge.CSharpCapture.csproj`: `dotnet build CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\RepairPlan\local-original-attempt-deadline-20261225-01\hb -p:RuntimeIdentifier= -p:EnableBridgeHwirLegacyFixtures=false --nologo` exited 0 with 0 errors and 5 CA1416 warnings. The first run failed CS0136 because the added `remaining` local collided with an existing local in `RunVerifiedAsync`; it was renamed `initialBudgetRemaining`, then the same command passed. No restore, tests or runtime run.

Exact source, project, pinned SDK tools, assets and output DLL byte lengths/SHA-256 are in [inventory.json](<C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/RepairPlan/local-original-attempt-deadline-20261225-01/hb/inventory.json>). Rollback is limited to the three listed HB source deltas; it restores the prior deadline start at `RunVerifiedAsync` and its full per-invocation timeout.

Runtime expiry during setup/resume and end-to-end Studio callback timing remain NotRun. The monotonic timer is authoritative for Host lifetime; `DeadlineUtc` is the same fixed display/contract timestamp delivered downstream. It can expire slightly after the monotonic boundary due to separate clock representations, but cannot extend the actual Host lifetime because `CheckLive` and the cancellation token use the original monotonic start.

## 2026-12-26 · Repair26 · изолированные копии · редактор Core docs

hb-x2-admission-transfer-20261226-01 v1 · HB. В CoreHlsSdkProjectCaptureAdapterV1.cs по пути LocalPublicationScope.AdmitToStore → ReconcileLocalAdmission исходный predecessor сохранён отдельно от effective revision после приобретения checkpoint lease. Для live reconciliation под AuthorityLock проверяются исходная привязка, scalar checkpoint и перенос lease при подготовленном состоянии и после чтения head. Обновление live handle не повторяет callback или publication CAS. Restart reader без изменений. Контракт local-store-capture/v2 и исходный deadline сохранены.

HB · SDK 11.0.101, net11.0, RID unset. После отказа доступа к registry в telemetry повтор с DOTNET_CLI_TELEMETRY_OPTOUT=1 и DOTNET_NOLOGO=1 прошёл. dotnet build CSharpCapture\HardwareBridge.CSharpCapture.csproj -c Release --no-restore -p:EnableBridgeHwirLegacyFixtures=false -p:UseSharedCompilation=false --nologo · exit 0, 6 CA1416. HardwareBridge.CSharpCapture.dll 1604608 байт, SHA-256 955ECC586F4ADB44313A7D465B84ED20E581A70438C30866E3E336DD9EF5C2D0.

Для Core CLI и Studio ToolProviders с BridgeLocalPublicationV2=true владелец deployment должен дать согласованные BridgeCaptureAssembly и независимый BridgeCaptureAssemblySha256. HB/Host должен предоставить исходный live handle, активную input lease и утверждённые отдельно scalar selection bytes/SHA. Требуются fresh/resumed comparison, CAS receipt и restart recovery той же попытки. Для packed нужны утверждённые producer/actor/SDK inventory и независимый ExpectedContext. Runtime, отказные сценарии, CAS, durable ACK и PQ остаются NotRun. Новых invocation/attempt/claim, lease и revision нет.

Корень evidence C:/Users/Yuriy/Documents/ChatGPT/CircuitWeave/TempEnv/Repair26. Preflight и pins находятся в каталогах retention, hb, capture, studio, core и variants рядом с соответствующими patch. Изменений схем, DTO и лимитов нет. Новых Integrated, ReaderReady или WriterReady нет. При несовпадении pins патчи не применять.

hb-h2-embed-join-20261226-01 v1 · HB. Для packed studio-sourcelink-capture-20261224-01 v1 и csc-input-projection/v1 в LocalCompilerHost.ValidateProjectionResult после всех ordered joins до argv проверяется однозначность original source и точное совпадение staged path, length и SHA у embeddedFile с source независимо от позиции /embed. Grammar и guards сохранены. Studio по-прежнему отказывает для имени с запятой. Нет независимого Host ExpectedContext. Реальное потребление Roslyn, логические пути и cleanup остаются NotRun.

HB · повторная сборка hb/hb.patch вместе с capture/capture.patch, SDK 11.0.101, net11.0, RID unset. dotnet build CSharpCapture\HardwareBridge.CSharpCapture.csproj -c Release --no-restore -p:EnableBridgeHwirLegacyFixtures=false -p:UseSharedCompilation=false --nologo -m:1 · exit 0, 6 предупреждений. HardwareBridge.CSharpCapture.dll 1605632 байт, SHA-256 C53F5533D1A0D3A96088B4976D5F6E379A789C709D41C07AA2B5AF39FB88F6FF. Для совмещённой копии действует этот pin. См. capture/build.log.
