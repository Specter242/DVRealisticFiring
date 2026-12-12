using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Visual state of one grate zone for the firebox bed, lumps, flames, and
    /// wall lighting. Purely visual—never alters simulation physics—designed so
    /// a crew firing without the overlay can read bed thickness and banking by
    /// eye through the firehole:
    /// <list type="bullet">
    /// <item><b>Thin (&lt; 42 % of zone share):</b> clean burning coal
    /// brightens earlier toward dazzling white-hot as draft rushes through,
    /// warning before bare grate bars appear at 16 %.</item>
    /// <item><b>Ideal (~42–65 %):</b> lively bright yellow-white with fresh
    /// coal catching rapidly.</item>
    /// <item><b>Heavy / banked (&gt; 65 %):</b> the deeper bed's top crust
    /// shifts visibly duller orange-red, keeps less cross-zone glare lift, and
    /// shows dark fresh coal accumulating on top instead of washing out.</item>
    /// </list>
    /// </summary>
    public static class BedVisuals
    {
        /// <summary>Burning share of a zone's coal at which the zone glows all through.</summary>
        public const float LitShare = 0.5f;

        /// <summary>Share of zone capacity below which a clean burning zone starts brightening white-hot.</summary>
        public const float ThinShare = 0.42f;

        /// <summary>Share of zone capacity below which grey ash becomes visible on the surface.</summary>
        public const float AshShowShare = 0.30f;

        /// <summary>Share of zone capacity above which the top of the bed begins dulling as a heavy/banked layer.</summary>
        public const float HeavyStart = 0.65f;

        /// <summary>Share of zone capacity at which heavy/banked surface dulling reaches full effect.</summary>
        public const float HeavyFull = 1.15f;

        /// <summary>Maximum surface glow cap reduction on a fully banked zone.</summary>
        public const float HeavyDulling = 0.32f;

        /// <summary>Multiplicative cooling of the top surface on a fully banked zone (visible at moderate cruise too).</summary>
        public const float HeavyBurnScale = 0.24f;

        /// <summary>Share of the whole fire's forcing blended into a cooler zone (kept low so banks stand out).</summary>
        public const float NeighborForcingBlend = 0.20f;

        /// <summary>How far ash holds a zone's glow below white: by this much at a zone that is all ash.</summary>
        public const float DirtyFireDulling = 0.55f;

        /// <summary>Fresh-coal darkness retained at full forcing on a normal/thin bed.</summary>
        public const float ForcedGreenShows = 0.50f;

        /// <summary>Fresh-coal darkness retained at full forcing on a heavy/banked bed.</summary>
        public const float HeavyGreenShows = 0.85f;

        public readonly struct ZoneLook
        {
            public ZoneLook(float forcing, float targetHeat, float green, float cover, float ash, float clinker)
            {
                Forcing = forcing;
                TargetHeat = targetHeat;
                Green = green;
                Cover = cover;
                Ash = ash;
                Clinker = clinker;
            }

            public float Forcing { get; }
            public float TargetHeat { get; }
            public float Green { get; }
            public float Cover { get; }
            public float Ash { get; }
            public float Clinker { get; }
        }

        public static ZoneLook Evaluate(
            bool fireOn,
            float coal,
            float burning,
            float fresh,
            float ashMass,
            float clinkerMass,
            float zoneShare,
            float ownForcing,
            float fireForcing)
        {
            var c = Math.Max(0f, Smoothing.Finite(coal));
            var b = Math.Max(0f, Smoothing.Finite(burning));
            var fr = Math.Max(0f, Smoothing.Finite(fresh));
            var a = Math.Max(0f, Smoothing.Finite(ashMass));
            var cl = Math.Max(0f, Smoothing.Finite(clinkerMass));
            var share = zoneShare > 1e-5f ? c / zoneShare : 0f;
            var own = Smoothing.Clamp01(Smoothing.Finite(ownForcing));
            var whole = Smoothing.Clamp01(Smoothing.Finite(fireForcing));

            // Keep most of a zone's own forcing so choked heavy zones visibly dull beside thin active zones.
            var zoneForcing = Math.Max(own, own + NeighborForcingBlend * (whole - own));
            var lit = fireOn && c > 0f ? Smoothing.Clamp01(b / c / LitShare) : 0f;
            var dirt = Smoothing.Clamp01(1.5f * a / (a + c + 0.1f));

            // Thin, clean burning spots brighten early toward incandescent white-hot.
            var thin = fireOn && b > 0f ? 1f - Smoothing.Clamp01(share / ThinShare) : 0f;

            // Thick/banked coal cools and dulls the visible top crust of the bed.
            var heavy = SmoothStep(HeavyStart, HeavyFull, share);
            var burn = lit * (0.2f + 0.8f * zoneForcing) * (1f - HeavyBurnScale * heavy);

            var rawGlow = Smoothing.Clamp01(burn + (1f - burn) * (0.72f * thin * (1f - dirt)));
            var cap = Math.Min(1f - DirtyFireDulling * dirt, 1f - HeavyDulling * heavy);
            var targetHeat = Math.Max(0f, Math.Min(rawGlow, cap));

            var green = c > 0f ? Smoothing.Clamp01(fr / c) : 0f;
            var greenShow = ForcedGreenShows + (HeavyGreenShows - ForcedGreenShows) * heavy;
            var cover = green * (1f - (1f - greenShow) * zoneForcing * zoneForcing);

            // Grey ash shows only where coal has burned down thin.
            var ash = dirt * (1f - Smoothing.Clamp01(share / AshShowShare));
            var clinker = Smoothing.Clamp01(1.2f * cl / (cl + c + 0.1f));

            return new ZoneLook(zoneForcing, targetHeat, green, cover, ash, clinker);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            var t = Smoothing.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
