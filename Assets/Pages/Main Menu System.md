<!-- version: 17 -->

## Обзор

Стартовая сцена (`Start.unity`) открывается сплэш-экраном (см. [Splash Screen System](Splash%20Screen%20System.md)): логотипы поверх чёрного фона, версия билда, затем растворение в главное меню с синхронным прилётом камеры. Главное меню рендерится поверх сцены в режиме `ScreenSpaceCamera` через `Main Camera`. Переходы между экранами идут через общий `ScreenFader` (фейд в чёрное, подмена панели, обратный фейд). Переход в игру — через фейковый экран загрузки с фоновой подгрузкой сцены.

---

## Иерархия объектов

```
MainMenuCanvas              Canvas (ScreenSpaceCamera, Main Camera) + MainMenuController
├── MAIN                    Корень меню (_menuRoot) — анимация WindowPopUpBig
│   ├── VerticalLayout      Раскладка кнопок — MenuHoverEffect + MenuSelectionLines
│   │   ├── Btn_NewGame     Button → MainMenuController.OnNewGame
│   │   ├── Btn_LoadGame    Button → MainMenuController.OnLoadGame (скрыта, если сейва нет)
│   │   ├── Btn_Settings    Button → MainMenuController.OnSettings
│   │   └── Btn_Exit        Button → MainMenuController.OnExit
│   ├── Corner_Line1        Декоративная линия (floating)
│   └── Corner_Line2        Декоративная линия (floating)
├── Corner_Detail           Угловой декор (нижний) — _bottomFrameElements
├── Corner_Line1            Декоративная линия (floating)
├── Corner_Line2            Декоративная линия (floating)
└── VersionText             TMP + BuildVersionLabel — версия билда, левый нижний угол

SplashCanvas                Canvas (ScreenSpaceOverlay, sortingOrder 100) + SplashController + CanvasGroup
├── BlackBackground         Чёрный Image на весь экран, raycastTarget — блокирует клики в меню
├── LogoCompany             Image + CanvasGroup — логотип компании
├── LogoGame                Image + CanvasGroup — логотип игры
└── VersionText             TMP + BuildVersionLabel — версия видна весь сплэш

SettingsPanel               Панель настроек — SettingsPanelController
NewGameConfirmDialog        Попап подтверждения новой игры (неактивен по умолчанию)
    ├── DialogPanel         Тёмная панель по центру
    │   ├── ConfirmText     Текст вопроса (LocalizedTMP)
    │   └── ButtonsRow
    │       ├── Btn_Accept  Button → NewGameConfirmDialog.OnConfirm
    │       └── Btn_Cancel  Button → NewGameConfirmDialog.OnCancel
```

---

## Скрипты

### `MainMenuController` — `Assets/Scripts/Core/MainMenuController.cs`

Компонент на `MainMenuCanvas`. Обрабатывает кнопки главного меню (подключение через Inspector `onClick`). Hover- и click-звуки для всех `Button` под канвасом обеспечивает отдельный компонент `MenuButtonSounds` на том же объекте — контроллер оставил себе только переходный «boom» (`_transitionClip`).


| Метод                                                                     | Описание                                                                                                                       |
| ------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------ |
| `OnNewGame()`                                                             | Если сейв слота 0 существует и назначен `_newGameConfirmDialog` — показывает попап подтверждения; иначе сразу `StartNewGame()` |
| `OnNewGameConfirmed()` (приватно, через `NewGameConfirmDialog.Confirmed`) | `SaveManager.StartNewGame(0)` (чистит слот + запрашивает wake-up intro) → переход в игру                                       |
| `OnLoadGame()`                                                            | Проверяет `SaveManager.SlotHasSave(0)`, ставит `RequestLoadFromSlot(0)` → переход в игру                                       |
| `OnSettings()`                                                            | Скрывает `_menuRoot`, показывает `_settingsPanel`                                                                              |
| `OnSettingsClosed()`                                                      | Обратно: скрывает настройки, показывает меню                                                                                   |
| `OnExit()`                                                                | Выход из приложения (в Editor — выход из Play)                                                                                 |



| Поле                                    | Описание                                                                          |
| --------------------------------------- | --------------------------------------------------------------------------------- |
| `_settingsPanel`                        | Панель настроек                                                                   |
| `_menuRoot`                             | Корень блока меню, скрывается при открытии настроек                               |
| `_newGameConfirmDialog`                 | `NewGameConfirmDialog` — попап подтверждения; без него New Game чистит сейв сразу |
| `_loadingScreen`                        | `FakeLoadingScreen` перед переключением в геймплейную сцену                       |
| `_transitionFadeSeconds`                | Длительность фейда в чёрное (2.2 с); должна покрывать camera push                 |
| `_loadGameButton`                       | Кнопка Load Game — скрывается в `Start`, если сейва нет                           |
| `_cameraDolly`                          | `MenuCameraDolly` для push-forward бита при переходе                              |
| `_transitionClip` / `_transitionVolume` | Кинематик-«boom» при переходе в игру (громкость 1)                                |


### `NewGameConfirmDialog` — `Assets/Scripts/UI/NewGameConfirmDialog.cs`

На `MainMenuCanvas/NewGameConfirmDialog` (неактивен по умолчанию). Полноэкранный оверлей-затемнение + центрированная панель. `MainMenuController` в `Start` подписывается на событие `Confirmed` (и отписывается в `OnDestroy`).


| Элемент                 | Поведение                                                                          |
| ----------------------- | ---------------------------------------------------------------------------------- |
| `Show()`                | Активирует диалог (вызывает `MainMenuController.OnNewGame` при существующем сейве) |
| `OnConfirm()`           | Скрывает диалог, поднимает `Confirmed` → контроллер чистит сейв и переходит        |
| `OnCancel()` / `Hide()` | Скрывает диалог, сейв остаётся нетронутым                                          |


Кнопки Accept/Cancel автоматически получают hover/click звуки от `MenuButtonSounds` на канвасе. Тексты — через `LocalizedTMP` (ключи `ui.menu.new_game_confirm_*`).

### `MenuButtonSounds` — `Assets/Scripts/UI/MenuButtonSounds.cs`

Компонент на корне любого меню (`MainMenuCanvas` в Start.unity, `/Canvas/MainMenu` в Game.unity). В `Awake` подключает hover- и click-звуки ко всем `Button` под объектом, включая кнопки неактивных панелей подменю, через `AudioManager.PlayUISFX` — то есть звуки слышны и при `AudioListener.pause = true` (в паузе). При уничтожении снимает click-листенеры.


| Поле                            | По умолчанию | Описание                                                           |
| ------------------------------- | ------------ | ------------------------------------------------------------------ |
| `_hoverClip` / `_clickClip`     | —            | Звук наведения / клика (в сценах: `S_Click3.aif` / `S_Click2.aif`) |
| `_hoverVolume` / `_clickVolume` | `0.7`        | Громкость на SFX-шине                                              |


### Переход в игру (`BeginGameTransition`)

```
OnNewGame / OnLoadGame
  └─ BeginGameTransition()
       ├─ MusicDirector.FadeOutForLoadingScreen() — музыка затихает
       ├─ _cameraDolly.BeginLoadingPush() — камера подаётся вперёд
       └─ GameTransitionRoutine:
            ├─ ScreenFader.FadeIn(_transitionFadeSeconds) — экран в чёрное
            ├─ _menuRoot, настройки и NewGameConfirmDialog скрываются
            ├─ _loadingScreen.BeginLoading() — появляется экран загрузки
            └─ ScreenFader.FadeOut() — загрузка видна уже на чистом экране
```

Wake-up intro триггерится самим `SaveManager`: после очистки слота `SaveManager.Start()` в игровой сцене не находит сейва и запрашивает интро — единая точка решения для всех путей входа.

### `MenuCameraDolly` — `Assets/Scripts/Core/MenuCameraDolly.cs`

На камере меню. «Прибытие» в сцену: камера стартует со смещением назад (по view-направлению, чуть ниже) и плавно дрейфует в rest-позу с ease-out, пока стартовый фейд открывает сцену. Также проигрывает короткий push-forward при переходе к экрану загрузки (`BeginLoadingPush`, ease-in quad).


| Поле                          | По умолчанию | Описание                                                   |
| ----------------------------- | ------------ | ---------------------------------------------------------- |
| `_arrivalBackDistance`        | `2.2`        | Насколько позади rest-позы стартует камера (м)             |
| `_arrivalDropHeight`          | `0.35`       | Вертикальный сдвиг стартовой позы вниз (м)                 |
| `_arrivalDurationSeconds`     | `4`          | Длительность дрейфа (синхронизирована со стартовым фейдом) |
| `_loadingPushDistance`        | `1.2`        | Дистанция push-forward при переходе (м)                    |
| `_loadingPushDurationSeconds` | `1.2`        | Длительность push (должна закончиться под фейдом)          |


При `OnDisable` камера мгновенно возвращается в rest-позу. Всё на `Time.unscaledDeltaTime` (с ограничением кадра 0.05 с против хичей).

### `ScreenFader` — `Assets/Scripts/Core/ScreenFader.cs`

Singleton на Canvas с `CanvasGroup`. Полноэкранный фейд-оверлей: `FadeIn()` (в чёрное), `FadeIn(duration, targetAlpha)`, `FadeOut()` (в прозрачность). На `Time.unscaledDeltaTime`; при alpha > 0 блокирует raycast. Используется `MainMenuController`, `FakeLoadingScreen` и другими системами.

### `MenuBackgroundFade` — `Assets/Scripts/UI/MenuBackgroundFade.cs`

На полноэкранном `Image`-оверлее канваса меню. При старте сцены закрывает экран чёрным и плавно открывает меню из чёрного (smooth-step easing), параллельно с pop-up анимацией меню.


| Поле                      | По умолчанию | Описание                                     |
| ------------------------- | ------------ | -------------------------------------------- |
| `_overlay`                | —            | Overlay Image, анимируется alpha             |
| `_delayBeforeFadeSeconds` | `0.5`        | Пауза, чтобы pop-up анимация успела начаться |
| `_fadeDurationSeconds`    | `2.5`        | Длительность фейда (с)                       |


### `MenuHoverEffect` — `Assets/Scripts/UI/MenuHoverEffect.cs`

На `VerticalLayout`. Управляет hover-анимацией кнопок и декоративных элементов.

**Инициализация (Start + WaitForEndOfFrame):**

1. Ждёт один кадр — за это время `VerticalLayoutGroup` раскладывает кнопки
2. Находит все дочерние объекты с компонентом `Button` и сохраняет их исходные позиции
3. Добавляет `EventTrigger` (PointerEnter / PointerExit) к каждой кнопке через код
4. Инициализирует позиции декоративных элементов
5. **Отключает `VerticalLayoutGroup**` — с этого момента позиции кнопок управляются вручную

**При наведении на кнопку с индексом `i`:**

- Кнопки с индексом `< i` → цель смещается вверх на `_slideDistance`
- Кнопки с индексом `> i` → цель смещается вниз на `_slideDistance`
- Кнопка `i` → остаётся на месте
- `_topFrameElements` → смещаются вверх (если кнопка `i` не первая)
- `_bottomFrameElements` → смещаются вниз (если кнопка `i` не последняя)
- `_floatingElements` → каждый элемент получает тот же сдвиг, что и ближайшая к нему по Y кнопка

**Update:** позиции плавно интерполируются (`Vector2.Lerp`) с `Time.unscaledDeltaTime * _animationSpeed` — анимация работает при `Time.timeScale = 0`. При уходе курсора все элементы возвращаются на исходные позиции.


| Поле                   | По умолчанию | Описание                                                               |
| ---------------------- | ------------ | ---------------------------------------------------------------------- |
| `_slideDistance`       | `55`         | Расстояние в пикселях, на которое смещаются кнопки                     |
| `_animationSpeed`      | `12`         | Скорость Lerp-интерполяции                                             |
| `_topFrameElements`    | —            | Декор верхней границы рамки                                            |
| `_bottomFrameElements` | —            | Декор нижней границы рамки (`Corner_Detail`)                           |
| `_floatingElements`    | —            | Декор, движущийся с ближайшей кнопкой (`Corner_Line1`, `Corner_Line2`) |


### `MenuSelectionLines` — `Assets/Scripts/UI/MenuSelectionLines.cs`

На `VerticalLayout`. Двигает две горизонтальные линии-разделителя так, чтобы они обрамляли активную (hover) кнопку меню. Линии плавно скользят на unscaled time и остаются на последней hover-кнопке, когда курсор уходит. При старте первая кнопка выбирается автоматически.


| Поле              | По умолчанию | Описание                          |
| ----------------- | ------------ | --------------------------------- |
| `_topLine`        | —            | Линия над активным пунктом        |
| `_bottomLine`     | —            | Линия под активным пунктом        |
| `_padding`        | `8`          | Зазор между линией и краем кнопки |
| `_animationSpeed` | `12`         | Скорость скольжения               |


### `FakeLoadingScreen` — `Assets/Scripts/UI/FakeLoadingScreen.cs`

Фейковый полноэкранный экран загрузки с анимированным прогресс-баром. Геймплейная сцена грузится в фоне (`SceneManager.LoadSceneAsync`, `allowSceneActivation = false`, приоритет `BelowNormal`); сцена активируется, когда бар полон и сцена готова — кадр никогда не фризится на синхронной загрузке.

Публичное API: `Show()` (показать с нулевым баром) и `BeginLoading()` (показать и заполнить).

Константы: заполнение `2.2` с (ease-out, бар держится на 99% до готовности сцены), пауза на полном баре `0.2` с, head-start `1.2` с — тяжёлая загрузка откладывается, пока reveal-фейд не отыграл. Перед активацией сцены — фейд в чёрное через `ScreenFader`.


| Поле              | По умолчанию | Описание                                 |
| ----------------- | ------------ | ---------------------------------------- |
| `_progressSlider` | —            | Slider-прогрессбар (интерактив отключён) |
| `_progressLabel`  | —            | Опциональная подпись «%»                 |
| `_sceneToLoad`    | `"Game"`     | Геймплейная сцена                        |


---

## Настройки (ResolutionManager / SystemSettings / VideoSettings)

### `SystemSettings` — `Assets/Scripts/Core/SystemSettings.cs`

Статический класс настроек игрока в PlayerPrefs. Громкости (`MusicVolume` / `SfxVolume`, 0–1) пишутся в dB в exposed-параметры микшера (`ToDecibels`: 0 → −80 dB), слайдеры применяются мгновенно через `AudioManager.ResolveMixerExternal()`. Ключи префов: `Settings_MusicVolume`, `Settings_SfxVolume`, `Settings_MouseSensitivity`, `Settings_FieldOfView`, `Settings_QualityLevel`, `Settings_ResolutionWidth/Height`, `Settings_TargetFrameRate`, `Settings_FullScreenMode`.

- `SetMusicVolume` / `SetSfxVolume` / `SetMouseSensitivity` / `SetFieldOfView` / `SetQualityLevel` / `SetResolution` / `SetTargetFrameRate` / `SetFullScreenMode` — применяют и сохраняют.
- `MouseSensitivity` — множитель 0.1–2.0 (дефолт 1.0) поверх базовой чувствительности `FPSController.mouseSensitivity`; читается в `FPSController.HandleLook()` каждый кадр, поэтому применяется мгновенно.
- `FieldOfView` — вертикальный FOV камеры игрока в градусах, диапазон 45–90, дефолт 60 (совпадает с тюнинг-значением линзы Cinemachine на `PlayerCamera`; на 16:9 это ≈91° по горизонтали). Читается `CameraZoom` как базовый (не-зумовый) FOV. Сознательно хранится абсолютным значением, а не офсетом; слайдер настроек — целые градусы.
- `CameraZoom` (`Assets/Scripts/Player/CameraZoom.cs`) — на `PlayerCamera` (CinemachineCamera): держит RMB-зум (линза сужается до `zoomedFOV` = 40°) и применяет настройку FOV: `_defaultFOV = SystemSettings.FieldOfView`, линза перезаписывается каждый кадр, при смене настройки в паузе `SettingsPanelController` дёргает `CameraZoom.RefreshFieldOfView()`. `AspectRatioFov` (на рендер-камере, order 10000) поверх этого корректирует вертикальный FOV под фактическое соотношение сторон — потому настройка вертикальная, а не горизонтальная. Максимальный предел 90° даёт заметное перспективное искажение в узких коридорах («растянутый туннель») — при желании капается в `SystemSettings.MaxFieldOfView`.
- `ResetToDefaults(includeVideoSettings)` — сброс к дефолтам; громкости, чувствительность и FOV всегда, разрешение/частота кадров/оконный режим — только когда `includeVideoSettings` true (панель показывает видеоблок).
- `ApplyAtStartup()` — восстановление quality, window mode, разрешения и frame rate при запуске.
- Дефолтный window mode — borderless `FullScreenWindow`: несовпадающие пропорции letterbox'ятся чёрными полосами вместо растяжения. Exclusive fullscreen никогда не восстанавливается (ремапится в borderless).
- Разрешение хранится размерами (не индексом списка) — выбор переживает смену монитора; есть fallback на legacy-преф `Settings_ResolutionIndex`.

### `VideoSettingOptions` (файл `VideoSettings.cs`) — `Assets/Scripts/Core/VideoSettings.cs`

Статические опции для UI настроек: `Resolutions` — два крупнейших режима на каждое соотношение сторон, которое выдаёт дисплей (короткий список, включая не-нативные пропорции); `FrameRates = {60, 30}`; `DefaultFrameRate = 60`; `DefaultResolution` — текущая (нативная) или крупнейшая поддерживаемая. `ResolutionLabels()` — строки для UI.

### `ResolutionManager` — `Assets/Scripts/Core/ResolutionManager.cs`

Singleton, `[DefaultExecutionOrder(-50)]` — в `Awake` вызывает `SystemSettings.ApplyAtStartup()` в каждой сцене, чтобы видеонастройки применились раньше, чем их прочитает геймплей. Сама логика настроек — в `SystemSettings`, UI — в `SettingsPanelController` (`Assets/Scripts/UI/SettingsPanelController.cs`).

### Панель настроек Start.unity (`/MainMenuCanvas/SettingsPanel`)

Верхняя часть — звук: слайдеры «ГРОМКОСТЬ МУЗЫКИ», «ГРОМКОСТЬ ЭФФЕКТОВ» и «ЧУВСТВИТЕЛЬНОСТЬ МЫШИ» (с числовым значением справа). Ниже — `VerticalLayout` (spacing 4, LowerCenter, `MenuHoverEffect` + `MenuSelectionLines`):

1. `ResolutionButton` — «РАЗРЕШЕНИЕ: W x H» → `CycleResolution()`
2. `FrameRateButton` — «КАДРЫ В СЕКУНДУ: N» → `CycleFrameRate()`
3. `WindowModeButton` — «ОКНО: …» → `CycleWindowMode()`
4. `ResetSettingsBtn` — «СБРОСИТЬ НАСТРОЙКИ» (`ui.settings.reset_sound`) → `SettingsPanelController.ResetToDefaults()`
5. `LanguageBtn` — «ЯЗЫК: …» → `CycleLanguage()`
6. `Btn_Back` — «НАЗАД» → `OnSettingsClosed()`

Порядок циклических кнопок в VerticalLayout образует видеоблок (пункты 1–3), за ним — сброс и язык.

---

## Пауза и меню паузы

Логика паузы (ESC, `Time.timeScale`, курсор, музыка) живёт в `GameManager`:

- `SetPause(bool)`: `Time.timeScale = 0/1`, `AudioListener.pause = pause` — глушится весь звук, кроме источников с `ignoreListenerPause` (музыка меню паузы и UI-звуки через `AudioManager.PlayUISFX`), открывается `menuUI` через `UIManager`, музыка переключается `MusicDirector.PlayMenuMusic()` / `PlayGameMusic()`.
- ESC сначала закрывает открытый таб-инвентарь и не открывает паузу, пока открыта любая другая панель (`UIManager.IsAnyPanelOpen`).
- Курсор: разлочен при паузе или любой открытой панели (`UpdateCursorState`).

> `MenuScript` упразднён — класс пустой (deprecated), компонент можно смело удалить со сцены.

### Стиль меню паузы (Game.unity `/Canvas/MainMenu/MenuRoot`)

Меню паузы стилизовано под стартовое меню — те же текстовые пункты, hover-сдвиги и линии-разделители:

- Пункты — `Button` с прозрачным фоном (`Image` alpha 0) и `Text (TMP)`: Arial SDF Bold, UpperCase, 26pt, characterSpacing 5. ColorTint вешается на текст (беж `#E6D9B8` → белый на hover), навигация None.
- Порядок пунктов: Продолжить, Настройки (`SoundSettingsBtn`, ключ `ui.menu.settings`), В главное меню. Панель настроек (`SoundSettingsPanel`) открывается этой кнопкой; заголовок панели — тоже `ui.menu.settings` («НАСТРОЙКИ»).
- Панель настроек содержит два слайдера громкостей и слайдер `SensitivitySlider` («ЧУВСТВИТЕЛЬНОСТЬ МЫШИ», `ui.settings.sensitivity`, диапазон 0.1–2.0) — все с лейблами с суффиксом «(по умолчанию)», пока значение не менялось; справа от слайдера чувствительности — числовое значение (`ValueText`, формат `0.00`). FOV-слайдер в стартовом меню сознательно не размещается (теснит кнопку «НАЗАД») — настройка поля зрения живёт только в меню паузы Game.unity.
- Кнопка «СБРОСИТЬ НАСТРОЙКИ» (`ResetSettingsBtn`, ключ `ui.settings.reset_sound`, y=-322, под FOV-слайдером) сбрасывает громкости, чувствительность и FOV: у контроллера паузы `_resetIncludesVideoSettings = false`, видеоблока в панели нет (разрешение, частота кадров и оконный режим — только в Start.unity); «НАЗАД» (`BackBtn`, y=-378) — внизу панели.
- Debug-группа `MenuRoot/DebugSection` (Сохранить, Загрузить, Удалить дебаг-сейв, Сбросить прогресс, Выход) с приглушённым заголовком `DEBUG`. Скрытием группы управляет один `DebugButtonsBlocker` на самой `DebugSection` — в не-dev сборках (`#if !UNITY_EDITOR && !DEVELOPMENT_BUILD`) группа целиком деактивируется.
- На `MenuRoot`: `VerticalLayoutGroup` (spacing 8, MiddleCenter) + `MenuHoverEffect` (slide 10) + `MenuSelectionLines` (Line_Top / Line_Bottom, цвет беж с alpha 0.5) — компоненты переиспользованы из стартового меню, работают на unscaled time, то есть анимируются при `Time.timeScale = 0`.
- `MenuSelectionLines` выбирает первую кнопку при старте — при открытии паузы линии всегда обрамляют один из пунктов, а не весь список.
- Фон меню паузы (`/Canvas/MainMenu/Background`) — спрайт `Assets/Sprites/loading/pause.png` (импорт: Sprite / Single).
- `BackBtn` в панели настроек звука стилизован так же: прозрачный фон, ColorTint на тексте, «НАЗАД» Arial SDF Bold UpperCase 26pt, разрядка 5, размер 460×44. Проводка `SoundSettingsBackBtn` не затронута.
- На `/Canvas/MainMenu` висит `MenuButtonSounds` (те же клипы и громкость, что в стартовом меню) — звуки hover/click паузного меню и его панели настроек играют через `AudioManager.PlayUISFX` и не глушатся `AudioListener.pause`. Источник — `/AudioManager/UISFX` (2D, шина SFX2D, `ignoreListenerPause = true` в `AudioManager.Awake`).

---

## Фон загрузочного экрана по прогрессу

Загрузочный экран меняет картинку в зависимости от стадии прогресса игрока (`BuildingProgressStage`): `NoPower` → `loading.jpg` (тёмное здание), `PowerRestored` → `loading2.png` (свет включён). Стадия = «загадка с электричеством решена хоть раз» (`LightingSystem._isPowerActivated`), а не текущее состояние рубильника.

### `LoadingScreenTheme` — `Assets/Scripts/UI/LoadingScreenTheme.cs`

ScriptableObject-каталог (ассет `Assets/Data/LoadingScreenTheme.asset`): список пар «стадия → спрайт» + fallback. `GetBackground(stage)` возвращает спрайт с наибольшей стадией, не превышающей заданную. Новая картинка загрузочного экрана = новое значение `BuildingProgressStage` + одна запись в ассете — код сцен не меняется.

### Выбор стадии

- **Старт-сцена, «Загрузить»** (`MainMenuController.OnLoadGame`): `LightingSystem.IsPowerActivatedInSave(slot)` — статика, читает `slot_N.json` через `SaveManager.PeekEntityData` и парсит `isPowerActivated` у сущности `LightingSystem`. Сейва нет → `NoPower` (но кнопка Load и так скрыта).
- **Меню паузы, «В главное меню»** (`MainMenuItemBtn`): живое состояние — `LightingSystem.Instance.GetProgressStage()`.

В обоих случаях результат уходит в `FakeLoadingScreen.SetBackgroundStage(stage)` до `BeginLoading()`; экран подменяет спрайт у `Image` фона. Оба загрузочных экрана (`Start.unity /LoadingOverlayCanvas/LoadingScreen` и `Game.unity /Canvas/MainMenuLoadingScreen`) ссылаются на одну тему. New Game всегда рисует `NoPower` — стадия ставится только на Load и возврат из паузы.

---

## Добавление новой кнопки

1. Добавь дочерний объект с компонентом `Button` в `VerticalLayout`
2. `MenuHoverEffect` и `MenuSelectionLines` обнаружат её автоматически при следующем запуске — явная регистрация не нужна
3. Звук hover/click подключится автоматически — их вешает `MenuButtonSounds` на все кнопки под корнем меню (в обеих сценах)

## Добавление нового декоративного элемента

Определи, какой тип поведения подходит, и добавь `RectTransform` в соответствующий слот `MenuHoverEffect` в Inspector:


| Поведение                            | Слот                    |
| ------------------------------------ | ----------------------- |
| Двигается вверх с верхней кнопкой    | `Top Frame Elements`    |
| Двигается вниз с нижней кнопкой      | `Bottom Frame Elements` |
| Двигается вместе с ближайшей кнопкой | `Floating Elements`     |
