# План Studio и Host
[Действующий план Studio](../../../../CircuitWeave-Studio-main/docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md) · [STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md)

Приоритеты CW-AUD-51, CW-AUD-40/41/42, F06 и RF6-F03.
- Провести v3 receiverDomain/returnPort через Host и ordinary import.
- Дополнить clocked/packed readers полными RAM/scheduled request/result routes.
- Связать общий versioned receipt с manifest, request, toolchain, policy и artifact bytes.
- Получать isolation receipt штатным маршрутом explicit Prototype.
- Довести direct packed/RAM design index до immutable Catalog admission.
- Сохранять last-good result при отказе и отмене.

F12 продолжает operation ownership, cancellation/cleanup и декомпозицию StudioRoot. Native GUI и свежий stateful E2E требуют отдельного результата запуска. WinUI исключён из текущего scope.
