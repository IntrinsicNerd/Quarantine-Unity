using System;
using System.Text;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Quarantine.Editor
{
    /// <summary>
    /// Follow-up 2 ▸ 4 batch: the ticker texts from the EXE (entry n = message n), Show replaces, Queue waits, the counts stay and
    /// take a live number, and which job kinds keep which count. Logs only message indices, not the texts.
    /// -executeMethod Quarantine.Editor.TickerTest.RunBatch -dataPath dir [-out log]. Prints TICKER TEST PASS.
    /// </summary>
    public static class TickerTest
    {
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            GameObject go = null;
            try
            {
                Ticker.Load(TrafficTest.Data());
                go = new GameObject("Ticker Test");
                var t = go.AddComponent<Ticker>();
                typeof(Ticker).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(t, null);
                void Check(string what, bool c) { log.AppendLine((c ? "ok   " : "FAIL ") + what); pass &= c; }

                var m = Ticker.Messages;
                Check($"{m?.Length} texts; entry 0 blank, 10/11/13 hold \"...\"", m != null && m.Length >= 14 && m[0].Length == 0
                    && m[Ticker.EnemiesLeft].Contains("...") && m[Ticker.BossStrength].Contains("...") && m[Ticker.ToiletsLeft].Contains("..."));
                Check("Show starts message 3", Ticker.Show(Ticker.MissionCommencing) && t.CurrentIndex == 3);
                Check("Queue waits while one is showing", !Ticker.Queue(Ticker.PassengerPickup) && t.CurrentIndex == 3);
                Check("Show replaces it", Ticker.Show(Ticker.EnemiesLeft, 30) && t.CurrentIndex == 10 && t.Current.Contains("30"));
                Ticker.SetNumber(Ticker.EnemiesLeft, 29);
                Check("SetNumber updates the count", t.Current.Contains("29") && !t.Current.Contains("30"));
                Ticker.SetNumber(Ticker.ToiletsLeft, 5);
                Check("SetNumber of another message does nothing", t.Current.Contains("29"));
                Check("counts stay; others scroll off", Ticker.Stays(10) && Ticker.Stays(11) && Ticker.Stays(13) && !Ticker.Stays(3) && !Ticker.Stays(8));
                Check("job counts: 1/8 boss, 9 toilets, 3/6/10/12/13 enemies, 5/7/11 none",
                    JobSystem.CountMessage(1) == 11 && JobSystem.CountMessage(8) == 11 && JobSystem.CountMessage(9) == 13
                    && JobSystem.CountMessage(3) == 10 && JobSystem.CountMessage(6) == 10 && JobSystem.CountMessage(10) == 10
                    && JobSystem.CountMessage(12) == 10 && JobSystem.CountMessage(13) == 10
                    && JobSystem.CountMessage(5) == 0 && JobSystem.CountMessage(7) == 0 && JobSystem.CountMessage(11) == 0);
            }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            if (go != null) Object.DestroyImmediate(go);
            log.AppendLine(pass ? "TICKER TEST PASS" : "TICKER TEST FAIL");
            TrafficTest.Finish(log, pass);
        }
    }
}
