# 08 · Variants и независимые свидетельства

<a id="v1"></a>
## V1 · Bounded comparison и exact replay

Согласованный intent и bounded budget передаются из Host в Core CLI. В Core `SynthesizeRamAsync` удерживает проверенный префикс через awaited callback. При отмене или исчерпании бюджета CLI возвращает pinned prefix, Studio проверяет BIR, architecture и HWIR lineage перед `PartialRamSearch`. Folded replay сохраняет exact certificate и mapping. Пределы structural report — 8 МиБ, exploration — до 300 с; число вариантов и портов ограничивают профили Core. Race/replay acceptance остаётся открытой.

Studio читает prefix через `StudioRamSearchPrefixV1.Read` из `CSharpHlsProducerHost`. При повторном открытии `SavedRamVariants.RevalidateAsync` сверяет полную identity pinned comparison, порядок строк и structural metrics. Статическая сверка сохраняет ограничения replay и `CandidateOnly`; native/race acceptance остаётся открытой.

Core статически сверил `RamTargetComparison.Rank` и `RamEvidenceImport.OpenBound*`: issued candidate, BIR, target, tool и общий measurement context связываются до ranking. CLI Release net11.0 без bridge flags, `--no-restore`, SDK 11.0.101 — 5911 предупреждений и 0 ошибок. V2 ожидает утверждённые EDA provenance, digest, лицензии, SBOM и runtime lock от владельца EDA. V3 ожидает независимое G5 для точных реализаций и сохраняет `CandidateOnly`.

<a id="v2"></a>
## V2 · Поставка EDA

`OpenRoadWslPhysicalRun.RunRamCandidateAsync` и `OpenRoadWslRuntimeSnapshot` связывают candidate с runtime, lock, проверенным collateral и технологическими файлами. Локальный proposed lock не даёт приёмку поставки. Владелец EDA предоставляет provenance исходников и версии, digest дистрибутива, лицензии, SBOM с digest компонентов и утверждение точного runtime lock. Проверить комплект до активации, сохранить совместимость предыдущего утверждённого профиля. `EvidenceUnavailable`.

<a id="v3"></a>
## V3 · Независимое решение

Входы — V1, V2, A2, U3, применимая P2 и независимые G5 по точным реализациям на одинаковых входах, target, toolchain и constraints. Владелец квалификации хранит отдельные correctness и physical verdict. Structural и estimated metrics отделены от measured. До отдельного решения результат остаётся `CandidateOnly`.

Studio сохраняет `CandidateOnly` и `EvidenceUnavailable` в pinned comparison. Независимые correctness и physical verdict ожидают G5 и входов защищённого U3/P2.

Свежий handoff сохраняет verdict `Blocked`. Core `RamEvidenceImport.OpenBound*` и `RamTargetComparison.Rank` связывают candidate, BIR, target, tool и measurement context. Studio `SavedRamVariants.RevalidateAsync` сверяет pinned comparison при reopen, `RamCatalogPage` отображает `CandidateOnly` и `EvidenceUnavailable`. Core/Studio ожидают приёмку exact replay на исходных pins с отменой и reopen. Владелец EDA предоставляет утверждённые provenance/version, digest дистрибутива, лицензии, SBOM и runtime lock с collateral. Для G5 независимые владельцы предоставляют correctness и physical verdict с evidence digests для точных реализаций на одинаковых входах, target, toolchain и constraints. До получения этих входов, A2, защищённого U3 и применимой P2 подключение verdict остаётся открытым.
