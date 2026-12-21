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

        private Vector3 restLocalPosition;
        private float lastDriveAngleDegrees;
        private int lastToothIndex;
        private ClockworkGear pinion;
        private bool isInitialized;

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
            if (Mathf.Abs(driveAngleDegrees - lastDriveAngleDegrees) < AngleChangeEpsilon)
            {
                return;
            }

            ApplyDriveAngle(driveAngleDegrees);
            UpdateToothClick(driveAngleDegrees);
            lastDriveAngleDegrees = driveAngleDegrees;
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

        private void UpdateToothClick(float driveAngleDegrees)
        {
            if (pinion == null)
            {
                return;
            }

            float toothAngle = FullTurnDegrees / Mathf.Max(1, pinion.TeethCount);
            int toothIndex = Mathf.FloorToInt(driveAngleDegrees / toothAngle);
            int toothDelta = Mathf.Abs(toothIndex - lastToothIndex);
            lastToothIndex = toothIndex;

            // A jump of several teeth in one frame is a teleport (save restore) — stay silent.
            if (toothDelta != SingleToothStep || toothClickClip == null || AudioManager.Instance == null)
            {
                return;
            }

            AudioManager.Instance.Play3DOneShot(
                toothClickClip, pinion.transform.position, toothClickVolume, toothClickMinDistance, toothClickMaxDistance);
        }
    }
}
