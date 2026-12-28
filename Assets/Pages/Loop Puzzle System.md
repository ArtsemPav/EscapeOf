<!-- version: 13 -->

## Обзор

Головоломка «Комната с картинами» (`PaintPuzzle`). Игрок стоит в комнате управления и через глазок наблюдает за комнатой с четырьмя нишами (Q1–Q4). Задача — настроить высоту картин, цвет линз прожекторов и схему питания так, чтобы на всех четырёх полотнах одновременно проявились скрытые символы. Когда все символы видны, запускается кинематик и открываются ящики с наградой.

---

## Префаб

`Assets/Prefabs/puzzle/paint/PRF_PaintPuzzle.prefab`

```
PaintPuzzle                   ← LoopPuzzlePowerCircuit, LoopPuzzleController (IPowerConsumer)
├── Peephole                  ← глазок (+ BoxCollider, слой Interactable Layer)
│   ├── PeepholeCamera        ← CinemachineCamera (вид через глазок)
│   ├── Cube                  ← визуальная заглушка глазка
│   ├── TVCamera..TVCamera6   ← Camera (чистые, без скриптов)
├── tv
│   └── TV_CCTV_01            ← PeepholeTVCamera, TVGlitchEffect, TvMaidScareController
│       ├── PositionSwitch    ← TVChannelButton, ButtonPressAnimation, слой Interactable Layer
│       ├── pPlane1           ← экран; runtime-материал TVGlitch (slot 0)
│       └── TV_CCTV_02        ← корпус телевизора
├── ControlRoom
│   ├── PowerButtons
│   │   └── Button_S1..S5     ← LoopPuzzleButton, слой Interactable Layer
│   ├── ColumnButtons
│   │   └── Button_Q1..Q4    ← PaintingColumnTrigger, слой Interactable Layer
│   └── LensButtons
│       └── Button_L1..L4*   ← SpotlightLensButton, слой Interactable Layer
└── PaintingRoom
    ├── Spotlights
    │   └── Spotlight_L1..L4  ← PaintingSpotlight
    └── Paintings
        └── PaintingColumn_Q1..Q4  ← PaintingColumn
            ├── Symbol_Omega/Psi/Sigma/Delta  ← SpriteRenderer + SymbolFader
            └── ...
```

- `LensButtons` для L3 не нужна — синтетический прожектор.
- Мастер-рубильник S6 удалён: S1–S5 доступны сразу, гейт — общее электричество здания
(`IPowerConsumer`) и `_requirePower` на `ControlPanel`.

---

## Скрипты


| Файл                         | Назначение                                                                                                                                                  |
| ---------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `LensColor.cs`               | Enum: `None / Red / Blue / Yellow / Green`                                                                                                                  |
| `PaintingSpotlight.cs`       | Прожектор с линзой и синтезом                                                                                                                               |
| `SpotlightLensButton.cs`     | Кнопка смены линзы: 4 такта (0→1→2→3→0), поворот физического объекта, ISaveable                                                                             |
| `LoopPuzzleButton.cs`        | Рубильник питания S1–S5, текстурированный emission-гло, блокируется при решении                                                                             |
| `LoopPuzzlePowerCircuit.cs`  | Схема питания, Lights Out каскад, `SetAllSwitchesLocked()`, событие `OnPowerChanged`                                                                             |
| `LoopPuzzleController.cs`    | Центральный контроллер условий (ISaveable, IPowerConsumer), `AutoSolve()` для читов, `RandomizeColumns()` с минимальной дистанцией до решения                          |
| `PaintingColumn.cs`          | Ниша с изменяемой высотой (ISaveable), глобальный счётчик `IsAnyMoving`, события `OnMoveFinished` / `OnHeightChanged`                                       |
| `PaintingColumnTrigger.cs`   | Кнопка смены высоты: glow во время движения, флаги блокировки. Без питания `Interact()` выходит по `enabled`                                                                   |
| `SymbolFader.cs`             | Плавное появление символа с настраиваемым HDR-цветом свечения                                                                                               |
| `LoopPuzzlePowerCircuitEditor.cs`          | Кастомный Inspector для `LoopPuzzlePowerCircuit` — визуальный редактор матрицы смежности (в `Assets/Scripts/Editor/`)                                       |
| `SolvedLightFade.cs`         | Плавный фейд света решённой комнаты (`SolvedLight`)                                                                                                         |
| `ButtonPressAnimation.cs`    | Физическое нажатие кнопки                                                                                                                                   |
| `PeepholeTVCamera.cs`        | RenderTexture, циклический переключатель TV-камер, TVGlitch-материал на экране, blackout при отсутствии питания                                             |
| `TVGlitchEffect.cs`          | Случайные глитч-события: анимирует `_GlitchAmount` на материале экрана                                                                                      |
| `TVChannelButton.cs`         | `IInteractable` на кнопке ТВ; вызывает `PeepholeTVCamera.NextCamera()`; работает только в режиме паззла                                                     |
| `TvMaidScareController.cs`   | Одноразовый хоррор-скример: манекен горничной в кадре TV-камеры, ISaveable                                                                                  |
| `PaintCinematicSignals.cs`   | Мост Animation Events кинематика → ящики, свет, выход из режима загадки                                                                                     |


---

## Матрица активации


| Ниша          | Цвет луча                   | Высота | Символ |
| ------------- | --------------------------- | ------ | ------ |
| Q1 (Младенец) | Red (L1)                    | High   | Ω      |
| Q2 (Воин)     | Yellow (L2)                 | Low    | Ψ      |
| Q3 (Судья)    | Green (L2 Blue + L4 Yellow) | Mid    | Σ      |
| Q4 (Тень)     | Blue (L4)                   | Low    | Δ      |


Значение символа Δ (Q4) не задано — уточнить с дизайнером.

---

## Фазы загадки

1. **Питание**: нажимать S1–S5 так, чтобы горели все пять (см. «Схема питания»). Доступно сразу после включения общего электричества в здании. Пока не все прожекторы запитаны, кнопки высоты картин заблокированы.
2. **Символы**: через ТВ-глазок настроить высоты картин (Q1–Q4) и линзы (L1/L2/L4) — все 4 символа должны быть видны одновременно.
3. **Кинематик**: общая `PuzzleSolvedCinematic` — затемнение, камера на решённую комнату, выезд ящиков-награды, возврат управления, сохранение.

---

## Схема питания (LoopPuzzlePowerCircuit)

Рубильники S1–S5, доступны игроку сразу (гейт — общее электричество здания через `IPowerConsumer` и `_requirePower` на ControlPanel).

### Правила питания — цепочка пар

Каждый прожектор требует свою **пару соседних рубильников** по цепочке:


| Прожектор | Условие питания (AND) |
| --------- | --------------------- |
| L1        | S1 **и** S2           |
| L2        | S2 **и** S3           |
| L3        | S3 **и** S4           |
| L4        | S4 **и** S5           |


Все 4 прожектора горят **только когда все пять рубильников включены** — цель прозрачна.

### Lights Out — кольцо C5

Нажатие рубильника переключает его самого и двух соседей по кольцу (S1↔S2↔S3↔S4↔S5↔S1). Матрица задаётся в Inspector через визуальный редактор `LoopPuzzlePowerCircuitEditor`.

На корне загадки должен быть ровно один `LoopPuzzlePowerCircuit`. Каждая копия сама применяет каскад, и при чётном числе копий соседние рубильники перестают переключаться. От случайных дублей защищает `[DisallowMultipleComponent]`.

Матрица обратима над GF(2) (ранг 5) — решаема из любого состояния, решение единственно. Решение: **нажать каждую кнопку по одному разу** — каждый рубильник включится трижды (сам + от двух соседей) и останется гореть. Проверяется кнопкой **«Проверить (GF(2) анализ)»** в Inspector.

### Блокировка при решении

При решении загадки `LoopPuzzlePowerCircuit.SetAllSwitchesLocked(true)` блокирует все S1–S5.

---

## Блокировки взаимодействий

Два независимых источника блокировки `PaintingColumnTrigger` (Q1–Q4):


| Флаг                    | Причина                      | Кто ставит                                                |
| ----------------------- | ---------------------------- | --------------------------------------------------------- |
| `_isLockedBySpotlights` | Не все 4 прожектора запитаны | `OnAllSpotlightsPoweredChanged` из `LoopPuzzleController` |
| `_isLockedByPuzzle`     | Загадка решена               | `LoopPuzzleController` → `SetLocked(true)`                |


Фаза с высотами картин недоступна, пока не решена фаза рубильников.

### Гейт режима паззла

Все физические кнопки (`LoopPuzzleButton`, `PaintingColumnTrigger`, `SpotlightLensButton`, `TVChannelButton`) дополнительно проверяют `PuzzleModeController.IsActive` — взаимодействие запрещено, пока игрок не вошёл в режим паззла через ControlPanel. Контроллеры читаются через `LoopPuzzleController.PuzzleMode`. При отсутствии ссылки — обратная совместимость (кнопка работает).

При решении `LoopPuzzleController.SetInteractionsLocked(true)` блокирует: S1–S5 (`_powerCircuit.SetAllSwitchesLocked()`), все Q1–Q4 и линз-кнопки в детях.

---

## LoopPuzzleController

Реализует `ISaveable` (`_saveId = "loop_puzzle_controller"`) и `IPowerConsumer`.

### Условие победы (`PaintingCondition`, по одной на нишу)

```csharp
bool heightOk    = cond.column != null && cond.column.CurrentHeight == cond.requiredHeight;
bool spotlightOk = cond.spotlight == null || cond.spotlight.IsPowered;
bool colorOk     = cond.spotlight == null || cond.requiredColor == LensColor.None
                                  || cond.spotlight.GetEffectiveColor() == cond.requiredColor;
bool roomLightOk = !cond.requireRoomLightOff || _roomLightOff;
```

Условие считает один метод `IsConditionMet()`: по нему и показываются символы, и проверяется победа. Проверка победы откладывается, пока `PaintingColumn.IsAnyMoving`.

`SymbolFader` кэшируются в `Awake`. Повторный `Show()` / `Hide()` в том же состоянии не перезапускает фейд.

Если картину выключить посреди движения (например, при выгрузке сцены), `PaintingColumn.OnDisable` завершает движение и уменьшает общий счётчик. Иначе кнопки высоты остались бы заблокированными.

### Событие «все прожекторы запитаны»


| Член                            | Тип                  | Описание                                               |
| ------------------------------- | -------------------- | ------------------------------------------------------ |
| `AreAllSpotlightsPowered`       | `bool`               | Все прожекторы из `_conditions` запитаны               |
| `OnAllSpotlightsPoweredChanged` | `event Action<bool>` | Изменение `AreAllSpotlightsPowered` (true = все горят) |


Пересчитывается в `OnAnyStateChanged` / `OnZoneSwitchChanged` / `Start`.

### Рандомизация стартовых высот (`RandomizeColumns`)

Каждая кнопка двигает две картины на шаг вверх (Low → Mid → High → Low):

| Кнопка | Картины |
| ------ | ------- |
| Q1     | Q1 + Q2 |
| Q2     | Q2 + Q3 |
| Q3     | Q3 + Q4 |
| Q4     | Q4 + Q2 |

Не замыкай связи в кольцо из четырёх (Q4 → Q1): тогда достижимы только 27 раскладок из 81, а решение занимает 2–4 нажатия. При текущих связях достижимы все 81, решаема любая раскладка, самая дальняя — 8 нажатий.

Стартовая раскладка ищется обходом назад от решения по реальным связям кнопок. Берётся случайная раскладка, где до решения минимум `_minStartPresses` нажатий (default 6) и не больше одной картины уже стоит верно — это обманка, её придётся сдвинуть. Если хоть одна колонна загружена из сейва (`WasLoaded`), раскладка не меняется.

### Сохранение

`SaveData`: `isSolved` (всегда), `switchStates` и `conditionLenses` (только если решено). При загрузке решённой загадки — `RestoreSolvedState()`: конфигурация рубильников и линз восстанавливается, символы показываются, ящики мгновенно открыты, всё заблокировано. Старые сейвы (только `isSolved`) совместимы.

### Сброс для отладки

Play Mode → `PaintPuzzle` → Inspector на `LoopPuzzleController` → **Reset Puzzle** (контекстное меню). Сброс снимает блокировки и заново перемешивает высоты. Рубильники и линзы остаются как были, открытые ящики не закрываются. Состояние сразу сохраняется.

---

## Синтез цвета L3

`PaintingSpotlight` на L3 не имеет линзы: `_synthesisInputs = [L2, L4]`. L2 = Blue **и** L4 = Yellow → эффективный цвет Green; иначе None. Отключённые входы не дают ложного результата (`IsPowered` проверяется). Кнопка L3 не нужна.

---

## Интеграция с системой электричества

`LoopPuzzleController` реализует `IPowerConsumer` и регистрируется в `LightingSystem`. См. [@ id="/Pages/Private/Lighting System.md" label="Lighting System"].

При выключении общего питания: TV blackout (`PeepholeTVCamera`, `TVGlitchEffect`, `TVChannelButton` — `enabled = false`), рубильники, Q-кнопки и кнопки линз не нажимаются, спотлайты деактивированы (`SetActive(false)`), схема обесточена. При включении — всё восстанавливается. Объекты остаются видимыми — блокируется только взаимодействие: `Interact()` проверяет `enabled`. Выбранные линзы при отключении питания сохраняются.

### Условие `requireRoomLightOff` в `PaintingCondition`

Состояние света в PaintingRoom читается через `LightingSystem.GetZoneSwitchState(_roomLightZoneId)` (default `"painting_room"`). Для работы: на лампах в PaintingRoom должен быть `Lamp` с тем же `Zone Id`, а выключатель должен управлять той же зоной. Сейчас условие выключено у всех четырёх картин.

---

## Глазок и ТВ

Глазок на `PaintPuzzle` открывает вид через `PeepholeCamera` (CinemachineCamera): `UIManager.PushModalState()` блокирует движение игрока; выход — LMB / WASD / Esc через собственные `InputAction` (Player map отключён).

ТВ (`PeepholeTVCamera` на `TV_CCTV_01`): циклически активирует одну из N камер, рендерит в shared `RenderTexture` на экран `pPlane1` через шейдер `Assets/Shaders/TVGlitch.shader` (`Custom/TVGlitch`: `_BaseMap`, `_ScanlineCount`, `_NoiseAmount`, `_EmissionStrength`, `_GlitchAmount`, `_NoiseBrightness`, `_NoiseTint` и др.). `TVChannelButton` на `PositionSwitch` переключает камеры (`NextCamera()`). Символы на слое `TVOnly` видны только TV-камерам (`Main Camera` исключает слой в `Awake`).

Настройка яркости экрана: тускло — подними `_emissionStrength` (4–8); свечение — `_emissionColor` HDR > 1; `_noiseAmount` держи в 0.03–0.15.

### Шейдер TVGlitch — яркость и гамма шума

Слой шума не должен попадать в HDR, иначе всплеск статики ловит bloom и выбивается белым из тёмной CCTV-картинки. Пик шума = `1 × _NoiseTint × _NoiseBrightness × _EmissionStrength`; при дефолтах ≈ 0.75 (< 1, bloom не подхватывается).

- `_NoiseBrightness` (default 0.35) — относительная яркость статики. Поднимай, если шум слишком тусклый, но следи, чтобы пик оставался < 1.
- `_NoiseTint` (default тёплый серый 0.85/0.85/0.8) — тинт под палитру ТВ-картинки, чтобы шум не смотрелся нейтрально-белым.

---

## Хоррор-событие: манекен горничной (TvMaidScareController)

Одноразовый скример на `TV_CCTV_01`. Игрок N раз (`_switchesUntilScare`, default 4) должен попасть на камеру с манекеном (`_maidCameraIndex`, default 1 = TVCamera2) — манекен (`MaidHolder`) появляется стоя в кадре (`Animator`: параметр `State`, поза Stand = `_standStateValue` 3), звучит скример `S_DduckJump`, через `_standDuration` (1 с) — исчезновение за всплеском полного статика.

### Правила срабатывания

- **Одноразовость**: флаг `hasFired` сохраняется через `ISaveable` (`_saveId = "paint_tv_maid_scare"`). Прерванный показ тоже считается сработавшим (`_hasFired || _running`). После загрузки сейва — не повторяется никогда.
- **Переключение канала во время показа** — тихая отмена (`CancelScareQuietly`): манекен скрывается без всплеска помех, экран сбрасывается к нормальному шуму, но **скример доигрывает до конца** — звук играет на выделенном `AudioSource` (не через `AudioManager.PlaySFX`, который нельзя остановить выборочно). Событие всё равно считается сработавшим.
- Счётчик переключений учитывает только попадания на камеру манекена; само переключение каналов не модифицируется (`CameraSwitched` — событие-наблюдатель).

### Важные детали реализации

- `MaidHolder` в префабе начинается неактивным; контроллер дополнительно скрывает манекен в `Awake`/`OnEnable`.
- Порядок проверок в `OnCameraSwitched` критичен: отмена (`_maidVisible`) проверяется **до** гейта `_hasFired`, т.к. `StartScare` ставит флаг сразу при старте показа.
- Помехи при исчезновении: `_GlitchAmount` → `_staticPeak` (1) **и** `_NoiseAmount` → 1, затем плавный возврат к `_NoiseAmount` экрана за `_staticFadeOut` (0.6 с). Один `_GlitchAmount` плотного шума не даёт.
- Камеры: TVCamera (индекс 0), TVCamera2 (индекс 1) — манекен стоит в кадре второй.

---

## Чит-меню

**Tools → PuzzlesCheats → Solve Paint Puzzle** (Play Mode): `LoopPuzzleController.AutoSolve()` — брутфорсом находит комбинацию S1–S5, питающую все прожекторы, ставит линзы и высоты, запускает кинематик.