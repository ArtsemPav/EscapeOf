using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Achievement toast: "started" / "unlocked" announcements with the achievement
/// icon and name. Subscribes to AchievementService events; several events in a row
/// are queued and shown one by one. Runs on unscaled time — achievements can pop
/// while the game is paused. Lives under the scene Canvas (last child, on top of
/// everything, including the ScreenFader overlay, like EndGameCredits).
/// </summary>
[RequireComponent(typeof(CanvasGroup))]
public class AchievementToastUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TextMeshProUGUI _stateText;
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private Image _iconImage;

    [Header("Timing (unscaled seconds)")]
    [SerializeField] private float _fadeInDuration = 0.3f;
    [SerializeField] private float _holdDuration = 2.5f;
    [SerializeField] private float _fadeOutDuration = 0.5f;

    private struct ToastRequest
    {
        public AchievementDefinition Definition;
        public bool Unlocked;
    }

    private readonly Queue<ToastRequest> _queue = new();
    private CanvasGroup _canvasGroup;
    private ToastRequest? _visibleToast;
    private bool _isShowing;

    private void Awake()
    {
        _canvasGroup = GetComponent<CanvasGroup>();
        _canvasGroup.alpha = 0f;
        _canvasGroup.blocksRaycasts = false;
        _canvasGroup.interactable = false;
    }

    private void OnEnable()
    {
        AchievementService.Started += OnAchievementStarted;
        AchievementService.Unlocked += OnAchievementUnlocked;
        LocalizationSettings.LanguageChanged += OnLanguageChanged;
    }

    private void OnDisable()
    {
        AchievementService.Started -= OnAchievementStarted;
        AchievementService.Unlocked -= OnAchievementUnlocked;
        LocalizationSettings.LanguageChanged -= OnLanguageChanged;
    }

    private void OnAchievementStarted(AchievementDefinition definition) => Enqueue(definition, unlocked: false);

    private void OnAchievementUnlocked(AchievementDefinition definition) => Enqueue(definition, unlocked: true);

    /// <summary>Re-applies the currently visible toast (localized texts) on a language switch.</summary>
    private void OnLanguageChanged()
    {
        if (_visibleToast.HasValue)
            ApplyData(_visibleToast.Value);
    }

    private void Enqueue(AchievementDefinition definition, bool unlocked)
    {
        if (definition == null) return;
        _queue.Enqueue(new ToastRequest { Definition = definition, Unlocked = unlocked });
        if (!_isShowing)
            StartCoroutine(ShowNextRoutine());
    }

    private IEnumerator ShowNextRoutine()
    {
        _isShowing = true;
        while (_queue.Count > 0)
        {
            var request = _queue.Dequeue();
            yield return PlayRoutine(request);
        }
        _isShowing = false;
    }

    private IEnumerator PlayRoutine(ToastRequest request)
    {
        _visibleToast = request;
        ApplyData(request);
        yield return FadeRoutine(1f, _fadeInDuration);
        // The toast is fully visible from here on — a language switch re-applies it.
        yield return new WaitForSecondsRealtime(_holdDuration);
        yield return FadeRoutine(0f, _fadeOutDuration);
        _visibleToast = null;
    }

    private void ApplyData(ToastRequest request)
    {
        if (_stateText != null)
            _stateText.text = Localization.Get(request.Unlocked ? AchievementKeys.UnlockedToast : AchievementKeys.StartedToast);
        if (_titleText != null)
            _titleText.text = request.Definition.LocalizedTitle;
        if (_iconImage != null)
        {
            _iconImage.sprite = request.Definition.Icon;
            _iconImage.gameObject.SetActive(request.Definition.Icon != null);
        }
    }

    private IEnumerator FadeRoutine(float targetAlpha, float duration)
    {
        float startAlpha = _canvasGroup.alpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            _canvasGroup.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsed / duration);
            yield return null;
        }
        _canvasGroup.alpha = targetAlpha;
    }
}
