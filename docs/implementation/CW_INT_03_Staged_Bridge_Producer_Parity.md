# CW-INT-03: Core-owned staged Bridge v2 import (R2-01 consumer boundary)

**Status: implemented code, managed execution and producer→reader CI pending.** This is an additive Core-only import path, not binding admission. Base: CircuitWeave `master@18caf04768df6abf31f5517dbb489e7fea2e1c7e` (2026-11-20); observed HardwareBridge `master@797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. No Bridge repository or Golden checkout is edited by this PR.

## Existing wire contract — unchanged

`BridgeV2StagedSourceImporter.Import(BridgeV2StagedImportRequest)` opens the caller-approved **absolute staging directory** and caller-approved relative `index.json` or `bridge-index.json`. The legacy `BridgeSegmentIndexImporterV2.Import` still accepts in-memory raw index bytes. Both use existing `circuitweave.bridge-source-closure-index/v2`: compact canonical `Schema,Roots,Chunks,ClosureSha256` and ordinal JSONL `Path,Role,Sha256,Bytes`. No project reference to HardwareBridge was added; v1 sidecar and Core CLI are untouched.

The caller must obtain these **before reading any untrusted producer index/crosswalk**, from an independent current capture/reviewed source identity:

- `ExpectedIndexSha256` — raw index byte SHA (pins exact selected roots and chunk manifest).
- `ExpectedLiveClosureSha256` — ordered concatenated raw JSONL chunk SHA, independently expected for current source/input closure.
- `ExpectedRoots` — exact, ordered `TypeName/MethodName/MetadataToken/TypeArguments/MethodArguments` selectors from a separately approved source root specification.

`BridgeV2ReviewedPins` is a typed caller boundary, **not cryptographic attestation**. A caller copying the expected values from `index.json`, a Bridge `capture-map.json`, a crosswalk or self-hashed Bridge output **does not** establish independent source qualification, even when the API returns `Candidate`. The Core reader cannot infer the true Golden worktree, executed Csc command, PE/PDB provenance, source ownership or reviewed source roots from this wire alone. A trusted composition root must enforce independent pin custody; otherwise the flow must remain Blocked for qualification.

`BridgeV2StagedSourceImporter` bounds the index to 1 MiB, verifies explicit rooted paths and rejects a staged index aliased by any chunk/input, symlinks/reparse ancestors, missing/modified index, wrong reviewed roots or missing pins. The existing reader rejects unexpected/duplicate/reordered fields, unknown schema/role, path traversal/case collisions, source UTF-8 invalidity, chunk collisions, manifest/source size overages and changed raw chunks/source/reference/PE/PDB bytes. Before returning a receipt, it now **reopens and rehashes every chunk and indexed physical file**. The staged entrypoint also rehashes the index file at the end. These checks reduce but do not remove TOCTOU risk; they are **not** a filesystem snapshot or signed provenance.

Output is an `BridgeV2IndexResult` with `Candidate/CWINT03_V2_UNQUALIFIED_CLOSURE` only on a strictly passing byte inventory; `Rejected` and `Blocked` remain typed. `source`, `owned-body`, `metadata-only`, `unselected`, `compiler-pe`, `compiler-pdb` roles are preserved **as claims**; owned-body requires separate CW-INT-04 independent Roslyn re-emission and symbol/PE/PDB checks. No admitted HWIR, Verified, AcceptedRTL, P02, P06, P08 or EDA execution is granted. A changed declared role with an independently reviewed *old* full index pin is rejected, but the importer cannot validate claims if a caller dishonestly re-pins a manipulated manifest.

## Exact consumer tests

```sh
dotnet --version  # must resolve SDK 11.0.100-rc.2.26504.105
dotnet restore tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj
dotnet build tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-build -c Release
```

The test code exercises 1,200 physically staged synthetic sources, exact reviewed roots, index pin/closure pin absence, changed index/source, missing index, traversal and symlink refusal alongside existing v1/v2 positive/negative cases (including v1 PE/PDB mutation). These **source-code assertions are not reported as Passed until executed**.

## Locked actual producer writer smoke (synthetic Csc observations)

The separate CI workflow `.github/workflows/cw-int-03-bridge-import.yml (separate producer-reader job)` always attempts the gate, but refuses it with **exit 42/Blocked** unless the repository has `CW_INT_03_BRIDGE_READ_TOKEN` with *contents:read* access to `yuriyyak23/HybridCPU-Compilers`. The default GitHub token is not treated as cross-repo permission. Checkout uses `persist-credentials: false` and exact Bridge commit `797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. This is a separate gate from the local synthetic Core fixtures.

On a functioning runner and with that secret the workflow:

1. Confirms the exact producer blob SHA in `Fixtures/bridge-v2-producer.lock.json` and pristine Bridge checkout.
2. Invokes the actual upstream `Tests/CscCoreV2Parity/emit_fixture.py`, which runs the existing **production** `project_csc_to_core_v2.py` converter on temporary *synthetic* observations (no Golden Csc run or Golden checkout). Raw stage files/index/chunks are generated in a new OS-TEMP location.
3. Requires Core-owned lock's **previously published**, independently reviewed synthetic fixture index SHA `8F4B195CE064F06DC24C67383BD57A3497A5FBCCE959BB64360605AF18F50E7E` and closure SHA `8107F7A9B676F2A39558A3FF333FABE9E547E63A45F1E57EF4104AC679A83520`, recorded by [HB producer parity run 44570684887](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/44570684887). Any current fixture drift is a failure requiring re-review, not a reason to read new pins from index.
4. Restores/builds Core-owned tests under exact pinned .NET 11, runs `--stage <temp> <reviewed-index-sha> <reviewed-closure-sha>`, checks raw inputs/roles/roots and mutates every present supported source/image role. Logs real commands/exits/SHA-256 and attempts to upload raw logs even on failure. It does not silently pass absent PE/PDB cases: it prints `NOTRUN` if fixture lacks those roles.
5. Asserts Bridge tracked/untracked workspace is unchanged. This is not an original Golden no-write check.

**No current execution receipt is claimed in advance.** The 2026-11-19 upstream success shows only **synthetic production codec byte parity** in the Bridge repository; independent Core importer pairing remained untested there. If this workflow has zero steps, lacks a token, lacks the pinned SDK or cannot retrieve the private repository, the actual producer-reader gate is Blocked/NotRun, never Passed.

## Dependencies / excluded gates

- **HardwareBridge owner:** HB-INT-02/03 R2-01 contract review if its new root/crosswalk semantics differ from this existing wire; upstream PRs [#14](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/14), [#18](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/18) and [#20](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/20). No producer/schema edits in this Core PR.
- **R0-03 / repository maintainer:** install explicitly scoped read-only token and allow full step/log execution in GitHub Actions, then capture actual run/job URL and raw command exit/log SHA.
- **HB-INT-01/02 and Golden capture owner:** independently attested executed Csc task inputs, current source/dirty worktree, real PE/PDB images, source digest and no-write receipts. Absent current approved Golden workspace: **NotRun**.
- **CW-INT-04 owner:** independently reconstruct source-owned method graph and PE/PDB/Csc identity in supported Roslyn profile; this importer does not authorize body claims.
- **P02/P06/P08 and ToolBridge owners:** independently qualified bindings, verification and accepted RTL gates. **Blocked/NotRun**, outside this PR.

No symlink/reparse or TOCTOU mitigation here constitutes an OS-level atomic openat-style tree pin. Future accepted-binding transport needs immutable file descriptor/snapshot semantics plus independent live provenance, not a self-consistent Bridge index.

## Local recheck, 2026-11-21

The exact RC2 SDK ran the production Bridge encoder byte parity on Windows and WSL. The independent Core staged reader consumed the resulting five-input synthetic package, matched the frozen index and closure digests above, and refused modified bytes. The expanded producer matrix checks 1, 64, 65 and 1,001 rows with 23 paired Python/.NET refusals. The separate CW-R3 fixture checks a pinned Csc profile, MethodDef and independently reproduced PE/PDB through scalar HWIR validation. Its native RTL stage refuses the unavailable approved backend.

### 2026-11-22 follow-up: Csc closure sidecar

The Bridge stage producer now emits the candidate Csc closure profile alongside the V2 index. The disposable independent Core host invokes `CscClosureProfileV1.Audit` using explicit index, closure and profile SHA pins after the raw V2 importer returns Candidate. Local synthetic fixture result: `CandidateOnly`, 1 command, 5 files, 1 generated file; appending a byte to the sidecar while keeping the reviewed SHA is rejected. Exact run pins and source hashes: `artifacts/processor-20261114/csc-profile-sidecar-fixture-20261122/receipt.json`.

This closes only local synthetic transport parsing/crosswalk coverage. At this checkpoint the sidecar reader had **not yet** been connected to CW-R3 composition; that changed in the follow-up below. This fixture itself remains synthetic, and it provides no hosted trusted handoff or Golden execution evidence. Hosted clean-pin CI and rehashed semantic sidecar mutations remain open.

### CW-R3 composition follow-up — 2026-11-22

The preceding status records the earlier local checkpoint. `QualifiedBridgeCandidatePipeline` now requires `--csc-closure-profile` plus an external SHA-256, invokes the independent sidecar reader against the imported V2 index/live workspace, and repeats that audit inside the live drift guard before stage publication. The CLI result reports the sidecar SHA/index/closure pins and preserves `CandidateOnly`, `NotEstablished`, `NotEstablished`, `NotAdmitted` claims. CWR3's synthetic composition fixture confirms missing sidecar rejection and rejects a false `Execution=Observed` claim even when its outer SHA is recomputed. Exact local pins/results: `artifacts/processor-20261114/cwr3-closure-sidecar-20261122/receipt.json`.

The separate `RoslynCscProfileV2` still drives the bounded independent source re-emit; closure sidecar audit is an additional crosswalk gate and does not replace or broaden that profile's supported input scope. This is not Golden/hosted evidence, and native RTL, independent equivalence, trust, and Processor acceptance remain open.

### 2026-11-22 local fixture refresh

The current working bytes of `CircuitWeave.CWINT03.BridgeImport` pass 61 assertions on SDK `11.0.100`, including canonical V1 bytes, staged V2 pins/order/role/alteration negatives and a read-only 1,200-file temporary source tree. Receipt: `artifacts/processor-20261114/core-cwint03-fixture-regression-20261122/receipt.json`, SHA-256 `3d3e134af0b15b25b033d56a574626a66a794d27d7211a8bdce1a0643409dd95`. The Windows symlink case is skipped; inputs are synthetic/temp and no hosted trust or semantic admission is established.

The synthetic producer pin and current trusted cross-repository pin serve different gates. The trusted dispatch requires protected Bridge master, clean approved Core and Bridge SHA, scoped read access and a positive paired receipt. [Local results and hosted run summaries](../../artifacts/processor-20261114/integration-20261121/README.md).

Body audit дополнительно указывает `captureLinkage=NotEstablished` и `sourceMapIrMapping=NotEstablished`: SHA capture не доказывает связи с PE/PDB, а проверка PDB-координат не реконструирует IR-index mapping. [Контрольные случаи](../../artifacts/processor-20261114/body-linkage-audit-20261122/receipt.json). Нужен независимый versioned verifier; candidate не повышается до admission.

Core byte-preflight versioned inventory локально проверил 1 352 staging-копии captured Golden bytes и десять отказов ([receipt](../../artifacts/processor-20261114/full-csc-inventory-20261122/receipt.json)). Manifest получен из capture, не извне одобрен; response не разобран, completeness, execution, ownership и независимый re-emit остаются NotEstablished.

Отдельный SDK Roslyn harness сопоставил сохранённый Golden RSP (1 323 args) и упорядоченные группы captured paths; девять отрицательных проверок в [receipt](../../artifacts/processor-20261114/rsp-inventory-20261122/receipt.json). Штатный Core использует иные Roslyn binaries и отклоняет C# 15 с CS1617. Mapping не утверждён извне; исполнение, полная семантика argv, ownership и независимый re-emit не доказаны.

Изолированный Core-owned SDK response tool локально прошёл Golden и десять отказов ([receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/receipt.json)); он не подключён к основному CLI. Регистрозависимое сравнение отклоняет подмену mapping; одобрение pins, execution и re-emit остаются открыты.

Локальный Core CLI candidate-only response preflight вызвал отдельный SDK tool на Golden capture; [receipt](../../artifacts/processor-20261114/csc-response-cli-integration-20261122/receipt.json). В тесте CLI runtimeconfig временно переключён на RC2; stable runtime, output paths, input completeness, ownership и trusted handoff не квалифицированы.

Обновление response audit: пути PE/PDB и generated directory сопоставлены с локальным capture-derived mapping; 50 индексированных generated paths находятся внутри каталога. `/refout`, полнота/фактическая эмиссия и происхождение generated bytes не установлены. [Receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/receipt.json). Предыдущее OutputPaths=NotCompared относится к старой версии.

Локальный V2 inventory проверил связь parsed `/refout` с capture-derived path и SHA staged reference assembly ([receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/v2-refout-receipt.json)); execution и provenance не установлены. Текущая проверка generated каталога нашла 50 matching файлов без лишних ([evidence](../../artifacts/processor-20261114/integration-20261121/generated-availability-20261122.json)), не атомарный snapshot.

Свежий изолированный Csc replay: 1 299 captured inputs проверены в клоне, refout и 50 generated outputs совпали, PE/PDB имеют другие SHA; причина не изолирована. [Receipt](../../artifacts/processor-20261114/integration-20261121/golden-release/isolated-replay-20261122.json). Первоначальные file reads и generator side effects не трассированы; trusted handoff остаётся открытым.

Повторный изолированный helper replay проверил 1 296 уникальных inputs, в том числе 191 внешний; refout и 50 generated совпали, PE/PDB отличаются. [Qualification](../../artifacts/processor-20261114/integration-20261121/golden-release/isolated-helper-replay-qualification-20261122.json), [структурное сравнение](../../artifacts/processor-20261114/integration-20261121/golden-release/PE_PDB_STRUCTURAL_DIFF_20261122.md). Все 30 561 IL hashes совпали, но metadata/MVID/PDB и пути различаются; причинный эксперимент не выполнен.

Локальный generated snapshot checker проверил 50 файлов против pinned inventory без утверждения execution/provenance ([результат](../../artifacts/processor-20261114/generated-output-set-20261122d/final-check.json)). Контроль при одинаковом cwd и изменении трёх output paths дал различия PE/PDB при совпадающих refout/generated ([receipt](../../artifacts/processor-20261114/integration-20261121/golden-release/output-path-control-20261122/receipt.json)); отдельное влияние cwd не установлено.

При фиксированном cwd отдельное изменение `/out` изменило PE, `/refout` не изменило измеренные outputs, `/generatedfilesout` изменило PE/PDB; 50 generated outputs совпали. [Контроль](../../artifacts/processor-20261114/integration-20261121/golden-release/output-switch-isolation-20261122/output-switch-isolation.json). Причина полного расхождения captured PE/PDB остаётся открытой.

Core candidate composition сопоставил response/inventory и 50 generated файлов по ordinal, hash и origin-relative path ([evidence](../../artifacts/processor-20261114/generated-output-preflight-golden-v1/positive.log)); pins локальные, execution/ownership/admission не установлены. Controlled replay изолировал эффекты трёх output switches ([report](../../artifacts/processor-20261114/integration-20261121/golden-release/output-switch-isolation-20261122/output-switch-isolation.json)); captured PE/PDB parity остаётся открытой.

Контроль только `/pathmap` изменил PE/PDB при совпадающих refout и generated outputs; captured PE/PDB parity не достигнута ([report](../../artifacts/processor-20261114/integration-20261121/golden-release/PATHMAP_ONLY_CONTROL_20261122.md)). Это ограниченный локальный replay, не trusted handoff.

Локальный machine-bound Core replay verifier перепроверил доступные declared bytes и output set ([результат](../../artifacts/processor-20261114/csc-replay-verifier-20261122/positive.json)); исходные file reads, provenance и атомарность не установлены, production portability не заявлена.

Локальный candidate join связывает claims preflight и replay по 50 generated rows ([result](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/positive.json)), не перечитывая underlying bytes и не устанавливая execution, completeness или admission.

Коррекция byte-level join: старая версия перечисляла sealed generated paths без rehash их contents; исправленная версия проверяет bytes в трёх деревьях, altered sealed copy отвергнута ([tests](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/negative-cases.json)). Это не доказывает execution/provenance.

### 2026-11-22 — capture root separation and repeat replay

The candidate full-closure join previously accepted the same directory for capture and replay and counted its bytes twice. It now rejects equal or lexically nested sealed, raw and replay roots, including a drive root; linked path components are rejected separately. The final targeted build and positive/14 negative cases are in Core `artifacts/processor-20261114/csc-full-closure-roots-20261122-final/negative-cases.json`. Root separation does not establish physical independence, execution, provenance, atomicity or admission.

An isolated replay followed by the same Csc invocation at the same cwd, response and output paths produced matching PE, PDB, refout and all 50 generated files; `artifacts/processor-20261114/replay-cause-20261122/repeat-comparison.json` records the comparison. This does not identify the cause of the captured PE/PDB mismatch. The V2 Csc profile is passed through composition in the current sources and accepts up to 2048 source paths and 2048 reference paths; the captured closure's 1191 Csc sources and 887 references are within those count limits. The profile still rejects analyzer paths, generator paths and generated-source paths, so the captured compiler invocation cannot yet be independently re-emitted through this profile. Full independent handoff remains open.

### Pinned Golden task observation, 2026-11-22

A clean TEMP clone at the fixed Golden commit built successfully with the pinned RC2 SDK. Five live MSBuild Csc task events were captured; the main project event carried 1,104 source arguments, 180 reference switches and 10 analyzer switches. [Receipt](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/receipt.json). The task-level command is useful inventory evidence but is not an OS process witness, compile-time byte closure, generator-completeness proof, independent Core import or trusted admission. R1-01 has not been qualified for Golden use.

### Windows task-command projection, 2026-11-22

Bridge added a Windows-only, pinned task-event projector using CommandLineToArgvW. It preserves ordered command tokens, refuses response files, and records cwd as unknown. On the fixed Golden event set, the main project projects 1,104 source arguments, 180 references, 10 analyzers, 2 analyzer configs and 3 embedded inputs. [Projection receipt](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/projection-receipt.json). Stale-pin and @rsp refusal checks passed. This is task-command inventory, not OS argv or file-read evidence; input hashing/staging and independent Core import remain open.

### 2026-11-22 — pinned Golden response-file capture

A separate clean TEMP clone of Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` was rebuilt on Ubuntu WSL with SDK `11.0.100-rc.2.26504.105` (Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`; Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`; neither identifier claims these dirty working bytes are committed). The separate Windows PowerShell VMX lineage verifier succeeded, then only that Windows-shell MSBuild target was disabled in the Linux invocation. Exit 0, five successful task events, five captured response files, and clean tracked status before/after.

The main `HybridCPU_ISE.csproj` Csc task is cross-linked to Csc PID 676 by the exact response path in task interval/OS exec. Its response bytes are 124,246 bytes, SHA-256 `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`; compiler exited 0. [Immutable task events, all five response files, main process trace, and hashes](../../artifacts/processor-20261114/golden-linux-csc-rsp-observation-20261122/receipt.json).

This remains an unqualified Linux observation: it does not prove Windows production execution, source/reference/analyzer bytes read by Csc, generator output closure, provenance admission, or hardware equivalence. The full 1,104-source Golden task remains outside RoslynCscProfileV2's supported subset.

### 2026-11-22 — Core compiler-source inventory vs binding roots

CW-R3 now permits a profile-bound `source` row to be a compiler-required source that is not itself an approved binding root. The main selected root remains checked against the approved manifest; `owned-body` rows still require independent call-graph ownership; `unselected` remains refused. The synthetic fixture includes `src/AdditionalCompilerInput.cs` as a compiler source outside the binding roots and passes the freshly rehashed `unselected`-role refusal plus existing fail-closed cases. [Build/run receipt](../../artifacts/processor-20261114/cwr3-additional-source-20261122-final/receipt.json), Core local HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`.

This fixes composition semantics for multi-file compiler closures only. It does not lift production scale bounds or implement analyzer/source-generator replay; V2 still refuses the Golden analyzer/generator profile and independent closure remains unadmitted.

### 2026-11-22 — Csc source bytes reconstructed from process reads

The exact main response file names 1,104 distinct `.cs` inputs. A bounded audit of the Csc process/thread tree (`PID 676`, 67 trace files) reconstructed complete `read`/`pread64` buffers for all 1,104 paths: 8,978,960 bytes total. Each reconstructed digest matches the corresponding post-build byte in the clean pinned clone. The normalized response-file source path set equals the captured manifest set (1,104/1,104); the source archive and 67-thread trace archive were independently rechecked. [Receipt, source manifest, raw traces, reconstructed source archive, and validation](../../artifacts/processor-20261114/golden-linux-csc-source-read-observation-20261122/receipt.json).

This is still unqualified Linux evidence. It does not capture/reference-hash the 180 references, analyzers/configs, embedded inputs, or in-memory analyzer/generator outputs, and it is not a Core independent admission or trusted handoff. Windows production execution and all hardware/Processor gates remain open.

### 2026-11-22 — Windows task observation and cross-runtime source/IL comparison

On a clean isolated clone at pinned Golden `6946ccab9d888f7dae0a4d8e18480f436138acd9`, Windows Release build succeeded under SDK `11.0.100-rc.2.26504.105`; five MSBuild Csc task events succeeded and tracked tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40` remained unchanged. The main task projection enumerates 1,104 source, 180 reference, 10 analyzer, 2 analyzer-config and 3 embedded arguments; it contains no `@response` token. The Windows task source tokens were resolved against the build invocation project directory for a post-build current-file snapshot; the logger does not record Csc cwd or read buffers. That source path set equals the Linux main-response manifest. Across 1,104 archived C# inputs, 1,102 byte hashes match; two generated files differ only in CRLF/LF and all normalized source text matches. A Linux rebuild of the same pinned clone then passed. [Windows task/source/PE receipt](../../artifacts/processor-20261114/golden-windows-csc-task-observation-20261122/attempt-03/receipt.json).

An independent `PEReader` comparison found all 30,561 method definitions present on both sides with zero differences in method keys, raw signature blobs, IL byte streams, or `MethodAttributes`/`MethodImplAttributes` flags between the Linux and Windows PE outputs. PE/PDB hashes differ, and the two SDK installations' `csc.dll` bytes also differ despite the same version label. This is bounded software parity only: Windows OS process/read buffers and Csc cwd were not observed; references/analyzers/config/embedded bytes were not archived in this package; full PE/PDB/source-map, analyzer side effects, independent Core admission, trust and hardware equivalence remain open.

### Pinned-SDK Core recheck — 2026-11-23

The current Core tree was built and its CW-INT-04 (187 checks), CW-INT-03 (61 assertions) and CW-R3 qualified-candidate fixtures were executed with the exact pinned SDK `11.0.100-rc.2.26504.105`. All commands returned 0. The CWR3 composition output remains CandidateOnly/NotEstablished/NotAdmitted; it does not run native CIRCT or Golden admission. [Receipt and logs](../../artifacts/processor-20261114/core-handoff-recheck-20261123/rc2/receipt.json), receipt SHA-256 `5550d2b144851db236d96e2a75492f66ba5ec732a490b44fb89fb6c89517c6fe`. This confirms fixture connectivity only; producer-backed Golden staging, external selector approval and trusted receipt remain open.

### Golden Csc closure inventory recheck — 2026-11-23

A separate read-only Core-side auditor rehashed the retained capture index, canonical closure payload, all 2,241 chunks and 2,218 file entries against the supplied retained pins (exit 0); a deliberately wrong index SHA was refused (exit 2). It classifies 1,191 Csc source operands, 887 references, 50 analyzers (42,682,720 bytes), 10 analyzer configs, 15 embedded inputs and 50 generated-source snapshots (583,941 bytes). The primary project command has 1,323 argv tokens, including 10 analyzer operands, 2 analyzer-config operands and 3 embedded inputs; its 1,104 source and 180 reference operands are within the profile's count ceilings. The current profile still refuses analyzers, generators, generated-source paths and other observed switches, so these facts do not enable re-emission. [Audit receipt/report/script](../../artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/receipt.json); receipt SHA-256 `6cad8b8f60279680a3c4d1b866df0968d93c07fc54e71d8a20bebcde9589c03a`. The index and closure pins came from retained producer validation, not an owner trust gate; execution truth, consumed buffers, approved roots, Core import and hardware remain unestablished/NotRun. A separate Roslyn API replay probe was attempted against captured source/reference bytes and generated-source snapshots; it stopped before producing PE/PDB because the captured SourceText lacked an embeddable encoding. No replay equivalence is claimed; the detailed diagnostic is recorded in the current matrix as `UnqualifiedDiagnosticFailure`.

### Roslyn captured-byte SourceText API subcheck — 2026-11-23

Using SDK `11.0.100-rc.2.26504.105`, direct `SourceText.From(byte[], length, UTF8, Sha256, throwIfBinaryDetected:true, canBeEmbedded:true)` preserved the indexed SHA-256 and allowed `EmbeddedText.FromSource` for all 15 actual embedded rows (7,733 bytes; zero mismatches). The API log is `CircuitWeave-main/artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/sourcetext-embedded-api-probe.log`, SHA-256 `d6a536a372825c3f0aa8bb147478b30b842649502a30b4581998e75df5bee78a`. This corrects the earlier probe failure mode; it does not qualify a full replay. The next required evidence is an isolated Roslyn replay from captured byte operands with the actual generator-output ordering independently established, exact PE/PDB comparison, and no use of the Golden PDB as an ordering oracle. Integration remains INCOMPLETE.
