namespace RealisticFiring.Core
{
 public sealed class CallWatch
    {
        /// <summary>A call older than this, s, is news to nobody: it was made before this game could see it.</summary>
        public const float Fresh = 10f;

        /// <summary>The least time between two notices, s: as long as one is on the screen.</summary>
        public const double LeastInterval = 4.0;

        /// <summary>How long the player's own press keeps its calls quiet, s: past any answer from the host.</summary>
        public const double OwnWindow = 5.0;

        private object engine;
        private FiremanCall heard;
        private FiremanCall waiting;
        private double toldAt = double.NegativeInfinity;

        private object ownEngine;
        private double ownAt = double.NegativeInfinity;
        private int own;

        /// <summary>The player here pressed <paramref name="on"/>'s call, from <paramref name="before"/> to <paramref name="after"/>.</summary>
        public void MadeHere(object on, FiremanCall before, FiremanCall after, double now)
        {
            if (!ReferenceEquals(on, ownEngine) || now - ownAt > OwnWindow)
                own = 0;
            ownEngine = on;
            ownAt = now;
            own |= Bit(before) | Bit(after);
            if (!ReferenceEquals(on, engine))
                return;
            heard = after;
            waiting = FiremanCall.None;
        }

        /// <summary>
        /// The call to tell the player of now, or None. <paramref name="aboard"/>
        /// is the engine they are on, null for none, with its call and how
        /// long that has left, s.
        /// </summary>
        public FiremanCall Look(object aboard, FiremanCall call, float left, double now)
        {
            if (!ReferenceEquals(aboard, engine))
            {
                engine = aboard;
                heard = call;
                waiting = FiremanCall.None;
                return FiremanCall.None;
            }
            if (aboard == null)
                return FiremanCall.None;
            if (call != heard)
            {
                heard = call;
                waiting = ReferenceEquals(aboard, ownEngine) && now - ownAt <= OwnWindow && (own & Bit(call)) != 0 ? FiremanCall.None : call;
            }
            if (waiting == FiremanCall.None)
                return FiremanCall.None;
            if (!(left >= AutoFiremanBase.CallTime - Fresh))
            {
                waiting = FiremanCall.None;
                return FiremanCall.None;
            }
            if (now - toldAt < LeastInterval)
                return FiremanCall.None;
            toldAt = now;
            var told = waiting;
            waiting = FiremanCall.None;
            return told;
        }

        /// <summary>Forgets the engine and its call: outside a session there is nobody to hear.</summary>
        public void Clear()
        {
            engine = ownEngine = null;
            heard = waiting = FiremanCall.None;
            own = 0;
        }

        private static int Bit(FiremanCall call) => call == FiremanCall.None ? 0 : 1 << (int)call;
    }
}
