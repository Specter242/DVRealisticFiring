namespace RealisticFiring.Core
{
#if PUBLIC_RELEASE
    /// <summary>
    /// Presentation only, metric: the public build shows the mod's gauges and
    /// readouts in metric units, as 1.34.0 did (owner, 2026-12-16: the units
    /// choice is not public). Inputs and simulation state stay in their native units.
    /// </summary>
    public readonly struct DisplayUnits
    {
        public float PressureValue(float bar) => bar;
        public float MassValue(float kg) => kg;
        public float TemperatureValue(float celsius) => celsius;
        public float VolumeValue(float liters) => liters;

        public string Pressure(float bar, string format = "F1") => bar.ToString(format) + " bar";
        public string Mass(float kg, string format = "F1") => kg.ToString(format) + " kg";
        public string Volume(float liters) => liters.ToString("F1") + " L";
        public string Temperature(float celsius) => $"{celsius:F0} °C";
        public string TemperatureRise(float degrees) => $"{degrees:F0} °C";
        public string TrainMass(float kg) => $"{kg / 1000f:F0} t";
        public string Distance(float meters) => $"{meters / 1000f:F1} km";
    }
#else
    public enum UnitMode { Auto, Metric, Imperial }

    /// <summary>Presentation only. Inputs and simulation state always stay in their native units.</summary>
    public readonly struct DisplayUnits
    {
        public const float PsiPerBar = 14.5037738f;
        public readonly bool Imperial;

        public DisplayUnits(UnitMode mode, bool automatic = false)
        {
            Imperial = mode == UnitMode.Imperial || mode == UnitMode.Auto && automatic;
        }

 public static bool AutoImperial(bool murphyImperialActive, string loadedMapName) =>
            murphyImperialActive && IsMurphyBranch(loadedMapName);

        /// <summary>
        /// Whether Mapify's loaded map is Murphy Branch ("MurphyBranchPoC",
        /// "MurphyBranchPoCRailroader"), as MurphyOps tells it; null for the
        /// game's own map.
        /// </summary>
        public static bool IsMurphyBranch(string loadedMapName) =>
            !string.IsNullOrEmpty(loadedMapName)
            && loadedMapName.Replace(" ", "").StartsWith("MurphyBranch", System.StringComparison.OrdinalIgnoreCase);

        public float PressureValue(float bar) => Imperial ? bar * PsiPerBar : bar;
        public float MassValue(float kg) => Imperial ? kg / 0.45359237f : kg;
        public float TemperatureValue(float celsius) => Imperial ? celsius * 1.8f + 32f : celsius;
        public float VolumeValue(float liters) => Imperial ? liters / 3.785411784f : liters;

        public string Pressure(float bar, string format = "F1") => PressureValue(bar).ToString(format) + (Imperial ? " psi" : " bar");
        public string Mass(float kg, string format = "F1") => MassValue(kg).ToString(format) + (Imperial ? " lb" : " kg");
        public string Volume(float liters) => VolumeValue(liters).ToString("F1") + (Imperial ? " gal" : " L");
        public string Temperature(float celsius) => Imperial ? $"{TemperatureValue(celsius):F0} °F" : $"{celsius:F0} °C";
        public string TemperatureRise(float degrees) => Imperial ? $"{degrees * 1.8f:F0} °F" : $"{degrees:F0} °C";
        public string TrainMass(float kg) => Imperial ? $"{kg / 907.18474f:F0} tons" : $"{kg / 1000f:F0} t";
        public string Distance(float meters) => Imperial ? $"{meters / 1609.344f:F1} mi" : $"{meters / 1000f:F1} km";
    }
#endif
}
