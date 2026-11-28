using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Quarantine.Formats
{
    /// <summary>One MISSIL%d.IMG record (load_missil_job_record 0x454E8; docs/DECOMP_LOG.md "mission scripting", Verified layout):
    /// the first value (60 ordinary, under 20 = the district's last job, Likely), the target box in cells, the pay, the target
    /// count, and 9 values per target actor (x, y, ENEMY.ENC kind, variant/flag, heading°, front gun, rear weapon, hit points, cruise).</summary>
    public sealed class MissilRecord
    {
        public int First, X0, X1, Y0, Y1, Pay, Count;
        public List<int[]> Actors = new List<int[]>();
        public int[] Values = Array.Empty<int>();
        /// <summary>The district's last job (first value under 20): delivering it stops fares (DS:38DC = 0).</summary>
        public bool Last => First < 20;
        public bool InBox(int cx, int cy) => cx >= X0 && cx <= X1 && cy >= Y0 && cy <= Y1;
        public (float X, float Y) BoxCentre => ((X0 + X1) / 2f, (Y0 + Y1) / 2f);
    }

    public static class MissilFile
    {
        static readonly Regex Value = new Regex(@",\s*(-?\d+)");

        /// <summary>Records are ':'-separated, values ','-prefixed. Actor lines past the record's end are not invented: a record
        /// holds min(count, remaining / 9) actors (delivery records have count 10 and no actor lines).</summary>
        public static List<MissilRecord> Parse(string text)
        {
            var r = new List<MissilRecord>();
            foreach (var chunk in text.Split(':').Skip(1))
            {
                var v = Value.Matches(chunk).Cast<Match>().Select(m => int.Parse(m.Groups[1].Value)).ToArray();
                if (v.Length < 6) throw new FormatException($"MISSIL record {r.Count}: {v.Length} values, expected at least 6");
                var rec = new MissilRecord { Values = v, First = v[0], X0 = v[1], X1 = v[2], Y0 = v[3], Y1 = v[4], Pay = v[5], Count = v.Length > 6 ? v[6] : 0 };
                for (int k = 0; k < rec.Count && 7 + 9 * (k + 1) <= v.Length; k++) rec.Actors.Add(v.Skip(7 + 9 * k).Take(9).ToArray());
                r.Add(rec);
            }
            return r;
        }

        public static List<MissilRecord> Load(GameData g, int district) => Parse(File.ReadAllText(g.PathOf($"MISSIL{district}.IMG")));
    }

    /// <summary>A special job: the A and B dialogue blocks of FARE%d.ENC (offer, refusal, briefing, contents, success, failure) and
    /// the kind and MISSIL record from the offer's first two hex digits. Text stays in memory, loaded from the player's files.</summary>
    public sealed class SpecialJob
    {
        public string Title = "";
        public int Kind, Record;
        public FareSpeaker A = null!, B = null!;
        public FareSpeaker Variant(bool b) => b ? B : A;

        /// <summary>A dialogue line of the A or B text. FARE1's second block has 5 quoted lines and its third 7 (every other block
        /// has 6; the engine's reading rule isn't decoded): a missing line falls back to the A text's, extra lines are ignored.</summary>
        public string Line(bool b, FareLine line)
        {
            var s = Variant(b);
            if ((int)line >= s.Lines.Count) s = A;
            return (int)line < s.Lines.Count ? Text(s, line) : "";
        }

        /// <summary>The district's jobs in file order (job index = position). Job blocks come in consecutive A/B pairs; pair them by
        /// position, not name: two shipped B blocks are labelled "A" (FARE0 job 0, FARE2 job 0) and one pair is "2A"/"2B".</summary>
        public static List<SpecialJob> Load(GameData g, int district)
        {
            string file = $"FARE{district}.ENC";
            var blocks = FareText.Blocks((EncFile)g.Parse(file), file).FindAll(b => b.IsJob);
            if (blocks.Count % 2 != 0) throw new FormatException($"{file}: {blocks.Count} job blocks, expected A/B pairs");
            var jobs = new List<SpecialJob>();
            for (int i = 0; i + 1 < blocks.Count; i += 2)
            {
                var a = blocks[i];
                string title = a.Name.EndsWith("A") ? a.Name.Substring(0, a.Name.Length - 1).TrimEnd() : a.Name;
                string code = a.Lines[0];
                jobs.Add(new SpecialJob { Title = title, A = a, B = blocks[i + 1], Kind = Convert.ToInt32(code.Substring(0, 1), 16), Record = Convert.ToInt32(code.Substring(1, 1), 16) });
            }
            return jobs;
        }

        /// <summary>A dialogue line without its two leading code digits (the offer line starts with them).</summary>
        public static string Text(FareSpeaker s, FareLine line)
        {
            string t = s.Lines[(int)line];
            return line == FareLine.Offer && FareText.IsJobCode(t) ? t.Substring(2).TrimStart() : t;
        }
    }

    /// <summary>The job state machine's constants and progress-byte rules (start_special_job 0x45B9C, update_special_job_state
    /// 0x4601C; DECOMP_LOG "mission scripting" and "closing the remaining unknowns").</summary>
    public static class JobRules
    {
        public const int BoxDone = 2;
        /// <summary>RING O TREES (kind 6): won after 30 kills; the spawner drops up to 60, one every 5/12–9/12 s.</summary>
        public const int RingKills = 30, RingMaxDrops = 60;
        /// <summary>Kills to win a kill job: 40 for kind 13 (ZOO, 0x211DC), 30 for kinds 6, 10 and 12 (DECOMP_LOG "follow-up 6–7").</summary>
        public static int KillQuota(int kind) => kind == 13 ? 40 : RingKills;
        public const float RingDropMin = 5f / 12f, RingDropMax = 9f / 12f;
        /// <summary>Bomb run (kind 5): the bomb going off in the cab does 100 damage (cab scale 400).</summary>
        public const int BombInCabDamage = 100;
        /// <summary>DUMP A LUMP (kind 9): 15 objects (1 hp) on a 5 × 3 grid one cell apart from engine (0x4700, 0x2B00) (DS:C6C2, Likely
        /// alignment from index 1).</summary>
        public const int LumpCount = 15, LumpOriginX = 0x4700, LumpOriginY = 0x2B00;

        /// <summary>The job clock (minutes:seconds, ticked once per second): kind 3 30:00; kinds 8, 9, 10 and 13 5:00 (10 and 13:
        /// 0x20F98, 0x211DC); the others 50:00.</summary>
        public static int ClockSeconds(int kind) => kind == 3 ? 30 * 60 : kind == 8 || kind == 9 || kind == 10 || kind == 13 ? 5 * 60 : 50 * 60;

        /// <summary>Extra seconds on the fare limit: kind 3 + count × 30, kind 8 + 30, kinds 6, 10, 12, 13 + 60.</summary>
        public static int ExtraLimitSeconds(int kind, MissilRecord r) =>
            kind == 3 ? r.Count * 30 : kind == 8 ? 30 : kind == 6 || kind == 10 || kind == 12 || kind == 13 ? 60 : 0;

        /// <summary>The 15 lump positions in engine units.</summary>
        public static IEnumerable<(int X, int Y)> LumpPositions()
        {
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 5; col++) yield return (LumpOriginX + col * 512, LumpOriginY + row * 512);
        }

        // DS:38D8 per district: low 7 bits = the next job index, bit 7 = offer its B variant.
        public static int Index(int progress) => progress & 0x7F;
        public static bool UseB(int progress) => (progress & 0x80) != 0;
        /// <summary>Delivered on time: the next job, A text (fare_done_advance_special_index 0x45B18).</summary>
        public static int Won(int progress) => Index(progress) + 1;
        /// <summary>Failed or late: the same job again, with its B text (fare_late_mark_special_alternate 0x45B58).</summary>
        public static int Failed(int progress) => progress | 0x80;
    }
}
