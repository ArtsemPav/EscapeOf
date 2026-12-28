using System.Collections;
using UnityEngine;

/// <summary>
/// Painting that can be straightened on interaction.
/// On hover the interaction UI shows the configured crosshair icon and a localized hint
/// ("Поправить картину"). On click the frame smoothly aligns and a hidden object
/// (e.g. a note) drops from behind it to a pre-placed floor point via a scripted,
/// physics-free animation.
/// </summary>
public class PaintingInteraction : MonoBehaviour, IInteractable
{
    [Header("Hint")]
    [Tooltip("Localization key for the hover hint. Empty = default 'Поправить картину'.")]
    [SerializeField] private string _interactTextKey = LocalizationKeys.InteractLiftPainting;

    [Header("Crosshair")]
    [Tooltip("Crosshair icon shown on hover.")]
    [SerializeField] private CrosshairMode _crosshairMode = CrosshairMode.Hand;

    [Header("Straightening")]
    [Tooltip("World-space euler rotation applied to the frame after straightening.")]
    [SerializeField] private Vector3 _straightenedEuler = Vector3.zero;
    [Tooltip("Seconds of the straighten animation.")]
    [SerializeField] private float _straightenDuration = 0.4f;

    [Header("Sound")]
    [Tooltip("Clip played when the painting straightens.")]
    [SerializeField] private AudioClip _straightenClip;
    [Tooltip("Volume of the straighten sound.")]
    [SerializeField] private float _straightenVolume = 1f;

    [Header("Hidden Object")]
    [Tooltip("Prefab spawned behind the picture on interaction (e.g. a pickable note).")]
    [SerializeField] private GameObject _hiddenObjectPrefab;
    [Tooltip("World-space spawn point placed behind the frame. Optional — falls back to a point behind the frame.")]
    [SerializeField] private Transform _spawnPoint;
    [Tooltip("Distance behind the frame used when no spawn point is assigned.")]
    [SerializeField] private float _spawnBehindDistance = 0.25f;
    [Tooltip("Floor point where the hidden object lands. Optional — falls back to a point below the frame.")]
    [SerializeField] private Transform _dropPoint;
    [Tooltip("Seconds of the scripted drop animation.")]
    [SerializeField] private float _dropDuration = 0.6f;
    [Tooltip("Seconds of the settle animation after the drop.")]
    [SerializeField] private float _settleDuration = 0.12f;
    [Tooltip("Height above the drop point where the settle phase starts.")]
    [SerializeField] private float _settleHeight = 0.05f;

    [Header("Events")]
    [SerializeField] private UnityEngine.Events.UnityEvent _onStraightened;

    private const float FrameOffsetClearance = 0.05f;
    private const float DefaultDropDepth = 1.5f;

    private bool _straightened;
    private Coroutine _straightenRoutine;
    private Coroutine _dropRoutine;

    /// <summary>Interaction is available only until the painting is straightened.</summary>
    public bool CanInteract() => !_straightened;

    /// <summary>Straightens the painting and drops the hidden object behind it.</summary>
    public void Interact()
    {
        if (_straightened) return;
        _straightened = true;

        if (_straightenClip != null)
            AudioManager.Instance?.Play3DOneShot(_straightenClip, transform.position, _straightenVolume, 1f, 10f);

        if (_straightenRoutine != null) StopCoroutine(_straightenRoutine);
        _straightenRoutine = StartCoroutine(StraightenRoutine());

        SpawnHiddenObject();
        _onStraightened?.Invoke();
    }

    private IEnumerator StraightenRoutine()
    {
        Quaternion start = transform.rotation;
        Quaternion target = Quaternion.Euler(_straightenedEuler);
        for (float t = 0f; t < 1f; t += Time.deltaTime / _straightenDuration)
        {
            transform.rotation = Quaternion.Slerp(start, target, t);
            yield return null;
        }
        transform.rotation = target;
        _straightenRoutine = null;
    }

    private void SpawnHiddenObject()
    {
        if (_hiddenObjectPrefab == null) return;

        Vector3 spawnPos = _spawnPoint != null
            ? _spawnPoint.position
            : transform.position - transform.forward * (_spawnBehindDistance + FrameOffsetClearance);
        // Spawn aligned with the spawn point so the object can be pre-oriented
        // (e.g. a note hanging vertically in the gap between painting and wall).
        Quaternion spawnRot = _spawnPoint != null ? _spawnPoint.rotation : Quaternion.identity;

        Vector3 dropPos = _dropPoint != null
            ? _dropPoint.position
            : transform.position + Vector3.down * DefaultDropDepth;
        Quaternion dropRot = _dropPoint != null ? _dropPoint.rotation : Quaternion.Euler(90f, 0f, 0f);

        GameObject instance = Instantiate(_hiddenObjectPrefab, spawnPos, spawnRot);

        // The drop is fully scripted — physics must not fight the animation.
        Rigidbody body = instance.GetComponent<Rigidbody>();
        if (body != null) Destroy(body);

        if (_dropRoutine != null) StopCoroutine(_dropRoutine);
        _dropRoutine = StartCoroutine(DropRoutine(instance, spawnPos, spawnRot, dropPos, dropRot));
    }

    /// <summary>Scripted fall: ease-in descent to the floor, then a short settle.</summary>
    private IEnumerator DropRoutine(GameObject note, Vector3 fromPos, Quaternion fromRot, Vector3 toPos, Quaternion toRot)
    {
        Vector3 settlePos = toPos + Vector3.up * _settleHeight;

        for (float t = 0f; t < 1f; t += Time.deltaTime / _dropDuration)
        {
            float ease = t * t; // ease-in, как у свободного падения
            note.transform.SetPositionAndRotation(
                Vector3.Lerp(fromPos, settlePos, ease),
                Quaternion.Slerp(fromRot, toRot, ease));
            yield return null;
        }

        for (float t = 0f; t < 1f; t += Time.deltaTime / _settleDuration)
        {
            note.transform.SetPositionAndRotation(
                Vector3.Lerp(settlePos, toPos, t),
                Quaternion.Slerp(fromRot, toRot, 1f));
            yield return null;
        }

        note.transform.SetPositionAndRotation(toPos, toRot);
        _dropRoutine = null;
    }

    /// <summary>Returns the localized hover hint.</summary>
    public string GetInteractText() =>
        Localization.Get(string.IsNullOrEmpty(_interactTextKey)
            ? LocalizationKeys.InteractLiftPainting
            : _interactTextKey);

    public bool IsPickable() => false;

    public CrosshairMode GetCrosshairMode() => _crosshairMode;

    /// <summary>Single-click interaction, like notes and pickups.</summary>
    public bool UseLMBClick => true;
}
