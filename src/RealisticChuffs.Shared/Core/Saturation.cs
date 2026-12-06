using System;

namespace RealisticChuffs.Core
{
    /// <summary>Saturated steam, as the cylinders and the exhaust both take it.</summary>
    public static class Saturation
    {
        /// <summary>Saturated steam's temperature at an absolute pressure in bar, in °C (within 3 °C from 1 to 20 bar).</summary>
        public static float Temperature(float pressure) =>
            99.6f * (float)Math.Pow(Math.Max(0.05f, pressure), 0.25);
    }
}
