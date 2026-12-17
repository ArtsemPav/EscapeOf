<!-- version: 4 -->

# Система достижений

## Как это работает в двух словах

```
Решён паззл / подобран предмет / открыта дверь / посещена комната
  └─ AchievementTracker (объект GameManager, Game-сцена)
       └─ AchievementService.Report*()
            ├─ обновляет counters и unlockedIds
            ├─ синхронно пишет achievements.json (persistentDataPath, НЕ папка saves/)
            └─ поднимает Started / Unlocked / StateChanged
                 ├─ AchievementToastUI → тост «Достижение начато / получено»
                 └─ AchievementsScreenUI → список обновляется
```

- Хранилище — **отдельный файл** `achievements.json` в `persistentDataPath` (рядом с папкой `saves/`). Принципиально: слотовые сейвы `SaveManager` удаляются при **Новой игре** и в **титрах**, а ачивки должны их переживать. `StartNewGame(0)` трогает только `saves/slot_N.json`.
- Сервис — чистый статический класс (как статическое API `SaveManager`): без GameObject, работает и в меню, и в геймплее.
- «Начата» — производное состояние (прогресс > 0 и не получена), в файле не хранится. Тост «начато» показывается только за прогресс, заработанный в текущей сессии.
- Запись синхронная и немедленная при каждом изменении — файл крошечный, краш не теряет прогресс.

## Каталог (2 ачивки)

Ассеты `AchievementDefinition` в `Assets/Data/Resources/Achievements/`. Создаются/дополняются редакторским меню **Tools → Escape → Generate Achievements** (`AchievementCatalogGenerator`): недостающие ассеты создаются, ручные правки и существующие файлы не затираются. Каталог легко расширить: добавить строку в таблицу `Catalog` генератора и переводы в `Ru.asset`/`En.asset`.


| ID            | Условие                    | Тип счётчика     |
| ------------- | -------------------------- | ---------------- |
| `first_door`  | Открыть первую дверь (1/1) | `DoorsOpened`    |
| `rune_master` | Собрать все руны (24/24)   | `RunesCollected` |


Локализация — ключи `achievement.<id>.title` / `.desc` (титулы/описания) и `ui.achievement.*` (кнопки, тосты, диалог сброса). Значения уже в `Ru.asset`/`En.asset`.

## Скрипты (`Assets/Scripts/Achievements/`)

- `**AchievementDefinition.cs**` — ScriptableObject: `_id` (стабильный, менять нельзя), `_counterType`, `_target`, `_requiredPuzzleIds` (для `PuzzlesSet`), `_icon`. Иконка может быть пустой — UI скрывает её.
- `**AchievementService.cs**` — статический: `RegisterDefinitions` (каталог из Resources), `ReportPuzzleSolved/ReportDoorOpened/ReportItemPickedUp/ReportRunesCollected/ReportRoomVisited/ReportGameFinished`, `GetProgress(def, out target)`, `IsUnlocked/IsStarted`, `ResetAll()`. События: `Started`, `Unlocked`, `StateChanged`. Типы счётчиков покрывают будущие ачивки (паззлы X из N, предметы, комнаты, финал) — сейчас задействованы `DoorsOpened` и `RunesCollected` (хранит максимум виденного значения — руны не исчезают).
- `**AchievementTracker.cs**` — MonoBehaviour на объекте `GameManager` (Game-сцена), `[DefaultExecutionOrder(-9)]`. Подписывает сервис на источники (включая инстансное `InventorySystem.OnRunesChanged`) и регистрирует каталог (`AchievementCatalog.EnsureRegistered()`).
- `**AchievementCatalog.cs**` — ленивая загрузка каталога из Resources (`Achievements`); меню вызывает сам, трекер — тоже.
- **UI/**: `AchievementsScreenUI` (полный экран, построение списка, сброс с диалогом), `AchievementListItemUI` (строка: иконка затемнена до получения, после — белая; прогресс-счётчик скрыт для полученной), `AchievementToastUI` (тост с очередью, unscaled-время), `ResetAchievementsConfirmDialog` (паттерн `NewGameConfirmDialog`: `Show()` + событие `Confirmed`).
- **Кнопки подстраницы** (`Assets/Scripts/Buttons/`): `AchievementsPageBtn` и `AchievementsBackBtn` — зеркала `SoundSettingsBtn`/`SoundSettingsBackBtn`; `AchievementsPageBtn.OnEnable` сбрасывает подстраницу, если ESC закрыл всё меню при открытой панели.

## Экран ачивок

- **Game-сцена**: `/Canvas/AchievementsPanel` — подстраница меню паузы, по паттерну настроек звука. Кнопка `AchievementsBtn` в `/Canvas/MainMenu/MenuRoot` несёт `AchievementsPageBtn` (показывает панель, прячет `MenuRoot`); `BackBtn` панели несёт `AchievementsBackBtn` (обратное). `PauseMenuPageResetter` на `/Canvas/MainMenu` включает панель в `_subPages` — подстраница закрывается при повторном открытии паузы. onClick кнопки очищен (раньше дёргал `SetActive` напрямую).
- **Start-сцена**: панель на **собственном ScreenSpaceOverlay-канвасе** `/AchievementsCanvas` (order 250 — выше меню 100, ниже загрузочного оверлея 200). Причина: главное меню рисуется WorldSpace-канвасом на фоне 3D — полноэкранная тёмная панель на нём не читаема. Кнопка `Btn_Achievements` в `/MainMenuCanvas/MAIN/VerticalLayout` (onClick → `MainMenuController.OnAchievements` → `Open()`); `_menuRootToHide` прячет блок MAIN, Back-кнопка возвращает.
- Список перестраивается на `StateChanged` (лениво, через `_isListDirty` в `Update`) и при каждом открытии.

## Сброс ачивок

Кнопка **Сбросить ачивки** в самом экране → диалог подтверждения → `AchievementService.ResetAll()` — удаляет `achievements.json` и чистит состояние. Слотовый сейв не затрагивается. «Новая игра» и титры ачивки **не сбрасывают** (они удаляют только `saves/slot_N.json`).

## Интеграции (точки правки существующего кода)

- `ProgressLogger.PuzzleSolved` — теперь `Action<string>` (несёт SaveId из `Log("puzzle_solved", ...)`). Подписчик `IdleMusicTrigger` обновлён под новую сигнатуру.
- `PickableItem` — новое статическое событие `AnyItemPickedUp`, поднимается из `NotifyPickedUp()` (единственная воронка всех путей подбора).
- `EndGameCreditsView` — новое статическое событие `GameFinished`, поднимается в начале `CreditsRoutine` (до уничтожения DDOL-синглтонов и удаления сейва).
- `RoomVisibilityManager` — статическое `DiscoveredRoomCount` (заполняется в `Awake`, сброс в приватном конструкторе). Трекер передаёт его в `ReportRoomVisited` — цель «Исследователя» (когда вернётся в каталог) определяется рантаймом.

## Важные детали

- Тосты работают на `unscaledDeltaTime` — всплывают и при паузе (`timeScale = 0`), тост-объект — последний ребёнок `/Canvas` в Game-сцене (поверх ScreenFader).
- `RoomsVisited`: первая комната записывается в файл, но ачивка не может разблокироваться, пока число комнат не обнаружено (`_roomTarget <= 0` — защита от ложного разблока при первом визите).
- Каталог регистрируется в сервис только один раз за сессию (`AchievementCatalog.EnsureRegistered` идемпотентен); повторная регистрация того же каталога безопасна.
- Проверено в Play Mode: разблокировка `first_door` (тост «Достижение получено — Дверь открыта»), `StartNewGame(0)` (слот стёрт — ачивка цела), `ResetAll` (файл удалён). Компиляция чистая.
- Тест в Play Mode: `InventorySystem.AddItem` 24 рун → прогресс `24/24`, разблокировка `rune_master`, тост с эмблемой, иконка мешочка без мастера-эмблемы. Компиляция чистая.
- Привязка подстраницы к Game-сцене проверена чтением инспектора (компоненты и ссылки на месте, onClick очищен); поведение кнопок в Play Mode пока не прогонялось.

## Связанные системы

- [Save System] — почему ачивки НЕ через `ISaveable`.
- [Endings and Credits Architecture] — точка `GameFinished`.
- [Progress Logger System] — источник `PuzzleSolved` с SaveId.