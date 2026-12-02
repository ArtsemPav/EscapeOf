using UnityEngine;

/// <summary>
/// Makes a SpriteRenderer visible only inside the flashlight's spotlight cone.
/// Uses a custom URP shader (Custom/HiddenWallSign) that:
///   - masks pixels outside the cone,
///   - fades brightness from beam center toward edges,
///   - fades alpha with distance (barely visible beyond MaxVisibleDistance),
///   - outputs HDR emission so URP Bloom creates a glow around the inscription.
/// The sprite is invisible by default and appears only when the flashlight
/// is on and set to the matching mode.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class HiddenWallSign : MonoBehaviour
{
    private const string ShaderName = "Custom/HiddenWallSign";

    private static readonly int FlashlightPosId     = Shader.PropertyToID("_FlashlightPos");
    private static readonly int FlashlightDirId     = Shader.PropertyToID("_FlashlightDir");
    private static readonly int SpotAngleCosId      = Shader.PropertyToID("_SpotAngleCos");
    private static readonly int EdgeSoftnessId      = Shader.PropertyToID("_EdgeSoftness");
    private static readonly int RadialFalloffId     = Shader.PropertyToID("_RadialFalloff");
    private static readonly int MaxVisibleDistId    = Shader.PropertyToID("_MaxVisibleDist");
    private static readonly int EmissionColorId     = Shader.PropertyToID("_EmissionColor");
    private static readonly int EmissionIntensityId = Shader.PropertyToID("_EmissionIntensity");
    private static readonly int FloodAmountId       = Shader.PropertyToID("_FloodAmount");

    [Tooltip("The flashlight mode that makes this sign visible.")]
    [SerializeField] private FlashlightMode visibleInMode = FlashlightMode.UV;

    [Tooltip("Disable the flashlight-driven visibility entirely (e.g. the sign is revealed by a horn sound instead).")]
    [SerializeField] private bool ignoreFlashlight = false;

    [Header("Beam Shape")]
    [Tooltip("How soft the cone boundary is (cosine space). 0 = hard cut, 0.12 = very soft.")]
    [SerializeField] [Range(0f, 0.12f)] private float edgeSoftness = 0.05f;

    [Tooltip("How quickly brightness drops from the beam center toward its edge. " +
             "1 = linear, 2 = quadratic, higher = tighter bright center.")]
    [SerializeField] [Range(0.5f, 4f)] private float radialFalloff = 1.5f;

    [Header("Distance Fade")]
    [Tooltip("Distance in metres at which the sign becomes barely visible.")]
    [SerializeField] [Min(0.1f)] private float maxVisibleDistance = 2f;

    [Header("Emission / Glow")]
    [Tooltip("HDR color of the inscription glow. Requires Bloom in the scene's Volume profile.")]
    [ColorUsage(showAlpha: false, hdr: true)]
    [SerializeField] private Color emissionColor = new Color(0f, 0.5f, 2f);

    [Tooltip("Emission multiplier. Values above 1 feed URP Bloom. " +
             "Raise Bloom Threshold in the Volume profile if glow is too wide.")]
    [SerializeField] [Range(0f, 10f)] private float emissionIntensity = 2f;

    private SpriteRenderer _renderer;
    private Light _flashlightLight;
    private MaterialPropertyBlock _propertyBlock;
    private bool _isVisible;
    private bool _subscribed;
    private bool _shaderFound;
    private float _forcedAmount;

    /// <summary>
    /// Makes the sign visible without the flashlight (0 = off, 1 = fully visible).
    /// While active the cone / radial / distance masks are ignored, so the whole sign
    /// glows as if lit by a room-wide UV source (e.g. UV lamp flashes in a cutscene).
    /// The normal flashlight behaviour keeps working when the amount is 0.
    /// </summary>
    public void SetForcedVisible(float amount)
    {
        _forcedAmount = Mathf.Clamp01(amount);
        UpdateVisibility();
    }

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _renderer.enabled = false;

        Shader shader = Shader.Find(ShaderName);
        _shaderFound = shader != null;
        if (_shaderFound)
            _renderer.material = new Material(shader);
        else
            Debug.LogError($"[HiddenWallSign] Shader '{ShaderName}' not found. " +
                           "Add it to Project Settings > Graphics > Always Included Shaders.", this);

        _propertyBlock = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        TrySubscribe();
    }

    private void Start()
    {
        TrySubscribe();
    }

    private void OnDisable()
    {
        var controller = FlashlightController.Instance;
        if (!_subscribed || controller == null) return;
        controller.OnModeChanged -= HandleModeChanged;
        _subscribed = false;
    }

    private void TrySubscribe()
    {
        if (_subscribed || ignoreFlashlight) return;

        var controller = FlashlightController.Instance;
        if (controller == null) return;

        _flashlightLight = controller.GetComponent<Light>();
        controller.OnModeChanged += HandleModeChanged;
        _subscribed = true;

        UpdateVisibility();
    }

    private void HandleModeChanged(FlashlightMode _)
    {
        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        if (_renderer == null) return; // SetForcedVisible called before Awake

        var controller = FlashlightController.Instance;
        bool byFlashlight = !ignoreFlashlight && controller != null && controller.IsOn && controller.CurrentMode == visibleInMode;

        _isVisible = _shaderFound && (byFlashlight || _forcedAmount > 0f);
        _renderer.enabled = _isVisible;
    }

    private void LateUpdate()
    {
        // Controller may appear after this sign was enabled (scene load order,
        // room reactivation) — an OnModeChanged that fired while we were
        // unsubscribed was missed, so keep retrying the subscription here.
        if (!_subscribed) TrySubscribe();

        // Unconditional self-heal: re-check the actual flashlight state every frame,
        // not only while the sign thinks it is visible. Room culling (RoomController.
        // SetGeometryActive) force-enables managed renderers on room reactivation —
        // including this sign's renderer with a stale cone MaterialPropertyBlock,
        // which made fragments of the sign glow under the wrong flashlight lens
        // (the "partial footprints visible after returning with Normal lens" bug).
        {
            var controllerNow = FlashlightController.Instance;
            bool byFlashlightNow = !ignoreFlashlight && controllerNow != null && controllerNow.IsOn && controllerNow.CurrentMode == visibleInMode;
            bool shouldBeVisible = _shaderFound && (byFlashlightNow || _forcedAmount > 0f);
            if (shouldBeVisible != _isVisible)
            {
                _isVisible = shouldBeVisible;
                _renderer.enabled = shouldBeVisible;
                if (!shouldBeVisible)
                    return;
            }
        }

        if (!_isVisible)
            return;

        var controller = FlashlightController.Instance;
        bool haveFlashlight = !ignoreFlashlight && controller != null && _flashlightLight != null;
        if (!haveFlashlight && _forcedAmount <= 0f)
            return;

        _renderer.GetPropertyBlock(_propertyBlock);

        if (haveFlashlight)
        {
            Transform lt = controller.transform;
            float halfAngleRad = _flashlightLight.spotAngle * 0.5f * Mathf.Deg2Rad;
            _propertyBlock.SetVector(FlashlightPosId, lt.position);
            _propertyBlock.SetVector(FlashlightDirId, lt.forward);
            _propertyBlock.SetFloat(SpotAngleCosId, Mathf.Cos(halfAngleRad));
        }

        _propertyBlock.SetFloat(FloodAmountId, _forcedAmount);
        _propertyBlock.SetFloat(EdgeSoftnessId, edgeSoftness);
        _propertyBlock.SetFloat(RadialFalloffId, radialFalloff);
        _propertyBlock.SetFloat(MaxVisibleDistId, maxVisibleDistance);
        _propertyBlock.SetColor(EmissionColorId, emissionColor);
        _propertyBlock.SetFloat(EmissionIntensityId, emissionIntensity);
        _renderer.SetPropertyBlock(_propertyBlock);
    }
}
