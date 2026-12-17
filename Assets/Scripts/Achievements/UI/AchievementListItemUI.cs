using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One row of the achievements list: icon, localized title and description.
/// While the achievement is not received the icon is dimmed and the progress
/// ("3/5") is shown; a received row is bright with no progress counter.
/// Instantiated by AchievementsScreenUI.
/// </summary>
public class AchievementListItemUI : MonoBehaviour
{
    [SerializeField] private Image _iconImage;
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _progressText;

    [Header("State Colors")]
    [SerializeField] private Color _lockedColor = new(0.6f, 0.6f, 0.6f);
    [SerializeField] private Color _unlockedColor = new(1f, 0.85f, 0.35f);

    /// <summary>Fills the row from the definition and current progress.</summary>
    public void Bind(AchievementDefinition definition, int progress, int target, bool unlocked)
    {
        if (_titleText != null) _titleText.text = definition.LocalizedTitle;
        if (_descriptionText != null) _descriptionText.text = definition.LocalizedDescription;

        if (_iconImage != null)
        {
            _iconImage.sprite = definition.Icon;
            _iconImage.gameObject.SetActive(definition.Icon != null);

            // Dim the sprite until the achievement is received, full brightness after.
            _iconImage.color = unlocked ? Color.white : _lockedColor;
        }

        // Progress ("X/Y") is shown only while the achievement is not received yet;
        // once unlocked the row is bright and the counter is hidden.
        if (_progressText != null)
        {
            _progressText.gameObject.SetActive(!unlocked);
            if (!unlocked)
                _progressText.text = Localization.GetFormat(AchievementKeys.ProgressFormat, progress, target);
        }

        Color stateColor = unlocked ? _unlockedColor : _lockedColor;

        if (_titleText != null) _titleText.color = stateColor;
        if (_progressText != null) _progressText.color = stateColor;
    }
}
