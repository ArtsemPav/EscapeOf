using System;
using UnityEngine;

/// <summary>
/// Confirmation dialog shown when the player presses New Game while a save file
/// exists. MainMenuController shows this panel instead of starting the game
/// right away: confirming resumes the new-game transition (the save is wiped),
/// cancelling simply hides the dialog. Attach to the dialog root under
/// MainMenuCanvas; wire the buttons via Inspector onClick.
/// </summary>
public class NewGameConfirmDialog : MonoBehaviour
{
    /// <summary>Raised when the player confirms starting over (the save will be deleted).</summary>
    public event Action Confirmed;

    /// <summary>Opens the confirmation dialog.</summary>
    public void Show() => gameObject.SetActive(true);

    /// <summary>Closes the dialog without any side effects (Cancel button).</summary>
    public void Hide() => gameObject.SetActive(false);

    /// <summary>Confirm button handler: closes the dialog and raises <see cref="Confirmed"/>.</summary>
    public void OnConfirm()
    {
        Hide();
        Confirmed?.Invoke();
    }

    /// <summary>Cancel button handler (Inspector onClick): closes the dialog, the save stays intact.</summary>
    public void OnCancel() => Hide();
}
