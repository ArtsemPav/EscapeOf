using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Director of the ambient storm: fires randomized lightning flashes on all
/// LightningBolt lights at the same time and plays a positional thunder
/// one-shot near one of them. The authored intensity of each light (times the
/// bolt's Brightness) is its flash peak.
/// Thunder is heard only when the player is on an allowed floor AND not inside
/// a muted room — the player's room is resolved geometrically via
/// RoomController.ContainsPoint, so no reliance on room-name events.
/// The flash pattern is PROCEDURAL: every strike generates a new envelope
/// (random strike count, peaks, ramps, decays, pauses, optional trembling
/// tail). Lights are NOT part of the lighting power system — the storm works
/// with the master power off.
/// RARITY: strikes are rare by design — the gate (MinInterval/MaxInterval,
/// default 20-30 min) applies to every strike source. Programmatic triggers:
/// TryStrike() (respects the gate), ForceStrike() (bypasses it), the
/// StrikeStarted event (fires whenever a strike actually begins) and
/// CooldownRemaining (read-only inspection).
/// </summary>
public class StormLightningSystem : MonoBehaviour
{
    [System.Serializable]
    public class StrikeSettings
    {
        [Tooltip("Min/max number of strikes in one flash (1 = a single dry strike).")]
        [Min(1)] public int MinStrikes = 1;
        [Min(1)] public int MaxStrikes = 4;

        [Tooltip("Peak of each strike as a fraction of the light's peak intensity.")]
        [Min(0.05f)] public float MinPeakFraction = 0.5f;
        [Min(0.05f)] public float MaxPeakFraction = 1.0f;

        [Tooltip("Ramp INTO a strike (s). Real bolts are instant — keep tiny.")]
        [Min(0f)] public float MinRamp = 0.02f;
        [Min(0f)] public float MaxRamp = 0.05f;

        [Tooltip("Decay after each strike (s). The last strike decays the longest.")]
        [Min(0.05f)] public float MinDecay = 0.1f;
        [Min(0.05f)] public float MaxDecay = 0.6f;

        [Tooltip("Pause between strikes (s).")]
        [Min(0f)] public float MinPause = 0.05f;
        [Min(0f)] public float MaxPause = 0.25f;

        [Tooltip("Chance that the flash ends with a long trembling tail.")]
        [Range(0f, 1f)] public float TailChance = 0.5f;
        [Min(0.1f)] public float MinTailDuration = 0.3f;
        [Min(0.1f)] public float MaxTailDuration = 0.8f;
    }

    private const float TailMinPeak = 0.1f;
    private const float TailMaxPeak = 0.3f;
    private const float TailRamp = 0.01f;

    private readonly struct Strike
    {
        public readonly float Peak;
        public readonly float Ramp;
        public readonly float Decay;

        public Strike(float peak, float ramp, float decay)
        {
            Peak = peak;
            Ramp = ramp;
            Decay = decay;
        }
    }

    private sealed class FlashSource
    {
        public readonly LightningBolt Bolt;
        public readonly float PeakIntensity;
        public readonly string Floor;

        public FlashSource(LightningBolt bolt)
        {
            Bolt = bolt;
            PeakIntensity = bolt.PeakIntensity * bolt.Brightness;
            Floor = FindFloor(bolt.transform);
        }

        /// <summary>
        /// Resolves the floor folder of a transform, e.g. "/Env/2ndFloor/Room 5"
        /// → "2ndFloor". Walks up the hierarchy until it passes "/Env".
        /// </summary>
        public static string FindFloor(Transform t)
        {
            while (t.parent != null)
            {
                if (t.parent.name == "Env") return t.name;
                t = t.parent;
            }
            return null;
        }
    }

    public static StormLightningSystem Instance { get; private set; }

    [Header("Flash Envelope")]
    [SerializeField] private StrikeSettings _strikes = new StrikeSettings();

    [Header("Timing")]
    [Tooltip("Delay before the first strike after the scene starts (s).")]
    [SerializeField, Min(0f)] private float _initialDelay = 120f;
    [Tooltip("Minimum pause between flashes (s). 1200 = 20 minutes.")]
    [SerializeField, Min(0f)] private float _minInterval = 1200f;
    [Tooltip("Maximum pause between flashes (s). A new pause is rolled after every strike; all strikes (auto and manual) respect this gate.")]
    [SerializeField, Min(0f)] private float _maxInterval = 1800f;

    [Header("Thunder Audio")]
    [Tooltip("Thunder clips; one is picked per strike.")]
    [SerializeField] private AudioClip[] _thunderClips;
    [Tooltip("Delay between the flash and the thunder (s).")]
    [SerializeField, Min(0f)] private float _minThunderDelay = 0.4f;
    [SerializeField, Min(0f)] private float _maxThunderDelay = 1.5f;
    [Tooltip("3D rolloff hard cutoff for the thunder one-shot.")]
    [SerializeField, Min(1f)] private float _thunderMaxDistance = 18f;
    [SerializeField, Range(0f, 1f)] private float _thunderVolume = 1f;

    [Header("Thunder Floor Gate")]
    [Tooltip("Floor folder names under /Env that may hear thunder (matched against the player's current room path).")]
    [SerializeField] private string[] _thunderAudibleFloors = { "2ndFloor", "1stFloor" };

    [Tooltip("Rooms where thunder is NEVER heard, even on an allowed floor (matched by room name, e.g. 'Laboratory').")]
    [SerializeField] private string[] _thunderMutedRooms;

    [Header("Per-Light Variation")]
    [Tooltip("Random per-light peak multiplier applied on top of each strike peak (0 = all equal, 1 = very uneven).")]
    [SerializeField, Range(0f, 1f)] private float _perLightJitter = 0.15f;
    [Tooltip("Random per-light delay (s) so distant windows lag a frame or two behind.")]
    [SerializeField, Min(0f)] private float _perLightDelay = 0.04f;

    private readonly List<FlashSource> _lights = new List<FlashSource>();
    private readonly List<AudioClip> _thunderPool = new List<AudioClip>();
    private readonly List<FlashSource> _floorPool = new List<FlashSource>();
    private RoomController[] _allRooms;
    private AudioClip _lastThunderClip;
    private Coroutine _loop;

    /// <summary>Time (Time.time) when the next strike becomes allowed.</summary>
    private float _nextStrikeAllowedTime;
    private bool _strikeRunning;

    /// <summary>
    /// Raised every time a strike actually begins (flash + thunder pipeline),
    /// regardless of what triggered it — the auto loop, TryStrike or ForceStrike.
    /// </summary>
    public event System.Action StrikeStarted;

    /// <summary>Seconds until the next strike is allowed (0 = ready now).</summary>
    public float CooldownRemaining => Mathf.Max(0f, _nextStrikeAllowedTime - Time.time);

    /// <summary>
    /// Programmatic trigger that RESPECTS the rarity gate: fires a strike only
    /// when the cooldown has elapsed and no strike is already running.
    /// </summary>
    /// <returns>True when the strike was fired.</returns>
    public bool TryStrike()
    {
        if (_strikeRunning || Time.time < _nextStrikeAllowedTime) return false;
        BeginStrike();
        return true;
    }

    /// <summary>
    /// Programmatic trigger that BYPASSES the rarity gate (quests, scares,
    /// scripted events). Still skipped when a strike is already running so two
    /// coroutines never fight over the same lights.
    /// </summary>
    [ContextMenu("Test Strike")]
    public void ForceStrike()
    {
        if (_strikeRunning) return;
        BeginStrike();
    }

    private void BeginStrike()
    {
        if (_strikeRunning) return;
        _strikeRunning = true;
        // Every strike — auto or forced — pushes the gate a full interval out.
        _nextStrikeAllowedTime = Time.time + Random.Range(_minInterval, _maxInterval);
        StartCoroutine(StrikeRoutine());
        StrikeStarted?.Invoke();
    }

    /// <summary>Registers a lightning source; called by LightningBolt itself.</summary>
    public void RegisterBolt(LightningBolt bolt)
    {
        if (bolt == null || bolt.Light == null) return;
        if (_lights.Exists(f => f.Bolt == bolt)) return;

        _lights.Add(new FlashSource(bolt));

        // A light registered after the scene start missed the initial blackout.
        bolt.Light.intensity = 0f;
        bolt.Light.enabled = false;
    }

    /// <summary>Removes a lightning source from the registry.</summary>
    public void UnregisterBolt(LightningBolt bolt)
    {
        _lights.RemoveAll(f => f.Bolt == bolt);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        // Re-enable (or disable mid-strike) resets the run state cleanly and
        // restarts the auto loop.
        _strikeRunning = false;
        if (_loop == null) _loop = StartCoroutine(StormLoop());
    }

    private void OnDisable()
    {
        if (_loop != null)
        {
            StopCoroutine(_loop);
            _loop = null;
        }
        StopAllCoroutines();
        RestoreLights();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private IEnumerator StormLoop()
    {
        if (_initialDelay > 0f) yield return new WaitForSeconds(_initialDelay);
        while (true)
        {
            BeginStrike();
            yield return new WaitForSeconds(Mathf.Max(_minInterval, _nextStrikeAllowedTime - Time.time));
        }
    }

    private IEnumerator StrikeRoutine()
    {
        if (_lights.Count == 0) { _strikeRunning = false; yield break; }

        List<Strike> envelope = GenerateEnvelope();
        Coroutine thunder = StartCoroutine(ThunderRoutine());

        // All lights share ONE envelope (perfect sync); each light scales it
        // by its own jitter and lags by a small random delay.
        int count = _lights.Count;
        Coroutine[] flashes = new Coroutine[count];
        for (int i = 0; i < count; i++)
            flashes[i] = StartCoroutine(FlashLightRoutine(_lights[i], envelope));

        foreach (Coroutine flash in flashes)
            if (flash != null) yield return flash;

        yield return thunder;
        _strikeRunning = false;
    }

    private List<Strike> GenerateEnvelope()
    {
        StrikeSettings s = _strikes;
        int strikeCount = Random.Range(s.MinStrikes, s.MaxStrikes + 1);
        var envelope = new List<Strike>(strikeCount + 1);

        for (int i = 0; i < strikeCount; i++)
        {
            bool isLast = i == strikeCount - 1;
            envelope.Add(new Strike(
                Random.Range(s.MinPeakFraction, s.MaxPeakFraction),
                Random.Range(s.MinRamp, s.MaxRamp),
                // The last strike always decays the longest so the room sinks
                // into darkness gradually.
                isLast
                    ? Random.Range(s.MaxDecay * 0.75f, s.MaxDecay)
                    : Random.Range(s.MinDecay, s.MaxDecay * 0.75f)));
        }

        // Optional trembling tail: a tiny low peak with a long decay.
        if (Random.value < s.TailChance)
        {
            envelope.Add(new Strike(
                Random.Range(TailMinPeak, TailMaxPeak),
                TailRamp,
                Random.Range(s.MinTailDuration, s.MaxTailDuration)));
        }

        return envelope;
    }

    private IEnumerator FlashLightRoutine(FlashSource source, List<Strike> envelope)
    {
        // Distant windows lag a frame or two behind the strike.
        if (_perLightDelay > 0f)
            yield return new WaitForSeconds(Random.Range(0f, _perLightDelay));

        // Per-light jitter is rolled per STRIKE, not per session — the same
        // window can flash brighter one time and dimmer the next.
        float jitter = Mathf.Lerp(1f - _perLightJitter, 1f, Random.value);
        Light light = source.Bolt.Light;
        light.enabled = true;

        for (int i = 0; i < envelope.Count; i++)
        {
            Strike strike = envelope[i];
            float peak = source.PeakIntensity * strike.Peak * jitter;

            yield return RampRoutine(light, strike.Ramp, peak);
            yield return DecayRoutine(light, strike.Decay);

            if (i < envelope.Count - 1 && _strikes.MaxPause > 0f)
                yield return new WaitForSeconds(Random.Range(_strikes.MinPause, _strikes.MaxPause));
        }

        light.intensity = 0f;
        light.enabled = false;
    }

    private static IEnumerator RampRoutine(Light light, float duration, float peak)
    {
        if (duration <= 0f)
        {
            light.intensity = peak;
            yield break;
        }
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            light.intensity = Mathf.Lerp(0f, peak, Mathf.Clamp01(t / duration));
            yield return null;
        }
        light.intensity = peak;
    }

    private static IEnumerator DecayRoutine(Light light, float duration)
    {
        float t = 0f;
        float startIntensity = light.intensity;
        while (t < duration)
        {
            t += Time.deltaTime;
            float p = Mathf.Clamp01(t / duration);
            // Quadratic decay — the light "hangs" briefly, then falls off.
            light.intensity = Mathf.Lerp(startIntensity, 0f, p * p);
            yield return null;
        }
        light.intensity = 0f;
    }

    /// <summary>Picks a random thunder clip, never the same one twice in a row.</summary>
    private AudioClip PickThunderClip()
    {
        _thunderPool.Clear();
        foreach (AudioClip clip in _thunderClips)
        {
            if (clip != null && clip != _lastThunderClip) _thunderPool.Add(clip);
        }

        // Single clip (or all filtered out) → nothing to rotate, play it as-is.
        if (_thunderPool.Count == 0)
            return _thunderClips != null && _thunderClips.Length > 0 ? _thunderClips[0] : null;

        AudioClip picked = _thunderPool[Random.Range(0, _thunderPool.Count)];
        _lastThunderClip = picked;
        return picked;
    }

    private IEnumerator ThunderRoutine()
    {
        if (_thunderClips == null || _thunderClips.Length == 0) yield break;

        if (_maxThunderDelay > 0f)
            yield return new WaitForSeconds(Random.Range(_minThunderDelay, _maxThunderDelay));

        RoomController playerRoom = ResolvePlayerRoom();
        string playerFloor = playerRoom != null ? FlashSource.FindFloor(playerRoom.transform) : null;
        string roomName = playerRoom != null ? playerRoom.gameObject.name : null;

        bool thunderAllowed = playerFloor != null &&
                              System.Array.IndexOf(_thunderAudibleFloors, playerFloor) >= 0 &&
                              !IsMutedRoom(roomName);
        if (!thunderAllowed) yield break;

        Vector3 position = PickThunderPosition(playerFloor);
        AudioClip clip = PickThunderClip();
        if (clip == null) yield break;

        AudioManager.Instance?.Play3DOneShot(clip, position, _thunderVolume, 1f, _thunderMaxDistance);
    }

    /// <summary>
    /// Finds the room whose geometry bounds contain the player. Direct geometry
    /// check — independent of event timing and room NAME strings.
    /// </summary>
    private RoomController ResolvePlayerRoom()
    {
        var manager = RoomVisibilityManager.Instance;
        Vector3 playerPosition = manager != null ? manager.GetPlayerPosition() : Vector3.zero;
        if (playerPosition == Vector3.zero) return null;

        if (_allRooms == null) _allRooms = FindObjectsByType<RoomController>(FindObjectsSortMode.None);

        foreach (RoomController room in _allRooms)
        {
            if (room != null && room.ContainsPoint(playerPosition)) return room;
        }
        return null;
    }

    /// <summary>True when the given room name is on the thunder mute list.</summary>
    private bool IsMutedRoom(string roomName)
    {
        if (string.IsNullOrEmpty(roomName) || _thunderMutedRooms == null) return false;
        foreach (string muted in _thunderMutedRooms)
        {
            if (!string.IsNullOrEmpty(muted) &&
                roomName.IndexOf(muted, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }
        return false;
    }

    private Vector3 PickThunderPosition(string playerFloor)
    {
        // Prefer lights on the player's floor; fall back to any light.
        _floorPool.Clear();
        foreach (FlashSource source in _lights)
            if (source.Floor == playerFloor) _floorPool.Add(source);

        List<FlashSource> pool = _floorPool.Count > 0 ? _floorPool : _lights;
        return pool[Random.Range(0, pool.Count)].Bolt.transform.position;
    }

    private void RestoreLights()
    {
        foreach (FlashSource source in _lights)
        {
            if (source.Bolt == null || source.Bolt.Light == null) continue;
            source.Bolt.Light.intensity = source.PeakIntensity;
            source.Bolt.Light.enabled = false;
        }
    }
}
