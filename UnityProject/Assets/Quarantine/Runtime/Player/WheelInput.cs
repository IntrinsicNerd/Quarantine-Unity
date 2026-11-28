using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Quarantine
{
    /// <summary>One calibrated wheel or pedal axis (our design, not in the original). Stored as the control's path plus the
    /// value it read at rest and at full travel, so inverted, 0..1, -1..1 and combined-pedal axes all map the same way.</summary>
    [Serializable]
    public class WheelAxis
    {
        public string path = "";
        public float rest, full;

        public bool Set => !string.IsNullOrEmpty(path) && Mathf.Abs(full - rest) > 1e-3f;

        /// <summary>0 at rest, 1 at full travel. <paramref name="signed"/> (the steering) also gives -1 on the other side.</summary>
        public float Map(float v, bool signed)
        {
            if (!Set) return 0;
            float t = (v - rest) / (full - rest);
            t = signed ? Mathf.Clamp(t, -1, 1) : Mathf.Clamp01(t);
            return Mathf.Abs(t) < Deadzone ? 0 : t;
        }
        public const float Deadzone = 0.02f;

        [NonSerialized] AxisControl control;
        [NonSerialized] string controlPath;

        /// <summary>The mapped value now, or null when the device is not connected.</summary>
        public float? Read(bool signed)
        {
            if (!Set) return null;
            if (controlPath != path || control == null || !control.device.added) { control = InputSystem.FindControl(path) as AxisControl; controlPath = path; }
            return control == null ? (float?)null : Map(control.ReadValue(), signed);
        }
    }

    /// <summary>Step 30: steering wheel and pedals. Any axis of any connected device can be calibrated (Settings ▸ Wheel);
    /// wheels that show up as an Xbox pad also work through the normal pad bindings without this.</summary>
    public static class WheelInput
    {
        /// <summary>Wheel steer (+1 right) and throttle (+1 thrust, -1 brake), or null when no wheel is set up or connected.</summary>
        public static bool TryRead(GameSettings s, out float steer, out float throttle)
        {
            steer = throttle = 0;
            var st = s.wheelSteer.Read(true);
            if (st == null) return false;
            steer = st.Value;
            throttle = (s.wheelThrottle.Read(false) ?? 0) - (s.wheelBrake.Read(false) ?? 0);
            return true;
        }

        /// <summary>Every axis on every connected device except the keyboard and mouse (buttons are axes in the Input
        /// System, so they are skipped too).</summary>
        public static List<(string path, float value)> Sample()
        {
            var list = new List<(string, float)>();
            foreach (var d in InputSystem.devices)
            {
                if (d is Keyboard || d is Pointer) continue;
                foreach (var c in d.allControls)
                    if (c is AxisControl a && !(c is ButtonControl) && !c.synthetic && !c.noisy) list.Add((c.path, a.ReadValue()));
            }
            return list;
        }
    }

    /// <summary>The wheel set-up: a snapshot with everything at rest, then for each step wait for every axis to be back at
    /// rest, and take the axis that moves furthest from rest and holds still for <see cref="HoldSeconds"/>.</summary>
    public class WheelCalibration
    {
        public const float MinTravel = 0.4f, Settle = 0.15f, Still = 0.03f, HoldSeconds = 1f;
        public static readonly string[] Steps = { "Turn the wheel right to where you want full lock, and hold it", "Press the accelerator all the way, and hold it", "Press the brake all the way, and hold it" };

        readonly Dictionary<string, float> rest = new Dictionary<string, float>();
        public readonly WheelAxis[] result = { new WheelAxis(), new WheelAxis(), new WheelAxis() };
        public int step;          // 0..2, 3 = done
        public bool waitingForRest = true;
        string held; float heldValue, heldTime;

        public bool Done => step >= Steps.Length;
        public string Prompt => Done ? "Wheel set up." : waitingForRest ? "Let go of the wheel and pedals…" : Steps[step];

        public WheelCalibration(List<(string path, float value)> atRest) { foreach (var (p, v) in atRest) rest[p] = v; }

        /// <summary>Skips the current step (no brake pedal, say). Its axis stays unset.</summary>
        public void Skip() { if (!Done) { step++; waitingForRest = true; held = null; } }

        public void Tick(List<(string path, float value)> now, float dt)
        {
            if (Done) return;
            if (waitingForRest)
            {
                foreach (var (p, v) in now) if (rest.TryGetValue(p, out var r) && Mathf.Abs(v - r) > Settle) return;
                waitingForRest = false; held = null;
                return;
            }
            string best = null; float bestV = 0, bestD = MinTravel;
            foreach (var (p, v) in now)
            {
                if (!rest.TryGetValue(p, out var r)) continue;
                if (step > 0 && p == result[0].path) continue; // pedals never take the steering axis
                float d = Mathf.Abs(v - r);
                if (d > bestD) { best = p; bestV = v; bestD = d; }
            }
            if (best == null || best != held || Mathf.Abs(bestV - heldValue) > Still) { held = best; heldValue = bestV; heldTime = 0; return; }
            heldTime += dt;
            if (heldTime < HoldSeconds) return;
            result[step].path = best; result[step].rest = rest[best]; result[step].full = bestV;
            step++; waitingForRest = true; held = null;
        }
    }
}
