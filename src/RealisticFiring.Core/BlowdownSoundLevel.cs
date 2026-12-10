using System;

namespace RealisticFiring.Core
{
 public static class BlowdownSoundLevel
    {
        /// <summary>The gain at volume 1, #213's, dB.</summary>
        public const float BaseGainDb = 4f;

        /// <summary>The slider's default and its top.</summary>
        public const float DefaultVolume = 2f;
        public const float MostVolume = 3f;

        /// <summary>The gain put on the clip at <paramref name="volume"/> before its peaks are rounded off, dB; -∞ at 0.</summary>
        public static float GainDb(float volume)
        {
            if (!(volume > 0f))
                return float.NegativeInfinity;
            return BaseGainDb + 20f * (float)Math.Log10(Math.Min(volume, MostVolume));
        }

        /// <summary>The volume as the clip is made for it: to the slider's tenth, 0 to <see cref="MostVolume"/>.</summary>
        public static float Step(float volume)
        {
            if (float.IsNaN(volume) || volume <= 0f)
                return 0f;
            return (float)Math.Round(Math.Min(volume, MostVolume), 1);
        }

        /// <summary>
        /// <paramref name="samples"/> louder by <see cref="GainDb"/> at <paramref name="volume"/>, in place, each
        /// through a tanh limiter so none reaches full scale (silent at 0); returns the largest magnitude left.
        /// </summary>
        public static float Apply(float[] samples, float volume = 1f)
        {
            if (samples == null)
                return 0f;
            var db = GainDb(volume);
            var gain = float.IsNegativeInfinity(db) ? 0f : (float)Math.Pow(10.0, db / 20.0);
            var peak = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var v = (float)Math.Tanh(samples[i] * gain);
                samples[i] = v;
                peak = Math.Max(peak, Math.Abs(v));
            }
            return peak;
        }
    }
}
