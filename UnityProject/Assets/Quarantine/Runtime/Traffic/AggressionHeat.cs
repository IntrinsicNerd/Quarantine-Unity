using UnityEngine;

namespace Quarantine
{
    /// <summary>
    /// Step 22 reactive aggression ("heat"), OUR DESIGN (docs/TRAFFIC.md "Reactive aggression"). With Settings ▸ Gameplay ▸
    /// Aggression source = Reactive, heat rises with the player's violence (a pedestrian killed +10, an attack on a car +15,
    /// a car wrecked +25 more) and, after <see cref="GameSettings.heatQuietSeconds"/> with no new violence, falls steadily
    /// from 100 to 0 in <see cref="GameSettings.heatDecaySeconds"/>. Hitting a car or pedestrian that is aggro'd toward the
    /// cab (self-defence) adds nothing. Fixed = 0 always (the hostile share is the slider). A system whose profile is Gentle
    /// reads 0 (<see cref="Level"/>), and heat never rises while both profiles are Gentle. Owned and ticked by TrafficSystem.
    /// </summary>
    public sealed class AggressionHeat
    {
        public const float Max = 100, PedKill = 10, CarAttack = 15, CarWreck = 25;

        public float Value { get; private set; }
        /// <summary>Seconds since the last heat-raising act.</summary>
        public float Quiet { get; private set; }
        /// <summary>Acts that raised heat, and hits on aggro'd actors that did not (tests, F3).</summary>
        public int Raises { get; private set; }
        public int SelfDefence { get; private set; }

        public static bool Reactive(GameSettings s) => s != null && s.aggressionSource == AggressionSource.Reactive;

        /// <summary>Heat 0..1 as one system (car or ped profile <paramref name="profile"/>) sees it: 0 in Fixed or Gentle.</summary>
        public float Level(GameSettings s, AiProfile profile) => !Reactive(s) || profile == AiProfile.Gentle ? 0 : Value / Max;

        /// <summary>A violent act on an actor; <paramref name="selfDefence"/> = it was aggro'd toward the cab (adds nothing).</summary>
        public void Add(GameSettings s, float amount, bool selfDefence)
        {
            if (!Reactive(s) || (s.carAi == AiProfile.Gentle && s.pedAi == AiProfile.Gentle)) return;
            if (selfDefence) { SelfDefence++; return; }
            Value = Mathf.Min(Max, Value + amount);
            Quiet = 0;
            Raises++;
        }

        public void Tick(GameSettings s, float dt)
        {
            if (!Reactive(s) || (s.carAi == AiProfile.Gentle && s.pedAi == AiProfile.Gentle)) { Value = 0; Quiet = 0; return; }
            Quiet += dt;
            if (Quiet > s.heatQuietSeconds) Value = Mathf.MoveTowards(Value, 0, Max / Mathf.Max(1f, s.heatDecaySeconds) * dt);
        }

        public void Clear() { Value = 0; Quiet = 0; }
    }
}
