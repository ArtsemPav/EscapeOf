using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen achievements list. Builds one row per AchievementDefinition
/// (icon, title, description, progress/status) into a vertical layout under a
/// scroll rect, refreshes on AchievementService.StateChanged, and wipes all
/// achievement progress behind a confirmation dialog (achievements survive
/// New Game on purpose, so the reset is explicit). One panel instance exists in
/// each scene's Canvas; open/close go through the shared UIManager panel counter.
/// </summary>
public class AchievementsScreenUI : MonoBehaviour
{
    [Header("List")]
    [SerializeField] private AchievementListItemUI _itemPrefab;
    [SerializeField] private RectTransform _contentParent;

    [Header("Buttons")]
    [SerializeField] private Button _backButton;
    [SerializeField] private Button _resetButton;

    [Header("Reset Confirmation")]
    [Tooltip("Dialog asked before wiping all achievements. Optional: without it the reset happens immediately.")]
    [SerializeField] private ResetAchievementsConfirmDialog _resetConfirmDialog;

    [Header("Menu Owner (Start scene only)")]
    [Tooltip("Main menu block to hide while this screen is open. Leave empty in the pause menu — there the pause stays underneath.")]
    [SerializeField] private GameObject _menuRootToHide;

    private readonly List<AchievementListItemUI> _items = new();
    private bool _isListDirty = true;

    private void Awake()
    {
        if (_backButton != null) _backButton.onClick.AddListener(Close);
        if (_resetButton != null) _resetButton.onClick.AddListener(OnResetClicked);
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
        RebuildList();
        if (_menuRootToHide != null) _menuRootToHide.SetActive(false);
    }
    private void OnDisable()
    {
        AchievementService.StateChanged -= OnStateChanged;
        if (UIManager.Instance == null) RestoreMenuRoot();
    }

    /// <summary>Opens the screen through the shared panel counter (cursor, input lock).</summary>
    public void Open()
    {
        // The start menu has no UIManager and no player — plain activation there.
        if (UIManager.Instance != null) UIManager.Instance.OpenPanel(gameObject);
        else gameObject.SetActive(true);
    }

    /// <summary>Closes the screen and returns to the menu underneath.</summary>
    public void Close()
    {
        if (UIManager.Instance != null) UIManager.Instance.ClosePanel(gameObject);

        // In the start menu the menu root is restored here; in the pause menu
        // OnDisable does it (ClosePanel deactivates this object right away).
        if (!UIManager.Instance) RestoreMenuRoot();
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
        if (_resetConfirmDialog != null)
        {
            _resetConfirmDialog.Show();
            return;
        }
        OnResetConfirmed();
    }

    private void OnResetConfirmed()
    {
        AchievementService.ResetAll();
        RebuildList();
    }
}
