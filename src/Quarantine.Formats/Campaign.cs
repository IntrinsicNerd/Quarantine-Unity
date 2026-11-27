using System;
using System.Collections.Generic;
using System.Text;

namespace Quarantine.Formats
{
    /// <summary>
    /// Step 24: the campaign's fixed rules, decoded from SKIPIT.EXE (docs/DECOMP_LOG.md "bays, the exit password and the
    /// district order", "the tunnel exit and the exit screen"). Tables are written out here and checked against the EXE by
    /// CampaignTests; the passwords and screen texts are read from the player's EXE at run time and never stored.
    /// District indices: 0 CITY, 1 KCITY, 2 PCITY, 3 JCITY, 4 WCITY, 5 SCITY.
    /// </summary>
    public static class Campaign
    {
        public const int Districts = 5, Tunnel = 5;
        /// <summary>A new campaign starts in KCITY (DOWNTOWN CORE) with GAME.ENC word 0 as cash.</summary>
        public const int FirstDistrict = 1;
        /// <summary>DS:6DA0: the district loaded when the tunnel is left, by the district the tunnel was entered from. WCITY's
        /// entry is never used: leaving the tunnel from WCITY plays the ending (game_main 0x10574).</summary>
        public static readonly int[] NextAfterTunnel = { 3, 2, 0, 4, 1 };
        /// <summary>DS:6D78: the SCITY cell the cab starts at, by the district it came from (enter_access_tunnel 0x2C750).</summary>
        public static readonly (int X, int Y)[] TunnelStart = { (3, 1), (58, 7), (85, 4), (90, 2), (118, 3) };
        /// <summary>DS:AE3D: special jobs per district (select_district_fare_record 0x45AA4).</summary>
        public static readonly int[] JobCount = { 7, 7, 9, 11, 8 };

        /// <summary>The next district after <paramref name="from"/>'s tunnel, or -1 for the ending (WCITY).</summary>
        public static int Next(int from) => from == 4 ? -1 : NextAfterTunnel[from];

        /// <summary>The campaign order from the first district: KCITY, PCITY, CITY, JCITY, WCITY.</summary>
        public static IReadOnlyList<int> Order()
        {
            var r = new List<int>();
            for (int d = FirstDistrict; d >= 0; d = Next(d)) r.Add(d);
            return r;
        }

        // ---------- The tunnel exit (block script 6, 0x3FCE0; DECOMP_LOG "the tunnel exit") ----------
        /// <summary>SCITY block 7 runs block script 6 (DS:AE20 list for SCITY = (7, 6); script table DS:A96C + 4·script). The
        /// script counts while the cab's own cell is block <see cref="TunnelExitCabBlock"/> (DS:37B0 = 8), resets otherwise, and
        /// raises the "leave the tunnel" request (DS:380C = 4) once the count passes <see cref="TunnelExitCount"/>. The count
        /// steps once per DS:F792 frames (1/12 s rounded to whole frames: every frame at 20 fps, about 7.4 s; Likely,
        /// the stepper at 0x41100).</summary>
        public const int TunnelExitCabBlock = 8, TunnelExitCount = 0x94;

        // ---------- Bays (check_enter_bay 0x26514; table DS:625C) ----------
        public enum BayType { None = 0, Repair = 1, Weapons = 3, Exit = 4 }
        public readonly struct Bay
        {
            public Bay(int bank, int image, BayType type) { Bank = bank; Image = image; Type = type; }
            /// <summary>Index into DistrictInfo.Banks (the EXE's own wall-bank order) and frame, as MeshFace.Bank/Image.</summary>
            public int Bank { get; }
            public int Image { get; }
            public BayType Type { get; }
        }

        const int DataObject = 0x7D600;
        static int Word(byte[] exe, int ds) => (short)(exe[DataObject + ds] | exe[DataObject + ds + 1] << 8);
        static int Pointer(byte[] exe, int ds) => BitConverter.ToInt32(exe, DataObject + ds) & 0xFFFFF; // data pointers are DS offsets

        static void CheckExe(byte[] exe)
        {
            if (exe == null || exe.Length < DataObject + 0xB000) throw new FormatException("SKIPIT.EXE: too short for the campaign tables (data object at 0x7D600)");
        }

        /// <summary>DS:625C[district]: (bank, image, type) triples, 99 ends. SCITY has none.</summary>
        public static Bay[] ReadBays(byte[] exe, int district)
        {
            CheckExe(exe);
            if (district < 0 || district > Tunnel) throw new ArgumentOutOfRangeException(nameof(district));
            int p = Pointer(exe, 0x625C + 4 * district);
            var r = new List<Bay>();
            for (int k = 0; k < 32; k++)
            {
                int bank = Word(exe, p + 6 * k);
                if (bank == 99) break;
                r.Add(new Bay(bank, Word(exe, p + 6 * k + 2), (BayType)Word(exe, p + 6 * k + 4)));
            }
            return r.ToArray();
        }

        /// <summary>The wall faces of a district that are bays (MeshFace.Bank/Image matching the table), with their type.</summary>
        public static List<(MeshFace Face, BayType Type)> BayFaces(IEnumerable<MeshFace> faces, Bay[] bays)
        {
            var r = new List<(MeshFace, BayType)>();
            foreach (var f in faces)
            {
                if (f.Kind != FaceKind.Wall) continue;
                foreach (var b in bays) if (b.Bank == f.Bank && b.Image == f.Image) { r.Add((f, b.Type)); break; }
            }
            return r;
        }

        // ---------- The exit screen (run_exit_password_screen 0x12D04; strings DS:411C) ----------
        /// <summary>DS:411C: the exit screen's message pointers; the passwords follow at index 8 (DS:413C).</summary>
        public enum ExitText { Welcome = 0, EnterPassword = 1, Aborted = 2, TunnelOpened = 3, TwoLeft = 4, FinalAttempt = 5, Tampering = 6, ExternalAccess = 7 }
        public const int MaxPasswordLength = 40, Attempts = 3;

        static string ReadString(byte[] exe, int ds)
        {
            var sb = new StringBuilder();
            for (int i = DataObject + ds; i < exe.Length && exe[i] != 0 && sb.Length < 80; i++) sb.Append((char)exe[i]);
            return sb.ToString().Trim();
        }

        /// <summary>One of the exit screen's messages, trimmed (the EXE pads them with spaces).</summary>
        public static string Text(byte[] exe, ExitText which) { CheckExe(exe); return ReadString(exe, Pointer(exe, 0x411C + 4 * (int)which)); }

        /// <summary>The district's exit password (DS:413C[district]); see <see cref="PasswordMatches"/>.</summary>
        public static string Password(byte[] exe, int district)
        {
            CheckExe(exe);
            if (district < 0 || district >= Districts) throw new ArgumentOutOfRangeException(nameof(district));
            return ReadString(exe, Pointer(exe, 0x413C + 4 * district));
        }

        /// <summary>compare_exit_password (0x13374): true once every character of the password matches the start of the typed
        /// buffer, so extra characters after it still pass. The screen's key table (DS:4160) only types capitals, digits and
        /// space, so the case never matters in practice: we compare upper-cased. At most 40 characters can be typed.</summary>
        public static bool PasswordMatches(string typed, string password) =>
            typed != null && password != null && typed.Length <= MaxPasswordLength &&
            typed.ToUpperInvariant().StartsWith(password.ToUpperInvariant(), StringComparison.Ordinal);

        /// <summary>
        /// Codes accepted on top of the EXE's password, matched whole and case-blind (user request, 2026-11-27):
        /// <list type="bullet">
        /// <item>One numeric "international" code per district, from a list the user found online (levels 2–5 and End = the
        /// exits of KCITY, PCITY, CITY, JCITY, WCITY in campaign order). UNVERIFIED: neither known build has them (the CD's
        /// SKIPIT.EXE and the DOS Q.EXE hold only the five text passwords, and compare_exit_password checks only that table).</item>
        /// <item>WCITY also takes the widely copied "... CITY IS A ..." version and the review's "SITY" typo, kept as an easter
        /// egg (docs/BACKLOG.md B3/G8).</item>
        /// </list>
        /// Indexed by district: CITY, KCITY, PCITY, JCITY, WCITY.
        /// </summary>
        public static readonly string[][] AlsoAccepted =
        {
            new[] { "54185654" },
            new[] { "98645782" },
            new[] { "89962254" },
            new[] { "92146125" },
            new[] { "33289642", "KEMO CITY IS A NICE PLACE TO VISIT", "KEMO SITY A NICE PLACE TO VISIT" },
        };

        /// <summary>Whether <paramref name="typed"/> opens <paramref name="district"/>'s exit: the EXE's password (prefix rule) or,
        /// matched whole and case-blind, one of <see cref="AlsoAccepted"/> or <paramref name="extra"/> (user-supplied codes).</summary>
        public static bool Accepts(string typed, string password, int district, IEnumerable<string> extra = null)
        {
            if (PasswordMatches(typed, password)) return true;
            if (typed == null) return false;
            string t = typed.Trim();
            bool Same(string s) => !string.IsNullOrWhiteSpace(s) && string.Equals(t, s.Trim(), StringComparison.OrdinalIgnoreCase);
            if (district >= 0 && district < AlsoAccepted.Length) foreach (var s in AlsoAccepted[district]) if (Same(s)) return true;
            if (extra != null) foreach (var s in extra) if (Same(s)) return true;
            return false;
        }

        /// <summary>The screen's reply after a wrong password: tries left 2 → TwoLeft, 1 → FinalAttempt, 0 → Tampering (the
        /// screen closes; process_exit_password_input 0x1317C shows no other penalty).</summary>
        public static ExitText AfterWrong(int wrongSoFar) => wrongSoFar <= 1 ? ExitText.TwoLeft : wrongSoFar == 2 ? ExitText.FinalAttempt : ExitText.Tampering;
    }

    /// <summary>The exit gate's password screen (run_exit_password_screen 0x12D04, process_exit_password_input 0x1317C) as a
    /// state machine: 3 tries, then the screen closes; Escape aborts.</summary>
    public sealed class ExitGate
    {
        readonly string password;
        readonly int district;
        readonly string[] extra;
        readonly bool locked;
        /// <param name="district">For the built-in extra spellings (-1 = none).</param>
        /// <param name="extra">Codes the player supplied for this district (e.g. international releases).</param>
        /// <param name="locked">"Passwords must be earned" (our design, user request): every code is refused, as a wrong
        /// try, until the district's password has been unlocked in play.</param>
        public ExitGate(string password, int district = -1, IEnumerable<string> extra = null, bool locked = false)
        {
            this.password = password ?? throw new ArgumentNullException(nameof(password));
            this.district = district;
            this.extra = extra != null ? new List<string>(extra).ToArray() : new string[0];
            this.locked = locked;
        }
        public int Wrong { get; private set; }
        public bool Open { get; private set; }
        public bool Closed { get; private set; }
        /// <summary>The message the screen shows now.</summary>
        public Campaign.ExitText Message { get; private set; } = Campaign.ExitText.EnterPassword;

        public Campaign.ExitText Submit(string typed, bool lastDistrict)
        {
            if (Open || Closed) return Message;
            if (!locked && Campaign.Accepts(typed, password, district, extra)) { Open = true; return Message = lastDistrict ? Campaign.ExitText.ExternalAccess : Campaign.ExitText.TunnelOpened; }
            Wrong++;
            Message = Campaign.AfterWrong(Wrong);
            if (Wrong >= Campaign.Attempts) Closed = true;
            return Message;
        }

        public void Abort() { if (!Open) { Closed = true; Message = Campaign.ExitText.Aborted; } }
    }

    /// <summary>The SCITY tunnel exit (block script 6): count while the cab's cell is block 8, reset otherwise; leave once
    /// the count passes 0x94.</summary>
    public sealed class TunnelExitCounter
    {
        public int Count { get; private set; }
        /// <summary>One stepper tick with the cab's current cell block; true when the tunnel is left.</summary>
        public bool Step(int cabBlock)
        {
            if (cabBlock != Campaign.TunnelExitCabBlock) { Count = 0; return false; }
            Count = Math.Min(Count + 1, 255);
            return Count > Campaign.TunnelExitCount;
        }
        public void Reset() => Count = 0;
    }
}
