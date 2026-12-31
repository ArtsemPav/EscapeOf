<!-- version: 8 -->

Система хоррор-событий состоит из двух компонентов: `**HorrorSystem**` — singleton-координатор, и `**HorrorEvent**` — один хоррор-момент с настраиваемым триггером и эффектом. Смотри также [@ id="/Pages/Private/Code Locks.md" label="Code Locks"] — там описана интеграция с кодовым замком, и [@ id="/Pages/Private/Duck Horror Event.md" label="Duck Horror Event"] — полный разбор ивента с уткой в туалете (пример OnManual-цепочки).

---

## Архитектура

```
HorrorSystem (GameObject)         # Singleton — слушает InventorySystem
├── Event_Mannequin (GameObject)  # HorrorEvent — один хоррор-момент
└── Event_RunPastDoor (GameObject)# Ещё один момент — добавляй сколько нужно
    └── RunDestination
```

`HorrorSystem` подписывается на:

- `InventorySystem.OnInventoryChanged` → обрабатывает триггеры `OnItemPickup`

`HorrorEvent` может сам подписываться на источники событий для триггеров `OnPuzzleSolved`, `OnPowerStateChanged`, `OnZoneSwitchChanged` — без участия `HorrorSystem`.

Каждый `HorrorEvent` регистрируется в `HorrorSystem` автоматически при старте.

---

## Настройка в сцене

### Шаг 1 — HorrorSystem

1. Создай GameObject `HorrorSystem` в корне сцены (или любом удобном месте)
2. Добавь компонент `HorrorSystem`
3. Этот объект должен оставаться активным всегда

### Шаг 2 — Добавить хоррор-момент

1. Создай дочерний GameObject под `HorrorSystem`, например `Event_Mannequin`
2. Добавь компонент `HorrorEvent`
3. Настрой поля в Inspector (описание ниже)
4. Убедись, что целевой объект (`_target`) **неактивен** в сцене — `HorrorEvent` включит его сам

---

## Поля компонента HorrorEvent

### Identity


| Поле         | Описание                                                                                         |
| ------------ | ------------------------------------------------------------------------------------------------ |
| **Event Id** | Уникальный строковый ID. Нужен для ручного вызова из кода: `HorrorSystem.Instance.Trigger("id")` |


### Trigger — что запускает событие


| Поле                 | Описание                                                                        |
| -------------------- | ------------------------------------------------------------------------------- |
| **Trigger Type**     | Тип триггера — см. таблицу ниже                                                 |
| **Required Item**    | Предмет, который должен попасть в инвентарь (`OnItemPickup`)                   |
| **Player Tag**       | Тег коллайдера, активирующего зону (`OnPlayerEnterZone`). По умолчанию `Player` |
| **Activation Delay** | Задержка в секундах между срабатыванием триггера и началом эффекта              |


**Типы триггеров:**


| Trigger Type          | Когда срабатывает                                                                                      |
| --------------------- | ------------------------------------------------------------------------------------------------------ |
| `OnItemPickup`        | Игрок подбирает конкретный `ItemData`                                                                  |
| `OnManual`            | Только явный вызов: `HorrorSystem.Instance.Trigger("id")` или UnityEvent                               |
| `OnPlayerEnterZone`   | Игрок входит в trigger-коллайдер на этом GameObject (нужен `BoxCollider` с `Is Trigger = true`)        |
| `OnPuzzleSolved`      | Привязка к загадке. Укажи **Puzzle To Watch** (объект с `PuzzleModeController`). Сработает при решении |
| `OnPowerStateChanged` | Привязка к электричеству. Сработает когда питание `LightingSystem` перейдёт в **Required Power State** |
| `OnZoneSwitchChanged` | Привязка к выключателю света. Укажи **Required Zone Id** и **Required Zone State**                     |


### Puzzle Trigger


| Поле                | Описание                                                                |
| ------------------- | ----------------------------------------------------------------------- |
| **Puzzle To Watch** | Объект с `PuzzleModeController`. Событие сработает когда загадка решена |


> Если загадка уже решена (восстановлена из сейва) — событие сработает сразу при старте.

### Sound — звук и музыка

Звук настраивается полями компонента — вручную подключать `AudioSource.Play()` в **On Activated** больше не нужно.


| Поле                            | По умолчанию | Описание                                                                                                                                       |
| ------------------------------- | ------------ | ---------------------------------------------------------------------------------------------------------------------------------------------- |
| **Sound Object**                | (пусто)      | GameObject с `AudioSource`, который проиграется при активации (например дочерний `SoundSource`). `Play On Awake = false`, `Spatial Blend = 3D` |
| **Sound Fade Duration**         | `1.5`        | Длительность плавного затухания звука в `FadeOutSoundObject()`                                                                                 |
| **Music Mute Fade Duration**    | `2`          | За сколько секунд фоновая музыка глушится при активации (`0` = мгновенно)                                                                      |
| **Music Restore Fade Duration** | `3`          | За сколько секунд фоновая музыка возвращается после события                                                                                    |


### Music Ownership — автоматическое управление музыкой


| Поле                      | По умолчанию | Описание                                                                                                  |
| ------------------------- | ------------ | --------------------------------------------------------------------------------------------------------- |
| **Owns Background Music** | `true`       | Событие само глушит фоновую музыку при активации и возвращает её при завершении                           |
| **Music Mute Timeout**    | `30`         | Страховка: сколько секунд музыка остаётся заглушённой, если событие не завершилось. `0` = без ограничения |


Глушение идёт через `MusicDirector.MuteForEvent()` / `RestoreAfterEvent()` — MusicDirector считает владельцев мьюта, поэтому вложенные события безопасны (музыка вернётся, когда последний владелец отпустит).

### Interactable — интерактивный объект


| Поле                    | Описание                                                                                                                                                                                                                                   |
| ----------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| **Interactable Object** | GameObject с `HorrorInteractable` (телефон, картина, радио). При активации события автоматически вызывается `Arm()` — игрок сможет взаимодействовать. Когда игрок ответит — `StopSoundObject()` вызовется автоматически, звук остановится. |


### Power Trigger


| Поле                     | Описание                                                               |
| ------------------------ | ---------------------------------------------------------------------- |
| **Required Power State** | `true` = сработает когда питание включится, `false` = когда выключится |


> Если питание уже в нужном состоянии при старте — сработает сразу.

### Zone Switch Trigger


| Поле                    | Описание                                                               |
| ----------------------- | ---------------------------------------------------------------------- |
| **Required Zone Id**    | Строковый ID зоны освещения (должен совпадать с ID в `LightingSystem`) |
| **Required Zone State** | `true` = сработает когда свет включится, `false` = когда выключится    |


> Если зона уже в нужном состоянии при старте — сработает сразу.

### Effect — что происходит с целевым объектом


| Поле                | Описание                                                                         |
| ------------------- | -------------------------------------------------------------------------------- |
| **Effect Type**     | Тип эффекта — см. таблицу ниже                                                   |
| **Target**          | GameObject который будет показан/скрыт. Должен быть неактивен в сцене изначально |
| **Disappear Delay** | Задержка перед скрытием (только для `AppearThenDisappearAfterDelay`)             |


**Типы эффектов:**


| Effect Type                     | Поведение                                                                     |
| ------------------------------- | ----------------------------------------------------------------------------- |
| `AppearAndStay`                 | Target активируется и остаётся навсегда (до ручного скрытия)                  |
| `AppearThenDisappearOnLookAway` | Target появляется; исчезает когда игрок посмотрит на него, а затем отвернётся |
| `AppearThenDisappearAfterDelay` | Target появляется и автоматически исчезает через `Disappear Delay` секунд     |
| `DisappearOnTrigger`            | Target стартует видимым; скрывается при срабатывании триггера                 |


### Look Detection — настройка обнаружения взгляда

Используется только при эффекте `AppearThenDisappearOnLookAway`.


| Поле                    | По умолчанию  | Описание                                                                                           |
| ----------------------- | ------------- | -------------------------------------------------------------------------------------------------- |
| **Player Camera**       | `Camera.main` | Камера для проверки взгляда. Оставь пустую — назначится автоматически                              |
| **Look At Threshold**   | `0.7`         | Dot product выше которого игрок считается смотрящим на target. `0.7` ≈ в пределах 45°, `0.5` ≈ 60° |
| **Look Away Threshold** | `0.0`         | Dot product ниже которого игрок считается отвернувшимся. `0` = 90° от target                       |


**Логика обнаружения взгляда — два этапа:**

```
Фаза 1: ожидание первого взгляда
  dot >= Look At Threshold → _hasSeenTarget = true → переход в Фазу 2

Фаза 2: ожидание отворота (проверяется только после Фазы 1)
  dot < Look Away Threshold → Target.SetActive(false)
```

Это гарантирует что объект не исчезнет пока игрок не посмотрел на него хотя бы раз.

### Callbacks — дополнительные реакции


| Поле               | Когда вызывается                                                                       |
| ------------------ | -------------------------------------------------------------------------------------- |
| **On Activated**   | Сразу после появления target (после задержки). Подключи: анимации, доп. эффекты и т.д. |
| **On Deactivated** | После скрытия target. Подключи: звуки исчезновения, эффекты                            |


### Публичные методы HorrorEvent

Методы для ручного вызова из кода или UnityEvent:


| Метод                         | Описание                                                                                            |
| ----------------------------- | --------------------------------------------------------------------------------------------------- |
| `Activate()` / `Deactivate()` | Запустить событие / скрыть target (`Activate` игнорирует повторные вызовы — `HasFired` защита)      |
| `StopSoundObject()`           | Остановить звук на Sound Object. Вызывается автоматически из `HorrorInteractable` при ответе игрока |
| `PlayGlobalSFX(AudioClip)`    | Проиграть клип глобально (без 3D-позиции) через `AudioManager`                                      |
| `MuteBackgroundMusic()`       | Глушить фоновую музыку (фейд `_musicMuteFadeDuration`). Пара к `RestoreBackgroundMusic()`           |
| `RestoreBackgroundMusic()`    | Вернуть фоновую музыку (фейд `_musicRestoreFadeDuration`). Безопасен без мьюта                      |
| `FadeOutSoundObject()`        | Плавно заглушить звук Sound Object за `_soundFadeDuration` секунд, затем остановить                 |


---

## Примеры привязки к игровым системам

### Загадка решена → хоррор-момент

1. Trigger Type = `OnPuzzleSolved`
2. Puzzle To Watch → перетащи объект с `PuzzleModeController` (например, объект электрической загадки)
3. Effect Type = `AppearThenDisappearOnLookAway`
4. Target → манекен или другой объект (неактивен в сцене)

### Электричество включено → хоррор-момент

1. Trigger Type = `OnPowerStateChanged`
2. Required Power State = `true`
3. Effect Type = `AppearAndStay`
4. Target → объект который появится когда свет включится

### Выключатель света → хоррор-момент

1. Trigger Type = `OnZoneSwitchChanged`
2. Required Zone Id = ID зоны (например `"Kitchen"`)
3. Required Zone State = `true` (когда свет включается) или `false` (когда выключается)
4. Effect Type = `AppearThenDisappearAfterDelay`
5. Target → объект, Disappear Delay = 2 сек

### Универсальная привязка через GameEvent

Если нужного триггера нет в списке:

1. Trigger Type = `OnManual`
2. Добавь компонент `GameEventListener` на этот же GameObject
3. Назначь `GameEvent` (ScriptableObject .asset)
4. В Response подключи `HorrorEvent → Activate()`

Или из кода: `HorrorSystem.Instance.Trigger("event_id");`

---

## Привязка звука к ивенту

Основной способ — поле **Sound Object** на `HorrorEvent`: перетащи туда GameObject с `AudioSource` из сцены (например дочерний `SoundSource`). При активации события звук проиграется автоматически, при деактивации — остановится. В Hierarchy эта связь **не видна** — только в Inspector.

### Структура в сцене

```
Env
├── HorrorTriggers              # папка для зон-триггеров
│   └── Event_DoorKnock         # зона (BoxCollider trigger) + HorrorEvent
│
└── HorrorSound                 # папка для источников звука
    └── FirstEventDoor          # AudioSource (3D, Play On Awake = false)
```

Триггер и источник звука — **разные объекты**. Триггер активирует событие, источник звука — проигрывает звук. Связь между ними — поле **Sound Object**.

### Как настроить привязку в Inspector

1. Выбери объект с `HorrorEvent` (например `Event_DoorKnock`)
2. В компоненте `HorrorEvent` найди секцию **Sound** → **Sound Object**
3. Перетащи объект с `AudioSource` (например `FirstEventDoor`)

### Как проверить привязку

1. Выбери объект с `HorrorEvent` (например `Event_DoorKnock`)
2. В Inspector найди поле **Sound Object** — там должен быть указан объект с AudioSource:


| Поле         | Что должно быть                                    |
| ------------ | -------------------------------------------------- |
| Sound Object | `FirstEventDoor` (или другой объект с AudioSource) |


### Альтернатива — UnityEvent в On Activated

Для сложных цепочек (несколько звуков, анимации) используй **On Activated**:

1. В **On Activated** нажми `+`
2. В поле **Object** перетащи объект с действием
3. Выбери метод — например `AudioSource.Play()` или `HorrorEvent → PlayGlobalSFX(AudioClip)`

`PlayGlobalSFX` удобен, когда не нужна 3D-позиция звука (звук везде одинаковой громкости): перетащи **сам объект с HorrorEvent** и выбери `HorrorEvent → PlayGlobalSFX(AudioClip)`, в поле аргумента укажи аудиоклип.

### Можно добавить несколько действий

В **On Activated** можно нажать `+` несколько раз и подключить разные действия:

```
On Activated
  ├── FirstEventDoor → AudioSource.Play()           # стук в дверь
  ├── Event_Phone → HorrorInteractable.Arm()         # телефон зазвонит
  └── AudioManager → PlaySFX(creakClip)              # скрип половицы
```

Все действия выполняются одновременно при срабатывании триггера.

---

## Интеграция с CodeLock

`CodeLock` поддерживает два события:


| Событие             | Когда                                                 |
| ------------------- | ----------------------------------------------------- |
| **On Panel Opened** | Игрок открывает панель ввода кода (жмёт `E` на замке) |
| **On Unlocked**     | Игрок вводит правильный код                           |


Типичная схема для первой комнаты:

```
CodeLock._onPanelOpened
  └─ HorrorEvent.Deactivate()     ← манекен исчезает когда игрок подходит к замку

CodeLock._onUnlocked
  └─ DoorInteraction.UnlockAndOpen()  ← дверь открывается
```

Как подключить в Inspector:

1. Выбери объект с `CodeLock`
2. В секции **On Panel Opened** нажми `+`
3. Перетащи GameObject с `HorrorEvent`
4. Выбери `HorrorEvent → Deactivate()`

---

## Ручное управление из кода

```csharp
// Активировать событие по ID
HorrorSystem.Instance.Trigger("my_event_id");

// Активировать или деактивировать конкретный HorrorEvent напрямую
horrorEvent.Activate();
horrorEvent.Deactivate();

// Проверить состояние
bool alreadyFired = horrorEvent.HasFired;
```

> `Activate()` срабатывает только один раз — повторный вызов игнорируется (`HasFired` защита).

---

## Как добавить новый хоррор-момент

1. Создай дочерний GameObject под `HorrorSystem`, дай понятное имя (`Event_LightFlicker`, `Event_Shadow`, и т.д.)
2. Добавь компонент `HorrorEvent`
3. Настрой **Trigger Type** — что запускает событие
4. Настрой **Effect Type** — что происходит
5. Назначь **Target** — объект который появится/исчезнет
6. При необходимости подключи **On Activated** / **On Deactivated** UnityEvents для звука или анимации
7. Убедись что **Target** неактивен (отключён) в сцене изначально

---

## Deprecated — HorrorTrigger

`Assets/Scripts/Core/HorrorTrigger.cs` — устаревшая заглушка, заменён парой `HorrorEvent` + `HorrorSystem`. Не используй его в новых сценах и удаляй с существующих объектов, заменяя на `HorrorEvent`.

---

## Призрак-охотник — GhostSystem / GhostAgent

Невидимая сущность, которая патрулирует дом по waypoint-графу, занимается полтергейстом (выключатели, двери, броски предметов) и **активно охотится на игрока**, когда видит его. Зрение честное — physics raycast: стены, мебель и **закрытые двери** блокируют видимость (закрылся в комнате — спрятался), открытые дверные полотна просматриваются насквозь. Само перемещение бесплотное (сквозь стены) — дух, но глаза у него не бесплотные.

Активна только при включённом питании (`IPowerConsumer`): без света призрак «растворён», при восстановлении питания спавнится заново в случайной точке.

### Состояния

```
Unpowered — питание выключено, агент деактивирован (до включения света)
Patrol    — дрейф по waypoint-графу (dwell 60–120 с, взвешенный выбор VisitWeight);
            каждый ~0.15 с ищет игрока; на стоянках и в полёте устраивает пранки
Chase     — увидел игрока: летит к нему на _chaseSpeed (3), цель = позиция игрока;
            потерял из виду > _loseSightTime (4 с) → Search
Search    — летит к последней видимой точке, висит _searchDwellTime (3 с) → Patrol
```

- **Зрение:** raycast от агента к верхней части тела игрока (+0.9 м), `RaycastNonAlloc` без аллокаций, троттлится до `_visionCheckInterval` (0.15 с) вне погони. Открытые двери просматриваются, закрытые и стены — нет.
- **Поимка:** дистанция ≤ `_catchDistance` (1 м) → UnityEvent `_onPlayerReached` (скример/урон — повесь сюда реакцию).
- **Кулдаун охоты:** после поимки охота «перевзводится» через `_huntCooldownRange` (360 с = одна охота в 6 минут максимум). Призрак НЕ деспавнится — продолжает патруль и пранки, но погоняться не может.
- **Пост-поимка:** не залёживается на месте — через `_postCatchFleeDelayRange` (4–8 с) улетает в один из трёх самых дальних waypoint'ов (`PickFarWaypoint`).
- **Разблокировка охоты:** `_huntUnlockPuzzle` — пока не решена загадка (в сцене — часы, `/Env/2ndFloor/Room 4/Puzzle/clock`), призрак патрулирует и проказничает, но **не гонится**. Пусто = охотится с самого начала.

### Полтергейст-пранки (на стоянках и в полёте)

| Пранк | Суть | Ключевые поля |
| --- | --- | --- |
| **Выключатели** | Периодически щёлкает ближайший рабочий `LightSwitch` через `Interact()` (как игрок: анимация + щелчок). В 70 % любит гасить свет, в 30 % — включать | `_switchFlipChance` 0.5, `_switchInteractRadius` 5, кулдаун 30 с |
| **Броски предметов** | Швыряет ближайший `PhysicsDraggable` (не kinematic, ≤ 15 кг, не в руках игрока, `GhostMayThrow = true`) в случайную сторону с дугой. Стопку из ≥ 3 предметов (`_pileMinCount`, радиус 2 м) разбрасывает всю сразу | `_throwChance` 0.4, `_throwSearchRadius` 6, кулдаун 45 с |
| **Двери** | Играет с незапертыми дверями через `DoorInteraction.GhostMove`: 40 % — резкий SLAM (полное распахивание/захлопывание с щелчком защёлки), 60 % — медленное приоткрывание/дозакрывание с длинным скрипом. Запертые не трогает | `_doorChance` 0.5, `_doorSearchRadius` 8, кулдаун 60 с |

Пранки ищут цель через `OverlapSphere` вокруг текущего (или пролетаемого) waypoint'а с фильтром по этажу (`_sameFloorHeightThreshold` 3 м — чтобы сквозь потолок стулья не летали). Недавно посещённые точки (последние 2) пропускаются — призрак не пинг-понгует между двумя комнатами.

### Звук шагов (GhostFootsteps)

На `GhostAgent`: `AudioSource` (3D, spatialBlend 1) + `AudioLowPassFilter`. Клипы левой/правой ноги (`S_ks_left.ogg` / `S_ks_right.ogg`) чередуются. Шаги привязаны к реальному пройденному расстоянию: один шаг на 0.7 м патруля / 1.6 м погони (длинный беговой шаг вместо «семенящего» шаффла).

Особенность: шаги слышны **только на дистанции** — ближе 8 м при патруле шаги пропадают (призрак «в твоей комнате» — ты его видишь, а не слышишь), в погоне порог всего 1.5 м. Плюс окклюзия: raycast от агента к игроку — если путь перекрыт перекрытием/стеной/закрытой дверью, шаг глушится (`_occludedVolumeFactor` 0.15, low-pass 500 Гц) — глухой «топот через бетонный пол».

### Архитектура

```
GhostSystem (сцена, корень)        # GhostPatrol — координатор (сам не двигается)
├── WP_Room1_2F                   # GhostWaypoint (allowedRooms: Room 1)
├── WP_Corridor2F                 # GhostWaypoint (Coridor2stF, CoridorFDoor)
├── WP_Room4_2F                   # GhostWaypoint (Room 4, Room 5) — часы (unlock охоты)
├── WP_DoctorRoom                 # GhostWaypoint (DoctorRoom)
├── WP_Procedural                 # GhostWaypoint (Procedural)
├── WP_Pantry2                    # GhostWaypoint (Pantry 2, Pantry)
├── WP_Room2_2F                   # GhostWaypoint (Room 2)
├── WP_Room5_2F                   # GhostWaypoint (Room 5)
└── WP_Bathroom2F                 # GhostWaypoint (Bathroom2ndFloor)

GhostAgent (сцена, корень)         # двигающийся объект: сфера + Point Light (debug-визуал),
                                   # AudioSource + AudioLowPassFilter + GhostFootsteps
```

> **Важно:** waypoint'ы НЕ должны быть детьми `GhostAgent` — иначе карта точек «уезжает» вместе с агентом и накапливает смещение. `_agentRoot` на `GhostPatrol` указывает на `GhostAgent`. Для релиза `GhostAgent` можно скрыть (сфера/свет — только debug-визуал для отслеживания).

### Скрипты

- `GhostPatrol.cs` — `/Assets/Scripts/Effects/` — FSM (Unpowered/Patrol/Chase/Search), честное зрение (`RaycastNonAlloc`, троттлинг), погоня, пранки (выключатели/броски/двери), охота с кулдауном и разблокировкой через загадку, `IPowerConsumer` (+ отписка в `OnDestroy`).
- `GhostFootsteps.cs` — `/Assets/Scripts/Effects/` — шаги по пройденному пути, L/R чередование, слышимость «только издалека», окклюзия через raycast + low-pass.
- `GhostWaypoint.cs` — `/Assets/Scripts/Effects/` — точка патруля: `VisitWeight` (взвешенный выбор), провокации (`_soundSteps`), `_allowedRooms`, кулдауны.
- Зависимости: `LightingSystem.RegisterConsumer/UnregisterConsumer` (питание), `DoorInteraction.GhostMove/IsFullyClosed/IsOpen/IsLocked`, `PhysicsDraggable.GhostMayThrow` + `Body`, `PhysicsGrabber.CurrentlyGrabbed`, `LightSwitch.Interact/CanInteract/GetZoneId`, `PuzzleModeController.IsSolved`.

### Настройка (текущая, сцена)

| Параметр | GhostPatrol | GhostWaypoint / GhostFootsteps |
| --- | --- | --- |
| Скорость патруля / погони | `_speed` 1.0 / `_chaseSpeed` 3.0 | шаг каждые 0.7 / 1.6 м |
| Стоянка на точке | 60–120 с (взвешенный выбор, память 2 точки) | `VisitWeight` = 1 у всех |
| Зрение | 15 м, raycast, чек каждые 0.15 с | — |
| Потеря из виду → Поиск | 4 с, осмотр 3 с | — |
| Поимка | ≤ 1 м → `_onPlayerReached`; охота перевзводится 360 с | — |
| Пранки | переключатели 0.5 / броски 0.4 / двери 0.5 | кулдауны 30/45/60 с |
| Разблокировка охоты | часы (Room 4, `PuzzleModeController`) | — |
| Шаги | — | слышимость от 8 м (патруль) / 1.5 м (погоня), окклюзия 0.15 / 500 Гц |

### Отладка

- `GhostPatrol._debugLogging` (вкл. по умолчанию) пишет в консоль `[GhostPatrol] Spawned/Arrived/State →/Reached the player/...` с именами точек и позициями, включая логи пранков.
- Выдели `GhostSystem` в Scene View — гизмо: циановые линии связей waypoint'ов (авта-линковка по XZ-дистанции ≤ 15 м, сквозь этажи) и красная сфера дальности зрения.
- Тестовый визуал агента: `GhostAgent` (зелёная сфера + Point Light) — перед релизом скрыть.
- Провокации на waypoint'ах (`_soundSteps`) сейчас пустые — заполнить, если нужны «стуки из комнат».

---

## Текущие события в сцене

> Таблица сверена с фактическим состоянием сцены `Game.unity`. Детальные описания событий — в секциях ниже.


| GameObject           | Event ID             | Триггер                                            | Эффект                          | Target                        |
| -------------------- | -------------------- | -------------------------------------------------- | ------------------------------- | ----------------------------- |
| `Event_Mannequin`    | —                    | `OnItemPickup` (FlashLight)                        | `AppearThenDisappearOnLookAway` | **null**                      |
| `Event_RunPastDoor`  | `run_past_door`      | `OnPlayerEnterZone` + FlashLight + electric puzzle | `AppearThenDisappearAfterDelay` | `MaidHolder` (горничная)      |
| `Event_VentMaid`     | `vent_maid`          | `OnManual`                                         | `AppearAndStay`                 | `/Env/Vent/Horror/MaidHolder` |
| `Event_RatScare`     | `rat_scare`          | `OnManual` ← `CrouchTrigger`                       | `AppearAndStay`                 | `/Laboratory/Puzzle/Rat/Rat`  |
| `Event_DuckHorror`   | `duck_horror`        | `OnManual` ← DuckToiletTrigger (драгбл-утка в унитазе) | `AppearThenDisappearAfterDelay` | `duckHorror` (утка с глазами) |
| `Event_EntityAppear` | `entity_appear`      | `OnPlayerEnterZone`                                | `AppearThenDisappearAfterDelay` | **null** — не настроено       |
| `Event_UVPentagram`  | — (свой скрипт)      | `CanTriggerZone` (банка корма)                     | Секвенция `UVPentagramSequence` | `CatHorror` (13 котов + свет) |
| `Event_NurseryExit`  | `nursery_exit_scare` | `OnPuzzleSolved` (NurseryLock)                     | `AppearAndStay`                 | **null** — звонок телефона    |
| `Event_DoorKnock`    | —                    | (в `/Env/HorrorTriggers/`)                         | —                               | **null**                      |
| `Event_ComaFlashback` | `coma_flashback`     | `OnPuzzleSolved` (карт-ридер лаборатории)              | Ивент комы (`ComaFlashbackEvent`) | **null** — эффект на камере   |


> У `Event_Mannequin` Target не назначен — эффект появления не сработает пока не назначить. `Event_EntityAppear` тоже требует настройки Target и звука. Все события с `_ownsBackgroundMusic = true` при срабатывании глушат фоновую музыку (таймаут-страховка 30 с) и восстанавливают её при деактивации.

---

## Горничная (CharacterRunPast)

Скрипт `Assets/Scripts/Core/CharacterRunPast.cs` — аналог `RatRunAway` для персонажа-горничной. Метод `StartRun()` запускает движение по forward к целевой точке, по прибытии стреляет `UnityEvent _onReached`.

**Два события с горничной в сцене:**

### Event_RunPastDoor (`run_past_door`) — горничная ползёт по коридору

```
HorrorSystem/Event_RunPastDoor              # зона-триггер (BoxCollider trigger) + HorrorEvent
└── SoundSource                             # джампскейр-звук (2D, Play On Awake = off)

Env/2ndFloor/Corridor2stF/Horror
├── MaidHolder                              # Target — горничная (CharacterRunPast, скорость 5.5, анимация ×1.6, Crawl)
└── RunPosition                             # точка в конце коридора, куда ползёт
```

Цепочка при срабатывании (игрок вошёл в зону **и** у него есть фонарик **и** электрическая загадка решена):

1. `HorrorEvent.Activate()` — глушит фоновую музыку (`_ownsBackgroundMusic`, таймаут-страховка 30 сек)
2. `MaidHolder` активируется, играет джампскейр-звук
3. **On Activated**:
  - `MaidHolder.CharacterRunPast.StartRun()` — горничная ползёт в `RunPosition`
  - `doors_A/Doormesh.DoorInteraction.Open()` — дверь детской распахивается перед ней (игрок потом проходит свободно)
4. Доползла → `CharacterRunPast._onReached` → `HorrorEvent.Deactivate()` — горничная скрывается, музыка возвращается

> Сохраняется `HasFired` через сейв (`horror_run_past_door`) — не повторяется после загрузки.

### Event_VentMaid (`vent_maid`) — горничная в вентиляции

- **Триггер:** `OnManual` — вызывается из кода, `_activationDelay = 0.5` с
- **Target:** `/Env/Vent/Horror/MaidHolder` (CharacterRunPast), эффект `AppearAndStay`
- **Звук:** `/HorrorSystem/Event_VentMaid/SoundSource` (3D)
- **On Activated:** `CharacterRunPast.StartRun()` + `HorrorPostProcess.Activate()` + `ActivateLensMove()`
- **On Deactivated:** стоп звука + `FlashlightController.RestoreAfterForcedOff()` (фонарик принудительно гасился во время события) + `HorrorPostProcess.Deactivate()`

---

## Крыса — Event_RatScare (`rat_scare`)

Скример с крысой в лаборатории (1-й этаж). Игрок должен **присесть**, чтобы заглянуть под лабораторный стол — тогда крыса бежит на него.

**Цепочка:**

```
Игрок приседает и входит в ratTrigger (зона под столом)
  └─ CrouchTrigger (/Env/1stFloor/Laboratory/Puzzle/Rat/ratTrigger)
       └─ HorrorSystem.Instance.Trigger("rat_scare") — один раз, затем self-disable
            └─ HorrorEvent.Activate()
                 ├─ Target: /Env/1stFloor/Laboratory/Puzzle/Rat/Rat (модель PRF_Rat)
                 ├─ Звук: /HorrorSystem/Event_RatScare/SoundSource
                 └─ Фоновая музыка глушится (_ownsBackgroundMusic)
```

- **Триггер:** `OnManual` — срабатывает только через вызов из `CrouchTrigger` (`Assets/Scripts/Core/CrouchTrigger.cs`). Приседание обязательно: стоя игрок в триггер-зону не попадает. Сам триггер отключается после срабатывания.
- **Эффект:** `AppearAndStay` — крысу деактивирует её собственный скрипт `RatRunAway` (`_speed = 5`, `_lifetime = 1.5`) по прибытии или по таймеру.
- Сохраняется `HasFired` через сейв — не повторяется после загрузки.

---

## Резиновая утка — Event_DuckHorror (`duck_horror`)

Хоррор-событие в ванной 2-го этажа. Игрок должен **принести из кладовой (Pantry 2, 1-й этаж) драгбл-утку** и бросить её в унитаз. Драгбл-утка исчезает, а из воды с плеском и рипплами всплывает ивентовая утка. Дальше игрок кликает на неё: утка ныряет под воду и выныривает с плавучестью. После нескольких кликов — финальное погружение и скример.

> Ивент **не зависит от питания** — раньше утка появлялась при включении света, теперь единственное условие — доставка драгбл-утки в туалет.

**Цепочка:**

```
Игрок приносит драгбл-утку из кладовой (/Env/1stFloor/Pantry 2/Props/RubberDuck, PhysicsDraggable)
  └─ Бросает в унитаз → DuckTrigger (BoxCollider trigger под водой в чаше)
       └─ DuckToiletTrigger.OnTriggerEnter: Rigidbody брошенного = драгбл-утка
            └─ DuckHorrorInteractable.DeliverFromToilet()
                 ├─ Драгбл-утка SetActive(false)
                 ├─ Ивентовая утка видима + всплытие с плеском (SurfaceRoutine) и рипплом
                 ├─ DuckSoundZone.SetLureActive(true) — приманка включается
                 └─ Сейв (доставка сохраняется)
Игрок кликает ивентовую утку N раз (DuckHorrorInteractable, IInteractable)
  └─ Ныряние: _diveDepth=0.13, _diveSquash=0.55 (плющение при нырке), _diveDuration=0.5, всплытие через _underwaterDuration=1.4
  └─ После MaxDives (3) кликов — финальное погружение _finalUnderwaterDuration=2.5
       └─ HorrorSystem.Instance.Trigger("duck_horror")
            └─ HorrorEvent.Activate()
                 ├─ Target: /Env/2ndFloor/Bathroom2ndFloor/Puzzle/DuckHorror/duckHorror
                 │           (модель с глазами aye1/aye2 — «злой» вариант утки)
                 ├─ Звук: сам объект duckHorror (3D)
                 └─ Disappear Delay = 1 с — утка исчезает через секунду после появления
```

- **DuckToiletTrigger** (`Assets/Scripts/Effects/DuckToiletTrigger.cs`, ISaveable `duck_toilet_trigger`) — на объекте `DuckTrigger`. Работает как `CanTriggerZone` (банка кота): `OnTriggerEnter` сверяет `attachedRigidbody` с драгбл-уткой, грейс-период `_startGracePeriod = 2` с после загрузки сцены. Ссылки на драгбл-утку и ивентовую утку резолвит в рантайме (`FindFirstObjectByType`) — триггер живёт в префабе комнаты `PRF_Bathroom2ndFloor` и не держит хрупких сериализованных ссылок на сцену.
- **DuckHorrorInteractable** — новые поля секции **Delivery**: `_pantryDuck` (драгбл-утка, деактивируется при доставке), `_deliveryStartDepth = 0.11` (глубина старта всплытия), `_deliveryRippleStrength = 2.5`, `_deliverySplashVolume = 1`. Секция **Dive Settings**: `_diveDepth = 0.13`, `_diveSquash = 0.55` (плющение по вертикали при нырке — ось локальный Z из-за 90° поворота утки; расправляется синхронно со всплытием), наклон носа при нырке 12°. Метод `DeliverFromToilet()` вызывает триггер. Из скрипта убрана подписка на `LightingSystem` — видимость управляется только доставкой. В `Awake` Rigidbody замораживается **до** захвата `_surfaceLocalPos` — иначе физика успевает утопить утку и якорь запоминается утонувшим.
- **Геометрия чаши:** водяной карман мелкий (~6.42–6.655, фарфор в центре 6.41, слив 6.31) — глубже 6.41 утку топить нельзя, иначе видна «сквозь дно унитаза». Полный разбор — на странице «Duck Horror Event».
- **Сейв** (`duck_horror_interactable`): `diveCount`, `horrorTriggered`, `delivered`. При `horrorTriggered` — утка скрыта навсегда, GameObject деактивирован. При `delivered` без хоррора — утка сразу видима в туалете, драгбл-утка скрыта, приманка активна.
- **Появление при доставке:** утка выставляется под воду (`_deliveryStartDepth` ниже поверхности, до включения рендереров) → рипплы на воде `_underwaterDuration` с → плеск + всплытие (`SurfaceRoutine`) с overshoot и затухающими бонсами → включается приманка, сейв.
- **DuckSoundZone** — больше не `IPowerConsumer`. Приманка (луп `S_DuckInvite.aif`) **молчит, пока игрок несёт драгбл-утку**, и включается только после всплытия ивентовой утки (`SetLureActive(true)`): если игрок принёс утку и ушёл, не докликав — туалет зовёт его обратно.
- **Эффект:** `AppearThenDisappearAfterDelay` (1 с).
- **Звук и перекрытия:** у уточки два звука, и оба глушатся перекрытиями (`AudioOcclusionUtility` — raycast от источника к камере; путь перекрыт перекрытием/стеной/закрытой дверью → тише + low-pass):
  - Плеск доставки/нырков/всплытия (`_splashClip`, `S_WaterSplashEffect.aif`) — через `AudioManager.PlaySFX` (глобально, 2D).
  - Крик скримера (`AudioSource` на `duckHorror`, `S_DduckJump.aif`) — компонент `AudioSourceOcclusion` (`Assets/Scripts/Effects/AudioSourceOcclusion.cs`): `_occludedVolumeFactor = 0.1`, `_occludedCutoffHz = 400`.
  - Завлекающий луп `DuckSoundZone` (`Assets/Scripts/Interaction/DuckSoundZone.cs`) — непрерывное (градиентное) приглушение: raycast от утки к камере, путь перекрыт → «muffle» плавно нарастает с расстоянием (`_muffleStartDistance = 3` → `_muffleFullDistance = 10`), на дальней дистанции звук — `_volume × _farOccludedVolumeFactor (0.2)` с low-pass `_farOccludedCutoffHz = 600`. Слышимость до `_maxDistance = 15` м (линейный спад, жёсткое отсечение за радиусом). Вблизи стены почти не глушат, чем дальше — тем тише и глуже, без резких вкл/выкл. Геометрия ближе `_sourceIgnoreRadius (0.5)` к утке игнорируется — иначе чаша унитаза «глушила» бы звук всегда.
- `DuckHorrorInteractable` также `ISaveable` — прогресс ныряний и доставка сохраняются.

---

## Пентаграмма — Event_UVPentagram (`uv_pentagram_sequence`)

Многофазная секвенция в кладовой (Pantry 2, 1-й этаж). Не обычный `HorrorEvent` — отдельный скрипт `UVPentagramSequence` (`Assets/Scripts/Effects/UVPentagramSequence.cs`, ISaveable, SaveId `uv_pentagram_sequence`).

**Цепочка:**

```
Игрок приносит банку кошачьего корма (/Env/MovibleObjects/catcan) в зону CanTrigger
  └─ CanTriggerZone (BoxCollider trigger на /Env/1stFloor/Pantry 2/Puzzle/CatHorror/CanTrigger)
       ├─ Ждёт _triggerDelay после входа банки в зону (грейс _startGracePeriod на старте сцены)
       └─ UVPentagramSequence.BeginFromCanTrigger()
            └─ Фазы: Idle → Waiting → Shrinking → Playing → Finished
                 ├─ Shrinking: пентаграмма сжимается (_shrinkDuration=0.35, EaseInOut)
                 ├─ Playing: музыка с BPM-синхронизацией (_bpm=128), вращение (_spinSpeed=60°/с по часовой)
                 ├─ Частицы включаются на _particlesStartTime (код-дефолт 20 с)
                 └─ Эффекты обрезаются за _effectsCutoffBeforeEnd (код-дефолт 1.5 с) до конца музыки
```

- **Содержимое префаба `CatHorror`:** 13 котов (`uiiafixed`), «разрезанный» кот (`CatAnimation/uiiaCuted`), 4 световых столпа (`LightPilars/Pilar1-4`), партиклы `vfx_Hyperdrive_01`, спот-лайты.
- `_onMusicStarted` / `_onMusicFinished` — UnityEvent для доп. реакций (пост-процесс, звуки). Плюс `_timeline` — массив `TimelineEntry { time, onTime }`: UnityEvent срабатывают на заданных секундах трека для эскалации странности.
- Статическое событие `OnBeat` — стреляет на каждый бит музыки (BPM-синхронизация).
- `HasFired` сохраняется через сейв — секвенция проигрывается один раз за прохождение.
- Editor-дебаг: `_enableEditorDebugHotkey` + клавиша `O` (`DebugPlay()`).
- Статические свойства для внешних проверок: `MusicPlaying`, `ClimaxStarted`, `InstanceCatTransform`, `InstanceMusicSource`.

---

## Сущность — Event_EntityAppear (`entity_appear`)

Появление сущности в зоне. **Настроено не полностью.**

- **Триггер:** `OnPlayerEnterZone` — BoxCollider на самом `Event_EntityAppear` (позиция `/HorrorSystem/Event_EntityAppear`).
- **Эффект:** `AppearThenDisappearAfterDelay` (2.5 с), но **Target = null** — нужно назначить объект сущности.
- **Звук:** не назначен.
- **_ownsBackgroundMusic = true** — при срабатывании глушит фоновую музыку (таймаут-страховка 30 с).
- Сохраняется `HasFired` через сейв.

---

## Паучьи ивенты (SpiderRunPast / SpiderLeapScare)

> **Статус:** скрипты есть в проекте (`Assets/Scripts/Effects/`), но их триггерные зоны и объекты пауков в текущей сцене `Game.unity` не расставлены. Секция сохранена как справочник — если паучьи ивенты вернутся в сцену.

Три события с пауком (`/Assets/Models/SpiderInfestation/spider.fbx`, Animator Controller `SpiderController.controller`):


| Объект     | Скрипт            | Поведение                                      | Точка в сцене                   |
| ---------- | ----------------- | ---------------------------------------------- | ------------------------------- |
| `Spider_1` | `SpiderRunPast`   | Ползёт по своему forward (`rig|walk`), исчезает по `_lifetime` |
| `Spider_2` | `SpiderRunPast`   | То же, в обратную сторону (face −X), speed 3.5 | x=5.6, z=-4.0                   |
| `Spider_3` | `SpiderLeapScare` | Прыжок на игрока (`rig|leap`), затем убегание (`rig|walk`)     |


Все три — неактивны изначально, висят под `HorrorSystem`, эффект `AppearAndStay` (паук сам себя деактивирует). Триггерные зоны `Event_SpiderPoint1/2/3` — BoxCollider 3×2×3 с Is Trigger.

`SpiderRunPast` — аналог `RatRunAway` с настраиваемым `_crawlStateName` (у паука состояния с префиксом `rig|`). `SpiderLeapScare` — три фазы: прыжок (`rig|leap`) к цели (`_leapTarget`, иначе камера игрока), поедание на месте (`rig|eating`, `_eatDuration` сек), затем ползёт к `_fleePoint` (`rig|walk`) и исчезает по прибытии (`_fleeArriveDistance`) или по таймеру `_fleeLifetime`.

**Звук и пост-процесс:**


| Объект                           | Настройка                                                                   |
| -------------------------------- | --------------------------------------------------------------------------- |
| `Event_SpiderPoint1/SoundSource` | `S_HorrorVent.aif`, 3D, volume 0.8                                          |
| `Event_SpiderPoint2/SoundSource` | `S_HorrorVent.aif`, 3D, volume 0.8                                          |
| `Event_SpiderPoint3/SoundSource` | `S_HorrorJumpScare.mp3`, 3D, volume 1.0                                     |
| `HorrorPostProcess_Spider`       | копия манекенового пост-процесса: focus на `Spider_3`, fadeIn 0.3с, BPM 120 |


Звук подключён через поле **Sound Object** каждого `HorrorEvent`. У точки 3 эффект переключён на `AppearThenDisappearAfterDelay` (2.5 с ≈ прыжок 0.6 + бег 1.5), потому что `AppearAndStay` не вызывает `Deactivate()`, а паук деактивирует себя сам — пост-процесс не погас бы. `On Activated` → `HorrorPostProcess_Spider.Activate()`, `On Deactivated` → `Deactivate()`.

&nbsp;
---

## Ивент комы — Event_ComaFlashback

Хоррор-момент через 5 секунд после того, как игрок открыл дверь лаборатории ID-картой: игрок теряет управление на ~6 секунд, картинка «плывёт», звучит затихающее сердцебиение, глаза закрываются, и на вдохе игрок приходит в себя.

**Не обычный `HorrorEvent`** — пара компонентов на одном объекте `/HorrorSystem/Event_ComaFlashback`:

- `HorrorEvent` — только триггер и задержка: `OnPuzzleSolved`, **Puzzle To Watch** = `/Env/1stFloor/Laboratory/Puzzle/CardLock/cardLock`, **Activation Delay** 4 с, **On Activated** → `ComaFlashbackEvent.Play()`. От открытия двери до приступа выходит 5 с: 0.5 с до `SetSolved()` + 4 с задержки + 0.5 с `Delay After Control Returns`. `Owns Background Music = false` — музыку глушит сам `ComaFlashbackEvent`, и только с начала приступа.
- `ComaFlashbackEvent` (`Assets/Scripts/Core/ComaFlashbackEvent.cs`) — вся секвенция.

Скрипты эффекта: `ComaFlashbackEvent.cs` + `ComaVisionPass.cs` (`Assets/Scripts/Effects/`, полноэкранный URP-пасс на ScriptableRenderPass/Render Graph) + `Assets/Shaders/ComaVision.shader` (плавающие двойные изображения, смыкающиеся веки, белая вспышка).

**Ход секвенции** (время от начала приступа; привязано к дорожке `Assets/sound/heartBit/heartBit.aif`):

| Время      | Что происходит                                                                             |
| ---------- | ------------------------------------------------------------------------------------------ |
| 0 с        | Игрок замирает (модальное состояние UI), музыка глушится, мир глохнет (low-pass)           |
| 0.3–4.3 с  | Удары сердца: картинка пульсирует (`_beatTimes`)                                           |
| 4.05–4.6 с | Глаза закрываются, голова опускается (`_flatlineTime`)                                     |
| 4.9 с      | Вздох из дорожки: вспышка, глаза открываются (`_reviveTime`)                               |
| 5.6 с      | Управление возвращается (`_releaseTime`), эффекты затухают ещё 1.5 с (`_afterglowSeconds`) |

**Ключевые поля `ComaFlashbackEvent`:**

- **Event Enabled** — главный выключатель; снять галочку = убрать ивент из игры.
- **Timeline:** `Beat Times` (моменты ударов дорожки — на них пульсирует картинка), `Flatline Time`, `Revive Time`, `Release Time`, `Afterglow Seconds`.
- **Vision:** шейдер, `Swim`, `Double Vision`, `White Flash` (0 — без вспышки).
- **Head Motion:** `Sway Degrees`, `Collapse Degrees`, `Collapse Drop`.
- **Sound:** `Heartbeat Clip` (вся дорожка целиком, играет один раз), пустые поля `Monitor Beep / Flatline / Drone / Revive Clip` просто пропускаются, `Muffled Cutoff Hz` (глухота мира на пике).
- **Delay After Control Returns** — ивент ждёт, пока игрок не занят (загадка, инвентарь, записка).

Музыка глушится через `MusicDirector.MuteForEvent()` / `RestoreAfterEvent()` самим `ComaFlashbackEvent`. Срабатывание сохраняется `HorrorEvent` через сейв (`horror_coma_flashback`) в момент решения замка — событие не повторится после загрузки. Если в сейве лаборатория уже открыта, а ивент ещё не срабатывал, он запустится вскоре после загрузки.
