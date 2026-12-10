using System;

namespace RealisticFiring.Core
{
    /// <summary>When an engine rebuilt by an upgrade (the S282's conversion to oil, or back to coal) comes out of the shops.</summary>
    public enum LiveConversionVerdict
    {
        /// <summary>Rebuilt now, where it stands.</summary>
        Now,

        /// <summary>Waiting until it is safe: rebuilt as soon as it is.</summary>
        WhenSafe,

        /// <summary>Rebuilt when the game next loads, as before.</summary>
        NextLoad,
    }

    /// <summary>What is known of an engine waiting to be rebuilt, read from the game each look.</summary>
    public struct LiveConversionFacts
    {
        /// <summary>A Multiplayer session with other players (host or guest): their games would not see the new engine coupled.</summary>
        public bool MultiplayerSession;

        /// <summary>
        /// The world is another game's, shown here: this game joined it as a guest, and stays in it after the
        /// session ends until it unloads (#204). Its engines are the host's: never rebuilt here.
        /// </summary>
        public bool HostsWorld;

        /// <summary>The engine has no save identity (ID and GUID), so it could not be built again as itself.</summary>
        public bool NoIdentity;

        /// <summary>Gadgets are fitted in its cab, which the game ties to the cab it would remove.</summary>
        public bool GadgetsFitted;

        /// <summary>A restoration still under way holds the engine.</summary>
        public bool InRestoration;

        /// <summary>Its speed, m/s, either way.</summary>
        public float Speed;

        /// <summary>Off the rails: its place on the track can't be kept.</summary>
        public bool Derailed;

        /// <summary>The player is aboard.</summary>
        public bool PlayerAboard;

        /// <summary>An AI engineer drives it, or a train it is in.</summary>
        public bool AiEngineer;

        /// <summary>Something else holds it from deletion (the game's preventDelete): a mod's order, a restoration's delivery.</summary>
        public bool HeldFromDeletion;

        /// <summary>Its track or the place it stands is not one the game can save (an unknown track).</summary>
        public bool TrackUnknown;
    }

 public static class LiveConversion
    {
        /// <summary>Standing: slower than this, m/s (0.36 km/h).</summary>
        public const float StandingSpeed = 0.1f;

        /// <summary>The verdict, and why it waits (null when <see cref="LiveConversionVerdict.Now"/>).</summary>
        public static LiveConversionVerdict Decide(LiveConversionFacts facts, out string why)
        {
            // Reasons that last the session: the next load.
            if (facts.HostsWorld)
            {
                why = "it is the host's engine, in the world of a multiplayer session";
                return LiveConversionVerdict.NextLoad;
            }
            if (facts.MultiplayerSession)
            {
                why = "in a multiplayer session";
                return LiveConversionVerdict.NextLoad;
            }
            if (facts.NoIdentity)
            {
                why = "it has no saved identity yet";
                return LiveConversionVerdict.NextLoad;
            }
            if (facts.GadgetsFitted)
            {
                why = "gadgets are fitted in its cab";
                return LiveConversionVerdict.NextLoad;
            }
            if (facts.InRestoration)
            {
                why = "it is still being restored";
                return LiveConversionVerdict.NextLoad;
            }

            // Reasons that pass: as soon as it is safe.
            if (facts.Derailed)
            {
                why = "it is off the rails";
                return LiveConversionVerdict.WhenSafe;
            }
            if (facts.TrackUnknown)
            {
                why = "it stands where its place can't be kept";
                return LiveConversionVerdict.WhenSafe;
            }
            // Aboard and driving before moving: the steadier reason, so an engine
            // drifting under the player isn't told as moving, then aboard, by turns.
            if (facts.PlayerAboard)
            {
                why = "you are aboard";
                return LiveConversionVerdict.WhenSafe;
            }
            if (facts.AiEngineer)
            {
                why = "an AI engineer has it";
                return LiveConversionVerdict.WhenSafe;
            }
            if (float.IsNaN(facts.Speed) || Math.Abs(facts.Speed) >= StandingSpeed)
            {
                why = "it is moving";
                return LiveConversionVerdict.WhenSafe;
            }
            if (facts.HeldFromDeletion)
            {
                why = "it is held for an order";
                return LiveConversionVerdict.WhenSafe;
            }
            why = null;
            return LiveConversionVerdict.Now;
        }

        /// <summary>A waiting engine's notice is told again for a new reason only after this long, s, unless its verdict changed.</summary>
        public const float RetellInterval = 60f;

        /// <summary>
        /// Whether to tell the player again: never told, a new verdict, or a new
        /// reason at least <see cref="RetellInterval"/> after the last notice.
        /// </summary>
        public static bool Retell(bool told, LiveConversionVerdict lastVerdict, string lastWhy, float lastTime,
            LiveConversionVerdict verdict, string why, float now) =>
            !told || verdict != lastVerdict || (why != lastWhy && now - lastTime >= RetellInterval);

        /// <summary>
        /// The player's notice for engine <paramref name="id"/>, rebuilt to
        /// burn oil (<paramref name="toOil"/>) or coal again: done, waiting for
        /// it to be safe, or waiting for the next load.
        /// </summary>
        public static string Notice(string id, bool toOil, LiveConversionVerdict verdict, string why) =>
            Notice(id, toOil ? "burning oil" : "burning coal again", verdict, why);

        /// <summary>
        /// The player's notice for engine <paramref name="id"/>, rebuilt to come out as <paramref name="comesOut"/>
        /// says ("burning oil", "with its stoker fitted"): done, waiting for it to be safe, or waiting for the next load.
        /// </summary>
        public static string Notice(string id, string comesOut, LiveConversionVerdict verdict, string why)
        {
            switch (verdict)
            {
                case LiveConversionVerdict.Now:
                    return $"{id} is out of the shops, {comesOut}.";
                case LiveConversionVerdict.WhenSafe:
                    return $"{id} goes to the shops once it can ({why}): standing, with nobody aboard. It comes out {comesOut}.";
                default:
                    return $"{id} comes out of the shops {comesOut} when the game next loads ({why}).";
            }
        }
    }
}
