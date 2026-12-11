using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The "helmet wearing" gag: when the player drags this object up above their head
/// and releases it (mimicking putting it on), the helmet appears to be worn — it
/// follows the camera for a while, then loses grip and drops to the floor.
/// Purely cosmetic: no equip state, nothing is saved, the gag can repeat forever.
/// Hook into PhysicsDraggable.ReleasedByPlayer, fired by PhysicsGrabber on release.
/// </summary>
[RequireComponent(typeof(PhysicsDraggable))]
public class HelmetGag : MonoBehaviour
{
    [Header("Wear Detection (checked on release)")]
    [Tooltip("Max horizontal distance between the released object and the camera for the release to count as 'putting it on the head'.")]
    [SerializeField, Min(0.05f)] private float _headHorizontalRadius = 0.4f;

    [Tooltip("The object must be released at least this far ABOVE the camera (camera eye level, metres).")]
    [SerializeField, Min(0f)] private float _minHeightAboveCamera = 0.1f;

    [Tooltip("Seconds after a release during which a helmet flying into the head zone still counts as " +
             "'putting it on'. Covers the drag-spring lag: while being carried up, the helmet trails " +
             "behind the camera, so it is usually released just below the head zone and flies into it.")] 
    [SerializeField, Range(0f, 2f)] private float _catchWindowDuration = 0.75f;

    [Header("Worn Behavior")]
    [Tooltip("Position of the helmet relative to the camera while worn (X right, Y up, Z forward). " +
             "Calibrate so the eye sits at the eye-slit level: with the helmet mesh (dome Y -0.22..0.46, " +
             "slits at Y ~0.15..0.20 in mesh units) and scale 0.7, a good start is (0, -0.105, -0.09).")]
    [SerializeField] private Vector3 _wornLocalPosition = new Vector3(0f, -0.105f, -0.09f);

    [Tooltip("Rotation of the helmet relative to the camera while worn (Euler degrees). " +
             "The mesh faces +Z, so (0,0,0) puts the face forward.")]
    [SerializeField] private Vector3 _wornLocalEulerAngles = new Vector3(0f, 0f, 0f);

    [Tooltip("While worn, render the helmet double-sided (material copies with Cull Off) so the " +
             "eye slits and inner shell are visible from inside. Restored on fall-off.")]
    [SerializeField] private bool _doubleSidedWhenWorn = true;

    [Tooltip("Min seconds the helmet stays on the head before falling off.")]
    [SerializeField, Min(0.5f)] private float _wearDurationMin = 10f;
    [Tooltip("Max seconds the helmet stays on the head before falling off.")]
    [SerializeField, Min(0.5f)] private float _wearDurationMax = 20f;

    [Tooltip("Falls off early when the player crouches — a helmet does not fit under a low ceiling.")]
    [SerializeField] private bool _fallOffOnCrouch = true;

    [Header("Equip Sound (optional)")]
    [Tooltip("Clips played once when the helmet lands on the head. Empty = silent equip.")]
    [SerializeField] private AudioClip[] _equipClips = new AudioClip[0];

    [Tooltip("Volume of the equip sound.")]
    [SerializeField, Range(0f, 1f)] private float _equipVolume = 0.8f;

    [Header("Equip Animation")]
    [Tooltip("Seconds the helmet takes to fly from the release point onto the head. 0 = instant snap.")]
    [SerializeField, Min(0f)] private float _equipDuration = 0.35f;

    [Tooltip("Curve of the equip motion: distance covered over time. Default ease-out (fast start, soft landing).")]
    [SerializeField] private AnimationCurve _equipEase = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("Flashlight While Worn")]
    [Tooltip("While worn, the helmet renderer drops the flashlight's rendering layers (light groups) " +
             "so the torch does not shine inside the helmet; restored on fall-off.")]
    [SerializeField] private bool _blockFlashlightWhileWorn = true;

    [Tooltip("Fallback if light masks are ignored (GPU Resident Drawer): while worn, the flashlight " +
             "Light component is disabled entirely and restored on fall-off. Bulletproof but the " +
             "world goes dark for the wear duration.")]
    [SerializeField] private bool _disableFlashlightLightWhileWorn = true;

    private const float EquipPitch = 1f;
    private const int WornLayer = 2; // Ignore Raycast — the worn helmet must not block grab/interact rays

    private PhysicsDraggable _draggable;
    private Rigidbody _body;
    private Collider[] _colliders;
    private int[] _originalLayers;
    private Transform _originalParent;
    private AudioSource _equipSource;
    private FPSController _player;
    private Transform _cameraTransform;

    private Coroutine _wearRoutine;
    private Coroutine _catchRoutine;
    private bool _wasCrouching;
    private uint _flashlightRenderingLayerBits;
    private int _savedFlashlightCullingMask;
    private int _rendererOriginalLayer;
    private bool _flashlightWasEnabled;
    private float _savedFlashlightIntensity;

    private MeshRenderer _renderer;
    private Material[] _originalMaterials;
    private Material[] _doubleSidedMaterials;
    private Vector3 _originalLocalScale;
    private uint _originalRenderingLayerMask;

    private void Awake()
    {
        _draggable = GetComponent<PhysicsDraggable>();
        _body = GetComponent<Rigidbody>();
        _originalParent = transform.parent;
        _renderer = GetComponentInChildren<MeshRenderer>(includeInactive: true);
        _originalMaterials = _renderer != null ? _renderer.sharedMaterials : new Material[0];
        _originalLocalScale = transform.localScale;
        _originalRenderingLayerMask = _renderer != null ? _renderer.renderingLayerMask : 0u;

        if (_doubleSidedWhenWorn && _renderer != null)
        {
            // One shared set of Cull-Off copies, built once. RenderQueue/keywords are copied
            // by the material copy constructor; only culling flips to two-sided.
            // _LIGHT_LAYERS must be ON for the shader to respect rendering layer masks at all —
            // without it the helmet stays lit by the flashlight no matter what the renderer mask says.
            _doubleSidedMaterials = new Material[_originalMaterials.Length];
            for (int i = 0; i < _originalMaterials.Length; i++)
            {
                Material src = _originalMaterials[i];
                Material twoSided = new Material(src);
                twoSided.name = src.name + " (Worn TwoSided)";
                twoSided.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                twoSided.EnableKeyword("_LIGHT_LAYERS");
                _doubleSidedMaterials[i] = twoSided;
            }
        }
        _colliders = GetComponentsInChildren<Collider>(includeInactive: true);
        _originalLayers = new int[_colliders.Length];
        for (int i = 0; i < _colliders.Length; i++)
            _originalLayers[i] = _colliders[i].gameObject.layer;

        // The MeshRenderer itself must move to WornLayer while worn: Light.cullingMask filters
        // renderers by their GameObject layer, and this is the mechanism that actually keeps
        // the torch from shining inside the helmet (rendering layer masks are unreliable with
        // the GPU Resident Drawer).
        _rendererOriginalLayer = gameObject.layer;

        _equipSource = gameObject.AddComponent<AudioSource>();
        _equipSource.playOnAwake = false;
        _equipSource.loop = false;
        _equipSource.spatialBlend = 1f;
        if (AudioManager.Instance != null)
            AudioManager.Instance.RouteSourceToSfxGroup(_equipSource);
    }

    private void OnEnable()
    {
        _draggable.ReleasedByPlayer += OnReleasedByPlayer;
    }

    private void OnDisable()
    {
        _draggable.ReleasedByPlayer -= OnReleasedByPlayer;
        if (_wearRoutine != null)
        {
            StopCoroutine(_wearRoutine);
            _wearRoutine = null;
        }
        IsWorn = false;
        if (_catchRoutine != null)
        {
            StopCoroutine(_catchRoutine);
            _catchRoutine = null;
        }
    }

#if UNITY_EDITOR
    /// <summary>Editor helper: rotate/position this object in prefab edit mode so it looks
    /// worn correctly (face toward -Z, dome up, as if the camera looked down -Z), then run
    /// this from the component context menu to store the transform as the worn placement.</summary>
    [ContextMenu("Capture Current Transform As Worn Placement")]
    private void CaptureCurrentTransformAsWornPlacement()
    {
        UnityEditor.Undo.RecordObject(this, "Capture Worn Placement");
        _wornLocalPosition = transform.localPosition;
        _wornLocalEulerAngles = transform.localEulerAngles;
        UnityEditor.EditorUtility.SetDirty(this);
    }

    /// <summary>Gizmo: draws where the player camera (the eyes) would sit with the current
    /// worn placement. The eyes must land inside the eye slits.</summary>
    private void OnDrawGizmosSelected()
    {
        Quaternion rot = Quaternion.Euler(_wornLocalEulerAngles);
        Vector3 cameraLocal = Quaternion.Inverse(rot) * (-_wornLocalPosition);
        cameraLocal /= Mathf.Max(Mathf.Abs(transform.localScale.x), 0.0001f);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.TransformPoint(cameraLocal), 0.05f);
        Gizmos.DrawLine(transform.TransformPoint(cameraLocal),
                        transform.TransformPoint(cameraLocal) + Vector3.forward * 0.15f);
    }
#endif

    /// <summary>Release check: counts when the object was let go right above the camera ("putting it on"),
    /// OR when it flies into the head zone shortly after a release — the drag spring makes the helmet
    /// trail behind the camera while being carried up, so it is usually released just below the head
    /// zone and lands there a few frames later. Without the catch window the gag misfires and the
    /// helmet bounces off the player instead of flying on.</summary>
    private void OnReleasedByPlayer(Transform cameraTransform)
    {
        if (_wearRoutine != null) return; // already worn

        _cameraTransform = cameraTransform;
        _player = cameraTransform.GetComponentInParent<FPSController>();

        if (IsInHeadZone())
        {
            StartWearing();
            return;
        }

        // Near miss: watch the flying helmet for a short window.
        if (_catchRoutine == null && _catchWindowDuration > 0f)
            _catchRoutine = StartCoroutine(CatchWindowRoutine());
    }

    /// <summary>True when the helmet is close enough horizontally and above the camera.</summary>
    private bool IsInHeadZone()
    {
        if (_cameraTransform == null) return false;
        // While the player is holding the helmet again the spring, not the head, drives it —
        // the catch must not fire on a helmet that is simply being carried around.
        if (PhysicsGrabber.CurrentlyGrabbed == _draggable) return false;

        Vector3 toHelmet = _body.position - _cameraTransform.position;
        Vector3 flat = new Vector3(toHelmet.x, 0f, toHelmet.z);
        return flat.magnitude <= _headHorizontalRadius && toHelmet.y >= _minHeightAboveCamera;
    }

    /// <summary>Short grace period after a release: if the helmet flies into the head zone
    /// (or the player ducks under it — lifts the helmet above their eyes), the gag fires.
    /// Any re-grab cancels the catch, as does the window expiring.</summary>
    private IEnumerator CatchWindowRoutine()
    {
        float elapsed = 0f;
        while (elapsed < _catchWindowDuration)
        {
            elapsed += Time.deltaTime;

            if (IsInHeadZone())
            {
                _catchRoutine = null;
                StartWearing();
                yield break;
            }

            yield return null;
        }
        _catchRoutine = null;
    }

    private void StartWearing()
    {
        IsWorn = true;
        _wearRoutine = StartCoroutine(WearRoutine());
    }

    /// <summary>True while the helmet is worn — from the moment the equip starts until it falls off.
    /// Polled by HelmetWornRevealer to show/hide the wall runes.</summary>
    public bool IsWorn { get; private set; }

    /// <summary>Translates the flashlight light's rendering layer mask (light groups) into bits
    /// to strip from the helmet renderer while worn.</summary>
    private uint BuildFlashlightLayerBits()
    {
        if (!_blockFlashlightWhileWorn) return 0u;
        FlashlightController flashlight = FlashlightController.Instance;
        if (flashlight == null) return 0u;
        Light light = flashlight.GetComponent<Light>();
        return light != null ? (uint)light.renderingLayerMask : 0u;
    }

    private IEnumerator WearRoutine()
    {
        yield return EquipFlyIn();

        float duration = Random.Range(_wearDurationMin, _wearDurationMax);
        float elapsed = 0f;
        _wasCrouching = _player != null && _player.IsCrouching;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            if (_fallOffOnCrouch && _player != null)
            {
                bool crouching = _player.IsCrouching;
                if (crouching && !_wasCrouching) break; // crouched while wearing — helmet falls
                _wasCrouching = crouching;
            }
            yield return null;
        }

        FallOff();
        IsWorn = false;
        _wearRoutine = null;
    }

    /// <summary>Parents the helmet to the camera KEEPING its world pose (it stays where the
    /// player let it go), then flies it to the worn placement over _equipDuration.
    /// The equip sound plays when the helmet lands on the head, not at release.</summary>
    private IEnumerator EquipFlyIn()
    {
        _body.isKinematic = true;
        _body.detectCollisions = false;

        // Move to Ignore Raycast so the worn helmet cannot block grab/interact raycasts.
        // The renderer's GameObject layer moves too — Light.cullingMask (the CPU-side filter
        // that actually blocks the torch from lighting the worn helmet) matches renderers
        // against the object layer.
        for (int i = 0; i < _colliders.Length; i++)
            _colliders[i].gameObject.layer = WornLayer;
        gameObject.layer = WornLayer;

        Transform cameraTransform = _cameraTransform;
        transform.SetParent(cameraTransform, worldPositionStays: true);
        // Keep scale stable: worldPositionStays leaves the composed world scale, which may
        // drift from the authored one — restore the authored local scale immediately.
        transform.localScale = _originalLocalScale;

        if (_doubleSidedMaterials != null && _renderer != null)
            _renderer.sharedMaterials = _doubleSidedMaterials;

        // Take the helmet out of the flashlight's rendering layers so the torch
        // does not shine straight into the player's face through the visor.
        // Computed here (not in Awake) because FlashlightController.Instance may not exist yet at Awake time.
        if (_renderer != null)
        {
            _flashlightRenderingLayerBits = BuildFlashlightLayerBits();
            _renderer.renderingLayerMask = _originalRenderingLayerMask & ~_flashlightRenderingLayerBits;
        }

        // Belt-and-braces: also exclude the worn layer from the flashlight's culling mask.
        // Rendering layer masks can be unreliable with the GPU Resident Drawer (its masks are
        // cached on GPU and ignore runtime changes), while cullingMask is applied on the CPU
        // and always works. The worn helmet sits on layer WornLayer (Ignore Raycast); nothing
        // else in the game (UV secrets etc.) lives there, so excluding it is safe.
        FlashlightController flashlight = FlashlightController.Instance;
        if (flashlight != null)
        {
            Light flashlightLight = flashlight.GetComponent<Light>();
            if (flashlightLight != null && _disableFlashlightLightWhileWorn)
            {
                _flashlightWasEnabled = flashlightLight.enabled;
                _savedFlashlightIntensity = flashlightLight.intensity;
                flashlightLight.enabled = false;
            }
        }

        Vector3 startPos = transform.localPosition;
        Quaternion startRot = transform.localRotation;

        Vector3 endPos = _wornLocalPosition;
        Quaternion endRot = Quaternion.Euler(_wornLocalEulerAngles);

        if (_equipDuration <= 0f)
        {
            transform.localPosition = endPos;
            transform.localRotation = endRot;
            PlayEquipSound();
            yield break;
        }

        float t = 0f;
        while (t < 1f)
        {
            t = Mathf.MoveTowards(t, 1f, Time.deltaTime / _equipDuration);
            float eased = _equipEase.Evaluate(t);
            transform.localPosition = Vector3.LerpUnclamped(startPos, endPos, eased);
            transform.localRotation = Quaternion.SlerpUnclamped(startRot, endRot, eased);
            yield return null;
        }

        transform.localPosition = endPos;
        transform.localRotation = endRot;
        PlayEquipSound();
    }

    private void PlayEquipSound()
    {
        if (_equipClips.Length == 0) return;
        _equipSource.pitch = EquipPitch;
        _equipSource.PlayOneShot(_equipClips[Random.Range(0, _equipClips.Length)], _equipVolume);
    }

    /// <summary>Returns the flashlight's cullingMask saved by the last equip, if still held.</summary>
    private void RestoreFlashlightCullingMask()
    {
        FlashlightController flashlight = FlashlightController.Instance;
        if (flashlight != null)
        {
            Light flashlightLight = flashlight.GetComponent<Light>();
            if (flashlightLight != null)
            {
                if (_savedFlashlightCullingMask != 0)
                    flashlightLight.cullingMask = _savedFlashlightCullingMask;

                if (_disableFlashlightLightWhileWorn && _flashlightWasEnabled)
                {
                    flashlightLight.enabled = true;
                    flashlightLight.intensity = _savedFlashlightIntensity;
                }
            }
        }
        _savedFlashlightCullingMask = 0;
        _flashlightWasEnabled = false;
    }

    private void FallOff()
    {
        // Back to the scene root so physics owns it again; keep scene Y position untouched.
        transform.SetParent(_originalParent != null ? _originalParent : null, worldPositionStays: true);

        _body.isKinematic = false;
        _body.detectCollisions = true;

        for (int i = 0; i < _colliders.Length; i++)
            _colliders[i].gameObject.layer = _originalLayers[i];
        gameObject.layer = _rendererOriginalLayer;

        if (_renderer != null && _originalMaterials != null && _originalMaterials.Length > 0)
            _renderer.sharedMaterials = _originalMaterials;

        // Flashlight lighting restored.
        if (_renderer != null)
            _renderer.renderingLayerMask = _originalRenderingLayerMask;
        RestoreFlashlightCullingMask();

        // Small random nudge so the fall looks natural, not scripted.
        _body.linearVelocity = Vector3.zero;
        _body.angularVelocity = new Vector3(
            Random.Range(-1f, 1f),
            Random.Range(-1f, 1f),
            Random.Range(-1f, 1f));
    }
}
