namespace RealisticFiring.Core
{
    /// <summary>
    /// The two notices a new player gets, each once: on the first engine, how
    /// to light its fire (or where the next step is shown, if it is lit), and
    /// once that fire has caught, the fireman. Lighting a cold engine is what
    /// players ask about most, and one long notice held everything at once.
    /// </summary>
    public static class FirstFire
    {
        /// <summary>
        /// On the player's first engine: <paramref name="nextStep"/> is the
        /// overlay's own line while the fire is not <paramref name="lit"/>;
        /// <paramref name="overlay"/> names where the steps are shown, and
        /// <paramref name="orders"/> how the fireman gets his orders.
        /// </summary>
        public static string First(bool lit, string nextStep, string overlay, string orders) => lit
            ? $"Realistic Firing: the fire is lit. {overlay} shows your next step. The fireman can fire and feed for you: {orders}."
            : $"Realistic Firing: {nextStep} {overlay} shows each step. Once the fire is lit, the fireman can fire and feed for you.";

        /// <summary>As the first fire the player lights has caught.</summary>
        public static string Caught(string orders) => $"The fire has caught. The fireman can fire and feed for you now: {orders}.";

        /// <summary>Where the next step is shown: the overlay by its key, or, in VR or with no key, the tablet.</summary>
        public static string Overlay(string key, bool vr, bool commsTablet) => !vr && key != null
            ? $"The fire overlay ({key})"
            : commsTablet ? "The Firing app on the Comms Tablet" : "The firing tablet";

        /// <summary>How the fireman gets his orders: his key, or, in VR or with none, the tablet.</summary>
        public static string Orders(string key, bool vr, bool commsTablet) => !vr && key != null
            ? $"press {key} for his orders"
            : commsTablet ? "his orders are in the Firing app on the Comms Tablet" : "his orders are on the firing tablet's Fireman page";
    }
}
