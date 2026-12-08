using System;
using UnityEngine;

/// <summary>
/// Runs DelayedActionSequences only after the player has picked up a gated item
/// (e.g. the Spiral medallion). Optionally also requires a puzzle to be solved first.
/// Persists its fired state so a save where the item is already collected applies
/// the sequences instantly (RunInstant) instead of replaying delays.
/// </summary>
public class PickupGatedActionSequence : MonoBehaviour, ISaveable
{
    [Header("Save")]
    [SerializeField] private string _saveId;

    [Header("Gate")]
    [Tooltip("Предмет, подбор которого запускает последовательности.")]
    [SerializeField] private PickableItem _gatedItem;

    [Tooltip("Если задан — подбор предмета учитывается только после решения этой загадки.")]
    [SerializeField] private PuzzleModeController _requiredPuzzle;

    [Header("Sequences")]
    [Tooltip("Последовательности, запускаемые после подбора предмета.")]
    [SerializeField] private DelayedActionSequence[] _sequences;

    private bool _hasFired;
    private bool _puzzleSolvedLive;
    private bool _subscribedToPickup;

    // ── ISaveable ─────────────────────────────────────────────────────────────

    public string SaveId => _saveId;

    public string GetSaveData() => JsonUtility.ToJson(new SaveData { hasFired = _hasFired });

    public void LoadSaveData(string json)
    {
        var data = JsonUtility.FromJson<SaveData>(json);
        if (data.hasFired)
        {
            _hasFired = true;
            RunAll(instant: true);
        }
    }

    [Serializable]
    private struct SaveData
    {
        public bool hasFired;
    }

    // ── Unity Lifecycle ───────────────────────────────────────────────────────

    private void Awake()
    {
        SaveManager.Instance?.Register(this);
    }

    private void Start()
    {
        if (_hasFired) return;

        // A picked-up PickableItem destroys itself on save load —
        // a destroyed reference means the item is already in the inventory.
        bool itemTaken = _gatedItem == null;
        bool puzzleDone = _requiredPuzzle == null || _requiredPuzzle.IsSolved;

        if (itemTaken && puzzleDone)
        {
            // Save predates this component (no record) — catch up instantly.
            _hasFired = true;
            RunAll(instant: true);
            return;
        }

        if (_requiredPuzzle != null && !_requiredPuzzle.IsSolved)
        {
            _requiredPuzzle.OnSolved += HandlePuzzleSolved;
            return;
        }

        SubscribeToPickup();
    }

    private void OnDestroy()
    {
        SaveManager.Instance?.Unregister(this);

        if (_requiredPuzzle != null)
            _requiredPuzzle.OnSolved -= HandlePuzzleSolved;

        if (_gatedItem != null)
            _gatedItem.OnPickedUp -= HandlePickedUp;
    }

    // ── Gate ──────────────────────────────────────────────────────────────────

    private void HandlePuzzleSolved()
    {
        if (_hasFired || _puzzleSolvedLive) return;
        _puzzleSolvedLive = true;

        SubscribeToPickup();
    }

    private void SubscribeToPickup()
    {
        if (_subscribedToPickup) return;
        _subscribedToPickup = true;

        // The item may have been picked up earlier in this session, before subscribing.
        if (_gatedItem == null)
        {
            Fire();
            return;
        }

        _gatedItem.OnPickedUp += HandlePickedUp;
    }

    private void HandlePickedUp()
    {
        Fire();
    }

    /// <summary>
    /// Fires the gate: marks it as done, runs the sequences live (with delays) and saves.
    /// Called before PickableItem.NotifyPickedUp saves, so hasFired lands in the same snapshot.
    /// </summary>
    private void Fire()
    {
        if (_hasFired) return;
        _hasFired = true;

        RunAll(instant: false);
        SaveManager.Instance?.Save();
    }

    /// <summary>Runs all sequences — live (with delays) or instantly.</summary>
    private void RunAll(bool instant)
    {
        if (_sequences == null) return;

        foreach (var sequence in _sequences)
        {
            if (sequence == null) continue;

            if (instant)
                sequence.RunInstant();
            else
                sequence.Run();
        }
    }
}
