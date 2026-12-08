using System;
using RealisticChuffs.Core;

namespace RealisticFiring.Core
{
    /// <summary>Steam admitted to a cylinder in a stroke.</summary>
    public struct CylinderAdmission
    {
        /// <summary>Steam taken from the steam chest, in kg.</summary>
        public float Mass;

        /// <summary>The cylinder's pressure to cut-off, absolute bar.</summary>
        public float Pressure;

        /// <summary>Exhaust steam kept as cushion, in kg.</summary>
        public float Cushion;

        /// <summary>Of <see cref="Mass"/>, steam the walls condensed, in kg: it leaves with the exhaust having done no work.</summary>
        public float Condensed;
    }

 public sealed class CylinderSpec
    {
        public ValveGear Gear { get; set; } = new ValveGear();

        /// <summary>Clearance volume, a share of the swept volume: "around 10%" on later locomotives.</summary>
        public float Clearance { get; set; } = 0.1f;

        /// <summary>The expansion and compression exponent of dry saturated steam, and of well superheated steam.</summary>
        public float SaturatedExponent { get; set; } = 1.135f;
        public float SuperheatedExponent { get; set; } = 1.3f;

        /// <summary>Superheat that makes steam expand fully as superheated, in °C.</summary>
        public float FullSuperheat { get; set; } = 100f;

        /// <summary>
        /// Saturated steam's initial condensation: the share of the steam
        /// admitted that the cylinder walls condense, at a quarter cut-off,
        /// <see cref="CondensationTurns"/>, and <see cref="CondensationPressure"/>
        /// in <see cref="CondensationBore"/> by <see cref="CondensationStroke"/>
        /// cylinders. Purdue's Schenectady No. 1 showed 72 to 80 % of its
        /// steam on the indicator cards at 25 % cut-off (Goss, 1907, pp.
        /// 112–114). Heck's formula scales it (The Steam Engine and Turbine,
        /// 1911, eq. 126): as the root of the walls' surface over the volume
        /// and of one over the cut-off and clearance, the cube root of one
        /// over the speed, and about the cube root of one over the pressure.
        /// </summary>
        public float QuarterCondensation { get; set; } = 0.25f;

        public float CondensationTurns { get; set; } = 2f;

        /// <summary>Absolute bar: Goss's engine ran at about 130 psi.</summary>
        public float CondensationPressure { get; set; } = 10f;

        /// <summary>Goss's cylinders, 17 by 24 in., in m.</summary>
        public float CondensationBore { get; set; } = 0.432f;
        public float CondensationStroke { get; set; } = 0.61f;

        /// <summary>
        /// Condensation a °C of superheat prevents, a share of the steam
        /// admitted: 7.5 °F of superheat for each percent (Ripper).
        /// </summary>
        public float CondensationPerSuperheat { get; set; } = 0.0024f;

        /// <summary>The blast nozzle's back pressure at the engine's full steam flow, bar over the atmosphere; it goes as the flow squared.</summary>
        public float BackPressureAtFullFlow { get; set; } = 0.7f;

        /// <summary>Piston valve diameter over cylinder bore (12-in. valves on 25-in. cylinders).</summary>
        public float ValveToBore { get; set; } = 0.5f;

        /// <summary>Steam port width over cylinder bore (2 in. on 25 in.), matching <see cref="ValveGear.PortWidth"/>.</summary>
        public float PortWidthToBore { get; set; } = 0.08f;

        /// <summary>The share of the valve's circumference open, between the bridges across the port.</summary>
        public float PortOpenShare { get; set; } = 0.85f;

        /// <summary>The port's discharge coefficient, on Napier's flow of steam.</summary>
        public float DischargeCoefficient { get; set; } = 0.8f;
    }

    /// <summary>
    /// A locomotive's cylinders as a steam engine sees them each tick: the
    /// notch's valve events, the steam's exponent, and the back pressure, and
    /// from them the steam each stroke admits and the indicator diagram.
    /// </summary>
    public sealed class SteamCylinders
    {
        // Napier's rule, w (lb/s) = A (in²) · P (psia) / 70, in kg/s per m² per bar.
        private const float NapierPerSquareMetreBar = 145.7f;

        private readonly float maxFlow;

        // These cylinders' walls against Goss's, for the condensation.
        private readonly float walls;

        public SteamCylinders(CylinderSpec spec, float bore, float stroke, float maxFlow)
        {
            Spec = spec ?? new CylinderSpec();
            this.maxFlow = maxFlow > 0f ? maxFlow : 1f;
            // Heck's surface over volume, ends and barrel: 2/L + 4/D.
            float Walls(float d, float l) => 2f / Math.Max(0.1f, l) + 4f / Math.Max(0.1f, d);
            walls = (float)Math.Sqrt(Walls(bore, stroke) / Walls(Spec.CondensationBore, Spec.CondensationStroke));
            var portArea = (float)Math.PI * Spec.ValveToBore * bore * Spec.PortOpenShare * Spec.PortWidthToBore * bore;
            PortFlowPerBar = Spec.DischargeCoefficient * NapierPerSquareMetreBar * portArea;
            Events = Spec.Gear.Events(0.5f);
            Exponent = Spec.SaturatedExponent;
            BackPressure = 1f;
        }

        public CylinderSpec Spec { get; }

        /// <summary>Steam the wide-open port passes per bar in the steam chest, in kg/s.</summary>
        public float PortFlowPerBar { get; }

        public ValveEvents Events { get; private set; }
        public float Exponent { get; private set; }
        public float BackPressure { get; private set; }

        /// <summary>The steam's superheat at the chest this tick, in °C.</summary>
        public float Superheat { get; private set; }

        /// <summary>Whether wet steam condenses on these walls; an engine left as it was has none.</summary>
        public bool WallCondensation { get; set; } = true;

        /// <summary>
        /// Steam the cylinder walls take on admission at
        /// <paramref name="turnsPerSecond"/> from a chest at
        /// <paramref name="chestPressure"/> absolute bar, over the steam that
        /// works: saturated steam's condensation at this tick's cut-off, less
        /// what the superheat prevents.
        /// </summary>
        public float Condensation(float turnsPerSecond, float chestPressure)
        {
            var condensed = WallsShare(turnsPerSecond, chestPressure) - Superheat * Spec.CondensationPerSuperheat;
            return condensed > 0f ? condensed / (1f - condensed) : 0f;
        }

        /// <summary>
        /// The superheat the steam keeps once the walls have taken theirs, in
        /// °C: superheated steam warms the walls before any of it condenses,
        /// each °C covering <see cref="CylinderSpec.CondensationPerSuperheat"/>
        /// of saturated steam's condensation.
        /// </summary>
        public float SuperheatAtCutoff(float turnsPerSecond, float chestPressure) =>
            Math.Max(0f, Superheat - WallsShare(turnsPerSecond, chestPressure) / Spec.CondensationPerSuperheat);

        // Saturated steam's condensation on these walls, a share of the steam admitted.
        private float WallsShare(float turnsPerSecond, float chestPressure)
        {
            if (!WallCondensation || Spec.QuarterCondensation <= 0f)
                return 0f;
            var cutoff = Math.Max(0.05f, Events.Cutoff);
            var turns = Math.Max(0.25f, Math.Abs(turnsPerSecond));
            var pressure = Math.Max(1f, chestPressure);
            var saturated = Spec.QuarterCondensation * walls * (float)(
                Math.Sqrt((0.25 + Spec.Clearance) / (cutoff + Spec.Clearance))
                * Math.Pow(Spec.CondensationTurns / turns, 1.0 / 3.0)
                * Math.Pow(Spec.CondensationPressure / pressure, 1.0 / 3.0));
            return Math.Min(0.6f, saturated);
        }

        /// <summary>Sets this tick's notch, steam, and exhaust.</summary>
        public void Set(float cutoff, float exhaustFlow, float intakePressure, float intakeTemperature)
        {
            Events = Spec.Gear.Events(cutoff);
            Superheat = Math.Max(0f, intakeTemperature - SaturationTemperature(intakePressure));
            var share = Math.Min(1f, Superheat / Spec.FullSuperheat);
            Exponent = Spec.SaturatedExponent + (Spec.SuperheatedExponent - Spec.SaturatedExponent) * share;
            var flow = Math.Min(1.5f, Math.Max(0f, exhaustFlow) / maxFlow);
            BackPressure = 1f + Spec.BackPressureAtFullFlow * flow * flow;
        }

        /// <summary>The indicator diagram at this tick's events for <paramref name="admission"/> bar.</summary>
        public CylinderCycle Cycle(float admission, float leak = 0f) =>
            new CylinderCycle(Events, Spec.Clearance, Exponent, admission, BackPressure, leak);

        /// <summary>
        /// Steam a stroke admits from the steam chest (its pressure, steam, and
        /// volume in L) into a cylinder of <paramref name="cylinderVolume"/> L
        /// at <paramref name="turnsPerSecond"/>. It is the lesser of what the
        /// chest gives as the two fill to one pressure (the cushion already in
        /// the cylinder counted), and what the port passes while it opens and
        /// closes. The throttle refills the chest between strokes, so its limit
        /// shows as the chest's pressure. The walls' condensation takes steam
        /// as a larger cylinder would: drawn from the chest and through the
        /// port, but doing no work. Steam volumes are L/kg, saturated: the
        /// chest's steam is kept as the game keeps it, and superheated steam
        /// fills the cylinder by volume, so a stroke takes as much less of it
        /// as it is lighter at cut-off, and the port passes it as the root of
        /// its density at the chest (a nozzle's flow goes as √(p·ρ)).
        /// </summary>
        public CylinderAdmission Admit(float chestPressure, float chestSteam, float chestVolume, float cylinderVolume,
            float turnsPerSecond, Func<float, float> steamVolume, Func<float, float> steamPressure)
        {
            var condensation = Condensation(turnsPerSecond, chestPressure);
            var lighter = 1f / SuperheatedVolumeRatio(chestPressure, SuperheatAtCutoff(turnsPerSecond, chestPressure));
            var portLighter = (float)Math.Sqrt(1f / SuperheatedVolumeRatio(chestPressure, Superheat));
            var filled = (Events.Cutoff + Spec.Clearance) * cylinderVolume * (1f + condensation);
            var cushion = (Events.Compression + Spec.Clearance) * cylinderVolume / steamVolume(BackPressure);
            // In saturated steam's kg: what the same volumes would hold saturated.
            var shared = filled / (filled + chestVolume) * (chestSteam + cushion) - cushion;
            var timed = turnsPerSecond > 0f
                ? PortFlowPerBar * Math.Max(1f, chestPressure) * Events.PortWindow / turnsPerSecond * portLighter / lighter
                : shared;
            var saturatedMass = Math.Max(0f, Math.Min(shared, timed));
            var pressure = saturatedMass > 0f ? Math.Min(chestPressure, steamPressure(filled / (saturatedMass + cushion))) : 1f;
            var mass = saturatedMass * lighter;
            return new CylinderAdmission
            {
                Mass = mass, Pressure = Math.Max(1f, pressure), Cushion = cushion,
                Condensed = mass * condensation / (1f + condensation),
            };
        }

        /// <summary>
        /// The least steam chest the exhaust's beat is heard fed from, in
        /// cylinder volumes (#175). A maker's chest smaller than its cylinders
        /// (MNI's S440NCF-400: 25 L against 87 L cylinders) shares its steam
        /// with each stroke as the stock does, so the admission falls to a
        /// quarter of the chest's pressure and the beat to all but silence,
        /// where a real engine's steam pipe feeds the stroke as it fills. The
        /// engine still works from the maker's chest; only its sound is heard
        /// from one at least this size, about the stock S282's (1000 L against
        /// 208 L). Every chest at least this size is heard as it is.
        /// </summary>
        public const float BeatChestCylinders = 4f;

        /// <summary>The chest, L, the beat is heard fed from: the maker's, or <see cref="BeatChestCylinders"/> cylinders.</summary>
        public static float BeatChestVolume(float chestVolume, float cylinderVolume) =>
            Math.Max(chestVolume, BeatChestCylinders * Math.Max(0f, cylinderVolume));

 public static float StockAdmission(float cutoff, float chestSteam, float chestVolume, float cylinderVolume)
        {
            var filled = Math.Max(0f, cylinderVolume * cutoff);
            return filled > 0f ? filled / (filled + Math.Max(0f, chestVolume)) * Math.Max(0f, chestSteam) : 0f;
        }

        /// <summary>
        /// Superheated steam's specific volume over saturated steam's at the
        /// same absolute pressure in bar, <paramref name="superheat"/> °C over
        /// saturation. Callendar's equation, `v = RT/p − c·(273/T)^(10/3) + b`
        /// (R 461.5 J/kg·K, b 0.001 m³/kg), with c 0.0882 m³/kg fitted to the
        /// IAPWS-IF97 tables: within 0.6 % from 10 to 25 bar up to 400 °C.
        /// </summary>
        public static float SuperheatedVolumeRatio(float pressure, float superheat)
        {
            if (!(superheat > 0f))
                return 1f;
            var p = Math.Max(1f, pressure) * 1e5;
            var saturated = SaturationTemperature(pressure) + 273.15;
            double Volume(double t) => 461.5 * t / p - 0.0882 * Math.Pow(273.15 / t, 10.0 / 3.0) + 0.001;
            return (float)(Volume(saturated + superheat) / Volume(saturated));
        }

        /// <summary>Saturated steam's temperature at an absolute pressure in bar, in °C (within 3 °C from 1 to 20 bar).</summary>
        public static float SaturationTemperature(float pressure) => Saturation.Temperature(pressure);
    }
}
