<!-- version: 28 -->

# Система достижений

## Как это работает в двух словах

```
Решён паззл / подобран предмет / открыта дверь (DoorsSet) / посещена комната
  └─ AchievementTracker (объект GameManager, Game-сцена)
       └─ AchievementService.Report*()
            ├─ обновляет counters и unlockedIds
            ├─ синхронно пишет achievements.json (persistentDataPath, НЕ папка saves/)
            └─ поднимает Unlocked / StateChanged
                 ├─ AchievementToastUI → тост-плашка (иконка слева + название, без подписи «получено»; якорь — правый нижний угол, горизонтальный слайд справа налево (quintic easing, 1.2 c), держится 3 c, уезжает 0.9 c; unscaled-время; видимость только позицией, CanvasGroup удалён)
                 └─ AchievementsScreenUI → список обновляется
```

- Хранилище — **отдельный файл** `achievements.json` в `persistentDataPath` (рядом с папкой `saves/`). Принципиально: слотовые сейвы `SaveManager` удаляются при **Новой игре** и в **титрах**, а ачивки должны их переживать. `StartNewGame(0)` трогает только `saves/slot_N.json`.
- Сервис — чистый статический класс (как статическое API `SaveManager`): без GameObject, работает и в меню, и в геймплее.
- «Начата» — производное состояние (прогресс > 0 и не получена), в файле не хранится и никуда не репортится: тост показывается только при получении.
- Запись синхронная и немедленная при каждом изменении — файл крошечный, краш не теряет прогресс.

## Каталог (2 ачивки)

Ассеты `AchievementDefinition` в `Assets/Data/Resources/Achievements/`. Создаются/дополняются редакторским меню **Tools → Escape → Generate Achievements** (`AchievementCatalogGenerator`): недостающие ассеты создаются, ручные правки и существующие файлы не затираются. Тип счётчика в генераторе резолвится по **имени** enum, а не по индексу — переупорядочивание `CounterType` не ломает генерацию. Каталог легко расширить: добавить строку в таблицу `Catalog` генератора и переводы в `Ru.asset`/`En.asset`. После правок PuzzlesSet-/DoorsSet-ссылок прогонять **Tools → Escape → Validate Achievements**.


| ID            | Условие                                    | Тип счётчика     |
| ------------- | ------------------------------------------ | ---------------- |
| `first_door`  | Открыть дверь палаты 7 (`door_room7_main`) | `DoorsSet`       |
| `rune_master` | Собрать все руны (24/24)                   | `RunesCollected` |


Локализация — ключи `achievement.<id>.title` / `.desc` (титулы/описания) и `ui.achievement.*` (кнопки, тосты, диалог сброса). Значения уже в `Ru.asset`/`En.asset`.

## Скрипты (`Assets/Scripts/Achievements/`)

- `**AchievementDefinition.cs**` — ScriptableObject: `_id` (стабильный, менять нельзя), `_counterType`, `_target`, `_requiredPuzzleIds` (для `PuzzlesSet`), `_requiredDoorIds` (для `DoorsSet`), `_icon`. Иконка может быть пустой — UI скрывает её. `CounterType.DoorsSet` добавлен **в конец** enum: ассеты сериализуют тип как int-индекс (rune_master = 4), вставка раньше сдвинула бы их типы молча.
- `**AchievementService.cs**` — статический: `RegisterDefinitions` (каталог из Resources; при регистрации вычищает из `_unlocked` ID, отсутствующие в каталоге ID — фантомы от переименований и рукопашного JSON), `ReportPuzzleSolved/ReportDoorOpened(doorSaveId)/ReportItemPickedUp/ReportRunesCollected/ReportRoomVisited/ReportGameFinished`, `GetProgress(def, out target)`, `IsUnlocked/IsStarted`, `ResetAll()`. События: `Unlocked`, `StateChanged`. Типы счётчиков покрывают будущие ачивки (паззлы X из N, предметы, комнаты, финал) — сейчас задействованы `DoorsSet` и `RunesCollected` (хранит максимум виденного значения — руны не исчезают). `ReportDoorOpened` принимает SaveId двери: в персистентный набор `openedDoorIds` (поле добавлено без bump версии) пишутся только ID из `DoorsSet`-определений — **общего счётчика дверей нет** (удалён: не нужен, только конкретная дверь).
**Миграция версии файла**: при несовпадении `version` прогресс НЕ стирается — файл апгрейдится in place (`EnsureLoaded` пишет warning и сохраняет с новой версией). Новые поля JsonUtility десериализует дефолтами, неизвестные отбрасывает сам — counters остаются осмысленными. Вайп только для битого/отсутствующего файла.
- `**AchievementTracker.cs**` — MonoBehaviour на объекте `GameManager` (Game-сцена), `[DefaultExecutionOrder(-9)]`. Подписывает сервис на источники (включая инстансное `InventorySystem.OnRunesChanged`) и регистрирует каталог (`AchievementCatalog.EnsureRegistered()`).
- `**AchievementCatalog.cs**` — ленивая загрузка каталога из Resources (`Achievements`); меню вызывает сам, трекер — тоже. Плюс Editor-хелпер `EnsureCatalogLoadedForValidation` (без записи в сервис).
- **Editor/**: `AchievementCatalogGenerator` (см. выше) и `AchievementValidator` — **Tools → Escape → Validate Achievements**: собирает все известные SaveId (сериализованные `_saveId` из .unity/.prefab — покрывает и puzzle-, и door-id, включая **prefab-override пары** `propertyPath: _saveId` → `value: X`, которые построчный inline-regex не ловит — плюс литералы из `Log("puzzle_solved", "...")` в исходниках) и проверяет, что каждый ID из `RequiredPuzzleIds` (PuzzlesSet) и `RequiredDoorIds` (DoorsSet) реально существует — опечатка иначе делает ачивку молча недостижимой (UI показывает 2/3 навсегда). Запускать после добавления/правки PuzzlesSet- и DoorsSet-ачивок.
- **UI/**: `AchievementsScreenUI` (полный экран, построение списка, сброс с диалогом), `AchievementListItemUI` (строка; список всегда показывает **все** ачивки, три состояния:

1. **Объявлена** (прогресса нет): иконка `BaseIcon` (спрайт `base` — медаль со знаком вопроса; если не задан — обычная иконка с тёмной полупрозрачной тонировкой `_declaredIconColor`), серые заголовок и описание, счётчика нет.
2. **В процессе** (`IsStarted`: прогресс > 0, не получена): иконка `StartedIcon` (серая версия арта, у `rune_master` это `runMasterGrey`; если не задана — обычная иконка с серой тонировкой `_startedIconColor`), серые тексты, счётчик `X/Y` появляется с первым прогрессом.
3. **Получена**: иконка в полном цвете, золотой заголовок, белое описание, метка «Получено» (`ui.achievement.unlocked_label`) вместо счётчика.

Иконки задаются в ассете `AchievementDefinition`: `_baseIcon` (состояние 1), `_startedIcon` (состояние 2, опционально), `_icon` (состояние 3).
**Спойлерные ачивки**: флаг `_spoilerHidden` в ассете — пока прогресса нет («объявленное» состояние, иконка-вопросик) вместо заголовка и описания показываются ключи `ui.achievement.hidden_title` («???») и `ui.achievement.hidden_description` («Секретное достижение…»); **первый собранный предмет раскрывает** реальный заголовок, описание и счётчик (`hideTexts = !started && !unlocked && SpoilerHidden`). Иконка остаётся видимой во всех состояниях.
Счётчик `X/Y` стоит **под иконкой**, описание — сразу под счётчиком (компактный блок в верхней половине карточки `AchievementItem.prefab`: Title y≈335–385, Icon y≈190–320, Progress y≈142–182, Description y≈54–134). Для бинарных ачивок (цель 1: дверь, финал игры) счётчик скрыт — показывается только метка «Получено» после разблокировки. **Версия 26: счётчик виден только у «в процессе» ачивок** (`!unlocked && started && target > 1`) — у «объявленной» с иконкой-вопросиком `0/Y` не показывается, счётчик возникает с первым собранным предметом. Версия 24 скрывала счётчик всем неполученным (откат 25), версия 26 — финальный компромисс. Тост показывается только при получении ачивки.), `AchievementToastUI` (тост с очередью, unscaled-время), `ResetAchievementsConfirmDialog` (паттерн `NewGameConfirmDialog`: `Show()` + событие `Confirmed`).

- **Кнопки подстраницы** (`Assets/Scripts/Buttons/`): `AchievementsPageBtn` и `AchievementsBackBtn` — зеркала `SoundSettingsBtn`/`SoundSettingsBackBtn`; `AchievementsPageBtn.OnEnable` сбрасывает подстраницу, если ESC закрыл всё меню при открытой панели.

## Экран ачивок

- **Game-сцена**: `/Canvas/MainMenu/AchievementsPanel` — подстраница меню паузы, по паттерну настроек звука (лежит внутри `MainMenu`, рядом с `SoundSettingsPanel`, поэтому ESC прячет её вместе с паузой). Кнопка `AchievementsBtn` в `/Canvas/MainMenu/MenuRoot` несёт `AchievementsPageBtn` (показывает панель, прячет `MenuRoot`); `BackBtn` панели несёт `AchievementsBackBtn` (обратное). `PauseMenuPageResetter` на `/Canvas/MainMenu` включает панель в `_subPages`. onClick обеих кнопок пуст. У `AchievementsScreenUI` в этой сцене `_backButton = null` — Back обрабатывает только `AchievementsBackBtn`.
- `AchievementsScreenUI.Open()/Close()` симметричны: `Close()` вызывает `UIManager.ClosePanel` только если `Open()` шёл через `UIManager.OpenPanel` (флаг `_isOpenedThroughUIManager`), иначе — обычный `SetActive(false)`. Это не даёт рассинхронизировать счётчик панелей (раньше Back в паузе возвращал управление игроку при открытой паузе).
- **Start-сцена**: панель на **собственном ScreenSpaceOverlay-канвасе** `/AchievementsCanvas` (order 250 — выше меню 100, ниже загрузочного оверлея 200). Причина: главное меню рисуется WorldSpace-канвасом на фоне 3D — полноэкранная тёмная панель на нём не читаема. Кнопка `Btn_Achievements` в `/MainMenuCanvas/MAIN/VerticalLayout` (onClick → `MainMenuController.OnAchievements` → `Open()`); `_menuRootToHide` прячет блок MAIN, Back-кнопка возвращает.
- Список перестраивается на `StateChanged` (лениво, через `_isListDirty` в `Update`) и при каждом открытии.

## Сброс ачивок

Кнопка **Сбросить ачивки** в самом экране → диалог подтверждения → `AchievementService.ResetAll()` — удаляет `achievements.json`, чистит состояние и пишет в консоль `[Achievements] All achievement progress has been reset.` После сброса строки остаются в списке, но в состоянии «не получено». Слотовый сейв не затрагивается. «Новая игра» и титры ачивки **не сбрасывают** (они удаляют только `saves/slot_N.json`).

**Только для разработки.** Кнопка сброса работает лишь в Editor и Development build (`#if UNITY_EDITOR || DEVELOPMENT_BUILD`, правило как у `DebugButtonsBlocker`). В релизе `AchievementsScreenUI.Awake` прячет `_resetButton`, а `OnResetClicked`/`OnResetConfirmed` ничего не делают, даже если кнопку подключат. Раскладка рассчитана на это: «Назад» — внизу (`y=45`), «Сбросить» — над ней (`y=100`), поэтому в релизе дыры не остаётся.

Раскладка (одинакова в Game и Start): Title — верх, высота 80; ScrollRect — отступы 40 по бокам, 130 сверху, 140 снизу; кнопки 260×45 по центру снизу. `DialogBox` 560×260 по центру, текст сверху, Accept/Cancel 190×50 рядом внизу (`x = ±110`). Важно: `LayoutElement` на этих объектах **ничего не задаёт** (нет родительского `LayoutGroup`) — размеры только через RectTransform. Именно из-за этого раньше `DialogBox` был 100×100, а кнопки перекрывали друг друга.

Диалог: GameObject с `ResetAchievementsConfirmDialog` — корень (полноэкранный блокер) и в сцене **неактивен**. `Show()` включает сам корень (это же запускает `Awake` и подписку кнопок) и внутренний `DialogBox`; `Hide()` выключает корень. Экран вызывает `Hide()` в `OnEnable`, чтобы диалог не остался открытым после переоткрытия. Структура одинакова в Game и Start.

## Интеграции (точки правки существующего кода)

- `ProgressLogger.PuzzleSolved` — теперь `Action<string>` (несёт SaveId из `Log("puzzle_solved", ...)`). Подписчик `IdleMusicTrigger` обновлён под новую сигнатуру.
- `PickableItem` — новое статическое событие `AnyItemPickedUp`, поднимается из `NotifyPickedUp()` (единственная воронка всех путей подбора).
- `EndGameCreditsView` — новое статическое событие `GameFinished`, поднимается в начале `CreditsRoutine` (до уничтожения DDOL-синглтонов и удаления сейва).
- `RoomVisibilityManager` — статическое `DiscoveredRoomCount` (заполняется в `Awake`, сброс в приватном конструкторе). Трекер передаёт его в `ReportRoomVisited` — цель «Исследователя» (когда вернётся в каталог) определяется рантаймом.
- `DoorInteraction.DoorOpened` — теперь `Action<string>` (несёт `_saveId` двери). Подписчики: `IdleMusicTrigger` (ID игнорирует — любая дверь = прогресс) и `AchievementTracker`. Баг-фикс: раньше `first_door` ловил **любую** дверь (`Action` без ID) — дверцы шкафчиков и столов провоцировали разблокировку; теперь ачивка завязана на `door_room7_main` через `DoorsSet`, остальные двери сервис просто игнорирует (общий счётчик `DoorsOpened`/`doorsOpened` удалён за ненадобностью).

## Важные детали

- Тосты работают на `unscaledDeltaTime` — всплывают и при паузе (`timeScale = 0`), тост-объект — последний ребёнок `/Canvas` в Game-сцене (поверх ScreenFader). При выключении объекта `OnDisable` останавливает корутины и сбрасывает `_isShowing` (прерванный тост отбрасывается, очередь продолжает в `OnEnable`) — иначе очередь залипала навсегда.
- `RoomsVisited`: каждый визит сразу пишется в файл. Число комнат сохраняется в `roomTarget` (последнее обнаруженное значение, не максимум) — меню показывает реальную цель. Пока `roomTarget <= 0`, ачивка не может разблокироваться (защита от ложного разблока). Поле добавлено без смены версии: старые файлы читают его как 0.
- Каталог регистрируется в сервис только один раз за сессию (`AchievementCatalog.EnsureRegistered` идемпотентен); повторная регистрация того же каталога безопасна.
- Проверено в Play Mode: разблокировка `first_door` (тост «Достижение получено — Дверь открыта»), `StartNewGame(0)` (слот стёрт — ачивка цела), `ResetAll` (файл удалён). Компиляция чистая.
- Версия 21: `first_door` переведён на `DoorsSet` (`door_room7_main`) — исправлен баг «любая дверь разблокировала ачивку». Play Mode прогон не делался: проверена только компиляция и валидатор (идиома Validate Achievements). У игроков, уже получивших `first_door` на чужой двери, разблокировка в `achievements.json` сохранится — `PruneUnlockedIds` удаляет только ID вне каталога; в dev-сборке сбрасывается кнопкой «Сбросить ачивки».
- Версия 22: удалён общий счётчик дверей — enum-тип `DoorsOpened` и поле сохранения `doorsOpened` убраны, `ReportDoorOpened(doorSaveId)` добавляет в набор только двери, перечисленные в `DoorsSet`-определениях. Компиляция чистая, валидатор проходит (258 ID).
- Версия 23: **проверено в Play Mode пользователем** — дверь палаты 7 разблокирует `first_door`, шкафчики игнорируются. Урок из бага «ачивка не засчиталась»: при удалении члена `CounterType` индексы в ассетах сдвигаются — ассеты (`first_door`→6, `rune_master`→4) надо править в том же коммите, иначе типы читаются как чужие (UI молча показывает прогресс 0/1).
- Версия 24: счётчик `X/Y` скрыт для всех неполученных ачивок (`AchievementListItemUI.Bind` — `showCounter` убран, `_progressText` активен только при `unlocked`). Компиляция чистая.
- Версия 25: счётчик возвращён — откат версии 24. Решение пользователя: число рун (24) не спойлер, `X/Y` для неполученных счётных ачивок нужен; скрыт только у бинарных (цель 1).
- Версия 26: счётчик скрывается у «объявленной» ачивки (прогресса нет, иконка-вопросик) — `showCounter = !unlocked && started && target > 1`. Появляется с первым собранным предметом (`started` = прогресс > 0). Компиляция чистая.
- Версия 27: у `rune_master` снят флаг `_spoilerHidden` — отменено версией 28.
- Версия 28: семантика `_spoilerHidden` изменена — спойлер скрывает заголовок/описание только пока прогресса нет; первая руна раскрывает тексты и счётчик (`AchievementListItemUI`: `hideTexts = !started && !unlocked && SpoilerHidden`). Флаг `_spoilerHidden: 1` возвращён в `rune_master.asset`. Компиляция чистая.
- Тест в Play Mode: `InventorySystem.AddItem` 24 рун → прогресс `24/24`, разблокировка `rune_master`, тост с эмблемой, иконка мешочка без мастера-эмблемы. Компиляция чистая.
- Привязка подстраницы к Game-сцене исправлена и проверена чтением инспектора (в версии 4 она была описана, но фактически отсутствовала); поведение кнопок в Play Mode пока не прогонялось.

## Связанные системы

- [Save System] — почему ачивки НЕ через `ISaveable`.
- [Endings and Credits Architecture] — точка `GameFinished`.
- [Progress Logger System] — источник `PuzzleSolved` с SaveId.