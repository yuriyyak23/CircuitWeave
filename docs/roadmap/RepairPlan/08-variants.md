# 08 · Variants и независимые свидетельства

<a id="v1"></a>
## V1 · Bounded comparison и exact replay

Host передаёт в Core CLI согласованный intent и bounded budget. `SynthesizeRamAsync` удерживает проверенный префикс через awaited callback. После поиска оставшийся budget ограничивает разбор и проверку prefix. Studio сверяет request, semantic snapshot и исходный BIR, затем каждый row с architecture и HWIR lineage и schedule identity для поддерживающего её профиля до передачи в `PartialRamSearch`. `StudioRoot` и `HardwareSourceExportDialog` показывают только эти проверенные rows, publication остаётся NotRun. Folded replay сохраняет exact certificate и mapping. Structural report ограничен 8 МиБ, exploration — 300 секундами. Количество вариантов и портов ограничивают профили Core.

Studio открывает prefix через `StudioRamSearchPrefixV1.Read`. Для exact HB comparison путь сохраняет входной BIR и требует byte comparison при reopen. `SavedRamVariants.RevalidateAsync` сверяет полную identity pinned comparison, порядок строк и structural metrics. Core `RamEvidenceImport.OpenBound*` и `RamTargetComparison.Rank` связывают candidate, BIR, target, tool и measurement context. CLI Release net11.0, SDK 11.0.101, `--no-restore` без bridge flags собран, 5911 предупреждений и 0 ошибок. Exact replay, отмена и reopen acceptance остаются `NotRun`.

<a id="v2"></a>
## V2 · Поставка EDA

`OpenRoadWslPhysicalRun.RunRamCandidateAsync` и `OpenRoadWslRuntimeSnapshot` связывают candidate с runtime, lock, collateral и технологическими файлами. Локальный proposed lock не подтверждает поставку. Владелец EDA предоставляет provenance исходников и версии, digest дистрибутива, лицензии, SBOM с digest компонентов и утверждение точного runtime lock. G5 evidence пока `EvidenceUnavailable`.

<a id="v3"></a>
## V3 · Независимое решение

V3 зависит от V1, V2, A2, U3, применимой P2 и независимого G5 по точным реализациям на одинаковых входах, target, toolchain и constraints. Владелец квалификации хранит отдельные correctness и physical verdict. Structural и estimated metrics остаются отдельными от измеренных. Core и Studio сохраняют `CandidateOnly` до независимого решения. Защищённые U3/P2 и необходимые входы G5 не готовы, поэтому verdict остаётся `Blocked`.
