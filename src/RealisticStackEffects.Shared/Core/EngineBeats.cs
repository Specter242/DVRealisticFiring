using System;
using System.Collections.Generic;

namespace RealisticStackEffects.Core
{
    /// <summary>
    /// One engine's exhaust beats up a stack. A locomotive's engines share a
    /// stack but not a crank: an articulated or duplex engine's sets of
    /// drivers slip apart, and each set beats by its own (#321).
    /// </summary>
    public sealed class EngineBeats
    {
        private readonly ExhaustBeatCounter counter;

        /// <summary>Two per cylinder for a double-acting engine.</summary>
        public int PerTurn { get; }

        /// <summary>Beats crossed since the last reading.</summary>
        public int Crossed { get; private set; }

        /// <summary>Revolutions turned since the last reading, either way.</summary>
        public float Turned { get; private set; }

        /// <summary>How far past the last beat, 0 to 1 of a beat.</summary>
        public float SinceBeat { get; private set; }

        /// <summary>The exhaust's pressure at release, bar.</summary>
        public float Pressure { get; private set; }

        /// <summary>Whether its beats send steam up this stack now.</summary>
        public bool Blowing { get; private set; }

        public EngineBeats(int beatsPerTurn)
        {
            counter = new ExhaustBeatCounter(beatsPerTurn);
            PerTurn = beatsPerTurn;
        }

        /// <summary>
        /// Takes the engine's crank, exhaust pressure and whether its steam
        /// comes to this stack: a compound's high-pressure engine exhausts
        /// into the receiver, and one out of use not at all. The crank is
        /// followed either way, so joining in makes no false beat.
        /// </summary>
        public void Read(float crankRotation, float pressure, bool toStack)
        {
            Crossed = counter.Advance(crankRotation);
            Turned = counter.Turned;
            SinceBeat = counter.SinceBeat;
            Pressure = pressure;
            Blowing = toStack && pressure > PlumeModel.MinBeatPressure;
        }

        /// <summary>A test's beats in place of the engine's.</summary>
        public void Set(int crossed, float turned, float sinceBeat, float pressure)
        {
            Crossed = crossed;
            Turned = turned;
            SinceBeat = sinceBeat;
            Pressure = pressure;
            Blowing = pressure > PlumeModel.MinBeatPressure;
        }

        /// <summary>The hardest beat's pressure, bar: the first engine's unless another blows harder.</summary>
        public static float HardestPressure(IReadOnlyList<EngineBeats> engines)
        {
            var hardest = engines[0].Pressure;
            for (var i = 1; i < engines.Count; i++)
            {
                if (engines[i].Blowing)
                    hardest = Math.Max(hardest, engines[i].Pressure);
            }
            return hardest;
        }

        /// <summary>The beats up the stack a second, by the cranks' pace over <paramref name="dt"/> s.</summary>
        public static float PerSecond(IReadOnlyList<EngineBeats> engines, float dt)
        {
            var beats = 0f;
            for (var i = 0; i < engines.Count; i++)
            {
                if (engines[i].Blowing)
                    beats += Math.Abs(engines[i].Turned) * engines[i].PerTurn;
            }
            return dt > 0f ? beats / dt : 0f;
        }
    }
}
