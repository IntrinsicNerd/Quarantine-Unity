namespace Quarantine
{
    /// <summary>Dash values owned by other systems. The cockpit overlay reads them every frame; speed, heading, integrity and the clock
    /// it reads from the rig itself.</summary>
    public static class DashReadouts
    {
        /// <summary>Money in dollars. Free Roam has none (0) until step 17.</summary>
        public static int Money;
    }
}
