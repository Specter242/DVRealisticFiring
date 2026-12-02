using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// An engine's own figures, as the synthesizer builds its exhaust from them
    /// (<see cref="ExhaustSpecs"/>): the game's engine definition and the
    /// mod's profile of the locomotive.
    /// </summary>
    public struct ExhaustFigures
    {
        /// <summary>
        /// The cylinders, their bore and stroke, m: the prototype's where the mod's profile has them, else the game's
        /// engine definition's (the maker's).
        /// </summary>
        public int Cylinders;
        public float Bore;
        public float Stroke;

        /// <summary>Saturated steam (no superheater, as the profile has it), or its full superheat over saturation, °C.</summary>
        public bool Saturated;
        public float FullSuperheat;

        /// <summary>The boiler's working pressure, bar absolute (the safety valve's lift).</summary>
        public float WorkingPressure;

        /// <summary>
        /// Its stacks (tracker #117): a double stack's blast pipe has a nozzle
        /// under each chimney, the pair as one nozzle's area, and each chimney
        /// carries its share. 0 or 1: one.
        /// </summary>
        public int Stacks;
    }

 public static class ExhaustSpecs
    {
        /// <summary>
        /// The S282's bore, m (the USRA light Mikado's 26 in.), and the lab's
        /// nozzle for its two cylinders, m: a nozzle of 1/19 of the piston's
        /// area, the old rule of about a twentieth.
        /// </summary>
        public const float ReferenceBore = 0.66f;
        public const float ReferenceNozzle = 0.15f;

        /// <summary>
        /// The lab's S282 chimney over its nozzle, 0.48 m on 0.15: an American
        /// front end's stack about three times its nozzle (the choke a little
        /// over, the self-cleaning front end's proportions), and its length
        /// over its bore, 1.6 m on 0.48 from the petticoat to the top.
        /// </summary>
        public const float ChimneyToNozzle = 0.48f / 0.15f;
        public const float ChimneyLengthToBore = 1.6f / 0.48f;

        /// <summary>
        /// The clearance, a share of the swept volume: the lab's 9 % on the
        /// S282, about the "around 10 %" of later engines that the mod's
        /// cylinders take for every engine (CylinderSpec). No source found
        /// gives a switcher's as different.
        /// </summary>
        public const float Clearance = 0.09f;

        /// <summary>The exhaust of an engine with <paramref name="figures"/>.</summary>
        public static ExhaustSpec For(ExhaustFigures figures)
        {
            var cylinders = Math.Max(2, figures.Cylinders);
            var bore = figures.Bore > 0f ? figures.Bore : ReferenceBore;
            var nozzle = ReferenceNozzle * bore / ReferenceBore * (float)Math.Sqrt(cylinders / 2.0);
            // A double stack: the nozzles together pass the blast as one did, so its beats keep their pace; each
            // chimney takes its share of the one's area at the one's length, narrower, so its sound is higher. One
            // source plays them, the stacks a metre apart (their paths to the ear differ by under 3 ms).
            var stacks = Math.Max(1, Math.Min(4, figures.Stacks));
            var single = nozzle * ChimneyToNozzle;
            var chimney = single / (float)Math.Sqrt(stacks);
            var superheated = !figures.Saturated && figures.FullSuperheat > 0f;
            return new ExhaustSpec
            {
                Cylinders = cylinders,
                Bore = bore,
                Stroke = figures.Stroke > 0f ? figures.Stroke : 0.762f,
                Clearance = Clearance,
                NozzleDiameter = nozzle,
                ChimneyDiameter = chimney,
                ChimneyLength = single * ChimneyLengthToBore,
                Stacks = stacks,
                Superheated = superheated,
                // The steam at the regulator: saturated at working pressure plus the superheater's full superheat.
                SteamTemperature = superheated
                    ? SteamCylinders.SaturationTemperature(figures.WorkingPressure > 1f ? figures.WorkingPressure : 15f) + figures.FullSuperheat
                    : 0f,
                // The mod's one long-lap gear (CylinderSpec, the 1920s' practice), sized by the bore: the same events on
                // every engine, as its cylinders take them.
                Gear = new ValveGear { Lap = 1.5f, Lead = 0.25f, ExhaustLap = 0f, PortWidth = 2f },
            };
        }
    }
}
