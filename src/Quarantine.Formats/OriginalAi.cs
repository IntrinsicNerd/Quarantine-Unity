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
