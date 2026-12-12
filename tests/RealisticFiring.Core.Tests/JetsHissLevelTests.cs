using System;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    /// <summary>The over-fire jets' hiss against their steam (#192).</summary>
    public class JetsHissLevelTests
    {
        private static double Db(float v) => 20 * Math.Log10(v);

        // The S282's six large jets on a 200 psi boiler: the valve throttles the nozzles' pressure in proportion.
        private static float Share(float opening)
        {
            var jets = new OverFireJets(6, JetTube.Large);
            var bar = 200f / 14.5038f;
            return jets.Flow(opening, bar).Steam / jets.Flow(1f, bar).Steam;
        }

        [Fact]
        public void ACrackedValveIsMuchQuieterThanBefore()
        {
            // A tenth of full flow (cracked bevel-disc globe valve): before, 0.35 × √share.
            var share = Share(GlobeValve.BevelDisc.LiftForFlow(0.1f));
            var before = 0.35f * (float)Math.Sqrt(share);
            Assert.True(Db(JetsHissLevel.Volume(share)) - Db(before) < -10, $"{Db(JetsHissLevel.Volume(share)) - Db(before):F1} dB");
        }

        [Fact]
        public void WideOpenIsABitQuieter()
        {
            var change = Db(JetsHissLevel.Volume(1f)) - Db(0.35f);
            Assert.InRange(change, -3, -1);
        }

        [Fact]
        public void LouderAsItOpens()
        {
            var last = 0f;
            for (var o = 0.1f; o <= 1.001f; o += 0.1f)
            {
                var v = JetsHissLevel.Volume(Share(o));
                Assert.True(v > last);
                last = v;
            }
        }

        [Fact]
        public void ShutOrBadIsSilent()
        {
            Assert.Equal(0f, JetsHissLevel.Volume(0f));
            Assert.Equal(0f, JetsHissLevel.Volume(float.NaN));
            Assert.Equal(JetsHissLevel.Loudest, JetsHissLevel.Volume(3f));
        }
    }
}
