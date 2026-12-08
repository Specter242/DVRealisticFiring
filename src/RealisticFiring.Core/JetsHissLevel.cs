using System;

namespace RealisticFiring.Core
{
 public static class JetsHissLevel
    {
        /// <summary>The source's volume wide open at 200 psi (was 0.35).</summary>
        public const float Loudest = 0.28f;

        /// <summary>How steeply the volume follows the share of the steam (was 0.5).</summary>
        public const float Exponent = 1f;

        /// <summary>The volume for <paramref name="share"/> of the jets' full steam, 0 to <see cref="Loudest"/>.</summary>
        public static float Volume(float share)
        {
            if (float.IsNaN(share) || !(share > 0f))
                return 0f;
            return Loudest * (float)Math.Pow(Math.Min(1f, share), Exponent);
        }
    }
}
