using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// How a hand starts, regulates, and stops an injector: water then steam
    /// to its priming notch to start, the steam wide open once it sings, and
    /// steam then water to stop, so a non-lifter runs none out of the
    /// overflow. The fireman works his backup injector so; another mod's
    /// driver (AI Engineer on an engine with no fireman of this mod, tracker
    /// #333) works the injector through it too, one step a tick.
    /// </summary>
    public static class InjectorDrive
    {
        /// <summary>The water valve a two-valve injector is started on, before it is regulated; at least its least.</summary>
        public const float StartWater = 0.6f;

        /// <summary>
        /// Where the injector's valves go next.
        /// </summary>
        /// <param name="on">Whether it should feed at all.</param>
        /// <param name="feed">Once it sings, the water valve (or the one lever) wanted, 0 to 1.</param>
        /// <param name="state">The injector's state now.</param>
        /// <param name="lever">Its water valve (or one lever) now.</param>
        /// <param name="steamValve">Whether it has its own steam valve.</param>
        /// <param name="steam">That steam valve now.</param>
        /// <param name="least">The least water valve it is worked at.</param>
        /// <param name="pressure">Boiler pressure, as <paramref name="startPressure"/> is given.</param>
        /// <param name="startPressure">The least pressure it starts at.</param>
        /// <param name="tenderWater">Water left in the tender.</param>
        /// <param name="crack">The one lever's opening the jet takes hold at.</param>
        /// <param name="fixedWater">
        /// A notched steam valve over a fixed water passage (the JK3's lifting
        /// injectors): primed on its priming notch and fed wide open, with no
        /// water to regulate.
        /// </param>
        /// <returns>The water valve (or one lever) and the steam valve (0 where it has none).</returns>
        public static (float Water, float Steam) Step(bool on, float feed, InjectorState state, float lever, bool steamValve,
            float steam, float least, float pressure, float startPressure, float tenderWater, float crack,
            bool fixedWater = false)
        {
            on &= tenderWater > 0f;
            feed = Math.Max(0f, Math.Min(1f, feed));
            if (steamValve)
            {
                var start = Math.Max(least, StartWater);
                switch (state)
                {
                    case InjectorState.Off:
                    case InjectorState.NoWater when tenderWater > 0f:
                        var go = on && pressure >= startPressure;
                        return (go ? start : 0f, go && lever > InjectorSpec.OpenThreshold + 0.05f ? InjectorSpec.SteamPrime : 0f);
                    case InjectorState.Priming:
                    case InjectorState.Hot:
                        return on ? (start, InjectorSpec.SteamPrime) : (0f, 0f);
                    case InjectorState.Working:
                        return on ? (Math.Max(Math.Max(least, InjectorSpec.OpenThreshold + 0.03f), feed), 1f) : (0f, 0f);
                    default:
                        // Low pressure, a dry tender, or a broken jet: steam shut, then the water.
                        return (steam < InjectorSpec.SteamPrimeFrom ? 0f : lever, 0f);
                }
            }
            var opening = fixedWater ? InjectorSpec.SteamPrime : 0.5f * crack;
            switch (state)
            {
                case InjectorState.Off:
                    return (on && pressure >= startPressure ? opening : 0f, 0f);
                case InjectorState.Priming:
                case InjectorState.Hot:
                    return (on ? opening : 0f, 0f);
                case InjectorState.Working:
                    if (fixedWater)
                        return (on ? 1f : 0f, 0f);
                    return (on ? Math.Max(Math.Max(least, InjectorSpec.OpenThreshold + 0.03f), feed) : 0f, 0f);
                default:
                    return (0f, 0f);
            }
        }
    }
}
