# 06 · Семантика и BIR

<a id="sem1"></a>
## SEM1 · Поддерживаемая семантика

Core исполняет поддерживаемые CFG и memory SSA через BIR, interpreter и materializer. Расширение helper loops, alias/lifetime и state/effect ordering требует доказанного соответствия конкретных переходов до lowering. Независимая эквивалентность unchanged MAC остаётся входом G5.

<a id="sem2"></a>
## SEM2 · Persist и exact replay

Production replay проходит через `BoundedRoslynHardwareFrontend.ReadMemoryBirEnvelope` и `MemoryBoundaryCheckpointCodec.Decode`. Reader проверяет размеры, schema, canonical form, digest, snapshot binding, source provenance, receiver state и RAM images до materialization. Snapshot-bound маршрутам требуется pin. Envelope ограничен 8 МиБ, boundary — 16 МиБ. Поддерживаемые архивные формы продолжают читаться.

Сравнение больших admitted RAM images проверяет cancellation каждые 4096 байт. Это реализовано и подключено в production replay. Core CLI Release net11.0, SDK 11.0.101, `--no-restore -p:TargetFramework=net11.0`, без bridge flags собран транзитивно с Frontend.Roslyn, 5911 предупреждений и 0 ошибок. Native/race — `NotRun`.

Архивный replay v2/v3 остаётся `NotRun`. Владелец Core QA предоставляет historical writer checkpoints, source/metadata pins и expected canonical graphs. Эквивалентность unchanged MAC требует независимого G5 и остаётся `EvidenceUnavailable`.
