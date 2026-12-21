# 02 · Политика фактического запуска

<a id="p1"></a>
## P1 · Applied policy в Core

`CSharpHlsCompileService.CompileCoreAsync` возвращает `AppliedRunAuthorityUnavailable` для `applied-run/v1` до компиляции и публикации. Если переданы параметры явной политики без authority, `RefuseUnestablishedPolicyAsync` выпускает refusal с `effectiveMode=null`; для v3 отказ связан с исходной попыткой через session pin, attempt digest и canonical refusal result. Studio подтверждает прямой consumer `CSharpHlsBuildCoordinator` → `RequireAvailableRoute`: без explicit режима сохраняется `LegacyStrict`, явный запрос получает typed refusal. `CSharpHlsAppliedRunV1.Encode` имеет только внутренний pre-publication boundary и проверяет policy decision, session/result binding, isolation receipt digest, compilation/inventory/design-set pins и требуемые session-lock/qualification pins. Производственный вызов Encode из `CompileCoreAsync` отсутствует, поэтому текущая реализация не доказывает фактическое применение изоляции и атомарную публикацию. P1 остаётся Blocked до authoritative isolation receipt и атомарного writer, связывающего exact request, invocation, inventory и результат. Запрошенная policy сама по себе не подтверждает фактически применённую policy.

<a id="p2"></a>
## P2 · Чтение и выбор режима

Studio `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` ограничивает размер всех трёх документов и глубину JSON, проверяет envelope и независимо переданные pins до разбора пары session/result. Затем сверяет результат и решение policy. Engineering требует session lock и receipt изоляции, Qualification — независимое решение по точной публикации. Успешное чтение само по себе не даёт полномочия на публикацию.

Статически подтверждённый путь UIv2 `CSharpHlsBuildCoordinator` → `CSharpHlsRunPolicyCompatibility.RequireAvailableRoute` → `CSharpHlsProducerHost` сохраняет `LegacyStrict` для отсутствующего явного режима. Явный запрос получает `StudioRunPolicyRouteRefusedException`; `RunPolicyPresentation.RefusalDetails` отображает typed refusal с requested, effective, исходами публикации и проверок. Локальный typed preflight отображается в обоих UI; StudioRoot проверяет ownership и lifetime перед обновлением сообщения. Reader applied-run в production не активирован. `Implemented` для bounded reader и отказа, `ProductionConnected` для LegacyStrict и отказа, `CrossProjectIntegrated` для явных режимов `Blocked`. `BuildConfirmed` фиксируется в индексе по результату выборочной сборки.

Для явных режимов нужны P1 receipt фактической изоляции, atomic writer и inventory с pins точного applied-run. Engineering дополнительно требует live session lock, Qualification требует независимое решение по точной публикации. До получения этих входов явные режимы остаются закрытыми. P2 требуется U3 и V3 для применимых явных режимов. Native и race acceptance остаются `NotRun`.
