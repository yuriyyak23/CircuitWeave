# 04 · Изолированный host и typed stage

## X1/X2 · локальная приёмка после ADR-0031

**X1.** Владелец Host вводит внутреннюю фабрику ограниченной invocation lease перед [CompileCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.cs). Реестр связывает одноразовый challenge, attempt, request, workspace root, права чтения и записи, поколение, deadline и CancellationToken. Не принимать полномочия из JSON. Для доверенного вызова в процессе передавать непрозрачный handle. Для отдельного процесса использовать приватный канал с ограничением доступа и привязкой к запущенному child. Передать только handles, нужные конкретной стадии. Отклонить повторное подключение. Сначала подтвердить Local в процессе, затем отдельно подтвердить WSL.

Studio ToolProviders сохраняет WslCgroupProcessRunner, bubblewrap, минимальные mounts, лимиты и очистку дерева. Host наблюдает завершение, сверяет фактические runtime и exit status. На timeout, отмене или разрыве закрыть право публикации, остановить дерево, дождаться cleanup и пометить незавершённый результат. Если доступен только PID посредника без контроля lifecycle, не объявлять такой маршрут поддержанным. Независимая аттестация конечного гостя вынесена в [PQ-08](../QualificationTrustPlan/04-protected-host.md).

**X2.** После H3/R1 взять из [Reopen](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) неизменённые bytes retained-stage/v1. Версию authority указать во внешнем envelope. Проверить лимиты всей стадии, run, revision, origin, stage SHA и фактическую policy. Обновить lease до передачи и проверить срок после последнего чтения. Получатель сверяет с контекстом host, удерживает lease до решения U2 и освобождает его при любом исходе. Повторная доставка читает прежний outcome. Запрещены повторное выполнение и новый claim из-за потери ответа.

Приёмка требует наблюдаемого lifecycle, bounded delivery и отказа при чужом attempt, истёкшем lease и подмене stage. Далее сохранены требования защищённой версии и история.

<a id="x1"></a>
<a id="x2"></a>
Для Local host scope удерживать request/attempt/root, разрешения, generation и deadline. In-process использует непрозрачный handle, child — приватный IPC, привязанный к наблюдаемому процессу. Отмена/expiry/disconnect закрывают право commit. Проверить остановку дерева и cleanup. Подтверждение Windows посредника не подтверждает конечный Linux guest. Protected GuestPeerLease и независимые pins относятся к PQ-07/08/12.
System.Management.Automation.Internal.Host.InternalHost

## Срез 2026-12-23 · X1/X2 · Host lifecycle

Typed Host handles и cancellation/lifetime проверки присутствуют в Core/HB. Наблюдаемый production lifecycle, удерживающий одну Host lease от capture через retained-stage до Studio admission, не подключён. Отмена, expiry и disconnect закрывают право commit. До появления trusted caller с live `ExpectedContext` и подтверждённым CAS publication capability остаётся gated.
