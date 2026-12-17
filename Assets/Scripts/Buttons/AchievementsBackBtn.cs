using UnityEngine;

/// <summary>
/// Back button of the achievements sub-page in the pause menu: closes the
/// sub-page and shows the main pause-menu block again. Mirrors
/// SoundSettingsBackBtn.
/// </summary>
public class AchievementsBackBtn : BaseButton
{
    [Tooltip("Root of the achievements sub-page to hide.")]
    [SerializeField] private GameObject _achievementsPanel;

    [Tooltip("Main pause-menu button block to show again.")]
    [SerializeField] private GameObject _pauseMenuRoot;

    protected override void OnClick()
    {
        if (_achievementsPanel != null) _achievementsPanel.SetActive(false);
        if (_pauseMenuRoot != null) _pauseMenuRoot.SetActive(true);
    }
}
