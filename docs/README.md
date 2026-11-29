# Документация CircuitWeave

- [Current status and blockers](current/STATUS.md)
- [Bridge compatibility](current/COMPATIBILITY.md)
- [Document inventory](current/INVENTORY.md)

Исходники, вычисленный проект и результаты текущих проверок имеют приоритет над документами. Датированные отчёты в `implementation/` и документы в дорожных картах фиксируют состояние на момент создания; не считайте их текущим подтверждением реализации или CI.

- [Архитектура и протокол Studio](architecture/Studio_Interchange.md)
- [Дорожные карты](roadmap/README.md)
- [Состояние интеграции Processor и открытые диагностики](implementation/hybridcpu-processor-traceability-coverage.json)
- [История и свидетельства интеграции Processor](implementation/P16_Processor_Traceability_20261114.md)
- [Актуальный промпт интеграции Processor](HYBRIDCPU_INTEGRATION_PROMPT.md)

Для повторения проверок перепроверяйте команды по исходному CLI, пути артефактов, версии инструментов, HEAD и фактические байты входов. SHA подтверждает целостность файлов, а не эквивалентность оборудования.

- [План модернизации по внешним анализам](roadmap/circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md) — предложения, приоритеты и критерии приёмки.

Крупные журналы и доказательства могут храниться вне Git: отсутствие файла в репозитории означает лишь невозможность проверить его здесь, а не отсутствие запуска. Для подтверждения нужны доступ к артефакту, его digest, область проверки и provenance.
