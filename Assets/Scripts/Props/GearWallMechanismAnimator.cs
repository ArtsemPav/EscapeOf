using UnityEngine;

namespace EscapeOf.Props
{
    /// <summary>
    /// Animates a wall-mounted train of five meshing gears driving a crank-and-pendulum
    /// linkage. Gear meshes are generated externally (Sculta) with a common module and
    /// tooth counts matching <see cref="GearTeeth"/>, so every pair of adjacent gears
    /// rotates at the exact inverse tooth-count ratio and stays interleaved. The largest
    /// gear carries a crank pin (child "CrankPin"); a connecting rod transmits its motion
    /// to a weighted pendulum arm, which swings as a driven four-bar linkage.
    /// Expected children (mechanism-local, units = cm because the root is scaled by 0.01):
    /// gear_z12..gear_z50 (rotating), gear_z50/CrankPin, PendulumPivot (static),
    /// Pendulum (rotating arm with children Shaft, Bob, Flywheel, Counterweight,
    /// ConnectingRod).
    /// </summary>
    public class GearWallMechanismAnimator : MonoBehaviour
    {
        [Header("Motion")]
        [Tooltip("Rotation speed of the smallest (driver) gear in degrees per second.")]
        [SerializeField] private float driverSpeed = 24f;

        [Header("Pendulum Linkage (cm, mechanism-local)")]
        [Tooltip("Crank pin offset from the big gear center.")]
        [SerializeField] private Vector2 crankPinOffset = new Vector2(5.5f, 0f);
        [Tooltip("Distance from the big gear center to the pendulum pivot (vertical).")]
        [SerializeField] private float pivotRise = 34f;
        [Tooltip("Distance from the pendulum pivot to the flywheel center along the arm.")]
        [SerializeField] private float flywheelOffset = 20f;
        [Tooltip("Half-length of the unit cylinder mesh used for rods (mesh spans -1..1).")]
        [SerializeField] private float rodHalfLength = 1f;

        /// <summary>Tooth counts of the gear train, smallest to largest.</summary>
        private static readonly int[] GearTeeth = { 12, 19, 27, 37, 50 };

        private const string GearChildPrefix = "gear_z";
        private const string CrankPinChildName = "CrankPin";
        private const string PendulumName = "Pendulum";

        private static readonly int BigGearIndex = 4;

        private Transform[] gears;
        private float[] gearPhase;      // initial in-plane rotation that aligns the teeth
        private float[] gearDirection;  // +1 / -1, alternating along the chain
        private Transform pendulum;
        private Transform connectingRod;
        private Vector3 gearCenter;     // big gear center, mechanism-local
        private Vector3 pivotPosition;  // pendulum pivot, mechanism-local
        private float rodRestLength;    // pin-to-flywheel distance at the current arm angle (constant)

        private void Awake()
        {
            int count = GearTeeth.Length;
            gears = new Transform[count];
            gearPhase = new float[count];
            gearDirection = new float[count];

            for (int i = 0; i < count; i++)
            {
                gears[i] = transform.Find(GearChildPrefix + GearTeeth[i]);
                gearDirection[i] = (i % 2 == 0) ? 1f : -1f;
                if (gears[i] != null)
                {
                    gearPhase[i] = gears[i].localRotation.eulerAngles.z;
                    if (i == BigGearIndex) gearCenter = gears[i].localPosition;
                }
            }

            pendulum = transform.Find(PendulumName);
            if (pendulum != null)
            {
                connectingRod = pendulum.Find("ConnectingRod");
                pivotPosition = pendulum.localPosition;
                // Rest pose: crank pin at top of its circle, flywheel center above the pivot:
                // the rod length equals the distance between those two points.
                Vector3 restPin = gearCenter + (Vector3)crankPinOffset;
                Vector3 restFlywheel = pivotPosition + Vector3.up * flywheelOffset;
                rodRestLength = Vector3.Distance(restPin, restFlywheel);
            }
        }

        private void Update()
        {
            float driverAngle = driverSpeed * Time.deltaTime;

            for (int i = 0; i < gears.Length; i++)
            {
                if (gears[i] == null) continue;
                float ratio = (float)GearTeeth[0] / GearTeeth[i];
                gearPhase[i] += gearDirection[i] * driverAngle * ratio;
                gears[i].SetLocalPositionAndRotation(gears[i].localPosition,
                    Quaternion.AngleAxis(gearPhase[i], Vector3.forward));
            }

            if (pendulum != null) UpdatePendulum();
        }

        /// <summary>
        /// Driven four-bar: the crank pin (on the big gear) connects through a rigid rod to
        /// the flywheel center riding on the pendulum arm. The arm angle is solved
        /// analytically each frame from the pin position (two circle intersection branches).
        /// </summary>
        private void UpdatePendulum()
        {
            // Crank pin position in mechanism-local space.
            float pinAngle = gearPhase[BigGearIndex] * Mathf.Deg2Rad;
            Vector2 pin = new Vector2(
                gearCenter.x + crankPinOffset.x * Mathf.Cos(pinAngle) - crankPinOffset.y * Mathf.Sin(pinAngle),
                gearCenter.y + crankPinOffset.x * Mathf.Sin(pinAngle) + crankPinOffset.y * Mathf.Cos(pinAngle));

            // Solve the arm angle: flywheel center sits on the arm at flywheelOffset from
            // the pivot and at rod length from the pin (circle-circle intersection).
            Vector2 rel = pin - (Vector2)pivotPosition;
            float d = rel.magnitude;
            float l = rodRestLength;
            float f = flywheelOffset;
            if (d < 0.0001f) return;
            float disc = (d * d + f * f - l * l) / (2f * d * f);
            if (disc < -1f || disc > 1f) return; // unreachable (should not happen for a valid rig)
            float cosBeta = disc;
            float sinBeta = Mathf.Sqrt(Mathf.Max(0f, 1f - cosBeta * cosBeta));
            Vector2 armDir = (Vector2)(Quaternion.Euler(0f, 0f, 0f) * rel.normalized); // direction pivot -> pin
            // Rotate the pivot->pin direction by +/- beta to get the pivot->flywheel direction.
            Vector2 dir1 = new Vector2(
                armDir.x * cosBeta - armDir.y * sinBeta,
                armDir.x * sinBeta + armDir.y * cosBeta);
            Vector2 dir2 = new Vector2(
                armDir.x * cosBeta + armDir.y * sinBeta,
                -armDir.x * sinBeta + armDir.y * cosBeta);

            Vector2 fly1 = (Vector2)pivotPosition + dir1 * f;
            Vector2 fly2 = (Vector2)pivotPosition + dir2 * f;
            float ang1 = Vector2.SignedAngle(Vector2.up, fly1 - (Vector2)pivotPosition);
            float ang2 = Vector2.SignedAngle(Vector2.up, fly2 - (Vector2)pivotPosition);

            float current = pendulum.localRotation.eulerAngles.z;
            float pick = Mathf.Abs(Mathf.DeltaAngle(current, ang1)) <= Mathf.Abs(Mathf.DeltaAngle(current, ang2)) ? ang1 : ang2;
            pendulum.SetLocalPositionAndRotation(pendulum.localPosition,
                Quaternion.Euler(0f, 0f, pick));

            // Orient the rod between the pin and the flywheel center. The rod lives on the
            // pendulum plane (mechanism z = 1.4), so its in-plane components drive the
            // position/orientation and the local z stays constant.
            if (connectingRod != null)
            {
                Vector2 fly = pick == ang1 ? fly1 : fly2;
                float rodZ = connectingRod.localPosition.z;
                Vector2 delta2 = fly - pin;
                float dist = delta2.magnitude;
                if (dist > 0.0001f)
                {
                    Vector2 mid2 = (pin + fly) / 2f;
                    connectingRod.localPosition = new Vector3(mid2.x, mid2.y, rodZ);
                    Vector3 flatDir = new Vector3(delta2.x, delta2.y, 0f).normalized;
                    connectingRod.localRotation = Quaternion.FromToRotation(Vector3.back, flatDir);
                    Vector3 scale = connectingRod.localScale;
                    scale.z = dist / (2f * rodHalfLength);
                    connectingRod.localScale = scale;
                }
            }
        }
    }
}
