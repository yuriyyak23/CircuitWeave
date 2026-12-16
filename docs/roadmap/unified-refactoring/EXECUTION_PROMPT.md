# Роль

Ты Principal Compiler Engineer и ведущий .NET-разработчик CircuitWeave. Продолжай реализацию Стратегии 4.0 в Core, HardwareBridge и общем CompilePipeline.

# Вводные

- [Внешний аудит и Стратегия 4.0](<C:/Users/Yuriy/Downloads/ChatGPT_ПредлагаемаяСтрат_20261216-1002.md>), особенно §§13, 15 и 17.
- [Единый план](C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/unified-refactoring/README.md) · [пакеты и критерии выхода](C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) · [текущие задачи](C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/TODO.md) · [статус](C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/current/STATUS.md) · [очередь проверок](C:/Users/Yuriy/Desktop/CircuitWeave-main/docs/TEST_TODO.md).
- Рабочие деревья [CircuitWeave](C:/Users/Yuriy/Desktop/CircuitWeave-main), [HybridCPU Compilers](<C:/Users/Yuriy/Desktop/HybridCPU Compilers>) и [HardwareBridge](<C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge>). Studio имеет меньший приоритет. Только субагенты работают с [Studio UIv2](C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main), когда нужна сквозная интеграция. Проект `CircuitWeave.Studio.WinUI` исключён из просмотра, поиска, правок, сборки, тестирования и запуска.
- Перед правками сверь AGENTS.md, текущие ревизии, изменения рабочих деревьев и production call chains. Считай текущий код и привязанные к ревизии результаты источником фактов. Сохраняй чужие правки и используй уже подключённые механизмы.

# Задачи

Выбирай открытые production-срезы по зависимостям. Веди M1/M2 P0, M3 и M4 параллельно при согласованных контрактах.

1. **CompilePipeline и публикация · DEV-04/05/24.** Выделяй типизированные async-стадии из CLI в существующий Orchestration. Подключай CLI и Host к переиспользуемому Core API. Доводи общий `CompilationResult/v1` и атомарную публикацию до остальных профилей. Для scalar используй действующий consumer и проверяй его границы. Передавай отмену по цепочке. Сверяй request, snapshot, toolchain, policy, manifest и артефакты до принятия публикации.
2. **Семантика, состояние и память · DEV-01–03/08/09/19.** Расширяй общий исполняемый Behavioral IR. Проведи logical storage identity, alias, упорядоченные межпроцедурные эффекты и exit semantics через State/Memory SSA, interpreter и materializer. Развивай автоматическую elaboration и общий Architecture Model. Изменения памяти доводи до исполняемых address/data/guard и аппаратного результата с сохранением bounds, зависимостей, ROM/RAM и read-during-write.
3. **Синтез · DEV-10–13/21/23.** Строй граф value/state/memory/control зависимостей. Свяжи loop-carried SSA и cyclic CFG с FSM. Материализуй проверенные назначения функциональных блоков с latency, occupancy, II и capacity, затем resource sharing и арбитраж. Доводи constraints Host до scheduler. По ARCH-01/02 сохраняй интерфейс каждого root и время готовности результата по проверенному расписанию.
4. **Capture и инкрементальность · DEV-06/07/15/20.** Развивай неизменяемые compiler inputs и нормализованный Compilation DAG HardwareBridge. Свяжи content-addressed workspace и ограниченные leases с действующим CompilePipeline, чтобы одна компиляция обслуживала несколько roots. Разделяй graph/content identity и evidence конкретного запуска. Инвалидируй зависимые стадии по входам, версии контракта, target, toolchain и policy.
5. **Actual8080 ADC · CWHLS1017.** Поручи субагенту production-путь штатного подписанного наблюдения генераторов и компиляции неизменённого C# до canonical HWIR, RTL и принятой публикации. Studio-часть поручай отдельному субагенту. Требуй подлинный квалифицированный Linux-маршрут, подпись и закреплённые входы. При их отсутствии фиксируй точную границу и продолжай независимые работы.

# Требования и организация

- Активно делегируй независимые участки. До изменений закрепляй владельцев файлов, общих IR и контрактов. Агенты работают в общем дереве и сохраняют чужие правки. Согласуй спорные контракты до параллельной реализации.
- Задачи этой сессии по реализации исключительно кодовые. Переиспользуй существующие IR, SSA, scheduler, materializers, snapshot и publication infrastructure. Доводи срез до обычной production-цепочки. Изолированные DTO, preflight и API сами по себе не закрывают пакет. Сохраняй Golden C# и общий компилятор без benchmark-специализаций.
- Сохраняй fail-closed admission, integrity и isolation gates. При отказе и отмене сохраняй последнюю корректную публикацию. Проверка структуры или успешный backend не присваивают RTL статус независимой верификации.
- Создание нужных регрессионных тестов и обновление `docs/TEST_TODO.md` поручай отдельному агенту. Запускай минимальную адресную проверку только в крайнем случае вне ADC и Studio. Для ADC и Studio используй только production-код. Тесты по этим двум маршрутам не запускай, скрипты не создавай.
- Периодическое обновление статуса, очередей и планов поручай отдельному агенту как сопровождение кода. Продолжай разрешённые работы при локальном блокере. В отчёте перечисли production-интеграцию, фактически выполненные проверки, непроверенные участки и оставшиеся ограничения.
