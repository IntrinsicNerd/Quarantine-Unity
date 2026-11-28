using System;
using System.IO;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 28 saves, OUR DESIGN (the original's .GAM import is skipped: no occupied original save to verify its layout). A
    /// save is a JSON of <see cref="CampaignState"/> with the cab's integrity, one file per slot: <see cref="Auto"/> (written on
    /// every district entry by <see cref="CampaignDirector"/>) and three manual slots (pause ▸ Save / Load).
    /// </summary>
    public static class CampaignSaves
    {
        public const string Auto = "auto";
        public static readonly string[] Slots = { Auto, "1", "2", "3" };

        static string folder;
        /// <summary>Application.persistentDataPath/Saves. shortcut: batch mode (the test harnesses) uses a temp folder so test runs
        /// never touch the player's saves; give it a command-line switch if a batch ever needs the real ones.</summary>
        public static string Folder
        {
            get => folder ??= Application.isBatchMode ? Path.Combine(Path.GetTempPath(), "QuarantineTestSaves") : Path.Combine(Application.persistentDataPath, "Saves");
            set => folder = value;
        }

        public static string PathOf(string slot) => Path.Combine(Folder, $"save_{slot}.json");
        public static bool Exists(string slot) => File.Exists(PathOf(slot));
        public static bool Any => Newest() != null;

        /// <summary>Set by a load: the next <see cref="CampaignDirector"/> puts the saved integrity on the cab.</summary>
        static bool restoreIntegrity;
        public static bool TakeRestore() { bool r = restoreIntegrity; restoreIntegrity = false; return r; }

        /// <summary>Writes the running campaign to a slot (temp file, then replace, so a crash mid-write keeps the old save).</summary>
        public static bool Save(string slot, float integrity)
        {
            var s = CampaignState.Current;
            if (s == null) return false;
            try
            {
                s.integrity = Mathf.Clamp(integrity, 0, 100);
                Directory.CreateDirectory(Folder);
                string path = PathOf(slot), tmp = path + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(s, true));
                if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
                return true;
            }
            catch (Exception e) { Debug.LogWarning($"Quarantine: could not save slot {slot}: {e.Message}"); return false; }
        }

        /// <summary>Reads a slot without touching the running campaign; null if it is missing or not a valid save.</summary>
        public static CampaignState Read(string slot)
        {
            try
            {
                if (!Exists(slot)) return null;
                var s = JsonUtility.FromJson<CampaignState>(File.ReadAllText(PathOf(slot)));
                bool ok = s != null && s.district >= 0 && s.district < Formats.Campaign.Districts
                          && s.jobProgress?.Length == Formats.Campaign.Districts && s.passwordKnown?.Length == Formats.Campaign.Districts
                          && s.weaponItem?.Length == 6 && s.weaponAmmo?.Length == 6 && s.repairStock?.Length == 4;
                if (!ok) { Debug.LogWarning($"Quarantine: save slot {slot} is not a valid save; ignored"); return null; }
                if (!(s.integrity > 0 && s.integrity <= 100)) s.integrity = 100; // a save at 0 would load a wreck that never explodes
                return s;
            }
            catch (Exception e) { Debug.LogWarning($"Quarantine: save slot {slot} unreadable: {e.Message}"); return null; }
        }

        /// <summary>The slot written last, or null.</summary>
        public static string Newest()
        {
            string best = null; var t = DateTime.MinValue;
            foreach (var slot in Slots)
                if (Exists(slot) && File.GetLastWriteTimeUtc(PathOf(slot)) > t) { t = File.GetLastWriteTimeUtc(PathOf(slot)); best = slot; }
            return best;
        }

        /// <summary>Makes a slot the running campaign (its integrity goes on the cab when the district starts). No scene load.</summary>
        public static bool Resume(string slot)
        {
            var s = slot != null ? Read(slot) : null;
            if (s == null) return false;
            CampaignState.Use(s);
            restoreIntegrity = true;
            return true;
        }

        /// <summary>Resumes a slot and loads its district.</summary>
        public static bool Load(string slot)
        {
            if (!Resume(slot)) return false;
            FreeRoam.Go(CampaignState.Current.Stem);
            return true;
        }

        /// <summary>One line for the Save / Load page.</summary>
        public static string Describe(string slot)
        {
            string name = slot == Auto ? "Autosave" : "Slot " + slot;
            var s = Read(slot);
            if (s == null) return name + ": empty";
            return $"{name}: {s.Stem}{(s.inTunnel ? " (tunnel)" : "")}, cash {s.cash}, job {s.jobProgress[s.district] & 0x7F}, " +
                   $"cab {Mathf.RoundToInt(s.integrity)}%  ·  {File.GetLastWriteTime(PathOf(slot)):yyyy-MM-dd HH:mm}";
        }
    }
}
