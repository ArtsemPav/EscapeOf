<!-- version: 1 -->

## Overview

Случайная гроза-атмосферика: изредка (по умолчанию раз в 20–30 минут) все зарегистрированные окна-источники вспыхивают синхронной процедурной молнией, а рядом с одним из них играет пространственный гром. Гром слышен только на разрешённых этажах и не слышен в «заглушенных» комнатах. Система независима от питания (`LightingSystem`) — молния работает и при выключенном master power.

```
StormLightningSystem (Director, singleton, /Env/StormLightningSystem)
  ├── StormLoop        — авто-цикл: initialDelay → gate → StrikeRoutine
  ├── StrikeRoutine    — один общий envelope для всех окон + гром
  ├── FlashLightRoutine — per-light jitter + delay, ramp/decay по envelope
  └── ThunderRoutine   — пауза → gate этажа/комнаты → 3D one-shot
        ↑
LightningBolt (на каждом свете) — саморегистрация в директоре
        ↑
RoomController.ContainsPoint — геометрическое определение комнаты игрока
```

## Scripts

```
Assets/Scripts/Lighting/
├── StormLightningSystem.cs  — дирижёр-синглтон: цикл, envelope, гром, гейты
└── LightningBolt.cs         — маркер-компонент на каждом свете-источнике
```

## LightningBolt

**File:** `Assets/Scripts/Lighting/LightningBolt.cs`

Компонент вешается прямо на `Light` (например, `/Env/2ndFloor/Room 5/Lighting/Point Light`). Ручная привязка к директору не нужна.

- **PeakIntensity** — авторская интенсивность света, снятая в `Awake`, становится пиком вспышки.
- **Brightness** — инспекторный множитель поверх авторской интенсивности.
- В `OnEnable` источник регистрируется в `StormLightningSystem` (с ретраем, если директор ещё не проснулся), в `OnDisable` — снимается с учёта.
- Свет не участвует в системе питания: директор держит его выключенным между вспышками.

## StormLightningSystem

**File:** `Assets/Scripts/Lighting/StormLightningSystem.cs`

Синглтон (`Instance`). Живёт на объекте `/Env/StormLightningSystem` в сцене `Game.unity`.

### Редкость (Timing)

| Поле | Значение в сцене | Смысл |
|---|---|---|
| `Initial Delay` | 120 s | пауза перед первым ударом после старта сцены |
| `Min Interval` | 1200 s | минимальная пауза между ударами (20 мин) |
| `Max Interval` | 1800 s | максимальная пауза (30 мин); после каждого удара бросается заново |

Гейт общий: его уважают и авто-цикл, и `TryStrike`, и `ForceStrike` — после любого удара ворота закрываются на полный случайный интервал. Единственное исключение — вспышка, уже идущая в данный момент: повторный вызов её не перебивает.

### Программный API

```csharp
// Уважает кулдаун; вернёт false, если ворота ещё закрыты или вспышка идёт.
if (StormLightningSystem.Instance.TryStrike()) { /* удар начался */ }

// Обход кулдауна: квесты, скримеры, scripted events.
StormLightningSystem.Instance.ForceStrike();

// Событие: стреляет при каждом реально начавшемся ударе (любого происхождения).
StormLightningSystem.Instance.StrikeStarted += () => { /* реакция на удар */ };

// Сколько секунд осталось до следующего разрешённого удара (0 = готов).
float left = StormLightningSystem.Instance.CooldownRemaining;
```

Также в инспекторе доступен `[ContextMenu] Test Strike` (на `ForceStrike`) для мгновенного теста.

### Flash Envelope (StrikeSettings)

Каждый удар генерирует новую процедурную огибающую: количество ударов (`MinStrikes`–`MaxStrikes`), пики как долю от пика света (`Min/MaxPeakFraction`), микрогорка (`Min/MaxRamp`), затухание (`Min/MaxDecay`; последний удар всегда затухает дольше всех), паузы между ударами (`Min/MaxPause`) и опциональный дрожащий хвост (`TailChance`, `Min/MaxTailDuration`). Все окна играют ОДНУ огибающую синхронно.

### Гром (Thunder Audio)

- Клипы берутся из `_thunderClips`; случайный выбор без повтора предыдущего клипа.
- Задержка после вспышки: `Min/MaxThunderDelay`.
- Воспроизведение — `AudioManager.Play3DOneShot` в точке случайного источника (приоритет — источники этажа игрока), громкость `_thunderVolume`, жёсткий 3D-cutoff `_thunderMaxDistance`.

### Гейты слышимости

Гром играет только если выполнены ОБА условия:

1. **Этаж.** Имя папки этажа (`/Env/<Floor>/...`) игрока — на основе геометрии: `RoomController.ContainsPoint` по позиции из `RoomVisibilityManager.GetPlayerPosition()`, без опоры на ивенты и имена комнат. Список: `_thunderAudibleFloors` (в сцене: `2ndFloor`, `1stFloor`).
2. **Комната не в mute-списке.** `_thunderMutedRooms` — комнаты, где грома не бывает НИКОГДА даже на разрешённом этаже. Совпадение — по подстроке имени комнаты, без учёта регистра. В сцене: `Procedural`, `Laboratory`, `Pantry 2`, `Bathroom1ndFloor`, `Bathroom2ndFloor`, `NurseryRoom`, `Morgue`, `Vent`, `CoridorFDoor`.

Если игрок ни в одной комнате (например, в лифте вне границ комнат) — гром молчит.

### Per-Light Variation

- `Per Light Jitter` — случайный множитель пика на каждое окно в каждом ударе (0 = все окна равные).
- `Per Light Delay` — случайная задержка старта окна (до 0.04 s), чтобы дальние окна «отставали» на кадр-два.

## Настройка в сцене

Источники молнии (с компонентом `LightningBolt` на `Light`):

```
/Env/2ndFloor/Room 1/Lighting/Point Light
/Env/2ndFloor/Room 4/Lighting/Point Light
/Env/2ndFloor/Room 5/Lighting/Point Light
```

Директор: `/Env/StormLightningSystem` (Game.unity) — все клипы грома (`Assets/sound/thunder/`), интервалы и mute-список редактируются в инспекторе.

## Зависимости

- `RoomVisibilityManager` — позиция игрока (`GetPlayerPosition`).
- `RoomController` — геометрия комнат (`ContainsPoint`).
- `AudioManager` — пространственный one-shot (`Play3DOneShot`).
