using System;
using System.Text;
using Quarantine.Formats;
using UnityEngine;
using NVec3 = System.Numerics.Vector3;

namespace Quarantine.Editor
{
    /// <summary>
    /// Follow-up 2 ▸ 1 batch: the original's battery in PCITY. On a class 14 cell it drains 1/s, flat it costs 1 point of 400
    /// every 1/3 s; on a road it recharges 1/s up to 30; on block 113 2/s; a shop visit fills it.
    /// -executeMethod Quarantine.Editor.BatteryTest.RunBatch -dataPath dir [-out log]. Prints BATTERY TEST PASS.
    /// </summary>
    public static class BatteryTest
    {
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try { pass = Run(log); }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "BATTERY TEST PASS" : "BATTERY TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool ok;
        static void Check(StringBuilder log, string what, bool c) { log.AppendLine((c ? "ok   " : "FAIL ") + what); ok &= c; }

        /// <summary>The centre of the first cell matching the test, in Unity metres (y 0), or null.</summary>
        static Vector3? Find(TrafficSystem t, Func<int, int, bool> want)
        {
            for (int cy = 0; cy < 128; cy++)
                for (int cx = 0; cx < 128; cx++)
                {
                    var u = DistrictLayout.EngineToUnity(new NVec3(cx * 512 + 256, cy * 512 + 256, 0)) / QuarantineWorld.EngineUnitsPerMetre;
                    var p = new Vector3(u.X, 0, u.Z);
                    int c = t.CellClass(p, out int b);
                    if (want(c, b)) return p;
                }
            return null;
        }

        static bool Run(StringBuilder log)
        {
            ok = true;
            var g = TrafficTest.Data();
            var t = TrafficTest.Open("PCITY", g, out var rig);
            if (!rig.cab.TryGetComponent(out CabDamage dmg)) dmg = rig.cab.gameObject.AddComponent<CabDamage>();
            dmg.rig = rig; rig.damage = dmg; dmg.Bind();
            rig.Settings.damageMultiplier = 1; rig.Settings.battery = true;
            if (!rig.TryGetComponent(out Battery bat)) bat = rig.gameObject.AddComponent<Battery>();
            bat.rig = rig;

            var grass = Find(t, (c, b) => c == 14);
            var road = Find(t, (c, b) => c >= 1 && c <= 11 && b != Battery.FastChargeBlock);
            var fast = Find(t, (c, b) => b == Battery.FastChargeBlock);
            Check(log, $"PCITY has grass {grass}, road {road}, block 113 {fast}", grass != null && road != null && fast != null);
            if (!ok) return false;

            void At(Vector3 p) => rig.cab.Teleport(p + Vector3.up * 50, 0);
            void Run(float secs) { for (float s = 0; s < secs; s += 0.05f) bat.Tick(0.05f); }

            At(grass.Value);
            float full = bat.Power;
            Run(10);
            Check(log, $"grass: 10 s drains 10 ({full} → {bat.Power:0.00}), integrity untouched {dmg.Integrity:0.00}", Mathf.Abs(full - 10 - bat.Power) < 0.1f && dmg.Integrity >= 99.99f);
            Run(25);
            float before = dmg.Integrity;
            Run(3);
            float lost = (before - dmg.Integrity) * HazardSystem.CabHealthPoints / 100f;
            Check(log, $"flat on grass: 3 s cost {lost:0.0} points (expect 9)", bat.Power == 0 && Mathf.Abs(lost - 9) <= 1);

            At(road.Value);
            Run(5);
            Check(log, $"road: 5 s recharge to {bat.Power:0.00} (expect 5), no damage", Mathf.Abs(bat.Power - 5) < 0.1f);
            At(fast.Value);
            Run(5);
            Check(log, $"block 113: 5 s more to {bat.Power:0.00} (expect 15)", Mathf.Abs(bat.Power - 15) < 0.1f);
            Run(60);
            Check(log, $"caps at the capacity {bat.Capacity}: {bat.Power:0.00}", Mathf.Abs(bat.Power - bat.Capacity) < 0.01f);
            At(grass.Value); Run(5); bat.Fill();
            Check(log, "a shop visit fills it", Mathf.Abs(bat.Power - bat.Capacity) < 0.01f);
            return ok;
        }
    }
}
