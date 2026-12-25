using System;
using System.Collections.Generic;

namespace RealisticStackEffects.Core
{
 public sealed class SteamCloud
    {
        // The exhaust steam leaves at about the atmosphere's boiling point;
        // the flue gas at about this, °C, carrying this much water vapor a kg
        // (the coal's hydrogen and moisture burned).
        private const double SteamTemperature = 100.0;
        public const float FlueTemperature = 300f;
        private const double FlueWater = 0.05;

        /// <summary>The kg of flue gas carrying a kg of the fire's own water (<see cref="FlueWater"/>): the haze of a clean fire, with no steam.</summary>
        public const float FlueGasPerFireWater = (float)(1.0 / FlueWater);

        // Specific heats, kJ/kg K: dry air, water vapor, liquid water, flue
        // gas; and water's latent heat at 0 °C, kJ/kg.
        private const double AirHeat = 1.005;
        private const double VaporHeat = 1.86;
        private const double WaterHeat = 4.19;
        private const double FlueHeat = 1.05;
        private const double Latent = 2501.0;

        // Dilutions tabulated: from this many kg of air a kg of steam, each
        // this many times the last, to about 100,000.
        private const double FirstDilution = 0.25;
        private const double InvFirstDilution = 1.0 / FirstDilution;
        private const double DilutionStep = 1.2;
        private static readonly double InvLogStep = 1.0 / Math.Log(DilutionStep);
        private const int Points = 72;

        // Each tabulated dilution, and it to the two-thirds: the same for
        // every cloud, which is made in the middle of a frame.
        private static readonly double[] Dilutions = Tabulate(i => FirstDilution * Math.Pow(DilutionStep, i));
        private static readonly double[] Breadths = Tabulate(i => Math.Pow(Dilutions[i], 2.0 / 3.0));

        private static double[] Tabulate(Func<int, double> value)
        {
            var table = new double[Points];
            for (var i = 0; i < Points; i++)
                table[i] = value(i);
            return table;
        }

        /// <summary>
        /// The kg of flue gas a kg of steam meets before the air, for the
        /// reference (<see cref="PlumeAir.Reference"/>): the share of it that
        /// mixes with the beats' steam before it leaves the stack (0.6) of
        /// the two or so kg of gas the fire sends up with each kg of steam.
        /// </summary>
        public const float ReferenceFlueGas = 1.2f;

        private readonly float[] liquid = new float[Points];
        private readonly float[] formedLut = new float[Points];
        private readonly float[] remainingLut = new float[Points];
        private readonly int thickest;
        private readonly float thickestDilution;

        private SteamCloud(PlumeAir air, float flueGas, float wetness)
        {
            Air = air;
            FlueGas = flueGas;
            Wetness = wetness;
            var best = 0.0;
            // Each mixture's temperature is near the last one's.
            var temperature = double.NaN;
            for (var i = 0; i < Points; i++)
            {
                liquid[i] = (float)Condensed(air, flueGas, wetness, Dilutions[i], ref temperature);
                // Seen across, the cloud is as thick as its water over its
                // width, a puff's volume growing as the air it mixes in.
                var thickness = liquid[i] / Breadths[i];
                if (thickness > best)
                {
                    best = thickness;
                    thickest = i;
                }
            }
            Thickness = (float)best;
            thickestDilution = (float)Dilutions[thickest];
            var mostLiquid = liquid[thickest];
            for (var i = 0; i < Points; i++)
            {
                formedLut[i] = best > 0.0
                    ? (i >= thickest ? 1f : (float)Math.Max(0.0, Math.Min(1.0, liquid[i] / Breadths[i] / best)))
                    : 0f;
                remainingLut[i] = mostLiquid > 0f
                    ? (i <= thickest ? 1f : Math.Max(0f, Math.Min(1f, liquid[i] / mostLiquid)))
                    : 0f;
            }
        }

        public PlumeAir Air { get; }

        /// <summary>The kg of flue gas each kg of steam meets before the air.</summary>
        public float FlueGas { get; }

        /// <summary>The steam's water share as it leaves the cylinders, 0 dry to 1.</summary>
        public float Wetness { get; }

        /// <summary>The cloud at its thickest seen across: kg of condensed water a kg of steam over its dilution to the two-thirds.</summary>
        public float Thickness { get; }

        /// <summary>The cloud at its thickest against the reference's (1): 0 shows no white.</summary>
        public float Whiteness => Thickness / Reference.Thickness;

        /// <summary>The dilution at which the cloud is thickest, kg of air a kg of steam.</summary>
        public float ThickestDilution => thickestDilution;

        /// <summary>The kg of water condensed a kg of steam at <paramref name="dilution"/> kg of air a kg of steam.</summary>
        public float Liquid(float dilution)
        {
            if (!(dilution > FirstDilution))
                return liquid[0];
            var at = Math.Log(dilution * InvFirstDilution) * InvLogStep;
            if (at >= Points - 1)
                return liquid[Points - 1];
            var i = (int)at;
            var t = (float)(at - i);
            return liquid[i] + (liquid[i + 1] - liquid[i]) * t;
        }

        private static float SampleLut(float[] lut, float dilution)
        {
            if (!(dilution > FirstDilution))
                return lut[0];
            var at = Math.Log(dilution * InvFirstDilution) * InvLogStep;
            if (at >= Points - 1)
                return lut[Points - 1];
            var i = (int)at;
            var t = (float)(at - i);
            return lut[i] + (lut[i + 1] - lut[i]) * t;
        }

        /// <summary>
        /// The share of its thickest white the cloud shows at <paramref name="dilution"/>,
        /// 0 to 1: forming as the air mixes in (<see cref="Formed"/>), then
        /// evaporating as more air takes up its water (<see cref="Remaining"/>).
        /// </summary>
        public float Left(float dilution) => Math.Min(Formed(dilution), Remaining(dilution));

 public float Formed(float dilution)
        {
            if (!(Thickness > 0f))
                return 0f;
            if (dilution >= thickestDilution)
                return 1f;
            return SampleLut(formedLut, dilution);
        }

        /// <summary>
        /// The share of the cloud's water left at <paramref name="dilution"/>
        /// past its thickest, 0 to 1 (1 before it): the air it mixes in takes
        /// up its water until none is left.
        /// </summary>
        public float Remaining(float dilution)
        {
            if (!(liquid[thickest] > 0f))
                return 0f;
            if (dilution <= thickestDilution)
                return 1f;
            return SampleLut(remainingLut, dilution);
        }

        private const float MixingAtOneSecond = 12f;
        private const float MixingPower = 1.3f;
        private const float CalmAir = 1f;
        private const int AgePowLutSize = 512;
        private const float AgePowMaxSqrt = 8f; // covers age up to 64 s
        private static readonly float[] AgePowLut = BuildAgePowLut();

        private static float[] BuildAgePowLut()
        {
            var lut = new float[AgePowLutSize];
            var scale = AgePowMaxSqrt / (AgePowLutSize - 1);
            for (var i = 0; i < AgePowLutSize; i++)
            {
                var s = i * scale;
                lut[i] = (float)Math.Pow(s * s, MixingPower);
            }
            return lut;
        }

        private static float AgePowMixing(float age)
        {
            if (!(age > 0f))
                return 0f;
            var s = (float)Math.Sqrt(age);
            if (s >= AgePowMaxSqrt)
                return (float)Math.Pow(age, MixingPower);
            var idx = s * ((AgePowLutSize - 1) / AgePowMaxSqrt);
            var i = (int)idx;
            var f = idx - i;
            return AgePowLut[i] + (AgePowLut[i + 1] - AgePowLut[i]) * f;
        }

        /// <summary>
        /// The kg of air mixed into each kg of exhaust <paramref name="age"/>
        /// s after it left the stack, the air going past at <paramref name="airSpeed"/>
        /// m/s, × <paramref name="mixing"/>.
        /// </summary>
        public static float Dilution(float age, float airSpeed, float mixing) =>
            MixingAtOneSecond * (float)PlumeRise.Cbrt(Math.Max(CalmAir, airSpeed))
                              * AgePowMixing(age) * Math.Max(0.01f, mixing);

        /// <summary>The age at which the mixing reaches <paramref name="dilution"/> (<see cref="Dilution"/> inverted), s.</summary>
        public static float AgeAt(float dilution, float airSpeed, float mixing) =>
            (float)Math.Pow(Math.Max(0f, dilution) / (MixingAtOneSecond * PlumeRise.Cbrt(Math.Max(CalmAir, airSpeed)) * Math.Max(0.01f, mixing)),
                1.0 / MixingPower);

        /// <summary>
        /// The share of its thickest white the cloud shows <paramref name="age"/>
        /// s on (<see cref="Left(float)"/>), forming with the mixing ×
        /// <paramref name="forming"/> (<see cref="PlumeTuning.SteamForming"/>).
        /// </summary>
        public float Left(float age, float airSpeed, float mixing, float forming = 1f)
        {
            if (!(Thickness > 0f))
                return 0f;
            var baseTerm = MixingAtOneSecond * (float)PlumeRise.Cbrt(Math.Max(CalmAir, airSpeed))
                                             * AgePowMixing(age);
            var mixDil = baseTerm * Math.Max(0.01f, mixing);
            var formDil = baseTerm * Math.Max(0.01f, mixing * forming);
            return Math.Min(Formed(formDil), Remaining(mixDil));
        }

        /// <summary>
        /// As <see cref="Left(float, float, float, float)"/>, the white
        /// formed no less than the jet's <paramref name="sheath"/> has it
        /// (<see cref="Sheath"/>), where any forms at all.
        /// </summary>
        public float Left(float age, float airSpeed, float mixing, float forming, float sheath)
        {
            if (!(Thickness > 0f))
                return 0f;
            var baseTerm = MixingAtOneSecond * (float)PlumeRise.Cbrt(Math.Max(CalmAir, airSpeed))
                                             * AgePowMixing(age);
            var mixDil = baseTerm * Math.Max(0.01f, mixing);
            var formDil = baseTerm * Math.Max(0.01f, mixing * forming);
            var formed = Math.Max(Formed(formDil), Math.Min(1f, Math.Max(0f, sheath)));
            return Math.Min(formed, Remaining(mixDil));
        }

        /// <summary>
        /// How far the white has formed across the jet <paramref name="height"/>
        /// m over the lip of a stack of <paramref name="bore"/> m, 0 to 1,
        /// whatever its age: the air mixes into a jet from its edge, in a
        /// layer that thickens with the height (about a sixth of it) and
        /// meets in the middle some <paramref name="lengths"/> bore
        /// diameters up. That layer holds every mixture from the stack's
        /// gas to the air at once, so its white shows from the rim (the
        /// photos' exhaust is attached to it, white from the lip in damp
        /// air). By its age alone a hard beat's steam, leaving at 18 m/s,
        /// was some metres up before it showed. 0 lengths: by its age only.
        /// The layer's share of the jet's cross-section, a ring in from the
        /// rim: 1 - (1 - x)², x its height over the meeting's, so it grows
        /// fastest at the lip. By its height alone (x) a light beat in cold
        /// air left the lip a faint grey (opacity 0.09 in its first 0.3 m,
        /// job 3565), where RGS 20's at Golden is attached and opaque.
        /// </summary>
        public static float Sheath(float height, float bore, float lengths)
        {
            if (!(lengths > 0f) || !(bore > 0f))
                return 0f;
            var x = Math.Min(1f, Math.Max(0f, height) / (lengths * bore));
            return 1f - (1f - x) * (1f - x);
        }

        /// <summary>Whether the white has formed and only evaporates from <paramref name="age"/> s on (true when it never forms).</summary>
        public bool PastThickest(float age, float airSpeed, float mixing, float forming = 1f) =>
            !(Thickness > 0f) || age >= ThickestAge(airSpeed, mixing, forming);

        // The age at which the white is at its thickest, s.
        private float ThickestAge(float airSpeed, float mixing, float forming) =>
            Math.Max(AgeAt(ThickestDilution, airSpeed, mixing), AgeAt(ThickestDilution, airSpeed, mixing * forming));

        /// <summary>
        /// How long the white takes to form to <paramref name="share"/> of its
        /// thickest, s: for the test bed's readout. 0 when it shows at once;
        /// infinity when it never forms.
        /// </summary>
        public float Forming(float airSpeed, float mixing, float forming, float share)
        {
            if (!(Thickness > 0f))
                return float.PositiveInfinity;
            float low = 0f, high = ThickestAge(airSpeed, mixing, forming);
            if (Left(low, airSpeed, mixing, forming) >= share)
                return 0f;
            for (var i = 0; i < 30; i++)
            {
                var middle = 0.5f * (low + high);
                if (Left(middle, airSpeed, mixing, forming) >= share)
                    high = middle;
                else
                    low = middle;
            }
            return high;
        }

        /// <summary>
        /// How long until the cloud, past its thickest, has evaporated to
        /// <paramref name="share"/> of its water, in s from the stack (at most
        /// 600), the air going past at <paramref name="airSpeed"/> m/s: for
        /// the test bed's readout.
        /// </summary>
        public float Lasting(float airSpeed, float mixing, float share, float forming = 1f)
        {
            if (!(Thickness > 0f))
                return 0f;
            var low = ThickestAge(airSpeed, mixing, forming);
            var high = Math.Max(0.5f, 2f * low);
            while (Left(high, airSpeed, mixing, forming) > share)
            {
                low = high;
                high *= 2f;
                if (high > 600f)
                    return 600f;
            }
            for (var i = 0; i < 30; i++)
            {
                var middle = 0.5f * (low + high);
                if (Left(middle, airSpeed, mixing, forming) > share)
                    low = middle;
                else
                    high = middle;
            }
            return high;
        }

        /// <summary>
        /// The most of the fire's gas a kg of a beat's steam meets at the
        /// blast's core, kg, and the share of the beat's white that core
        /// shows. The core leaves before the gas around the blast has mixed
        /// into it, so on a mild day it still shows a short white where the
        /// mixed steam shows none (78youbaba, Nexus, 2026-10-28: a summer
        /// afternoon's engine showed no white at all); in hot, dry air it
        /// shows none either, as the reference photos do. Fitted so that the
        /// reference air and the damp photos (16, 31) are the mixed steam's alone.
        /// </summary>
        public const float CoreFlueGas = 0.9f;
        public const float CoreWhite = 0.7f;

        /// <summary>
        /// The white a beat's steam makes (<see cref="For"/>), meeting
        /// <paramref name="flueGas"/> kg of the fire's gas a kg mixed in, or
        /// its core's (<see cref="CoreFlueGas"/>), whichever shows the more;
        /// <paramref name="whiteness"/> is how white it shows, as <see cref="Whiteness"/>.
        /// </summary>
        public static SteamCloud ForBeats(PlumeAir air, float flueGas, float wetness, out float whiteness)
        {
            var mixed = For(air, flueGas, wetness);
            var core = For(air, Math.Min(flueGas, CoreFlueGas), wetness);
            if (CoreWhite * core.Whiteness > mixed.Whiteness)
            {
                whiteness = CoreWhite * core.Whiteness;
                return core;
            }
            whiteness = mixed.Whiteness;
            return mixed;
        }

        /// <summary>
        /// The kg of water condensed when a kg of steam (<paramref name="wetness"/>
        /// of it water) and <paramref name="flueGas"/> kg of flue gas have
        /// mixed with <paramref name="dilution"/> kg of <paramref name="air"/>.
        /// </summary>
        public static double Condensed(PlumeAir air, double flueGas, double wetness, double dilution)
        {
            var near = double.NaN;
            return Condensed(air, flueGas, wetness, dilution, ref near);
        }

        // <paramref name="near"/>: a guess at the mixture's temperature, °C
        // (NaN for none), and the temperature found where any condensed.
        private static double Condensed(PlumeAir air, double flueGas, double wetness, double dilution, ref double near)
        {
            var airVapor = Psychrometrics.VaporRatio(air.Temperature, air.Humidity);
            var wet = Math.Max(0.0, Math.Min(1.0, wetness));
            var flue = Math.Max(0.0, flueGas);
            var dry = dilution + flue;
            var water = 1.0 + dilution * airVapor + flue * FlueWater;
            // The mixture's heat, kJ, from 0 °C liquid water and dry gas.
            var heat = (1.0 - wet) * (Latent + VaporHeat * SteamTemperature) + wet * WaterHeat * SteamTemperature
                       + flue * (FlueHeat * FlueTemperature + FlueWater * (Latent + VaporHeat * FlueTemperature))
                       + dilution * (AirHeat * air.Temperature + airVapor * (Latent + VaporHeat * air.Temperature));
            // All vapor: is the mixture saturated at its temperature?
            var vaporTemperature = (heat - water * Latent) / (dry * AirHeat + water * VaporHeat);
            if (water <= dry * Psychrometrics.SaturationRatio(vaporTemperature))
                return 0.0;
            // Saturated: the temperature where its heat balances with the
            // water past saturation condensed. The heat only rises with the
            // temperature: Newton's steps, halving what is left wherever one
            // would leave it. (Forty halvings for each of a cloud's points
            // took a noticeable part of a frame.)
            double low = -60.0, high = 110.0;
            var t = near > low && near < high ? near : Math.Max(low, Math.Min(high, vaporTemperature + 5.0));
            for (var i = 0; i < 60; i++)
            {
                var ratio = Psychrometrics.SaturationRatio(t, out var slope);
                var condensing = dry * ratio < water;
                var vapor = condensing ? dry * ratio : water;
                var h = dry * AirHeat * t + vapor * (Latent + VaporHeat * t) + (water - vapor) * WaterHeat * t;
                if (h > heat)
                    high = t;
                else
                    low = t;
                var rate = dry * AirHeat + vapor * VaporHeat + (water - vapor) * WaterHeat
                           + (condensing ? dry * slope * (Latent + (VaporHeat - WaterHeat) * t) : 0.0);
                var next = t - (h - heat) / rate;
                if (!(next > low && next < high))
                    next = 0.5 * (low + high);
                var moved = Math.Abs(next - t);
                t = next;
                if (moved < 1e-9)
                    break;
            }
            near = t;
            return Math.Max(0.0, water - dry * Psychrometrics.SaturationRatio(t));
        }

        // Clouds already worked out, by their air, flue gas, and wetness at
        // the steps they are told apart by.
        private static readonly Dictionary<long, SteamCloud> Known = new Dictionary<long, SteamCloud>();
        private const int MostKnown = 512;
        private static SteamCloud reference;

        /// <summary>The reference cloud: the reference air, its flue gas, dry steam (<see cref="Whiteness"/> 1).</summary>
        public static SteamCloud Reference => reference ?? (reference = For(PlumeAir.Reference, ReferenceFlueGas));

        /// <summary>
        /// The cloud for steam <paramref name="wetness"/> wet meeting
        /// <paramref name="flueGas"/> kg of flue gas a kg before mixing into
        /// <paramref name="air"/>; told apart at half a degree, a percent of
        /// humidity, about 2 % of flue gas, and a percent of wetness.
        /// </summary>
        public static SteamCloud For(PlumeAir air, float flueGas, float wetness = 0f)
        {
            var t = (long)Math.Round(Math.Max(-60f, Math.Min(60f, air.Temperature)) * 2f) + 200;
            var h = (long)Math.Round(air.Humidity * 100f);
            var f = (long)Math.Round(Math.Log(1.0 + Math.Max(0f, Math.Min(50f, flueGas))) * 50.0);
            var w = (long)Math.Round(Math.Max(0f, Math.Min(1f, wetness)) * 100f);
            var key = ((t * 128 + h) * 512 + f) * 128 + w;
            lock (Known)
            {
                if (Known.TryGetValue(key, out var cloud))
                    return cloud;
                if (Known.Count >= MostKnown)
                    Known.Clear();
                // Made from the steps, so equal keys make equal clouds.
                cloud = new SteamCloud(new PlumeAir((t - 200) / 2f, h / 100f), (float)(Math.Exp(f / 50.0) - 1.0), w / 100f);
                Known[key] = cloud;
                return cloud;
            }
        }
    }
}
