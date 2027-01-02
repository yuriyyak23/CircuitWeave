# 03 · Независимое подтверждение deployment и capture

Входы — [модель полномочий](02-authority.md), функциональные [H1–H3](../RepairPlan/01-capture.md). Владелец HB governance согласует с Core verifier перечень обязательств до запуска. Независимый наблюдатель работает вне процесса producer.

| Задача | Изменение и выход | Условие отказа |
|---|---|---|
| PQ-03 · G1 | Владелец deployment подписывает версию manifest с protected revision, exact SDK/root, HB/Core DLL, runtime, ролями, разрешёнными paths и сроком. CoreHlsDeploymentApprovalV1 проверяет Principals, Signers, ACL, policy и привязку к ExecutionV2 | Черновик или самоподписанный локальный inventory не принимается. При изменении HG pins заново сверить утверждённые байты |
| PQ-04 · G1 | Controller отдельно подписывает selection, manifest digest, scope, invocation/challenge, SID, бюджеты и план наблюдения. Issuer сверяет обе подписи, время, уникальность и выдаёт одноразовое полномочие под lease | Не выдавать при пустом поле, replay, несовместимом root или отозванном signer |
| PQ-11 | Authority доставляет независимые expected pins отдельно от измеренных. Engine удерживает deployment lease от проверки до завершения, Core повторяет сверку при recovery и выдаче | Смена SDK или файла требует нового комплекта. Исторические locks хранить неизменно |
| PQ-09 · G2 | Начать один интервал до evaluator и Csc. Привязать process keys, Job, LPAC, PID и время создания, дочерние процессы, resolver, environment, reads/images, отрицательные пробы, Update/Remove, signed NuGet и response к исходной попытке. Дождаться завершения и закрытия trace | Потерянные события, PID reuse, gap, поздний старт, истёкший lease исключают полное свидетельство |
| PQ-10 · G2 | В HB отделить adapter наблюдения от штатного Roslyn. Сопоставить consumed inputs, analyzer loads, generated output, пустые visits, Enter/Return и reuse CachedNode/Table/Entry с точными идентификаторами. Core сравнивает с H2/H3 | Недоступное публичному API наблюдение помечать EvidenceUnavailable. Timing, пустой вывод или второй запуск не доказывают callbacks |

Точки Core — [execution](../../../src/CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.Execution.cs), [kernel trace](../../../src/CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.KernelTrace.cs), [compiler witness](../../../src/CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.CompilerWitness.cs). Сначала согласовать versioned coverage со списком наблюдаемых и недоступных событий, limits, ordered digest и причинами неполноты. Не заполнять старую signed v4 вымышленными событиями. После ReaderReady подключить HB adapter, затем выдать [подписанный receipt](04-protected-host.md) по одной живой попытке. При отсутствии эквивалентного внешнего способа наблюдения соответствующий strict профиль остаётся недоступным.

G1 и G2 закрываются раздельно. Сохранить проверенный tuple, scope, версии reader/writer, интервал, потери, результаты сверки и отзыв. Передать в [PQ-20](06-verdict.md). Статус Blocked для утверждённой поставки и live observer. Native/Race NotRun.

Рабочие материалы: [capture checklist](PQ-09-capture-checklist.md) и [observer owner packet](PQ-10-reader-contract-owner-decisions.md).
