# External tool provenance and licensing checklist

**Назначение:** задать обязательную матрицу для будущих интеграций, без предположения, что перечисленные библиотеки свободно встраиваются или распространяются.

Сохранить для каждого выбранного tool/IP: upstream URL и version/commit, исполняемые байты SHA-256, зависимости/SBOM, SPDX и NOTICE, разрешение на redistributable binary/plugin/HDL source, output format version, target OS, native ABI, external data/telemetry policy, unsupported targets, proof assumptions, запрет произвольных workspace scripts.

**Не переносить без проверки:** Python workflows Edalize, web viewers/Flutter assets, IP под copyleft hardware лицензиями, proprietary FPGA vendor flows. Отдельно зафиксировать, распространяется ли сам инструмент внутри приложения или вызывается установленная пользователем копия.
