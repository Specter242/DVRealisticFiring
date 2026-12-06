using System;
using RealisticChuffs.Core;
using RealisticFiring.Core;
using Xunit;

namespace RealisticFiring.Core.Tests
{
    public sealed class ExhaustSpecsTests
    {
        // The profiles' prototype cylinders and steam.
        private static readonly ExhaustFigures S282 = new ExhaustFigures
        {
            Cylinders = 2, Bore = 0.66f, Stroke = 0.762f, Saturated = false, FullSuperheat = 136f, WorkingPressure = 15.0f,
        };

        private static readonly ExhaustFigures S060 = new ExhaustFigures
        {
            Cylinders = 2, Bore = 0.419f, Stroke = 0.610f, Saturated = true, FullSuperheat = 0f, WorkingPressure = 15.5f,
        };

        [Fact]
        public void The_S282_keeps_the_front_end_the_lab_tuned()
        {
            var spec = ExhaustSpecs.For(S282);
            Assert.Equal(0.15f, spec.NozzleDiameter, 4);
            Assert.Equal(0.48f, spec.ChimneyDiameter, 4);
            Assert.Equal(1.6f, spec.ChimneyLength, 4);
            Assert.Equal(0.09f, spec.Clearance, 4);
            Assert.True(spec.Superheated);
            // Saturated at 15 bar (196 °C by the mod's formula) and 136 °C of superheat: the lab's 330 within a few degrees.
            Assert.InRange(spec.SteamTemperature, 327f, 335f);
        }

        [Fact]
        public void The_S282_is_the_spec_the_owner_passed()
        {
            var spec = ExhaustSpecs.For(S282);
            Assert.Equal(2, spec.Cylinders);
            Assert.Equal(0.66f, spec.Bore);
            Assert.Equal(0.762f, spec.Stroke);
            Assert.Equal(1.5f, spec.Gear.Lap);
            Assert.Equal(0.25f, spec.Gear.Lead);
            Assert.Equal(0f, spec.Gear.ExhaustLap);
            Assert.Equal(2f, spec.Gear.PortWidth);
        }

        [Fact]
        public void The_S060_is_a_small_saturated_engine_with_a_small_front_end()
        {
            var spec = ExhaustSpecs.For(S060);
            Assert.False(spec.Superheated);
            Assert.Equal(0.419f, spec.Bore);
            Assert.Equal(0.610f, spec.Stroke);
            // The S282's share of the piston's area: a nozzle of 0.419/0.66 its bore, 9.5 cm, and its stack in proportion.
            Assert.Equal(0.15f * 0.419f / 0.66f, spec.NozzleDiameter, 4);
            Assert.Equal(spec.NozzleDiameter * 3.2f, spec.ChimneyDiameter, 4);
            Assert.InRange(spec.ChimneyLength, 0.95f, 1.1f);
        }

        [Fact]
        public void Every_engine_gets_the_same_valve_events()
        {
            var big = ExhaustSpecs.For(S282).Gear.Events(0.25f);
            var small = ExhaustSpecs.For(S060).Gear.Events(0.25f);
            Assert.Equal(big.Release, small.Release, 5);
            Assert.Equal(big.Compression, small.Compression, 5);
        }

        [Fact]
        public void Missing_figures_fall_back_to_the_reference()
        {
            var spec = ExhaustSpecs.For(new ExhaustFigures());
            Assert.Equal(0.15f, spec.NozzleDiameter, 4);
            Assert.Equal(2, spec.Cylinders);
            Assert.True(spec.Bore > 0f && spec.Stroke > 0f);
            Assert.False(spec.Superheated);
        }

        [Fact]
        public void The_S060s_voice_renders_near_the_S282s_level()
        {
            var big = Level(ExhaustSpecs.For(S282));
            var small = Level(ExhaustSpecs.For(S060));
            Assert.True(small > 0.0 && !double.IsNaN(small) && !double.IsInfinity(small));
            // Less steam a beat through a nozzle sized for its steam: near the S282's level at the same pace, not lost
            // and not overwhelming (the chuff lab's scenarios put it 0.3 to 3.9 dB under, and level at speed outside).
            var db = 20.0 * Math.Log10(small / big);
            Assert.InRange(db, -8.0, 8.0);
        }

        [Theory]
        [InlineData(10f, 0.25f)]
        [InlineData(12.5f, 0.25f)]
        [InlineData(12.5f, 0.4f)]
        [InlineData(15f, 0.25f)]
        public void The_S060s_beats_stay_as_distinct_as_the_S282s_at_the_same_pace(float beats, float cutoff)
        {
            var big = Contrast(ExhaustSpecs.For(S282), beats, cutoff);
            var small = Contrast(ExhaustSpecs.For(S060), beats, cutoff);
            Assert.True(small >= 0.85 * big, $"the S060's beat {small:F2} to the S282's {big:F2}");
        }

        [Fact]
        public void A_double_stack_keeps_the_blast_and_splits_the_chimney()
        {
            // The FEF-3 and S484-840 (tracker #117): two chimneys a metre apart over one blast pipe.
            var one = ExhaustSpecs.For(S282);
            var two = ExhaustSpecs.For(new ExhaustFigures
            {
                Cylinders = 2, Bore = 0.66f, Stroke = 0.762f, Saturated = false, FullSuperheat = 136f, WorkingPressure = 15.0f, Stacks = 2,
            });
            Assert.Equal(1, one.Stacks);
            Assert.Equal(2, two.Stacks);
            // The nozzles together as the one: the beats keep their pace.
            Assert.Equal(one.NozzleDiameter, two.NozzleDiameter, 4);
            // Each chimney half the one's area, as tall.
            Assert.Equal(one.ChimneyDiameter / (float)Math.Sqrt(2), two.ChimneyDiameter, 4);
            Assert.Equal(one.ChimneyLength, two.ChimneyLength, 4);
        }

        [Fact]
        public void A_double_stack_sounds_as_loud_and_brighter()
        {
            var one = ExhaustSpecs.For(S282);
            var two = ExhaustSpecs.For(new ExhaustFigures
            {
                Cylinders = 2, Bore = 0.66f, Stroke = 0.762f, Saturated = false, FullSuperheat = 136f, WorkingPressure = 15.0f, Stacks = 2,
            });
            var db = 20.0 * Math.Log10(Level(two) / Level(one));
            Assert.InRange(db, -3.0, 3.0);
            Assert.True(Crossings(two) > Crossings(one), $"zero crossings {Crossings(two)} on two chimneys, {Crossings(one)} on one");
        }

        // How often the sound crosses zero over two seconds after a second to settle: higher, the brighter.
        private static int Crossings(ExhaustSpec spec)
        {
            const int rate = 48000;
            var synth = new ExhaustSynth(spec, new ExhaustTuning(), rate, 7);
            var state = new ExhaustState { TurnsPerSecond = 1f, Cutoff = 0.25f, Chest = 12f };
            var buffer = new float[rate * 3];
            synth.Render(buffer, 0, buffer.Length, state, state);
            var count = 0;
            for (var i = rate + 1; i < buffer.Length; i++)
                if ((buffer[i - 1] < 0f) != (buffer[i] < 0f))
                    count++;
            return count;
        }

        // A beat's loudest 2 ms over its quietest, averaged over three seconds of beats after a second to settle.
        private static double Contrast(ExhaustSpec spec, float beats, float cutoff)
        {
            const int rate = 48000;
            var synth = new ExhaustSynth(spec, new ExhaustTuning(), rate, 60);
            var state = new ExhaustState { TurnsPerSecond = beats / 4f, Cutoff = cutoff, Chest = 12f };
            var buffer = new float[rate * 4];
            synth.Render(buffer, 0, buffer.Length, state, state);
            var window = rate / 500;
            var period = (int)(rate / beats);
            var fold = new double[period];
            var counts = new int[period];
            double sum = 0;
            for (var i = rate; i < buffer.Length; i++)
            {
                sum += buffer[i] * (double)buffer[i];
                if (i - window >= rate)
                    sum -= buffer[i - window] * (double)buffer[i - window];
                if (i - rate < window)
                    continue;
                var at = (i - rate) % period;
                fold[at] += Math.Sqrt(Math.Max(0.0, sum) / window);
                counts[at]++;
            }
            double high = 0, low = double.MaxValue;
            for (var i = 0; i < period; i++)
            {
                var mean = fold[i] / Math.Max(1, counts[i]);
                high = Math.Max(high, mean);
                low = Math.Min(low, mean);
            }
            return high / Math.Max(1e-12, low);
        }

        // The rms of four beats a second at 25 % cut-off and 12 bar in the chest, two seconds after a second to settle.
        private static double Level(ExhaustSpec spec)
        {
            const int rate = 48000;
            var synth = new ExhaustSynth(spec, new ExhaustTuning(), rate, 7);
            var state = new ExhaustState { TurnsPerSecond = 1f, Cutoff = 0.25f, Chest = 12f };
            var buffer = new float[rate * 3];
            synth.Render(buffer, 0, buffer.Length, state, state);
            double sum = 0;
            for (var i = rate; i < buffer.Length; i++)
                sum += buffer[i] * (double)buffer[i];
            return Math.Sqrt(sum / (buffer.Length - rate));
        }
    }
}
