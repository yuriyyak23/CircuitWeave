# 02 · Политика фактического запуска

<a id="p1"></a>
## P1 · Applied policy в Core

`CSharpHlsCompileService.CompileCoreAsync` возвращает `AppliedRunAuthorityUnavailable` для `applied-run/v1` до компиляции и публикации. Явные режимы сохраняют атомарный typed refusal с `effectiveMode=null`. P1 остаётся Blocked до authoritative isolation receipt и atomic applied writer, который связывает `CSharpHlsAppliedRunV1.Encode` с exact request, invocation, inventory и pins результата. Запрошенная policy сама по себе не подтверждает фактически применённую policy.

<a id="p2"></a>
## P2 · Чтение и выбор режима

Studio `CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1` ограничивает размер и глубину JSON, проверяет версию, порядок полей, digest артефакта, независимо переданные pins и пару session/result. Engineering требует session lock и receipt изоляции, Qualification — независимое решение по точной публикации. Успешное чтение само по себе не даёт полномочия на публикацию.

Статически подтверждённый путь UIv2 `CSharpHlsBuildCoordinator` → `CSharpHlsRunPolicyCompatibility.RequireAvailableRoute` → `CSharpHlsProducerHost` сохраняет `LegacyStrict` для отсутствующего явного режима. Явный запрос получает `StudioRunPolicyRouteRefusedException`; `RunPolicyPresentation.RefusalDetails` отображает typed refusal с requested, effective, исходами публикации и проверок. Reader applied-run в production не активирован. `Implemented` для bounded reader и отказа, `ProductionConnected` для LegacyStrict и отказа, `CrossProjectIntegrated` для явных режимов `Blocked`. `BuildConfirmed` фиксируется в индексе по результату выборочной сборки.

Для явных режимов нужны P1 receipt фактической изоляции, atomic writer и inventory с pins точного applied-run. Engineering дополнительно требует live session lock, Qualification требует независимое решение по точной публикации. До получения этих входов явные режимы остаются закрытыми. P2 требуется U3 и V3 для применимых явных режимов. Native и race acceptance остаются `NotRun`.
