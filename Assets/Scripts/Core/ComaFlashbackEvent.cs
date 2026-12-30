using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// "You are in a coma" horror effect. The player freezes, the image swims, a fading heartbeat
/// takes over the sound; the eyes close, then a gasp brings the player back.
///
/// The heartbeat is one continuous track; the picture pulses at the beat moments listed below.
/// The trigger, the delay and the "already fired" save belong to the HorrorEvent next to it:
/// its On Activated calls Play(). The music is muted here rather than by HorrorEvent, which
/// would silence it from the trigger moment, before its Activation Delay has passed.
///
/// Turn the whole event off with the Event Enabled checkbox.
/// </summary>
public class ComaFlashbackEvent : MonoBehaviour
{
    private const int MaxBeats = 8;
    private const float VolumePriority = 210f; // above HorrorPostProcess (200)
    private const float SecondThumpDelay = 0.35f; // "dub" offset after the "lub", measured in heartBit.aif
    private const float SecondThumpStrength = 0.6f;
    private const float ThumpDecay = 9f;
    private const float OpenCutoffHz = 22000f;
    private const float EyeCloseLead = 0.3f;
    private const float EyeCloseSeconds = 0.55f;
    private const float EyeOpenSeconds = 0.4f;
    private const float WhiteFlashSeconds = 0.6f;
    private const float FlatlineFadeSeconds = 0.05f;
    private const float NeutralizeRollSeconds = 0.4f;
    private const float MusicFadeOutSeconds = 0.6f;
    private const float MusicFadeInSeconds = 3f;

    private static readonly int TimeId = Shader.PropertyToID("_ComaTime");
    private static readonly int IntensityId = Shader.PropertyToID("_ComaIntensity");
    private static readonly int BeatId = Shader.PropertyToID("_ComaBeat");
    private static readonly int SwimId = Shader.PropertyToID("_ComaSwim");
    private static readonly int DoubleVisionId = Shader.PropertyToID("_ComaDoubleVision");
    private static readonly int EyeOpenId = Shader.PropertyToID("_ComaEyeOpen");
    private static readonly int WhiteId = Shader.PropertyToID("_ComaWhite");

    [Header("Main Switch")]
    [Tooltip("Uncheck to remove the event from the game completely. Nothing else needs to change.")]
    [SerializeField] private bool _eventEnabled = true;

    [Tooltip("If the player is busy (puzzle, inventory, note), the event waits until control has been free for this many seconds.")]
    [SerializeField, Min(0f)] private float _delayAfterControlReturns = 0.5f;

    [Header("Timeline (seconds from start)")]
    [Tooltip("Moments of the beats inside the heartbeat track, ascending, up to 7. The picture pulses on them.")]
    [SerializeField] private float[] _beatTimes = { 0.3f, 1.3f, 2.3f, 3.3f, 4.3f };

    [Tooltip("The heart stops: flatline tone, eyes closed.")]
    [SerializeField, Min(0f)] private float _flatlineTime = 4.35f;

    [Tooltip("The gasp at the end of the heartbeat track: flash, eyes open.")]
    [SerializeField, Min(0f)] private float _reviveTime = 4.9f;

    [Tooltip("Control returns to the player.")]
    [SerializeField, Min(0f)] private float _releaseTime = 5.6f;

    [Tooltip("Seconds of fading dizziness and muffled hearing after control has returned.")]
    [SerializeField, Min(0f)] private float _afterglowSeconds = 1.5f;

    [Header("Vision")]
    [SerializeField] private Shader _visionShader;

    [Tooltip("How strongly the image swims.")]
    [SerializeField, Range(0f, 2f)] private float _swim = 1f;

    [Tooltip("How far the doubled image drifts apart (fraction of the screen).")]
    [SerializeField, Range(0f, 0.05f)] private float _doubleVision = 0.018f;

    [Tooltip("White flash on revival. Lower it for photosensitive players.")]
    [SerializeField, Range(0f, 1f)] private float _whiteFlash = 0.75f;

    [Header("Head Motion")]
    [SerializeField, Range(0f, 15f)] private float _swayDegrees = 3.5f;

    [Tooltip("How far the head drops when the heart stops.")]
    [SerializeField, Range(0f, 30f)] private float _collapseDegrees = 12f;

    [Tooltip("How far the camera sinks when the heart stops (metres).")]
    [SerializeField, Range(0f, 0.5f)] private float _collapseDrop = 0.15f;

    [Header("Sound (empty clips are simply skipped)")]
    [Tooltip("Whole heartbeat track, played once from the start of the event. Beat Times and Revive Time must match its beats and gasp.")]
    [SerializeField] private AudioClip _heartbeatClip;
    [SerializeField] private AudioClip _monitorBeepClip;
    [SerializeField] private AudioClip _flatlineClip;
    [Tooltip("Ventilator breathing and drone under the whole event.")]
    [SerializeField] private AudioClip _droneClip;
    [SerializeField] private AudioClip _reviveClip;
    [SerializeField, Range(0f, 1f)] private float _heartbeatVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float _monitorVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] private float _flatlineVolume = 0.3f;
    [SerializeField, Range(0f, 1f)] private float _droneVolume = 0.5f;
    [SerializeField, Range(0f, 1f)] private float _reviveVolume = 0.7f;

    [Tooltip("Low-pass cutoff of the game world at full strength (Hz). Lower = more muffled.")]
    [SerializeField, Range(100f, 5000f)] private float _muffledCutoffHz = 450f;

    private readonly float[] _scheduledBeats = new float[MaxBeats];
    private int _beatCount;

    private FPSController _player;
    private Material _material;
    private ComaVisionPass _pass;
    private VolumeProfile _profile;
    private Volume _volume;
    private AudioSource _oneShotSource;
    private AudioSource _flatlineSource;
    private AudioSource _droneSource;
    private AudioLowPassFilter _worldFilter;
    private Coroutine _routine;
    private Quaternion _startRotation;
    private Quaternion _neutralRotation;
    private bool _holdsControl;
    private bool _holdsMusic;

    /// <summary>True while the event is waiting to start or playing.</summary>
    public bool IsPlaying => _routine != null;

    private void OnDisable()
    {
        if (_routine != null)
            StopCoroutine(_routine);
        Finish();
    }

    /// <summary>
    /// Starts the event as soon as the player is free. Ignored while it is already
    /// running or when the event is switched off. Wired to HorrorEvent.On Activated.
    /// </summary>
    [ContextMenu("Play Now (Play Mode)")]
    public void Play()
    {
        if (!Application.isPlaying || !_eventEnabled || !isActiveAndEnabled || _routine != null)
            return;

        // The clip is not preloaded with the scene; load it before the picture starts to keep them in sync
        if (_heartbeatClip != null)
            _heartbeatClip.LoadAudioData();

        _routine = StartCoroutine(EventRoutine());
    }

    // ── Sequence ──────────────────────────────────────────────────────────────

    private IEnumerator EventRoutine()
    {
        float calmSeconds = 0f;
        while (calmSeconds < _delayAfterControlReturns || !IsPlayerFree())
        {
            calmSeconds = IsPlayerFree() ? calmSeconds + Time.deltaTime : 0f;
            yield return null;
        }

        if (!TryBegin())
        {
            Finish();
            yield break;
        }

        int nextBeat = 0;
        float time = 0f;
        float end = _releaseTime + _afterglowSeconds;
        while (time < end)
        {
            while (nextBeat < _beatCount && time >= _scheduledBeats[nextBeat])
            {
                PlayBeat(isRevival: nextBeat == _beatCount - 1);
                nextBeat++;
            }

            if (_holdsControl)
            {
                if (time < _releaseTime)
                    ApplyHeadMotion(time);
                else
                    ReleaseControl();
            }

            ApplyPicture(time);
            ApplySound(time);
            yield return null;
            time += Time.deltaTime;
        }

        Finish();
    }

    private bool IsPlayerFree()
    {
        if (Time.timeScale <= 0f || PuzzleModeController.BlendInputLocked || PuzzleSolvedCinematic.IsAnyCinematicPlaying)
            return false;
        if (UIManager.Instance == null || UIManager.Instance.IsAnyPanelOpen)
            return false;

        FPSController player = UIManager.Instance.PlayerController;
        return player != null && !player.CameraWorldOverrideActive
            && InputManager.Instance != null && InputManager.Instance.IsPlayerInputEnabled;
    }

    private bool TryBegin()
    {
        Camera gameCamera = Camera.main;
        if (gameCamera == null || _visionShader == null)
        {
            Debug.LogWarning($"[{nameof(ComaFlashbackEvent)}] Main camera or vision shader is missing — event skipped.", this);
            return false;
        }

        CollectBeats();
        CreatePicture(gameCamera);
        CreateSound();
        TakeControl();

        _holdsMusic = true;
        MusicDirector.MuteForEvent(MusicFadeOutSeconds, nameof(ComaFlashbackEvent));
        return true;
    }

    /// <summary>Beats before the flatline, plus the revival hit as the last one.</summary>
    private void CollectBeats()
    {
        _beatCount = 0;
        foreach (float beat in _beatTimes)
            if (beat < _flatlineTime && _beatCount < MaxBeats - 1)
                _scheduledBeats[_beatCount++] = beat;
        _scheduledBeats[_beatCount++] = _reviveTime;
    }

    // ── Player control ────────────────────────────────────────────────────────

    private void TakeControl()
    {
        _player = UIManager.Instance.PlayerController;
        _holdsControl = true;

        // A modal state blocks movement, look, interaction, inventory, journal and the pause menu at once
        UIManager.Instance.PushModalState();
        InteractionUI.Instance?.SetVisible(false);

        _player.SetCinematicControl(true);
        _startRotation = _player.CameraTransform.localRotation;
        _neutralRotation = Quaternion.Euler(_startRotation.eulerAngles.x, 0f, 0f);
    }

    private void ReleaseControl()
    {
        if (!_holdsControl) return;
        _holdsControl = false;

        if (_player != null)
        {
            _player.CameraTransform.localRotation = _neutralRotation;
            _player.SetCinematicControl(false);
        }

        if (UIManager.Instance != null)
        {
            UIManager.Instance.PopModalState();
            if (!UIManager.Instance.IsAnyPanelOpen)
                InteractionUI.Instance?.SetVisible(true);
        }
    }

    private void ApplyHeadMotion(float time)
    {
        float recovery = 1f - Smooth(_reviveTime, _releaseTime, time);
        float sway = _swayDegrees * Smooth(0f, 1f, time) * recovery;
        float collapse = Smooth(_flatlineTime - EyeCloseLead, _flatlineTime + EyeCloseSeconds, time) * recovery;
        float beat = BeatPulse(time);

        Quaternion offset = Quaternion.Euler(
            Mathf.Sin(time * 1.7f) * sway * 0.5f + beat * sway * 0.25f + collapse * _collapseDegrees,
            Mathf.Sin(time * 1.1f) * sway * 0.6f,
            Mathf.Sin(time * 1.4f) * sway + collapse * _collapseDegrees * 0.6f);

        Transform cameraTransform = _player.CameraTransform;
        Quaternion baseRotation = Quaternion.Slerp(_startRotation, _neutralRotation, time / NeutralizeRollSeconds);
        cameraTransform.localRotation = baseRotation * offset;

        // FPSController rewrites the local position every Update, so this never accumulates
        cameraTransform.localPosition += Vector3.down * (collapse * _collapseDrop);
    }

    // ── Picture ───────────────────────────────────────────────────────────────

    private void CreatePicture(Camera gameCamera)
    {
        _material = CoreUtils.CreateEngineMaterial(_visionShader);
        _material.SetFloat(SwimId, _swim);
        _material.SetFloat(DoubleVisionId, _doubleVision);
        ApplyMaterial(0f, 0f);
        _pass = new ComaVisionPass(_material, gameCamera);

        _profile = ScriptableObject.CreateInstance<VolumeProfile>();

        DepthOfField blur = _profile.Add<DepthOfField>();
        blur.mode.Override(DepthOfFieldMode.Gaussian);
        blur.gaussianStart.Override(0f);
        blur.gaussianEnd.Override(3f);
        blur.gaussianMaxRadius.Override(1.5f);

        Vignette vignette = _profile.Add<Vignette>();
        vignette.color.Override(Color.black);
        vignette.intensity.Override(0.55f);
        vignette.smoothness.Override(0.6f);

        ChromaticAberration aberration = _profile.Add<ChromaticAberration>();
        aberration.intensity.Override(1f);

        ColorAdjustments grading = _profile.Add<ColorAdjustments>();
        grading.saturation.Override(-65f);
        grading.contrast.Override(15f);
        grading.postExposure.Override(-0.35f);

        FilmGrain grain = _profile.Add<FilmGrain>();
        grain.type.Override(FilmGrainLookup.Thin2);
        grain.intensity.Override(0.5f);

        if (_volume == null)
        {
            var volumeObject = new GameObject("ComaVolume");
            volumeObject.transform.SetParent(transform, false);
            _volume = volumeObject.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = VolumePriority;
        }
        _volume.sharedProfile = _profile;
        _volume.weight = 0f;
        _volume.enabled = true;
    }

    private void ApplyPicture(float time)
    {
        float intensity = Intensity(time);
        float beat = BeatPulse(time);
        ApplyMaterial(time, intensity);
        _volume.weight = Mathf.Clamp01(intensity * (0.8f + 0.2f * beat));
    }

    private void ApplyMaterial(float time, float intensity)
    {
        float beat = BeatPulse(time);
        float closing = Smooth(_flatlineTime - EyeCloseLead, _flatlineTime - EyeCloseLead + EyeCloseSeconds, time);
        float opening = Smooth(_reviveTime, _reviveTime + EyeOpenSeconds, time);
        float eyeOpen = Mathf.Max(1f - closing, opening);

        // Heavy lids: every beat squeezes them a little while the attack grows
        eyeOpen *= 1f - 0.3f * intensity * beat;

        float sinceRevival = time - _reviveTime;
        float white = sinceRevival < 0f ? 0f : 1f - Smooth(0f, WhiteFlashSeconds, sinceRevival);

        _material.SetFloat(TimeId, time);
        _material.SetFloat(IntensityId, intensity);
        _material.SetFloat(BeatId, beat);
        _material.SetFloat(EyeOpenId, eyeOpen);
        _material.SetFloat(WhiteId, white * _whiteFlash);
    }

    // ── Sound ─────────────────────────────────────────────────────────────────

    private void CreateSound()
    {
        if (_oneShotSource == null)
        {
            _oneShotSource = CreateSource("OneShots", null, false);
            _flatlineSource = CreateSource("Flatline", _flatlineClip, true);
            _droneSource = CreateSource("Drone", _droneClip, false);
        }

        AudioListener listener = FindFirstObjectByType<AudioListener>();
        if (listener != null)
        {
            _worldFilter = listener.gameObject.AddComponent<AudioLowPassFilter>();
            _worldFilter.cutoffFrequency = OpenCutoffHz;
        }

        _droneSource.volume = 0f;
        if (_droneClip != null)
            _droneSource.Play();

        PlayClip(_heartbeatClip, _heartbeatVolume * SystemSettings.SfxVolume);
    }

    /// <summary>
    /// These sources stay outside the mixer on purpose: only unrouted sources can bypass the
    /// listener low-pass that muffles the world. The SFX volume setting is applied by hand.
    /// </summary>
    private AudioSource CreateSource(string sourceName, AudioClip clip, bool loop)
    {
        var sourceObject = new GameObject($"Coma{sourceName}");
        sourceObject.transform.SetParent(transform, false);
        AudioSource source = sourceObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.clip = clip;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.bypassListenerEffects = true;
        source.bypassReverbZones = true;
        source.priority = 0;
        return source;
    }

    private void PlayBeat(bool isRevival)
    {
        float master = SystemSettings.SfxVolume;
        PlayClip(_monitorBeepClip, _monitorVolume * master);
        if (isRevival)
            PlayClip(_reviveClip, _reviveVolume * master);
    }

    private void PlayClip(AudioClip clip, float volume)
    {
        if (clip != null)
            _oneShotSource.PlayOneShot(clip, volume);
    }

    private void ApplySound(float time)
    {
        float master = SystemSettings.SfxVolume;
        float intensity = Intensity(time);

        bool flatlining = _flatlineClip != null && time >= _flatlineTime && time < _reviveTime;
        if (flatlining && !_flatlineSource.isPlaying)
            _flatlineSource.Play();
        else if (!flatlining && _flatlineSource.isPlaying)
            _flatlineSource.Stop();
        _flatlineSource.volume = _flatlineVolume * master
            * Mathf.Clamp01((time - _flatlineTime) / FlatlineFadeSeconds)
            * Mathf.Clamp01((_reviveTime - time) / FlatlineFadeSeconds);

        _droneSource.volume = _droneVolume * intensity * master;

        // Exponential sweep: the ear hears frequency logarithmically
        if (_worldFilter != null)
            _worldFilter.cutoffFrequency = OpenCutoffHz * Mathf.Pow(_muffledCutoffHz / OpenCutoffHz, intensity);
    }

    // ── Curves ────────────────────────────────────────────────────────────────

    /// <summary>Overall strength: quick onset, full at the flatline, a residue after the release.</summary>
    private float Intensity(float time)
    {
        const float OnsetLevel = 0.6f;
        const float ResidueLevel = 0.25f;

        if (time < _reviveTime)
            return OnsetLevel * Smooth(0f, 0.9f, time) + (1f - OnsetLevel) * Smooth(0.9f, _flatlineTime, time);
        if (time < _releaseTime)
            return Mathf.Lerp(1f, ResidueLevel, Smooth(_reviveTime, _releaseTime, time));
        return ResidueLevel * (1f - Smooth(_releaseTime, _releaseTime + _afterglowSeconds, time));
    }

    /// <summary>Lub-dub pulse 0..1 of the beats that have already sounded.</summary>
    private float BeatPulse(float time)
    {
        float pulse = 0f;
        for (int i = 0; i < _beatCount; i++)
        {
            float since = time - _scheduledBeats[i];
            if (since >= 0f)
                pulse = Mathf.Max(pulse, Mathf.Exp(-since * ThumpDecay));
            if (since >= SecondThumpDelay)
                pulse = Mathf.Max(pulse, SecondThumpStrength * Mathf.Exp(-(since - SecondThumpDelay) * ThumpDecay));
        }
        return pulse;
    }

    private static float Smooth(float from, float to, float value)
        => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, value));

    // ── Cleanup ───────────────────────────────────────────────────────────────

    /// <summary>Returns everything the event has taken. Safe to call at any moment, more than once.</summary>
    private void Finish()
    {
        _routine = null;
        ReleaseControl();

        if (_holdsMusic)
        {
            _holdsMusic = false;
            MusicDirector.RestoreAfterEvent(MusicFadeInSeconds);
        }

        _pass?.Dispose();
        _pass = null;
        CoreUtils.Destroy(_material);
        _material = null;

        if (_volume != null)
        {
            _volume.enabled = false;
            _volume.sharedProfile = null;
        }
        if (_profile != null)
        {
            foreach (VolumeComponent component in _profile.components)
                CoreUtils.Destroy(component);
            CoreUtils.Destroy(_profile);
            _profile = null;
        }

        if (_worldFilter != null)
            Destroy(_worldFilter);
        _worldFilter = null;

        if (_oneShotSource != null) _oneShotSource.Stop();
        if (_flatlineSource != null) _flatlineSource.Stop();
        if (_droneSource != null) _droneSource.Stop();
    }
}
