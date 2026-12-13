<!-- version: 7 -->

## Overview

The lighting system controls all runtime lights in the scene through named zones. Each lamp is a single self-contained `Lamp` component that owns its zone id, all its lights and (optionally) the emissive glow of its meshes — no per-child wiring required.

**Power chain:**

```
Generator restored (GeneratorPuzzleController)
  └─ LightingSystem.SetGeneratorReady(true)
       └─ Electric panel puzzle unlocked — fuse can be inserted

Electric panel puzzle solved (ElectricPuzzleController)
  └─ LightingSystem.ActivatePower()
       └─ SetPower(true) — general power ON for the first time
            ├─ Lamp — all room lights follow their switch states
            ├─ EmergencyLamp — red lamps turn OFF (power available)
            ├─ LightSwitch — room switches become interactive
            ├─ ElectricPanel — breaker becomes toggleable for scares
            └─ IPowerConsumer — any registered consumer reacts

ElectricPanel (after initial activation)
  └─ TogglePower() — scripted scares: power off → all dark, power on → restored
```

**Power model:**

- Power starts OFF — the electric panel puzzle must activate it first
- Generator must be restored before the electric panel puzzle can be solved
- After initial activation, `ElectricPanel` can toggle power on/off for scares
- When power is OFF → all lights disabled regardless of switch states, emergency lamps ON
- When power is ON → each zone reflects its own switch state independently, emergency lamps OFF
- Power state, generator readiness, and switch states are persisted via `SaveManager`

---

## Scripts

```
Assets/Scripts/Lighting/
├── Lamp.cs               — Lamp component + FlickerMode + LampEmissionMode enums, ILampZone implementation
├── ILampZone.cs          — interface implemented by Lamp, used by LightingSystem and room scripts
├── LightingSystem.cs    — singleton manager, ISaveable, power + generator state + IPowerConsumer registry
├── LightSwitch.cs       — per-room interactable switch
├── ElectricPanel.cs     — master breaker, IInteractable (locked until power is activated)
└── EmergencyLamp.cs     — red indicator lamp, IPowerConsumer

Assets/Scripts/Core/
└── IPowerConsumer.cs    — interface for devices that react to power state changes
```

> Примечание: скрипты `LightGroup.cs` (LightZone) и `ZoneEmission.cs` объединены в `Lamp.cs` и удалены. Все сцены и префабы мигрированы.

---

## IPowerConsumer

**File:** `Assets/Scripts/Core/IPowerConsumer.cs`

Interface for any device that should react to general power state changes. Register with `LightingSystem.RegisterConsumer()` — the current state is delivered immediately upon registration, and again whenever master power changes.

```csharp
public interface IPowerConsumer
{
    void OnPowerStateChanged(bool isPowered);
}
```

To use: implement the interface in any `MonoBehaviour` and call `LightingSystem.Instance?.RegisterConsumer(this)` in `Start()` (not `Awake()` — ensures other components' `Awake()` runs first), `UnregisterConsumer(this)` in `OnDestroy()`.

**Current implementations:**


| Script                 | File                                        | How it reacts                                                                                                                                              |
| ---------------------- | ------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `EmergencyLamp`        | `Lighting/EmergencyLamp.cs`                 | Red light + emission ON when power off, OFF when power on                                                                                                  |
| `LoopPuzzleController` | `Puzzle/LoopPuzzle/LoopPuzzleController.cs` | Disables all puzzle components (buttons, TV, spotlights) when power off. See [@ id="/Pages/Private/Loop Puzzle System.md" label="Loop Puzzle System"] |
| `ElevatorController`   | `Interaction/ElevatorController.cs`         | Blocks `MoveToFloor` and silences ambient music when power off. All 6 `ElevatorButton` components show "Нет электричества" and become non-interactive.     |
| `LaptopOS`             | `Puzzle/LaptopScripts/LaptopOS.cs`          | Laptop becomes non-interactive when power off                                                                                                              |
| `DecalSlideshow`       | `Decal/DecalSlideshow.cs`                   | Decal slideshow stops when power off                                                                                                                       |
| `ReelSpinner`          | `Puzzle/Projector/ReelSpinner.cs`           | Film reel stops spinning when power off; resumes (if allowed via `SetSpinning`) when power on                                                              |
| `DuckSoundZone`        | `Interaction/DuckSoundZone.cs`              | Duck lure sound fades out and stops entirely when power off                                                                                                |


---

## LightingSystem

**File:** `LightingSystem.cs`
Singleton. Add to one empty GameObject in the scene. Implements `ISaveable` — registers with `SaveManager` automatically.


| Field           | Description                                       |
| --------------- | ------------------------------------------------- |
| `Fade Duration` | Seconds for lights to fade in/out. `0` = instant. |


### Public API

```csharp
// Master power (щиток)
LightingSystem.Instance.SetPower(bool on);
LightingSystem.Instance.TogglePower();
bool powered = LightingSystem.Instance.IsPowered;

// Generator readiness
LightingSystem.Instance.SetGeneratorReady(true);
bool generatorReady = LightingSystem.Instance.IsGeneratorReady;

// Power activation (called by ElectricPuzzleController on solve)
LightingSystem.Instance.ActivatePower();
bool activated = LightingSystem.Instance.IsPowerActivated;

// Per-zone switch control
LightingSystem.Instance.SetZoneSwitch("Room1", true);
bool newState = LightingSystem.Instance.ToggleZoneSwitch("Corridor");
bool isOn = LightingSystem.Instance.GetZoneSwitchState("Storage");
bool isLit = LightingSystem.Instance.IsZoneLit("Room1"); // power AND switch both on

// Initial switch state for a new game (no save). Called by LightSwitch.Start();
// ignored if the zone already has a state (save was loaded).
LightingSystem.Instance.InitializeZoneSwitch("Room1", true);

// Performance suppression (used by RoomVisibilityManager, not persisted to saves)
LightingSystem.Instance.SetZoneRenderSuppressed("Corridor", true);
bool suppressed = LightingSystem.Instance.IsZoneRenderSuppressed("Corridor");

// Runtime shadow budget (used by RoomVisibilityManager, not persisted to saves)
LightingSystem.Instance.UpdateShadowZones(ISet<string> visibleZones, Vector3 playerPosition);

// Power consumer registration
LightingSystem.Instance.RegisterConsumer(myConsumer);
LightingSystem.Instance.UnregisterConsumer(myConsumer);

// Events
LightingSystem.Instance.OnPowerChanged         += (isPowered) => { };
LightingSystem.Instance.OnZoneSwitchChanged    += (zoneId, isSwitchedOn) => { };
LightingSystem.Instance.OnGeneratorReadyChanged += (isReady) => { };
```

### Save data

`LightingSystem` serialises master power state, generator readiness, power activation flag, and every zone's switch state into JSON via `ISaveable`. No manual setup required.

Backwards compatibility: old saves without `isGeneratorReady`/`isPowerActivated` are auto-migrated — if power was on, both flags are set to `true`.

### Fade deduplication

`ApplyToZone` tracks the last applied on/off state per zone (`_appliedZoneStates`) and ignores redundant transitions. Consequences:

- Toggling a switch while master power is OFF does **not** flash the lights — the zone is already dark, so no fade-out runs. (Before the fix, a redundant fade-out reset the lights to full intensity via `StopFlicker()` and re-enabled them for ~`Fade Duration`, producing a flash that died out.)
- A fade-out only runs when the zone was actually lit.
- Fade-in/out still runs on real transitions: power toggle, switch toggle of a powered zone, render-suppression changes, and save loading.

---

## Lamp

**File:** `Lamp.cs`
**Component:** one component per lamp, placed on ANY hierarchy level — on the lamp root, or directly on a standalone Light that highlights a room detail.

The component auto-discovers its lights and (optionally) emissive meshes:

```
NeonLamp (root — Lamp)          # Emission Mode = SyncWithLight
├── mesh                        # emission controlled
├── Point light (28)            # auto-found (children search)
└── Point light (29)            # auto-found

FillLight (Light — Lamp)        # Emission Mode = None, light-only
```


| Field                         | Description                                                                                                                  |
| ----------------------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| `Zone Id`                     | Zone name, e.g. `"Corridor"`, `"Room1"`. Case-sensitive.                                                                     |
| `Shadow Fade Duration`        | Seconds for shadows to fade in/out when the runtime budget toggles them. 0 = instant.                                        |
| `Extra Lights`                | Additional lights OUTSIDE this hierarchy that the lamp also controls. Child lights are always found automatically — list only foreign ones.  |
| `Flicker Mode`                | `None` / `Constant` / `Occasional`                                                                                           |
| `Flicker Min Multiplier`      | How dark flicker dips get (0 = blackout, 0.5 = half brightness)                                                              |
| `Flicker Frequency`           | Times per second the intensity is randomised (2–50 Hz)                                                                       |
| `Occasional Min/Max Interval` | Pause between flicker bursts (seconds)                                                                                       |
| `Occasional Min/Max Duration` | Length of each burst (seconds)                                                                                               |
| `Emission Mode`               | `None` — materials untouched (light-only lamps). `SyncWithLight` — glow mirrors the lights' state and flicker.               |
| `Renderers`                   | Emission targets (SyncWithLight only). Auto-found on this GameObject if empty.                                               |
| `Material Indices`            | Per-renderer material slot index (element i → renderers[i]). Omitted/out-of-range → slot 0.                                  |
| `Emission Color`              | Emission color multiplied into the emissive map.                                                                             |
| `Emission Intensity`          | HDR intensity of the glow. Values above 1 bloom when a volume is present.                                                    |


Multiple lamps sharing the same `Zone Id` are controlled together. Each lamp has its own flicker settings, so lamps within one zone can flicker independently.

With `Emission Mode = SyncWithLight` each renderer gets an **instantiated material**, so lamps sharing the same material asset react independently. Emission follows the same multiplier as the lights — on/off state, fade and every flicker dip are perfectly in sync (no external wiring needed; the old `IntensityMultiplierChanged` event is internal now).

**Public API (via `ILampZone`):**

```csharp
lamp.SetActive(bool on);                    // on/off + flicker control (preferred over Light.enabled)
lamp.SetIntensityMultiplier(float m);       // fade support, 0..1 of OriginalIntensity
lamp.SetShadowsActive(bool on);             // shadow casting on/off with smooth fade (shadow budget)
lamp.StopFlicker();                         // stop flicker, restore full intensity

lamp.ZoneId;                                // zone name
lamp.IsOn;                                  // true when logically on
lamp.OriginalIntensity;                     // max authored intensity among controlled lights
```

**Shadow fade (runtime shadow budget support):**

`SetShadowsActive` does not snap — shadows fade via `Light.shadowStrength` over the `Shadow Fade Duration` field (default 0.6 s), so the shadow pop-in when entering a room is invisible. On fade-in the light joins the shadow atlas immediately (strength 0 → invisible), on fade-out it leaves the atlas only after the fade completes, so the atlas cost follows the visual state. Lamps with authored `Shadow Type = No Shadows` are never touched.

**Flicker modes:**

- `None` — steady light, no variation
- `Constant` — flickers on every tick while the light is on. Use for "always nervous" lamps: e.g. `Min Multiplier = 0.08`, `Frequency = 18` gives continuous flicker dipping to near-blackout
- `Occasional` — long stable phase → short burst of rapid flicker → restore → repeat

Flicker stops automatically when the light is turned off (switch or panel) and resumes after it is turned back on. It does not conflict with the fade transition.

> Note: toggling a switch while master power is OFF never touches the lights — `LightingSystem` skips redundant fades, so no "flash then die out" occurs on unpowered zones.

---

## EmergencyLamp

**File:** `EmergencyLamp.cs`
Implements `IPowerConsumer`. Lamp that signals power status. By default works in emergency mode (ON when power is OFF), but can also act as a normal light (`_activeWhenPowered = true`).


| Power state                | Emergency mode (`_activeWhenPowered = false`) | Normal mode (`_activeWhenPowered = true`) |
| -------------------------- | --------------------------------------------- | ----------------------------------------- |
| OFF (no electricity)       | Red light + glass emission ON — red glow      | OFF                                       |
| ON (electricity available) | OFF — emission disabled                       | Red light + glass emission ON             |


All emergency lamps (`_activeWhenPowered = false`) share a single material (`lightRed.mat`). Emission is toggled directly on the shared material via `_EMISSION` keyword and `_EmissionColor` — every lamp reacts simultaneously. Lamps with `_activeWhenPowered = true` get an instantiated material to avoid conflicting with emergency lamps.

The lamp doubles as a **door lock indicator**: `SetLocked()` (red) / `SetUnlocked()` (green) change both the light color and the glass emission color. Wire them to `DoorInteraction.OnLocked` / `OnUnlocked`.

**Component placement:** on the lamp root GameObject. Auto-finds `Point Light` and `LampGlass` renderer in children.


| Field                 | Description                                                                                      |
| --------------------- | ------------------------------------------------------------------------------------------------ |
| `Active When Powered` | `false` = emergency mode (ON when power OFF, default). `true` = normal light (ON when power ON). |
| `Emergency Light`     | Red `Light` component. Auto-found in children.                                                   |
| `Lamp Glass Renderer` | `Renderer` on LampGlass mesh. Auto-found in children (`LampGlass`).                              |
| `Locked Color`        | Light color when the monitored door is locked. Default: red.                                     |
| `Unlocked Color`      | Light color when the monitored door is unlocked. Default: green.                                 |


**Scene setup:** `EmergencyLamp` is placed on all 7 room lamps:

```
/Env/2ndFloor/Room 1/lamp          ← EmergencyLamp
/Env/2ndFloor/Room 2/Props/lamp    ← EmergencyLamp
/Env/2ndFloor/Room 3/Props/lamp    ← EmergencyLamp
/Env/2ndFloor/Room 4/lamp          ← EmergencyLamp
/Env/2ndFloor/Room 5/Props/lamp    ← EmergencyLamp
/Env/2ndFloor/Room 6/lamp          ← EmergencyLamp
/Env/2ndFloor/Room 7/lamp          ← EmergencyLamp
```

Each lamp hierarchy:

```
lamp (root — EmergencyLamp)
├── Lamp          (MeshRenderer, LampGuard.mat)
├── LampBase      (MeshRenderer, LampGuard.mat)
├── LampGlass     (MeshRenderer, lightRed.mat)
└── Point Light   (UnityEngine.Light — red Spot)
```

---

## ElevatorController (power integration)

**File:** `Interaction/ElevatorController.cs`
Implements `IPowerConsumer` (in addition to `ISaveable`). The elevator cannot move and its ambient music stays silent until master power is on.


| Power state | Elevator behaviour                                  |
| ----------- | --------------------------------------------------- |
| OFF         | `MoveToFloor` blocked; ambient loop volume = 0      |
| ON          | `MoveToFloor` works normally; ambient loop restored |


The `HasPower` property reflects the current master power state. When power is off, the buttons remain **interactive** (`CanInteract()` always true, crosshair Hand) — pressing plays the interaction, but `MoveToFloor` does nothing because it checks `HasPower` internally. The prompt shows `_noPowerHint` («Нет электричества») via `GetInteractText()`.

**Inspector field:**


| Field          | Description                                                                    |
| -------------- | ------------------------------------------------------------------------------ |
| `_noPowerHint` | Text shown by elevator buttons when power is off. Default: "Нет электричества" |


**Scene objects:**

```
/Env/Lift/Elevator                                      ← ElevatorController (IPowerConsumer)
├── Button1                                             ← ElevatorButton (floor 2, inside cab)
├── Button1 (1)                                         ← ElevatorButton (floor 1, inside cab)
├── Button1 (2)                                         ← ElevatorButton (floor 0, inside cab)
/Env/2ndFloor/Corridor2stF/props/elevator_switch (1)    ← ElevatorButton (floor 2, call from 2nd floor)
/Env/1stFloor/Corridor1st/props/elevator_switch (1)     ← ElevatorButton (floor 1, call from 1st floor)
/Env/Basement/CorridorBasement/Props/elevator_switch (1) ← ElevatorButton (floor 0, call from basement)
```

---

## LightSwitch

**File:** `LightSwitch.cs`
Implements `IInteractable`. Add to any GameObject with a Collider.


| Field                    | Description                                                                                                                                                  |
| ------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Zone Id`                | Zone this switch controls. Must match `Lamp.Zone Id`.                                                                                                        |
| `Default Switch State`   | Switch state for a new game (no save). Pushed to `LightingSystem` via `InitializeZoneSwitch()` in `Start()`. Ignored when save data exists. Default: `true`. |
| `Interact Hint`          | Text shown in the interaction prompt when power is on.                                                                                                       |
| `No Power Hint`          | Text shown when master power is off. Default: «Нет питания».                                                                                                 |
| `Switch Handle`          | Optional Transform that rotates when toggled (lever/button mesh).                                                                                            |
| `Handle Rotation On/Off` | Local Euler angles for each handle state.                                                                                                                    |
| `Switch On/Off Clip`     | Audio clips played on toggle.                                                                                                                                |


The switch is **never blocked** — `CanInteract()` is always `true`. Without master power the switch still flips physically (animation + click sound) and its state is still tracked: lights will turn on when power is restored if the switch is in the ON position. The prompt shows `No Power Hint` when power is off, and `Выключатель [ВКЛ]` / `Выключатель [ВЫКЛ]` when power is on.

---

## ElectricPanel

**File:** `ElectricPanel.cs`
Implements `IInteractable`. Controls master power for all zones simultaneously.

**Locked until power is activated:** the breaker can only be toggled after the electric panel puzzle has activated power at least once (`IsPowerActivated`) AND the generator is still running (`IsGeneratorReady`). Before that, interaction is blocked and the hint shows "Щиток [Нет питания]".


| Field                       | Description                                                                      |
| --------------------------- | -------------------------------------------------------------------------------- |
| `Hint Powered On/Off`       | Interaction prompt text for each power state.                                    |
| `Hint Not Activated`        | Text shown before the electric panel puzzle has been solved.                     |
| `Power Indicator`           | Optional `Renderer` (e.g. small LED mesh) that changes material on power toggle. |
| `Indicator On/Off Material` | Materials assigned to the indicator per state.                                   |
| `Power On/Off Clip`         | Audio clips played when toggling power.                                          |


Saving is handled entirely by `LightingSystem` — `ElectricPanel` only drives the interaction and visuals.

---

## Scene setup

### 1 — LightingSystem GameObject

Create an empty GameObject, add `LightingSystem`. One per scene.

### 2 — Label lamps

Open a prefab. On the lamp root (or directly on a standalone `Light`), add `Lamp` and set `Zone Id`:

```
lamp_B (1)  →  Lamp  ZoneId="Corridor"   FlickerMode=Occasional  EmissionMode=None
lamp_B (2)  →  Lamp  ZoneId="Corridor"   FlickerMode=None        EmissionMode=None
lamp_ceil   →  Lamp  ZoneId="Room1"      FlickerMode=Constant    EmissionMode=SyncWithLight
```

### 3 — Add a switch per room

Any interactable GameObject in the room:

```
LightSwitch component
  Zone Id = "Room1"
  Switch Handle → (lamp lever Transform)
```

### 4 — Add the electric panel

```
ElectricPanel component
  Power Indicator → (LED Renderer)
  Indicator On Material  → mat_led_green
  Indicator Off Material → mat_led_off
```

### 5 — Emergency lamps

`EmergencyLamp` is already placed on all 7 room lamps. No manual setup required — the component auto-finds `Point Light` and `LampGlass` in children.

---

## Shadow distance (PC_RPAsset) — menu shadow pitfall

`m_ShadowDistance` in `Assets/Settings/PC_RPAsset.asset` is the shadow radius **measured from the camera**, not from lights. URP fades shadows to zero as receivers approach this radius, so objects near the camera-distance limit silently lose their shadows even when their lights have `Shadow Type = Soft Shadows`.

Known pitfall (start menu): the mannequin (`/MaidHolder`) sits ~14 m from the menu camera, and its shadow-casting lamp (`Point Light (6)`) ~13 m. When `m_ShadowDistance` was optimized down from 40 to 15 (commits between `8737bbd7` and `574efe9b`, Nov→Dec: `design reworke`, `helmet intrection`, "some light change"), the mannequin landed inside the fade zone and its menu shadow disappeared with no error anywhere. Restoring `m_ShadowDistance: 40` (kept 2048 shadowmap resolution and 2 cascades) brought the shadow back.

**Rule of thumb:** before changing `m_ShadowDistance` for optimization, check the camera→object distance for every visible menu silhouette that relies on realtime shadows. Menu camera `/Main Camera` in `Start.unity` is at `(2.68, 0.48, -2.27)`; keep `m_ShadowDistance` ≥ camera-to-object + ~25% fade margin.

## ShadowAtlas — recommended setup

URP shadow atlas fills up quickly with many spotlights. Per zone, designate **1–2 key lamps** to cast shadows (`Shadow Type = Soft Shadows`). Set all remaining lamps to `Shadow Type = No Shadows`.

When a zone is disabled (`light.enabled = false`), those lights exit the shadow atlas entirely, reducing GPU load automatically whenever rooms are unlit.

### Runtime shadow budget (RoomVisibility → LightingSystem)

Every shadow-casting light costs **hundreds of shadow-atlas draw calls** (all geometry in its frustum is re-rendered into the atlas). With ~13 shadow lamps lit across visible rooms this measured **+3200 draw calls per frame** — the single largest render cost in the scene.

The shadow budget solves this at runtime:

- `RoomVisibilityManager.ApplyActiveRooms` (after zone suppression) calls `LightingSystem.UpdateShadowZones(_activeZones, playerPosition)`.
- `LightingSystem` ranks the **visible** zones by distance from the player to each zone's nearest lamp and keeps shadow casting on the top `Max Shadow Zones` (currently 3 in the scene) + any zones listed in `Always Shadow Zones`.
- Every other lamp **keeps its light** but loses its shadows (`light.shadows = LightShadows.None`).

Fields on the `LightingSystem` object (`/LightingSystem`):


| Field                 | Default | Description                                                                                                         |
| --------------------- | ------- | ------------------------------------------------------------------------------------------------------------------- |
| `Max Shadow Zones`    | 2       | How many nearest visible zones cast shadows. 0 = budget off (all visible zones cast). 3 ≈ +30% more casters than 2. |
| `Always Shadow Zones` | —       | ZoneIds that cast shadows regardless of the budget, e.g. `Corridor` if corridor shadows matter visually.            |


**Measured draw calls (1st floor, 7 visible rooms):** 5914 batches with all shadows → ~3471 with budget 2. With shadows fully disabled the floor measured 2661 batches (lower bound).

The budget is applied differentially — only zones whose state changed get `SetShadowsActive`. The first application is always a full pass, because scene lamps may carry authored shadows that the initially-empty tracking set knows nothing about.

---

## Scripted events example

```csharp
// Power failure scare sequence
LightingSystem.Instance.SetPower(false);
await Task.Delay(3000);
LightingSystem.Instance.SetPower(true);

// Only the storage room lights come back on
LightingSystem.Instance.SetZoneSwitch("Corridor", false);
LightingSystem.Instance.SetZoneSwitch("Storage", true);

// React to zone changes for atmosphere
LightingSystem.Instance.OnZoneSwitchChanged += (id, isOn) =>
{
    if (id == "Corridor" && !isOn)
        AudioManager.Instance?.PlaySFX(electricCutClip);
};
```
