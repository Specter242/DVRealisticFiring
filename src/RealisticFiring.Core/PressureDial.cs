using System;

namespace RealisticFiring.Core
{
    /// <summary>Paired face layouts. The drivers continue to supply gauge bar on either face.</summary>
    public sealed class PressureDial
    {
        public static readonly PressureDial Stoker = new PressureDial("STOKER", 7, 1, 120, 20);
        public static readonly PressureDial FrontJets = new PressureDial("FRONT JETS", 5, 1, 80, 20);
        public static readonly PressureDial Fines = new PressureDial("FINES", 5, 1, 80, 20);
        public static readonly PressureDial FeedPump = new PressureDial("FEED PUMP", 5, 1, 80, 20);
        public static readonly PressureDial Feedwater = new PressureDial("FEEDWATER", 30, 5, 500, 100);
        public static readonly PressureDial Booster = new PressureDial("BOOSTER", 25, 5, 400, 100);
        public static readonly PressureDial Atomizer = new PressureDial("ATOMIZER", 18, 3, 300, 50);

        public readonly string Title;
#if PUBLIC_RELEASE
        // The public build's faces are metric only (owner, 2026-12-16: the units choice is not public).
        public readonly Scale Metric;

        private PressureDial(string title, float bar, float barStep, float otherMax, float otherStep)
        {
            Title = title;
            Metric = new Scale(bar, barStep);
        }

        public byte[] Render(int size, float startRad, float sweepRad, bool everyCore = false)
        {
            var scale = Metric;
#else
        public static PressureDial Chest(float spanBar) =>
            new PressureDial("STEAM CHEST", spanBar, spanBar / 6, 50 * (float)Math.Ceiling(spanBar * DisplayUnits.PsiPerBar / 50), 50);

        public readonly Scale Metric, Imperial;

        private PressureDial(string title, float bar, float barStep, float psi, float psiStep)
        {
            Title = title;
            Metric = new Scale(bar, barStep, false);
            Imperial = new Scale(psi, psiStep, true);
        }

        public Scale For(bool imperial) => imperial ? Imperial : Metric;

        // At the same point on the bezel, the same soot and rust stay in place on switching units.
        public byte[] Render(int size, bool imperial, float startRad, float sweepRad, bool everyCore = false)
        {
            var scale = For(imperial);
#endif
            int seed = 17;
            foreach (char ch in Title)
                seed = unchecked(31 * seed + ch);
            var pixels = GaugeFaceArt.RenderPixels(size, scale.Max, scale.Step, startRad, sweepRad, seed, everyCore);
            var radius = size * .5f;
            var center = radius - .5f;
            var count = (int)Math.Round(scale.Max / scale.Step);
            var height = radius * (count > 7 ? .145f : scale.Max >= 100 ? .16f : .19f);
            for (int i = 0; i <= count; i++)
            {
                var angle = startRad + sweepRad * i / count;
                var x = center + .535f * radius * (float)Math.Cos(angle);
                var y = center + .535f * radius * (float)Math.Sin(angle);
                DialLettering.Draw(pixels, size, x, y, (i * scale.Step).ToString("0"), height, .84f);
            }
            DialLettering.Draw(pixels, size, center, center - .59f * radius, Title, .113f * radius, .95f);
            bool duplex = this == FrontJets;
            DialLettering.Draw(pixels, size, center, center - .285f * radius,
                (duplex ? "L/R " : "") + scale.Unit, (duplex ? .109f : .135f) * radius, .86f, duplex);
            return pixels;
        }

        public readonly struct Scale
        {
            public readonly float Max, Step, FullScaleBar;
            public readonly string Unit;
#if PUBLIC_RELEASE
            internal Scale(float max, float step)
            {
                Max = max;
                Step = step;
                FullScaleBar = max;
                Unit = "bar";
            }
#else
            internal Scale(float max, float step, bool imperial)
            {
                Max = max;
                Step = step;
                FullScaleBar = imperial ? max / DisplayUnits.PsiPerBar : max;
                Unit = imperial ? "PSI" : "bar";
            }
#endif

            public float Fraction(float gaugeBar) => Math.Max(0f, Math.Min(1f, gaugeBar / FullScaleBar));
            public float Angle(float gaugeBar, float from, float to) => from + Fraction(gaugeBar) * (to - from);
        }
    }
}
