using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen achievements list. Builds one row per AchievementDefinition
/// (icon, title, description, progress/status) into a vertical layout under a
/// scroll rect, refreshes on AchievementService.StateChanged, and (Editor /
/// Development builds only) wipes all achievement progress behind a confirmation
/// dialog — in release builds the reset button is hidden. One panel instance exists in
/// each scene's Canvas; open/close go through the shared UIManager panel counter.
/// </summary>
public class AchievementsScreenUI : MonoBehaviour
{
    [Header("List")]
    [SerializeField] private AchievementListItemUI _itemPrefab;
    [SerializeField] private RectTransform _contentParent;

    [Header("Buttons")]
    [SerializeField] private Button _backButton;
    [Tooltip("Debug-only: hidden at runtime outside the Editor and Development builds.")]
    [SerializeField] private Button _resetButton;

    [Header("Reset Confirmation")]
    [Tooltip("Dialog asked before wiping all achievements. Optional: without it the reset happens immediately.")]
    [SerializeField] private ResetAchievementsConfirmDialog _resetConfirmDialog;

    [Header("Menu Owner (Start scene only)")]
    [Tooltip("Main menu block to hide while this screen is open. Leave empty in the pause menu — there the pause stays underneath.")]
    [SerializeField] private GameObject _menuRootToHide;

    private readonly List<AchievementListItemUI> _items = new();
    private bool _isListDirty = true;

    // True only when Open() went through UIManager.OpenPanel — Close() must then
    // call ClosePanel to keep the shared panel counter balanced. A panel shown by a
    // plain SetActive (pause-menu sub-page) must not touch the counter on close.
    private bool _isOpenedThroughUIManager;

    /// <summary>The reset button is a debugging tool: players never get it, only the
    /// Editor and Development builds do (same rule as DebugButtonsBlocker).</summary>
    private static bool IsResetAllowed
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return true;
#else
            return false;
#endif
        }
    }

    private void Awake()
    {
        if (_backButton != null) _backButton.onClick.AddListener(Close);

        if (_resetButton != null)
        {
            if (IsResetAllowed) _resetButton.onClick.AddListener(OnResetClicked);
            else _resetButton.gameObject.SetActive(false);
        }

        if (_resetConfirmDialog != null) _resetConfirmDialog.Confirmed += OnResetConfirmed;
    }

    private void OnDestroy()
    {
        if (_resetConfirmDialog != null) _resetConfirmDialog.Confirmed -= OnResetConfirmed;
        AchievementService.StateChanged -= OnStateChanged;
    }

    private void OnEnable()
    {
        // The start menu has no AchievementTracker — register the catalog here too
        // (idempotent), so the list can be built before the first gameplay session.
        AchievementCatalog.EnsureRegistered();

        AchievementService.StateChanged += OnStateChanged;

        // The confirmation may have been left open when the screen was closed.
        if (_resetConfirmDialog != null) _resetConfirmDialog.Hide();

        RebuildList();
        if (_menuRootToHide != null) _menuRootToHide.SetActive(false);
    }

    private void OnDisable()
    {
        AchievementService.StateChanged -= OnStateChanged;
        RestoreMenuRoot();
    }

    /// <summary>Opens the screen through the shared panel counter (cursor, input lock)
    /// when a UIManager exists; plain activation in the start menu.</summary>
    public void Open()
    {
        if (gameObject.activeSelf) return;

        _isOpenedThroughUIManager = UIManager.Instance != null;
        if (_isOpenedThroughUIManager) UIManager.Instance.OpenPanel(gameObject);
        else gameObject.SetActive(true);
    }

    /// <summary>Closes the screen symmetrically to how it was opened and returns to
    /// the menu underneath (OnDisable restores the hidden menu root).</summary>
    public void Close()
    {
        if (!gameObject.activeSelf) return;

        if (_isOpenedThroughUIManager && UIManager.Instance != null)
            UIManager.Instance.ClosePanel(gameObject);
        else
            gameObject.SetActive(false);

        _isOpenedThroughUIManager = false;
    }

    private void RestoreMenuRoot()
    {
        if (_menuRootToHide != null) _menuRootToHide.SetActive(true);
    }

    private void OnStateChanged() => _isListDirty = true;

    private void Update()
    {
        if (_isListDirty)
        {
            _isListDirty = false;
            RebuildList();
        }
    }

    private void RebuildList()
    {
        if (_itemPrefab == null || _contentParent == null) return;

        foreach (var item in _items)
            if (item != null) Destroy(item.gameObject);
        _items.Clear();

        foreach (var definition in AchievementService.Definitions)
        {
            var row = Instantiate(_itemPrefab, _contentParent);
            int target;
            int progress = AchievementService.GetProgress(definition, out target);
            row.Bind(definition, progress, target, AchievementService.IsUnlocked(definition));
            _items.Add(row);
        }

        // Rebuild pushes the scroll to the top on the next layout pass.
        Canvas.ForceUpdateCanvases();
    }

    private void OnResetClicked()
    {
        if (!IsResetAllowed) return;

        if (_resetConfirmDialog != null)
        {
            _resetConfirmDialog.Show();
            return;
        }
        OnResetConfirmed();
    }

    private void OnResetConfirmed()
    {
        if (!IsResetAllowed) return;

        AchievementService.ResetAll();
        RebuildList();
    }
}
