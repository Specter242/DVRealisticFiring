using System;

namespace RealisticFiring.Core
{
 public static class BoilerTilt
    {
        // Under this much rise over the half length, in half diameters, the boiler is level.
        private const double Level = 1e-5;

        /// <summary>
        /// The level at the backhead, 0 to 1, of a barrel <paramref name="aspect"/>
        /// times as long as wide, <paramref name="fill"/> full, standing on
        /// <paramref name="grade"/> (rise over run, its front up).
        /// </summary>
        public static float AtBackhead(float fill, float grade, float aspect)
        {
            if (float.IsNaN(fill) || float.IsNaN(grade) || float.IsInfinity(grade) || !(aspect > 0f))
                return fill;
            // The surface's height at either end over its middle's, in half diameters.
            var rise = aspect * (double)grade;
            if (Math.Abs(rise) < Level || fill <= 0f || fill >= 1f)
                return fill;
            var half = Math.Abs(rise);
            double low = -1.0 - half, high = 1.0 + half;
            for (var i = 0; i < 40; i++)
            {
                var middle = 0.5 * (low + high);
                if ((FullTo(middle + half) - FullTo(middle - half)) / (2.0 * half) < fill)
                    low = middle;
                else
                    high = middle;
            }
            return (float)Share(0.5 * (low + high) + rise);
        }

        // The share of a round barrel under a height, in half diameters from its middle.
        private static double Share(double u)
        {
            if (u <= -1.0)
                return 0.0;
            if (u >= 1.0)
                return 1.0;
            return 0.5 + (u * Math.Sqrt(1.0 - u * u) + Math.Asin(u)) / Math.PI;
        }

        // Share summed from an empty barrel up to a height.
        private static double FullTo(double u)
        {
            if (u <= -1.0)
                return 0.0;
            if (u >= 1.0)
                return u;
            var root = Math.Sqrt(1.0 - u * u);
            return 0.5 * u + (u * Math.Asin(u) + root - root * root * root / 3.0) / Math.PI;
        }
    }
}
