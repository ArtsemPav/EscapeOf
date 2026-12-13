using UnityEngine;

namespace EscapeOf.Props
{
    /// <summary>
    /// Drives a wall clockwork: a free-swinging pendulum rocks the anchor, and at the end of every
    /// half swing the anchor releases the escape wheel by one step (a "tick"). Each step is passed
    /// through the gear train by <see cref="ClockworkGear"/> ratios, so every wheel advances in sync
    /// with a small recoil, like a real anchor escapement. The mechanism can spin up / wind down
    /// via <see cref="StartMechanism"/> and <see cref="StopMechanism"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClockworkMechanism : MonoBehaviour
    {
        private const float GravityAcceleration = 9.81f;
        private const float TwoPi = Mathf.PI * 2f;
        private const float HalfPi = Mathf.PI * 0.5f;
        private const float FullTurnDegrees = 360f;
        private const float MinimumRunLevelForTick = 0.25f;
        private const float MinimumDuration = 0.01f;
        private const int HalfCyclesPerPeriod = 2;

        [Header("Gear Train")]
        [Tooltip("All gears of the train (any order). Ratios and meshing phases are computed on Awake.")]
        [SerializeField] private ClockworkGear[] gears;

        [Tooltip("Tooth count of the escape wheel (the train driver).")]
        [SerializeField] private int escapeWheelTeeth = 15;

        [Tooltip("Escape wheel teeth released per tick. 0.5 is a real escapement, 1 looks livelier.")]
        [SerializeField] private float escapeTeethPerTick = 1f;

        [Tooltip("Rotation direction of the escape wheel: -1 clockwise, +1 counter-clockwise (local Z).")]
        [SerializeField] private float escapeDirection = -1f;

        [Header("Pendulum & Anchor")]
        [SerializeField] private Transform pendulum;
        [SerializeField] private Transform anchor;

        [Tooltip("Pendulum length in meters (pivot to bob center). Defines the swing period.")]
        [SerializeField] private float pendulumLength = 2.077f;

        [Tooltip("Swing amplitude in degrees at full run level.")]
        [SerializeField] private float swingAmplitudeDegrees = 6f;

        [Tooltip("Anchor rocking relative to the pendulum swing.")]
        [SerializeField] private float anchorSwingScale = 1f;

        [Header("Tick")]
        [Tooltip("Duration of one escape step animation in seconds.")]
        [SerializeField] private float tickDuration = 0.14f;

        [Tooltip("Overshoot of the step (recoil). 0 = none.")]
        [SerializeField] private float tickOvershoot = 1.7f;

        [Tooltip("How early before the swing extreme the tick fires, as a fraction of a half swing.")]
        [SerializeField, Range(0f, 0.5f)] private float tickLeadFraction = 0.08f;

        [Header("Start-up")]
        [SerializeField] private bool runOnStart = true;

        [Tooltip("Seconds from rest to full swing.")]
        [SerializeField] private float startUpDuration = 4f;

        [Tooltip("Seconds from full swing to rest.")]
        [SerializeField] private float windDownDuration = 3f;

        [Header("Audio")]
        [SerializeField] private AudioSource tickAudioSource;
        [SerializeField] private AudioClip tickClip;
        [SerializeField, Range(0f, 1f)] private float tickVolume = 0.6f;
        [SerializeField] private Vector2 tickPitchRange = new Vector2(0.93f, 1.05f);

        private float pendulumPhaseRadians;
        private int lastHalfCycleIndex;
        private float runLevel;
        private float targetRunLevel;

        private float driveAngleDegrees;
        private float tickStartAngleDegrees;
        private float tickTargetAngleDegrees;
        private float tickElapsed;
        private bool isTickAnimating;

        /// <summary>True while the mechanism is running or spinning up.</summary>
        public bool IsRunning => targetRunLevel > 0f;

        /// <summary>Starts the mechanism: the pendulum swings up and the train begins ticking.</summary>
        public void StartMechanism()
        {
            targetRunLevel = 1f;
        }

        /// <summary>Winds the mechanism down to rest.</summary>
        public void StopMechanism()
        {
            targetRunLevel = 0f;
        }

        /// <summary>Recomputes gear ratios/phases and poses every gear at the current drive angle.</summary>
        [ContextMenu("Align Gear Phases")]
        public void AlignGearPhases()
        {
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
                if (gear != null)
                {
                    gear.Initialize();
                }
            }

            ApplyGearPose();
        }

        private void Awake()
        {
            AlignGearPhases();
            lastHalfCycleIndex = CalculateHalfCycleIndex();
            ApplyPendulumPose(0f);
        }

        private void Start()
        {
            if (runOnStart)
            {
                StartMechanism();
            }
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            UpdateRunLevel(deltaTime);

            if (runLevel <= 0f && !isTickAnimating)
            {
                return;
            }

            UpdatePendulum(deltaTime);
            UpdateTickAnimation(deltaTime);
            ApplyGearPose();
        }

        private void UpdateRunLevel(float deltaTime)
        {
            float duration = targetRunLevel > runLevel ? startUpDuration : windDownDuration;
            runLevel = Mathf.MoveTowards(runLevel, targetRunLevel, deltaTime / Mathf.Max(MinimumDuration, duration));
        }

        private void UpdatePendulum(float deltaTime)
        {
            float period = TwoPi * Mathf.Sqrt(Mathf.Max(MinimumDuration, pendulumLength) / GravityAcceleration);
            pendulumPhaseRadians += TwoPi / period * deltaTime;

            if (pendulumPhaseRadians > TwoPi)
            {
                pendulumPhaseRadians -= TwoPi;
                lastHalfCycleIndex -= HalfCyclesPerPeriod;
            }

            float easedRunLevel = Mathf.SmoothStep(0f, 1f, runLevel);
            float swingDegrees = swingAmplitudeDegrees * easedRunLevel * Mathf.Sin(pendulumPhaseRadians);
            ApplyPendulumPose(swingDegrees);

            int halfCycleIndex = CalculateHalfCycleIndex();
            if (halfCycleIndex != lastHalfCycleIndex)
            {
                lastHalfCycleIndex = halfCycleIndex;
                if (runLevel >= MinimumRunLevelForTick)
                {
                    TriggerTick();
                }
            }
        }

        /// <summary>Half-swing counter that increments slightly before each swing extreme.</summary>
        private int CalculateHalfCycleIndex()
        {
            float leadRadians = tickLeadFraction * Mathf.PI;
            return Mathf.FloorToInt((pendulumPhaseRadians + leadRadians - HalfPi) / Mathf.PI);
        }

        private void ApplyPendulumPose(float swingDegrees)
        {
            if (pendulum != null)
            {
                pendulum.localRotation = Quaternion.Euler(0f, 0f, swingDegrees);
            }

            if (anchor != null)
            {
                anchor.localRotation = Quaternion.Euler(0f, 0f, swingDegrees * anchorSwingScale);
            }
        }

        private void TriggerTick()
        {
            if (isTickAnimating)
            {
                driveAngleDegrees = tickTargetAngleDegrees;
            }

            float stepDegrees = FullTurnDegrees / Mathf.Max(1, escapeWheelTeeth) * escapeTeethPerTick;
            tickStartAngleDegrees = driveAngleDegrees;
            tickTargetAngleDegrees = driveAngleDegrees + Mathf.Sign(escapeDirection) * stepDegrees;
            tickElapsed = 0f;
            isTickAnimating = true;

            PlayTickSound();
        }

        private void UpdateTickAnimation(float deltaTime)
        {
            if (!isTickAnimating)
            {
                return;
            }

            tickElapsed += deltaTime;
            float progress = Mathf.Clamp01(tickElapsed / Mathf.Max(MinimumDuration, tickDuration));
            driveAngleDegrees = Mathf.LerpUnclamped(tickStartAngleDegrees, tickTargetAngleDegrees, EaseOutBack(progress));

            if (progress >= 1f)
            {
                driveAngleDegrees = tickTargetAngleDegrees;
                isTickAnimating = false;
            }
        }

        private float EaseOutBack(float progress)
        {
            float overshoot = tickOvershoot;
            float overshootPlusOne = overshoot + 1f;
            float shifted = progress - 1f;
            return 1f + overshootPlusOne * shifted * shifted * shifted + overshoot * shifted * shifted;
        }

        private void ApplyGearPose()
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

        private void PlayTickSound()
        {
            if (tickAudioSource == null || tickClip == null)
            {
                return;
            }

            tickAudioSource.pitch = Random.Range(tickPitchRange.x, tickPitchRange.y);
            tickAudioSource.PlayOneShot(tickClip, tickVolume * runLevel);
        }
    }
}
