using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Achievement toast: a rectangular plate (icon on the left, achievement title on
/// the right) that slides in from beyond the bottom-right screen edge, holds for
/// a moment and slides back out. Visibility is handled purely by position — the
/// plate is parked off-screen when idle, so no CanvasGroup/alpha state is needed
/// (an alpha serialized as 0 previously kept the plate invisible even mid-slide).
/// "Started" is intentionally silent — the player is only told when an achievement
/// is received. Subscribes to AchievementService events; several events in a row
/// are queued and shown one by one. Runs on unscaled time — achievements can pop
/// while the game is paused. Lives under the scene Canvas (last child, on top of
/// everything, including the ScreenFader overlay, like EndGameCredits).
/// </summary>
public class AchievementToastUI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private Image _iconImage;

    [Header("Layout (from the bottom-right corner)")]
    [Tooltip("On-screen position of the plate's bottom-right corner relative to the canvas corner.")]
    [SerializeField] private Vector2 _restOffset = new(30f, 30f);

    [Header("Timing (unscaled seconds)")]
    [SerializeField] private float _slideInDuration = 0.6f;
    [SerializeField] private float _holdDuration = 2.5f;
    [SerializeField] private float _slideOutDuration = 0.5f;

    // Fully off-screen position directly to the right of the rest position —
    // the plate slides in purely horizontally, right → left, and back.
    private Vector2 HiddenOffset
    {
        get
        {
            var rect = _rect != null ? _rect.rect : new Rect(0f, 0f, 520f, 110f);
            return new Vector2(_restOffset.x + rect.width + 60f, _restOffset.y);
        }
    }

    private struct ToastRequest
    {
        public AchievementDefinition Definition;
    }

    private readonly Queue<ToastRequest> _queue = new();
    private RectTransform _rect;
    private ToastRequest? _visibleToast;
    private bool _isShowing;

    private void Awake()
    {
        _rect = GetComponent<RectTransform>();

        // Start parked off-screen (bottom-right), so nothing shows before the first toast.
        _rect.anchoredPosition = HiddenOffset;
    }

    private void OnEnable()
    {
        AchievementService.Unlocked += OnAchievementUnlocked;
        LocalizationSettings.LanguageChanged += OnLanguageChanged;

        // Toasts queued while the object was disabled resume here.
        if (!_isShowing && _queue.Count > 0)
            StartCoroutine(ShowNextRoutine());
    }

    private void OnDisable()
    {
        AchievementService.Unlocked -= OnAchievementUnlocked;
        LocalizationSettings.LanguageChanged -= OnLanguageChanged;

        // Unity stops coroutines on disable — reset the playback state, otherwise
        // _isShowing stays true forever and every later toast is stuck in the queue.
        // The interrupted toast is dropped; pending ones stay queued for OnEnable.
        StopAllCoroutines();
        _isShowing = false;
        _visibleToast = null;
        if (_rect != null) _rect.anchoredPosition = HiddenOffset;
    }

    private void OnAchievementUnlocked(AchievementDefinition definition) => Enqueue(definition);

    /// <summary>Re-applies the currently visible toast (localized texts) on a language switch.</summary>
    private void OnLanguageChanged()
    {
        if (_visibleToast.HasValue)
            ApplyData(_visibleToast.Value);
    }

    private void Enqueue(AchievementDefinition definition)
    {
        if (definition == null) return;
        _queue.Enqueue(new ToastRequest { Definition = definition });
        if (!_isShowing && isActiveAndEnabled)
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

        // In: slide horizontally right → left, decelerating into the rest position.
        yield return SlideRoutine(HiddenOffset, _restOffset, _slideInDuration, easeOut: true);
        // The toast is fully visible from here on — a language switch re-applies it.
        yield return new WaitForSecondsRealtime(_holdDuration);
        // Out: accelerate back beyond the right edge, then park hidden.
        yield return SlideRoutine(_restOffset, HiddenOffset, _slideOutDuration, easeOut: false);
        _rect.anchoredPosition = HiddenOffset;
        _visibleToast = null;
    }

    private void ApplyData(ToastRequest request)
    {
        if (_titleText != null)
            _titleText.text = request.Definition.LocalizedTitle;
        if (_iconImage != null)
        {
            _iconImage.sprite = request.Definition.Icon;
            _iconImage.gameObject.SetActive(request.Definition.Icon != null);
        }
    }

    /// <summary>Moves the plate between two anchored positions on unscaled time.
    /// easeOut: fast start → smooth stop (slide-in); otherwise accelerating (slide-out).</summary>
    private IEnumerator SlideRoutine(Vector2 from, Vector2 to, float duration, bool easeOut)
    {
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // Quintic easing: a longer, gentler ramp than cubic — reads as smoother.
            t = easeOut
                ? 1f - Mathf.Pow(1f - t, 5f)
                : Mathf.Pow(t, 5f);
            _rect.anchoredPosition = Vector2.LerpUnclamped(from, to, t);
            yield return null;
        }
        _rect.anchoredPosition = to;
    }
}
