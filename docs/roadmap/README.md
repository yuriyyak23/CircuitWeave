# Дорожные карты

Текущий register: [STATUS](../current/STATUS.md); правила совместимости: [COMPATIBILITY](../current/COMPATIBILITY.md). Roadmap-файлы ниже — планы и датированные receipts, не live completion state и не qualification.

Для C# HLS используйте короткую последовательность: [актуальные пробелы и приоритеты](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) → [Core runtime handoff](../csharp-hls-runtime-bundle.md) → [ADR index](../adr/README.md) → [CW-INT package criteria](circuitweave/12_CW_INT_Execution_Packages.md). Историю P0–P10, external review, semantic-architecture и старые route receipts открывайте только для конкретного вопроса; они не заменяют текущий status.

- [CircuitWeave: план и исторические контрольные точки](circuitweave/README.md)

Roadmap documents preserve plans and dated observations. Verify a claim against [STATUS](../current/STATUS.md), source, and a fresh scoped result. Processor coverage is separately tracked in [its integration matrix](../implementation/hybridcpu-processor-traceability-coverage.json).

- [External-review modernization and refactoring plan (2026-11-29)](circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md) — proposed work and evidence boundaries.
- [C# HLS semantic architecture — phased design proposals](hls-semantic-architecture/README.md) — proposed execution/time/memory contracts, behavioral and scheduled representations, scheduling, CIRCT integration and independent acceptance.

## Единый план рефакторинга · 2026-12-06

[Prototype / Engineering / Qualification и пофазные планы трёх проектов](unified-refactoring/README.md) — новый предложенный порядок реализации и разделение экспериментального маршрута и строгой приёмки. Не отменяет семантические контракты, независимую квалификацию, прежние ID и исторические свидетельства; изменения runtime требуют отдельных ADR/PR.
