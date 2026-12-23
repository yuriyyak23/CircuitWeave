# 09 · Production-стоимость

## COST1/COST2 · приёмка после ADR-0031

CW-RP-17. После local R1/R2 закрепить cohort по input digests, revision, runtime, applied policy, машине и режиму cache. Studio передаёт исходный Origin UUID до HB ReplaceProjectPin. Сверять UUID и Stopwatch frequency. Разнести total wall time, ожидание блокировки, чтение и commit. Не суммировать вложенные интервалы повторно. Пропущенный sample считать отсутствующим. Записывать количество операций, bytes, отмены и отказы отдельно.

До COST1 согласовать число прогревов, повторов и метрики разброса. Хранить raw samples, медиану и хвост распределения с объёмом серии. Для COST2 менять одну причину, повторять тот же workload, сравнивать корректность выходов и стоимость. Strict overhead измерять отдельно. Независимая приёмка серии → [PQ-20](../QualificationTrustPlan/06-verdict.md). Далее исходные измерительные границы.

<a id="cost1"></a>
<a id="cost2"></a>
Начать после R1/R2. Cohort использует одинаковые inputs, runtime, policy, машину и cache state. Исходный correlation UUID проходит до ReplaceProjectPin. Снимать wall time, lock wait, read/commit ticks, frequency, counts/bytes и исход. Заранее определить прогрев, повторы и разброс. Отсутствующий sample оставлять отсутствующим. COST2 меняет одну причину и повторяет серию. Strict overhead измерять отдельно.

### COST1 · pilot instrumentation for the Local caller

CW_LIVE_MEASURE_COST=1 on the standalone caller emits the wall Stopwatch interval and the HB process ledger counters before and after the invocation. The pilot used Local Standard and a new authority on the existing Windows machine. Release caller --no-restore build had 2 warnings and 0 errors. Runtime exited 0 with Studio acceptance. Raw logs: CW-S2/cost1-build.log and CW-S2/cost1-pilot.log.

Wall 21.054 s, lock acquisition 16.97 ms, lock held 1.862 s, ledger reads 20 / 19697 bytes / 46.38 ms, ledger commits 3 / 2696 prepared bytes / 93.71 ms. These are nested process counters. The three ledger commits include store lifecycle operations and do not count as three publication CAS operations. This is a single pilot, without distribution claims or per-ReplaceProjectPin correlation.
```jsonl
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"77222d201793756ee94471519a1d9ea323a52139cd4aa4827f86ed691a02d2e5","invocation":"29534186-19a0-4907-82d8-c872061c9692","attempt":"93d33310-9686-4387-93f2-913c42bf7125","claim":"c4075e0c-c142-45da-82a0-d4528353380b","commitSha":"9aa456b57dd4757a5745e5b4135b5bd51181ae3a660627280886fed682d940ec","ledgerSha":"85289e792cb03a804df2fb47cd159960b6cbb71feaab3930f319588c4de597f5","generation":1,"workspaceSha":"f9f6f31bf4e65e6ab4fd4c44be46098ced7ee0627123463999521583987a6257","appliedManifestSha":"1f654c99b9ac663246fb50ca8208c16fb907cd6634260b6a1c828e0a48e3d02a","commitDocumentSha":"9aa456b57dd4757a5745e5b4135b5bd51181ae3a660627280886fed682d940ec","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
{"status":"LocalCallerCostSample","stopwatchFrequency":10000000,"wallTicks":210537435,"processId":34232,"returned":true,"exitCode":0,"ledgerBefore":{"ReadCalls":0,"ReadBytes":0,"ReadElapsedTicks":0,"ReadFailures":0,"ReadCanceled":0,"CommitCalls":0,"PreparedBytes":0,"CommitElapsedTicks":0,"Committed":0,"CommitUnknown":0,"CommitFailures":0,"CommitCanceled":0,"LockAttempts":0,"LockFailures":0,"LockAcquisitionTicks":0,"LockHeldTicks":0},"ledgerAfter":{"ReadCalls":20,"ReadBytes":19697,"ReadElapsedTicks":463755,"ReadFailures":0,"ReadCanceled":0,"CommitCalls":3,"PreparedBytes":2696,"CommitElapsedTicks":937070,"Committed":3,"CommitUnknown":0,"CommitFailures":0,"CommitCanceled":0,"LockAttempts":20,"LockFailures":0,"LockAcquisitionTicks":169700,"LockHeldTicks":18620068}}
```

### COST1 · six-run ordinary Local Standard cohort

One warm-up and five measured runs used one Windows machine, the same Release net11.0 Core/HB/Studio caller binaries and policy, a new process and machine authority per run, and the OS cache left in its normal state. All six attempts exited 0 with one publication CAS and Studio draft 1 acceptance. The audit matched semantic snapshot, semantic symbol, policy, context, companion, MSBuild, Csc and .NET process-image pins across runs. Raw BIR and HWIR were identical, and each outer workspace manifest and capability matched its attempt receipt. Per-attempt request identities remain distinct.

Measured wall time was 19.506–20.177 s, median 19.618 s. Median lock wait was 15.414 ms, lock held 1778.101 ms, ledger read 49.834 ms, and ledger commit 93.515 ms. Intervals are nested. The upper endpoint is the observed maximum of five, with no tail percentile inferred. Raw records, the cohort pins and the checked summary are in CW-S2/cost1-series-232708. This resolves the ordinary Local series slice. The ReplaceProjectPin correlation cohort, resumed/Strict cost, and a controlled COST2 comparison remain open.

### COST2 · one fewer ledger read in Local Standard

ReadVerifiedCompilerIsolationAsync reads the bounded Host-pinned isolation receipt and verifies the exact admitted capture and revision before returning it. It no longer reads and hashes the entire capture before opening the receipt when the isolation pins are present.

The follow-up series completed one warm-up and five measured runs. All six reached Studio draft 1 acceptance and matched their capability and outer manifest digests. Across both series the audited semantic snapshot, symbol, policy, context, companion, MSBuild, Csc and process image pins matched. BIR and HWIR were byte-identical. Each measured run went from 20 to 19 ledger reads and lock acquisitions. Ledger commits stayed at 3. Median wall time moved from 19.618 s to 17.204 s, and median ledger read time from 49.834 ms to 41.828 ms. These sequential cohorts used different caller binary digests, so the wall-time difference cannot be attributed exclusively to the removed read.

Raw records and summaries are in CW-S2/cost1-series-232708 and CW-S2/cost2-isolation. The Release caller build with --no-restore completed with seven warnings and zero errors. The ReplaceProjectPin and Strict cohorts remain open.

### COST1 · verify the clock frequency for project replacement samples

HB now records StopwatchFrequency in the measured ReplaceProjectPin result. Studio accepts the sample only when both the original correlation UUID and the HB frequency match. The existing measurement constructor is preserved. Missing or incompatible samples remain absent.

Release HB and ToolProviders builds with --no-restore passed with 5 and 0 warnings respectively and zero errors. Studio used BridgeProjectPinMeasurementsV1=true and the SHA-256-pinned HB DLL under CW-S2/cost-pin-frequency. The production ReplaceProjectPin runtime cohort remains NotRun.

### COST1 · display correlated HB replacement timings in UIv2

The existing retained project notice and operation history now show the accepted HB sample frequency, lock wait and hold, ledger read and commit calls, bytes and timings. These timings are nested and are displayed individually. The existing correlation and confirmed revision checks still gate display. Missing samples leave only the outer commit measurement.

UIv2 Release x64 win-x64 with --no-restore and BridgeProjectPinMeasurementsV1=true built against the SHA-256-pinned HB DLL in CW-S2/cost-pin-frequency. The build finished with 161 warnings and zero errors. Log: CW-S2/cost-pin-ui.log. The live ReplaceProjectPin cohort remains NotRun.

### COST1 · display measurements for machine authority

The UIv2 retention notice now accepts a confirmed machine-head sample with a null generation when its confirmed ledger digest and nullable generation match the observed project revision. This allows local ReplaceProjectPin timings to reach operation history. The delivery, correlation and revision checks still apply.

The pinned UIv2 Release x64 win-x64 build with BridgeProjectPinMeasurementsV1=true and --no-restore completed with 161 warnings and zero errors. Log: CW-S2/cost-pin-machine-ui.log. The live ReplaceProjectPin cohort remains NotRun.

### COST1 · deployment prerequisite for the ReplaceProjectPin cohort

The built-in UIv2 and LiveLocalPublicationCaller entry points do not attach an observed HB catalog. The measured route enters through CSharpHlsBridgeWorkspace.AttachCatalog with a durable HB authority, the issued project context and a Host-supplied approved graph observation provider. CatalogSession.ObservedProjectId stays absent without that provider. A measured replacement additionally requires a reviewed predecessor pin. Until that deployment is wired, the regular Local publication CAS cohort cannot supply ReplaceProjectPin samples. The runtime cohort remains NotRun.
