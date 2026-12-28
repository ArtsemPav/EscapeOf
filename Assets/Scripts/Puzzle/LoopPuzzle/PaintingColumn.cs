using System;
using System.Collections;
using UnityEngine;

public enum PaintingHeight { Low = 0, Mid = 1, High = 2 }

/// <summary>
/// A painting that can occupy one of three vertical heights (Low, Mid, High).
/// Manages smooth movement between heights and persists its state via ISaveable.
/// Symbol visibility is evaluated externally by LoopPuzzleController.
/// </summary>
public class PaintingColumn : MonoBehaviour, ISaveable
{
    /// <summary>Number of heights in the Low → Mid → High cycle.</summary>
    public const int HeightCount = 3;

    [Header("Save")]
    [SerializeField] private string _saveId;

    [Header("Heights (Local Y)")]
    [SerializeField] private float _lowY = 0f;
    [SerializeField] private float _midY = 1f;
    [SerializeField] private float _highY = 2f;
    [Tooltip("Duration of the smooth slide animation in seconds.")]
    [SerializeField] private float _moveDuration = 0.4f;

    [Header("Audio — 3D spatial, plays at the painting's position")]
    [Tooltip("Sound played when the painting starts sliding to a new height.")]
    [SerializeField] private AudioClip _moveClip;
    [SerializeField, Range(0f, 1f)] private float _moveVolume = 1f;
    [Tooltip("3D minimum distance at which the move sound is at full volume.")]
    [SerializeField] private float _moveMinDistance = 1f;
    [Tooltip("3D maximum distance at which the move sound fades to silence.")]
    [SerializeField] private float _moveMaxDistance = 10f;

    private PaintingHeight _currentHeight = PaintingHeight.Low;
    private Coroutine _moveCoroutine;
    private bool _isMoving;
    private AudioSource _audioSource;

    // ── Static moving state (shared across all columns) ───────────────────────

    private static int s_movingCount = 0;

    /// <summary>True when at least one PaintingColumn animation is in progress.</summary>
    public static bool IsAnyMoving => s_movingCount > 0;

    /// <summary>Fired when the global moving state changes. True = started, False = all done.</summary>
    public static event Action<bool> OnAnyMovingChanged;

    // ── Instance state ─────────────────────────────────────────────────────────

    /// <summary>Fired when this column's slide ends (completed or cancelled).</summary>
    public event Action OnMoveFinished;

    /// <summary>Raised when the height changes (after advance).</summary>
    public event Action OnHeightChanged;

    /// <summary>Current height state of this painting.</summary>
    public PaintingHeight CurrentHeight => _currentHeight;

    /// <summary>True if this column's height was restored from a save file this session.</summary>
    public bool WasLoaded { get; private set; }

    // ── ISaveable ──────────────────────────────────────────────────────────────

    public string SaveId => _saveId;

    public string GetSaveData() =>
        JsonUtility.ToJson(new SaveData { height = (int)_currentHeight });

    public void LoadSaveData(string json)
    {
        WasLoaded = true;
        var data = JsonUtility.FromJson<SaveData>(json);
        SetHeightImmediate((PaintingHeight)Mathf.Clamp(data.height, 0, HeightCount - 1));
    }

    [Serializable]
    private struct SaveData { public int height; }

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        SaveManager.Instance?.Register(this);
        SetupAudioSource();
        SnapToCurrentHeight();
    }

    /// <summary>
    /// Unity kills the slide coroutine on disable. Without this the static counter would
    /// never return to zero and every column button would stay locked, even after a scene reload.
    /// </summary>
    private void OnDisable()
    {
        if (!_isMoving) return;
        CancelSlide();
        SnapToCurrentHeight();
    }

    private void OnDestroy() => SaveManager.Instance?.Unregister(this);

    // ── Audio ──────────────────────────────────────────────────────────────────

    private void SetupAudioSource()
    {
        _audioSource = gameObject.AddComponent<AudioSource>();
        _audioSource.playOnAwake   = false;
        _audioSource.spatialBlend  = 1f;
        _audioSource.minDistance   = _moveMinDistance;
        _audioSource.maxDistance   = _moveMaxDistance;
        _audioSource.loop          = false;
        AudioManager.Instance?.RouteSourceToSfxGroup(_audioSource);
    }

    private void PlayMoveSound()
    {
        if (_moveClip != null && _audioSource != null)
            _audioSource.PlayOneShot(_moveClip, _moveVolume);
    }

    // ── Public API ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Advances height by one step (Low → Mid → High → Low) with smooth animation.
    /// </summary>
    public void AdvanceHeight()
    {
        _currentHeight = (PaintingHeight)(((int)_currentHeight + 1) % HeightCount);
        StartSlide();
        PlayMoveSound();
        OnHeightChanged?.Invoke();
    }

    /// <summary>
    /// Places the column at the given height without animation, sound or OnHeightChanged.
    /// The caller is responsible for re-evaluating the puzzle afterwards.
    /// </summary>
    public void SetHeightImmediate(PaintingHeight height)
    {
        CancelSlide();
        _currentHeight = height;
        SnapToCurrentHeight();
    }

    // ── Private ────────────────────────────────────────────────────────────────

    private void StartSlide()
    {
        if (_isMoving)
        {
            StopCoroutine(_moveCoroutine);
        }
        else
        {
            _isMoving = true;
            s_movingCount++;
            if (s_movingCount == 1) OnAnyMovingChanged?.Invoke(true);
        }

        _moveCoroutine = StartCoroutine(SlideTo(GetTargetY(_currentHeight)));
    }

    /// <summary>
    /// Stops a running slide. Does not raise OnAnyMovingChanged: this also runs during
    /// scene teardown, where a win check must not be triggered.
    /// </summary>
    private void CancelSlide()
    {
        if (!_isMoving) return;
        if (_moveCoroutine != null) StopCoroutine(_moveCoroutine);
        EndSlide();
    }

    private void EndSlide()
    {
        _moveCoroutine = null;
        _isMoving      = false;
        s_movingCount  = Mathf.Max(0, s_movingCount - 1);
        OnMoveFinished?.Invoke();
    }

    private void SnapToCurrentHeight() => SetLocalY(GetTargetY(_currentHeight));

    private void SetLocalY(float y)
    {
        Vector3 pos = transform.localPosition;
        pos.y = y;
        transform.localPosition = pos;
    }

    private float GetTargetY(PaintingHeight height) => height switch
    {
        PaintingHeight.Mid  => _midY,
        PaintingHeight.High => _highY,
        _                   => _lowY
    };

    private IEnumerator SlideTo(float targetY)
    {
        float startY  = transform.localPosition.y;
        float elapsed = 0f;

        while (elapsed < _moveDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / _moveDuration));
            SetLocalY(Mathf.Lerp(startY, targetY, t));
            yield return null;
        }

        SetLocalY(targetY);
        EndSlide();
        if (s_movingCount == 0) OnAnyMovingChanged?.Invoke(false);
    }
}
