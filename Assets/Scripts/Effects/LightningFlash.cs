using System.Collections;
using UnityEngine;

    /// <summary>
    /// One-shot lightning flash outside the window: the assigned light
    /// flickers in THREE strikes (strike → decay → stronger strike → decay →
    /// dying strike → long decay to zero) while a thunder clip plays with it.
    /// Designed to be triggered by WakeUpIntroController when the player
    /// turns toward the door. Plays EXACTLY ONCE per session — after the
    /// flash the light stays off forever (guards against skip/replay).
    /// The flash light is NOT part of the lighting power system — it has no
    /// EmergencyLamp; its authored intensity is the flash peak.
    /// </summary>
public class LightningFlash : MonoBehaviour
{
    [Header("Light")]
    [Tooltip("The flash light (placed outside the window facing into the room). " +
             "Its authored intensity in the Inspector is the PEAK of the flash.")]
    [SerializeField] private Light _flashLight;

    [Header("Flash Shape (seconds / intensity)")]
    [Tooltip("Use the light's own authored intensity as the flash peak " +
             "(the peak is tuned on the Light component itself).")]
    [SerializeField] private bool _useLightIntensityAsPeak = true;

    [Tooltip("Peak intensity of the first strike (used when the peak above is NOT taken from the light).")]
    [SerializeField, Min(0.1f)] private float _firstStrikePeak = 14f;

    [Tooltip("Ramp INTO the first strike (s). A real bolt is instant; keep tiny.")]
    [SerializeField, Min(0f)] private float _firstStrikeRamp = 0.03f;

    [Tooltip("Decay time of the first strike (s).")]
    [SerializeField, Min(0.01f)] private float _firstStrikeDecay = 0.25f;

    [Tooltip("Pause between the first strike and the second, stronger one (s).")]
    [SerializeField, Min(0f)] private float _secondStrikeDelay = 0.12f;

    [Tooltip("Peak intensity of the second strike (fraction of the first).")]
    [SerializeField, Range(0f, 1f)] private float _secondStrikeFraction = 0.85f;

    [Tooltip("Decay time of the second strike (s).")]
    [SerializeField, Min(0.01f)] private float _secondStrikeDecay = 0.35f;

    [Tooltip("Pause between the second strike and the final, dying one (s).")]
    [SerializeField, Min(0f)] private float _thirdStrikeDelay = 0.15f;

    [Tooltip("Peak intensity of the third (dying) strike (fraction of the first).")]
    [SerializeField, Range(0f, 1f)] private float _thirdStrikeFraction = 0.5f;

    [Tooltip("Decay time of the third strike (s) — the longest tail: the light dies slowly.")]
    [SerializeField, Min(0.01f)] private float _thirdStrikeDecay = 0.55f;

    [Header("Thunder Audio")]
    [Tooltip("Thunder clip source (plays once, a beat after the flash).")]
    [SerializeField] private AudioSource _thunderSource;

    [Tooltip("Delay between the flash and the thunder (s) — distance from the storm.")]
    [SerializeField, Min(0f)] private float _thunderDelay = 0.6f;

    /// <summary>Raised once, when the flash sequence completes.</summary>
    public event System.Action OnFlashFinished;

    private bool _flashed;
    private float _peakIntensity;

    private void Awake()
    {
        if (_flashLight != null)
        {
            // The authored intensity IS the flash peak (tuned on the Light itself);
            // the light starts OFF — the flash is the only thing that turns it on.
            _peakIntensity = _useLightIntensityAsPeak ? _flashLight.intensity : _firstStrikePeak;
            _flashLight.intensity = 0f;
            _flashLight.enabled = false;
        }
    }

    /// <summary>
    /// Triggers the flash. Safe to call repeatedly — only the first call
    /// per session actually plays; every later call is a no-op.
    /// </summary>
    public void Flash()
    {
        if (_flashed) return;
        _flashed = true;
        StartCoroutine(FlashRoutine());
    }

    private IEnumerator FlashRoutine()
    {
        // Thunder runs in PARALLEL with the light: its delay counts from the
        // strike moment, not from the end of the flash sequence.
        Coroutine thunder = _thunderSource != null ? StartCoroutine(ThunderRoutine()) : null;

        // Unscaled time: the intro must keep playing under a focus-loss pause.
        if (_flashLight != null)
        {
            _flashLight.enabled = true;

            // Three strikes, each slower to die — the last one has the LONGEST
            // tail so the room sinks into darkness gradually, not abruptly.
            yield return RampRoutine(_firstStrikeRamp, _peakIntensity);
            yield return DecayRoutine(_firstStrikeDecay);

            if (_secondStrikeDelay > 0f) yield return new WaitForSecondsRealtime(_secondStrikeDelay);
            yield return RampRoutine(0.02f, _peakIntensity * _secondStrikeFraction);
            yield return DecayRoutine(_secondStrikeDecay);

            if (_thirdStrikeDelay > 0f) yield return new WaitForSecondsRealtime(_thirdStrikeDelay);
            yield return RampRoutine(0.03f, _peakIntensity * _thirdStrikeFraction);
            yield return DecayRoutine(_thirdStrikeDecay);

            // Fully out — forever.
            _flashLight.intensity = 0f;
            _flashLight.enabled = false;
        }

        // Wait until the thunder has actually STARTED before disarming —
        // `enabled = false` would kill a pending thunder delay coroutine.
        if (thunder != null) yield return thunder;

        OnFlashFinished?.Invoke();
        enabled = false; // the component is done — nothing can re-trigger it
    }

    private IEnumerator ThunderRoutine()
    {
        if (_thunderDelay > 0f) yield return new WaitForSecondsRealtime(_thunderDelay);
        _thunderSource.Play();
    }

    /// <summary>Linear ramp of the light intensity from 0 to the peak.</summary>
    private IEnumerator RampRoutine(float duration, float peak)
    {
        if (duration <= 0f)
        {
            _flashLight.intensity = peak;
            yield break;
        }
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            _flashLight.intensity = Mathf.Lerp(0f, peak, Mathf.Clamp01(t / duration));
            yield return null;
        }
        _flashLight.intensity = peak;
    }

    /// <summary>Exponential-style decay of the light intensity back to 0.</summary>
    private IEnumerator DecayRoutine(float duration)
    {
        float t = 0f;
        float startIntensity = _flashLight.intensity;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float p = Mathf.Clamp01(t / duration);
            // Quadratic decay: the light "hangs" briefly then falls off —
            // reads like a distant flash reflecting off the walls.
            _flashLight.intensity = Mathf.Lerp(startIntensity, 0f, p * p);
            yield return null;
        }
        _flashLight.intensity = 0f;
    }

    private void OnDisable()
    {
        // Kill any pending sequence if the object is disabled mid-flash.
        StopAllCoroutines();
        if (_flashLight != null)
        {
            _flashLight.intensity = 0f;
            _flashLight.enabled = false;
        }
    }
}
