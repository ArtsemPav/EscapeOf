using UnityEngine;

/// <summary>
/// Keeps an extra portal layer (soul tunnel, light rays) in sync with the portal funnel:
/// copies the funnel's current opacity and reveal into the layer material via a
/// MaterialPropertyBlock, and optionally drives a light by the same visibility,
/// so the layer fades in and unfolds together with the activation sequence.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class PortalTunnelSync : MonoBehaviour
{
    private const string OpacityProp = "_Opacity";
    private const string RevealProp = "_Reveal";
    private const float FullOpacity = 1f;

    [Tooltip("Funnel controller driving opacity and reveal. Searched in the parent if empty.")]
    [SerializeField] private PortalFunnelController _controller;

    [Header("Optional Light")]
    [Tooltip("Light whose intensity follows the portal visibility (opacity * reveal).")]
    [SerializeField] private Light _syncedLight;
    [Tooltip("Intensity of the synced light when the portal is fully open.")]
    [SerializeField] private float _syncedLightMaxIntensity = 2f;

    private Renderer _renderer;
    private MaterialPropertyBlock _propertyBlock;
    private int _opacityId;
    private int _revealId;

    private void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _propertyBlock = new MaterialPropertyBlock();
        _opacityId = Shader.PropertyToID(OpacityProp);
        _revealId = Shader.PropertyToID(RevealProp);

        if (_controller == null && transform.parent != null)
            _controller = transform.parent.GetComponentInChildren<PortalFunnelController>();

        if (_syncedLight != null)
            _syncedLight.intensity = 0f;
    }

    private void LateUpdate()
    {
        if (_controller == null)
            return;

        float opacity = _controller.CurrentOpacity;
        float reveal = _controller.Reveal;

        // The material's own "Global Opacity" acts as the maximum, so it stays tweakable in the inspector
        float materialOpacity = GetMaterialOpacity();

        _renderer.GetPropertyBlock(_propertyBlock);
        _propertyBlock.SetFloat(_opacityId, opacity * materialOpacity);
        _propertyBlock.SetFloat(_revealId, reveal);
        _renderer.SetPropertyBlock(_propertyBlock);

        if (_syncedLight != null)
            _syncedLight.intensity = _syncedLightMaxIntensity * opacity * Mathf.SmoothStep(0f, 1f, reveal);
    }

    private float GetMaterialOpacity()
    {
        Material material = _renderer.sharedMaterial;
        if (material == null || !material.HasProperty(_opacityId))
            return FullOpacity;
        return material.GetFloat(_opacityId);
    }
}
