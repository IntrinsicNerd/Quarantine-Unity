using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Quarantine.Formats
{
    /// <summary>
    /// Dynamic exit passwords (our design, user request 2026-11-28): each campaign gets its own five themed sentences, so a
    /// password from a walkthrough doesn't open the gates and the special jobs have to be played. Same style as the originals
    /// (short, upper case, sardonic about OmniCorp and the quarantine); the word lists are ours. Deterministic per seed.
    /// </summary>
    public static class PasswordGenerator
    {
        static readonly string[] Subjects = { "OMNICORP", "THE WALL", "THE CITY", "THE CAB", "THE METER", "THE WARDEN", "THE GRID", "THE VIRUS", "THE DRIVER", "THE TUNNEL", "KEMO", "THE BOARD", "THE MAYOR", "THE SYSTEM" };
        static readonly string[] Verbs = { "KNOWS", "SEES", "OWNS", "FEEDS", "WATCHES", "FORGETS", "FORGIVES", "REMEMBERS", "SELLS", "BUYS", "TAXES", "LOVES", "FEARS", "IGNORES" };
        static readonly string[] Objects = { "YOUR FARE", "THE MEEK", "EVERY CAB", "ALL DRIVERS", "THE STREETS", "YOUR TIPS", "THE TOLLS", "NOBODY", "EVERYTHING", "THE WATER", "YOUR ROUTE", "THE NIGHT", "THE LOST", "THE CURE" };
        static readonly string[] Adjectives = { "SAFE", "CLEAN", "QUIET", "HAPPY", "LOYAL", "HEALTHY", "OBEDIENT", "GRATEFUL", "CALM", "FREE", "SECURE", "TIDY" };
        static readonly string[] Places = { "KEMO", "THE WHARF", "THE PARK", "OLD KEMO", "THE PROJECTS", "DOWNTOWN", "THE GRID", "THE QUARANTINE" };
        static readonly string[] Things = { "HYDERGINE", "OVERTIME", "CURFEW", "COMPLIANCE", "PROGRESS", "SILENCE", "ORDER", "PROFIT", "THE METER", "OMNICORP" };

        /// <summary>Sentence shapes, each filled from the lists above (S subject, V verb, O object, A adjective, P place, T thing).</summary>
        static readonly string[] Templates =
        {
            "S V O",
            "S ALWAYS V O",
            "S NEVER V O",
            "KEEP P A",
            "P IS A AGAIN",
            "HAVE YOU HAD YOUR T TODAY",
            "T IS GOOD FOR YOU",
            "A DRIVERS LOVE T",
            "NOBODY LEAVES P",
            "P NEEDS MORE T",
            "TRUST S",
            "ALL HAIL T",
        };

        /// <summary>The original's exit screen takes up to 40 characters; keep the sentences a little shorter to type.</summary>
        public const int MaxLength = 32;

        /// <summary>Five passwords (one per district exit), all different, upper case, at most <see cref="MaxLength"/> characters.</summary>
        public static string[] Generate(int seed, int count = Campaign.Districts)
        {
            var rng = new Random(seed);
            var r = new string[count];
            var used = new HashSet<string>();
            for (int i = 0; i < count; i++)
            {
                string s;
                int tries = 0;
                do s = One(rng); while ((s.Length > MaxLength || used.Contains(s)) && ++tries < 200);
                used.Add(s);
                r[i] = s;
            }
            return r;
        }

        static string One(Random rng)
        {
            string Pick(string[] a) => a[rng.Next(a.Length)];
            var t = Templates[rng.Next(Templates.Length)];
            var words = t.Split(' ');
            for (int i = 0; i < words.Length; i++)
                switch (words[i])
                {
                    case "S": words[i] = Pick(Subjects); break;
                    case "V": words[i] = Pick(Verbs); break;
                    case "O": words[i] = Pick(Objects); break;
                    case "A": words[i] = Pick(Adjectives); break;
                    case "P": words[i] = Pick(Places); break;
                    case "T": words[i] = Pick(Things); break;
                }
            return string.Join(" ", words);
        }

        static readonly Regex Quoted = new Regex("PASSWORD[^']*'([^']+)'", RegexOptions.IgnoreCase);

        /// <summary>Replaces the password a job's text hands over (the first single-quoted phrase after "PASSWORD", as in every
        /// shipped FARE*.ENC success line) with <paramref name="password"/>. Text without one is returned unchanged.</summary>
        public static string SwapInto(string text, string password)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(password)) return text;
            var m = Quoted.Match(text);
            if (!m.Success) return text;
            var g = m.Groups[1];
            return text.Substring(0, g.Index) + password + text.Substring(g.Index + g.Length);
        }
    }
}
