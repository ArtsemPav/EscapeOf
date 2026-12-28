using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Interactable button that cycles the spectral lens on a target PaintingSpotlight.
/// Each press advances one of four steps (0→1→2→3→0), rotating a target Transform
/// by the configured angle per step around the configured axis.
/// Saves/loads its current step index via ISaveable.
/// </summary>
public class SpotlightLensButton : MonoBehaviour, IInteractable, ISaveable
{
    private const int StepCount = 4;

    [Header("Save")]
    [SerializeField] private string _saveId = "lens_button_unique_id";

    [Header("Puzzle Mode")]
    [Tooltip("PuzzleModeController this button belongs to. The button only responds while that puzzle mode is active. If not assigned, taken from the LoopPuzzleController in parents.")]
    [SerializeField] private PuzzleModeController _puzzleMode;

    [Header("Target Spotlight")]
    [Tooltip("The spotlight (L1, L2 or L4) whose lens this button controls.")]
    [SerializeField] private PaintingSpotlight _targetSpotlight;

    [Header("Lens Cycle")]
    [Tooltip("Lens applied at step 0, 1, 2, 3 respectively. Must have exactly 4 entries.")]
    [SerializeField] private LensColor[] _lensOptions = { LensColor.None, LensColor.Red, LensColor.Blue, LensColor.Yellow };

    [Header("Rotation")]
    [Tooltip("Transform that physically rotates. If null, this GameObject's transform is used.")]
    [SerializeField] private Transform _rotationTarget;
    [Tooltip("Axis of rotation in local space.")]
    [SerializeField] private RotationAxis _axis = RotationAxis.Y;
    [Tooltip("Angle applied per step in degrees.")]
    [SerializeField] private float _stepAngle = 15f;
    [Tooltip("Duration of the rotation animation in seconds.")]
    [SerializeField] private float _rotateDuration = 0.2f;

    [Header("Audio")]
    [Tooltip("Sound played through AudioManager when the button is pressed.")]
    [SerializeField] private AudioClip _pressClip;
    [SerializeField, Range(0f, 1f)] private float _pressVolume = 1f;

    private int       _currentStep;
    private bool      _isLocked;
    private Coroutine _rotateCoroutine;

    // ── ISaveable ──────────────────────────────────────────────────────────────

    public string SaveId => _saveId;

    public string GetSaveData() =>
        JsonUtility.ToJson(new SaveData { stepIndex = _currentStep });

    public void LoadSaveData(string json)
    {
        var data = JsonUtility.FromJson<SaveData>(json);
        _currentStep = Mathf.Clamp(data.stepIndex, 0, StepCount - 1);
        SnapRotation();
        ApplyCurrentLens();
    }

    [Serializable]
    private struct SaveData { public int stepIndex; }

    // ── Unity Lifecycle ────────────────────────────────────────────────────────

    private void Awake()
    {
        if (_rotationTarget == null)
            _rotationTarget = transform;

        // Not in Start: without general power the button is disabled before Start runs.
        SnapRotation();
        ApplyCurrentLens();

        SaveManager.Instance?.Register(this);
    }

    private void Start()
    {
        if (_puzzleMode == null)
        {
            var controller = GetComponentInParent<LoopPuzzleController>(true);
            _puzzleMode = controller != null ? controller.PuzzleMode : null;
        }
    }

    private void OnDestroy()
    {
        SaveManager.Instance?.Unregister(this);
    }

    // ── IInteractable ──────────────────────────────────────────────────────────

    /// <summary>Locks or unlocks the button. When locked, Interact() is ignored.</summary>
    public void SetLocked(bool locked) => _isLocked = locked;

    /// <summary>Advances to the next step (0→1→2→3→0), rotates the button, and updates the spotlight lens.</summary>
    public void Interact()
    {
        // Puzzle mode gate: the button only responds inside the puzzle view.
        if (_puzzleMode != null && !_puzzleMode.IsActive) return;

        // General power off (enabled set by LoopPuzzleController.OnPowerStateChanged).
        if (!enabled) return;
        if (_isLocked) return;

        _currentStep = (_currentStep + 1) % StepCount;
        ApplyCurrentLens();
        AnimateRotation();

        if (_pressClip != null)
            AudioManager.Instance?.PlaySFX(_pressClip, _pressVolume);
    }

    public bool   IsPickable()        => false;
    public bool   UseLMBClick         => true;
    /// <summary>Returns localized power/blocked/lens hints.</summary>
    public string GetInteractText()
    {
        if (!enabled)
            return Localization.Get(LocalizationKeys.InteractNoPower);

        if (_isLocked)
            return Localization.Get(LocalizationKeys.InteractBlocked);

        if (_puzzleMode != null && !_puzzleMode.IsActive)
            return Localization.Get(LocalizationKeys.InteractInspect);

        return Localization.Get(LocalizationKeys.InteractLensChange);
    }

    // ── Rotation ───────────────────────────────────────────────────────────────

    private void AnimateRotation()
    {
        if (_rotateCoroutine != null)
            StopCoroutine(_rotateCoroutine);
        _rotateCoroutine = StartCoroutine(RotateTo(TargetRotation()));
    }

    private void SnapRotation()
    {
        Vector3 euler = _rotationTarget.localEulerAngles;
        SetAxisValue(ref euler, _currentStep * _stepAngle);
        _rotationTarget.localEulerAngles = euler;
    }

    private IEnumerator RotateTo(Quaternion target)
    {
        Quaternion start   = _rotationTarget.localRotation;
        float      elapsed = 0f;

        while (elapsed < _rotateDuration)
        {
            elapsed += Time.deltaTime;
            float t  = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / _rotateDuration));
            _rotationTarget.localRotation = Quaternion.Lerp(start, target, t);
            yield return null;
        }

        _rotationTarget.localRotation = target;
        _rotateCoroutine = null;
    }

    private Quaternion TargetRotation()
    {
        Vector3 euler = Vector3.zero;
        SetAxisValue(ref euler, _currentStep * _stepAngle);
        return Quaternion.Euler(euler);
    }

    private void SetAxisValue(ref Vector3 euler, float value)
    {
        switch (_axis)
        {
            case RotationAxis.X: euler.x = value; break;
            case RotationAxis.Y: euler.y = value; break;
            case RotationAxis.Z: euler.z = value; break;
        }
    }

    // ── Lens ───────────────────────────────────────────────────────────────────

    private void ApplyCurrentLens()
    {
        if (_lensOptions == null || _lensOptions.Length == 0) return;
        var lens = _lensOptions[Mathf.Clamp(_currentStep, 0, _lensOptions.Length - 1)];
        if (_targetSpotlight != null) _targetSpotlight.SetLens(lens);
    }
}

/// <summary>Local-space axis around which the button rotates.</summary>
public enum RotationAxis { X, Y, Z }
