using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Sound effects from the original VOCs (read from the player's data folder at runtime, never shipped):
    /// the cab's ENG7.VOC loop pitched like SKIPIT does, quiet 3D engine loops on the nearest AI cars, IMPACT.VOC on impacts and EXPLO1/2.VOC on wrecks (CabDamage),
    /// HORN.VOC from cars the player is blocking, and AARGH*.VOC when pedestrians flee the cab or are run down (at the body). On the Player prefab.
    /// </summary>
    public sealed class QuarantineAudio : MonoBehaviour
    {
        public PlayerRig rig;
        public TrafficSystem traffic;
        [Tooltip("3D engine voices for AI cars (nearest cars get them).")]
        [Range(0, 32)] public int carVoices = 6;
        public float carVoiceRange = 60f;

        /// <summary>SKIPIT 0x4ACA6 (via Seabrook Qwebgpu/driving-audio.js, MIT): 16.16 step = 0x8BA2 + min(350,|v|)·0x745D/350,
        /// played by an 11,000 Hz mixer. v is in velocity units, 8 per m/s (HovercabTuning).</summary>
        public static float EnginePitch(float speedMs, int sampleRate)
        {
            float v = Mathf.Min(350f, Mathf.Abs(speedMs) * 8f);
            float step = 0x8BA2 + Mathf.Floor(v * 0x745D / 350f);
            return step / 65536f * 11000f / sampleRate;
        }

        AudioClip engine, impact, horn;
        readonly List<AudioClip> screams = new List<AudioClip>();
        AudioSource cabEngine, oneShot2D;
        readonly List<AudioSource> voices = new List<AudioSource>();
        readonly List<TrafficSystem.Car> nearest = new List<TrafficSystem.Car>();
        int lastFlees, lastKills;
        AudioClip[] explosions = new AudioClip[2];
        float hornCooldown, impactCooldown;
        public string Status { get; private set; } = "off";

        void Start()
        {
            if (rig == null) rig = GetComponent<PlayerRig>();
            if (traffic == null) traffic = GetComponent<TrafficSystem>();
            GameData g;
            try { g = QuarantinePaths.Open(); }
            catch (Exception e) { Status = "off: " + e.Message; return; }
            engine = Clip(g, "ENG7.VOC"); impact = Clip(g, "IMPACT.VOC"); horn = Clip(g, "HORN.VOC");
            foreach (var n in new[] { "AARGH1.VOC", "AARGH2.VOC", "AARGH3.VOC" }) { var c = Clip(g, n); if (c != null) screams.Add(c); }

            oneShot2D = gameObject.AddComponent<AudioSource>();
            oneShot2D.playOnAwake = false; oneShot2D.spatialBlend = 0;
            if (engine != null)
            {
                cabEngine = gameObject.AddComponent<AudioSource>();
                cabEngine.clip = engine; cabEngine.loop = true; cabEngine.spatialBlend = 0; cabEngine.volume = 0.3f; // driving-audio.js motor gain
                cabEngine.Play();
                for (int i = 0; i < carVoices; i++)
                {
                    var go = new GameObject("Car Engine Voice " + i);
                    go.transform.SetParent(transform, false);
                    var s = go.AddComponent<AudioSource>();
                    s.clip = engine; s.loop = true; s.spatialBlend = 1; s.volume = 0.12f;
                    s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 4; s.maxDistance = carVoiceRange; s.dopplerLevel = 0.5f;
                    s.time = UnityEngine.Random.value * engine.length; // so they don't phase together
                    voices.Add(s);
                }
            }
            // Step 13: impacts (walls and cars, both ways) and wrecks come from CabDamage; the strength scales the volume.
            explosions = new[] { Clip(g, "EXPLO1.VOC"), Clip(g, "EXPLO2.VOC") };
            if (rig.damage != null)
            {
                rig.damage.Hit += s => { if (impact != null && impactCooldown <= 0) { oneShot2D.PlayOneShot(impact, 0.4f + 0.6f * s); impactCooldown = 0.25f; } };
                rig.damage.Wrecked += () => { var c = explosions[UnityEngine.Random.Range(0, 2)] ?? explosions[0] ?? explosions[1]; if (c != null) oneShot2D.PlayOneShot(c, 1f); };
            }
            Status = $"engine {(engine != null ? "ok" : "missing")}, {voices.Count} car voices, {screams.Count} screams";
        }

        void OnDestroy() // runtime clips: a district switch destroys the Player, free them with it
        {
            foreach (var c in screams) Destroy(c);
            if (engine != null) Destroy(engine);
            if (impact != null) Destroy(impact);
            if (horn != null) Destroy(horn);
            foreach (var c in explosions) if (c != null) Destroy(c);
        }

        internal static AudioClip Clip(GameData g, string file)
        {
            if (!g.Has(file)) return null;
            var voc = Voc.Load(g.PathOf(file));
            if (voc.SampleRate <= 0 || voc.Pcm8Unsigned.Length == 0) return null;
            var data = new float[voc.Pcm8Unsigned.Length];
            for (int i = 0; i < data.Length; i++) data[i] = (voc.Pcm8Unsigned[i] - 128) / 128f;
            var clip = AudioClip.Create(file, data.Length, 1, voc.SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void Update()
        {
            if (rig == null || oneShot2D == null) return; // Start bailed: no game data, no sound
            var s = rig.Settings;
            AudioListener.volume = s.masterVolume;
            float sfx = s.effectsVolume;
            Sfx.Volume = sfx;
            oneShot2D.volume = sfx;
            hornCooldown -= Time.deltaTime; impactCooldown -= Time.deltaTime;

            if (cabEngine != null)
            {
                bool driving = rig.mode == PlayerRig.Mode.Cab;
                cabEngine.mute = !driving || rig.MenuOpen;
                cabEngine.pitch = EnginePitch(rig.cab.speed, engine.frequency);
                cabEngine.volume = 0.3f * sfx;
            }

            var listener = rig.cam.transform.position;
            if (traffic != null && traffic.peds != null && traffic.peds.FleeEvents != lastFlees)
            {
                lastFlees = traffic.peds.FleeEvents;
                if (screams.Count > 0 && UnityEngine.Random.value < 0.5f)
                    AudioSource.PlayClipAtPoint(screams[UnityEngine.Random.Range(0, screams.Count)], rig.cab.transform.position, 0.6f * sfx);
            }

            if (traffic != null && traffic.peds != null && traffic.peds.Killed != lastKills)
            {
                lastKills = traffic.peds.Killed; // step 14: always a scream, positional at the body
                if (screams.Count > 0) AudioSource.PlayClipAtPoint(screams[UnityEngine.Random.Range(0, screams.Count)], traffic.peds.LastKillPos + Vector3.up, 0.9f * sfx);
            }

            UpdateCarVoices(listener, sfx);
        }

        /// <summary>Gives the voices to the nearest active cars within range; a car blocked by the player may honk.</summary>
        void UpdateCarVoices(Vector3 listener, float sfx)
        {
            nearest.Clear();
            if (traffic != null && rig.Settings.traffic)
            {
                float r2 = carVoiceRange * carVoiceRange;
                foreach (var c in traffic.cars)
                    if (c.active && (c.pos - listener).sqrMagnitude < r2) nearest.Add(c);
                nearest.Sort((a, b) => (a.pos - listener).sqrMagnitude.CompareTo((b.pos - listener).sqrMagnitude));
            }
            for (int i = 0; i < voices.Count; i++)
            {
                var v = voices[i];
                if (i >= nearest.Count || rig.MenuOpen) { if (v.isPlaying) v.Stop(); continue; }
                var car = nearest[i];
                v.transform.position = car.pos;
                v.pitch = EnginePitch(car.speed, engine.frequency);
                v.volume = 0.12f * sfx;
                if (!v.isPlaying) v.Play();
                // block 3 = the player is in the way (TrafficSystem.Car.block)
                if (car.block == 3 && horn != null && hornCooldown <= 0 && UnityEngine.Random.value < 0.02f)
                {
                    AudioSource.PlayClipAtPoint(horn, car.pos, 0.7f * sfx);
                    hornCooldown = 4f;
                }
            }
        }
    }
}
