using System;

namespace RealisticFiring.Core
{
 public readonly struct FuelParProfile
    {
        public FuelParProfile(double standingKgPerSecond, double selfKgPerKm, double loadKgPerGrossTonKm)
        {
            StandingKgPerSecond = standingKgPerSecond;
            SelfKgPerKm = selfKgPerKm;
            LoadKgPerGrossTonKm = loadKgPerGrossTonKm;
        }

        /// <summary>Firebox kg burned per second standing with a live fire (boiler heat loss, natural draft, auxiliaries).</summary>
        public double StandingKgPerSecond { get; }

        /// <summary>Firebox kg per km for the locomotive and its tender moving themselves, plus running auxiliaries.</summary>
        public double SelfKgPerKm { get; }

        /// <summary>Firebox kg per gross metric ton-km of hauled cars and cargo.</summary>
        public double LoadKgPerGrossTonKm { get; }

        public bool Valid =>
            StandingKgPerSecond >= 0.0 && !double.IsInfinity(StandingKgPerSecond)
            && SelfKgPerKm >= 0.0 && !double.IsInfinity(SelfKgPerKm)
            && LoadKgPerGrossTonKm > 0.0 && !double.IsInfinity(LoadKgPerGrossTonKm);
    }

 public static class FuelPar
    {
        public static readonly FuelParProfile S282 = new FuelParProfile(0.040, 13.5, 0.045);
        public static readonly FuelParProfile Switcher = new FuelParProfile(0.017, 6.2, 0.035);
        public static readonly FuelParProfile LightBritishFreight = new FuelParProfile(0.020, 9.0, 0.052);
        public static readonly FuelParProfile MediumBritishFreight = new FuelParProfile(0.026, 11.8, 0.050);
        public static readonly FuelParProfile HeavyTankFreight = new FuelParProfile(0.032, 11.0, 0.044);
        public static readonly FuelParProfile HeavyFreight = new FuelParProfile(0.042, 14.5, 0.038);
        public static readonly FuelParProfile HeavySuperheated = new FuelParProfile(0.056, 18.5, 0.035);
        public static readonly FuelParProfile NarrowGauge = new FuelParProfile(0.009, 4.2, 0.044);

        /// <summary>
        /// Par profile for <paramref name="livery"/>, or a fallback scaled from the engine's own
        /// locomotive+tender mass (metric tons) and maximum combustion rate (kg/s) when unlisted.
        /// </summary>
        public static FuelParProfile ForLivery(string livery, float locoMassTonnes = 0f, float maxCombustionRate = 0f)
        {
            switch (livery)
            {
                case "LocoS282A":
                    return S282;
                case "LocoS060":
                case "Jk3A":
                    return Switcher;
                case "em_fowler_4f_44422":
                case "em_fowler_4f_4027":
                    return LightBritishFreight;
                case "em_lms_8f_loc_black":
                case "em_lms_8f_loc_grey":
                    return MediumBritishFreight;
                case "S2102-720":
                    return HeavyTankFreight;
                case "S2102-870A":
                    return HeavyFreight;
                case "S464-730":
                case "FEF-3":
                case "S484-840A":
                case "A.T.&S.F. 2901-A":
                    return HeavySuperheated;
                case "S260N-580A":
                case "S040N-270":
                case "S0440NG-890":
                case "S440NCF-400A":
                    return NarrowGauge;
                default:
                    return Fallback(locoMassTonnes, maxCombustionRate);
            }
        }

        /// <summary>Fallback par profile for unlisted or maker-fit engines.</summary>
        public static FuelParProfile Fallback(float locoMassTonnes = 0f, float maxCombustionRate = 0f)
        {
            var stand = maxCombustionRate > 0f && !float.IsInfinity(maxCombustionRate)
                ? Clamp(0.008 + maxCombustionRate * 0.026, 0.009, 0.060)
                : 0.032;
            var self = locoMassTonnes > 0f && !float.IsInfinity(locoMassTonnes)
                ? Clamp(locoMassTonnes * 0.065 + 3.0, 4.0, 20.0)
                : 12.0;
            return new FuelParProfile(stand, self, 0.045);
        }

        /// <summary>Total par fuel in firebox kg for one engine family over a run.</summary>
        public static double Par(FuelParProfile profile, double standingSeconds, double selfDistanceMeters, double grossTonKm)
        {
            if (!profile.Valid)
                return 0.0;
            var stand = Amount(standingSeconds);
            var distKm = Amount(selfDistanceMeters) / 1000.0;
            var gtkm = Amount(grossTonKm);
            return stand * profile.StandingKgPerSecond + distKm * profile.SelfKgPerKm + gtkm * profile.LoadKgPerGrossTonKm;
        }

        private static double Amount(double value) => value > 0.0 && !double.IsInfinity(value) ? value : 0.0;
        private static double Clamp(double value, double min, double max) => value < min ? min : value > max ? max : value;
    }
}
