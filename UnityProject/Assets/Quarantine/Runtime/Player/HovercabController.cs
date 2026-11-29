using UnityEngine;

namespace Quarantine
{
    /// <summary>One driving tick's input. throttle: +1 thrust, -1 brake/reverse. steer: +1 right.</summary>
    public struct HovercabInput
    {
        public float throttle, steer;
        public bool hop;
        public bool direct; // step 30: an analog wheel sets the steering straight, skipping the key ramp
    }

    /// <summary>
    /// Kinematic hovercab: the retail SKIPIT equations (via Seabrook's driving.js, see <see cref="HovercabTuning"/>) on a fixed
    /// 35 Hz tick, with Unity physics queries in place of the original's BLK wall lines and support floors.
    /// Kinematic, not a Rigidbody: the original is a kinematic integrator (speed word, heading, snap-to-floor), so a
    /// force-driven body would only fight it; queries also run without Physics.Simulate, so the drive test calls the
    /// exact same <see cref="Tick"/> as play mode.
    /// Hover: rays down from the cab origin at the centre and 4 body corners; the highest floor (corners limited to
    /// <see cref="HovercabTuning.cornerStepLimit"/> above the current support) + ride height is the support; above it the
    /// cab falls, below it it snaps up (driving.js:279-350). Walls: a box sweep (continuous, so no tunnelling at 68 m/s);
    /// head-on hits bounce back at 25%, glancing hits slide along the wall (driving.js:443-476).
    /// </summary>
    public sealed class HovercabController : MonoBehaviour
    {
        public HovercabTuning tuning;
        [Tooltip("Colliders the cab drives on / bumps into.")]
        public LayerMask mask = ~(1 << QueryOnlyLayer);
        /// <summary>Built-in "Ignore Raycast" layer: the cab's own shape lives here so its queries never see it.</summary>
        public const int QueryOnlyLayer = 2;

        // Simulation state (the transform shows an interpolated copy, see PlayerRig).
        public Vector3 position;
        public float yaw;          // degrees, Unity convention (0 = north, 90 = east)
        public float speed;        // m/s along the heading, negative = reversing
        public float steering;     // -1..1 (+ right)
        public float verticalSpeed; // m/s, + up
        public int hopState;       // 0 none, -1 rising, 1 falling back (driving.js hover)
        int hopFall;               // driving.js fallSpeed, 1/64 engine units per frame
        /// <summary>Metres the cab has sunk into water (<see cref="CabDamage"/>); 0 normally.</summary>
        [System.NonSerialized] public float sinkOffset;
        int hopTick;               // frames to the next 1/12 s tick (the original's DS:13934)
        float hopClock, hopPrevY, hopCurY;
        public bool Airborne { get; private set; }
        public float SupportY { get; private set; }
        public int WallHits { get; private set; }
        /// <summary>Horizontal push (m/s) from a car impact, swept like a move and decaying (our design, step 13).</summary>
        public Vector3 shove;
        /// <summary>Step 19 (BACKLOG Q1): head-on rebound; below 0 = <see cref="HovercabTuning.bounce"/>. PlayerRig sets it from the settings.</summary>
        [System.NonSerialized] public float bounceOverride = -1;
        /// <summary>Step 19 (BACKLOG Q2): Handling = Original. The travel direction lags the nose by <see cref="slip"/>.</summary>
        [System.NonSerialized] public bool drift;
        /// <summary>Degrees the nose is ahead of the travel direction (0 unless <see cref="drift"/>).</summary>
        public float slip;
        /// <summary>Every impact: the other collider, the contact normal (horizontal, pointing at the cab) and the cab's
        /// velocity relative to the other (m/s). Closing speed = -dot(relativeVelocity, normal). Walls and cars (both ways)
        /// all come through here: CabDamage takes damage from it, TrafficSystem knocks the car.</summary>
        public event System.Action<Collider, Vector3, Vector3> Impact;
        public void ReportImpact(Collider other, Vector3 normal, Vector3 relativeVelocity) => Impact?.Invoke(other, normal, relativeVelocity);

        float accumulator;
        Vector3 previousPosition;
        float previousYaw;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly Collider[] overlaps = new Collider[32];

        const float ShoveDecay = 20f; // m/s² (our design)

        public float TickDt => 1f / Mathf.Max(1f, tuning.tickRate);
        public Vector3 Forward => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

        /// <summary>Places the cab on the floor under <paramref name="pos"/> (or at it, if there is no floor).</summary>
        public void Teleport(Vector3 pos, float yawDeg)
        {
            if (Physics.Raycast(pos + Vector3.up * 0.01f, Vector3.down, out var hit, 2000f, mask, QueryTriggerInteraction.Ignore))
                pos.y = hit.point.y + tuning.rideHeight;
            position = previousPosition = pos;
            yaw = previousYaw = yawDeg;
            speed = steering = verticalSpeed = slip = sinkOffset = 0;
            shove = Vector3.zero;
            hopState = 0;
            accumulator = 0;
            SupportY = pos.y;
            ApplyTransform(1);
        }

        /// <summary>Advances by real time in fixed ticks and interpolates the transform. Returns the ticks run.</summary>
        public int Advance(float deltaTime, HovercabInput input)
        {
            accumulator += Mathf.Min(deltaTime, 0.25f);
            int n = 0;
            while (accumulator >= TickDt)
            {
                accumulator -= TickDt;
                Tick(input);
                input.hop = false; // one hop per press
                n++;
            }
            ApplyTransform(accumulator / TickDt);
            return n;
        }

        float nitroTime, nitroSpeed;
        /// <summary>Step 26 nitro: hold at least <paramref name="speedMs"/> for <paramref name="seconds"/> (SKIPIT: speed 700 for 40 frames).</summary>
        public void Nitro(float speedMs, float seconds) { nitroSpeed = speedMs; nitroTime = seconds; }
        public bool NitroActive => nitroTime > 0;

        public void ApplyTransform(float alpha)
        {
            transform.SetPositionAndRotation(Vector3.Lerp(previousPosition, position, alpha),
                Quaternion.Euler(0, Mathf.LerpAngle(previousYaw, yaw, alpha), 0));
        }

        /// <summary>One 35 Hz driving tick (driving.js driveTick: moveCab then followFloor).</summary>
        public void Tick(HovercabInput input)
        {
            previousPosition = position;
            previousYaw = yaw;
            float dt = TickDt;
            var t = tuning;

            // Speed (driving.js:379-390).
            if (input.throttle > 0.01f)
            {
                int band = Mathf.Clamp(Mathf.FloorToInt(speed / t.thrustBand), 0, t.thrust.Length - 1);
                float impulse = t.thrust[band] * input.throttle * dt;
                if (drift) impulse *= Mathf.Cos(slip * Mathf.Deg2Rad); // thrust along the nose only (driving.js:378 alignment)
                speed += speed < 0 ? 2 * impulse : impulse;
            }
            else if (input.throttle < -0.01f) speed -= t.brake * -input.throttle * dt;
            else speed -= Mathf.Sign(speed) * Mathf.Min(Mathf.Abs(speed), t.coast * dt);
            speed = Mathf.Max(-t.reverseMax, speed);
            if (nitroTime > 0) { nitroTime -= dt; speed = Mathf.Max(speed, nitroSpeed); } // step 26: Tab nitro holds the boost speed

            // Steering wheel (driving.js:392-403): ramp toward the input, extra centring when countersteering.
            float target = Mathf.Sign(input.steer) * Mathf.Pow(Mathf.Abs(Mathf.Clamp(input.steer, -1, 1)), t.steerCurve);
            if (input.direct) steering = target;
            else if (Mathf.Abs(target) > 0.01f)
            {
                if (steering * target < 0) steering = Mathf.MoveTowards(steering, 0, t.centreRate * dt);
                steering = Mathf.MoveTowards(steering, target, t.steerRate * dt);
            }
            else steering = Mathf.MoveTowards(steering, 0, t.centreRate * dt);

            // Rotate, then move along the new heading (driving.js:434-437). Yaw ∝ distance travelled.
            float step = speed * dt;
            float newYaw = yaw + step * steering * t.yawDegPerMetre;
            if (BodyBlocked(position, newYaw)) newYaw = yaw; // turning would swing the body into a wall
            if (drift)
            {
                // Original handling (step 19): the nose turns as usual, the travel direction catches up at the grip rate.
                slip += Mathf.DeltaAngle(yaw, newYaw);
                slip = Mathf.MoveTowards(slip, 0, (input.throttle < -0.01f ? t.driftBrakeGrip : t.driftGrip) * dt);
                if (Mathf.Abs(speed) <= t.driftMinSpeed) slip = 0;
                slip = Mathf.Clamp(slip, -t.driftMaxSlip, t.driftMaxSlip);
            }
            else slip = 0;
            yaw = Mathf.Repeat(newYaw, 360f);
            Move(Quaternion.Euler(0, yaw - slip, 0) * Vector3.forward * step);
            if (shove.sqrMagnitude > 1e-4f)
            {
                // Car impact push (our design): swept so it never pushes the body through a wall; a wall stops it.
                var d = shove * dt;
                if (Sweep(d, out var sh)) { position += d.normalized * Mathf.Max(0, sh.distance - tuning.skin); shove = Vector3.zero; }
                else position += d;
                shove = Vector3.MoveTowards(shove, Vector3.zero, ShoveDecay * dt);
            }

            FollowFloor(input.hop, dt);
            Depenetrate();
        }

        Vector3 HalfExtents => new Vector3(tuning.bodySize.x, tuning.bodySize.y - tuning.bodyClearance, tuning.bodySize.z) * 0.5f;
        /// <summary>Box centre: from bodyClearance above the floor (origin − rideHeight) up to the body top.</summary>
        Vector3 BoxCentre(Vector3 origin) => origin + Vector3.up * (tuning.bodyClearance - tuning.rideHeight + HalfExtents.y);

        static bool IsWall(Vector3 normal) => Mathf.Abs(normal.y) < 0.7f;

        bool BodyBlocked(Vector3 origin, float yawDeg)
        {
            int n = Physics.OverlapBoxNonAlloc(BoxCentre(origin), HalfExtents - Vector3.one * tuning.skin, overlaps,
                Quaternion.Euler(0, yawDeg, 0), mask, QueryTriggerInteraction.Ignore);
            var rot = Quaternion.Euler(0, yawDeg, 0);
            for (int i = 0; i < n; i++)
                if (Physics.ComputePenetration(probeBox, BoxCentre(origin), rot, overlaps[i], overlaps[i].transform.position,
                        overlaps[i].transform.rotation, out var dir, out float dist) && dist > tuning.skin && IsWall(dir))
                    return true;
            return false;
        }

        /// <summary>Nearest wall hit of the body swept by <paramref name="move"/>; ignores floor/ceiling-facing hits.</summary>
        bool Sweep(Vector3 move, out RaycastHit wall)
        {
            wall = default;
            float len = move.magnitude;
            if (len < 1e-6f) return false;
            int n = Physics.BoxCastNonAlloc(BoxCentre(position), HalfExtents, move / len, hits, Quaternion.Euler(0, yaw, 0),
                len + tuning.skin, mask, QueryTriggerInteraction.Ignore);
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.distance <= 0 || !IsWall(h.normal)) continue; // initial overlaps are handled by Depenetrate
                if (!found || h.distance < wall.distance) { wall = h; found = true; }
            }
            return found;
        }

        void Move(Vector3 move)
        {
            if (!Sweep(move, out var hit)) { position += move; return; }
            WallHits++;
            float len = move.magnitude;
            var dir = move / len;
            float advance = Mathf.Max(0, hit.distance - tuning.skin);
            position += dir * advance;
            var n = new Vector3(hit.normal.x, 0, hit.normal.z).normalized;
            float into = Vector3.Dot(dir, n);
            ReportImpact(hit.collider, n, dir * Mathf.Abs(speed)); // before the bounce changes speed
            // Head-on: travel within headOnAngle of the wall normal (driving.js:457-469) → bounce back.
            if (-into > Mathf.Cos(tuning.headOnAngle * Mathf.Deg2Rad))
            {
                speed = -speed * (bounceOverride >= 0 ? bounceOverride : tuning.bounce);
                slip = 0; // driving.js:469 ends the skid on a head-on hit
                return;
            }
            // Glancing: slide the rest of the step along the wall, turning slightly toward it (driving.js:471-475).
            var slide = (move - n * Vector3.Dot(move, n)) * (1 - advance / len);
            if (slide.sqrMagnitude < 1e-8f) return;
            var facing = speed >= 0 ? slide : -slide;
            yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg, tuning.slideYaw);
            if (!Sweep(slide, out _)) position += slide;
        }

        /// <summary>Highest floor below the cab origin at the centre and 4 body corners (driving.js:256-304). NaN if none.</summary>
        float ProbeFloor()
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            float hx = tuning.bodySize.x * 0.5f, hz = tuning.bodySize.z * 0.5f;
            float best = Floor(position);
            for (int i = 0; i < 4; i++)
            {
                float y = Floor(position + rot * new Vector3(i % 2 == 0 ? -hx : hx, 0, i < 2 ? -hz : hz));
                if (float.IsNaN(y)) continue;
                if (!float.IsNaN(SupportY) && y + tuning.rideHeight > SupportY + tuning.cornerStepLimit) continue;
                if (float.IsNaN(best) || y > best) best = y;
            }
            return best;
        }

        float Floor(Vector3 p)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * (0.01f + sinkOffset), Vector3.down, hits, 5000f, mask, QueryTriggerInteraction.Ignore); // sinking: still the water surface
            float best = float.NaN;
            for (int i = 0; i < n; i++)
                if (!IsWall(hits[i].normal) && (float.IsNaN(best) || hits[i].point.y > best)) best = hits[i].point.y;
            return best;
        }

        const float CeilingGap = 50f / QuarantineWorld.EngineUnitsPerMetre; // find_player_ceiling within 50 units stops the climb

        void FollowFloor(bool hop, float dt)
        {
            var t = tuning;
            float floor = ProbeFloor();
            // shortcut: no floor under the cab (outside the map / a hole) keeps the current height; add a void respawn if needed.
            SupportY = float.IsNaN(floor) ? position.y : floor + t.rideHeight - sinkOffset;

            if (hop && hopState == 0) { hopState = -1; hopFall = 32 << 4; hopTick = Mathf.Max(1, (int)tuning.hopFrameRate / 12); hopClock = 0; hopPrevY = hopCurY = position.y; } // startHover (driving.js:34-38)
            if (hopState != 0)
            {
                // The original (update_player_vertical_motion 0x316C0, DECOMP_LOG "follow-up 2 ▸ 2"), in 1/64 engine units, at
                // hopFrameRate frames per second: rising moves up by speed >> 6 every frame (8, 5, 2 units) but the speed drops by 192
                // only on the 1/12 s tick (DS:13934, every fps/12 + 1 frames), so the hop climbs 15 units per frame of that period
                // (30 at 12–23 fps); a ceiling within 50 units ends the climb. Falling: 0, 3, 6, 9, 12, 12... per frame. No bounce.
                // Shown interpolated between frames. shortcut: the first tick comes a full period after the press (the original's free-running tick gives 22–30 units at 12 fps).
                float frame = 1f / Mathf.Max(1f, t.hopFrameRate);
                int tickFrames = Mathf.Max(1, (int)t.hopFrameRate / 12) + 1;
                hopClock += dt;
                while (hopClock >= frame && hopState != 0)
                {
                    hopClock -= frame;
                    hopPrevY = hopCurY;
                    if (hopState < 0)
                    {
                        hopCurY += (hopFall >> 6) / QuarantineWorld.EngineUnitsPerMetre;
                        if (--hopTick < 0) { hopTick = tickFrames - 1; hopFall -= 192; }
                        if (hopFall < 0 || Physics.Raycast(new Vector3(position.x, hopCurY, position.z), Vector3.up, CeilingGap, mask, QueryTriggerInteraction.Ignore))
                        { hopFall = 0; hopState = 1; }
                    }
                    else
                    {
                        hopCurY -= (hopFall >> 6) / QuarantineWorld.EngineUnitsPerMetre;
                        if (hopFall < 768) hopFall += 192;
                        if (hopCurY <= SupportY) { hopCurY = SupportY; hopFall = 0; hopState = 0; }
                    }
                }
                position.y = hopState == 0 ? hopCurY : Mathf.Lerp(hopPrevY, hopCurY, hopClock / frame);
                verticalSpeed = 0;
            }
            else if (position.y > SupportY)
            {
                verticalSpeed -= t.gravity * dt; // driving.js:342-345
                position.y = Mathf.Max(SupportY, position.y + verticalSpeed * dt);
            }
            else position.y = SupportY; // floor rose (ramp, step): snap up (driving.js:347)
            if (position.y <= SupportY) verticalSpeed = 0;
            Airborne = position.y > SupportY + 0.01f;
        }

        /// <summary>Safety net: push the body horizontally out of any wall it ended up inside (rotation, float error).</summary>
        void Depenetrate()
        {
            var rot = Quaternion.Euler(0, yaw, 0);
            for (int iter = 0; iter < 4; iter++)
            {
                int n = Physics.OverlapBoxNonAlloc(BoxCentre(position), HalfExtents, overlaps, rot, mask, QueryTriggerInteraction.Ignore);
                bool moved = false;
                for (int i = 0; i < n; i++)
                {
                    if (!Physics.ComputePenetration(probeBox, BoxCentre(position), rot, overlaps[i], overlaps[i].transform.position,
                            overlaps[i].transform.rotation, out var dir, out float dist) || !IsWall(dir)) continue;
                    var push = new Vector3(dir.x, 0, dir.z).normalized * (dist + tuning.skin * 0.5f);
                    position += push;
                    moved = true;
                }
                if (!moved) return;
            }
        }

        // ComputePenetration needs a collider for the cab shape.
        BoxCollider probeBox;

        void Awake() => EnsureProbe();

        public void EnsureProbe()
        {
            if (probeBox != null) { probeBox.size = HalfExtents * 2; return; }
            var go = new GameObject("CabShape (query only)") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            probeBox = go.AddComponent<BoxCollider>();
            probeBox.size = HalfExtents * 2;
            go.layer = QueryOnlyLayer; // excluded from `mask`, and a trigger, so nothing here ever hits it
            probeBox.isTrigger = true;
        }

        void OnValidate() { if (probeBox != null && tuning != null) probeBox.size = HalfExtents * 2; }
    }
}
