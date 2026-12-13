using System.Collections;
using UnityEngine;

/// <summary>
/// Visual part of the "invisible snake" scare: a torus-shaped snake body (SM_SnakeRing + Custom/SnakeScales)
/// lying around the puzzle object so the player sees only a fragment of a huge body crawling by.
/// The mesh is static: crawling is done in the shader by scrolling the skin (_CrawlSpeed),
/// so the body bends stay in place while the scales slide through them.
///
/// Hidden by default. <see cref="SnakeCrawlAmbient"/> calls <see cref="Show"/> when the hissing starts
/// and <see cref="Hide"/> when the player exits or solves the puzzle.
/// Fading uses the shader's dithered <c>_Fade</c> property through a MaterialPropertyBlock.
/// </summary>
public class SnakeRingVisual : MonoBehaviour
{
    private static readonly int FadePropertyId = Shader.PropertyToID("_Fade");

    private const float HiddenFade  = 0f;
    private const float VisibleFade = 1f;

    [Header("References")]
    [Tooltip("Renderer of the snake ring. Auto-filled from this GameObject if empty.")]
    [SerializeField] private Renderer _renderer;

    [Header("Fade")]
    [Tooltip("Seconds for the body to materialize after the hissing starts.")]
    [SerializeField] private float _fadeInDuration = 2.5f;

    [Tooltip("Seconds for the body to dissolve when the player leaves the puzzle.")]
    [SerializeField] private float _fadeOutDuration = 0.6f;

    private MaterialPropertyBlock _propertyBlock;
    private Coroutine _fadeRoutine;
    private float _currentFade;

    /// <summary>True while the snake is visible or fading.</summary>
    public bool IsShown => _renderer != null && _renderer.enabled;

    private void Awake()
    {
        if (_renderer == null)
            _renderer = GetComponent<Renderer>();

        _propertyBlock = new MaterialPropertyBlock();
        HideImmediate();
    }

    private void OnDisable()
    {
        HideImmediate();
    }

    /// <summary>Enables the snake body and fades it in.</summary>
    public void Show()
    {
        if (_renderer == null || !isActiveAndEnabled) return;

        _renderer.enabled = true;
        StartFade(VisibleFade, _fadeInDuration, disableWhenDone: false);
    }

    /// <summary>Fades the snake body out and disables its renderer.</summary>
    public void Hide()
    {
        if (!IsShown) return;

        if (!isActiveAndEnabled)
        {
            HideImmediate();
            return;
        }

        StartFade(HiddenFade, _fadeOutDuration, disableWhenDone: true);
    }

    /// <summary>Instantly hides the snake body without fading.</summary>
    public void HideImmediate()
    {
        if (_fadeRoutine != null)
        {
            StopCoroutine(_fadeRoutine);
            _fadeRoutine = null;
        }

        ApplyFade(HiddenFade);

        if (_renderer != null)
            _renderer.enabled = false;
    }

    private void StartFade(float targetFade, float duration, bool disableWhenDone)
    {
        if (_fadeRoutine != null)
            StopCoroutine(_fadeRoutine);

        _fadeRoutine = StartCoroutine(FadeRoutine(targetFade, duration, disableWhenDone));
    }

    private IEnumerator FadeRoutine(float targetFade, float duration, bool disableWhenDone)
    {
        float startFade = _currentFade;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            ApplyFade(Mathf.Lerp(startFade, targetFade, Mathf.SmoothStep(0f, 1f, elapsed / duration)));
            yield return null;
        }

        ApplyFade(targetFade);

        if (disableWhenDone && _renderer != null)
            _renderer.enabled = false;

        _fadeRoutine = null;
    }

    private void ApplyFade(float fade)
    {
        _currentFade = fade;
        if (_renderer == null) return;

        _renderer.GetPropertyBlock(_propertyBlock);
        _propertyBlock.SetFloat(FadePropertyId, fade);
        _renderer.SetPropertyBlock(_propertyBlock);
    }
}
