using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Quarantine.Editor
{
    /// <summary>
    /// Step 30 batch: wheel axis mapping (inverted and combined-pedal axes), the set-up steps on made-up samples, and a
    /// virtual Input System joystick read through <see cref="WheelInput"/>. No game data needed.
    /// -executeMethod Quarantine.Editor.WheelTest.RunBatch [-out log]. Prints WHEEL TEST PASS.
    /// </summary>
    public static class WheelTest
    {
        public static void RunBatch()
        {
            var log = new StringBuilder();
            bool pass = true;
            try { pass = Run(log); }
            catch (Exception e) { log.AppendLine("EXCEPTION " + e); pass = false; }
            log.AppendLine(pass ? "WHEEL TEST PASS" : "WHEEL TEST FAIL");
            TrafficTest.Finish(log, pass);
        }

        static bool ok;
        static void Check(StringBuilder log, string what, bool c) { log.AppendLine((c ? "ok   " : "FAIL ") + what); ok &= c; }
        static bool Near(float a, float b) => Mathf.Abs(a - b) < 1e-3f;

        static bool Run(StringBuilder log)
        {
            ok = true;
            // Mapping
            var inv = new WheelAxis { path = "x", rest = 0.5f, full = 0f };        // a 0..1 wheel where right reads lower
            Check(log, "inverted wheel: full right +1, centre 0, full left -1", Near(inv.Map(0, true), 1) && Near(inv.Map(0.5f, true), 0) && Near(inv.Map(1, true), -1));
            var gas = new WheelAxis { path = "z", rest = 0f, full = -1f }; var brake = new WheelAxis { path = "z", rest = 0f, full = 1f }; // one combined pedal axis
            Check(log, "combined pedals: gas -1 → 1/0, brake +1 → 0/1", Near(gas.Map(-1, false), 1) && Near(brake.Map(-1, false), 0) && Near(gas.Map(1, false), 0) && Near(brake.Map(1, false), 1));
            Check(log, "deadzone and unset axis read 0", Near(inv.Map(0.495f, true), 0) && Near(new WheelAxis().Map(1, true), 0));

            // Set-up on made-up samples: steer axis "s" rests at 0.5, pedals share "p" resting at 0
            List<(string, float)> S(float s, float p) => new List<(string, float)> { ("s", s), ("p", p), ("noise", 0.01f) };
            var cal = new WheelCalibration(S(0.5f, 0));
            void Hold(float s, float p, float secs) { for (float t = 0; t < secs; t += 0.05f) cal.Tick(S(s, p), 0.05f); }
            Hold(0.5f, 0, 0.2f);
            Check(log, "starts on the steering step", cal.step == 0 && !cal.waitingForRest);
            Hold(0.2f, 0, 0.5f);
            Check(log, "a half-second hold is not enough", cal.step == 0);
            Hold(0.05f, 0, 1.2f);
            Check(log, $"steering taken: {cal.result[0].path} {cal.result[0].rest}→{cal.result[0].full}", cal.step == 1 && cal.result[0].path == "s" && Near(cal.result[0].full, 0.05f));
            Hold(0.05f, -1, 2f);
            Check(log, "waits for the wheel to return before the accelerator", cal.step == 1 && cal.waitingForRest);
            Hold(0.5f, 0, 0.1f); Hold(0.5f, -1, 1.2f);
            Check(log, "accelerator taken", cal.step == 2 && cal.result[1].path == "p" && Near(cal.result[1].full, -1));
            Hold(0.5f, 0, 0.1f); Hold(0.5f, 1, 1.2f);
            Check(log, "brake taken on the same axis, other side", cal.Done && cal.result[2].path == "p" && Near(cal.result[2].full, 1));
            var cal2 = new WheelCalibration(S(0.5f, 0)); cal2.Skip(); cal2.Skip(); cal2.Skip();
            Check(log, "skip leaves axes unset", cal2.Done && !cal2.result[2].Set);

            // A virtual joystick through the Input System
            var joy = InputSystem.AddDevice<Joystick>();
            try
            {
                var s = new GameSettings();
                InputSystem.Update();
                var cal3 = new WheelCalibration(WheelInput.Sample());
                for (int i = 0; i < 4; i++) cal3.Tick(WheelInput.Sample(), 0.05f);
                InputSystem.QueueDeltaStateEvent(joy.stick, new Vector2(0.8f, 0)); InputSystem.Update();
                for (int i = 0; i < 30; i++) cal3.Tick(WheelInput.Sample(), 0.05f);
                Check(log, $"virtual joystick steering found: {cal3.result[0].path}", cal3.step == 1 && cal3.result[0].path.EndsWith("/stick/x"));
                s.wheelSteer = cal3.result[0];
                InputSystem.QueueDeltaStateEvent(joy.stick, new Vector2(0.4f, 0)); InputSystem.Update();
                bool read = WheelInput.TryRead(s, out var st, out var th);
                Check(log, $"reads half lock: {read} steer {st:0.00} throttle {th:0.00}", read && st > 0.3f && st < 0.7f && Near(th, 0));
                InputSystem.RemoveDevice(joy);
                Check(log, "unplugged wheel reads as not connected", !WheelInput.TryRead(s, out _, out _));
            }
            finally { if (joy.added) InputSystem.RemoveDevice(joy); }

            return ok;
        }
    }
}
