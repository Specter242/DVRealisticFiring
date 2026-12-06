using System;
using RealisticFiring.Core;

namespace RealisticChuffs.Core
{
    // The panting of a drifting engine, from Realistic Firing's drifting model
    // (Drifting): its part of the shared chuff voice, compiled only into
    // Realistic Firing. Realistic Chuffs has no drifting model, and its
    // drifting engines are as quiet as the game's.
    public static partial class ChuffVoice
    {
        /// <summary>
        /// A drifting engine's panting, 0 to about <see cref="BreathLoudness"/>
        /// × 1.5: as loud as its cylinders pump (<paramref name="pumpingMep"/>,
        /// bar, the drifting drag's mean pressure, against the drag hooked up),
        /// a little louder while the snifting valves draw in air.
        /// </summary>
        public static float Breath(float pumpingMep, bool sniftingOpen)
        {
            var share = Math.Min(1.5f, Math.Abs(pumpingMep) / Drifting.DragHookedUp);
            return BreathLoudness * share * (sniftingOpen ? 1.3f : 1f);
        }
    }
}
