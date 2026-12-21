# 04 · Изолированный host и typed stage

<a id="x1"></a>
## X1 · Доверенный launcher

`CSharpHlsProducerHost` проверяет pinned runtime inventory, exact capabilities и staged inputs до запуска. Snapshot передаётся отдельно с исходным request pin. G3 требует утверждённый protected launcher и issuer для challenge/governance, проверенные IPC ACL, peer identity, bounded messaging и process containment. Локальный launcher-кандидат требует независимого утверждения SHA и установки. Публикационный claim [U3](05-workspace.md#u3) привязан к уже запущенной операции.

<a id="x2"></a>
## X2 · Штатный resumed stage

После H3, R1, X1 и G3 подключить вызов `ResumeApprovedAsync` из ToolProviders. Запрос несёт exact request, pins, selection и живую authority. Ответ закрепляет входы, stage identity, diagnostics и disposition. Неподдерживаемая версия, нарушение лимита, отмена и stale завершают вызов отказом с освобождением аренды. U2 принимает typed stage, R2 подключает его к публикации. Защищённый сквозной вызов остаётся Blocked.

Владельцы Core CLI/host, HB authority и Studio ToolProviders. [Поставка и команды](README.md#build).
