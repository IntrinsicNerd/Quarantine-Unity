using System;
using System.Collections.Generic;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    /// <summary>
    /// Step 24 (Prompts/24_campaign_foundation.md): runs the campaign inside one district. Added to the Player by PlayerRig
    /// while <see cref="CampaignState.Active"/>.
    /// <list type="bullet">
    /// <item>Bays are wall faces (check_enter_bay 0x26514): touching one whose texture is in the district's bay table raises
    /// its type. Exit (4) opens the password screen; repair (1) and weapons (3) raise <see cref="BayEntered"/> for step 26.</item>
    /// <item>The right password sends the cab into the SCITY access tunnel at the start cell for the district it came from.
    /// Staying in a block-8 cell there for 149 stepper ticks leaves the tunnel for the next district (DS:6DA0), or the
    /// ending from WCITY (Cutscene.PlayEnding, then the title).</item>
    /// <item>Step 28: an autosave on each district entry; a wreck is game over (load the last save or back to the title).</item>
    /// <item>F8: a debug panel (district, cash, job, cooldown, tunnel count; next district, give password, +1000 cash).</item>
    /// </list>
    /// The screens are IMGUI like MapScreen; texts and passwords are read from the player's SKIPIT.EXE at run time.
    /// </summary>
    public sealed class CampaignDirector : MonoBehaviour
    {
        public PlayerRig rig;
        public static CampaignDirector Instance { get; private set; }
        /// <summary>A shop bay was touched (repair or weapons); step 26 opens the shop.</summary>
        public static event Action<Campaign.BayType> BayEntered;

        // ---------- State (tests, debug panel) ----------
        public int District { get; private set; } = -1;
        public bool InTunnel => District == Campaign.Tunnel;
        public string Status { get; private set; } = "not started";
        public int BayFaceCount => bayFaces.Count;
        public Campaign.BayType LastBay { get; private set; }
        public int TunnelCount => tunnel.Count;
        public ExitGate Gate { get; private set; }
        public bool ExitScreenOpen => Gate != null;
        public bool EndingShown { get; private set; }
        /// <summary>Step 28: the cab was wrecked and the game-over pictures are up (time stops); after any key the menu shows
        /// (load the last save or back to the title).</summary>
        public bool GameOverShown { get; private set; }
        /// <summary>The original's cab-destroyed sequence (GAME OVER text and cracks, then FOLDERF5/F6); null until a wreck.</summary>
        public GameOverSequence GameOver { get; private set; }
        string lastSave;

        sealed class BayFace { public Campaign.BayType type; public Vector3 centre, normal, u, v; public float halfU, halfV; }
        readonly List<BayFace> bayFaces = new List<BayFace>();
        readonly TunnelExitCounter tunnel = new TunnelExitCounter();
        byte[] exe;
        MapFile map;
        float stepTimer, closeTimer = -1, bayCooldown;
        string typed = "";
        bool debug, focusField, placePending;
        /// <summary>The cab has been put at the tunnel start (SCITY only).</summary>
        public bool Placed { get; private set; }
        const float StepSeconds = 1f / 20f; // shortcut: DS:F792 at our assumed 20 fps (1/12 s rounds to one frame)
        const float BayReach = 2.5f;        // OUR DESIGN: how close the cab's centre must be to a bay face on contact (m)
        const float PassThrough = 0.75f;    // OUR DESIGN: the cab's centre this close to a bay face's plane = driving through it

        CampaignState State => CampaignState.Current;

        void Start()
        {
            if (!CampaignState.Active) { Destroy(this); return; }
            Instance = this;
            if (rig == null) rig = GetComponent<PlayerRig>();
            if (!TryGetComponent<ShopScreen>(out _)) gameObject.AddComponent<ShopScreen>().rig = rig; // step 26: the repair and weapons bays
            if (!TryGetComponent<JobSystem>(out _)) gameObject.AddComponent<JobSystem>().rig = rig;   // step 27: special jobs
            try { Init(QuarantinePaths.Open()); }
            catch (Exception e) { Status = "off: " + e.Message; Debug.LogWarning("Quarantine campaign: " + e.Message); }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (rig != null && rig.cab != null) rig.cab.Impact -= OnImpact;
            if (rig != null && rig.damage != null) rig.damage.Wrecked -= OnWrecked;
            if (GameOver != null) Destroy(GameOver);
            if (Gate != null || EndingShown || GameOverShown) Time.timeScale = 1;
        }

        public void Init(GameData g)
        {
            var root = FindAnyObjectByType<DistrictRoot>() ?? throw new InvalidOperationException("no DistrictRoot in the scene");
            var d = Textures.Districts[root.districtIndex];
            District = d.Index;
            exe = System.IO.File.ReadAllBytes(g.PathOf("SKIPIT.EXE"));
            map = g.GetMap(d);
            bayFaces.Clear();
            var dmg = rig != null ? rig.damage : null;
            if (dmg != null)
            {
                if (CampaignSaves.TakeRestore()) dmg.Integrity = State.integrity; // a loaded save
                dmg.respawnOnWreck = false; // a wreck is game over in the campaign (step 28)
                dmg.Wrecked -= OnWrecked; dmg.Wrecked += OnWrecked;
            }
            if (District < Campaign.Districts)
            {
                State.district = District; State.inTunnel = false; State.Save();
                CampaignSaves.Save(CampaignSaves.Auto, dmg != null ? dmg.Integrity : 100); // one autosave per district entry
                var bays = Campaign.ReadBays(exe, District);
                foreach (var (f, type) in Campaign.BayFaces(DistrictMesh.Load(g, d).BuildDistrict(), bays)) bayFaces.Add(ToWorld(f, type));
            }
            else if (State.inTunnel) placePending = true; // after PlayerRig.Start, which puts the cab at the Spawn
            if (rig != null && rig.cab != null) { rig.cab.Impact -= OnImpact; rig.cab.Impact += OnImpact; }
            Status = $"{d.Stem}: {bayFaces.Count} bay faces; campaign district {Textures.Districts[State.district].Stem}, cash {State.cash}";
        }

        static BayFace ToWorld(MeshFace f, Campaign.BayType type)
        {
            var w = new Vector3[f.Vertices.Length];
            var c = Vector3.zero;
            for (int i = 0; i < w.Length; i++) { w[i] = QuarantineWorld.Position(f.Vertices[i]); c += w[i]; }
            c /= Mathf.Max(1, w.Length);
            var n = QuarantineWorld.Direction(f.Normal).normalized;
            var u = Vector3.Cross(Vector3.up, n); if (u.sqrMagnitude < 1e-4f) u = Vector3.right; u.Normalize();
            var v = Vector3.Cross(n, u).normalized;
            float hu = 0, hv = 0;
            foreach (var p in w) { hu = Mathf.Max(hu, Mathf.Abs(Vector3.Dot(p - c, u))); hv = Mathf.Max(hv, Mathf.Abs(Vector3.Dot(p - c, v))); }
            return new BayFace { type = type, centre = c, normal = n, u = u, v = v, halfU = hu, halfV = hv };
        }

        /// <summary>The bay a cab at <paramref name="p"/> is touching (its centre within <paramref name="reach"/> of the face's
        /// plane and over the face), or None.</summary>
        public Campaign.BayType BayAt(Vector3 p, float reach = BayReach)
        {
            foreach (var b in bayFaces)
            {
                var r = p - b.centre;
                if (Mathf.Abs(Vector3.Dot(r, b.normal)) > reach) continue;
                if (Mathf.Abs(Vector3.Dot(r, b.u)) > b.halfU + 1f || Mathf.Abs(Vector3.Dot(r, b.v)) > b.halfV + 2f) continue;
                return b.type;
            }
            return Campaign.BayType.None;
        }

        /// <summary>The <paramref name="index"/>th bay face of a type: centre and visible-side normal (tests drive the cab into it).</summary>
        public bool FindBayFace(Campaign.BayType type, int index, out Vector3 centre, out Vector3 normal)
        {
            foreach (var b in bayFaces) if (b.type == type && index-- == 0) { centre = b.centre; normal = b.normal; return true; }
            centre = normal = default; return false;
        }

        void OnImpact(Collider other, Vector3 normal, Vector3 relativeVelocity)
        {
            if (other == null || other.attachedRigidbody != null || Gate != null || bayCooldown > 0) return; // walls only (cars have bodies)
            var type = BayAt(rig.cab.position);
            if (type == Campaign.BayType.None) return;
            EnterBay(type);
        }

        /// <summary>The bay face last entered (centre, street-side normal): leaving a shop puts the cab outside it (step 26).</summary>
        public bool LastBayFace(out Vector3 centre, out Vector3 normal)
        {
            centre = lastFaceCentre; normal = lastFaceNormal;
            return lastFaceNormal != Vector3.zero;
        }
        Vector3 lastFaceCentre, lastFaceNormal;

        public void EnterBay(Campaign.BayType type)
        {
            LastBay = type;
            float best = float.MaxValue; lastFaceNormal = Vector3.zero;
            if (rig != null)
                foreach (var b in bayFaces)
                    if (b.type == type && (b.centre - rig.cab.position).sqrMagnitude < best) { best = (b.centre - rig.cab.position).sqrMagnitude; lastFaceCentre = b.centre; lastFaceNormal = b.normal; }
            bayCooldown = 1.5f;
            if (type == Campaign.BayType.Exit) OpenExitScreen();
            else BayEntered?.Invoke(type);
        }

        // ---------- The exit gate ----------
        public void OpenExitScreen()
        {
            if (District >= Campaign.Districts || Gate != null) return;
            Gate = NewGate(District);
            typed = ""; focusField = true; closeTimer = -1;
            Time.timeScale = 0;
        }

        /// <summary>A password screen for a district: the EXE's password, by the original's rule (prefix match; its key table types
        /// capitals only, so we upper-case), plus <see cref="Campaign.AlsoAccepted"/> always (the B3 spellings and the unverified
        /// numeric codes; user decision 2026-11-28: no toggle).</summary>
        public ExitGate NewGate(int district)
        {
            var s = rig != null ? rig.Settings : null;
            bool locked = s != null && s.requireEarnedPasswords && !State.passwordKnown[district];
            // Dynamic passwords: only this campaign's own (district -1: no alternate spellings or numeric codes).
            if (State.Dynamic) return new ExitGate(State.passwords[district], -1, null, locked);
            return new ExitGate(Campaign.Password(exe, district), district, null, locked);
        }

        /// <summary>Submits a password to the open exit screen (Enter in the screen; tests call it directly).</summary>
        public Campaign.ExitText Submit(string text)
        {
            if (Gate == null) return Campaign.ExitText.EnterPassword;
            var r = Gate.Submit(text, District == 4);
            if (Gate.Open || Gate.Closed) closeTimer = 1.5f;
            typed = "";
            return r;
        }

        public void AbortExitScreen() { if (Gate == null) return; Gate.Abort(); closeTimer = 1f; }

        void CloseExitScreen()
        {
            bool open = Gate != null && Gate.Open;
            Gate = null; closeTimer = -1; bayCooldown = 3f;
            Time.timeScale = rig != null && rig.MenuOpen ? 0 : 1;
            if (open) EnterTunnel();
        }

        /// <summary>enter_access_tunnel (0x2C750): remember the district and load SCITY at its tunnel start.</summary>
        public void EnterTunnel()
        {
            State.district = District; State.inTunnel = true; State.Save();
            FreeRoam.Go(Textures.Districts[Campaign.Tunnel].Stem);
        }

        void PlaceAtTunnelStart()
        {
            var (x, y) = Campaign.TunnelStart[State.district];
            var p = CellCentre(x, y);
            if (rig != null && rig.cab != null) rig.cab.Teleport(p, rig.cab.transform.eulerAngles.y);
        }

        /// <summary>World position on the floor at a MAP cell's centre (a ray down from well above; the district has colliders).</summary>
        public Vector3 CellCentre(int x, int y)
        {
            var top = QuarantineWorld.Position(new NVec3(x * DistrictLayout.CellSize + 256, y * DistrictLayout.CellSize + 256, DistrictLayout.FloorZ(0)));
            float ride = rig != null && rig.cab != null && rig.cab.tuning != null ? rig.cab.tuning.rideHeight : 1;
            foreach (var h in Physics.RaycastAll(top + Vector3.up * 40, Vector3.down, 200, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.attachedRigidbody == null && (rig == null || !h.collider.transform.IsChildOf(rig.transform)) && h.normal.y > 0.7f)
                    return h.point + Vector3.up * ride;
            return top + Vector3.up * ride;
        }

        /// <summary>Leaves the tunnel: the next district (DS:6DA0), or the ending after WCITY.</summary>
        public void LeaveTunnel()
        {
            int next = Campaign.Next(State.district);
            State.inTunnel = false;
            if (next < 0) { State.Save(); ShowEnding(); return; }
            State.district = next; State.Save();
            FreeRoam.Go(Textures.Districts[next].Stem);
        }

        /// <summary>play_ending (0x10918): the ending cutscene (Cutscene, step 28), then the title.</summary>
        void ShowEnding()
        {
            EndingShown = true; Time.timeScale = 0;
            Cutscene.PlayEnding(() => { CampaignState.End(); FreeRoam.QuitToTitle(); });
        }

        // ---------- Game over (the original's sequence, DECOMP_LOG "follow-up 1–5"; the menu after it is ours) ----------
        void OnWrecked()
        {
            if (GameOver != null) return;
            GameOver = gameObject.AddComponent<GameOverSequence>();
            try { GameOver.Begin(QuarantinePaths.Open(), exe, rig, Math.Max(0, District) % Textures.Districts.Length); }
            catch (Exception e) { Debug.LogWarning("Quarantine game over: " + e.Message); }
        }

        /// <summary>Game over ▸ Load last save: the newest slot (usually the autosave of this district). False if there is none.</summary>
        public bool LoadLastSave() => CampaignSaves.Load(CampaignSaves.Newest());

        /// <summary>The block of the MAP cell under the cab (DS:37B0).</summary>
        public int CabBlock()
        {
            if (rig == null || rig.cab == null || map == null) return -1;
            HazardSystem.CellOf(rig.cab.position, out int x, out int y);
            return x < 0 || y < 0 || x >= map.Width || y >= map.Height ? -1 : map.Words[x + y * map.Width] & 0x7F;
        }

        void Update()
        {
            if (!CampaignState.Active || map == null) return;
            if (placePending) { placePending = false; PlaceAtTunnelStart(); Placed = true; }
            // The blast and the cracks play over the world (unscaled: the pause menu may be open); the pictures stop time.
            if (GameOver != null && !GameOverShown && GameOver.Current >= GameOverSequence.Phase.Folder5) { GameOverShown = true; lastSave = CampaignSaves.Newest(); }
            if (GameOverShown) Time.timeScale = 0; // closing the pause menu must not restart the world behind it
            if (bayCooldown > 0) bayCooldown -= Time.unscaledDeltaTime;
            // Some bay faces have no collider in our build (the CITY exit gate), so passing through one counts as contact too.
            else if (Gate == null && rig != null && rig.cab != null && bayFaces.Count > 0)
            {
                var through = BayAt(rig.cab.position, PassThrough);
                if (through != Campaign.BayType.None) EnterBay(through);
            }
            if (closeTimer >= 0 && (closeTimer -= Time.unscaledDeltaTime) < 0) CloseExitScreen();
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f8Key.wasPressedThisFrame) debug = !debug;
            if (InTunnel && State.inTunnel && Time.timeScale > 0) TickTunnel(Time.deltaTime);
        }

        /// <summary>The block-script stepper for the tunnel exit (public so tests can run it at batch speed).</summary>
        public void TickTunnel(float dt)
        {
            stepTimer += dt;
            while (stepTimer >= StepSeconds)
            {
                stepTimer -= StepSeconds;
                if (tunnel.Step(CabBlock())) { tunnel.Reset(); LeaveTunnel(); return; }
            }
        }

        // ---------- IMGUI: the exit screen, the ending stub, the debug panel ----------
        void OnGUI()
        {
            if (Gate != null) ExitScreen();
            else if (GameOverShown && (GameOver == null || GameOver.Current == GameOverSequence.Phase.Done)) GameOverScreen();
            if (debug) DebugPanel();
        }

        void ExitScreen()
        {
            var r = new Rect(Screen.width / 2f - 300, Screen.height / 2f - 110, 600, 220);
            GUI.Box(r, "");
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 16, r.width - 40, r.height - 32));
            GUILayout.Label(Campaign.Text(exe, Campaign.ExitText.Welcome));
            GUILayout.Label(Campaign.Text(exe, Campaign.ExitText.EnterPassword));
            if (!Gate.Open && !Gate.Closed)
            {
                var e = Event.current;
                if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)) { Submit(typed); e.Use(); }
                else if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { AbortExitScreen(); e.Use(); }
                GUI.SetNextControlName("pw");
                typed = GUILayout.TextField(typed, Campaign.MaxPasswordLength);
                if (focusField) { GUI.FocusControl("pw"); focusField = false; }
            }
            if (Gate != null && Gate.Message != Campaign.ExitText.EnterPassword) GUILayout.Label(Campaign.Text(exe, Gate.Message));
            GUILayout.EndArea();
        }

        void GameOverScreen()
        {
            var r = new Rect(Screen.width / 2f - 220, Screen.height / 2f - 80, 440, 160);
            GUI.Box(r, "");
            GUILayout.BeginArea(new Rect(r.x + 20, r.y + 16, r.width - 40, r.height - 32));
            GUILayout.Label("<size=20><b>GAME OVER</b></size>", new GUIStyle(GUI.skin.label) { richText = true });
            GUILayout.Label("Your cab was destroyed.");
            string last = lastSave;
            GUI.enabled = last != null;
            if (GUILayout.Button(last != null ? "Load last save (" + (last == CampaignSaves.Auto ? "autosave" : "slot " + last) + ")" : "Load last save (none)")) LoadLastSave();
            GUI.enabled = true;
            if (GUILayout.Button("Back to the title")) { CampaignState.End(); FreeRoam.QuitToTitle(); }
            GUILayout.EndArea();
        }

        void DebugPanel()
        {
            var s = State;
            GUILayout.BeginArea(new Rect(10, 10, 330, 230), GUI.skin.box);
            GUILayout.Label($"Campaign: {Textures.Districts[District].Stem}{(s.inTunnel ? $" (tunnel from {Textures.Districts[s.district].Stem})" : "")}");
            GUILayout.Label($"cash {s.cash}   job {(s.district < 5 ? s.jobProgress[s.district] & 0x7F : 0)}/{(s.district < 5 ? Campaign.JobCount[s.district] : 0)}   cooldown {s.fareCooldown}");
            GUILayout.Label($"bay faces {bayFaces.Count}   tunnel count {tunnel.Count}/{Campaign.TunnelExitCount + 1}   cab block {CabBlock()}");
            if (GUILayout.Button(InTunnel ? "Leave the tunnel" : "Next district (enter the tunnel)")) { if (InTunnel) LeaveTunnel(); else EnterTunnel(); }
            if (!InTunnel && GUILayout.Button("Give password")) { s.passwordKnown[District] = true; s.Save(); if (Gate != null) typed = s.Dynamic ? s.passwords[District] : Campaign.Password(exe, District); }
            if (GUILayout.Button("+1000 cash")) { s.cash += 1000; s.Save(); }
            GUILayout.EndArea();
        }
    }
}
