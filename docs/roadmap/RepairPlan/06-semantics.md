# 06 · Семантика и BIR

## SEM1/SEM2 · приёмка после ADR-0031

Изменения профиля не должны менять BIR. Сравнить путь формирования snapshot и ключей до lowering с [матрицей инвалидации](../../adr/ADR-0031-optional-qualification.md). В MemoryBoundaryCheckpointCodec и MemoryBirPersistence проверять version, symbol, source и ordered metadata до materialization. Производственный архив должен включать исходную попытку, ожидаемый canonical graph и пределы. Повторить для alias/effects и разных ветвей CFG. Синтетические v2/v3 относятся к указанным в QA ревизиям. Независимая аттестация исполнения вынесена, функциональная матрица ниже сохраняется.


<a id="sem1"></a>
## SEM1 · Поддерживаемая семантика

[Очередь, пункт 8](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Расширение CFG может менять порядок эффектов при alias или ветвлении.

**Исправление.** Core semantics описывает допустимые переходы, чтения и записи, сравнивает состояние BIR и interpreter на границе шага.

**Критерий закрытия.** Зафиксировать совпадение состояния и порядка эффектов. Неопределённый alias или неподдерживаемый CFG получает явный отказ до A1.

### Текущее состояние SEM1

Core исполняет поддерживаемые CFG и memory SSA через BIR, interpreter и materializer. Расширение helper loops, alias/lifetime и state/effect ordering требует доказанного соответствия конкретных переходов до lowering. Независимая эквивалентность unchanged MAC остаётся входом G5.

<a id="sem2"></a>
## SEM2 · Persist и exact replay

[Очередь, пункт 8](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Архив может воспроизводиться с иными source, metadata или начальной RAM.

**Исправление.** Core сверяет snapshot, версии v2/v3, source и metadata pins, состояние и эффекты SEM1 до materialization. Сохраняет отмену при чтении RAM.

**Критерий закрытия.** Приложить identity BIR и результат exact replay для каждого поддержанного профиля. Несовпадение блокирует reuse в A1–A3.

### Текущее состояние SEM2

Production replay проходит через `BoundedRoslynHardwareFrontend.ReadMemoryBirEnvelope` и `MemoryBoundaryCheckpointCodec.Decode`. Reader проверяет размеры, schema, canonical form, digest, snapshot binding, source provenance, receiver state и RAM images до materialization. Snapshot-bound маршрутам требуется pin. Envelope ограничен 8 МиБ, boundary — 16 МиБ. Поддерживаемые архивные формы продолжают читаться.

Сравнение больших admitted RAM images проверяет cancellation каждые 4096 байт. Это реализовано и подключено в production replay. Core CLI Release net11.0, SDK 11.0.101, `--no-restore -p:TargetFramework=net11.0`, без bridge flags собран транзитивно с Frontend.Roslyn, 5911 предупреждений и 0 ошибок. Native/race — `NotRun`.

Архивный replay v2/v3 остаётся `NotRun`. Владелец Core QA предоставляет historical writer checkpoints, source/metadata pins и expected canonical graphs. Эквивалентность unchanged MAC требует независимого G5 и остаётся `EvidenceUnavailable`.

### SEM2 · Production-path review · 22.12.2026

Core owner reviewed `src/CircuitWeave.Frontend.Roslyn/Behavioral/MemoryBirPersistence.cs`: persistence readers call `ReadMemoryBirEnvelope`, which validates snapshot envelope and pin before `MemoryBoundaryCheckpointCodec.Decode`. The decode result is checked against source origin, pinned source spans, receiver state, RAM/backing identities and port contract before materialization. No concrete production mismatch was confirmed in this review, so no production files changed.

Selective build of `src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj` with SDK 11.0.101, Release, `--no-restore -p:TargetFramework=net11.0` completed with 0 errors. Tests and native/race checks were not run.

SEM2 archive acceptance remains `NotRun`. Core QA owns the required historical archive supply: writer-produced v2/v3 checkpoints, matching source and metadata pins, and expected canonical graphs for each supported profile. Closure requires replay of those exact inputs with matching BIR identity and result. Until supplied and compared, SEM2 evidence is unavailable and reuse in A1–A3 remains blocked.

Decode проверяет отмену при преобразовании каждого блока из 512 RAM words. Код результатов, схемы и canonical bytes сохранены. F Release net11.0 SDK 11.0.101 --no-restore, 1024 предупреждения и 0 ошибок. Архивная приёмка и Native/Race NotRun.

2026-12-22 · SEM2 cancellation boundary — Implemented and BuildConfirmed in Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813 with local A3/SEM2 changes. MemoryBirPersistence hashes the retained boundary with cancellation checks at 128 KiB intervals and checks cancellation after the final RAM comparison. F Release net11.0, SDK 11.0.101, --no-restore, 9 project references/assets, 1066 warnings and 0 errors. Historical archive acceptance remains EvidenceUnavailable pending exact QA v2/v3 checkpoints, source/metadata pins and canonical graphs. Native/Race NotRun.

2026-12-22 · SEM1 cancellation boundary — Implemented and BuildConfirmed in Core 7f0b8fb32ba6bf1fdfc74cd936b244be2147c8a8 with local SEM1/A3 worktree changes. `HwMemoryRegionAnalyzerV1.AnalyzeControlFlow` retains its compatibility overload and adds a `CancellationToken` overload; Roslyn memory analysis passes the caller token into memory SSA and checks cancellation before exposing `analyzedGraph`. Cancellation is checked during CFG validation, dominator iterations, and memory effect/version analysis so canceled analysis does not return a partially trusted graph. F Release net11.0, SDK 11.0.101, `--no-restore`, 9 project references/assets, 2673 warnings and 0 errors. Exact live effect/alias matrix and production snapshot-bound evidence remain open. Native/Race NotRun; tests NotRun.

### 2026-12-22 · SEM2 · primary source pin в provenance-bearing BIR

При наличии source spans reader теперь также проверяет exact primary Roslyn tree по owner pin и `request.Source.SourceDigest`, в том числе когда memory operations находятся только в helper. Проверка tree переиспользуется для остальных span paths. Wire, canonical bytes и формы без spans сохранены. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальными SEM2/U3 изменениями; F Release net11.0, SDK 11.0.101, `--no-restore` без bridge flags, 9 проектов/assets, 1024 предупреждения и 0 ошибок. Production archive/replay остаётся `EvidenceUnavailable`; Native/Race и тесты `NotRun`.

### 2026-12-22 · SEM2 · snapshot-bound straight-line source identity

После `MemoryBoundaryCheckpointCodec.Decode` snapshot-bound straight-line BIR (без `MaximumEnabledEdges`) сверяет `ExactSymbol` и `SemanticTextSha256` с `request.Source.SymbolDigest` и `SourceDigest` до проверки SHA и lowering. Wire и cyclic/unbound формы сохранены. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальной `MemoryBirPersistence.cs`; F Release net11.0, SDK 11.0.101, `--no-restore`, 9 production projects после проверки refs/assets, 1024 warnings, 0 errors, 2.99 s. Production archive v2/v3 с exact source/metadata и expected canonical graph ожидается от Core semantics/QA; Native/Race и тесты `NotRun`.

### 2026-12-22 · SEM2 · привязка циклического BIR к выбранному символу

Для snapshot-bound cyclic v2/shared `ReadMemoryBirEnvelope` разрешает `HardwareMemoryBirRequest.Source` в единственной закреплённой Roslyn compilation и сверяет полностью квалифицированное имя выбранного метода с boundary до materialization. Ошибка resolver завершается `InvalidDataException`. Для cyclic BIR с несколькими исходниками semantic digest относится к source closure. Полнота closure и ожидаемый canonical graph остаются предметом replay-приёмки. F на Core `7e6dabf62605fd62a606d517ed08d7077ec08c4f` с локальным SEM2 и P1, SDK 11.0.101, Release net11.0, `--no-restore` без RID и bridge flags, 1024 предупреждения и 0 ошибок. Архивный и production replay, Native/Race и тесты `NotRun`.
