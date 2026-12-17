using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Confirmation dialog for wiping all achievement progress. Mirrors the
/// NewGameConfirmDialog pattern: Show() opens, the buttons raise Confirmed /
/// Cancelled, and the caller decides what the confirmation does.
/// </summary>
public class ResetAchievementsConfirmDialog : MonoBehaviour
{
    public event System.Action Confirmed;
    public event System.Action Cancelled;

    [SerializeField] private GameObject _dialogPanel;
    [SerializeField] private Button _acceptButton;
    [SerializeField] private Button _cancelButton;

    private void Awake()
    {
        if (_acceptButton != null) _acceptButton.onClick.AddListener(OnAccept);
        if (_cancelButton != null) _cancelButton.onClick.AddListener(OnCancel);
    }

    /// <summary>Shows the confirmation dialog.</summary>
    public void Show()
    {
        if (_dialogPanel != null) _dialogPanel.SetActive(true);
    }

    private void OnAccept()
    {
        if (_dialogPanel != null) _dialogPanel.SetActive(false);
        Confirmed?.Invoke();
    }

    private void OnCancel()
    {
        if (_dialogPanel != null) _dialogPanel.SetActive(false);
        Cancelled?.Invoke();
    }
}
