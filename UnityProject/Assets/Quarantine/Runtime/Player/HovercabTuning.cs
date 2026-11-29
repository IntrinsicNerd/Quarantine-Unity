using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Hovercab handling, in metres / seconds / degrees. Values only, no game data. Defaults are the retail SKIPIT driving
    /// equations as ported by reference/seabrook-quarantine/Qwebgpu/driving.js (MIT, Matt Seabrook), converted with
    /// 16 engine units per metre (<see cref="QuarantineWorld.EngineUnitsPerMetre"/>) and the 35 Hz tick (driving.js:8).
    /// Engine speed word: velocity v (= speed &gt;&gt; 8) moves (sin·v/35 &gt;&gt; 7)/8 units per tick with a 2048 sine table
    /// (driving.js:437), i.e. 2v units/s = v/8 m/s.
    /// </summary>
    [CreateAssetMenu(menuName = "Quarantine/Hovercab Tuning", fileName = "HovercabTuning")]
    public sealed class HovercabTuning : ScriptableObject
    {
        public const string AssetPath = "Assets/Quarantine/Settings/HovercabTuning.asset";

        [Tooltip("Fixed driving tick (driving.js:8: the DOS frame-rate divisor fixed at 35 Hz).")]
        public float tickRate = 35f;

        [Header("Speed")]
        [Tooltip("Thrust per speed band in m/s². SKIPIT thrust table (18 words, driving.js:380-381, read by dos-assets.js:65): " +
                 "48 64 96 128 112 112 96 96 80 80 64 64 48 32 32 32 16 0 velocity units/s², ÷8 → m/s². The last band is 0, which is the speed cap.")]
        public float[] thrust = { 6, 8, 12, 16, 14, 14, 12, 12, 10, 10, 8, 8, 6, 4, 4, 4, 2, 0 };
        [Tooltip("Width of one thrust band: velocity >> 5 (driving.js:380) = 32 velocity units = 4 m/s.")]
        public float thrustBand = 4f;
        [Tooltip("Brake / reverse deceleration: trunc(-976/35)·64 per tick on the 8.8 speed word (driving.js:385) = 6.75 v/tick = 29.53 m/s².")]
        public float brake = 29.53f;
        [Tooltip("Coast deceleration with no pedal: 256 per tick on the 8.8 word (driving.js:388) = 35 v/s = 4.375 m/s².")]
        public float coast = 4.375f;
        [Tooltip("Reverse speed limit: -100·256 (driving.js:390) = 100 v = 12.5 m/s.")]
        public float reverseMax = 12.5f;

        [Header("Steering")]
        [Tooltip("Steering wheel travel per second toward full lock: trunc(1000/35)=28 per tick of 480 (driving.js:392,396) = 2.04/s.")]
        public float steerRate = 2.04f;
        [Tooltip("Self-centring per second: trunc(1536/35)=43 per tick of 480 (driving.js:392,402) = 3.13/s.")]
        public float centreRate = 3.13f;
        [Tooltip("Yaw per metre travelled at full lock: (v·480/35 >> 6) heading units per tick (driving.js:434), 5760 per turn " +
                 "→ 3.75°/m. Constant turn radius ≈ 15.3 m at any speed.")]
        public float yawDegPerMetre = 3.75f;
        [Tooltip("Gamepad/keyboard steering response exponent (1 = linear). Not in the original (keys were digital).")]
        public float steerCurve = 1f;

        [Header("Hover")]
        [Tooltip("Cab origin (and eye) above the supporting floor: 20 engine units (cab-dimensions.js:2, SKIPIT 0x31AF7) = 1.25 m.")]
        public float rideHeight = 1.25f;
        [Tooltip("A floor under a body corner more than this above the current support is ignored: 20 units (driving.js:302) = 1.25 m.")]
        public float cornerStepLimit = 1.25f;
        [Tooltip("Fall acceleration when the floor drops away: trunc(160·12/35)=54 per tick on a 1/64-unit word (driving.js:344) " +
                 "= 0.84 units/tick² = 64.6 m/s².")]
        public float gravity = 64.6f;
        // Z-key hop (driving.js startHover / followFloor): the original steps it per frame, not per second (DECOMP_LOG "Timing":
        // gravity steps are raw frames), so its airtime depends on the original's frame rate; the height doesn't (8 + 5 + 2 = 15
        // engine units, about 0.94 m). Seabrook runs these at his 35 Hz tick; the port uses the same frame rate as the other raw-frame
        // counts. 12: the original builds its speed and timer tables around 12 frames per second (DS:F9A0 = i·12/fps, DS:F790 =
        // fps·i/12; DECOMP_LOG "Units"), so its per-frame steps were tuned at that rate (Likely; the user found 20 too short).
        [Tooltip("Frames per second the hop's per-frame steps run at (12: the original's reference rate; its real frame rate is unmeasured).")]
        public float hopFrameRate = 12f;


        [Header("Walls")]
        [Tooltip("Head-on impact: velocity = -(v >> 2) (driving.js:467), i.e. bounce back at 25%.")]
        public float bounce = 0.25f;
        [Tooltip("Impacts within this angle of the wall normal are head-on (driving.js:457-464: the 45° impact cone); shallower ones slide.")]
        public float headOnAngle = 45f;
        [Tooltip("Yaw nudge toward the wall while sliding: 80 heading units (driving.js:472) = 5°.")]
        public float slideYaw = 5f;
        [Tooltip("Gap kept between the body and walls (m). Not in the original (its walls are zero-thickness lines).")]
        public float skin = 0.03f;

        [Header("Drift (step 19, Handling = Original)")]
        [Tooltip("Largest angle between the nose and the travel direction: slipLimit 20<<6 yaw-slip units, >>2 = 320 heading units " +
                 "= 20° (driving.js:426-432; there the excess also folds into the travel heading).")]
        public float driftMaxSlip = 20f;
        [Tooltip("How fast the travel direction catches up with the nose, °/s. Our design (driving.js damps its yawSlip at 320/35 " +
                 "per tick but never says what starts a skid).")]
        public float driftGrip = 45f;
        [Tooltip("The same while braking, °/s (our design: the review's 'heavy drift when braking').")]
        public float driftBrakeGrip = 15f;
        [Tooltip("Below this speed the slip folds into the heading at once: velocity <= 10 (driving.js:419-422) = 1.25 m/s.")]
        public float driftMinSpeed = 1.25f;

        [Header("Chase camera (step 19, our design)")]
        public float chaseDistance = 9f;
        public float chaseHeight = 2.5f;

        [Header("Body")]
        [Tooltip("Collision box (width, height, length): 30 × 27 × 78 engine units (cab-dimensions.js:4) = 1.875 × 1.69 × 4.875 m.")]
        public Vector3 bodySize = new Vector3(1.875f, 1.6875f, 4.875f);
        [Tooltip("Height of the box bottom above the floor (m). The original's box reaches the floor; we lift it so ramps and " +
                 "floor seams are left to the hover probes instead of blocking the sweep.")]
        public float bodyClearance = 0.5f;

        [Header("Free-fly camera")]
        public float flySpeed = 20f;
        public float flyFastMultiplier = 5f;
        public float mouseSensitivity = 0.1f;
        public float gamepadLookSpeed = 120f;

        /// <summary>Speed where thrust reaches the table's 0 entry: band 17 × 4 m/s = 68 m/s (544 velocity units).</summary>
        public float TopSpeed
        {
            get
            {
                for (int i = 0; i < thrust.Length; i++) if (thrust[i] <= 0) return i * thrustBand;
                return float.PositiveInfinity;
            }
        }
    }
}
