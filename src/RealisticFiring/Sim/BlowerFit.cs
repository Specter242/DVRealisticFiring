using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
 internal static class BlowerFit
    {
        private static readonly AccessTools.FieldRef<Boiler, float> SafetyValveOpeningPressure =
            AccessTools.FieldRefAccess<Boiler, float>("safetyValveOpeningPressure");

        private sealed class Fitted
        {
            public SteamDraft Draft;
            public SteamCompressor Pump;
            public RealisticFirebox Firebox;
        }

        private sealed class FittedPump
        {
            public float MaxSteam;

            /// <summary>
            /// The period pump and how many the engine has as built; Count how many are working
            /// now, with an S282's second pump once fitted.
            /// </summary>
            public AirPump Period;
            public int Pumps;
            public float Count;

            /// <summary>The S282 the second air pump goes on (<see cref="Upgrades.Fittings.HasS282SecondAirPump"/>); null for any other engine.</summary>
            public TrainCar UpgradeCar;
            public int CheckedVersion = -1;
            public string CheckedGuid;

            /// <summary>Whether the second pump was fitted when last checked.</summary>
            public bool SecondFitted;
        }

        /// <summary>A pump count that counts as changed, so a refit to the same count does nothing.</summary>
        internal const float CountTolerance = 0.005f;

        private static readonly ConditionalWeakTable<SteamExhaust, Fitted> ByExhaust = new ConditionalWeakTable<SteamExhaust, Fitted>();
        private static readonly ConditionalWeakTable<SteamCompressor, FittedPump> ByPump = new ConditionalWeakTable<SteamCompressor, FittedPump>();

        private static bool TryGetFit(string livery, out BlowerSpec fit)
        {
            if (LocomotiveProfiles.TryGet(livery, out var profile) && profile.Blower is BlowerSpec builtIn)
            {
                fit = builtIn;
                return true;
            }
            if (MakerFitRegistry.TryGetBlowerFit(livery, out var maker))
            {
                fit = new BlowerSpec(maker.MaxBlower, maker.Natural, maker.Pump, maker.Pumps, maker.MainReservoir);
                return true;
            }
            fit = default;
            return false;
        }

        /// <summary>A livery's fitted blower, kg/s of steam wide open at working pressure, and natural draft, kg/s of air, if it has a fit.</summary>
        internal static bool TryGetDraft(string livery, out (float MaxBlower, float Natural) draft)
        {
            draft = default;
            if (!TryGetFit(livery, out var fit))
                return false;
            draft = (fit.MaxBlower, fit.Natural);
            return true;
        }

        /// <summary>Fits the period blower to a fired engine's exhaust. Returns a line for the log, or null.</summary>
        public static string Attach(TrainCar car, SimulationFlow flow)
        {
            var livery = car != null && car.carLivery != null ? car.carLivery.id : null;
            if (flow == null || !TryGetFit(livery, out var fit))
                return null;
            var exhaust = flow.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();
            var boiler = flow.OrderedSimComps.OfType<Boiler>().FirstOrDefault();
            if (exhaust == null || boiler == null)
                return null;
            var working = SafetyValveOpeningPressure(boiler);
            var pump = flow.OrderedSimComps.OfType<SteamCompressor>().FirstOrDefault();
            var secondPump = TakesSecondAirPump(livery) ? car : null;
            var pumps = fit.Pumps + (secondPump != null && Upgrades.Fittings.HasS282SecondAirPump(car) ? 1f : 0f);
            var maxPump = fit.Pump.Steam * pumps;
            Fit(exhaust, new SteamDraft(fit.MaxBlower, fit.Natural, exhaust.entrainmentRatio, working), pump, maxPump,
                flow.OrderedSimComps.OfType<RealisticFirebox>().FirstOrDefault());
            var note = $"period blower: {fit.MaxBlower:F2} kg/s at {working:F1} bar (the mod's {exhaust.maxBlowerFlow:F2} at {exhaust.pressureForMaxBlowerFlow:F1}), " +
                       $"{SteamDraft.BlowerEntrainment:F0} kg of air a kg, natural draft {fit.Natural:F2} kg/s (the mod's {exhaust.passiveExhaust:F2}); ";
            if (pump == null)
                return note + "no steam air pump";
            var modAir = pump.maxProductionRate;
            var modFullAt = pump.pressureForMaxProduction;
            var modSteam = pump.maxSteamConsumption;
            var modReservoir = pump.mainResVolumeReadOut.Value;
            var reservoir = fit.MainReservoir > 0f ? fit.MainReservoir : modReservoir;
            FitAirPump(pump, fit.Pump, pumps, reservoir);
            NotePumps(pump, fit.Pump, fit.Pumps, pumps, secondPump);
            // The brake system took the reservoir's size as the sim started, before this fit.
            if (car.brakeSystem != null)
                car.brakeSystem.mainResVolume = reservoir;
            return note + $"{pumps:0.##} {fit.Pump.Name} air pump{(pumps > 1f ? "s" : "")}" +
                   (secondPump != null ? $" (the second {(Upgrades.Fittings.HasS282SecondAirPump(car) ? "fitted" : "not fitted")}, on the stock pump's valve)" : "") +
                   $": {fit.Pump.Air * pumps:F0} L/s of free air " +
                   $"from {fit.Pump.FullSpeedPressure:F1} bar (the mod's {modAir:F0} from {modFullAt:F1}), {maxPump:F2} kg/s of steam flat out " +
                   $"(the mod's {modSteam:F2}), into the blast pipe; main reservoir {reservoir:F0} L (the mod's {modReservoir:F0})";
        }

        // The compressor's own figures, read-only fields the stock tick reads.
        private static readonly FieldInfo MaxProductionRate = AccessTools.Field(typeof(SteamCompressor), nameof(SteamCompressor.maxProductionRate));
        private static readonly FieldInfo PressureForMaxProduction = AccessTools.Field(typeof(SteamCompressor), nameof(SteamCompressor.pressureForMaxProduction));

        /// <summary>
        /// Fits <paramref name="count"/> period pumps' free air to the game's
        /// <paramref name="pump"/>, and its main reservoir, L. The game
        /// multiplies the air by its main reservoir fill time setting (by 1 at
        /// 1000 %, the period rate), as it does every pump's.
        /// </summary>
        internal static void FitAirPump(SteamCompressor pump, AirPump period, float count, float mainReservoir)
        {
            MaxProductionRate.SetValue(pump, period.Air * count);
            PressureForMaxProduction.SetValue(pump, period.FullSpeedPressure);
            pump.mainResVolumeReadOut.Value = mainReservoir;
        }

 internal static bool TakesSecondAirPump(string livery) => UpgradeKeys.Allows(livery, UpgradeMask.S282SecondAirPump);

        /// <summary>
        /// Each tick of a fitted pump, before the game's: an S282's second air pump
        /// (<see cref="Upgrades.Fittings.HasS282SecondAirPump"/>) bought, set fitted, or taken off
        /// since it was fitted, or its host's word changed, refits its pumps at once
        /// (<see cref="RefitAirPumps"/>): two pumps while it is fitted, both on the stock pump's
        /// valve (#228). The fittings are asked again only when their version or the car's GUID has
        /// changed, so a still pump costs a lookup a tick. The brakes, the game's and Realistic Brakes', read the pump's rate as it runs
        /// (<c>BrakeSystem.compressorProductionRate</c>), so they take the new air from the next tick.
        /// </summary>
        internal static void EnsureAirPumps(SteamCompressor pump)
        {
            if (pump == null || !ByPump.TryGetValue(pump, out var fitted) || fitted.UpgradeCar == null)
                return;
            var car = fitted.UpgradeCar;
            var guid = Upgrades.Fittings.CarGuidOf(car);
            var fittingsChanged = fitted.CheckedVersion != Upgrades.Fittings.Version || fitted.CheckedGuid != guid;
            if (fittingsChanged)
            {
                fitted.CheckedVersion = Upgrades.Fittings.Version;
                fitted.CheckedGuid = guid;
                fitted.SecondFitted = Upgrades.Fittings.HasS282SecondAirPump(car);
            }
            var count = fitted.Pumps + (fitted.SecondFitted ? 1f : 0f);
            if (!fittingsChanged && Mathf.Abs(count - fitted.Count) < CountTolerance)
                return;
            var line = RefitAirPumps(pump, count);
            if (line != null)
                Main.Mod?.Logger.Log($"{car.ID}: {line}");
        }

        /// <summary>
        /// Refits a fitted pump to <paramref name="count"/> of its period pumps, their air and
        /// their steam, keeping its reservoir. Returns a line for the log when the count changed, else null.
        /// </summary>
        internal static string RefitAirPumps(SteamCompressor pump, float count)
        {
            if (pump == null || !(count >= 1f) || !ByPump.TryGetValue(pump, out var fitted) || fitted.Period.Air <= 0f
                || Mathf.Abs(fitted.Count - count) < CountTolerance)
                return null;
            fitted.Count = count;
            FitAirPump(pump, fitted.Period, count, pump.mainResVolumeReadOut.Value);
            fitted.MaxSteam = fitted.Period.Steam * count;
            var whole = Mathf.Abs(count - Mathf.Round(count)) < CountTolerance ? Mathf.RoundToInt(count) : 0;
            var pumps = whole == 1 ? "one air pump" : whole == 2 ? "two air pumps" : whole > 2 ? $"{whole} air pumps" : $"{count:0.00} air pumps' worth";
            return $"{pumps}: {fitted.Period.Air * count:F1} bar·L/s of air for {fitted.MaxSteam:F2} kg/s of steam";
        }

        /// <summary>
        /// Records the period pumps fitted to <paramref name="pump"/> (for <see cref="RefitAirPumps"/>):
        /// <paramref name="built"/> as the engine is built, <paramref name="count"/> working now; with
        /// <paramref name="upgradeCar"/>, the S282 whose second air pump <see cref="EnsureAirPumps"/> follows.
        /// </summary>
        internal static void NotePumps(SteamCompressor pump, AirPump period, int built, float count, TrainCar upgradeCar = null)
        {
            if (pump == null || !ByPump.TryGetValue(pump, out var fitted))
                return;
            fitted.Period = period;
            fitted.Pumps = built;
            fitted.Count = count;
            fitted.UpgradeCar = upgradeCar;
            if (upgradeCar == null)
                return;
            fitted.CheckedVersion = Upgrades.Fittings.Version;
            fitted.CheckedGuid = Upgrades.Fittings.CarGuidOf(upgradeCar);
            fitted.SecondFitted = Upgrades.Fittings.HasS282SecondAirPump(upgradeCar);
        }

        /// <summary>Fits a draft to <paramref name="exhaust"/> and, with <paramref name="pump"/>, the pump's steam and its exhaust into the blast pipe.</summary>
        internal static void Fit(SteamExhaust exhaust, SteamDraft draft, SteamCompressor pump = null, float maxPump = 0f, RealisticFirebox firebox = null)
        {
            ByExhaust.Remove(exhaust);
            ByExhaust.Add(exhaust, new Fitted { Draft = draft, Pump = pump, Firebox = firebox });
            if (pump == null)
                return;
            ByPump.Remove(pump);
            ByPump.Add(pump, new FittedPump { MaxSteam = maxPump });
        }

        /// <summary>A fitted air pump's steam flat out, kg/s.</summary>
        public static bool TryGetPump(SteamCompressor pump, out float maxSteam)
        {
            maxSteam = 0f;
            if (pump == null || !ByPump.TryGetValue(pump, out var fitted))
                return false;
            maxSteam = fitted.MaxSteam;
            return true;
        }

        /// <summary>The steam a fitted exhaust's air pump sends into its blast pipe now, kg/s.</summary>
        public static float PumpSteam(SteamExhaust exhaust) =>
            exhaust != null && ByExhaust.TryGetValue(exhaust, out var fitted) && fitted.Pump != null
                ? Mathf.Max(0f, fitted.Pump.steamConsumptionReadOut.Value)
                : 0f;

        /// <summary>
        /// The steam the engine's booster sends into its blast pipe now, kg/s
        /// (<see cref="Booster.StackSteam"/>): with the cylinders' exhaust, it
        /// draws the fire (#351).
        /// </summary>
        public static float BoosterSteam(SteamExhaust exhaust)
        {
            var car = exhaust != null ? SimCars.Of(exhaust) : null;
            return car != null && RealisticBooster.TryGet(car, out var booster) && booster.Fitted
                ? Booster.StackSteam(booster.Flow, booster.Model.Spec)
                : 0f;
        }

        /// <summary>
        /// The steam the engine's over-fire jets take from the boiler now, kg/s:
        /// from the turret like the blower's, so drawn with it.
        /// </summary>
        public static float JetSteam(SteamExhaust exhaust) =>
            exhaust != null && ByExhaust.TryGetValue(exhaust, out var fitted) && fitted.Firebox != null
                ? Mathf.Max(0f, fitted.Firebox.Model.JetSteamFlow)
                : 0f;

        /// <summary>
        /// The steam the engine's drifting valve takes from the boiler now,
        /// kg/s: from the turret like the blower's, so drawn with it
        /// (<see cref="EngineDrift.SteamUsed"/>).
        /// </summary>
        public static float DriftingSteam(SteamExhaust exhaust) =>
            exhaust != null && ByExhaust.TryGetValue(exhaust, out var fitted) && fitted.Firebox != null
                ? EngineDrift.SteamUsed(fitted.Firebox.Car)
                : 0f;

        public static bool TryGet(SteamExhaust exhaust, out SteamDraft draft)
        {
            draft = default(SteamDraft);
            if (exhaust == null || !ByExhaust.TryGetValue(exhaust, out var fitted))
                return false;
            draft = fitted.Draft;
            return true;
        }

 public static float NozzleSteam(SteamExhaust exhaust, SteamDraft draft, out float fromBoiler)
        {
            var cab = draft.BlowerSteam(exhaust.boilerPressure.Value, exhaust.blowerControl.Value);
            // A shed crew bring their own line.
            var line = WatchOrder.AtWork(SimCars.Of(exhaust))?.Drawing == true ? 1f : Shed.ShedConnections.BlowerLine(exhaust);
            var house = line > 0f ? draft.BlowerSteam(Shed.ShedConnections.HousePressure, line) : 0f;
            fromBoiler = house > cab ? 0f : cab;
            return Mathf.Max(cab, house);
        }

        /// <summary>The blower's steam now, kg/s, fitted or as the game works it out.</summary>
        public static float BlowerSteam(SteamExhaust exhaust)
        {
            if (exhaust == null)
                return 0f;
            if (TryGet(exhaust, out var draft))
                return NozzleSteam(exhaust, draft, out _);
            return exhaust.maxBlowerFlow * Mathf.Min(Mathf.InverseLerp(1f, exhaust.pressureForMaxBlowerFlow, exhaust.boilerPressure.Value),
                exhaust.blowerControl.Value);
        }

        /// <summary>The draft with no steam, kg/s of air, fitted or the game's.</summary>
        public static float Natural(SteamExhaust exhaust) =>
            TryGet(exhaust, out var draft) ? draft.Natural : exhaust != null ? exhaust.passiveExhaust : 0f;
    }
}
