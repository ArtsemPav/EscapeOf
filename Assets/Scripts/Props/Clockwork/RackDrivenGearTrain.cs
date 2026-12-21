using UnityEngine;

namespace EscapeOf.Props
{
    /// <summary>
    /// Drives a <see cref="ClockworkGear"/> train from the linear motion of a sliding object
    /// (rack and pinion). The rack is attached to the sliding object, the driver pinion (the gear
    /// without a driver) is fixed on this transform. The drive angle is derived purely from the
    /// slider displacement, so the gears follow any motion source — animation, coroutine or an
    /// instant snap on save restore — and the teeth always stay engaged.
    /// Requirements: all gears are children of this transform, the slider moves along this
    /// transform's local X axis, and gear meshes rotate around their local Z axis.
    /// </summary>
    [DisallowMultipleComponent]
    public class RackDrivenGearTrain : MonoBehaviour
    {
        private const float FullTurnDegrees = 360f;
        private const float MinimumPitchRadius = 0.0001f;
        private const float AngleChangeEpsilon = 0.0001f;
        private const int SingleToothStep = 1;

        [Header("Drive")]
        [Tooltip("Object carrying the rack (e.g. the clock). Its displacement along local X of this transform drives the train.")]
        [SerializeField] private Transform slidingObject;

        [Tooltip("All gears of the train (any order). The gear without a driver is the pinion that meshes with the rack.")]
        [SerializeField] private ClockworkGear[] gears;

        [Tooltip("Pitch radius of the driver pinion in this transform's local units.")]
        [SerializeField, Min(MinimumPitchRadius)] private float pinionPitchRadius = 0.084f;

        [Tooltip("+1 when the pinion sits above the rack, -1 when it sits below the rack.")]
        [SerializeField] private float directionSign = 1f;

        [Header("Tooth Click Audio")]
        [Tooltip("Optional one-shot played every time the pinion advances by one tooth.")]
        [SerializeField] private AudioClip toothClickClip;

        [SerializeField, Range(0f, 1f)] private float toothClickVolume = 0.35f;
        [SerializeField, Min(0f)] private float toothClickMinDistance = 1f;
        [SerializeField, Min(0f)] private float toothClickMaxDistance = 12f;

        [Header("Grind Loop Audio")]
        [Tooltip("Optional seamless loop (metal scrape) played while the train turns. Volume and pitch follow the drive speed.")]
        [SerializeField] private AudioClip grindLoopClip;

        [Tooltip("Loop volume at or above the full-volume drive speed.")]
        [SerializeField, Range(0f, 1f)] private float grindLoopVolume = 0.45f;

        [Tooltip("Pinion angular speed (deg/s) at which the loop reaches full volume and pitch.")]
        [SerializeField, Min(MinimumPitchRadius)] private float grindFullVolumeDriveSpeed = 40f;

        [Tooltip("Pitch at the slowest audible speed (x) and at full speed (y).")]
        [SerializeField] private Vector2 grindPitchRange = new Vector2(0.8f, 1f);

        [Tooltip("Seconds to fade the loop in when the train starts moving.")]
        [SerializeField, Min(0f)] private float grindFadeInTime = 0.15f;

        [Tooltip("Seconds to fade the loop out after the train stops.")]
        [SerializeField, Min(0f)] private float grindFadeOutTime = 0.35f;

        [SerializeField, Min(0f)] private float grindMinDistance = 1f;
        [SerializeField, Min(0f)] private float grindMaxDistance = 12f;

        private const float SilentVolume = 0.0001f;
        private const float InstantFadeRate = float.MaxValue;

        private Vector3 restLocalPosition;
        private float lastDriveAngleDegrees;
        private int lastToothIndex;
        private ClockworkGear pinion;
        private bool isInitialized;
        private AudioSource grindSource;
        private float grindCurrentVolume;

        /// <summary>Current drive angle of the pinion in degrees (0 at the rest position).</summary>
        public float DriveAngleDegrees => lastDriveAngleDegrees;

        /// <summary>
        /// Records the current slider position as the rest pose (drive angle 0) and re-poses the gears.
        /// Called automatically on Awake; call again only if the slider is repositioned at rest.
        /// </summary>
        public void CaptureRestPose()
        {
            if (slidingObject == null)
            {
                Debug.LogWarning($"[{nameof(RackDrivenGearTrain)}] Sliding object is not assigned on {name}.", this);
                return;
            }

            restLocalPosition = transform.InverseTransformPoint(slidingObject.position);
            InitializeGears();
            lastDriveAngleDegrees = 0f;
            lastToothIndex = 0;
            ApplyDriveAngle(0f);
            isInitialized = true;
        }

        private void Awake()
        {
            // Awake runs before ClockPuzzleController.Start, which may snap the clock to its solved pose.
            CaptureRestPose();
        }

        private void LateUpdate()
        {
            if (!isInitialized)
            {
                return;
            }

            float driveAngleDegrees = CalculateDriveAngle();
            float angleDelta = Mathf.Abs(driveAngleDegrees - lastDriveAngleDegrees);
            float driveSpeed = 0f;

            if (angleDelta >= AngleChangeEpsilon)
            {
                ApplyDriveAngle(driveAngleDegrees);
                bool isTeleport = UpdateToothClick(driveAngleDegrees);
                lastDriveAngleDegrees = driveAngleDegrees;

                // A teleport (save restore) is not real motion — keep the grind silent.
                if (!isTeleport && Time.deltaTime > 0f)
                {
                    driveSpeed = angleDelta / Time.deltaTime;
                }
            }

            UpdateGrindLoop(driveSpeed);
        }

        private void OnDisable()
        {
            grindCurrentVolume = 0f;
            if (grindSource != null)
            {
                grindSource.Stop();
            }
        }

        private void UpdateGrindLoop(float driveSpeed)
        {
            if (grindLoopClip == null)
            {
                return;
            }

            float speedRatio = Mathf.Clamp01(driveSpeed / grindFullVolumeDriveSpeed);
            float targetVolume = grindLoopVolume * speedRatio;
            bool isFadingIn = targetVolume > grindCurrentVolume;
            float fadeTime = isFadingIn ? grindFadeInTime : grindFadeOutTime;
            float fadeRate = fadeTime > 0f ? grindLoopVolume / fadeTime : InstantFadeRate;
            grindCurrentVolume = Mathf.MoveTowards(grindCurrentVolume, targetVolume, fadeRate * Time.deltaTime);

            if (grindCurrentVolume <= SilentVolume)
            {
                grindCurrentVolume = 0f;
                if (grindSource != null && grindSource.isPlaying)
                {
                    grindSource.Stop();
                }

                return;
            }

            AudioSource source = GetOrCreateGrindSource();
            if (source == null)
            {
                return;
            }

            if (!source.isPlaying)
            {
                // Random start point so repeated runs never sound identical.
                source.time = Random.Range(0f, grindLoopClip.length);
                source.Play();
            }

            source.volume = grindCurrentVolume;
            if (speedRatio > 0f)
            {
                source.pitch = Mathf.Lerp(grindPitchRange.x, grindPitchRange.y, speedRatio);
            }
        }

        private AudioSource GetOrCreateGrindSource()
        {
            if (grindSource != null)
            {
                return grindSource;
            }

            Transform anchor = pinion != null ? pinion.transform : transform;
            var sourceObject = new GameObject("GrindLoop_SFX");
            sourceObject.transform.SetParent(anchor, false);

            grindSource = sourceObject.AddComponent<AudioSource>();
            grindSource.clip = grindLoopClip;
            grindSource.loop = true;
            grindSource.playOnAwake = false;
            grindSource.spatialBlend = 1f;
            grindSource.rolloffMode = AudioRolloffMode.Linear;
            grindSource.minDistance = grindMinDistance;
            grindSource.maxDistance = grindMaxDistance;
            grindSource.volume = 0f;

            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.RouteSourceToSfxGroup(grindSource);
            }

            return grindSource;
        }

        private float CalculateDriveAngle()
        {
            Vector3 currentLocalPosition = transform.InverseTransformPoint(slidingObject.position);
            float displacement = currentLocalPosition.x - restLocalPosition.x;
            return Mathf.Sign(directionSign) * displacement / pinionPitchRadius * Mathf.Rad2Deg;
        }

        private void InitializeGears()
        {
            pinion = null;
            if (gears == null)
            {
                return;
            }

            foreach (ClockworkGear gear in gears)
            {
                if (gear != null)
                {
                    gear.ResetInitialization();
                }
            }

            foreach (ClockworkGear gear in gears)
            {
                if (gear == null)
                {
                    continue;
                }

                gear.Initialize();
                if (pinion == null && Mathf.Approximately(gear.SpeedRatio, 1f))
                {
                    pinion = gear;
                }
            }
        }

        private void ApplyDriveAngle(float driveAngleDegrees)
        {
            if (gears == null)
            {
                return;
            }

            foreach (ClockworkGear gear in gears)
            {
                if (gear != null)
                {
                    gear.ApplyDriveAngle(driveAngleDegrees);
                }
            }
        }

        /// <returns>True when the pinion jumped several teeth in one frame (a teleport, e.g. save restore).</returns>
        private bool UpdateToothClick(float driveAngleDegrees)
        {
            if (pinion == null)
            {
                return false;
            }

            float toothAngle = FullTurnDegrees / Mathf.Max(1, pinion.TeethCount);
            int toothIndex = Mathf.FloorToInt(driveAngleDegrees / toothAngle);
            int toothDelta = Mathf.Abs(toothIndex - lastToothIndex);
            lastToothIndex = toothIndex;

            bool isTeleport = toothDelta > SingleToothStep;

            // A jump of several teeth in one frame is a teleport (save restore) — stay silent.
            if (toothDelta != SingleToothStep || toothClickClip == null || AudioManager.Instance == null)
            {
                return isTeleport;
            }

            AudioManager.Instance.Play3DOneShot(
                toothClickClip, pinion.transform.position, toothClickVolume, toothClickMinDistance, toothClickMaxDistance);
            return false;
        }
    }
}
