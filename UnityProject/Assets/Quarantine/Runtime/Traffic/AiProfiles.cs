using Quarantine.Formats;

namespace Quarantine
{
    /// <summary>Step 22 AI profiles, chosen separately for cars and pedestrians. Smart and Gentle are planned
    /// (docs/TRAFFIC.md "AI profiles") and fall back to Calm until they exist.</summary>
    public enum AiProfile { Calm, Original, Smart, Gentle }

    /// <summary>
    /// What a car profile changes over the shared lane-graph driving in <see cref="TrafficSystem"/>. Data only: every profile
    /// uses the same lanes, junction reservations, following brake and collisions (step 22: no forked movement code).
    /// Original is the step 11 decode (docs/TRAFFIC.md "Original AI"), Calm is the step 08 AI.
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

        public static readonly CarAiProfile Calm = new CarAiProfile { id = AiProfile.Calm, straightWeight = 2, turnWeight = 1, uTurnWeight = 0.05f };
        public static readonly CarAiProfile Original = new CarAiProfile
        {
            id = AiProfile.Original, originalWindow = true, enemyEnc = true, straightWeight = 1, turnWeight = 1, uTurnWeight = 0.001f,
            crossroadsStopChance = OriginalAi.CrossroadsStopChance, hostile = true, originalAttack = true,
        };

        public static CarAiProfile For(AiProfile p) => p == AiProfile.Original ? Original : Calm;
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

        public static readonly PedAiProfile Calm = new PedAiProfile { id = AiProfile.Calm, flee = true, hailAndIdle = true, waitToCross = true };
        public static readonly PedAiProfile Original = new PedAiProfile { id = AiProfile.Original, originalWindow = true, originalLook = true };

        public static PedAiProfile For(AiProfile p) => p == AiProfile.Original ? Original : Calm;
    }
}
