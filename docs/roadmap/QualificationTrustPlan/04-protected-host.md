# Qualification & Trust — protected host continuation

## PQ-07, PQ-08, PQ-12, PQ-19 — строгий Host профиль

Это post-RepairPlan ветка. Она сохраняет строгую G3 семантику и не является условием локальной инженерной компиляции. Включение StrictIndependent требует полный набор обязательств профиля; неполная конфигурация возвращает явный отказ без downgrade.

### PQ-07 mTLS transport

Владельцы Core Host и Studio согласуют versioned TLS contract, независимые server/client DER pins, authority источник pins, SAN/hostname, выдачу и ротацию сертификатов. Core сохраняет TLS client в `tools/linux/csharp-hls-guest-peer.py`; Studio сохраняет `StudioG3TlsReceiver.ReceiveAsync` и одноразовый `StudioG3AppliedPinSession.Consume`. Приёмник проверяет invocation/challenge, attempt/manifest, admitted documents и возвращает ACK после Consume. ACK подтверждает Consume, не квалификацию.

Входы — deployment-issued credentials и утверждённые pin документы. CSR, локальный lock и статическая сверка недостаточны. Отзыв закрывает Linux lease и Studio sessionLifetime. Проверки shutdown, malformed context, replay, timeout и revocation записать как `NotRun` в TEST_TODO, не считать выполненными без запуска.

### PQ-08 protected Linux supervisor

Core-владелец реализует отдельный approved launcher с наблюдаемым конечным guest producer, живым pidfd/lifetime, pinned image, UID/GID/cgroup и эксклюзивным IPC endpoint. Подключить к supervisor только после подтверждения deployment authority и проверки source/ELF/lock. `wsl.exe`, delivery claim и существующий bubblewrap wrapper без конечной guest authority не засчитываются. Конкретный внешний вход — подписанный deployment, политика containment/IPC и артефакты launcher/runtime/firtool с hashes.

### PQ-12 signed execution receipts

Receipt связывает исходные invocation/challenge, attempt, manifest, input/snapshot identity, фактически применённые pins, outcome и публикацию. Подпись принадлежит независимой authority для StrictIndependent. Локальный профиль может сохранять неподписанную запись происхождения как local receipt, но её тип и UI не должны утверждать независимое доказательство. Recovery повторно сверяет receipt и pins до выдачи результата.

### PQ-19 distributed Execution Host

Отдельный host transport принимает explicit RunPolicy и EvidencePolicy, сохраняет correlation/invocation identity, cancellation, lease ownership и атомарную публикацию. Клиент не может подменить фактический профиль результатом запроса. Для StrictIndependent host принимает authority-issued context и публикует только после проверки полного evidence set. Требуются threat model, protocol version, replay/idempotency правила и owner deployment.

## Gate

До появления владельца, утверждённых deployment/CA/pin/containment документов статус `Blocked`, `EvidenceUnavailable`. Сохранять `AppliedRunAuthorityUnavailable` для explicit P1 и `LegacyStrict` для штатного старого пути. Native/Race — `NotRun`.

## Последовательность интеграции G3

1. Сверить [launcher и helper](../../../tools/linux/csharp-hls-guest-peer.py), исходник и ELF, compiler flags, interpreter, runtime, firtool и runtime-lock/v2. Исторический lock `606271c3b981fad0d4c297fd14f6a3f3f835bf7a54d1c2b0a466ed21a8a59bcc` относится к helper `9cfa1af1c94efe1a758b5e4be2bed7ca95374df3673fb0f1724ffcb7e0825fad`. Для loader `88edf7011e5d7d1fc5edfeb59d9f2a58acd8dacc23f751a5378ceba02ee6d9eb` выпустить новый lock. Старые bytes и flags сохранить.
2. GuestSupervisor удерживает GuestPeerLease конечного процесса. Parent adapter сопоставляет invocation и challenge, закрепляет attempt, manifest и независимые pins до CAS. Повторно сверяет их при recovery и выдаче. Отзыв и истечение срока завершают Linux lease и Studio sessionLifetime.
3. [Studio receiver](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/StudioG3TlsReceiver.cs) получает key и независимый ExpectedContext в отдельной TLS 1.3 mTLS сессии cw-g3-provision/1. Затем bounded CW-G3-PINS/1, проверка документов, ровно один Consume, ACK и orderly shutdown. Проверить длины до выделения памяти, срок и отсутствие лишнего кадра. Таймаут не разрешает повторное потребление.
4. Для PQ-19 привязать удалённую аренду к audience и session, установить deadline и протокол разрыва. Потеря связи отменяет будущую публикацию. Для уже начатого CAS запрашивать outcome исходной попытки. Проверить idempotency по attempt и digest, несовпадение блокирует выдачу. Подписывать immutable receipt отдельно от финального verdict [PQ-17](06-verdict.md).
