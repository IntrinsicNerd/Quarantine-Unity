using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine
{
    /// <summary>The one place engine units become Unity metres. Axes come from <see cref="DistrictLayout.EngineToUnity"/>;
    /// this only adds the scale (the cab is 78×30×27 engine units, i.e. 4.9×1.9×1.7 m at 16 units per metre).</summary>
    public static class QuarantineWorld
    {
        public const float EngineUnitsPerMetre = 16f;

        public static float Metres(float engineUnits) => engineUnits / EngineUnitsPerMetre;

        /// <summary>Engine position (X east, Y south, Z down) → Unity metres (X east, Y up, Z north).</summary>
        public static Vector3 Position(NVec3 engine)
        {
            var u = DistrictLayout.EngineToUnity(engine);
            return new Vector3(u.X, u.Y, u.Z) / EngineUnitsPerMetre;
        }

        /// <summary>Engine direction → Unity direction (no scale).</summary>
        public static Vector3 Direction(NVec3 engine)
        {
            var u = DistrictLayout.EngineToUnity(engine);
            return new Vector3(u.X, u.Y, u.Z);
        }

        /// <summary>Horizontal camera FOV of the DOS renderer: 2·atan(160/256) ≈ 64° (see Explorer Camera.GameFovDeg).</summary>
        public static readonly float GameHorizontalFov = 2f * Mathf.Atan(160f / 256f) * Mathf.Rad2Deg;
        /// <summary>The DOS screen aspect (320×200).</summary>
        public const float GameAspect = 320f / 200f;
    }
}
