# Перенос артефактов Desktop · 2026-12-25

По запросу владельца 12 объектов перенесены с сохранением имён и содержимого. Исторические команды и pins в evidence остаются записями исходного запуска; абсолютные пути в них могут больше не открываться. Для доступа к перенесённым файлам замени старый префикс указанным ниже. Перенос сам по себе не подтверждает работоспособность сохранённых runtime-конфигураций или абсолютных ссылок внутри артефактов.

| Было в `C:\Users\Yuriy\Desktop\` | Стало |
|---|---|
| `CW-Roslyn-a8dd2301` | [TempEnv/CW-Roslyn-a8dd2301](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-Roslyn-a8dd2301>) |
| `CW-G3-candidate-7b6afcd` | [TempEnv/CW-G3-candidate-7b6afcd](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-G3-candidate-7b6afcd>) |
| `CW-S2` | [TempEnv/CW-S2](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-S2>) |
| `CW-HC-callbacks-v2` | [TempEnv/CW-HC-callbacks-v2](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-HC-callbacks-v2>) |
| `CW-Local8080` | [samples/Actual8080/CW-Local8080](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/Actual8080/CW-Local8080>) |
| `CW-E2` | [TempEnv/CW-E2](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-E2>) |
| `Actual8080 Studio` | [samples/Actual8080/Actual8080 Studio](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/Actual8080/Actual8080 Studio>) |
| `CircuitWeave-HB-Core-87d4a39` | [TempEnv/CircuitWeave-HB-Core-87d4a39](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CircuitWeave-HB-Core-87d4a39>) |
| `CW-HC-callbacks-v2-release` | [TempEnv/CW-HC-callbacks-v2-release](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-HC-callbacks-v2-release>) |
| `CW-HC-job-v2-52d98c3` | [TempEnv/CW-HC-job-v2-52d98c3](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-HC-job-v2-52d98c3>) |
| `CW-HC-callbacks-v2-9d79fd6` | [TempEnv/CW-HC-callbacks-v2-9d79fd6](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/CW-HC-callbacks-v2-9d79fd6>) |
| `HybridCPU-ScalarDispatch72.cwproject` | [TempEnv/HybridCPU-ScalarDispatch72.cwproject](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/HybridCPU-ScalarDispatch72.cwproject>) |

Смешанный `CW-S2` перенесён целиком, чтобы сохранить структуру и относительные связи. Git worktree `CircuitWeave-HB-Core-87d4a39` перенесён командой `git worktree move`; регистрация указывает новый путь, HEAD сохранён `621d36dc8857811cdc0759e773522a72436475fd`. Проверено отсутствие каждого исходного объекта и наличие соответствующего целевого. Новые рабочие артефакты запрещено хранить непосредственно в корне Desktop согласно `Desktop/AGENTS.md` и Studio `AGENTS.md`.
