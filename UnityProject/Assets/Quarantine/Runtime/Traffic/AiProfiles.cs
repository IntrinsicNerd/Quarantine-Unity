using Quarantine.Formats;

namespace Quarantine
{
    /// <summary>Step 22 AI profiles, chosen separately for cars and pedestrians (docs/TRAFFIC.md "AI profiles").</summary>
    public enum AiProfile { Calm, Original, Smart, Gentle }

    /// <summary>
    /// What a car profile changes over the shared lane-graph driving in <see cref="TrafficSystem"/>. Data only: every profile
    /// uses the same lanes, junction reservations, following brake and collisions (step 22: no forked movement code).
    /// Original is the step 11 decode (docs/TRAFFIC.md "Original AI"), Calm is the step 08 AI, Smart and Gentle are our design.
    /// </summary>
    public sealed class CarAiProfile
    {
        public AiProfile id;
        /// <summary>Spawn and retire like the original: at most 10 cars, spawned 5 road cells from the cab on TRIGDAT car
        /// blocks, heading toward it, retired at 6 cells. False = our density/radius model.</summary>
        public bool originalWindow;
        /// <summary>Vehicle kinds per district and their cruise/acceleration/deceleration from ENEMY.ENC.</summary>
        public bool enemyEnc;
        /// <summary>Exit weights at a junction. The original picks left, right and straight equally (0x16770, 0x168A4) and only
        /// turns round at a dead end.</summary>
        public float straightWeight, turnWeight, uTurnWeight;
        /// <summary>Chance to brake to a stop on entering a crossroads, then go (0x16770). Original 0.5.</summary>
        public float crossroadsStopChance;
        /// <summary>Step 15 hostile drivers (our design, from the review) may be rolled.</summary>
        public bool hostile;
        /// <summary>Roadmap B1: the decoded attack modes and ENEMY.ENC weapons per kind (fire gated by GameSettings.enemyWeapons).</summary>
        public bool originalAttack;
        /// <summary>Smart: follow an A* route on the lane graph to a random goal on the island (queued edges and dead ends cost
        /// extra), and re-plan after <see cref="replanSeconds"/> stuck in a queue.</summary>
        public bool routePlanning;
        public float replanSeconds;
        /// <summary>Smart, Gentle: at a junction, treat the cab's predicted path (2.5 s at its speed and heading) as a reservation.</summary>
        public bool yieldToCab;
        /// <summary>Smart: only the nearest hostile chaser lines up to ram; the others hold alongside to box the cab in.</summary>
        public bool coordinatedHostiles;
        /// <summary>Gentle: pull toward the kerb and slow when the cab tailgates (within 10 m behind for 2 s).</summary>
        public bool pullAside;
        /// <summary>Gentle: scale on the standstill gap and the time headway.</summary>
        public float gapScale = 1, headwayScale = 1;

        public static readonly CarAiProfile Calm = new CarAiProfile { id = AiProfile.Calm, straightWeight = 2, turnWeight = 1, uTurnWeight = 0.05f };
        public static readonly CarAiProfile Original = new CarAiProfile
        {
            id = AiProfile.Original, originalWindow = true, enemyEnc = true, straightWeight = 1, turnWeight = 1, uTurnWeight = 0.001f,
            crossroadsStopChance = OriginalAi.CrossroadsStopChance, hostile = true, originalAttack = true,
        };
        /// <summary>Original's personality (equal turns, hostile drivers) without the 1994 limits: our density spawning, no
        /// crossroads stop-and-go, route planning, yielding to the cab's path, coordinated hostiles.</summary>
        public static readonly CarAiProfile Smart = new CarAiProfile
        {
            id = AiProfile.Smart, straightWeight = 1, turnWeight = 1, uTurnWeight = 0.001f, hostile = true,
            routePlanning = true, replanSeconds = 3, yieldToCab = true, coordinatedHostiles = true,
        };
        public static readonly CarAiProfile Gentle = new CarAiProfile
        {
            id = AiProfile.Gentle, straightWeight = 2, turnWeight = 1, uTurnWeight = 0.05f,
            yieldToCab = true, pullAside = true, gapScale = 2, headwayScale = 2,
        };

        public static CarAiProfile For(AiProfile p) => p == AiProfile.Original ? Original : p == AiProfile.Smart ? Smart : p == AiProfile.Gentle ? Gentle : Calm;
    }

    /// <summary>What a pedestrian profile changes over the shared walkway movement in <see cref="PedestrianSystem"/>.</summary>
    public sealed class PedAiProfile
    {
        public AiProfile id;
        /// <summary>Spawn and retire like the original: at most 10, spawned 4–5 road cells ahead of the cab on TRIGDAT ped
        /// blocks, retired at 6 cells; a third each standing, walking and armed (0x25828).</summary>
        public bool originalWindow;
        /// <summary>One PED series per district and the original's speeds (walker 3, armed 4 speed values).</summary>
        public bool originalLook;
        /// <summary>Run from a fast cab (our design; the original's pedestrians don't).</summary>
        public bool flee;
        /// <summary>Random kerb hailers and idling (our design; the original's fares come from MAP markers 60–63).</summary>
        public bool hailAndIdle;
        /// <summary>Wait at a crosswalk while a car is near (our design; the original's walkers just cross).</summary>
        public bool waitToCross;
        /// <summary>Smart: cross only when every approaching car (and the cab) is further away in time than the crossing takes.</summary>
        public bool gapAcceptance;
        /// <summary>Smart: when fleeing, run away from the cab's line of travel (sideways), not just away from the cab.</summary>
        public bool scatterSideways;
        /// <summary>Smart: walk toward a fresh wreck or corpse and stand 8–12 m from it for a while.</summary>
        public bool gatherAtWrecks;
        /// <summary>Smart: walkers reaching a kerb node wave when a slow cab is within 40 m; hailers keep waving while it is.</summary>
        public bool kerbHail;
        /// <summary>Gentle: never start crossing while the cab is near or heading for the crosswalk.</summary>
        public bool cabAware;
        /// <summary>Gentle: flee radius × this, from a cab slower by the same factor.</summary>
        public float fleeScale = 1;

        public static readonly PedAiProfile Calm = new PedAiProfile { id = AiProfile.Calm, flee = true, hailAndIdle = true, waitToCross = true };
        public static readonly PedAiProfile Original = new PedAiProfile { id = AiProfile.Original, originalWindow = true, originalLook = true };
        public static readonly PedAiProfile Smart = new PedAiProfile
        {
            id = AiProfile.Smart, flee = true, hailAndIdle = true, waitToCross = true,
            gapAcceptance = true, scatterSideways = true, gatherAtWrecks = true, kerbHail = true,
        };
        public static readonly PedAiProfile Gentle = new PedAiProfile { id = AiProfile.Gentle, flee = true, hailAndIdle = true, waitToCross = true, cabAware = true, fleeScale = 2 };

        public static PedAiProfile For(AiProfile p) => p == AiProfile.Original ? Original : p == AiProfile.Smart ? Smart : p == AiProfile.Gentle ? Gentle : Calm;
    }
}
