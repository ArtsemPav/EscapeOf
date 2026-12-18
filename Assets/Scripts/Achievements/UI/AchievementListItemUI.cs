using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One row of the achievements list: icon, localized title and description.
/// The three states must read differently at a glance:
/// - declared: "base" icon (fallback: regular icon tinted dark), grey title/description, no counter;
/// - started (some progress, not complete): grey version of the achievement icon, grey texts, "X/Y";
/// - unlocked: full-color icon, gold title, white description, "Received" label.
/// The counter appears only once the achievement has actually started — a "0/Y"
/// next to the question-mark base icon reads as noise. Instantiated by AchievementsScreenUI.
/// </summary>
public class AchievementListItemUI : MonoBehaviour
{
    [SerializeField] private Image _iconImage;
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private TextMeshProUGUI _descriptionText;
    [SerializeField] private TextMeshProUGUI _progressText;

    [Header("State Colors")]
    [Tooltip("Title and progress text of a not-yet-started achievement.")]
    [SerializeField] private Color _lockedColor = new(0.6f, 0.6f, 0.6f);
    [Tooltip("Icon tint while the achievement is started but not complete — a grey version of the colorful icon.")]
    [SerializeField] private Color _startedIconColor = new(0.35f, 0.35f, 0.35f, 0.9f);
    [Tooltip("Icon tint of a declared (no progress) achievement when the definition has no dedicated base icon.")]
    [SerializeField] private Color _declaredIconColor = new(0.25f, 0.25f, 0.25f, 0.6f);
    [Tooltip("Title and 'Received' label of an unlocked achievement.")]
    [SerializeField] private Color _unlockedColor = new(1f, 0.85f, 0.35f);
    [Tooltip("Description text before the achievement is unlocked.")]
    [SerializeField] private Color _lockedDescriptionColor = new(0.5f, 0.5f, 0.5f);
    [Tooltip("Description text once unlocked.")]
    [SerializeField] private Color _unlockedDescriptionColor = Color.white;

    /// <summary>Fills the row from the definition and current progress.</summary>
    public void Bind(AchievementDefinition definition, int progress, int target, bool unlocked)
    {
        bool started = !unlocked && progress > 0;

        // Spoiler achievements hide their title/description until there is progress —
        // the declared state (question-mark icon, zero progress) shows generic "???"
        // texts; the first collected item reveals the real title, description and counter.
        bool hideTexts = !started && !unlocked && definition.SpoilerHidden;

        if (_titleText != null)
        {
            _titleText.text = hideTexts
                ? Localization.Get(AchievementKeys.HiddenTitle)
                : definition.LocalizedTitle;
            _titleText.color = unlocked ? _unlockedColor : _lockedColor;
        }

        if (_descriptionText != null)
        {
            _descriptionText.text = hideTexts
                ? Localization.Get(AchievementKeys.HiddenDescription)
                : definition.LocalizedDescription;
            _descriptionText.color = unlocked ? _unlockedDescriptionColor : _lockedDescriptionColor;
        }

        if (_iconImage != null)
        {
            // Declared (no progress): the dedicated base icon, or the regular icon darkened
            // when no base sprite was assigned. Started: the grey icon, or the regular icon
            // tinted grey. Unlocked: the full-color icon.
            bool useBase = !started && !unlocked && definition.BaseIcon != null;
            _iconImage.sprite = useBase ? definition.BaseIcon
                : started && definition.StartedIcon != null ? definition.StartedIcon
                : definition.Icon;
            _iconImage.gameObject.SetActive(_iconImage.sprite != null);
            _iconImage.color = unlocked || useBase || (started && definition.StartedIcon != null)
                ? Color.white
                : started ? _startedIconColor
                : _declaredIconColor;
        }

        // Unlocked: an explicit "Received" label. Started: "X/Y" under the icon — the
        // counter appears only when the achievement has begun collecting. Declared
        // (nothing picked up yet, question-mark icon): no counter — a "0/Y" there
        // reads as noise. Binary achievements (target 1) never show a counter.
        if (_progressText != null)
        {
            bool showCounter = !unlocked && started && target > 1;
            _progressText.gameObject.SetActive(showCounter || unlocked);
            _progressText.text = unlocked
                ? Localization.Get(AchievementKeys.UnlockedLabel)
                : Localization.GetFormat(AchievementKeys.ProgressFormat, progress, target);
            _progressText.color = unlocked ? _unlockedColor : _lockedColor;
        }
    }
}
