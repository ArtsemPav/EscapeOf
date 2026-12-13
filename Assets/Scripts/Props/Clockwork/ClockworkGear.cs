using UnityEngine;

namespace EscapeOf.Props
{
    /// <summary>
    /// One rotating member of a clockwork train (wheel, pinion, escape wheel, barrel).
    /// Rotates around its local Z axis. The angle is derived from the escape-arbor drive angle
    /// through the tooth-count ratio of the meshing chain, so adjacent gears stay engaged forever.
    /// Requirements: all gears of one train share the same parent transform, centers of meshing
    /// gears are exactly (pitchRadiusA + pitchRadiusB) apart, and tooth 0 of the mesh points along local +X.
    /// </summary>
    [DisallowMultipleComponent]
    public class ClockworkGear : MonoBehaviour
    {
        private const float FullTurnDegrees = 360f;
        private const float HalfTurnDegrees = 180f;
        private const float HalfToothPhase = 0.5f;
        private const float DriverSpeedRatio = 1f;

        [Tooltip("Number of teeth on this gear.")]
        [SerializeField] private int teethCount = 24;

        [Tooltip("Gear that drives this one. Leave empty for the train driver (escape arbor).")]
        [SerializeField] private ClockworkGear driver;

        [Tooltip("True if this gear sits on the same arbor as the driver (same angular speed) instead of meshing with it.")]
        [SerializeField] private bool coaxialWithDriver;

        [Tooltip("Extra phase offset in degrees, used only for coaxial gears.")]
        [SerializeField] private float coaxialPhaseDegrees;

        private float speedRatio = DriverSpeedRatio;
        private float baseAngleDegrees;
        private bool isInitialized;

        /// <summary>Number of teeth on this gear.</summary>
        public int TeethCount => teethCount;

        /// <summary>Angular speed of this gear relative to the escape arbor (sign = direction).</summary>
        public float SpeedRatio => speedRatio;

        /// <summary>Clears cached ratio and phase so the next <see cref="Initialize"/> recomputes them.</summary>
        public void ResetInitialization()
        {
            isInitialized = false;
        }

        /// <summary>
        /// Computes the speed ratio and the meshing phase relative to the driver chain.
        /// Drivers are initialized recursively, so call order does not matter.
        /// </summary>
        public void Initialize()
        {
            if (isInitialized)
            {
                return;
            }

            if (driver == null || driver == this)
            {
                speedRatio = DriverSpeedRatio;
                baseAngleDegrees = 0f;
                isInitialized = true;
                return;
            }

            driver.Initialize();

            if (coaxialWithDriver)
            {
                speedRatio = driver.speedRatio;
                baseAngleDegrees = driver.baseAngleDegrees + coaxialPhaseDegrees;
            }
            else
            {
                speedRatio = -driver.speedRatio * driver.teethCount / teethCount;
                baseAngleDegrees = CalculateMeshingBaseAngle();
            }

            isInitialized = true;
        }

        /// <summary>Rotates the gear to match the given escape-arbor drive angle (degrees).</summary>
        public void ApplyDriveAngle(float driveAngleDegrees)
        {
            transform.localRotation = Quaternion.Euler(0f, 0f, baseAngleDegrees + speedRatio * driveAngleDegrees);
        }

        /// <summary>
        /// Places a tooth gap of this gear exactly where the driver presents a tooth on the line of centers.
        /// Phase of a gear at the contact direction = fractional tooth index; meshing requires
        /// phaseDriver + phaseThis = 0.5 (mod 1), which stays invariant while both rotate at the tooth ratio.
        /// </summary>
        private float CalculateMeshingBaseAngle()
        {
            Vector3 driverToThis = transform.localPosition - driver.transform.localPosition;
            float contactAngle = Mathf.Atan2(driverToThis.y, driverToThis.x) * Mathf.Rad2Deg;

            float driverPitch = FullTurnDegrees / driver.teethCount;
            float pitch = FullTurnDegrees / teethCount;

            float driverPhase = Mathf.Repeat((contactAngle - driver.baseAngleDegrees) / driverPitch, 1f);
            float phase = Mathf.Repeat(HalfToothPhase - driverPhase, 1f);

            return contactAngle + HalfTurnDegrees - phase * pitch;
        }

        private void OnValidate()
        {
            teethCount = Mathf.Max(1, teethCount);
            isInitialized = false;
        }
    }
}
