# Очередь Core / HardwareBridge / Studio · Architecture 4.0

| Приоритет | Владелец и ID | Результат и критерий |
|---|---|---|
| P0 | Core + Studio · AD-01/02, DEV-04/05/24, R4-F22/23/27, CW-AUD-40/41/42 | Согласовать pins producer и consumer. Проверить structural v3 → exact staged compilation v2 → accepted workspace → reopen на штатном маршруте, включая отказ при несовместимом checkpoint, отмену и одноразовое согласие. |
| P0 | HB + Core · AD-06, DEV-06/07, CWHLS3011/1017 | Замкнуть SDK, imports, package/build effects, Csc и генераторы. Для Actual8080 ADC получить свежий захват и проверяемую attestation на закреплённых входах. |
| P0 | Core + Studio · ADR-0023, F06, RF6-F03 | Атомарно связать requested/effective mode, run, session/result, execution isolation и публикацию. Для Qualification получить независимое решение. Explicit P/E/Q остаются заблокированы. |
| P0 | Core · AD-03, DEV-01/02/03/08/09/10/12/19/23, R4-F12/17/20/23 | Расширить общий исполняемый BIR для receiver identity, helper effects и loop-carried state/memory. Проверить parity interpreter/reference state, materializer, reset/hold, наблюдаемое завершение и эквивалентность RTL. |
| P1 | Core · AD-04/05, DEV-10/11/13/19B/21, R4-F21/25/28–36 | Развивать общий architecture intent, scheduling, FU reservations, memory policy, overlap и target evidence. Сохранять раздельные structural bounds и измерения. |
| P1 | HB + Core + Studio · AD-07, DEV-15/20, R4-F16/22/24–26 | Подтвердить retention и reopen BIR/Architecture/HWIR после restart/GC, восстановление при отмене и точную инвалидацию. Расширить многокорневую работу на существующем workspace. |
| P1 | Studio + Core · F11/F12, S01–S08 | Проверить lifecycle восьми стадий, навигацию по lineage, частичные результаты, независимые simulation/verification и target flow по идентичности принятой публикации. |
| P2 | Core · DEV-14/18/22 | Развивать hierarchy, multi-root hardware composition и mappings после базовых semantic и architecture models. |

[Стратегия и пакеты](roadmap/unified-refactoring/README.md) · [Фактическое состояние](current/STATUS.md) · [Реестр проверок и исходные ID](TEST_TODO.md)
