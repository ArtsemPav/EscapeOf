using UnityEngine;

/// <summary>
/// Pause-menu button that opens the achievements sub-page. Hides the main
/// pause-menu button block while the sub-page is open; the sub-page's Back
/// button restores it. Mirrors SoundSettingsBtn.
/// </summary>
public class AchievementsPageBtn : BaseButton
{
    [Tooltip("Root of the achievements sub-page to show.")]
    [SerializeField] private GameObject _achievementsPanel;

    [Tooltip("Main pause-menu button block, hidden while the sub-page is open.")]
    [SerializeField] private GameObject _pauseMenuRoot;

    protected override void OnClick()
    {
        if (_achievementsPanel == null)
        {
            Debug.LogWarning("AchievementsPageBtn: Achievements panel is not assigned.", this);
            return;
        }

        _achievementsPanel.SetActive(true);
        if (_pauseMenuRoot != null) _pauseMenuRoot.SetActive(false);
    }

    private void OnEnable()
    {
        // ESC closed the whole pause menu while the sub-page was open —
        // reset to the main button block for the next time the menu opens.
        if (_achievementsPanel != null && _achievementsPanel.activeSelf)
        {
            _achievementsPanel.SetActive(false);
            if (_pauseMenuRoot != null) _pauseMenuRoot.SetActive(true);
        }
    }
}
