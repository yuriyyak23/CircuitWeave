# 03 · Удержание, публикация и восстановление

## R1/R2 · локальная приёмка после ADR-0031

**R1.** HB выделяет из [Engine](</C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsCaptureEngineV1.cs>) общие операции удержания и сверки bytes. Развести проверенный local input lease и AcquireApprovedInputLease. Не конструировать фиктивные approved pins. На вход подать snapshot, revision, selection, inventory и срок. Зафиксировать immutable manifest с ключами стадий, фактическим runtime и ссылкой на execution record. При сборке мусора учитывать активные чтения, pending commit, last-good и незавершённое восстановление. Под блокировкой повторить проверку достижимости перед удалением. При истечении аренды прервать выдачу.

**R2.** В [ReopenCoreAsync](../../../src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs) вынести общую проверку после авторизации. Новый local caller получает capability host, старый ResumeApprovedAsync сохраняет challenge и protected deployment. Не переносить доверие из имени API. Сверить revision, request, compatibility key, selection и SHA каждой зависимости до чтения, повторно после RenewLease и перед выдачей. При частичной несовместимости запускать заново только зависимые стадии по явному запросу. Возобновление создаёт новую запись исполнения со ссылкой на origin. Recovery неизвестного commit ищет исходную запись.

Критерий — конкурентный читатель переживает GC, проигравший writer не меняет указатель, restart восстанавливает прежний или целиком новый набор. После [X2](04-host.md) сравнить resumed и fresh на одних входах. [PQ-11](../QualificationTrustPlan/03-deployment-capture.md) и [PQ-12](../QualificationTrustPlan/04-protected-host.md) добавляют независимую проверку.

<a id="r1"></a>
<a id="r2"></a>
Ближайшая работа Core/HB — зарегистрировать Local capture и его входы в content-addressed workspace, выдать store-owned active lease, связать её с origin invocation/attempt и Host deadline. PersistRetained сейчас сохраняет evidence request/result. LocalRetainedRun не конвертируется в прежний CoreHlsCaptureRunV1. Admission должен удерживать реальный blob от GC и допускать повторное чтение с проверкой SHA. Истечение или отзыв исключает commit. Постоянные файлы после restart сохраняют историю, но не восстанавливают полномочия исполнения.

Сравнить ordinary, resumed и recovery отдельно. Для retained-stage/v1 сохранить точные bytes; новый внешний envelope указывает authority и bounds. Приёмка включает restart до и после commit, гонку reader/GC и точное сравнение fresh/resumed DLL, runtime и flags. Сценарии остаются NotRun до отдельного разрешённого выполнения.

## Актуальность и оставшаяся работа

### R2 · срок входной аренды при возврате сохранённой стадии · до изменения

Core HEAD `49486cb19de3f6bef5b3d384505da91d0b384ddf`. Владелец Core/HB. Файл `CSharpHlsCompileService.Reopen.cs` без локальных изменений. В обычной конфигурации без consumer проверка `InputLease.CheckLive` пропускается, а deadline берётся только из продлённой аренды run. HB предоставляет `InputLease.DeadlineUtc` из конца исходного challenge и проверяет также монотонное время в `CheckLive`. Нужно проверять живость входов при работе и перед возвратом, ограничивать срок меньшим из двух deadline. Схема receipt, flags и существующие typed refusals сохраняются.

Теперь `CheckInputs` всегда вызывает `InputLease.CheckLive`. Срок reopened stage ограничен исходной входной арендой и продлённой арендой run. Проверка выполняется и после освобождения run перед возвратом результата. Существующее преобразование исключений в typed refusal сохранено. Runtime истечения и отзыва остаётся `NotRun`.

Сборка этого пути остаётся `NotRun`. Файл компилируется только при `BridgeProjectPinV1=true` и заданном `BridgeCaptureAssembly`. Для проверки нужен утверждённый deployment экземпляр `HardwareBridge.CSharpCapture` с поддержкой project-pin/v1, его абсолютный путь и независимо утверждённый `BridgeCaptureAssemblySha256`. Локально вычисленный hash не устанавливает approval. Обычная Core CLI сборка не компилирует этот файл. Владелец HB должен предоставить согласованный SDK и pin, после чего возможна Release сборка с `--no-restore` и указанными свойствами при наличии assets. Отдельная runtime проверка остаётся `NotRun`.

### 2026-12-25 · R1 · проверка результата callback при сборке локальных копий

До изменения. Core HEAD `f6135c1948c24f0b5303e5c3e34f0b6ec7a976ed`. Владелец Core/HB. Файл `CompilerStageStore.cs` без локальных изменений. Прямой вызов идёт из `CSharpHlsCompileService` через `HardwareBridgeStageRetention.WithRetained` в HB `WithRetainedCheckpoint`. HB возвращает false при отсутствии корня, вызывает callback под блокировкой authority и возвращает true после его завершения. Схема и pins checkpoint не меняются. Нужно сверить результат callback с фактом вызова и отказать при нарушении контракта, сохранив проверку bytes, SHA и синхронного исполнения. Runtime evidence ещё отсутствует.

В `CollectRetainedCopies` результат теперь сверяется с фактом синхронного вызова. При несовпадении операция завершается отказом. Если вызывающий вернул false после вызова, удаление локальной копии уже могло произойти. Авторитетная копия остаётся в store. Долг проверки включает оба несогласованных результата callback, повторный и отложенный вызовы, отсутствие локальной копии и отмену при сохранении авторитетной копии. Проверки не запускались.

Сборка прошла при Core HEAD `f6135c1948c24f0b5303e5c3e34f0b6ec7a976ed`. На момент записи HEAD изменился до `6313e59d8be88631ef40a9c2087cefa4f1a8423d`. Команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore -o C:\Users\Yuriy\Desktop\CW-S2\repair-r1-a1-20261225\core` выполнена с SDK 11.0.101, net11.0, без RID, `EnableBridgeHwirCompat=false`. Exit 0, ошибок 0, предупреждений 5403. [Inventory](</C:/Users/Yuriy/Desktop/CW-S2/repair-r1-a1-20261225/inventory.json>) содержит `CompilerStageStore.cs`, 36059 bytes, SHA-256 `329358ec621eaa2bfc15fb2ed144c9eb8a182a3dfdbb5b668609dd6df7f46359`. SHA-256 `CircuitWeave.Orchestration.dll` — `87f7748fa2f9b71c0f99f1b78b61368431d3837adb6a6c6ee7737a91427a4d56`. Подтверждена компиляция. Runtime отказа при нарушении callback, гонка GC и восстановление остаются `NotRun`.

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/03-retention.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.
