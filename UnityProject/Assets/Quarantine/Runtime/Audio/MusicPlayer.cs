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
    public enum MusicSource { Off, CD, Folder }

    /// <summary>
    /// Music like the original: the CD's Red Book tracks, streamed straight from the player's cue/bin image (nothing is ripped
    /// or shipped), starting at track 02 and then playing on in order as SKIPIT does at New Game (0x1044E/0x10453, Seabrook README).
    /// Or the player's own folder of .ogg/.wav/.mp3 files (BACKLOG Q8). C = next track, like the original. On the Player prefab.
    /// </summary>
    public sealed class MusicPlayer : MonoBehaviour
    {
        public PlayerRig rig;

        AudioSource source;
        readonly List<string> folderFiles = new List<string>();
        List<CueSheet.AudioTrack> cdTracks = new List<CueSheet.AudioTrack>();
        int index = -1;
        MusicSource loaded = (MusicSource)(-1);
        string loadedPath;
        FileStream cdStream;
        long cdPos, cdEnd;
        readonly object cdLock = new object();
        bool loading;
        public string Status { get; private set; } = "off";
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
            source.volume = s.musicVolume * (rig.MenuOpen ? 0.3f : 1f); // ducked while paused
            string path = s.musicSource == MusicSource.CD ? s.cdPath : s.musicFolder;
            if (s.musicSource != loaded || path != loadedPath) Reload(s.musicSource, path);
            if (loaded == MusicSource.Off || loading) return;
            if (Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame && !rig.MenuOpen) Next();
            else if (!source.isPlaying && Application.isFocused) Next(); // track ended
        }

        void Reload(MusicSource src, string path)
        {
            loaded = src; loadedPath = path; index = -1; NowPlaying = "";
            source.Stop();
            if (source.clip != null) { Destroy(source.clip); source.clip = null; }
            cdTracks.Clear(); folderFiles.Clear();
            try
            {
                if (src == MusicSource.CD)
                {
                    string cue = FindCue(path);
                    if (cue == null) { Status = "no .cue found: set the CD image folder (needs a BIN/CUE dump with the audio tracks; an .iso has none)"; loaded = MusicSource.Off; return; }
                    cdTracks = CueSheet.ReadAudioTracks(cue).Where(t => File.Exists(t.File) && t.Length > 0).ToList();
                    Status = cdTracks.Count > 0 ? $"CD: {cdTracks.Count} tracks from {cue}" : $"{cue} has no audio tracks";
                }
                else if (src == MusicSource.Folder)
                {
                    if (Directory.Exists(path))
                        folderFiles.AddRange(Directory.GetFiles(path).Where(f => AudioTypeOf(f) != AudioType.UNKNOWN).OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
                    Status = folderFiles.Count > 0 ? $"folder: {folderFiles.Count} files" : $"no .ogg/.wav/.mp3 files in '{path}'";
                }
                else Status = "off";
            }
            catch (Exception e) { Status = "music off: " + e.Message; loaded = MusicSource.Off; }
        }

        public void Next()
        {
            int count = loaded == MusicSource.CD ? cdTracks.Count : folderFiles.Count;
            if (count == 0) { loaded = MusicSource.Off; return; }
            index = (index + 1) % count;
            if (loaded == MusicSource.CD) PlayCd(cdTracks[index]);
            else StartCoroutine(PlayFile(folderFiles[index]));
        }

        // ---------- CD: raw 44.1 kHz 16-bit LE stereo, streamed from the BIN ----------
        void PlayCd(CueSheet.AudioTrack t)
        {
            source.Stop();
            if (source.clip != null) Destroy(source.clip);
            lock (cdLock)
            {
                cdStream?.Dispose();
                cdStream = new FileStream(t.File, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
                cdPos = t.Offset; cdEnd = t.Offset + t.Length;
            }
            int frames = (int)(t.Length / 4);
            source.clip = AudioClip.Create($"Track {t.Number:00}", frames, CueSheet.Channels, CueSheet.SampleRate, true, ReadCd, SeekCd);
            source.loop = false;
            source.Play();
            NowPlaying = $"CD track {t.Number:00} ({TimeSpan.FromSeconds(t.Seconds):m\\:ss})";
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

        void SeekCd(int frame)
        {
            lock (cdLock) { if (index >= 0 && index < cdTracks.Count) cdPos = cdTracks[index].Offset + frame * 4L; }
        }

        // ---------- Own folder ----------
        static AudioType AudioTypeOf(string f)
        {
            switch (Path.GetExtension(f).ToLowerInvariant())
            {
                case ".ogg": return AudioType.OGGVORBIS;
                case ".wav": return AudioType.WAV;
                case ".mp3": return AudioType.MPEG;
                default: return AudioType.UNKNOWN;
            }
        }

        IEnumerator PlayFile(string file)
        {
            loading = true;
            using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, AudioTypeOf(file)))
            {
                ((DownloadHandlerAudioClip)req.downloadHandler).streamAudio = true;
                yield return req.SendWebRequest();
                loading = false;
                if (req.result != UnityWebRequest.Result.Success) { Status = $"could not play {Path.GetFileName(file)}: {req.error}"; yield break; }
                source.Stop();
                if (source.clip != null) Destroy(source.clip);
                source.clip = DownloadHandlerAudioClip.GetContent(req);
                source.loop = false;
                source.Play();
                NowPlaying = Path.GetFileNameWithoutExtension(file);
            }
        }
    }
}
