using System.Collections;
using UnityEngine;

/// <summary>
/// Marks a Light as a lightning flash source for StormLightningSystem.
/// The Light's authored intensity is the flash peak; Brightness scales it.
/// Registers itself with the storm director — no manual wiring needed.
/// </summary>
public class LightningBolt : MonoBehaviour
{
    [Tooltip("Peak multiplier on top of the Light's authored intensity.")]
    [SerializeField, Min(0f)] private float _brightness = 1f;

    private const float RegistrationRetryDelay = 0.1f;

    /// <summary>The flashed light. Null when the component is not on a Light.</summary>
    public Light Light { get; private set; }

    /// <summary>Peak multiplier on top of the Light's authored intensity.</summary>
    public float Brightness => _brightness;

    /// <summary>The light's authored intensity, captured in Awake as the flash peak.</summary>
    public float PeakIntensity { get; private set; }

    private void Awake()
    {
        Light = GetComponent<Light>();
        if (Light == null)
        {
            Debug.LogWarning($"[LightningBolt] No Light on '{name}' — bolt is ignored.", this);
            return;
        }
        PeakIntensity = Light.intensity;
    }

    private void OnEnable()
    {
        if (Light == null) return;
        TryRegister();
    }

    private void OnDisable()
    {
        if (StormLightningSystem.Instance != null)
            StormLightningSystem.Instance.UnregisterBolt(this);
    }

    private void TryRegister()
    {
        if (StormLightningSystem.Instance == null)
        {
            // The director may not have run Awake yet — retry shortly.
            StartCoroutine(RegisterWhenReady());
            return;
        }
        StormLightningSystem.Instance.RegisterBolt(this);
    }

    private IEnumerator RegisterWhenReady()
    {
        yield return new WaitForSeconds(RegistrationRetryDelay);
        if (isActiveAndEnabled && StormLightningSystem.Instance != null)
            StormLightningSystem.Instance.RegisterBolt(this);
    }
}
