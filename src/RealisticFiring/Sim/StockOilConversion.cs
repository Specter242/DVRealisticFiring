using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using DV.JObjectExtstensions;
using DV.Simulation.Controllers;
using DV.ThingTypes;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
 internal static class StockOilConversion
    {
        internal const string Livery = "LocoS282A";
        internal const string TankLivery = "LocoS060";

        internal static UpgradeMask Flag(string id) => id == TankLivery ? UpgradeMask.S060OilBurner
            : id == Livery ? UpgradeMask.S282OilBurner : UpgradeMask.None;

        internal static bool Enabled(string id) => Main.Session != null &&
            (id == TankLivery ? Main.Session.S060OilBurner : id == Livery && Main.Session.S282OilBurner);

        internal const string TenderLivery = "LocoS282B";

        /// <summary>The oil feed's sim component, standing where a CCL oil burner has its stoker.</summary>
        internal const string FeedId = "rfOilFeed";

        /// <summary>The firing valve: the burner's own cab control, as the S282 has no stoker's to take. Shut by default.</summary>
        internal static readonly StokerJetControls.Valve FiringValve = new StokerJetControls.Valve("rfFiringValve", "Firing valve", null, 0f);

        /// <summary>
        /// Fuel oil's heat, J a litre: Bunker C, about 18,500 Btu/lb (43 MJ/kg)
        /// at 0.97 kg/L (period handbooks give 18,000 to 19,000 Btu/lb; the
        /// density inferred).
        /// </summary>
        internal const float OilHeatPerLitre = 41.7e6f;

        /// <summary>
        /// Litres of oil from the tender per firebox kg: the fire's kg are the
        /// stock coal's (<see cref="FireboxParameters.CoalHeatContent"/>), so a
        /// litre goes about 1.3 times as far as a kg of coal. The tender's
        /// coal container holds the oil, a litre a unit.
        /// </summary>
        internal static float LitresPerFireboxKg => FireboxParameters.CoalHeatContent / OilHeatPerLitre;

        private sealed class Decision
        {
            public bool Oil;
        }

        private static readonly ConditionalWeakTable<TrainCar, Decision> Built = new ConditionalWeakTable<TrainCar, Decision>();

        // The GUID of the car being built as a save loads: TrainCar.Awake
        // builds its sim before the game gives it its GUID.
        private static string spawningGuid;

        /// <summary>A car being built, and the GUID known for the spawn it is nested in.</summary>
        internal sealed class SpawnScope
        {
            private readonly string outer;

            internal SpawnScope(string outer) => this.outer = outer;

            internal void End() => spawningGuid = outer;
        }

        /// <summary>
        /// Whether <paramref name="car"/> is a stock locomotive built as an oil burner.
        /// Decided the first time it is asked, as the engine's sim is built,
        /// and kept for the engine's life.
        /// </summary>
        internal static bool IsOil(TrainCar car)
        {
            if (car == null || car.carLivery == null || Flag(car.carLivery.id) == UpgradeMask.None)
                return false;
            if (Built.TryGetValue(car, out var known))
                return known.Oil;
            var oil = false;
            try
            {
                var id = car.carLivery.id;
                var guid = Upgrades.Fittings.CarGuidOf(car) ?? spawningGuid;
                // A guest needs the graph the host actually built, even while a purchase is pending.
                oil = Enabled(id) && (Net.IsGuest && Upgrades.Fittings.HostBuiltOil(guid) is bool host
                    ? host : Upgrades.Fittings.HasForGuid(Flag(id), guid));
            }
            catch (Exception e)
            {
                Main.Mod?.Logger.LogException($"{car.name}: whether the locomotive is converted to oil couldn't be read; built as coal", e);
            }
            Built.Add(car, new Decision { Oil = oil });
            if (oil)
                Main.Mod?.Logger.Log($"{car.carLivery.id} {(spawningGuid != null ? spawningGuid : car.name)}: converted to oil, built as an oil burner");
            return oil;
        }

        /// <summary>How <paramref name="car"/> was built, without deciding it; false if it isn't decided yet.</summary>
        internal static bool TryBuilt(TrainCar car, out bool oil)
        {
            oil = false;
            if (car == null || !Built.TryGetValue(car, out var known))
                return false;
            oil = known.Oil;
            return true;
        }

        internal static bool ConvertedNow(TrainCar car) =>
            car != null && car.carLivery != null && Enabled(car.carLivery.id) && Upgrades.Fittings.HasOilBurner(car);

        internal static bool Pending(TrainCar car) =>
            car != null && car.carLivery != null && Flag(car.carLivery.id) != UpgradeMask.None && ConvertedNow(car) != IsOil(car);

        /// <summary>The engine coupled ahead of <paramref name="tender"/>, an S282 tender; null without one.</summary>
        internal static TrainCar EngineAhead(TrainCar tender)
        {
            var engine = tender != null && tender.frontCoupler != null && tender.frontCoupler.coupledTo != null ? tender.frontCoupler.coupledTo.train : null;
            return engine != null && engine.carLivery != null && engine.carLivery.id == Livery ? engine : null;
        }

        /// <summary>The tender behind <paramref name="engine"/>, an S282's; null without one.</summary>
        internal static TrainCar TenderBehind(TrainCar engine)
        {
            var tender = engine != null && engine.rearCoupler != null && engine.rearCoupler.coupledTo != null ? engine.rearCoupler.coupledTo.train : null;
            return tender != null && tender.carLivery != null && tender.carLivery.id == TenderLivery ? tender : null;
        }

        /// <summary>Whether <paramref name="tender"/> is an S282 tender coupled behind an S282 built to burn oil: it carries oil.</summary>
        internal static bool IsOilTender(TrainCar tender) =>
            tender != null && tender.carLivery != null && tender.carLivery.id == TenderLivery && IsOil(EngineAhead(tender));

        internal static TrainCar FuelCarrier(TrainCar engine) =>
            engine != null && engine.carLivery?.id == TankLivery ? engine : TenderBehind(engine);

        /// <summary>The oil the engine's feed draws: the tender's coal pile, which holds it, a litre a unit.</summary>
        internal static CoalPileSimController TenderPile(TrainCar engine)
        {
            var tender = FuelCarrier(engine);
            return tender != null && tender.SimController != null ? tender.SimController.coalPile : null;
        }

        /// <summary>
        /// The GUID (null: not known) of the car about to be built, until <see cref="Spawned"/> takes the
        /// scope back. A car spawned by a handler of this one's spawn has a scope of its own.
        /// </summary>
        internal static SpawnScope Spawning(string guid)
        {
            var scope = new SpawnScope(spawningGuid);
            spawningGuid = guid;
            return scope;
        }

        /// <summary>The end of a spawn, failed or not: the GUID of the spawn around it stands again. Null (the spawn's start was never reached) changes nothing.</summary>
        internal static void Spawned(SpawnScope scope) => scope?.End();

        /// <summary>The patches that tell a car's GUID while it is built: without one, a guest can build for coal what its host built for oil.</summary>
        internal static readonly Type[] SpawnPatches = { typeof(SpawningLoaded), typeof(SpawningNearest), typeof(SpawningUnique) };

        // The car's GUID while a save's car is built.
        [HarmonyPatch(typeof(CarSpawner), nameof(CarSpawner.SpawnLoadedCar))]
        private static class SpawningLoaded
        {
            private static void Prefix(string carGuid, out SpawnScope __state) => __state = Spawning(carGuid);
            private static Exception Finalizer(Exception __exception, SpawnScope __state)
            {
                Spawned(__state);
                return __exception;
            }
        }

        // As above, for a caboose brought back from the last session.
        [HarmonyPatch(typeof(CarSpawner), nameof(CarSpawner.SpawnLoadedCarAtNearestAvailableSpace))]
        private static class SpawningNearest
        {
            private static void Prefix(string carGuid, out SpawnScope __state) => __state = Spawning(carGuid);
            private static Exception Finalizer(Exception __exception, SpawnScope __state)
            {
                Spawned(__state);
                return __exception;
            }
        }

        // A unique car brought back as it was deleted (an owned engine from its
        // garage): the game restores its GUID after building it.
        [HarmonyPatch(typeof(CarSpawner), "BaseSpawn")]
        private static class SpawningUnique
        {
            private static readonly AccessTools.FieldRef<CarSpawner, Dictionary<TrainCarLivery, JObject>> Deleted =
                AccessTools.FieldRefAccess<CarSpawner, Dictionary<TrainCarLivery, JObject>>("deletedUniqueCarLiveryToLastCarState");

            private static void Prefix(CarSpawner __instance, GameObject carToSpawn, bool uniqueCar, out SpawnScope __state)
            {
                __state = Spawning(null);
                if (!uniqueCar || carToSpawn == null)
                    return;
                var livery = carToSpawn.GetComponentInChildren<TrainCar>(true)?.carLivery;
                if (livery != null && Flag(livery.id) != UpgradeMask.None && Deleted(__instance).TryGetValue(livery, out var state) && state != null)
                    spawningGuid = state.GetString("carGuid");
            }

            private static Exception Finalizer(Exception __exception, SpawnScope __state)
            {
                Spawned(__state);
                return __exception;
            }
        }
    }
}
