using System;

namespace RealisticFiring.Core
{
 public readonly struct GlassScale
    {
        /// <summary>A glass showing less of the boiler than this is taken for a misreading.</summary>
        public const float LeastSpan = 0.05f;

        private GlassScale(float foot, float top, float crown)
        {
            Foot = foot;
            Top = top;
            Crown = (crown - foot) / (top - foot);
        }

        /// <summary>The glass's foot and top, in boiler levels.</summary>
        public float Foot { get; }
        public float Top { get; }
        public float Span => Top - Foot;

        /// <summary>The crown sheet on the glass's scale: 0 at its foot, less under it.</summary>
        public float Crown { get; }

        /// <summary>A boiler level on the glass's scale, under 0 or over 1 out of sight.</summary>
        public float Read(float level) => (level - Foot) / Span;

        /// <summary>The boiler level of a reading.</summary>
        public float Level(float reading) => Foot + reading * Span;

        /// <summary>
        /// The scale for a boiler whose cab's glass shows <paramref name="glass"/>,
        /// its foot never under the crown sheet nor its top over the steam
        /// outlet; the crown sheet to the outlet where no glass is known.
        /// </summary>
        public static GlassScale For(float crown, float outlet, (float Foot, float Top)? glass)
        {
            if (!(outlet > crown))
                outlet = 1f;
            if (glass.HasValue)
            {
                var foot = Math.Max(crown, glass.Value.Foot);
                var top = Math.Min(outlet, glass.Value.Top);
                if (top - foot >= LeastSpan)
                    return new GlassScale(foot, top, crown);
            }
            return new GlassScale(crown, outlet, crown);
        }

        /// <summary>
        /// What a cab glass shows of the boiler, from its own reading of a
        /// level: the last level it reads empty at and the first it reads full
        /// at over that; null for one that never does both.
        /// </summary>
        public static (float Foot, float Top)? Shown(Func<float, float> show)
        {
            const int steps = 2000;
            float? foot = null;
            for (var i = 0; i <= steps; i++)
            {
                var level = i / (float)steps;
                var reads = show(level);
                if (reads <= 1e-4f)
                    foot = level;
                else if (foot.HasValue && reads >= 1f - 1e-4f)
                    return (foot.Value, level);
            }
            return null;
        }
    }
}
