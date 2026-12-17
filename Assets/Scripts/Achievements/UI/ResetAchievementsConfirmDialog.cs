using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Confirmation dialog for wiping all achievement progress. Mirrors the
/// NewGameConfirmDialog pattern: Show() opens, the buttons raise Confirmed /
/// Cancelled, and the caller decides what the confirmation does.
///
/// The component's own GameObject is the dialog root (typically a full-screen
/// input blocker) and may be inactive in the scene: Show() activates it first,
/// which also runs Awake and wires the buttons. Hide() deactivates the root.
/// </summary>
public class ResetAchievementsConfirmDialog : MonoBehaviour
{
    /// <summary>Raised when the player accepts the reset.</summary>
    public event System.Action Confirmed;

    /// <summary>Raised when the player cancels the reset.</summary>
    public event System.Action Cancelled;

    [Tooltip("Optional inner dialog box under this root, activated together with it.")]
    [SerializeField] private GameObject _dialogPanel;
    [SerializeField] private Button _acceptButton;
    [SerializeField] private Button _cancelButton;

    private bool _areButtonsWired;

    private void Awake() => WireButtons();

    /// <summary>Shows the confirmation dialog (activates the root and the inner box).</summary>
    public void Show()
    {
        gameObject.SetActive(true);
        WireButtons();
        if (_dialogPanel != null) _dialogPanel.SetActive(true);
    }

    /// <summary>Hides the dialog without raising any event.</summary>
    public void Hide() => gameObject.SetActive(false);

    private void WireButtons()
    {
        if (_areButtonsWired) return;
        _areButtonsWired = true;

        if (_acceptButton != null) _acceptButton.onClick.AddListener(OnAccept);
        if (_cancelButton != null) _cancelButton.onClick.AddListener(OnCancel);
    }

    private void OnAccept()
    {
        Hide();
        Confirmed?.Invoke();
    }

    private void OnCancel()
    {
        Hide();
        Cancelled?.Invoke();
    }
}
