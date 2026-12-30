using UnityEngine;

/// <summary>
/// Lightweight procedural cloth sway for hanging pennants. Deforms a per-instance copy of
/// the mesh on the CPU: the top (rod) stays fixed, displacement grows toward the bottom,
/// a travelling wave plus shared Perlin gusts imitate a gentle draft. Tassels follow the
/// cloth because the offset depends only on vertex height, so no geometry tears apart
/// (unlike Unity Cloth on disconnected tassel pieces).
/// The sway runs only while the player stands in the owning room (RoomController found in
/// parents, reported by RoomVisibilityManager), and fades in/out smoothly.
/// Requires the source mesh to be Read/Write enabled.
/// </summary>
[RequireComponent(typeof(MeshFilter))]
public class PennantWindSway : MonoBehaviour
{
    private const float FIXED_TOP_FRACTION = 0.13f;
    private const float DEPTH_FALLOFF_POWER = 1.6f;
    private const float WAVE_SPATIAL_FREQUENCY = 3.2f;
    private const float SIDE_SWAY_RATIO = 0.35f;
    private const float SIDE_FREQUENCY_RATIO = 0.63f;
    private const float GUST_SPATIAL_SCALE = 0.35f;
    private const float BOUNDS_PADDING = 0.25f;
    private const float PHASE_HASH_SCALE = 12.9898f;
    private const float FULL_CIRCLE_RADIANS = Mathf.PI * 2f;
    private const float ACTIVE_WEIGHT_EPSILON = 0.001f;

    [Tooltip("Maximum forward/back displacement of the pennant bottom, in meters.")]
    [SerializeField] private float _swayAmplitude = 0.045f;

    [Tooltip("Base oscillation speed of the cloth wave, in radians per second.")]
    [SerializeField] private float _swayFrequency = 1.4f;

    [Tooltip("Extra displacement added by slow wind gusts, in meters.")]
    [SerializeField] private float _gustAmplitude = 0.035f;

    [Tooltip("How fast gust strength changes over time.")]
    [SerializeField] private float _gustSpeed = 0.22f;

    [Tooltip("Seconds needed to fade the sway in or out when the player enters/leaves the room.")]
    [SerializeField] private float _fadeDuration = 1.5f;

    [Tooltip("Optional explicit room; resolved from parents when empty.")]
    [SerializeField] private RoomController _room;

    private Mesh _deformedMesh;
    private Vector3[] _baseVertices;
    private Vector3[] _workVertices;
    private float[] _depthWeights;
    private float[] _depthFractions;
    private float _phaseOffset;
    private float _activeWeight;
    private bool _playerInRoom;
    private bool _subscribed;
    private bool _meshAtRest = true;

    private void Awake()
    {
        if (_room == null) _room = GetComponentInParent<RoomController>();

        var meshFilter = GetComponent<MeshFilter>();
        Mesh sourceMesh = meshFilter.sharedMesh;
        if (sourceMesh == null || !sourceMesh.isReadable)
        {
            Debug.LogWarning($"[PennantWindSway] '{name}': mesh missing or not Read/Write enabled — sway disabled.");
            enabled = false;
            return;
        }

        _deformedMesh = Instantiate(sourceMesh);
        _deformedMesh.name = sourceMesh.name + "_Sway";
        _deformedMesh.MarkDynamic();
        meshFilter.sharedMesh = _deformedMesh;

        CacheVertexWeights(sourceMesh);
        _phaseOffset = Mathf.Repeat(Mathf.Sin(transform.position.x * PHASE_HASH_SCALE + transform.position.z) * 43758.5453f, 1f) * FULL_CIRCLE_RADIANS;
    }

    private void OnEnable() => TrySubscribe();

    private void OnDisable()
    {
        Unsubscribe();
        RestoreRestPose();
    }

    private void OnDestroy()
    {
        if (_deformedMesh != null) Destroy(_deformedMesh);
    }

    private void Update()
    {
        if (!_subscribed) TrySubscribe();
        _playerInRoom = UpdateRoomTracking();

        float target = _playerInRoom ? 1f : 0f;
        float step = _fadeDuration > 0f ? Time.deltaTime / _fadeDuration : 1f;
        _activeWeight = Mathf.MoveTowards(_activeWeight, target, step);

        if (_activeWeight <= ACTIVE_WEIGHT_EPSILON)
        {
            RestoreRestPose();
            return;
        }

        Deform(Time.time, Mathf.SmoothStep(0f, 1f, _activeWeight));
    }

    /// <summary>Precomputes per-vertex height weights: 0 at the fixed rod, 1 at the tip.</summary>
    private void CacheVertexWeights(Mesh sourceMesh)
    {
        _baseVertices = sourceMesh.vertices;
        _workVertices = new Vector3[_baseVertices.Length];
        _depthWeights = new float[_baseVertices.Length];
        _depthFractions = new float[_baseVertices.Length];

        Bounds bounds = sourceMesh.bounds;
        float top = bounds.max.y;
        float length = Mathf.Max(bounds.size.y, Mathf.Epsilon);

        for (int i = 0; i < _baseVertices.Length; i++)
        {
            float depth = Mathf.Clamp01((top - _baseVertices[i].y) / length);
            float free = Mathf.Clamp01((depth - FIXED_TOP_FRACTION) / (1f - FIXED_TOP_FRACTION));
            _depthFractions[i] = depth;
            _depthWeights[i] = Mathf.Pow(free, DEPTH_FALLOFF_POWER);
        }

        bounds.Expand(BOUNDS_PADDING);
        _deformedMesh.bounds = bounds;
    }

    private void Deform(float time, float intensity)
    {
        Vector3 worldPosition = transform.position;
        float gust = Mathf.PerlinNoise(time * _gustSpeed + worldPosition.x * GUST_SPATIAL_SCALE,
                                       worldPosition.z * GUST_SPATIAL_SCALE) * 2f - 1f;
        float wavePhase = time * _swayFrequency + _phaseOffset;

        for (int i = 0; i < _baseVertices.Length; i++)
        {
            float weight = _depthWeights[i];
            Vector3 vertex = _baseVertices[i];
            if (weight > 0f)
            {
                float depth = _depthFractions[i];
                float wave = Mathf.Sin(wavePhase - depth * WAVE_SPATIAL_FREQUENCY);
                float side = Mathf.Sin(wavePhase * SIDE_FREQUENCY_RATIO + depth * WAVE_SPATIAL_FREQUENCY * 0.5f);
                float forward = (wave * _swayAmplitude + gust * _gustAmplitude) * weight * intensity;
                vertex.z += forward;
                vertex.x += side * _swayAmplitude * SIDE_SWAY_RATIO * weight * intensity;
            }
            _workVertices[i] = vertex;
        }

        _deformedMesh.vertices = _workVertices;
        _meshAtRest = false;
    }

    private void RestoreRestPose()
    {
        if (_meshAtRest || _deformedMesh == null) return;
        _deformedMesh.vertices = _baseVertices;
        _meshAtRest = true;
    }

    private void TrySubscribe()
    {
        if (_subscribed || RoomVisibilityManager.Instance == null) return;
        RoomVisibilityManager.Instance.CurrentRoomChanged += HandleCurrentRoomChanged;
        _subscribed = true;
        HandleCurrentRoomChanged(RoomVisibilityManager.Instance.CurrentRoomName);
    }

    private void Unsubscribe()
    {
        if (!_subscribed) return;
        if (RoomVisibilityManager.Instance != null)
            RoomVisibilityManager.Instance.CurrentRoomChanged -= HandleCurrentRoomChanged;
        _subscribed = false;
    }

    private void HandleCurrentRoomChanged(string roomName)
    {
        _playerInRoom = _room != null && roomName == _room.gameObject.name;
    }

    // Event-driven room tracking alone is not enough: RoomVisibilityManager only raises
    // CurrentRoomChanged when it recomputes visibility, and several of its code paths
    // (last-trigger-exit gap tolerance, spawn reconcile) legitimately skip recomputation.
    // The reported room name can therefore stay stale while the player walks between
    // rooms, freezing the sway. Recompute the room from geometry every frame instead:
    // containment of the player position in the owning room's bounds is the same test
    // the manager itself uses, and a per-frame bounds check over one room is negligible.
    private bool UpdateRoomTracking()
    {
        if (_room == null) return false;
        var manager = RoomVisibilityManager.Instance;
        if (manager == null) return false;
        Vector3 playerPosition = manager.GetPlayerPosition();
        if (playerPosition == Vector3.zero) return false;
        return _room.ContainsPoint(playerPosition);
    }
}
