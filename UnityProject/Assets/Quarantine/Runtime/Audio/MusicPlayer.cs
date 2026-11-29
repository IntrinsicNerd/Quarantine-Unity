using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Quarantine.Formats;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Quarantine
{
    public enum MusicSource { Off, CD, Folder } // legacy setting (before step 21), still read by GameSettings' migration

    /// <summary>
    /// Step 21 jukebox library and play order, plain C# so MusicTest drives it without audio. The library is the CD's audio
    /// tracks (keys "cd:02") then the custom folders' files ("file:<full path>"). Order: queue first, then Repeat one / In order /
    /// Shuffle (each playable track once per cycle, never the same track twice in a row across cycles).
    /// </summary>
    public sealed class MusicLibrary
    {
        public sealed class Track
        {
            public string Key = "", Title = "", Source = "";
            public double Seconds;            // 0 = unknown (own files: known once played)
            public CueSheet.AudioTrack Cd;   // CD track, else File
            public string File = "";
        }

        public readonly List<Track> Tracks = new List<Track>();
        public readonly List<Track> Queue = new List<Track>();
        public readonly List<Track> History = new List<Track>();
        public string Status = "off";
        public Track Current => History.Count > 0 ? History[History.Count - 1] : null;

        readonly System.Random rng;
        List<Track> cycle = new List<Track>();
        int cyclePos;

        public MusicLibrary(int seed = 0) { rng = seed == 0 ? new System.Random() : new System.Random(seed); }

        public static MusicLibrary Build(bool cd, string cue, bool custom, IEnumerable<string> folders, int seed = 0)
        {
            var lib = new MusicLibrary(seed);
            var status = new List<string>();
            if (cd)
            {
                try
                {
                    if (cue == null) status.Add("no .cue found: set the CD image folder (needs a BIN/CUE dump with the audio tracks; an .iso has none)");
                    else
                    {
                        var t = CueSheet.ReadAudioTracks(cue).Where(a => System.IO.File.Exists(a.File) && a.Length > 0).ToList();
                        foreach (var a in t)
                            lib.Tracks.Add(new Track { Key = $"cd:{a.Number:00}", Title = $"Track {a.Number:00}", Source = "CD", Seconds = a.Seconds, Cd = a });
                        status.Add(t.Count > 0 ? $"CD: {t.Count} tracks from {cue}" : $"{cue} has no audio tracks");
                    }
                }
                catch (Exception e) { status.Add("CD off: " + e.Message); }
            }
            if (custom)
            {
                // Keyed by full path: two albums can both have "01 Intro.mp3". Nested or repeated folders are listed once.
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int dirs = 0, missing = 0;
                foreach (var folder in folders ?? Enumerable.Empty<string>())
                {
                    if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) { missing++; continue; }
                    dirs++;
                    string[] files;
                    try { files = Directory.GetFiles(Path.GetFullPath(folder), "*", SearchOption.AllDirectories); }
                    catch (Exception e) { status.Add($"'{folder}': {e.Message}"); continue; }
                    foreach (var f in files.Where(f => MusicPlayer.AudioTypeOf(f) != AudioType.UNKNOWN).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                        if (seen.Add(f))
                            lib.Tracks.Add(new Track { Key = "file:" + f, Title = Path.GetFileNameWithoutExtension(f), Source = "File", File = f });
                }
                status.Add(seen.Count > 0 ? $"custom: {seen.Count} files in {dirs} folder(s)" : dirs == 0 ? "custom: no folders (Settings > Audio > Add folder)" : "custom: no .ogg/.wav/.mp3 files in the folders");
                if (missing > 0) status.Add($"{missing} folder(s) not found");
            }
            lib.Status = status.Count > 0 ? string.Join("; ", status) : "off (both music sources are off)";
            return lib;
        }

        public bool Playable(Track t, GameSettings s) => !s.musicExcluded.Contains(t.Key);

        /// <summary>The next track to play, or null when nothing is playable. <paramref name="manual"/> = the player skipped (C), so Repeat one moves on.</summary>
        public Track Next(GameSettings s, bool manual)
        {
            Track t = null;
            if (Queue.Count > 0) { t = Queue[0]; Queue.RemoveAt(0); }
            else if (s.musicRepeatOne && !manual && Current != null && Playable(Current, s)) t = Current;
            else if (s.musicShuffle) t = NextShuffled(s);
            else
            {
                int at = Current == null ? -1 : Tracks.IndexOf(Current);
                for (int i = 1; i <= Tracks.Count && t == null; i++)
                {
                    var c = Tracks[((at + i) % Tracks.Count + Tracks.Count) % Tracks.Count];
                    if (Playable(c, s)) t = c;
                }
            }
            if (t != null) Played(t);
            return t;
        }

        Track NextShuffled(GameSettings s)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                while (cyclePos < cycle.Count)
                {
                    var c = cycle[cyclePos++];
                    if (Tracks.Contains(c) && Playable(c, s)) return c;
                }
                // New cycle: Fisher-Yates over the playable tracks; swap the first away if it is the one that just played.
                cycle = Tracks.Where(x => Playable(x, s)).ToList();
                for (int i = cycle.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (cycle[i], cycle[j]) = (cycle[j], cycle[i]); }
                if (cycle.Count > 1 && cycle[0] == Current) (cycle[0], cycle[cycle.Count - 1]) = (cycle[cycle.Count - 1], cycle[0]);
                cyclePos = 0;
            }
            return null;
        }

        /// <summary>The track before the current one (X), or null at the start of the history.</summary>
        public Track Previous()
        {
            if (History.Count < 2) return null;
            History.RemoveAt(History.Count - 1);
            return Current;
        }

        public void Played(Track t) { if (t != Current) History.Add(t); if (History.Count > 200) History.RemoveAt(0); }

        /// <summary>After a live rebuild: keep the queue (by key) and the now-playing track so Next carries on from it.</summary>
        public void CarryOver(MusicLibrary old)
        {
            foreach (var q in old.Queue) { var t = Tracks.FirstOrDefault(x => x.Key == q.Key); if (t != null) Queue.Add(t); }
            var cur = old.Current == null ? null : Tracks.FirstOrDefault(x => x.Key == old.Current.Key);
            if (cur != null) { cur.Seconds = Math.Max(cur.Seconds, old.Current!.Seconds); History.Add(cur); }
        }
    }

    /// <summary>
    /// Music like the original: the CD's Red Book tracks, streamed straight from the player's cue/bin image (nothing is ripped
    /// or shipped), starting at track 02 and then playing on in order as SKIPIT does at New Game (0x1044E/0x10453, Seabrook README),
    /// and/or the player's own folder of .ogg/.wav/.mp3 files (BACKLOG Q8). Step 21: both sources in one library, shuffle,
    /// repeat one, exclusions and a queue (<see cref="MusicLibrary"/>). C = next track like the original, X = previous. On the Player prefab.
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        public PlayerRig rig;

        AudioSource source;
        string loadedKey;
        FileStream cdStream;
        long cdStart, cdPos, cdEnd;
        readonly object cdLock = new object();
        bool loading;
        float retryAt;
        public MusicLibrary Library { get; private set; } = new MusicLibrary();
        /// <summary>Bumped when the library is rebuilt or the queue changes, so the Music page knows to redraw.</summary>
        public int Version { get; private set; }
        public string Status => Library.Status;
        public string NowPlaying { get; private set; } = "";

        /// <summary>The cue sheet to use: the settings path (a .cue file or a folder holding one), else %QUARANTINE_CD_DIR%.</summary>
        public static string FindCue(string setting)
        {
            foreach (var p in new[] { setting, Environment.GetEnvironmentVariable("QUARANTINE_CD_DIR") })
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                if (File.Exists(p) && p.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) return p;
                if (Directory.Exists(p)) { var c = Directory.GetFiles(p, "*.cue").FirstOrDefault(); if (c != null) return c; }
            }
            return null;
        }

        void Start()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
            source = gameObject.AddComponent<AudioSource>();
            source.spatialBlend = 0; source.playOnAwake = false;
        }

        void OnDestroy() { lock (cdLock) { cdStream?.Dispose(); cdStream = null; } }

        void Update()
        {
            if (rig == null || source == null) return;
            var s = rig.Settings;
            bool own = Library.Current != null && Library.Current.Source == "File";
            source.volume = s.musicVolume * (own ? s.customMusicVolume : 1f) * (rig.MenuOpen ? 0.3f : 1f); // ducked while paused
            Sync(s);
            if (Library.Tracks.Count == 0 || loading) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (!rig.MenuOpen && ((kb != null && kb.cKey.wasPressedThisFrame) || (pad != null && pad.dpad.right.wasPressedThisFrame))) Next(s, true); // step 29: d-pad right
            else if (kb != null && !rig.MenuOpen && kb.xKey.wasPressedThisFrame) Previous();
            else if (!source.isPlaying && Application.isFocused && Time.unscaledTime >= retryAt) Next(s, false); // track ended
        }

        /// <summary>Rebuilds the library live when a source toggle or path changed. Public so MusicTest can drive it.</summary>
        public void Sync(GameSettings s)
        {
            var folders = s.musicFolders.Where(f => f.enabled).Select(f => f.path).ToList();
            string key = $"{s.musicOriginal}|{s.cdPath}|{s.musicCustom}|{string.Join("|", folders)}";
            if (key == loadedKey) return;
            loadedKey = key;
            string cue = s.musicOriginal ? FindCue(s.cdPath) : null; // only on a change: it lists a folder
            var old = Library;
            Library = MusicLibrary.Build(s.musicOriginal, cue, s.musicCustom, folders);
            Library.CarryOver(old);
            Version++;
            var cur = Library.Current;
            if (cur == null || !Library.Playable(cur, s)) { StopPlayback(); NowPlaying = ""; retryAt = 0; } // its source went away: move on
        }

        public void Next(GameSettings s, bool manual)
        {
            var t = Library.Next(s, manual);
            if (t == null) { StopPlayback(); NowPlaying = ""; retryAt = Time.unscaledTime + 1f; return; } // all excluded: look again in 1 s
            Play(t);
        }

        public void Previous() { var t = Library.Previous(); if (t != null) Play(t); }

        public void PlayNow(MusicLibrary.Track t) { Library.Played(t); Play(t); }

        public void Enqueue(MusicLibrary.Track t) { Library.Queue.Add(t); Version++; retryAt = 0; }
        public void Dequeue(int i) { Library.Queue.RemoveAt(i); Version++; }
        public void ClearQueue() { Library.Queue.Clear(); Version++; }

        void Play(MusicLibrary.Track t)
        {
            Version++;
            if (source == null) return; // MusicTest: order only, no playback
            if (t.Cd != null) PlayCd(t);
            else StartCoroutine(PlayFile(t));
        }

        void StopPlayback()
        {
            if (source == null) return;
            source.Stop();
            if (source.clip != null) { Destroy(source.clip); source.clip = null; }
        }

        static string Len(double sec) => sec > 0 ? TimeSpan.FromSeconds(sec).ToString(@"m\:ss") : "?:??";
        static string Describe(MusicLibrary.Track t) => t.Cd != null ? $"CD track {t.Cd.Number:00} ({Len(t.Seconds)})" : $"{t.Title} ({Len(t.Seconds)})";

        // ---------- CD: raw 44.1 kHz 16-bit LE stereo, streamed from the BIN ----------
        void PlayCd(MusicLibrary.Track track)
        {
            var t = track.Cd!;
            StopPlayback();
            lock (cdLock)
            {
                cdStream?.Dispose();
                cdStream = new FileStream(t.File, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                cdStart = cdPos = t.Offset; cdEnd = t.Offset + t.Length;
            }
            int frames = (int)(t.Length / 4);
            source.clip = AudioClip.Create($"Track {t.Number:00}", frames, CueSheet.Channels, CueSheet.SampleRate, true, ReadCd, SeekCd);
            source.loop = false;
            source.Play();
            NowPlaying = Describe(track);
        }

        byte[] cdBuf = new byte[0];

        // May run on the audio thread: touches only the stream fields, under the lock.
        void ReadCd(float[] data)
        {
            lock (cdLock)
            {
                int bytes = data.Length * 2;
                if (cdBuf.Length < bytes) cdBuf = new byte[bytes];
                int n = 0;
                if (cdStream != null && cdPos < cdEnd)
                {
                    cdStream.Position = cdPos;
                    n = cdStream.Read(cdBuf, 0, (int)Math.Min(bytes, cdEnd - cdPos));
                    cdPos += n;
                }
                int samples = n / 2;
                for (int i = 0; i < samples; i++) data[i] = (short)(cdBuf[2 * i] | cdBuf[2 * i + 1] << 8) / 32768f;
                Array.Clear(data, samples, data.Length - samples);
            }
        }

        void SeekCd(int frame) { lock (cdLock) cdPos = cdStart + frame * 4L; }

        // ---------- Own folder ----------
        public static AudioType AudioTypeOf(string f)
        {
            switch (Path.GetExtension(f).ToLowerInvariant())
            {
                case ".ogg": return AudioType.OGGVORBIS;
                case ".wav": return AudioType.WAV;
                case ".mp3": return AudioType.MPEG;
                default: return AudioType.UNKNOWN;
            }
        }

        IEnumerator PlayFile(MusicLibrary.Track t)
        {
            loading = true;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(t.File).AbsoluteUri, AudioTypeOf(t.File)))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = true;
                yield return req.SendWebRequest();
                loading = false;
                if (req.result != UnityWebRequest.Result.Success) { NowPlaying = $"could not play {Path.GetFileName(t.File)}: {req.error}"; retryAt = Time.unscaledTime + 1f; yield break; }
                StopPlayback();
                source.clip = DownloadHandlerAudioClip.GetContent(req);
                source.loop = false;
                source.Play();
                if (source.clip.length > 0) t.Seconds = source.clip.length;
                NowPlaying = Describe(t);
                Version++;
            }
        }
    }
}
