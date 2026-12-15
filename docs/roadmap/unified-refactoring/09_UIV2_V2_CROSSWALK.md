# Согласование Core и UIv2
| Контракт | Core/HB | Studio | Открыто |
|---|---|---|---|
| Packed v1 | Ref struct, shared reset | Request/result reader | Сохранять совместимость |
| Packed v2 | Per-register controls | Request/result reader | Общий admission |
| Packed v3 | Class root, NonNullSelectedPaths, optional returnPort | Request/result reader | Host route и accepted publication |
| Scheduled | Retained schedule, multi-stage HWIR, scheduleSha256 | Обычный packed reader отклоняет ненулевой schedule | Schedule-aware import/admission |
| RAM | Bounded RAM producer и design index | Общий Catalog существует | RAM-aware reader/admission |
| Explicit Prototype | Receipt validation, CWHLS2010 при отсутствии | Host integration требует продолжения | Штатное получение isolation receipt |

CSharpHlsTransitionResultReader сохраняет CanAdmitPublication=false. Успешный разбор полей не завершает принятие workspace publication.

[Studio план](04_STUDIO.md) · [TODO](../../TODO.md)
