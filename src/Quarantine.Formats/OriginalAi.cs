using System;

namespace Quarantine.Formats
{
    /// <summary>
    /// The original game's ambient-AI rules, decoded from SKIPIT.EXE in step 11 (docs/DECOMP_LOG.md; addresses there).
    /// Rules and numbers only, written from our notes; no code of the original. Engine units: 512 per MAP cell, 16 per metre.
    /// </summary>
    public static class OriginalAi
    {
        /// <summary>0x10844: a speed value v moves 12·v engine units per second (the per-frame table is v·12/fps).</summary>
        public const float UnitsPerSecondPerSpeed = 12f;
        /// <summary>0x10844: the game's timer tables count in twelfths of a second.</summary>
        public const float TimerUnitSeconds = 1f / 12f;
        /// <summary>0x10844: DS:F790[i] = fps·i/12 frames, at least 1, so short timers round to whole frames (1/12 s is one
        /// frame at 20 fps).</summary>
        public static int TimerFrames(int units, float fps) => Math.Max(1, (int)(fps * units / 12));

        /// <summary>Actor slots 0–9 are ambient vehicles, 10–19 pedestrians and marker actors.</summary>
        public const int VehicleSlots = 10, PedSlots = 10;
        /// <summary>Vehicles spawn this many road cells from the cab (0x170D8); pedestrians 4 or 5 (0x25828).</summary>
        public const int VehicleSpawnCells = 5, PedSpawnCellsMin = 4, PedSpawnCellsMax = 5;
        /// <summary>An actor is retired at this many cells from the cab on either axis (0x1C9DC, 0x197A4).</summary>
        public const int RetireCells = 6;
        /// <summary>Scanner phases: one vehicle and one pedestrian spawn attempt per 5 frames (0x25240).</summary>
        public const int ScannerPhases = 5;

        /// <summary>0x190CC: a car keeps its lane 80 units right of the centre line (right-hand: heading +y keeps x = 176).</summary>
        public const float LaneOffset = 80;
        /// <summary>0x201E8: pedestrians walk 160 units from the centre line (112 on the narrow blocks below).</summary>
        public const float SidewalkOffset = 160, NarrowSidewalkOffset = 112;
        public static bool NarrowSidewalkBlock(int block) => block >= 0x43 && block <= 0x44 || block >= 0x49 && block <= 0x4D || block >= 0x52 && block <= 0x55;

        /// <summary>0x16770: at a crossroads (COLLDAT 3) a car stops for 60 frames half the time, else takes a random exit
        /// (left, right and straight equally likely). Frames, not timer units: the wait depends on the frame rate.</summary>
        public const float CrossroadsStopChance = 0.5f;
        public const int CrossroadsStopFrames = 60;
        /// <summary>Walker (type 7) and armed pedestrian (type 8) speeds, in speed values (0x1E1A8, 0x1BDB0).</summary>
        public const int WalkerSpeed = 3, ThugSpeed = 4;
        /// <summary>0x200C4/0x1FBC8: a walker turns ±30–89° on a timer; the next timer is 60–79 frames.</summary>
        public const int TurnFrames = 60, TurnFramesSpread = 20;
        /// <summary>0x1F2BC: on a straight, a walker crosses to the other sidewalk with this chance per frame.</summary>
        public const float CrossChancePerFrame = 1f / 128;

        /// <summary>TRIGDAT.DAT spawn class per block (0x2C5F8, 0x170D8, 0x25828): 0 none, 1 cars, 2 pedestrians, 3 both.</summary>
        public static bool CarsMaySpawn(int trig) => trig == 1 || trig == 3;
        public static bool PedsMaySpawn(int trig) => trig >= 2;

        /// <summary>Retirement test on cell offsets from the cab's cell.</summary>
        public static bool Retire(int dx, int dy) => Math.Abs(dx) >= RetireCells || Math.Abs(dy) >= RetireCells;

        /// <summary>Ambient pedestrian mix (0x25828): standing figure, walker, armed. In PCITY a walker roll becomes armed.</summary>
        public enum PedKind { Standing, Walker, Armed }
        public static PedKind RollPed(int roll3, int district) => roll3 == 0 ? PedKind.Standing : roll3 == 1 && district != 2 ? PedKind.Walker : PedKind.Armed;

        /// <summary>PED series per district (DS:6980): CITY, KCITY, SCITY H; PCITY, WCITY K; JCITY L. Walkers use the series'
        /// second file, armed pedestrians the first.</summary>
        public static string PedSeries(int district) => district == 2 || district == 4 ? "K" : district == 3 ? "L" : "H";

        /// <summary>DS:6858: SPR bank per vehicle type 0–20 (the first file of each group).</summary>
        public static readonly string[] TypeBanks =
        {
            "PUMTFR1", "BOSSGUY1", "CYCTSPR", "4X4SPR1", "CYCTWIN", "MAKOCAM", "BTANKER1", "CUBVSPR1", "CAB1SPR", "COMPSPR", "OFF2",
            "SPINSPR1", "BLIMSPR1", "FALCSPR", "CHOPSPR1", "RMBKSPR", "NOMTSPR", "TARGSPR1", "YZBKSPR", "MONSTSPR", "JITNSPR",
        };

        /// <summary>
        /// 0x25A3C: walks <paramref name="steps"/> cells from (x, y) starting toward <paramref name="side"/> (TrafficMap side
        /// index, 0 = N), by the COLLDAT class of each cell it is on:
        /// <list type="bullet">
        /// <item>straights (1 N–S, 2 E–W) keep the walk on their axis (either way when met crosswise), whatever lies beyond;</item>
        /// <item>crossroads, corners and T-junctions (3–11) take the only other exit of a corner or a random non-reverse exit;</item>
        /// <item>other non-zero classes (12–15, 17: plazas, parks, piers, buildings) are crossed, and from the 4th step on the walk
        /// turns at random two times in three (the original takes a table direction there; ours is a random non-reverse side);</item>
        /// <item>class 0 is crossed straight for the first 4 steps, then ends the walk; class 16 or above 17 ends it.</item>
        /// </list>
        /// Returns false when the walk leaves the map or fails.
        /// </summary>
        public static bool WalkRoad(TrafficMap map, int x, int y, int side, int steps, Random rng, out int endX, out int endY)
        {
            endX = x; endY = y;
            for (int i = 0; i < steps; i++)
            {
                if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return false;
                int piece = map.Pieces[x + y * map.Width];
                if (piece == 16 || piece > 17) return false;
                if (piece == 0) { if (i > 3) return false; }
                else if (piece >= 12)
                {
                    if (i > 2 && rng.Next(3) < 2) side = (side + 3 + rng.Next(3)) & 3; // left, straight or right
                }
                // Straights keep going along their axis whatever the next cell is; met crosswise, either way along it.
                else if (piece == 1) { if ((side & 1) == 1) side = rng.Next(2) * 2; }
                else if (piece == 2) { if ((side & 1) == 0) side = 1 + rng.Next(2) * 2; }
                else
                {
                    int m = map.IsRoad(x, y) ? map.Mask(x, y) : 0;
                    if (m != 0 && ((m & 1 << side) == 0 || Exits(m) >= 3))
                    {
                        int back = (side + 2) & 3, pick = -1, count = 0;
                        for (int s = 0; s < 4; s++)
                            if ((m & 1 << s) != 0 && (s != back || Exits(m) == 1) && rng.Next(++count) == 0) pick = s;
                        if (pick < 0) return false;
                        side = pick;
                    }
                }
                x += TrafficMap.Dx[side]; y += TrafficMap.Dy[side];
            }
            if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return false;
            endX = x; endY = y;
            return true;
        }

        static int Exits(int mask) => (mask & 1) + (mask >> 1 & 1) + (mask >> 2 & 1) + (mask >> 3 & 1);

        // ---------- Map-marker actors (roadmap B2; docs/DECOMP_LOG.md "Marker callbacks", "marker actors") ----------

        /// <summary>DS:60B4: the column (0–4) of each successive marker scan, ending in 99 (select_actor_scan_cell 0x25590).</summary>
        public static readonly int[] MarkerScanColumns = { 2, 2, 2, 1, 2, 3, 2, 2, 1, 2, 3, 1, 2, 2, 2, 1, 0, 3, 2, 3, 1 };
        /// <summary>Phases 1 and 4 of the 5-phase scanner each look at one MAP cell for a marker.</summary>
        public const int MarkerScansPerCycle = 2;

        /// <summary>DS:6064: the scanned cell, 5 cells ahead of the cab's cell along its heading (<paramref name="fdx"/>,
        /// <paramref name="fdy"/>: a unit map axis, +y = next row) and <paramref name="column"/> − 2 cells across, counted along
        /// the positive x or y axis whichever way the cab faces.</summary>
        public static (int Dx, int Dy) MarkerScanOffset(int fdx, int fdy, int column) => fdx == 0 ? (column - 2, 5 * fdy) : (5 * fdx, column - 2);

        /// <summary>DS:42C6: marker 34's parked vehicle, an ENEMY.ENC kind per district, always variant 3 (sub-state 14).</summary>
        public static readonly int[] ParkedKind = { 1, 1, 0, 3, 1 };
        public const int ParkedVariant = 3;
        /// <summary>DS:42D0: marker 35's stopped vehicle, one of two kinds per district (rand &amp; 1), variant rand % 4.</summary>
        public static readonly int[][] StoppedKinds = { new[] { 4, 5 }, new[] { 1, 3 }, new[] { 0, 3 }, new[] { 1, 2 }, new[] { 4, 5 } };
        /// <summary>DS:B4EC: the flyer kind of markers 38 per district (blimps and spinners).</summary>
        public static readonly int[] FlyerKind = { 6, 6, 5, 4, 0 };

        /// <summary>What a marker spawns, for the markers ported so far (B2 first slice). Fare = markers 60–63, the waiting fare
        /// (type 10, marker_init_m60_m63 0x1E62C; step 25: spawned in Campaign only).</summary>
        public enum MarkerActor { None, Mine, ParkedCar, StoppedCar, ArmedThug, StandingFigure, Gunner, Grenadier, Dropper, PopupTurret, Bomber, GrenadeTrap, MissilePost, Flyer, Wreck, WreckedCar, Fare, Other }
        public static MarkerActor MarkerKind(int marker) =>
            marker >= 1 && marker <= 3 ? MarkerActor.Mine :
            marker == 34 ? MarkerActor.ParkedCar : marker == 35 ? MarkerActor.StoppedCar :
            marker == 42 || marker == 45 ? MarkerActor.ArmedThug : marker == 43 ? MarkerActor.StandingFigure :
            marker == 36 ? MarkerActor.Gunner : marker == 44 ? MarkerActor.Grenadier : marker == 37 || marker == 40 ? MarkerActor.Dropper :
            marker == 41 ? MarkerActor.PopupTurret : marker == 50 || marker == 53 ? MarkerActor.Bomber :
            marker == 31 || marker == 32 ? MarkerActor.Wreck : marker == 33 ? MarkerActor.WreckedCar :
            marker >= 60 && marker <= 63 ? MarkerActor.Fare :
            marker == 39 ? MarkerActor.GrenadeTrap : marker == 51 || marker == 55 ? MarkerActor.MissilePost : marker == 38 || marker == 48 ? MarkerActor.Flyer :
            marker == 0 || marker == 46 || marker == 47 || marker == 49 || marker == 52 || marker >= 56 && marker <= 59 || marker > 63 ? MarkerActor.None :
            MarkerActor.Other;

        // ---------- Pedestrian combat (docs/DECOMP_LOG.md "pedestrian combat") ----------

        /// <summary>Who fights: type 8 armed thug (0x1B7EC), type 5 gunner (0x1D588), type 9 grenadier (m44).</summary>
        public enum PedCombat { None, Thug, Gunner, Grenadier }
        public enum PedAttack { None, Shoot, Grenade }

        /// <summary>DS:5890: the shooting sequence, one entry per frame; a bullet leaves on each 1 (2 bullets).</summary>
        public static readonly int[] ShootSequence = { 0, 1, 2, 2, 0, 0, 0, 1, 2, 2, 0, 0 };
        /// <summary>DS:594C: the throwing sequence, one entry per frame; the grenade leaves on frame <see cref="GrenadeReleaseFrame"/>.</summary>
        public static readonly int[] GrenadeSequence = { 0, 1, 1, 1, 2, 2, 2, 2, 2, 2, 1, 0 };
        public const int GrenadeReleaseFrame = 4;
        /// <summary>Gunner: waits 30 frames after spawning, then shoots, then rests DS:F7CC = 2.5 s, and again.</summary>
        public const int GunnerFirstWaitFrames = 30;
        public const float GunnerRestSeconds = 30 * TimerUnitSeconds;
        /// <summary>After a throw the thrower holds its pose DS:F7A0 = 2/3 s.</summary>
        public const float AfterThrowSeconds = 8 * TimerUnitSeconds;
        /// <summary>Thug rests DS:F808 (5–10 s) after a throw or a head-on shot, DS:F880 (10–15 s) after shooting from behind.</summary>
        public const float ThugRestShortMin = 5, ThugRestShortMax = 10, ThugRestLongMin = 10, ThugRestLongMax = 15;

        /// <summary>
        /// 0x1B7EC, when the thug's timer has run out: the cab must be 2–15 relation steps away in depth and under 6 across.
        /// The thug in front of the cab and facing it (<paramref name="heading"/> 2, oncoming): <paramref name="roll8"/>
        /// (rand &amp; 7) 0 throws a grenade, 1 shoots (Likely: that compare is garbled in the decompile), else nothing.
        /// Behind the cab and facing the other way: shoots. Depth &gt; 0 = in front of the cab, as <see cref="Decide"/>.
        /// </summary>
        public static PedAttack ThugDecide(float depth, float lateral, int heading, int roll8)
        {
            float d = Math.Abs(depth);
            if (d <= 1 || d >= 16 || Math.Abs(lateral) >= 6 || (heading & 3) != 2) return PedAttack.None;
            if (depth >= 0) return roll8 == 0 ? PedAttack.Grenade : roll8 == 1 ? PedAttack.Shoot : PedAttack.None;
            return PedAttack.Shoot;
        }

        /// <summary>Grenadier (type 9): throws when the cab is within 8 steps across and 32 in depth (Likely).</summary>
        public static bool GrenadierInRange(float depth, float lateral) => Math.Abs(depth) <= 32 && Math.Abs(lateral) <= 8;

        /// <summary>0x1F040 / 0x4D2A0: a grenade starts 15 units above the thrower, aimed at the cab. Half the time a flat
        /// throw (upward 4–5 units per frame, horizontal counter 48–63), else a lob (12–15, counter 32–43). It moves at counter/2
        /// speed values, the counter dropping 1 per frame; its fall speed grows 1 unit per frame every 1/12 s. It bursts on the
        /// floor (no damage found), or on the cab when within 48 units across and no more than 25 units up: damage word 7.</summary>
        public const float GrenadeStartHeight = 15, GrenadeHitHalf = 48, GrenadeHitHeight = 25;
        public const int GrenadeDamage = 7;
        public static (int Up, int Counter) GrenadeThrow(bool lob, int r4, int r16) =>
            lob ? (12 + r4 % 4, 32 + r16 % 12) : (4 + r4 % 2, 48 + r16 % 16);

        /// <summary>Droppers (0x1D1BC m40, 0x1D318 m37): a type-6 thug falls from 100 units up and becomes an armed thug.
        /// m40 drops one every 30 frames; m37 every 15–30 frames while the cab is within 17 steps.</summary>
        public const int DropHeight = 100, Dropper40Frames = 30, Dropper37MinFrames = 15, Dropper37MaxFrames = 30, Dropper37Range = 17;

        // ---------- Marker hazards: pop-up turret (41) and low bomber (50/53) ----------

        /// <summary>Type 3 pop-up turret (0x1CAEC): animation steps of 1/12 s. Values pick PEDx3 frame 17 + value (the
        /// district's third ped file, slot DS:133B4); 7 = the firing frame (PEDx3 20, flash) and fires a bullet.</summary>
        public static readonly int[] PopupRise = { 0, 1, 2, 2 }, PopupFire = { 7, 3, 3, 3, 3, 3, 7, 3, 3, 3 },
            PopupHold = { 4, 5, 5, 6, 6, 5, 5, 6, 6, 5, 5, 6, 6, 5, 5, 4 }, PopupLower = { 2, 1, 0 };
        public const int PopupFirstFrame = 17, PopupFireValue = 7, PopupFireFrame = 20;
        /// <summary>Waits DS:F7B8 = 20 timer units after spawning, then wakes when the cab is within 14 relation steps on both
        /// axes; after lowering it rests DS:F7CC[rand % 30] = 30–59 units (2.5–4.9 s). The bullets go along the cab's heading
        /// + 180° (as the pedestrians'), sound 11 after firing.</summary>
        public const int PopupFirstWaitUnits = 20, PopupRange = 14, PopupRestMinUnits = 30, PopupRestMaxUnits = 59;

        /// <summary>Markers 50/53 (0x4EDF0, handler 0x4ECDC): a low bomber, 80–99 units up, flying at speed 48 toward the cab
        /// (along the road on COLLDAT class 1/2, else straight at it). Every DS:F7A0 (8 units, 2/3 s) it drops a mine
        /// (selector 0: marker 50, drop_enemy_mine 0x22FBC) or a bomb (selector 1: marker 53, 0x4EF90). After DS:F858
        /// (100 units, 8.3 s) it is gone. Both it and its bombs draw from EMISSILE.SPR frames 7–15 (9 views, DS:63E8).</summary>
        public const int BomberMinHeight = 80, BomberHeightSpread = 20, BomberSpeed = 48, BomberDropUnits = 8, BomberLifeUnits = 100;
        public const int BomberFirstViewFrame = 7, BomberViews = 9;
        /// <summary>0x4F07C: a bomb falls straight down, its fall speed growing 1 unit per frame up to DS:F9C0 (speed value 16),
        /// spinning; on the cab (within 48 units across, no more than 25 up) it costs damage word 8, on the floor it bursts.</summary>
        public const int BombFallCapSpeed = 16, BombDamage = 8;
        /// <summary>Marker table selector (DS:5D68 + 12·marker) of 50 and 53.</summary>
        public static bool BomberDropsBombs(int marker) => marker == 53;

        // ---------- Wrecks (31–33) ----------
        /// <summary>Markers 31/32 (0x1DF04): a type-1 wreck at the cell corner + 128–383 units on each axis. Selector 0 (marker
        /// 31): sub-state 3, burning, flickering PEDx3 frames 26/27 every frame (DS:56B0); selector 1 (32): sub-state 2, PEDx3
        /// frame 28 (DS:56AC). After DS:F858 (100 units, 8.3 s) it sinks 1 unit per frame and is gone past 14 (0x1F548).
        /// Marker 33 (0x1788C): ENEMY.ENC kind 0 at a random spot, vehicle sub-state 3 (wrecked).</summary>
        public const int WreckBurningFrameA = 26, WreckBurningFrameB = 27, WreckStillFrame = 28, WreckLifeUnits = 100, WreckSinkUnits = 14;
        public static bool WreckBurns(int marker) => marker == 31;

        // ---------- Grenade trap (39), missile posts (51/55), flyers (38/48) ----------

        /// <summary>Marker 39 (0x4D0E8, handler 0x4CF98): an invisible road trap, only on COLLDAT class 1 or a class without
        /// bit 2. After 30 frames, whenever the cab is in the same aligned block of 3 cells (4 when its speed is 100 or more)
        /// it throws a grenade (0x4D2A0), then waits DS:F7B8 (20 units).</summary>
        public static bool TrapAllowed(int roadClass) => roadClass == 1 || (roadClass & 2) == 0;
        public const int TrapFirstFrames = 30, TrapWaitUnits = 20, TrapBlockCells = 3, TrapFastBlockCells = 4, TrapFastSpeed = 100;
        public static bool TrapTriggered(int trapX, int trapY, int cabX, int cabY, bool fast)
        {
            int b = (fast ? TrapFastBlockCells : TrapBlockCells) * DistrictLayout.CellSize;
            return trapX / b == cabX / b && trapY / b == cabY / b;
        }

        /// <summary>Markers 51/55 (0x4DF6C, handler 0x4DD90): an invisible post 80 units up at the cell centre. Every DS:F7CC
        /// (30 units, 2.5 s) it fires a homing enemy missile (handler 0x21FF0, damage word 4) at speed 10, heading 90° when
        /// the cab is east of it, else 270°, plus the sweep DS:C608[step] (8 steps).</summary>
        public static readonly int[] PostSweep = { 0, 5, 0, -5, 0, 10, 0, -10 };
        public const int PostHeight = 80, PostIntervalUnits = 30, PostFirstUnits = 5, PostMissileSpeed = 10;

        /// <summary>Flyers (vehicle sub-state 22): marker 38 = the district's FlyerKind 220 units up, marker 48 = kind 5 at 120,
        /// both hovering (speed 0).</summary>
        public const int Marker38Height = 220, Marker48Height = 120, Marker48Kind = 5;
        /// <summary>Spinner (PCITY/JCITY, 0x48EF4): within 40 steps on both axes it turns to the cab; within 15° it drops a
        /// spinner bomb (0x4969C, handler 0x49778) every DS:F7A0 (8 units); past 56 steps it gives up. The bomb falls at speed
        /// value 18 per frame-step along the heading and costs a flat 3 points on the cab (0x31F88(3)).</summary>
        public const int SpinnerRange = 40, SpinnerLeave = 56, SpinnerAimDegrees = 15, SpinnerFireUnits = 8, SpinnerBombFallSpeed = 18, SpinnerBombDamagePoints = 3;
        /// <summary>WCITY blimp (0x49968): within 32 steps on both axes it turns to the cab and fires a shell (0x49AF4, handler
        /// 0x21A38) every DS:F79A (5 units): 32 units below it, aimed ±16° (rand &amp; 31 − 15), speed value 4–35 dropping 1 per
        /// frame, falling 1 more unit per frame each frame up to 8. On the cab it costs a flat 20 points (0x31F88(20)).</summary>
        public const int BlimpRange = 32, BlimpFireUnits = 5, BlimpShellDrop = 32, BlimpShellMinSpeed = 4, BlimpShellSpeedSpread = 32, BlimpShellFallCap = 8, BlimpShellDamagePoints = 20;

        // ---------- Vehicle weapons and attack modes (docs/DECOMP_LOG.md "Vehicle weapons and attack modes") ----------

        /// <summary>Front gun types (+0x5C, 0x227D8): 1 volley, 2 rocket, 3 missile, 6 homing missile. Others: none.</summary>
        public enum FrontGun { None = 0, Volley = 1, Rocket = 2, Missile = 3, Homing = 6 }
        /// <summary>Rear weapon types (+0x5E, 0x2265C): 1 bomb trail, 2 spin and fire, 3 rocket, 4 missile, 5 dropped mine.</summary>
        public enum RearWeapon { None = 0, BombTrail = 1, Spin = 2, Rocket = 3, Missile = 4, Mine = 5 }
        /// <summary>Attack modes (+0x64) the type picks in mode 0 (0x467E0). Mode 1 (tail and shoot) is never assigned.</summary>
        public enum Attack { Opportunist = 3, RamAndMine = 2, RivalCab = 7 }
        public enum Shot { None, Front, Rear }

        /// <summary>0x467E0: types 2, 4, 14, 15, 18 ram and mine, type 8 (CAB1SPR) is the rival cab, the rest opportunists.
        /// shortcut: BOSSGUY (type 1) is an opportunist here; the original gives it a bomb trail when close (0x22C20).</summary>
        public static Attack AttackFor(int vehicleType) =>
            vehicleType == 2 || vehicleType == 4 || vehicleType == 14 || vehicleType == 15 || vehicleType == 18 ? Attack.RamAndMine :
            vehicleType == 8 ? Attack.RivalCab : Attack.Opportunist;

        /// <summary>DS:F830: 80 timer units (6.7 s) between shots; after a rear missile only 5 units.</summary>
        public const float FireCooldownSeconds = 80 * TimerUnitSeconds, RearMissileCooldownSeconds = 5 * TimerUnitSeconds;
        /// <summary>One relation step (actor_relation_to_player: cab-frame units / 32) in engine units.</summary>
        public const float RelationStep = 32;
        /// <summary>Projectile speeds in speed values: bullet 64 (1.5 s life), rocket 48 losing 1 per frame, missile 96
        /// (100 frames), homing missile 32, spin shot 48–55 (±4°).</summary>
        public const int BulletSpeed = 64, RocketSpeed = 48, MissileSpeed = 96, HomingSpeed = 32, SpinShotSpeed = 48, SpinShotSpread = 8;
        public const float BulletLifeSeconds = 18 * TimerUnitSeconds;
        public const int MissileLifeFrames = 100;
        /// <summary>A dropped mine lies 100 timer units (8.3 s).</summary>
        public const float DroppedMineSeconds = 100 * TimerUnitSeconds;

        /// <summary>
        /// What a car does about the cab this frame (0x2259C opportunist, 0x1A8EC ram and mine, 0x46F28 rival cab), from the
        /// car's place in the cab's frame in relation steps: <paramref name="depth"/> &gt; 0 = in front of the cab,
        /// <paramref name="lateral"/> sideways; <paramref name="heading"/> = the car's heading minus the cab's, snapped to
        /// 90° (0 same way, 2 oncoming, 1/3 crossing). "Ahead"/"behind" = within 10 steps laterally and 0–63 deep.
        /// <paramref name="flatOut"/>: drive at the cruise cap (rams from behind). U-turns are not returned.
        /// </summary>
        public static Shot Decide(Attack mode, float depth, float lateral, int heading, out bool flatOut)
        {
            flatOut = false;
            float lat = Math.Abs(lateral);
            bool near = lat <= 10 && Math.Abs(depth) <= 63, ahead = near && depth >= 0, behind = near && depth < 0;
            bool same = (heading & 3) == 0, oncoming = (heading & 3) == 2;
            switch (mode)
            {
                case Attack.Opportunist:
                    if (lat <= 2 && (ahead && oncoming || behind && same) && Math.Abs(depth) >= 6 && Math.Abs(depth) <= 24) return Shot.Front;
                    if (ahead && same && depth >= 3 && depth <= 18 && lat <= 4) return Shot.Rear;
                    return Shot.None;
                case Attack.RamAndMine:
                    if (behind && same) { flatOut = true; return Shot.None; }
                    if (ahead && same) { flatOut = true; return depth <= 65 && lat <= 3 ? Shot.Rear : Shot.None; }
                    return Shot.None;
                default: // rival cab: never fires
                    flatOut = behind && same;
                    return Shot.None;
            }
        }
    }

    /// <summary>ENEMY.ENC (read by 0x45748 as plain 16-bit words): the vehicle kinds per district and their stats.</summary>
    public sealed class EnemyTables
    {
        public const int Districts = 5, Kinds = 7, Variants = 4;
        public const int NoType = 99;
        /// <summary>Where a kind may spawn (word 35+): 3 anywhere, 1 road classes 1–11, 2 off road, 0 never.</summary>
        public enum Placement { Never = 0, Road = 1, OffRoad = 2, Anywhere = 3 }

        public readonly struct Kind
        {
            public Kind(int hp, int cruise, int accel, int decel) { Hp = hp; Cruise = cruise; Accel = accel; Decel = decel; }
            /// <summary>Hit points, cruise speed (speed values, plus rand 0–7 at spawn), acceleration and deceleration (speed values per frame).</summary>
            public int Hp { get; }
            public int Cruise { get; }
            public int Accel { get; }
            public int Decel { get; }
        }

        readonly ushort[] w;
        EnemyTables(ushort[] words)
        {
            if (words.Length < 245 + Districts * 224) throw new FormatException($"ENEMY.ENC: {words.Length} words, expected at least {245 + Districts * 224}");
            w = words;
        }

        public static EnemyTables From(EncFile enemy) => new EnemyTables(enemy.Words);
        public static EnemyTables Load(string path) => From(EncFile.Load(path));

        static void Check(int district, int kind)
        {
            if (district < 0 || district >= Districts) throw new ArgumentOutOfRangeException(nameof(district));
            if (kind < 0 || kind >= Kinds) throw new ArgumentOutOfRangeException(nameof(kind));
        }

        /// <summary>Word 2 of a vehicle type's 5-word record (words 70 + 5·type, DS:36A6): its mass. init_enemy_vehicle_from_enemy_enc
        /// (0x1759C) copies it to the actor, and a side hit on the cab costs (mass / 10) × (speed / 4) points (vehicle_hits_cab 0x14A6C).</summary>
        public int Mass(int vehicleType)
        {
            if (vehicleType < 0 || vehicleType >= 25) throw new ArgumentOutOfRangeException(nameof(vehicleType));
            return (short)w[70 + vehicleType * 5 + 2];
        }

        /// <summary>Vehicle type 0–20 (<see cref="OriginalAi.TypeBanks"/>) or <see cref="NoType"/>.</summary>
        public int VehicleType(int district, int kind) { Check(district, kind); return (short)w[district * Kinds + kind]; }
        public Placement Where(int district, int kind) { Check(district, kind); return (Placement)(short)w[35 + district * Kinds + kind]; }

        public Kind Stats(int district, int kind, int variant)
        {
            Check(district, kind);
            if (variant < 0 || variant >= Variants) throw new ArgumentOutOfRangeException(nameof(variant));
            int o = 245 + district * 224 + (kind * Variants + variant) * 8;
            return new Kind((short)w[o], (short)w[o + 1], (short)w[o + 2], (short)w[o + 3]);
        }

        /// <summary>Words 4 and 5 of a kind record: the front gun and rear weapon of that variant.</summary>
        public (OriginalAi.FrontGun Front, OriginalAi.RearWeapon Rear) Weapons(int district, int kind, int variant)
        {
            Check(district, kind);
            if (variant < 0 || variant >= Variants) throw new ArgumentOutOfRangeException(nameof(variant));
            int o = 245 + district * 224 + (kind * Variants + variant) * 8;
            return ((OriginalAi.FrontGun)(short)w[o + 4], (OriginalAi.RearWeapon)(short)w[o + 5]);
        }

        /// <summary>Damage word <paramref name="word"/> of a district (0xA9160: words 195 + 10·district): 0 bullet,
        /// 3 explosion (rocket, map mine), 4 missile, 5 spin-attack shot, 7 grenade, 8 low-bomber bomb (markers 50/53), 9 dropped mine.
        /// In the cab's 400-point scale.</summary>
        public int Damage(int district, int word)
        {
            if (district < 0 || district >= Districts) throw new ArgumentOutOfRangeException(nameof(district));
            if (word < 0 || word >= 10) throw new ArgumentOutOfRangeException(nameof(word));
            return (short)w[195 + 10 * district + word];
        }
        public const int BulletDamage = 0, ExplosionDamage = 3, MissileDamage = 4, SpinShotDamage = 5, DroppedMineDamage = 9;

        /// <summary>0x17A18: the next kind after <paramref name="cursor"/> (round robin over 0–6) that exists and may spawn on a
        /// road (<paramref name="onRoad"/>) or off it. Updates the cursor; -1 when the district has no such kind.</summary>
        public int NextKind(int district, ref int cursor, bool onRoad)
        {
            for (int i = 0; i < Kinds; i++)
            {
                cursor = (cursor + 1) % Kinds;
                if (VehicleType(district, cursor) == NoType) continue;
                var p = Where(district, cursor);
                if (p == Placement.Anywhere || p == (onRoad ? Placement.Road : Placement.OffRoad)) return cursor;
            }
            return -1;
        }
    }
}
