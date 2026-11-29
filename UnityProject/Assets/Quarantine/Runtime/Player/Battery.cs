using Quarantine.Formats;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// The cab's off-road battery: the dash's red counter, 30 at a new game. The original's rule (<c>0x32114</c>, every frame,
    /// DECOMP_LOG "follow-up 2 ▸ 1", Verified):
    /// - On a COLLDAT class 14 or 15 cell (parkland) the charge drops 1 per second, with OFFGRID.VOC.
    /// - Flat there, the cab loses 1 integrity point of 400 every 1/3 s instead (armour first), again with OFFGRID.VOC. No speed loss.
    /// - On any other cell it recharges 1 per second (2 on MAP block 113) up to the fitted battery's capacity
    ///   (repair shop row 1 word 2: 30 / 60 / 90).
    /// - Every shop visit fills it (<c>run_shop_screen</c>). The Z hop doesn't use it.
    /// </summary>
    public sealed class Battery : MonoBehaviour
    {
        public PlayerRig rig;
        public const float BaseCapacity = 30f, DrainPerSecond = 1f, ChargePerSecond = 1f, FlatHitSeconds = 1f / 3f;
        public const int FastChargeBlock = 113, FlatHitPoints = 1;

        public float Power { get; private set; } = BaseCapacity;
        /// <summary>On a class 14/15 cell (the dash counter blinks).</summary>
        public bool OffRoad { get; private set; }
        public float Capacity => CampaignState.Active ? Mathf.Max(BaseCapacity, CampaignState.Current.repairStock[1]) : BaseCapacity;
        public static bool Drains(int cellClass) => cellClass == 14 || cellClass == 15;

        TrafficSystem traffic;
        AudioSource source;
        AudioClip offGrid;
        bool loaded;
        float flatTimer;

        void Update() => Tick(Time.deltaTime);

        /// <summary>One step (tests call it directly).</summary>
        public void Tick(float dt)
        {
            if (rig == null || rig.cab == null) return;
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            bool on = rig.Settings == null || rig.Settings.battery;
            int block = 0;
            OffRoad = on && traffic != null && rig.mode == PlayerRig.Mode.Cab && Drains(traffic.CellClass(rig.cab.position, out block));
            if (!on) { Power = Capacity; return; }
            if (!OffRoad)
            {
                flatTimer = 0;
                Power = Mathf.Min(Capacity, Power + (block == FastChargeBlock ? 2 : 1) * ChargePerSecond * dt);
                return;
            }
            if (Power > 0)
            {
                float before = Power;
                Power = Mathf.Max(0, Power - DrainPerSecond * dt);
                if (Mathf.Ceil(Power) < Mathf.Ceil(before)) Sound(); // one OFFGRID per unit, as the original's per-second step
                return;
            }
            flatTimer += dt;
            while (flatTimer >= FlatHitSeconds)
            {
                flatTimer -= FlatHitSeconds;
                if (rig.damage != null) rig.damage.ApplyDamage(FlatHitPoints * 100f / HazardSystem.CabHealthPoints, 0);
                Sound();
            }
        }

        void Sound()
        {
            if (!loaded)
            {
                loaded = true;
                try { offGrid = QuarantineAudio.Clip(QuarantinePaths.Open(), "OFFGRID.VOC"); } catch { } // no game data: silent
                source = gameObject.AddComponent<AudioSource>(); source.playOnAwake = false; source.spatialBlend = 0;
            }
            if (offGrid != null) source.PlayOneShot(offGrid, rig.Settings != null ? rig.Settings.effectsVolume : 0.8f);
        }

        /// <summary>Back to full: a shop visit (the original's <c>run_shop_screen</c>), a respawn, a new district.</summary>
        public void Fill() => Power = Capacity;
    }
}
