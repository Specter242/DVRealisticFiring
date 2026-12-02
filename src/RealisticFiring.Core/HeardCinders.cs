namespace RealisticFiring.Core
{
    /// <summary>
    /// On a multiplayer guest: the live coal the host's grate has thrown up
    /// the stack, as its running count (<see cref="FireModel.ShakeCinders"/>)
    /// is heard, and what of it the guest's stack has yet to throw. The first
    /// count heard, and the first after a <see cref="Gap"/>, is where the
    /// count stands and no shake made now. Each rise heard from there is kept
    /// until the stack takes it, however many counts come before it is drawn.
    /// </summary>
    public sealed class HeardCinders
    {
        /// <summary>
        /// The host's state of a fire comes four times a second to a player in
        /// reach. After this long without it, in s, what the grate has thrown
        /// since the last is not a burst to show now.
        /// </summary>
        public const double Gap = 2.0;

        private double heardAt = double.NegativeInfinity;
        private float waiting;

        /// <summary>Whether the host's count has been heard.</summary>
        public bool Any => !double.IsNegativeInfinity(heardAt);

        /// <summary>The host's count as last heard, in kg.</summary>
        public float Count { get; private set; }

        /// <summary>
        /// Hears the host's count at <paramref name="now"/> (s of a monotonic
        /// clock). False, with nothing changed, for one that is no mass.
        /// </summary>
        public bool Hear(float count, double now)
        {
            if (!(count >= 0f) || float.IsInfinity(count))
                return false;
            var baseline = !(now - heardAt <= Gap);
            heardAt = now;
            if (baseline)
            {
                Count = count;
            }
            else if (count > Count)
            {
                // It only grows: one lower was sent earlier.
                waiting += count - Count;
                Count = count;
            }
            return true;
        }

        /// <summary>Takes what has been thrown since the last time, in kg.</summary>
        public float Take()
        {
            var taken = waiting;
            waiting = 0f;
            return taken;
        }
    }
}
