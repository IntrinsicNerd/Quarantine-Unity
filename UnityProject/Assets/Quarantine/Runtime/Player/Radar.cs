using System.Collections.Generic;
using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 16 dash radar: the small screen at the top centre of CAB.IMG (index 0x4F, x 181-214, y 6-29). The cab is the dot
    /// already drawn in the art at (197,18); live cars (red) and pedestrians (yellow, our design) within
    /// <see cref="GameSettings.radarRange"/> are 2×2 dots, forward = up, as in the reference shots (image0004-raw.png).
    /// </summary>
    public static class Radar
    {
        public const int CentreX = 197, CentreY = 18, RadiusPx = 11, ScreenIndex = 0x4F;

        public struct Dot { public Vector2Int px; public bool ped; }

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
                dots.Add(new Dot { px = new Vector2Int(CentreX + Mathf.RoundToInt(l.x), CentreY - Mathf.RoundToInt(l.z)), ped = ped });
            }
            foreach (var car in traffic.cars) if (car.active) Add(car.pos, false);
            if (traffic.peds != null) foreach (var p in traffic.peds.peds) if (p.active) Add(p.pos, true);
        }
    }
}
