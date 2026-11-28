using System.Collections.Generic;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 16 dash radar: the small screen at the top centre of CAB.IMG (index 0x4F, x 181-214, y 6-29). The cab is the dot
    /// already drawn in the art at (197,18); live cars (red) and people hailing a cab (yellow) within
    /// <see cref="GameSettings.radarRange"/> are 2×2 dots, forward = up, as in the reference shots (image0004-raw.png). A fare's
    /// destination (step 17) is a white dot, kept on the screen's edge when out of range. The manual says the radar shows hover vehicles,
    /// not buildings or streets; the user remembers fares on it too (2026-11-28), so other pedestrians are left off.
    /// </summary>
    public static class Radar
    {
        public const int CentreX = 197, CentreY = 18, RadiusPx = 11, ScreenIndex = 0x4F;

        public struct Dot { public Vector2Int px; public bool ped, target; public Vector2 n; } // n: step 23 Clean HUD radar, cab frame / range (x right, y ahead; the target clamped to 1)

        /// <summary>Fills <paramref name="dots"/> with every active car and pedestrian within the rig's radar range, in dash pixels.</summary>
        public static void Collect(PlayerRig rig, List<Dot> dots)
        {
            dots.Clear();
            var traffic = rig != null ? rig.GetComponent<TrafficSystem>() : null;
            if (traffic == null || rig.Settings == null) return;
            float range = Mathf.Max(1f, rig.Settings.radarRange);
            var c = rig.cab.position;
            var q = Quaternion.Euler(0, -rig.cab.yaw, 0); // world → cab frame (forward = +z)
            void Add(Vector3 p, bool ped)
            {
                var d = p - c; d.y = 0;
                if (d.sqrMagnitude > range * range) return;
                var l = q * d * (RadiusPx / range);
                dots.Add(new Dot { px = new Vector2Int(CentreX + Mathf.RoundToInt(l.x), CentreY - Mathf.RoundToInt(l.z)), ped = ped, n = new Vector2(l.x, l.z) / RadiusPx });
            }
            // Step 17: the fare destination, always shown: pinned to the screen's edge when beyond the range (our design).
            var fare = rig.GetComponent<FareSystem>();
            if (fare != null && fare.Riding)
            {
                var d = fare.Destination - c; d.y = 0;
                var l = q * d * (RadiusPx / range);
                var n = new Vector2(l.x, l.z) / RadiusPx; if (n.magnitude > 1) n.Normalize();
                if (l.magnitude > RadiusPx - 1) l = l.normalized * (RadiusPx - 1);
                dots.Add(new Dot { px = new Vector2Int(CentreX + Mathf.RoundToInt(l.x), CentreY - Mathf.RoundToInt(l.z)), target = true, n = n });
            }
            foreach (var car in traffic.cars) if (car.active) Add(car.pos, false);
            if (traffic.peds != null)
                foreach (var p in traffic.peds.peds)
                    if (p.active && (p.state == PedestrianSystem.State.Hail || p.fareMarker)) Add(p.pos, true); // fares only
        }
    }
}
