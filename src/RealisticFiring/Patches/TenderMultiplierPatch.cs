using System.Collections.Generic;
using System.Reflection;
using DV.Simulation.Cars;
using HarmonyLib;
using LocoSim.Definitions;
using RealisticFiring.Sim;

namespace RealisticFiring.Patches
{
 [HarmonyPatch(typeof(SimController), nameof(SimController.Initialize))]
    [HarmonyPriority(Priority.First)]
    internal static class TenderMultiplierPatch
    {
        // The CCL stoker's own copy of the firebox multiplier, from tender units to firebox kg (its oil feed reads it).
        private const string CclStokerMultiplier = "FireboxCoalConsumptionMultiplier";

        private static readonly HashSet<string> Told = new HashSet<string>();

        private static void Prefix(SimController __instance, TrainCar trainCar)
        {
            if (trainCar == null || trainCar.carLivery == null || !Fired(trainCar) || !(MapWear.Pace < 1f))
                return;
            var coalWas = __instance.firebox != null ? __instance.firebox.coalConsumptionMultiplier : 1f;
            var waterWas = 1f;
            if (__instance.firebox != null)
                __instance.firebox.coalConsumptionMultiplier = 1f;
            var order = __instance.connectionsDefinition != null ? __instance.connectionsDefinition.executionOrder : null;
            if (order != null)
            {
                foreach (var definition in order)
                {
                    if (definition is BoilerDefinition boiler)
                    {
                        waterWas = boiler.waterConsumptionMultiplier;
                        boiler.waterConsumptionMultiplier = 1f;
                    }
                    else if (definition != null)
                    {
                        var field = definition.GetType().GetField(CclStokerMultiplier, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                        if (field != null && field.FieldType == typeof(float))
                            field.SetValue(definition, 1f);
                    }
                }
            }
            if (Told.Add(trainCar.carLivery.id))
                Main.Mod.Logger.Log($"{trainCar.carLivery.id}: the game's tender multipliers off (coal {coalWas:G3} to 1, water {waterWas:G3} to 1)");
        }

        // Fired by the mod: its coal firebox, or an oil burner it runs.
        private static bool Fired(TrainCar car) =>
            Main.ReplacementEnabled && FireboxRegistry.IsSupported(car)
            || StockOilConversion.IsOil(car)
            || OilBurnerFit.IsOilBurner(car);
    }
}
