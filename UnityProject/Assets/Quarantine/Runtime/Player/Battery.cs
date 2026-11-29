using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// The cab's off-road battery (manual: "battery power: how much off-road power you have remaining"; the dash's red counter,
    /// 30 at a new game). Off a COLLDAT road cell it drains, back on the road it recharges, as the user describes the original.
    /// Capacity: 30, or the bought battery (repair shop row 1: 30 / 60 / 90, <see cref="CampaignState.repairStock"/>).
    /// Our design (rates and the flat-battery effect aren't decoded, FORMATS open question 31): 1 unit per second each way;
    /// flat and off road, the cab can't go faster than a crawl until it's back on the road.
    /// </summary>
    public sealed class Battery : MonoBehaviour
    {
        public PlayerRig rig;
        public const float BaseCapacity = 30f, DrainPerSecond = 1f, ChargePerSecond = 1f, CrawlSpeed = 4f;

        public float Power { get; private set; } = BaseCapacity;
        public bool OffRoad { get; private set; }
        public float Capacity => CampaignState.Active ? Mathf.Max(BaseCapacity, CampaignState.Current.repairStock[1]) : BaseCapacity;
        TrafficSystem traffic;

        void Update() => Tick(Time.deltaTime);

        /// <summary>One step (tests call it directly).</summary>
        public void Tick(float dt)
        {
            if (rig == null || rig.cab == null) return;
            if (traffic == null) traffic = rig.GetComponent<TrafficSystem>();
            bool on = rig.Settings == null || rig.Settings.battery;
            OffRoad = on && traffic != null && rig.mode == PlayerRig.Mode.Cab && !traffic.IsRoadCell(rig.cab.position, out _, out _);
            if (!on) Power = Capacity;
            else Power = Mathf.Clamp(Power + (OffRoad ? -DrainPerSecond : ChargePerSecond) * dt, 0, Capacity);
            rig.cab.powerLimit = OffRoad && Power <= 0 ? CrawlSpeed : float.PositiveInfinity;
        }

        /// <summary>What a Z hop costs (our design: Seabrook's README says the hover boost draws on the battery; the amount isn't decoded).</summary>
        public const float HopCost = 1f;

        /// <summary>Spends <see cref="HopCost"/> if there is that much (always true with the battery off).</summary>
        public bool TryHop()
        {
            if (rig != null && rig.Settings != null && !rig.Settings.battery) return true;
            if (Power < HopCost) return false;
            Power -= HopCost;
            return true;
        }

        /// <summary>Back to full (respawn, a new district).</summary>
        public void Fill() => Power = Capacity;
    }
}
