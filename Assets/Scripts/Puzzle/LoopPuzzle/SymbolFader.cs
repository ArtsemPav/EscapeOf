using System.Collections;
using UnityEngine;

/// <summary>
/// Smoothly fades a SpriteRenderer symbol in and out instead of toggling SetActive.
/// Blending is defined by the material assigned to the SpriteRenderer.
///
/// Attach to every symbol GameObject that has a SpriteRenderer.
/// LoopPuzzleController detects this component automatically.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class SymbolFader : MonoBehaviour
{
    [Tooltip("Delay in seconds before the fade-in begins.")]
    [SerializeField] private float _showDelay    = 0f;

    [Tooltip("Duration of the fade-in and fade-out animation in seconds.")]
    [SerializeField] private float _fadeDuration = 0.5f;

    [Tooltip("Target alpha when fully visible. Use values below 1 for semi-transparent symbols.")]
    [Range(0f, 1f)]
    [SerializeField] private float _targetAlpha  = 1f;

    [Tooltip("Multiplied onto the sprite's original color. (1,1,1) = keep original. HDR values above 1 boost brightness for Bloom.")]
    [ColorUsage(showAlpha: false, hdr: true)]
    [SerializeField] private Color _glowColor = Color.white;

    /// <summary>RGB of the SpriteRenderer as set in the prefab/Inspector. Cached once.</summary>
    private Color _baseColor;

    private SpriteRenderer _renderer;
    private Coroutine _fadeCoroutine;
    private bool _isTargetVisible;

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake() => EnsureInitialized();

    /// <summary>Unity kills the fade coroutine on disable, so jump to its final state.</summary>
    private void OnDisable()
    {
        if (_fadeCoroutine == null) return;
        _fadeCoroutine = null;
        SnapToTarget();
    }

    // ── Public API ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Fades the symbol in to _targetAlpha after _showDelay seconds.
    /// Activates the GameObject if needed. Does nothing if the symbol is already shown.
    /// </summary>
    public void Show()
    {
        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        SetTargetVisible(true);
    }

    /// <summary>
    /// Fades the symbol out to zero. Does nothing if the symbol is already hidden.
    /// Safe to call on an inactive GameObject.
    /// </summary>
    public void Hide() => SetTargetVisible(false);

    // ── Helpers ────────────────────────────────────────────────────────────────

    private void EnsureInitialized()
    {
        if (_renderer != null) return;
        _renderer  = GetComponent<SpriteRenderer>();
        _baseColor = _renderer.color;   // cache original prefab color before we touch it
        SetAlpha(0f);
    }

    private void SetTargetVisible(bool visible)
    {
        EnsureInitialized();
        if (_isTargetVisible == visible) return;
        _isTargetVisible = visible;

        if (_fadeCoroutine != null)
        {
            StopCoroutine(_fadeCoroutine);
            _fadeCoroutine = null;
        }

        if (isActiveAndEnabled)
            _fadeCoroutine = StartCoroutine(FadeToTarget());
        else
            SnapToTarget();
    }

    private void SnapToTarget() => SetAlpha(_isTargetVisible ? _targetAlpha : 0f);

    private IEnumerator FadeToTarget()
    {
        if (_isTargetVisible && _showDelay > 0f)
            yield return new WaitForSeconds(_showDelay);

        float start   = _renderer.color.a;
        float target  = _isTargetVisible ? _targetAlpha : 0f;
        float elapsed = 0f;

        while (elapsed < _fadeDuration)
        {
            elapsed += Time.deltaTime;
            SetAlpha(Mathf.Lerp(start, target, elapsed / _fadeDuration));
            yield return null;
        }

        SetAlpha(target);
        _fadeCoroutine = null;
    }

    private void SetAlpha(float alpha)
    {
        _renderer.color = new Color(
            _baseColor.r * _glowColor.r,
            _baseColor.g * _glowColor.g,
            _baseColor.b * _glowColor.b,
            alpha
        );
    }
}
