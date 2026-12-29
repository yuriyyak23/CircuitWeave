> **CURRENT STATUS (2026-12-30).** This file is reference-only. Current authority is [CWFunctionalGapPlan](../roadmap/CWFunctionalGapPlan/README.md), [RepairPlan](../roadmap/RepairPlan/CURRENT.md), and the Core/HB and Studio handoffs. Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, Studio Integration `0376e142a9f7635104bd4014ded0eb942082192e`, HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`. Historical hashes and statuses below do not establish current `WriterReady`, `Integrated`, runtime or qualification.`n`n# Текущая совместимость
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
