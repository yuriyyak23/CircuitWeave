# HardwareBridge plan

## [Стратегия 3.0](STRATEGY_V3.md) · E · DEV-06, 07, 15, 20A

1. Связывать каждый узел с конкретным запуском Csc. Для ребра parent → child проверять фактические сохранённые байты reference родителя против /out или /refout ребёнка. В `BindProjectReferenceOutput` это выполняет потоковая проверка длины и SHA-256. Это доказывает совпадение сохранённых данных с заявленным output digest. Факт чтения компилятором требует дополнительного наблюдения.
2. При нормализации DAG хранить общую зависимость один раз, отдельно от входящих рёбер. Ключ узла включает конфигурацию, TFM и компиляционные входы. Не объединять узлы по одному пути проекта. Сохранять отдельные идентификаторы запусков и отклонять циклы и неоднозначные привязки.
3. В `CoreHlsSnapshotStoreV1` импорт резервирует run ID, слот и байты до адаптации. При отказе освобождаются незавершённые резервы. Развивать переиспользование закреплённых Roslyn-моделей по lease и инвалидацию зависимых стадий без повторного capture.

## DEV-06/07/20 · strategy v2.0 · 2026-12-16

Review baseline `5ab3bb0`. The current working tree extends the single-node observation path. The bind command accepts separately supplied observations for referenced projects via `--node-observations`. Each node must match its project digest, configuration, framework, build, run manifest and local staged inventory. The join rejects missing nodes, unused nodes and reused compiler identities. Root and child observations stay on the run lease across root selection. The semantic snapshot digest excludes execution observations.

The join checks supplied observations. It does not collect the complete project graph by itself. External framework inputs, the relationship between child output assemblies and parent reference bytes, collector authentication and returned byte identity remain open. No ETW claim is promoted. The UIv2 frozen project option reuses the captured artifact for another root in one dialog. Direct reuse of a shared HB and Roslyn session across Host calls remains open.

Reviewed against the external strategy at `C:\Users\Yuriy\Downloads\ChatGPT_рекомендацииразвития.md` and the local production checkout on 2026-12-16. The reviewed Bridge HEAD is recorded as `19ab9e5714a5130299c04f2dfb5144085bb3f9c0` on master. This review covers production sources and project wiring. It does not claim an end-to-end execution result.

## Confirmed production capabilities

- `CoreHlsSdkProjectCaptureAdapterV1` accepts evaluated graph requests with project references, generated sources, compiler profiles, framework references and NuGet build-effect profiles. Exact supported capture schemas remain versioned and validated.
- `CoreHlsCompilationSnapshotV1` pins a content-addressed semantic snapshot and can bind a separate fresh capture-run identity.
- `CoreHlsCaptureEngineV1` binds the successful Csc host launch, response snapshot, evaluated project capture and request. The snapshot store retains bounded immutable bytes and supports run leases.
- `CscCaptureHost` records probe and child process IDs, process creation times, working directory, response path, and child outcome.
- An optional file-I/O observation route binds caller-supplied observations to process IDs and creation times, request run/node/response, and input inventory in the pinned snapshot. Its qualification remains `DiagnosticOnly/NotAdmitted`.
- `CSharpCapture.csproj` has an explicit source list and remains separately buildable. Its production references do not include HybridCPU-specific Companion. Companion composes it with SourceSnapshot and the evaluated graph capture.

These features confirm that the external audit's architectural direction is relevant. They do not prove that the evaluated graph exactly matches every input consumed by Csc.

## Prioritized work

### P0 · CW-AUD-38 · Complete same-run Csc input context

Bind, in one run context, the evaluated graph, actual child compiler identity, response bytes, source and generated files, metadata references, analyzers and their dependency closure, analyzer configs, additional and embedded files, compiler options, independent consumption observations, generated outputs, and request receipt. Keep semantic snapshot identity separate from fresh execution identity. Make cancellation release leases and retained bytes on every failure path.

Current gates include unsupported or incomplete metadata-reference and analyzer-dependency coverage in the observation route. The observation format does not establish returned-byte identity or semantic consumption. File existence and before/after hashes cannot be promoted to proof of reads. Keep admission fail-closed until evidence covers the required input classes.

### P0 · CW-AUD-51 · Packed transition v3 compatibility

Align v3 `receiverDomain` and `returnPort` handling among Bridge capture adaptation, Core decoding, Studio request/result readers, and Host. Preserve v1/v2 parsing and reject unknown combinations. A successful build establishes type compatibility only. Verify each supported descriptor's required fields and digest binding against the production serializers and consumers.

### P0 · CW-AUD-32/33 · Fresh end-to-end capture

Capture a real SDK-style stateful project in one fresh run. Preserve a traceable chain from Csc inputs through pinned snapshot and request into Core compilation, HWIR, RTL, immutable publication, and Studio loading. Report per-stage status and exact run identities. Existing component APIs and stored artifacts are not fresh end-to-end evidence.

### P1 · CW-AUD-39 · Adapter boundaries

Reduce duplicated parsing, validation, serialization and request binding in `CoreHlsSdkProjectCaptureAdapterV1`. Extract responsibilities only where existing snapshot, receipt and request paths can be reused without duplicating capture systems. Retain the CSharpCapture library's independence from Companion-specific code.

### P0 · DEV-06/07 · Snapshot reuse and universal capture API

CoreHlsSnapshotStoreV1.CreateRequest already resolves a lease for more than one selected root. The remaining integration is to keep that lease across root changes in the ordinary Host, bind each new request to its own companion and hardware intent, and release the lease after the final consumer. A new execution must retain its own run evidence.

Allow one pinned project snapshot to create multiple root-specific requests while preserving a separate fresh execution binding. Generalize the existing SDK-style and Csc capture contracts for other .NET compiler workflows only after input completeness and consumption evidence are explicit. Do not describe the current capture as complete for arbitrary SDK project graphs.

## Verification debts for the test and regression workstream

- Rebuild the selected Windows checkout with long-path configuration both enabled and disabled, recording revision, path and Git stderr.
- Check that one immutable snapshot can create requests for multiple roots while each execution retains its own run identity and lease cleanup.
- Exercise cancellation and exceptions during capture, response binding, observation validation, request creation and output capture. Confirm leases and retained bytes are released.
- Compare evaluated inputs against actual Csc response paths and independently observed reads for sources, generated sources, references, analyzers and analyzer dependencies, analyzer configs, additional files, embedded files and compiler options.
- Confirm generated-output identities bind to the same child Csc process, capture run and semantic request.
- Check v1/v2 compatibility and v3 descriptor validation across Bridge, Core, Studio request/result readers and Host, including duplicate fields, nullability, return ports and malformed digests.
- Confirm that incomplete observations remain diagnostic and cannot satisfy semantic-consumption admission.
- Check immutable snapshot and request identities remain stable when a fresh execution is rebound, and failed or cancelled runs preserve the last valid published result.

[Shared TODO](../../TODO.md) · [Verification queue T03–T07](../../TEST_TODO.md) · [Code traceability](05_TRACEABILITY.md)
