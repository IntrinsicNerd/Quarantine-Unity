namespace Quarantine
{
    /// <summary>Dash values owned by other systems. The cockpit overlay reads them every frame; speed, heading, integrity and the clock
    /// it reads from the rig itself.</summary>
    public static class DashReadouts
    {
        /// <summary>Money in dollars. Free Roam starts at 0; fares (step 17, <see cref="FareSystem"/>) pay into it.</summary>
        public static int Money;
    }
}
