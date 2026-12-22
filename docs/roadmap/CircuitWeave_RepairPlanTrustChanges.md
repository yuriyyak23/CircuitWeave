

# Рекомендации по упрощению RepairPlan и выделению строгой квалификации в отдельную фазу

Основная идея заключается в разделении двух задач\:

1. Создание полноценной инженерной HLS-платформы, способной преобразовывать C\# в различные аппаратные реализации, сохранять результаты, повторно использовать BIR и выполнять физическое проектирование.
2. Создание дополнительной инфраструктуры строгой доказательной квалификации, предназначенной для промышленного применения, независимой проверки и защищённых вычислений.

Сейчас эти задачи чрезмерно связаны между собой. Отсутствие сертификата, подписанного deployment или независимого наблюдателя блокирует использование механизмов, которые функционально могут работать без них.

Предлагаю сохранить существующую архитектуру, но изменить обязательность отдельных проверок, выделив строгую доказательную квалификацию в **Post-RepairPlan Qualification Phase**\.

---

# 1. Оценка предложенных решений

Экспертная оценка архитектурной целесообразности, не процент реализации.

Единственная принципиальная оговорка: **опциональными должны стать расширенные доказательства и специальные механизмы доверия, но не проверки корректности компиляции.**

Например, отсутствие mTLS не должно препятствовать генерации SystemVerilog. Однако обнаруженное нарушение зависимостей при scheduling должно препятствовать принятию некорректной аппаратной реализации независимо от режима.

# 2. Предлагаемая целевая архитектура

Один компилятор, одна семантика, один CompilePipeline. Расширенная квалификация подключается как дополнительная политика.

В этой архитектуре строгая квалификация становится дополнительной возможностью платформы, а не обязательной инфраструктурной зависимостью каждого запуска.

Это особенно важно для будущего использования CircuitWeave через Compiler SDK, CLI, сторонние IDE и автоматизированные системы сборки.

---

# 3. Разделение обязательных и опциональных проверок

## 3.1. Проверки, которые нельзя отключать

| Проверка | Обязательность |
|--------|--------|
| Корректность семантики C\# | Всегда |
| Корректность CFG/SSA/BIR | Всегда |
| Типы, разрядность и арифметика | Всегда |
| Memory dependencies и alias constraints | Всегда |
| Scheduling legality | Всегда |
| Resource allocation legality | Всегда |
| Корректность аппаратных интерфейсов | Всегда |
| Целостность артефактов | Всегда |
| BIR и snapshot identity | Всегда |
| Совместимость повторно используемых артефактов | Всегда |
| Корректность cancellation и lifecycle | Всегда |
| Защита от повреждения workspace | Всегда |
| Проверка актуальности публикации | Всегда |
| Запрет ложного статуса Qualification | Всегда |

Эти проверки являются частью корректной работы компилятора, а не дополнительной квалификации.

## 3.2. Проверки, которые можно сделать опциональными

| Механизм | Обычная разработка | Строгая квалификация |
|--------|--------|--------|
| mTLS | Не требуется | По профилю |
| CA | Не требуется | По профилю |
| Client/server certificates | Не требуется | При mTLS |
| Certificate pins | Не требуется | При соответствующей политике |
| Подписанный deployment manifest | Не требуется | По профилю |
| Подписанный controller plan | Не требуется | По профилю |
| Внешняя authority | Не требуется | По профилю |
| Независимые runtime pins | Не требуется | По профилю |
| Независимый observer | Не требуется | По профилю |
| Расширенный ETW witness | Не требуется | По профилю |
| Подписанные execution receipts | Не требуется | По профилю |
| Независимая EDA provenance | Не требуется | По профилю |
| Независимый sequential intent | Не требуется для функционального теста | По профилю |
| SBOM и лицензии | По требованиям поставки | По профилю |

При этом базовые сведения о происхождении результата — версии инструментов, входные хеши, конфигурация и фактические параметры компиляции — желательно собирать всегда. Это полезно даже без криптографического подписания.

**Опциональность доказательства не должна означать опциональность фактических данных о выполненной операции.**

---

# 4. Новая модель режимов работы CircuitWeave

Я рекомендую сохранить три существующих режима\:

- Prototype.
- Engineering.
- Qualification.

Но отделить режим работы компилятора от профиля доказательной квалификации.

Это две разные характеристики запуска.

## 4.1. Run Mode и Evidence Profile

**Run Mode**

Что делает компилятор и какие инженерные требования применяются.

---

Prototype

Engineering

Qualification

**Evidence Profile**

Какие дополнительные доказательства собираются и проверяются.

---

Standard

Extended Local

Strict Independent

Две независимые характеристики с явно определёнными правилами совместимости.

### Предлагаемая матрица

| Возможность | Prototype | Engineering | Qualification |
|--------|--------|--------|--------|
| Стандартный Roslyn | Да | Да | Да |
| HardwareBridge | Да | Да | Да |
| Единый BIR | Да | Да | Да |
| Architecture Engine | Да | Да | Да |
| Все поддерживаемые execution models | Да | Да | Да |
| WSL | Да | Да | Да |
| Local authority | Да | Да | Да |
| Persistent workspace | Да | Да | Да |
| Resume / Reopen | Да | Да | Да |
| DSE | Да | Да | Да |
| OpenROAD | Да | Да | Да |
| Функциональная верификация | Да | Да | Да |
| Расширенные доказательства | Опция | Опция | По профилю |
| mTLS | Нет | Опция | Опция профиля |
| Независимая authority | Нет | Опция | По профилю |
| Независимый verdict | Нет | Нет | При наличии evidence |

Режим Qualification без независимых доказательств может выполнять квалификационные тесты, но не должен автоматически присваивать результату статус независимо квалифицированного.

Например\:

| Результат | Статус |
|--------|--------|
| Компиляция успешно завершена | CompilationSucceeded |
| Инженерные тесты пройдены | EngineeringVerified |
| Квалификационные тесты пройдены локально | QualificationTestsPassed |
| Независимые доказательства отсутствуют | IndependentEvidenceUnavailable |
| Независимая приёмка завершена | IndependentlyQualified |

Названия предлагаемые. При реализации необходимо максимально использовать существующие типизированные контракты.

## 4.2. Принцип отсутствия глобальной блокировки

```svg
<svg viewBox="0 0 340 240" width="100%" xmlns="http://www.w3.org/2000/svg"><rect x="55" y="5" width="230" height="35" rx="5" stroke="#2563eb" fill="#2563eb12" /><text x="170" y="27" text-anchor="middle" font-size="12" fill="currentColor">Compilation succeeded</text><path d="M170 40 V60 H83 V80 M170 60 H257 V80" stroke="currentColor" fill="none" /><rect x="5" y="80" width="155" height="55" rx="6" stroke="#16a34a" fill="#16a34a10" /><text x="82" y="101" text-anchor="middle" font-size="11" font-weight="bold" fill="currentColor">Engineering result</text><text x="82" y="118" text-anchor="middle" font-size="10" fill="currentColor">Доступен пользователю</text><rect x="180" y="80" width="155" height="55" rx="6" stroke="#d97706" fill="#d9770610" /><text x="257" y="101" text-anchor="middle" font-size="11" font-weight="bold" fill="currentColor">Strict evidence</text><text x="257" y="118" text-anchor="middle" font-size="10" fill="currentColor">Дополнительная проверка</text><path d="M257 135 V156 H210 V170 M257 156 H300 V170" stroke="currentColor" fill="none" /><rect x="166" y="170" width="87" height="45" rx="5" stroke="#16a34a" fill="#16a34a10" /><text x="209" y="188" text-anchor="middle" font-size="10" fill="currentColor">Passed</text><text x="209" y="202" text-anchor="middle" font-size="9" fill="currentColor">Qualified</text><rect x="260" y="170" width="75" height="45" rx="5" stroke="#64748b" fill="#64748b10" /><text x="297" y="188" text-anchor="middle" font-size="10" fill="currentColor">Missing</text><text x="297" y="202" text-anchor="middle" font-size="9" fill="currentColor">Unqualified</text></svg>
```

Отсутствие расширенных доказательств не уничтожает корректный инженерный результат.

Если строгая проверка была явно запрошена, но не может быть выполнена, система должна сообщить об этом. Она не должна незаметно переключаться на менее строгий профиль.

При этом корректные BIR, HWIR, RTL и результаты симуляции должны сохраняться в workspace с соответствующим статусом доверия.

---

# 5. Рекомендации для CircuitWeave Core

## 5.1. Разделить Run Policy и Evidence Policy

**Приоритет: P0.**

Существующая система Run Policy должна отвечать за параметры и условия выполнения компиляции.

Расширенная Evidence Policy должна отвечать за дополнительные требования к доказательствам.

Концептуально\:

```csharp
public enum EvidenceProfile
{
    Standard,
    ExtendedLocal,
    StrictIndependent
}
```

```csharp
public sealed record EvidencePolicy(
    EvidenceProfile Profile,
    bool RequireSignedDeployment,
    bool RequireSignedControllerPlan,
    bool RequireMutualTls,
    bool RequireIndependentObserver,
    bool RequireIndependentToolchainPins,
    bool RequireExtendedExecutionWitness);
```

Это иллюстрация контракта, а не требование создать именно такие классы. Если аналогичные типы уже существуют, их следует расширить, избегая дублирования.

Важно, чтобы комбинации параметров проверялись политикой. Например, профиль, заявляющий независимую квалификацию, не может разрешать producer самостоятельно подписывать все собственные доказательства.

## 5.2. Ввести локальную authority

**Приоритет: P0.**

Для обычного запуска предлагается использовать локальный механизм полномочий, который создаётся и контролируется Compiler Host.

```svg
<svg viewBox="0 0 340 255" width="100%" xmlns="http://www.w3.org/2000/svg"><rect x="20" y="5" width="300" height="35" rx="5" stroke="#2563eb" fill="#2563eb10" /><text x="170" y="27" text-anchor="middle" font-size="12" fill="currentColor">Studio / CLI / SDK request</text><path d="M170 40 V57" stroke="currentColor" /><rect x="20" y="59" width="300" height="50" rx="5" stroke="#2563eb" fill="#2563eb10" /><text x="170" y="79" text-anchor="middle" font-size="13" font-weight="bold" fill="currentColor">Compiler Host</text><text x="170" y="95" text-anchor="middle" font-size="10" fill="currentColor">Local authority · invocation lease</text><path d="M170 109 V126" stroke="currentColor" /><rect x="20" y="128" width="300" height="50" rx="5" stroke="#16a34a" fill="#16a34a10" /><text x="170" y="148" text-anchor="middle" font-size="12" fill="currentColor">CompilePipeline / WSL</text><text x="170" y="164" text-anchor="middle" font-size="10" fill="currentColor">Controlled execution</text><path d="M170 178 V195" stroke="currentColor" /><rect x="20" y="197" width="300" height="48" rx="5" stroke="#16a34a" fill="#16a34a10" /><text x="170" y="216" text-anchor="middle" font-size="12" fill="currentColor">Local execution receipt</text><text x="170" y="232" text-anchor="middle" font-size="10" fill="currentColor">Request · input · result · outcome</text></svg>
```

Локальная authority должна обеспечивать\:

| Механизм | Назначение |
|--------|--------|
| Invocation ID | Идентификация конкретного запуска |
| Request identity | Привязка к запросу компиляции |
| Local lease | Управление временем жизни операции |
| Process lifecycle | Запуск, отмена и завершение |
| Runtime identity | Фиксация использованных инструментов |
| Result binding | Привязка результата к запросу |
| Publication authority | Право опубликовать результат |
| Cancellation revocation | Отзыв полномочий после отмены |

Для этого не требуется внешний сервер, CA или обязательный mTLS.

Однако такая authority должна явно иметь локальный уровень доверия. Она не должна выдавать свидетельства от имени независимого квалификатора.

## 5.3. Сохранить существующий защищённый G3-маршрут

**Приоритет: P1 для архитектурного разделения, Post-RepairPlan для полной активации.**

Уже разработанные механизмы не следует удалять\:

| Компонент | Решение |
|--------|--------|
| Linux supervisor candidate | Сохранить |
| pidfd verification | Сохранить |
| Unix peer verification | Сохранить |
| Challenge protocol | Сохранить |
| ParentInvocationLease | Сохранить |
| TLS receiver/writer | Сохранить |
| Certificate validation | Сохранить |
| Independent pins | Сохранить |
| Signed execution receipts | Сохранить |
| Approved deployment validation | Сохранить |

Но необходимо разделить обычный execution lifecycle и его усиленную аттестацию.

Например, supervisor может использоваться для нормального управления дочерними процессами без mTLS. Расширенное доказательство идентичности конечного producer подключается отдельным профилем.

## 5.4. Пересмотреть `AppliedRunAuthorityUnavailable`

**Приоритет: P0.**

В текущей ситуации этот результат блокирует explicit applied modes при отсутствии защищённой authority.

Предлагаемое поведение\:

| Сценарий | Результат |
|--------|--------|
| Standard + Local authority | Разрешить запуск |
| ExtendedLocal + доступная authority | Разрешить запуск |
| Strict + все требования выполнены | Разрешить защищённый запуск |
| Strict + нет сертификатов | Отказать в строгом запуске |
| Strict + отсутствует observer | Отказать в соответствующей квалификации |
| Любой режим + нарушена семантика | Отказать в принятии некорректного результата |
| Любой режим + отменён lease | Запретить последующую публикацию |

Таким образом, `AppliedRunAuthorityUnavailable` сохраняет смысл, но относится только к той authority, которая действительно требуется выбранной политикой.

Отсутствие mTLS не должно означать отсутствие любой возможной applied-run authority.

## 5.5. Разделить функциональный результат и evidence

**Приоритет: P0.**

Предлагаемая логическая структура результата\:

```text
CompilationResult
    CompilationIdentity
    SemanticIdentity
    BirIdentity
    ArchitectureIdentity
    Artifacts
    FunctionalOutcome
    ExecutionReceipt
    VerificationResults
    EvidenceAssessment
    QualificationAssessment
```

Функциональный результат может быть успешным, а квалификационный — незавершённым.

Например\:

```text
FunctionalOutcome: Succeeded
VerificationOutcome: Passed
EvidenceProfile: Standard
EvidenceStatus: Local
QualificationStatus: NotRequested
```

Или\:

```text
FunctionalOutcome: Succeeded
VerificationOutcome: Passed
EvidenceProfile: StrictIndependent
EvidenceStatus: Incomplete
QualificationStatus: Blocked
Reason: IndependentObserverUnavailable
```

Это позволит Studio показывать реальное состояние проекта вместо одного глобального `Blocked`\.

## 5.6. Не включать квалификацию в семантическую identity

Это критически важное архитектурное требование.

Если пользователь включил mTLS или добавил сертификат, не должно происходить автоматического пересоздания BIR.

| Изменение | Что инвалидируется |
|--------|--------|

При этом нельзя просто присвоить ранее полученному BIR статус защищённого исполнения задним числом.

Если квалификационный профиль требует доказательства, которое можно получить только во время выполнения, соответствующую стадию необходимо выполнить повторно под нужной политикой.

Это не требует изменения семантической identity, но требует нового execution record.

## 5.7. Снять искусственные блокировки A3, V1 и V2

Core должен разрешать функциональную работу с аппаратными каналами, вариантами и EDA без обязательной внешней authority.

| Механизм | Обязательная часть | Опциональная часть |
|--------|--------|--------|
| A3 | Channel semantics и protocol correctness | Независимо подписанный intent |
| V1 | Архив, identity, replay, lineage | Независимо утверждённые runtime pins |
| V2 | Реальный EDA runtime и collateral | Подписанный supplier package |
| V3 | Функциональные результаты проверки | Независимый qualification verdict |

Для A3 всё равно требуется спецификация ожидаемого поведения канала. Опциональной становится независимая подпись под этой спецификацией, а не сама спецификация.

Для V2 необходимо фиксировать фактические версии OpenROAD, Yosys, PDK и constraints. Опциональным становится их предварительное независимое утверждение.

---

# 6. Рекомендации для HardwareBridge

## 6.1. Отказаться от модифицированного Roslyn

**Поддерживаю это решение.**

Для основной архитектуры CircuitWeave следует использовать стандартный Roslyn, поставляемый Microsoft, через публичные API и штатные механизмы MSBuild/.NET SDK.

Модификация Roslyn создаёт значительную долгосрочную нагрузку.

Экспертное сравнение вариантов, шкала 0–10. Чем выше, тем лучше.

Стандартный Roslyn

Модифицированный Roslyn HC

Причины отказа от собственного форка\:

- Необходимость сопровождения изменений Microsoft Roslyn.
- Сложность обновления .NET SDK.
- Риск несовместимости с source generators и analyzers.
- Зависимость от внутренних API.
- Необходимость поддерживать собственный процесс сборки компилятора.
- Постоянное повторное утверждение новых бинарных поставок.
- Отвлечение ресурсов от основной HLS-архитектуры.

CircuitWeave не должен превращаться в проект по сопровождению собственного C\# компилятора.

Его технологическая ценность находится на уровне семантического анализа, BIR, автоматического синтеза микроархитектур и аппаратной реализации.

## 6.2. Чем заменить Roslyn HC

HardwareBridge должен использовать штатные возможности\:

| Технология | Назначение |
|--------|--------|
| MSBuild ProjectGraph | Граф проектов |
| MSBuild evaluation | Фактические свойства и imports |
| MSBuild binary log | Диагностика сборки |
| Roslyn Compilation | Компиляционный контекст |
| SemanticModel | Семантический анализ |
| IOperation | Семантическое представление операций |
| ControlFlowGraph | Анализ управления |
| GeneratorDriver | Получение результатов source generators |
| MetadataReference | Идентификация reference assemblies |
| SHA-256 | Идентификация входов и артефактов |
| Content-addressed storage | Хранение неизменяемых данных |

При этом необходимо удостовериться, что захваченный compilation context соответствует фактически используемой семантической модели. Простого чтения `.csproj` недостаточно.

## 6.3. Что теряется при отказе от Roslyn HC

Это решение имеет и ограничения.

| Возможность | Standard Roslyn |
|--------|--------|
| Получение семантической модели | Доступно |
| Получение syntax trees | Доступно |
| Получение generated sources | Доступно при корректной интеграции |
| Идентификация metadata references | Доступно |
| Получение compiler options | Доступно |
| Независимое доказательство каждого прочитанного байта | Не предоставляется автоматически |
| Полный внутренний execution witness | Ограничено |
| Наблюдение всех внутренних событий компилятора | Ограничено |

Следовательно, H3 необходимо пересмотреть нормативно.

Нельзя одновременно отказаться от модификации Roslyn и продолжать требовать от стандартного Roslyn идентичный HC-specific witness, если публичные API и внешнее наблюдение не позволяют его получить.

Предлагаю\:

**H3 Functional\:** стандартный Roslyn, точный compilation snapshot, контролируемые входы и воспроизводимый semantic capture.

**H3 Extended\:** дополнительное внешнее наблюдение за выполнением MSBuild/Roslyn.

**H3 Strict\:** независимые доказательства в пределах возможностей стандартного компилятора и доверенного окружения.

Если конкретное доказательство невозможно получить без инструментирования Roslyn, оно должно иметь статус `EvidenceUnsupported`, а не бесконечно блокировать весь HardwareBridge.

## 6.4. Deployment manifest сделать необязательным для локального запуска

Следует различать\:

| Артефакт | Назначение |
|--------|--------|
| Runtime inventory | Фактический состав инструментов |
| Runtime fingerprint | Identity используемого runtime |
| Runtime lock | Зафиксированная конфигурация |
| Approved deployment | Утверждённая конфигурация |
| Signed deployment | Криптографически утверждённая конфигурация |

Runtime inventory и fingerprint полезны всегда.

Approved и signed deployment должны быть дополнительными требованиями выбранного профиля.

При изменении DLL HardwareBridge должен\:

- Обнаружить изменение identity.
- Инвалидировать несовместимые результаты.
- Создать новый runtime fingerprint.
- Разрешить обычную инженерную компиляцию с новой конфигурацией.
- Запретить строгую квалификацию, если новая конфигурация не утверждена.

Это устраняет проблему постоянного pin drift при активной разработке, не ослабляя проверку совместимости кэша.

## 6.5. Сохранить функциональные задачи HardwareBridge в RepairPlan

Нельзя переносить в Post-RepairPlan следующие работы\:

| Задача | Причина |
|--------|--------|
| Выбор проекта из `.sln` | Основная функциональность |
| Выбор TFM/configuration | Семантическая корректность |
| MSBuild imports | Влияют на compilation context |
| Reference assemblies | Влияют на типы и семантику |
| Source generators | Могут изменять программу |
| Project closure | Необходим для компиляции |
| Snapshot identity | Необходим для reuse |
| Workspace persistence | Основная Architecture 4.0 |
| Leases и pins хранения | Защита используемых артефактов от GC |
| Crash recovery | Надёжность workspace |
| Concurrency | Корректность параллельной работы |
| Cache invalidation | Семантическая корректность |
| Resource limits | Эксплуатационная безопасность |

Здесь особенно важно не перепутать **storage pins**, удерживающие артефакты от удаления, и **security pins**, закрепляющие доверенную identity.

Первые остаются обязательной частью workspace. Вторые могут зависеть от профиля квалификации.

---

# 7. Рекомендации для CircuitWeave Studio UIv2

Ваше предложение вынести настройки в отдельную вкладку Settings полностью поддерживаю.

Не следует перегружать восемь основных инженерных стадий настройками сертификатов, CA, deployment signatures и независимых наблюдателей.

Пользователь HLS-системы должен прежде всего работать с C\# программой, аппаратной архитектурой, оптимизацией, RTL, симуляцией и верификацией.

## 7.1. Новая вкладка Settings → Qualification &amp; Trust

Предлагаемое название\:

**Qualification &amp; Trust**

Альтернативное: Advanced Qualification.

Вкладка должна объединять все расширенные параметры доказательной квалификации.

Ниже — интерактивный концептуальный макет интерфейса.

## CircuitWeave Studio — Settings

---

---

Интерактивный концепт UIv2. Не подключён к реальному CircuitWeave и не изменяет настройки компьютера.

## 7.2. Настройки по умолчанию

Для новой установки CircuitWeave Studio\:

| Настройка | Значение |
|--------|--------|
| Run Mode | Engineering либо существующий штатный режим |
| Evidence Profile | Standard |
| Strict Qualification | Disabled |
| Execution authority | Local |
| WSL | Existing configuration |
| mTLS | Disabled |
| CA | Not required |
| Independent observer | Disabled |
| Signed deployment | Not required |
| Runtime identity | Enabled |
| Artifact integrity | Enabled |
| Semantic validation | Enabled |

Пользователь должен иметь возможность установить Studio, настроить WSL и начать работать с поддерживаемым C\# проектом без предварительного выпуска сертификатов.

## 7.3. Структура вкладки Qualification &amp; Trust

| Раздел | Содержимое |
|--------|--------|
| Qualification Profile | Активация и выбор профиля |
| Execution Authority | Local / Independent |
| Certificates | CA, сертификаты, срок действия |
| Transport Security | mTLS, endpoint, protocol |
| Deployment | Approved manifest, signatures |
| Runtime Trust | Approved pins, toolchain identity |
| Execution Witness | Observer и расширенные receipts |
| Evidence Providers | Дополнительные источники доказательств |
| Diagnostics | Проверка готовности |
| Audit History | История проверок и результатов |

Настройка ключей должна выполняться через защищённые ссылки на хранилища сертификатов или ключей.

Закрытые ключи нельзя сохранять открытым текстом в обычном JSON-файле настроек Studio, проекте или workspace.

## 7.4. Разделить включение возможности и применение к запуску

Глобальный checkbox в Settings должен включать доступность строгого профиля, но не обязательно применять его ко всем последующим компиляциям.

В окне проекта пользователь может выбирать\:

**Compile project**

Actual8080.csproj · концептуальный макет

---

Run mode

Prototype

Engineering

Qualification

Evidence profile

Standard — local execution

Extended local evidence

Strict independent qualification

---

Иллюстрация выбора политики отдельного запуска.

Это предотвращает ситуацию, когда пользователь один раз настроил сертификаты, а затем любой эксперимент с ALU или FIFO требует независимой authority.

## 7.5. UIv2 должен отображать несколько независимых статусов

Сейчас единый статус готовности может скрывать успешную компиляцию при незавершённой квалификации.

Предлагаю следующий вариант отображения результата.

**Compilation result**

Actual8080 · Engineering · Standard

---

---

Functional result

Succeeded

Execution authority

**Local**

Strict qualification

Not requested

Демонстрационный результат, не фактический запуск Actual8080.

Отсутствие строгой квалификации не должно отображаться красной ошибкой, если пользователь её не запрашивал.

Необходимо различать\:

| Статус | Отображение |
|--------|--------|
| NotRequested | Нейтральный |
| NotConfigured | Нейтральный в обычном режиме |
| EvidenceUnavailable | Предупреждение при запросе evidence |
| QualificationBlocked | Ошибка квалификационной операции |
| FunctionalFailed | Ошибка компиляции |
| Qualified | Подтверждённый результат в пределах профиля |

## 7.6. Сохранить восемь инженерных стадий UIv2

Никакой девятой обязательной стадии для сертификатов или governance создавать не нужно.

---

**Settings → Qualification &amp; Trust**

Отдельная сквозная настройка политики доказательств.

Результаты квалификации можно показывать в Verification и в общем отчёте о проекте. Но настройки доверия не должны превращаться в самостоятельную стадию компиляции.

## 7.7. Studio не должна самостоятельно определять квалификацию

Это важное архитектурное ограничение.

Checkbox в UIv2 — только способ сформировать запрос.

Он не должен самостоятельно\:

- Присваивать результату статус Qualified.
- Выдавать execution authority.
- Объявлять сертификат доверенным без проверки.
- Подменять фактически применённую политику запрошенной.
- Переводить CandidateOnly в Accepted.
- Снимать ограничения Core.

Решение должно приниматься Compiler Domain и соответствующими evidence providers. Studio отображает результат.

---

# 8. Перераспределение текущих блокеров RepairPlan

На основании предложенной политики блокеры необходимо разделить на функциональные и квалификационные составляющие.

| Блокер | Оставить в RepairPlan | Перенести в Post-RepairPlan |
|--------|--------|--------|
| G3 / X1 | WSL execution, lifecycle, local authority | mTLS, независимые pins, strict live evidence |
| H1 / G1 | Runtime identity и корректный deployment | Независимо подписанный deployment |
| H2 / G2 | Полный MSBuild capture | Независимо подписанный controller plan |
| H3 / G2 | Standard Roslyn capture | Расширенный внешний witness |
| P1 | Applied local run policy | Strict applied authority |
| P2 | Корректный результат и публикация | Независимые signed receipts |
| A3 | Каналы, протоколы, composition | Независимо утверждённый sequential intent |
| V1 | Архив, replay, lineage | Независимые runtime approvals |
| V2 | Реальный OpenROAD flow | Supplier qualification |
| V3 / G5 | Функциональная верификация | Независимый qualification verdict |
| COST1 | Сопоставимые инженерные измерения | Независимо утверждённый baseline |
| COST2 | Оптимизация по измерениям | Независимая приёмка серии |

Таким образом, большая часть блокеров перестаёт быть глобальными, но сохраняется как незавершённая работа расширенной квалификации.

## 8.1. Что произойдёт с блокерами после принятия спецификации

Функциональная составляющая

Расширенная квалификация

Ориентировочная экспертная декомпозиция характера задач, не измерение объёма кода или трудозатрат.

Особенно сильно изменится ситуация с G3, H1 и H3.

A3, V1, V2 и COST1/COST2 останутся существенными функциональными задачами. Их нельзя считать автоматически закрытыми только вследствие отмены обязательной независимой authority.

---

# 9. Предлагаемый Post-RepairPlan Qualification Phase

Предлагаю выделить отдельный каталог нормативных документов\:

```text
docs/roadmap/
    RepairPlan/
    PostRepairPlan/
        Qualification/
            README.md
            01_TRUST_MODEL.md
            02_DEPLOYMENT_AUTHORITY.md
            03_EXECUTION_ATTESTATION.md
            04_MTLS_TRANSPORT.md
            05_INDEPENDENT_EVIDENCE.md
            06_EDA_QUALIFICATION.md
            07_STUDIO_CONFIGURATION.md
            08_ACCEPTANCE.md
```

Структура условная, её следует согласовать с существующей организацией документации.

## 9.1. Состав Post-RepairPlan

| ID | Задача |
|--------|--------|
| PQ-01 | Формализация строгой модели угроз |
| PQ-02 | Независимая deployment authority |
| PQ-03 | Signed deployment manifest |
| PQ-04 | Signed controller plan |
| PQ-05 | CA provisioning |
| PQ-06 | Client/server certificate provisioning |
| PQ-07 | mTLS transport |
| PQ-08 | Strict Linux execution supervisor |
| PQ-09 | Независимое наблюдение живого процесса |
| PQ-10 | Extended MSBuild/Roslyn evidence без форка Roslyn |
| PQ-11 | Независимые runtime pins |
| PQ-12 | Подписанные execution receipts |
| PQ-13 | Независимый sequential intent |
| PQ-14 | EDA supplier qualification |
| PQ-15 | OpenROAD provenance qualification |
| PQ-16 | Independent physical evidence |
| PQ-17 | Независимый qualification verdict |
| PQ-18 | Certificate rotation и revocation |
| PQ-19 | Распределённый Execution Host |
| PQ-20 | Независимая сквозная приёмка |

Это не Architecture 5.0. Это дополнительная фаза развития инфраструктуры доверия в рамках Architecture 4.0.

---

# 10. Рекомендуемый пакет модернизации Core

| ID | Задача | Приоритет |
|--------|--------|--------|
| CW-RP-01 | Разделить Run Mode и Evidence Profile | P0 |
| CW-RP-02 | Поддержать локальную execution authority | P0 |
| CW-RP-03 | Подключить local applied-run route | P0 |
| CW-RP-04 | Устранить глобальную зависимость от mTLS | P0 |
| CW-RP-05 | Разделить functional и qualification outcomes | P0 |
| CW-RP-06 | Сохранить строгий G3 adapter | P0 |
| CW-RP-07 | Сделать strict evidence provider опциональным | P0 |
| CW-RP-08 | Проверять совместимость профилей | P0 |
| CW-RP-09 | Запретить скрытый downgrade политики | P0 |
| CW-RP-10 | Сохранить единый CompilePipeline | P0 |
| CW-RP-11 | Разделить semantic и evidence identities | P0 |
| CW-RP-12 | Обеспечить публикацию инженерных результатов | P0 |
| CW-RP-13 | Сохранить last-good publication | P0 |
| CW-RP-14 | Подключить A3 без внешней authority | P1 |
| CW-RP-15 | Подключить V1 production archive | P1 |
| CW-RP-16 | Разрешить локальный OpenROAD flow | P1 |
| CW-RP-17 | Разрешить инженерные COST baseline | P1 |
| CW-RP-18 | Обновить SDK contracts | P0 |
| CW-RP-19 | Обновить CLI policy arguments | P1 |
| CW-RP-20 | Обновить нормативные критерии RepairPlan | P0 |

# 11. Рекомендуемый пакет модернизации HardwareBridge

| ID | Задача | Приоритет |
|--------|--------|--------|
| HB-RP-01 | Утвердить стандартный Roslyn | P0 |
| HB-RP-02 | Удалить обязательную зависимость от HC | P0 |
| HB-RP-03 | Сохранить полный compilation context | P0 |
| HB-RP-04 | Проверить capture source generators | P0 |
| HB-RP-05 | Проверить metadata references | P0 |
| HB-RP-06 | Подключить local authority | P0 |
| HB-RP-07 | Разделить runtime inventory и approved deployment | P0 |
| HB-RP-08 | Разрешить unsigned local deployment | P0 |
| HB-RP-09 | Сохранить строгий deployment validator | P1 |
| HB-RP-10 | Сделать controller signatures опциональными | P0 |
| HB-RP-11 | Сохранить snapshot identity | P0 |
| HB-RP-12 | Сохранить content-addressed workspace | P0 |
| HB-RP-13 | Сохранить storage leases/pins | P0 |
| HB-RP-14 | Пересмотреть H3 acceptance | P0 |
| HB-RP-15 | Выполнить fresh Actual8080 capture | P0 |
| HB-RP-16 | Проверить повторяемость стандартного Roslyn | P1 |
| HB-RP-17 | Выделить внешний witness adapter | P1 |
| HB-RP-18 | Перенести независимое наблюдение в PQ | P1 |

Отдельно рекомендую не удалять существующий HC-код немедленно. Сначала необходимо исключить его из обязательного production path, проверить стандартный маршрут и только затем принять решение об архивировании экспериментальной реализации.

# 12. Рекомендуемый пакет модернизации UIv2

| ID | Задача | Приоритет |
|--------|--------|--------|
| UI-RP-01 | Добавить Qualification &amp; Trust Settings | P1 |
| UI-RP-02 | Добавить выбор Evidence Profile | P0 |
| UI-RP-03 | Добавить local authority configuration | P0 |
| UI-RP-04 | Сделать strict qualification опциональной | P0 |
| UI-RP-05 | Добавить настройки mTLS | P1 |
| UI-RP-06 | Добавить certificate management | P1 |
| UI-RP-07 | Добавить CA configuration | P1 |
| UI-RP-08 | Добавить deployment manifest selector | P1 |
| UI-RP-09 | Добавить independent observer settings | P2 |
| UI-RP-10 | Добавить runtime trust configuration | P1 |
| UI-RP-11 | Добавить проверку readiness | P1 |
| UI-RP-12 | Разделить functional и qualification status | P0 |
| UI-RP-13 | Показывать фактически applied policy | P0 |
| UI-RP-14 | Разрешить Engineering без сертификатов | P0 |
| UI-RP-15 | Разрешить workspace reopen без strict authority | P0 |
| UI-RP-16 | Разрешить локальный OpenROAD | P1 |
| UI-RP-17 | Разрешить отображение локальных DSE результатов | P1 |
| UI-RP-18 | Сохранить CandidateOnly semantics | P0 |
| UI-RP-19 | Добавить evidence details в Verification | P1 |
| UI-RP-20 | Обеспечить безопасное хранение credentials | P0 при подключении сертификатов |
| UI-RP-21 | Обновить cancellation и stale-result checks | P0 |
| UI-RP-22 | Добавить историю qualification attempts | P2 |
| UI-RP-23 | Обновить UIv2 smoke tests | P0 |
| UI-RP-24 | Проверить обратную совместимость workspace | P0 |

---

# 13. Последовательность выполнения модернизации

1. **Утверждение нормативного решения**
   
   Обновить RepairPlan и ADR. Разделить функциональные gates и расширенную квалификацию.
2. **Core Compiler Domain**
   
   Разделить Run Policy, Evidence Policy, functional outcome и qualification outcome.
3. **HardwareBridge**
   
   Стандартный Roslyn, локальная authority, точный snapshot без обязательных подписанных планов.
4. **Core Execution Host**
   
   Подключить обычный applied-run маршрут, сохранив строгий G3 как дополнительный provider.
5. **SDK и Integration**
   
   Передать запрошенный и фактически применённый профиль, а также раздельные статусы.
6. **Studio UIv2**
   
   Настройки Qualification &amp; Trust, выбор профиля, корректное отображение результатов.
7. **Функциональная приёмка**
   
   Actual8080, канальные проекты, variant replay, OpenROAD, workspace и COST.
8. **Завершение функционального RepairPlan**
   
   Закрыть только фактически выполненные и проверенные критерии.
9. **Post-RepairPlan Qualification**
   
   Завершать независимую authority, mTLS, сертификаты и расширенные доказательства.

# 14. Критерии приёмки новой спецификации

## Acceptance checklist

## /

[Копировать чек-лист]

---

# 15. Оценка архитектуры до и после принятия предложений

Ниже оценка именно архитектурных решений, а не текущего состояния реализации.

Текущий подход

Предлагаемый подход

Текущая архитектурная политика

# 57,5/100

Предлагаемая политика

# 94,2/100

Оценка отражает прежде всего уменьшение связности, улучшение сопровождаемости и удобства эксплуатации. Она не означает, что безопасность локального профиля станет эквивалентна строгой независимой квалификации.

---

# 16. Итоговая рекомендуемая нормативная спецификация

Ниже формулировка, которую можно использовать как общее архитектурное решение для всех трёх репозиториев.

> **Document**
> 
> # CircuitWeave Architecture 4.0 — Optional Advanced Qualification Policy
> 
> ## 1. Общие положения
> 
> CircuitWeave сохраняет единую архитектуру Semantic Core, Executable BIR, Architecture Synthesis Engine, CompilePipeline, Compiler Domain, Compiler SDK и Persistent Workspace.
> 
> Функциональная компиляция и расширенная доказательная квалификация являются отдельными аспектами системы.
> 
> Отсутствие инфраструктуры расширенной квалификации не должно препятствовать обычной инженерной эксплуатации CircuitWeave.
> 
> ## 2. Режимы работы
> 
> Сохраняются режимы Prototype, Engineering и Qualification.
> 
> Дополнительно вводится независимый профиль доказательности исполнения — Evidence Profile.
> 
> Профиль определяет необходимость дополнительных механизмов доверия, наблюдения, подписания и независимой проверки.
> 
> По умолчанию используется стандартный локальный профиль.
> 
> ## 3. Execution Authority
> 
> Для локальной конфигурации допускается локальный механизм полномочий, обеспечивающий идентификацию запроса, управление жизненным циклом исполнения, invocation lease, cancellation, целостность результата и корректность публикации.
> 
> Наличие внешней authority не является обязательным условием обычной компиляции.
> 
> Локальная authority не должна представляться независимой authority.
> 
> ## 4. WSL и защищённое исполнение
> 
> Сохраняется существующая инфраструктура WSL, bubblewrap, process lifecycle management и Linux execution supervisor.
> 
> Расширенные механизмы аттестации процесса, mTLS, CA, сертификаты, независимые pins и подписанные execution receipts применяются согласно явно выбранному Evidence Profile.
> 
> Существующие реализации строгих проверок сохраняются как дополнительные механизмы системы.
> 
> ## 5. HardwareBridge и Roslyn
> 
> HardwareBridge использует стандартный Microsoft Roslyn и штатные механизмы MSBuild/.NET SDK.
> 
> Поддержка собственного модифицированного Roslyn не является архитектурным требованием.
> 
> HardwareBridge обязан обеспечивать точный capture compilation context, включая исходники, generated sources, references, compiler options, project graph, SDK identity и зависимости.
> 
> Расширенное внешнее наблюдение за выполнением компилятора является дополнительной возможностью.
> 
> ## 6. Deployment и runtime identity
> 
> Фактическая идентификация используемых инструментов и проверка совместимости артефактов остаются обязательными.
> 
> Независимо утверждённые deployment manifests, controller plans и криптографические подписи являются требованиями соответствующего квалификационного профиля.
> 
> Изменение runtime identity должно корректно инвалидировать несовместимые результаты, но не должно глобально запрещать обычную инженерную компиляцию.
> 
> ## 7. Functional Result и Qualification Result
> 
> Функциональный результат компиляции и результат расширенной квалификации должны представляться отдельно.
> 
> Отсутствие дополнительных доказательств не должно уничтожать корректные функциональные артефакты.
> 
> Система не должна присваивать результату уровень квалификации, для которого отсутствуют обязательные доказательства.
> 
> Явно запрошенный строгий профиль не может быть незаметно заменён менее строгим.
> 
> ## 8. UIv2
> 
> В CircuitWeave Studio создаётся отдельный раздел Settings → Qualification & Trust.
> 
> В нём размещаются настройки расширенной квалификации, authority, сертификатов, mTLS, deployment, runtime pins, observers и evidence providers.
> 
> Расширенная строгая квалификация отключена по умолчанию.
> 
> Восемь существующих инженерных стадий UIv2 сохраняются без изменений их принципиального назначения.
> 
> Studio отображает фактически применённую политику и раздельные статусы функционального исполнения и квалификации.
> 
> ## 9. RepairPlan
> 
> В текущем RepairPlan сохраняются все функциональные задачи Architecture 4.0, включая семантическую корректность, аппаратный синтез, scheduling, allocation, composition, persistent workspace, variant replay, EDA integration и performance.
> 
> Незавершённые требования независимой доказательной квалификации выделяются в Post-RepairPlan Qualification Phase.
> 
> Перенос квалификационных требований не является основанием для фиктивного закрытия функциональных задач.
> 
> ## 10. Архитектурные ограничения
> 
> Не допускается создание параллельных компиляторов, отдельных семантических моделей или конкурирующих CompilePipeline для разных профилей.
> 
> Проверки семантической корректности, scheduling legality, целостности артефактов, совместимости reuse и актуальности публикации не могут быть отключены посредством настроек квалификации.
> 
> Все изменения выполняются в рамках Architecture 4.0.

# 17. Окончательный вывод

Предлагаемое вами решение позволяет вернуть приоритет основной технологической задаче CircuitWeave: автоматическому преобразованию C\# программ в различные аппаратные микроархитектуры.

При этом сохраняется возможность в дальнейшем создать полноценную промышленную инфраструктуру независимой квалификации.

```svg
<svg viewBox="0 0 340 230" width="100%" xmlns="http://www.w3.org/2000/svg"><rect x="10" y="5" width="320" height="40" rx="6" fill="#2563eb10" stroke="#2563eb" /><text x="170" y="29" text-anchor="middle" font-size="13" font-weight="bold" fill="currentColor">Architecture 4.0</text><path d="M170 45 V65" stroke="currentColor" /><rect x="10" y="65" width="320" height="65" rx="6" fill="#16a34a10" stroke="#16a34a" /><text x="170" y="85" text-anchor="middle" font-size="13" font-weight="bold" fill="currentColor">RepairPlan</text><text x="170" y="102" text-anchor="middle" font-size="11" fill="currentColor">Полноценная инженерная HLS-платформа</text><text x="170" y="117" text-anchor="middle" font-size="10" fill="currentColor">Standard Roslyn · Local authority · WSL</text><path d="M170 130 V153" stroke="currentColor" stroke-dasharray="4 3" /><rect x="10" y="155" width="320" height="65" rx="6" fill="#d9770608" stroke="#d97706" stroke-dasharray="4 3" /><text x="170" y="176" text-anchor="middle" font-size="13" font-weight="bold" fill="currentColor">Post-RepairPlan Qualification</text><text x="170" y="193" text-anchor="middle" font-size="11" fill="currentColor">Дополнительная инфраструктура доверия</text><text x="170" y="208" text-anchor="middle" font-size="10" fill="currentColor">mTLS · Independent authority · Strict evidence</text></svg>
```

**Я рекомендую принять все четыре ваших предложения**, с уточнением, что обязательные требования конкретного строгого профиля нельзя отключать индивидуально и при этом сохранять прежний заявленный уровень квалификации.

Наиболее важные изменения\:

- Отказаться от обязательной модификации Roslyn.
- Сохранить WSL и существующий Linux execution supervisor.
- Разрешить локальную authority для штатной эксплуатации.
- Сделать mTLS, сертификаты и независимые доказательства дополнительным профилем.
- Выделить отдельную вкладку UIv2 Settings.
- Перенести незавершённую строгую квалификацию в Post-RepairPlan.
- Сохранить все функциональные требования Architecture 4.0.

В результате CircuitWeave сможет развиваться как полноценная инженерная HLS-система, не ожидая завершения инфраструктуры, характерной для защищённых промышленных вычислительных комплексов.

**Ограничения и принятые мной проектные решения\:** данный документ является архитектурной рекомендацией на основании предыдущего анализа RepairPlan, а не новым аудитом актуального production-кода. Названия Evidence Profile, Post-RepairPlan Qualification, предлагаемых контрактов и задач выбраны мной. Точные места интеграции, совместимость существующих схем и фактический объём переработки необходимо проверить по трём репозиториям перед реализацией. Изменения в репозитории не вносились, сборки и тесты не запускались. Перенос квалификационных критериев потребует явного нормативного утверждения, а не простого изменения статусов существующих gates.

---
Powered by [AI Exporter](https://saveai.net)