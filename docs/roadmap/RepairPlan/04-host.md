# 04 · Изолированный Host и typed stage

<a id="x1"></a>
## X1 · Владение попыткой и lifecycle

Host связывает исходные invocation, challenge, attempt, request, workspace root, права, generation, deadline и отмену с непрозрачным непередаваемым handle. Для отдельного процесса нужен приватный канал, привязанный к наблюдаемому child. Полномочия из JSON не принимаются, повторное подключение запрещено. Время подготовки входит в исходный бюджет попытки. Отмена, expiry и disconnect закрывают право публикации. До подтверждения остановки дерева и cleanup сохранять незавершённую стадию и отказывать в выдаче. Callback не должен оставлять поздние побочные эффекты после отзыва полномочия.

Владелец Host отвечает за границы callback и атомарную проверку права при побочном эффекте. Deployment предоставляет утверждённые runtime, containment и IPC pins; Studio UI подтверждает ticket/generation и присвоение состояния. Подтверждение Windows посредника не подтверждает конечный Linux guest. Строгий профиль рассматривается отдельно в [PQ-07/08/12](../QualificationTrustPlan/04-protected-host.md).

<a id="x2"></a>
## X2 · Возврат сохранённой стадии

После H3/R1 Host передаёт типизированный retained-stage/v1 с точными исходными bytes в отдельном authority envelope. Проверить bounds, run, revision, origin, stage SHA, фактическую policy, selection и живую исходную lease. Сверить BIR, schedule и HWIR с fresh на тех же входах. Неизвестный маршрут и отсутствующие approval или lease дают отказ. Удерживать lease до решения U2 и освобождать при любом исходе. Повторная доставка читает прежний outcome без повторного выполнения, claim или CAS.

Связанные исходники — [Reopen](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs), [R1/R2](03-retention.md), [U1–U3](05-workspace.md). Контракт локального пути не даёт protected authority.

## Текущая граница доказательств

Исходники HB содержат привязку исходного deadline и обработку retained callback; сборка отдельных копий не подтверждает lifecycle или публикацию. Проверять актуальный tuple и локальный diff по [Core/HB](handoff-core-hb.md) и [Studio](handoff-studio.md). Исторические результаты относятся только к своим pins.

**Blocked / NotRun.** Host/Deployment должен предоставить исходный live handle, lease и отдельно утверждённые scalar selection bytes/SHA, утверждённый deployment DLL и независимый SHA. Для packed нужны approved producer/actor/SDK inventory и независимый ExpectedContext. Затем проверить fresh/resumed parity, отмену, containment, потерю доставки и отсутствие второго CAS на одной попытке. [CURRENT](CURRENT.md) · [FG-00](../CWFunctionalGapPlan/00-capture-studio.md) · [PQ](../QualificationTrustPlan/README.md).
