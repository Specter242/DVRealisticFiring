using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public class BedVisualsTests
    {
        private const float ZoneShare = 10f; // 90 kg firebox / 9 zones

        [Fact]
        public void UnlitOrEmptyZoneHasNoGlow()
        {
            var unlit = BedVisuals.Evaluate(false, 5f, 5f, 0f, 0f, 0f, ZoneShare, 0.5f, 0.5f);
            Assert.Equal(0f, unlit.TargetHeat);

            var empty = BedVisuals.Evaluate(true, 0f, 0f, 0f, 0f, 0f, ZoneShare, 0.5f, 0.5f);
            Assert.Equal(0f, empty.TargetHeat);
            Assert.Equal(0f, empty.Cover);
        }

        [Fact]
        public void ThinIdealHeavyAndBankedZonesReadInClearBrightnessOrder()
        {
            // Clean burning zones under steady working forcing.
            BedVisuals.ZoneLook AtShare(float share, float forcing) =>
                BedVisuals.Evaluate(true, share * ZoneShare, share * ZoneShare, 0f, 0f, 0f, ZoneShare, forcing, forcing);

            // Hard work
            var thinHard = AtShare(0.25f, 0.85f);
            var idealHard = AtShare(0.50f, 0.85f);
            var heavyHard = AtShare(0.85f, 0.85f);
            var bankedHard = AtShare(1.15f, 0.85f);

            Assert.True(thinHard.TargetHeat > idealHard.TargetHeat, $"thin {thinHard.TargetHeat:F3} > ideal {idealHard.TargetHeat:F3}");
            Assert.True(idealHard.TargetHeat > heavyHard.TargetHeat + 0.04f, $"ideal {idealHard.TargetHeat:F3} > heavy {heavyHard.TargetHeat:F3}");
            Assert.True(heavyHard.TargetHeat > bankedHard.TargetHeat + 0.08f, $"heavy {heavyHard.TargetHeat:F3} > banked {bankedHard.TargetHeat:F3}");
            Assert.True(bankedHard.TargetHeat < 0.72f, $"banked hard should drop visibly orange, got {bankedHard.TargetHeat:F3}");

            // Moderate cruise: heavy/banked must still read noticeably duller than ideal!
            var thinCruise = AtShare(0.25f, 0.45f);
            var idealCruise = AtShare(0.50f, 0.45f);
            var bankedCruise = AtShare(1.10f, 0.45f);

            Assert.True(thinCruise.TargetHeat > idealCruise.TargetHeat + 0.08f);
            Assert.True(idealCruise.TargetHeat > bankedCruise.TargetHeat + 0.10f);
        }

        [Fact]
        public void FreshCoalStaysVisiblyDarkerOnHeavyBankThanOnNormalBed()
        {
            // Same 40% fresh coal share, same hard forcing.
            var normal = BedVisuals.Evaluate(true, 5f, 3f, 2f, 0f, 0f, ZoneShare, 0.9f, 0.9f);
            var banked = BedVisuals.Evaluate(true, 11f, 6.6f, 4.4f, 0f, 0f, ZoneShare, 0.9f, 0.9f);

            Assert.True(banked.Cover > normal.Cover * 1.3f, $"banked cover {banked.Cover:F3} vs normal {normal.Cover:F3}");
        }

        [Fact]
        public void ChokedZoneBesideHotFireKeepsDistinctLowerForcing()
        {
            var choked = BedVisuals.Evaluate(true, 10f, 10f, 0f, 0f, 0f, ZoneShare, 0.25f, 0.90f);
            var active = BedVisuals.Evaluate(true, 4f, 4f, 0f, 0f, 0f, ZoneShare, 0.90f, 0.90f);

            Assert.True(choked.Forcing < 0.42f, $"choked forcing {choked.Forcing:F3} should not wash out toward fire forcing");
            Assert.True(active.TargetHeat - choked.TargetHeat > 0.40f, $"active {active.TargetHeat:F3} vs choked {choked.TargetHeat:F3}");
        }

        [Fact]
        public void DirtyThinZoneIsDulledByAshRatherThanWhiteHot()
        {
            var ideal = BedVisuals.Evaluate(true, 5f, 5f, 0f, 0f, 0f, ZoneShare, 0.6f, 0.6f);
            var cleanThin = BedVisuals.Evaluate(true, 2f, 2f, 0f, 0f, 0f, ZoneShare, 0.6f, 0.6f);
            var dirtyThin = BedVisuals.Evaluate(true, 2f, 2f, 0f, 6f, 0f, ZoneShare, 0.6f, 0.6f);

            Assert.True(cleanThin.TargetHeat > ideal.TargetHeat + 0.08f, $"cleanThin {cleanThin.TargetHeat:F3} vs ideal {ideal.TargetHeat:F3}");
            Assert.True(dirtyThin.TargetHeat < 0.50f, $"dirtyThin {dirtyThin.TargetHeat:F3}");
            Assert.True(dirtyThin.Ash > 0.25f);
        }

        [Fact]
        public void GlowChangesSmoothlyAcrossDepthRange()
        {
            var last = BedVisuals.Evaluate(true, 0.5f, 0.5f, 0f, 0f, 0f, ZoneShare, 0.7f, 0.7f).TargetHeat;
            for (var share = 0.06f; share <= 1.5f; share += 0.01f)
            {
                var heat = BedVisuals.Evaluate(true, share * ZoneShare, share * ZoneShare, 0f, 0f, 0f, ZoneShare, 0.7f, 0.7f).TargetHeat;
                Assert.InRange(heat - last, -0.025f, 0.025f);
                last = heat;
            }
        }
    }
}
