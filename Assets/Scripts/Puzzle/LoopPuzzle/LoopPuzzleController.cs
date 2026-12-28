using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct PaintingCondition
{
    [Tooltip("The painting column (Q1–Q4) this condition applies to.")]
    public PaintingColumn column;

    [Tooltip("Height the painting must be at for the symbol to appear.")]
    public PaintingHeight requiredHeight;

    [Tooltip("Spotlight that must be powered. Leave null if no spotlight required.")]
    public PaintingSpotlight spotlight;

    [Tooltip("Color the spotlight must be emitting for the symbol to appear. " +
             "For L3 set Green — it is synthesized from L2+L4. Set None to skip the color check.")]
    public LensColor requiredColor;

    [Tooltip("If true, the painting room light zone must be OFF for the symbol to appear.")]
    public bool requireRoomLightOff;

    [Tooltip("The symbol GameObject to show/hide (SpriteRenderer child on the painting).")]
    public GameObject symbolObject;
}

/// <summary>
/// Central controller for the Loop Puzzle. Evaluates all four PaintingConditions
/// on every state change and plays the solved cinematic when all symbols are visible.
/// Room light state is read from LightingSystem by zone ID — no direct reference needed,
/// so the light switch and room lights can live in any prefab.
/// Persists the solved state via ISaveable.
/// </summary>
public class LoopPuzzleController : MonoBehaviour, ISaveable, IPowerConsumer
{
    [Header("Save")]
    [SerializeField] private string _saveId = "loop_puzzle_controller";

    [Header("References")]
    [SerializeField] private LoopPuzzlePowerCircuit    _powerCircuit;
    [SerializeField] private DrawerDrag                _rewardDrawer;
    [Tooltip("Second (lower) reward drawer. Opens with the lower one during the cinematic " +
             "and snaps open on save restore. Optional.")]
    [SerializeField] private DrawerDrag                _rewardDrawerLower;
    [SerializeField] private SolvedLightFade           _solvedLight;

    [Tooltip("Puzzle mode controller on the ControlPanel. Exits puzzle mode when the " +
             "solved cinematic finishes. Auto-found in children if left empty.")]
    [SerializeField] private PuzzleModeController _puzzleMode;

    /// <summary>The puzzle mode controller of this puzzle (on the ControlPanel). Used by the physical buttons for the puzzle-mode interaction gate.</summary>
    public PuzzleModeController PuzzleMode => _puzzleMode;

    [Header("Power — General Electricity")]
    [Tooltip("TV camera controller. Disabled (blackout) when general power is off.")]
    [SerializeField] private PeepholeTVCamera _tvCamera;

    [Tooltip("TV channel switch button. Disabled when general power is off.")]
    [SerializeField] private TVChannelButton _tvChannelButton;

    [Tooltip("Spotlights parent GameObject. Deactivated when general power is off.")]
    [SerializeField] private GameObject _spotlightsParent;

    [Tooltip("Column buttons (Q1–Q4). Disabled when general power is off.")]
    [SerializeField] private PaintingColumnTrigger[] _columnButtons;

    [Tooltip("Power switch buttons (S1–S5). Disabled when general power is off.")]
    [SerializeField] private LoopPuzzleButton[] _powerButtons;

    [Header("Room Light Zone")]
    [Tooltip("ZoneId of the painting room lights in LightingSystem. " +
             "Must match the ZoneId on Lamp components.")]
    [SerializeField] private string _roomLightZoneId = "painting_room";

    [Header("Painting Conditions (Q1–Q4)")]
    [SerializeField] private PaintingCondition[] _conditions;

    [Tooltip("Minimum number of column button presses needed to solve a freshly randomized layout. " +
             "With the current button links the hardest layout needs 8.")]
    [SerializeField, Range(1, 8)] private int _minStartPresses = 6;

    /// <summary>A fresh layout may show at most this many paintings already at the right height (a decoy the player has to break).</summary>
    private const int MaxCorrectColumnsAtStart = 1;

    [Header("Solved Cinematic")]
    [Tooltip("Shared solved-cinematic component (same as in other puzzles). Wired via " +
             "PuzzleModeController.OnPuzzleSolved → PuzzleSolvedCinematic.PlayCinematic.")]
    [SerializeField] private PuzzleSolvedCinematic _solvedCinematic;

    private bool _isSolved;
    private bool _roomLightOff;
    private SpotlightLensButton[] _lensButtons;
    private SymbolFader[] _symbolFaders; // parallel to _conditions; null entry = no fader on that symbol

    /// <summary>True when every spotlight in _conditions is currently powered.</summary>
    public bool AreAllSpotlightsPowered { get; private set; }

    /// <summary>Raised when the "all spotlights powered" state changes. True = all powered.</summary>
    public event Action<bool> OnAllSpotlightsPoweredChanged;

    // Cached from save data — used to restore the solved visual state on load.
    private bool[] _savedSwitchStates;
    private int[]  _savedConditionLenses;

    /// <summary>True if the puzzle has been solved.</summary>
    public bool IsSolved => _isSolved;

    // ── ISaveable ──────────────────────────────────────────────────────────────

    public string SaveId => _saveId;

    public string GetSaveData()
    {
        var data = new SaveData { isSolved = _isSolved };

        if (_isSolved)
        {
            // Persist the winning configuration so it can be restored visually on next load.
            data.switchStates    = _powerCircuit != null ? _powerCircuit.GetAllSwitchStates() : null;
            data.conditionLenses = CollectConditionLenses();
        }

        return JsonUtility.ToJson(data);
    }

    public void LoadSaveData(string json)
    {
        var data = JsonUtility.FromJson<SaveData>(json);
        _isSolved            = data.isSolved;
        _savedSwitchStates   = data.switchStates;
        _savedConditionLenses = data.conditionLenses;
    }

    [Serializable]
    private struct SaveData
    {
        public bool   isSolved;
        public bool[] switchStates;     // S1–S5 states; null when puzzle is not yet solved
        public int[]  conditionLenses;  // LensColor cast to int per _conditions entry; -1 = no spotlight
    }

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        SaveManager.Instance?.Register(this);

        if (_puzzleMode == null)
            _puzzleMode = GetComponentInChildren<PuzzleModeController>(true);

        if (_solvedLight != null)
            _solvedLight.gameObject.SetActive(false);

        _lensButtons = GetComponentsInChildren<SpotlightLensButton>(true);
        CacheSymbolFaders();
    }

    private void Start()
    {
        // _roomLightOff must be initialised before both solved and unsolved paths.
        ReadRoomLightState();

        // Register as power consumer — receives current power state immediately.
        LightingSystem.Instance?.RegisterConsumer(this);

        if (_isSolved)
        {
            RestoreSolvedState();
            return;
        }

        // Pick a solvable starting layout that is far enough from the solution.
        // A layout loaded from a save is kept as is.
        if (!AnyColumnLoadedFromSave())
            RandomizeColumns();

        SubscribeToEvents();
        RefreshAllSymbols();
        UpdateAllSpotlightsPowered();
    }

    private void ReadRoomLightState()
    {
        if (LightingSystem.Instance != null)
            _roomLightOff = !LightingSystem.Instance.GetZoneSwitchState(_roomLightZoneId);
    }

    private void OnDestroy()
    {
        UnsubscribeFromEvents();
        SaveManager.Instance?.Unregister(this);
        LightingSystem.Instance?.UnregisterConsumer(this);
    }

    // ── IPowerConsumer ──────────────────────────────────────────────────────────

    /// <summary>
    /// Called by LightingSystem when general power changes.
    /// When power is off: disables puzzle logic (buttons, TV, spotlights,
    /// column triggers, power circuit) by setting enabled = false. Components
    /// remain visible and clickable — Interact() checks enabled and bails out,
    /// showing a "Нет электричества" hint so the player understands the button
    /// exists but is inactive. When power is restored: everything re-enables.
    /// </summary>
    public void OnPowerStateChanged(bool isPowered)
    {
        if (_isSolved) return;

        // TV — PeepholeTVCamera.OnDisable blacks out the screen,
        // OnEnable restores the RT material and camera.
        if (_tvCamera != null)
            _tvCamera.enabled = isPowered;

        // TV channel button — Interact() checks enabled.
        if (_tvChannelButton != null)
            _tvChannelButton.enabled = isPowered;

        // TV glitch effect.
        var glitch = _tvCamera != null ? _tvCamera.GetComponent<TVGlitchEffect>() : null;
        if (glitch != null)
            glitch.enabled = isPowered;

        // Spotlights — fully deactivate parent (all 4 lights).
        if (_spotlightsParent != null)
            _spotlightsParent.SetActive(isPowered);

        // Column buttons (Q1–Q4) — Interact() checks enabled on PaintingColumnTrigger.
        if (_columnButtons != null)
            foreach (var btn in _columnButtons)
                if (btn != null) btn.enabled = isPowered;

        // Power switch buttons (S1–S5) — Interact() checks enabled.
        if (_powerButtons != null)
            foreach (var btn in _powerButtons)
                if (btn != null) btn.enabled = isPowered;

        // Lens buttons (L1, L2, L4) — Interact() checks enabled.
        foreach (var btn in _lensButtons)
            btn.enabled = isPowered;

        // Power circuit — stops evaluating spotlight power.
        if (_powerCircuit != null)
            _powerCircuit.enabled = isPowered;
    }

    // ── Event Subscriptions ────────────────────────────────────────────────────

    private void SubscribeToEvents()
    {
        if (_powerCircuit != null)
            _powerCircuit.OnPowerChanged += OnAnyStateChanged;

        foreach (var cond in _conditions)
        {
            if (cond.column != null)
                cond.column.OnHeightChanged += OnAnyStateChanged;

            if (cond.spotlight != null)
                cond.spotlight.OnLensChanged += OnAnyStateChanged;
        }

        PaintingColumn.OnAnyMovingChanged += OnAnyColumnMovingChanged;

        if (LightingSystem.Instance != null)
            LightingSystem.Instance.OnZoneSwitchChanged += OnZoneSwitchChanged;
    }

    private void UnsubscribeFromEvents()
    {
        if (_powerCircuit != null)
            _powerCircuit.OnPowerChanged -= OnAnyStateChanged;

        foreach (var cond in _conditions)
        {
            if (cond.column != null)
                cond.column.OnHeightChanged -= OnAnyStateChanged;

            if (cond.spotlight != null)
                cond.spotlight.OnLensChanged -= OnAnyStateChanged;
        }

        PaintingColumn.OnAnyMovingChanged -= OnAnyColumnMovingChanged;

        if (LightingSystem.Instance != null)
            LightingSystem.Instance.OnZoneSwitchChanged -= OnZoneSwitchChanged;
    }

    // ── State Change Handlers ──────────────────────────────────────────────────

    private void OnAnyStateChanged()
    {
        RefreshAllSymbols();
        UpdateAllSpotlightsPowered();

        // Win condition is checked in OnAnyColumnMovingChanged when all columns stop.
        // For non-column state changes (spotlights, power, room light) check immediately
        // but only if no columns are currently moving.
        if (!PaintingColumn.IsAnyMoving)
            CheckWinCondition();
    }

    private void OnAnyColumnMovingChanged(bool anyMoving)
    {
        // All columns have stopped — safe to evaluate the win condition now.
        if (!anyMoving) OnAnyStateChanged();
    }

    /// <summary>
    /// Recomputes whether all condition spotlights are powered and fires
    /// OnAllSpotlightsPoweredChanged on change. Column buttons (Q1–Q4) stay
    /// locked until this becomes true — the player must solve the switch
    /// phase (S1–S5) before adjusting painting heights.
    /// </summary>
    private void UpdateAllSpotlightsPowered()
    {
        bool allPowered = true;
        foreach (var cond in _conditions)
        {
            if (cond.spotlight != null && !cond.spotlight.IsPowered)
            {
                allPowered = false;
                break;
            }
        }

        if (AreAllSpotlightsPowered == allPowered) return;
        AreAllSpotlightsPowered = allPowered;
        OnAllSpotlightsPoweredChanged?.Invoke(allPowered);
    }

    private void OnZoneSwitchChanged(string zoneId, bool isSwitchedOn)
    {
        if (zoneId != _roomLightZoneId) return;
        _roomLightOff = !isSwitchedOn;
        OnAnyStateChanged();
    }

    // ── Solved-state helpers ───────────────────────────────────────────────────

    /// <summary>
    /// Restores the full visual state of a solved puzzle from save data:
    /// powers the correct spotlights, applies lens colors, reveals symbols,
    /// and locks all player interactions.
    /// </summary>
    private void RestoreSolvedState()
    {
        // 1. Restore switch states → EvaluateAndApply lights the correct spotlights.
        //    Fallback for old saves written while _powerCircuit was unassigned
        //    (switchStates empty): brute-force a combination that powers all spotlights.
        if (_powerCircuit != null)
        {
            if (_savedSwitchStates != null && _savedSwitchStates.Length == _powerCircuit.SwitchCount)
            {
                _powerCircuit.RestoreSwitchStates(_savedSwitchStates);
            }
            else
            {
                Debug.LogWarning("[LoopPuzzleController] Saved switchStates missing/empty — " +
                                 "restoring via brute-forced solution.");
                ApplySolvingSwitchStates();
            }
        }

        // 2. Restore lens colors so spotlights show the correct tint.
        if (_savedConditionLenses != null)
        {
            for (int i = 0; i < _conditions.Length && i < _savedConditionLenses.Length; i++)
            {
                if (_conditions[i].spotlight == null || _savedConditionLenses[i] < 0) continue;
                _conditions[i].spotlight.SetLens((LensColor)_savedConditionLenses[i]);
            }
        }

        // 3. Show all symbols (faded in if SymbolFader is present).
        ShowAllSymbols();

        // 4. Unlock and snap-open the reward drawers to their solved state.
        if (_rewardDrawer != null)      _rewardDrawer.SnapOpen();
        if (_rewardDrawerLower != null) _rewardDrawerLower.SnapOpen();

        // 5. Prevent any further interaction with the puzzle controls.
        SetInteractionsLocked(true);
    }

    /// <summary>Locks or unlocks all puzzle buttons.</summary>
    private void SetInteractionsLocked(bool locked)
    {
        if (_powerCircuit != null) _powerCircuit.SetAllSwitchesLocked(locked);

        foreach (var columnButton in GetComponentsInChildren<PaintingColumnTrigger>(true))
            columnButton.SetLocked(locked);

        foreach (var lensButton in _lensButtons)
            lensButton.SetLocked(locked);
    }

    /// <summary>Collects the current lens color of each condition's spotlight as an int array.</summary>
    private int[] CollectConditionLenses()
    {
        var lenses = new int[_conditions.Length];
        for (int i = 0; i < _conditions.Length; i++)
            lenses[i] = _conditions[i].spotlight != null
                ? (int)_conditions[i].spotlight.CurrentLens
                : -1;
        return lenses;
    }

    // ── Symbol Logic ───────────────────────────────────────────────────────────

    /// <summary>Caches the fader of every symbol so state changes don't repeat GetComponent.</summary>
    private void CacheSymbolFaders()
    {
        _symbolFaders = new SymbolFader[_conditions.Length];
        for (int i = 0; i < _conditions.Length; i++)
        {
            if (_conditions[i].symbolObject != null)
                _symbolFaders[i] = _conditions[i].symbolObject.GetComponent<SymbolFader>();
            else
                Debug.LogWarning($"[LoopPuzzleController] Condition {i} has no symbolObject — " +
                                 "the puzzle cannot be solved.", this);
        }
    }

    private void RefreshAllSymbols()
    {
        for (int i = 0; i < _conditions.Length; i++)
            SetSymbolVisible(i, IsConditionMet(_conditions[i]));
    }

    private void ShowAllSymbols()
    {
        for (int i = 0; i < _conditions.Length; i++)
            SetSymbolVisible(i, true);
    }

    /// <summary>Shows or hides a symbol. Uses the SymbolFader animation when available.</summary>
    private void SetSymbolVisible(int index, bool visible)
    {
        GameObject symbol = _conditions[index].symbolObject;
        if (symbol == null) return;

        SymbolFader fader = _symbolFaders[index];
        if (fader == null) symbol.SetActive(visible);
        else if (visible)  fader.Show();
        else               fader.Hide();
    }

    private bool IsConditionMet(PaintingCondition cond)
    {
        bool heightOk    = cond.column != null && cond.column.CurrentHeight == cond.requiredHeight;
        bool spotlightOk = cond.spotlight == null || cond.spotlight.IsPowered;
        bool colorOk     = cond.spotlight == null
                           || cond.requiredColor == LensColor.None
                           || cond.spotlight.GetEffectiveColor() == cond.requiredColor;
        bool roomLightOk = !cond.requireRoomLightOff || _roomLightOff;
        return heightOk && spotlightOk && colorOk && roomLightOk;
    }

    // ── Win Condition ──────────────────────────────────────────────────────────

    private void CheckWinCondition()
    {
        if (_isSolved) return;

        foreach (var cond in _conditions)
            if (cond.symbolObject == null || !IsConditionMet(cond)) return;

        OnPuzzleSolved();
    }

    private void OnPuzzleSolved()
    {
        if (_isSolved) return;

        _isSolved = true;
        SetInteractionsLocked(true);
        Debug.Log("[LoopPuzzleController] Puzzle solved — starting solved cinematic.");
        // Shared cinematic (same pipeline as other puzzles). Puzzle mode is exited
        // under full black near the end of the clip via PaintCinematicSignals.
        // OnExitPuzzleMode — NOT here, otherwise the camera flies back to the
        // player before the fade completes.
        if (_solvedCinematic != null)
            _solvedCinematic.PlayCinematic();
    }

    private bool AnyColumnLoadedFromSave()
    {
        foreach (var cond in _conditions)
            if (cond.column != null && cond.column.WasLoaded) return true;
        return false;
    }

    /// <summary>
    /// Picks a random starting layout that needs at least _minStartPresses button presses to solve.
    /// Layouts are found by walking backwards from the solution through the actual button wiring,
    /// so every start is solvable whatever columns the buttons are linked to.
    /// No-op if a condition has no column assigned.
    /// </summary>
    private void RandomizeColumns()
    {
        foreach (var cond in _conditions)
            if (cond.column == null) return;

        var solution = new int[_conditions.Length];
        for (int i = 0; i < solution.Length; i++)
            solution[i] = (int)_conditions[i].requiredHeight;

        List<int[]> layouts = FindLayoutsByDistance(solution, out List<int> distances);

        var candidates = new List<int[]>();
        for (int i = 0; i < layouts.Count; i++)
            if (distances[i] >= _minStartPresses
                && CountMatches(layouts[i], solution) <= MaxCorrectColumnsAtStart)
                candidates.Add(layouts[i]);

        if (candidates.Count == 0)
        {
            Debug.LogWarning("[LoopPuzzleController] No starting layout needs " + _minStartPresses +
                             " presses — using the hardest one. Check the column button links.", this);
            candidates.Add(layouts[layouts.Count - 1]);
        }

        int[] start = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        for (int i = 0; i < start.Length; i++)
            _conditions[i].column.SetHeightImmediate((PaintingHeight)start[i]);
    }

    /// <summary>
    /// Breadth-first search from the solution using undone button presses.
    /// Returns every solvable layout, nearest first, with its minimum number of presses to solve.
    /// </summary>
    private List<int[]> FindLayoutsByDistance(int[] solution, out List<int> distances)
    {
        var layouts = new List<int[]> { solution };
        distances   = new List<int> { 0 };
        var visited = new HashSet<string> { string.Join(",", solution) };

        for (int current = 0; current < layouts.Count; current++)
        {
            foreach (var button in _columnButtons)
            {
                if (button == null) continue;

                var previous = (int[])layouts[current].Clone();
                for (int i = 0; i < previous.Length; i++)
                    if (button.MovesColumn(_conditions[i].column))
                        previous[i] = (previous[i] + PaintingColumn.HeightCount - 1) % PaintingColumn.HeightCount;

                if (!visited.Add(string.Join(",", previous))) continue;
                layouts.Add(previous);
                distances.Add(distances[current] + 1);
            }
        }

        return layouts;
    }

    /// <summary>Counts the columns that already stand at their solution height.</summary>
    private static int CountMatches(int[] layout, int[] solution)
    {
        int matches = 0;
        for (int i = 0; i < layout.Length; i++)
            if (layout[i] == solution[i]) matches++;
        return matches;
    }

    /// <summary>
    /// Debug reset: unlocks the controls and shuffles the paintings again. Switches and lenses
    /// keep their state, opened drawers stay open. Call from the Inspector context menu in Play Mode.
    /// </summary>
    [ContextMenu("Reset Puzzle")]
    private void ResetPuzzle()
    {
        if (!Application.isPlaying) return;

        _isSolved = false;
        SetInteractionsLocked(false);
        RandomizeColumns();

        // Unsubscribe first: after a normal solve the handlers are still attached.
        UnsubscribeFromEvents();
        SubscribeToEvents();

        ReadRoomLightState();
        RefreshAllSymbols();
        UpdateAllSpotlightsPowered();
        SaveManager.Instance?.Save();
        Debug.Log("[LoopPuzzleController] Puzzle reset.");
    }

    // ── Cheats ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Instantly solves the puzzle: sets all switches, lenses, and column heights
    /// to the correct solution, reveals all symbols, and fires the cinematic.
    /// Intended for the Tools/PuzzlesCheats menu — only works in Play Mode.
    /// </summary>
    public void AutoSolve()
    {
        if (_isSolved) return;
        if (!Application.isPlaying) return;

        if (_powerCircuit == null || _powerCircuit.SwitchCount == 0)
        {
            Debug.LogWarning("[LoopPuzzleCheats] LoopPuzzlePowerCircuit has no switches assigned.");
            return;
        }

        ApplySolvingSwitchStates();

        foreach (var cond in _conditions)
        {
            if (cond.spotlight != null && cond.requiredColor != LensColor.None)
                cond.spotlight.SetLens(cond.requiredColor);

            if (cond.column != null)
                cond.column.SetHeightImmediate(cond.requiredHeight);
        }

        ShowAllSymbols();
        OnPuzzleSolved();

        Debug.Log("<color=green>[LoopPuzzleCheats] Paint Puzzle has been force-solved!</color>");
    }

    /// <summary>Finds a switch combination that powers all spotlights and applies it.</summary>
    private void ApplySolvingSwitchStates() =>
        _powerCircuit.RestoreSwitchStates(FindSolvingSwitchStates());

    /// <summary>
    /// Brute-forces all 2^N switch combinations to find one that powers all spotlights.
    /// </summary>
    private bool[] FindSolvingSwitchStates()
    {
        var states = new bool[_powerCircuit.SwitchCount];

        for (int mask = 0; mask < (1 << states.Length); mask++)
        {
            for (int i = 0; i < states.Length; i++)
                states[i] = (mask & (1 << i)) != 0;

            if (_powerCircuit.CheckAllPoweredWith(states))
                return states;
        }

        // The last mask checked has every switch ON, so it doubles as the fallback.
        Debug.LogWarning("[LoopPuzzleController] No valid switch combination found — using all ON.", this);
        return states;
    }
}
