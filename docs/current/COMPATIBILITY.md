# Текущая совместимость
Обновлено 16.12.2026.
| Граница | Поддержка | Ограничение |
|---|---|---|
| Packed v1 | HB / Core / Studio readers | Ref struct и общий reset |
| Packed v2 | HB / Core / Studio readers | Индивидуальные register controls |
| Packed v3 | HB / Core / Studio readers | Class root, NonNullSelectedPaths, optional returnPort. Host admission открыт |
| Scheduled | Core materialization/publication | Отдельный schedule-aware consumer открыт |
| RAM | Core bounded profile/publication | Полный consumer admission открыт |
| Capture observation | Run/process/response/snapshot binding | DiagnosticOnly/NotAdmitted, consumption NotEstablished |
| Publication receipt | Отдельные существующие producer/consumer contracts | Общий versioned receipt открыт |

Указание формата означает поддержку в соответствующем коде. Fresh end-to-end acceptance требует отдельного запуска.
[STATUS](STATUS.md) · [TODO](../TODO.md)
