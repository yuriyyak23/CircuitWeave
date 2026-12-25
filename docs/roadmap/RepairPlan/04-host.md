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
