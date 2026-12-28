using UnityEngine;

/// <summary>
/// Button in the control room that advances the height of two linked paintings.
/// Locked until all spotlights are powered (the switch part of the puzzle is solved).
/// Glows while paintings are in motion and locks all column buttons during that time.
/// </summary>
public class PaintingColumnTrigger : MonoBehaviour, IInteractable
{
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static readonly int EmissionMapId   = Shader.PropertyToID("_EmissionMap");
    private static readonly int BaseMapId       = Shader.PropertyToID("_BaseMap");

    [Header("Interaction")]
    [Tooltip("Localization key for the idle hint. Override per instance for a specific label (e.g. 'Поднять картину'). Empty value uses the generic press hint.")]
    [SerializeField] private string _interactTextKey = LocalizationKeys.InteractPress;

    [Header("Linked Columns")]
    [Tooltip("The primary painting column this button controls.")]
    [SerializeField] private PaintingColumn _primaryColumn;
    [Tooltip("The second column that also advances on press. Do not link the four buttons into a closed ring " +
             "(Q1-Q2-Q3-Q4-Q1): that leaves only 27 of 81 layouts and the puzzle solves itself in 2-4 presses.")]
    [SerializeField] private PaintingColumn _linkedColumn;

    [Header("Power")]
    [Tooltip("Power state source. If not assigned, searched automatically via GetComponentInParent. " +
             "Column stays locked until ALL spotlights are powered (the switch part of the puzzle is solved).")]
    [SerializeField] private LoopPuzzleController _puzzleController;

    [Header("Puzzle Mode")]
    [Tooltip("PuzzleModeController this button belongs to. The button only responds while that puzzle mode is active. If not assigned, taken from the LoopPuzzleController.")]
    [SerializeField] private PuzzleModeController _puzzleMode;

    [Header("Indicator")]
    [SerializeField] private Renderer _indicatorRenderer;

    [Header("Emission — Active")]
    [Tooltip("HDR emission color while the paintings are moving. Values above 1 activate Bloom.")]
    [ColorUsage(showAlpha: false, hdr: true)]
    [SerializeField] private Color _activeEmissionColor = new Color(0f, 4f, 0.5f, 1f);

    private Material _indicatorMaterial;
    private Texture  _albedoTexture;
    private int      _pendingMoves;

    // ── Lock flags (independent reasons to block interaction) ──────────────────
    private bool _isLockedByPuzzle;
    private bool _isLockedBySpotlights = true; // locked until all spotlights are powered

    private bool IsBlocked => _isLockedByPuzzle || _isLockedBySpotlights || PaintingColumn.IsAnyMoving;

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        if (_indicatorRenderer != null)
        {
            _indicatorMaterial = _indicatorRenderer.material;
            _indicatorMaterial.EnableKeyword("_EMISSION");
            _albedoTexture = _indicatorMaterial.GetTexture(BaseMapId);
        }

        SubscribeToColumn(_primaryColumn);
        SubscribeToColumn(_linkedColumn);

        SetGlow(false);
    }

    private void Start()
    {
        if (_puzzleController == null)
            _puzzleController = GetComponentInParent<LoopPuzzleController>();

        if (_puzzleController != null)
        {
            _puzzleController.OnAllSpotlightsPoweredChanged += OnAllSpotlightsPoweredChanged;
            _isLockedBySpotlights = !_puzzleController.AreAllSpotlightsPowered;
        }
        else
        {
            _isLockedBySpotlights = false;
            Debug.LogWarning("[PaintingColumnTrigger] LoopPuzzleController not found in parents. Spotlight lock disabled.", this);
        }

        if (_puzzleMode == null)
            _puzzleMode = _puzzleController != null ? _puzzleController.PuzzleMode : null;
    }

    private void OnDestroy()
    {
        UnsubscribeFromColumn(_primaryColumn);
        UnsubscribeFromColumn(_linkedColumn);

        if (_puzzleController != null)
            _puzzleController.OnAllSpotlightsPoweredChanged -= OnAllSpotlightsPoweredChanged;

        if (_indicatorMaterial != null)
            Destroy(_indicatorMaterial);
    }

    // ── Power ──────────────────────────────────────────────────────────────────

    /// <summary>Called when the "all spotlights powered" state changes.</summary>
    private void OnAllSpotlightsPoweredChanged(bool allPowered)
    {
        _isLockedBySpotlights = !allPowered;

        if (_isLockedBySpotlights)
            SetGlow(false);
    }

    // ── Column event subscriptions ─────────────────────────────────────────────

    private void SubscribeToColumn(PaintingColumn column)
    {
        if (column == null) return;
        column.OnMoveFinished += OnLinkedColumnFinished;
    }

    private void UnsubscribeFromColumn(PaintingColumn column)
    {
        if (column == null) return;
        column.OnMoveFinished -= OnLinkedColumnFinished;
    }

    /// <summary>Called when one of the linked columns finishes its animation.</summary>
    private void OnLinkedColumnFinished()
    {
        _pendingMoves = Mathf.Max(0, _pendingMoves - 1);
        if (_pendingMoves == 0)
            SetGlow(false);
    }

    // ── Visual ─────────────────────────────────────────────────────────────────

    /// <summary>Enables or disables the emission glow on the indicator renderer.</summary>
    private void SetGlow(bool active)
    {
        if (_indicatorMaterial == null) return;

        if (active)
        {
            _indicatorMaterial.SetTexture(EmissionMapId, _albedoTexture);
            _indicatorMaterial.SetColor(EmissionColorId, _activeEmissionColor);
        }
        else
        {
            _indicatorMaterial.SetTexture(EmissionMapId, null);
            _indicatorMaterial.SetColor(EmissionColorId, Color.black);
        }
    }

    // ── IInteractable ──────────────────────────────────────────────────────────

    /// <summary>Locks or unlocks the button. Called by LoopPuzzleController when the puzzle is solved or reset.</summary>
    public void SetLocked(bool locked) => _isLockedByPuzzle = locked;

    /// <summary>True if pressing this button advances the given column.</summary>
    public bool MovesColumn(PaintingColumn column) =>
        column != null && (column == _primaryColumn || column == _linkedColumn);

    public void Interact()
    {
        // Puzzle mode gate: the button only responds inside the puzzle view.
        if (_puzzleMode != null && !_puzzleMode.IsActive) return;

        // General power off (enabled set by LoopPuzzleController.OnPowerStateChanged).
        // The button press animation still plays so the player sees the button respond.
        if (!enabled) return;
        if (IsBlocked) return;

        _pendingMoves  = (_primaryColumn != null ? 1 : 0)
                       + (_linkedColumn  != null ? 1 : 0);

        if (_pendingMoves > 0)
            SetGlow(true);

        if (_primaryColumn != null) _primaryColumn.AdvanceHeight();
        if (_linkedColumn  != null) _linkedColumn.AdvanceHeight();
    }

    public bool   IsPickable()      => false;
    public bool   UseLMBClick       => true;

    /// <summary>Returns localized hints for lock/motion states.</summary>
    public string GetInteractText()
    {
        if (!enabled)                                        return Localization.Get(LocalizationKeys.InteractNoPower);
        if (IsBlocked)                                       return Localization.Get(LocalizationKeys.InteractLocked);
        if (_puzzleMode != null && !_puzzleMode.IsActive)    return Localization.Get(LocalizationKeys.InteractInspect);
        return Localization.Get(string.IsNullOrEmpty(_interactTextKey)
            ? LocalizationKeys.InteractPress
            : _interactTextKey);
    }
}
