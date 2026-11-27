using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Quarantine.Formats;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 21 batch checks, edit mode, no game data: -executeMethod Quarantine.Editor.MusicTest.RunBatch [-out log.txt].
    /// A fake library (generated WAV tones in a temp folder + a fake cue/bin with 3 audio tracks) drives the order logic;
    /// then a settings round trip and the legacy musicSource migration under a test prefix; then, if a real cue is found,
    /// the CD tracks are listed and PCM is read from track 02.
    /// </summary>
    public static class MusicTest
    {
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            string dir = Path.Combine(Path.GetTempPath(), "QuarantineMusicTest");
            GameObject go = null;
            void Check(bool ok, string what) { pass &= ok; log.AppendLine((ok ? "ok   " : "FAIL ") + what); }
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                string folder = Path.Combine(dir, "own"), cue = Path.Combine(dir, "fake.cue");
                string F = "file:" + folder + Path.DirectorySeparatorChar; // keys are full paths
                string K(string list) => list.Replace("file:", F); // K("cd:02,file:tone1.wav") -> full-path keys
                Directory.CreateDirectory(folder);
                for (int i = 1; i <= 4; i++) WriteTone(Path.Combine(folder, $"tone{i}.wav"), 220 * i);
                File.WriteAllText(Path.Combine(folder, "notes.txt"), "not music");
                File.WriteAllBytes(Path.Combine(dir, "data.iso"), new byte[2048]);
                File.WriteAllBytes(Path.Combine(dir, "audio.bin"), new byte[225 * CueSheet.SectorBytes]); // 3 tracks of 75 sectors (1 s)
                File.WriteAllText(cue, "FILE \"data.iso\" BINARY\n  TRACK 01 MODE1/2048\n    INDEX 01 00:00:00\nFILE \"audio.bin\" BINARY\n" +
                    "  TRACK 02 AUDIO\n    INDEX 01 00:00:00\n  TRACK 03 AUDIO\n    INDEX 01 00:01:00\n  TRACK 04 AUDIO\n    INDEX 01 00:02:00\n");

                // Library
                var lib = MusicLibrary.Build(true, cue, true, new[] { folder }, 1);
                string keys = string.Join(",", lib.Tracks.Select(t => t.Key));
                log.AppendLine("library: " + keys + "   status: " + lib.Status);
                Check(keys == K("cd:02,cd:03,cd:04,file:tone1.wav,file:tone2.wav,file:tone3.wav,file:tone4.wav"), "combined library: 3 CD tracks then 4 files, .txt skipped");
                Check(Math.Abs(lib.Tracks[0].Seconds - 1) < 1e-6, $"CD track length {lib.Tracks[0].Seconds:0.###} s");

                var s = new GameSettings();
                s.musicExcluded.AddRange(new[] { "cd:03", K("file:tone2.wav") });
                var playable = lib.Tracks.Where(t => !s.musicExcluded.Contains(t.Key)).Select(t => t.Key).ToList();

                // In order (wraps, skips excluded)
                string order = string.Join(",", Enumerable.Range(0, 7).Select(_ => lib.Next(s, false).Key));
                Check(order == K("cd:02,cd:04,file:tone1.wav,file:tone3.wav,file:tone4.wav,cd:02,cd:04"), "in order: " + order);

                // Shuffle: every playable track once per cycle, excluded never, no repeat across cycles (50 seeds x 20 cycles)
                s.musicShuffle = true;
                bool once = true, never = true, noRepeat = true, varied = false;
                string firstCycle = null;
                for (int seed = 1; seed <= 50; seed++)
                {
                    var l = MusicLibrary.Build(true, cue, true, new[] { folder }, seed);
                    string prev = null;
                    for (int c = 0; c < 20; c++)
                    {
                        var cyc = Enumerable.Range(0, playable.Count).Select(_ => l.Next(s, false).Key).ToList();
                        once &= cyc.OrderBy(k => k).SequenceEqual(playable.OrderBy(k => k));
                        never &= !cyc.Any(s.musicExcluded.Contains);
                        noRepeat &= cyc[0] != prev && cyc.Zip(cyc.Skip(1), (a, b) => a != b).All(x => x);
                        prev = cyc[cyc.Count - 1];
                        string joined = string.Join(",", cyc);
                        if (firstCycle == null) firstCycle = joined; else if (joined != firstCycle) varied = true;
                    }
                }
                Check(once, "shuffle: every non-excluded track exactly once per cycle");
                Check(never, "shuffle: excluded tracks never play");
                Check(noRepeat, "shuffle: no immediate repeat, also across cycles");
                Check(varied, "shuffle: cycles differ (it is really shuffled)");

                // Queue plays first and in order, then the normal order resumes
                s.musicShuffle = false;
                lib = MusicLibrary.Build(true, cue, true, new[] { folder }, 1);
                lib.Next(s, false); // cd:02 playing
                foreach (var k in new[] { K("file:tone4.wav"), "cd:04", K("file:tone1.wav") }) lib.Queue.Add(lib.Tracks.First(t => t.Key == k));
                string q = string.Join(",", Enumerable.Range(0, 4).Select(_ => lib.Next(s, false).Key));
                Check(q == K("file:tone4.wav,cd:04,file:tone1.wav,file:tone3.wav") && lib.Queue.Count == 0, "queue first, in order, then normal order: " + q);

                // Repeat one, previous
                s.musicRepeatOne = true;
                Check(lib.Next(s, false).Key == K("file:tone3.wav"), "repeat one: track end replays the current track");
                Check(lib.Next(s, true).Key == K("file:tone4.wav"), "repeat one: C still moves on");
                Check(lib.Previous()?.Key == K("file:tone3.wav"), "previous (X) goes back one");
                s.musicRepeatOne = false;

                // Live source toggles rebuild the player's library, the queue carries over
                go = new GameObject("MusicTest");
                var player = go.AddComponent<MusicPlayer>();
                s = new GameSettings { cdPath = cue, musicFolders = new List<MusicFolder> { new MusicFolder { path = folder } }, musicOriginal = true, musicCustom = false };
                player.Sync(s);
                int cdOnly = player.Library.Tracks.Count;
                s.musicCustom = true; player.Sync(s);
                int both = player.Library.Tracks.Count;
                player.Enqueue(player.Library.Tracks.First(t => t.Key == K("file:tone3.wav")));
                s.musicOriginal = false; player.Sync(s);
                int filesOnly = player.Library.Tracks.Count;
                bool queueKept = player.Library.Queue.Count == 1 && player.Library.Queue[0].Key == K("file:tone3.wav");
                s.musicCustom = false; player.Sync(s);
                int none = player.Library.Tracks.Count;
                Check(cdOnly == 3 && both == 7 && filesOnly == 4 && none == 0, $"live toggles rebuild: CD {cdOnly}, both {both}, files {filesOnly}, off {none}");
                Check(queueKept, "queue survives a rebuild");
                log.AppendLine("both off status: " + player.Status);

                // Several custom folders: same file name in two albums, subfolders scanned, overlaps listed once, off = not played
                string album2 = Path.Combine(dir, "album2");
                Directory.CreateDirectory(album2);
                WriteTone(Path.Combine(album2, "tone1.wav"), 1100);
                int Files(params string[] fs) => MusicLibrary.Build(false, null, true, fs, 1).Tracks.Count;
                int two = Files(folder, album2), parent = Files(dir), overlap = Files(dir, folder, album2);
                Check(two == 5 && parent == 5 && overlap == 5, $"folders: two albums {two}, parent with subfolders {parent}, overlapping {overlap} (want 5 each)");
                s.musicCustom = true; s.musicFolders.Add(new MusicFolder { path = album2 }); player.Sync(s);
                int withAlbum = player.Library.Tracks.Count;
                s.musicFolders[1].enabled = false; player.Sync(s);
                int albumOff = player.Library.Tracks.Count;
                s.musicFolders.RemoveAt(0); s.musicFolders[0].enabled = true; player.Sync(s);
                int onlyAlbum = player.Library.Tracks.Count;
                Check(withAlbum == 5 && albumOff == 4 && onlyAlbum == 1, $"folder toggle/remove rebuild live: both {withAlbum}, album off {albumOff}, first removed {onlyAlbum}");

                pass &= SettingsRoundTrip(log);
                pass &= RealCd(log);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                try { Directory.Delete(dir, true); } catch { }
            }
            log.AppendLine(pass ? "MUSIC TEST PASS" : "MUSIC TEST FAIL");
            string outPath = BatchArgs.Get("-out");
            if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, log.ToString());
            if (pass) Debug.Log(log.ToString()); else Debug.LogError(log.ToString());
            EditorApplication.Exit(pass ? 0 : 1);
        }

        static bool SettingsRoundTrip(StringBuilder log)
        {
            const string prefix = "QuarantineMusicTest.";
            bool pass;
            try
            {
                var s = GameSettings.Load(prefix);
                s.musicOriginal = false; s.musicCustom = true; s.musicShuffle = true; s.musicRepeatOne = true;
                s.musicExcluded = new List<string> { "cd:05", "file:my song.ogg" };
                s.Save();
                var r = GameSettings.Load(prefix);
                pass = JsonUtility.ToJson(s) == JsonUtility.ToJson(r) && !r.musicOriginal && r.musicCustom && r.musicShuffle && r.musicRepeatOne
                       && r.musicExcluded.SequenceEqual(new[] { "cd:05", "file:my song.ogg" });
                log.AppendLine((pass ? "ok   " : "FAIL ") + "settings round trip: " + JsonUtility.ToJson(r).Split(new[] { "\"musicSource\"" }, StringSplitOptions.None).Last().Split(new[] { "\"radarRange\"" }, StringSplitOptions.None)[0]);
                // Saved before step 21: only musicSource (0 Off, 1 CD, 2 Folder), no toggles
                foreach (var (src, orig, custom) in new[] { (MusicSource.Off, false, false), (MusicSource.CD, true, false), (MusicSource.Folder, false, true) })
                {
                    PlayerPrefs.SetString(prefix + "Settings", $"{{\"musicVolume\":0.5,\"musicSource\":{(int)src}}}");
                    var m = GameSettings.Load(prefix);
                    bool ok = m.musicOriginal == orig && m.musicCustom == custom;
                    pass &= ok;
                    log.AppendLine((ok ? "ok   " : "FAIL ") + $"migration musicSource={src} -> original {m.musicOriginal}, custom {m.musicCustom}");
                }
                // Saved with the single musicFolder field: it becomes the first entry of the folder list
                PlayerPrefs.SetString(prefix + "Settings", "{\"musicOriginal\":true,\"musicCustom\":true,\"musicFolder\":\"D:\\\\Music\"}");
                var mf = GameSettings.Load(prefix);
                bool movedOk = mf.musicFolders.Count == 1 && mf.musicFolders[0].path == @"D:\Music" && mf.musicFolders[0].enabled && mf.musicFolder == "";
                pass &= movedOk;
                log.AppendLine((movedOk ? "ok   " : "FAIL ") + $"migration musicFolder -> musicFolders [{string.Join(",", mf.musicFolders.Select(f => f.path))}]");
                bool untouched =!PlayerPrefs.GetString(GameSettings.DefaultPrefix + "Settings", "").Contains("my song.ogg");
                pass &= untouched;
                log.AppendLine((untouched ? "ok   " : "FAIL ") + "user prefs untouched");
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            finally { PlayerPrefs.DeleteKey(prefix + "Settings"); PlayerPrefs.Save(); }
            return pass;
        }

        /// <summary>The real CD path: %QUARANTINE_CD_DIR% or the known dump folder. Absent = skipped, not failed.</summary>
        static bool RealCd(StringBuilder log)
        {
            string cue = MusicPlayer.FindCue(null) ?? MusicPlayer.FindCue(@"C:\Games\Quarantine_work\cdimage");
            if (cue == null) { log.AppendLine("skip real CD: no cue (QUARANTINE_CD_DIR unset, C:\\Games\\Quarantine_work\\cdimage absent)"); return true; }
            var lib = MusicLibrary.Build(true, cue, false, null);
            var t = lib.Tracks.FirstOrDefault();
            bool ok = t != null && t.Key == "cd:02";
            int peak = 0;
            if (ok)
                using (var f = new FileStream(t.Cd.File, FileMode.Open, FileAccess.Read))
                {
                    var buf = new byte[CueSheet.SampleRate * 4];
                    f.Position = t.Cd.Offset + Math.Min(t.Cd.Length / 2, 30L * CueSheet.SampleRate * 4) / 4 * 4; // 30 s in
                    int n = f.Read(buf, 0, buf.Length);
                    for (int i = 0; i + 1 < n; i += 2) peak = Math.Max(peak, Math.Abs((int)(short)(buf[i] | buf[i + 1] << 8)));
                }
            ok &= peak > 1000;
            log.AppendLine((ok ? "ok   " : "FAIL ") + $"real CD {cue}: {lib.Tracks.Count} tracks, {lib.Tracks.Sum(x => x.Seconds) / 60:0.0} min, track 02 PCM peak {peak}");
            return ok;
        }

        static void WriteTone(string path, int hz)
        {
            const int rate = 22050; int n = rate / 5;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + n * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(n * 2);
                for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * hz * i / rate) * 8000));
            }
        }
    }
}
