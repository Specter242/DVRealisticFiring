using System.Linq;
using DV.Simulation.Controllers;
using LocoSim.Implementations;
using LocoSim.Resources;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>The same pile as the fireman's shovel and the tank the injectors draw from.</summary>
    internal sealed class WatchStores
    {
        private readonly CoalPileSimController pile;
        private readonly ResourceContainer tank;
        private readonly BoilerWaterRig rig;
        private readonly float multiplier;
        private readonly float liters;
        private readonly OilFeed oil;

        internal WatchStores(BoilerWaterRig rig, RealisticOilFirebox burner)
        {
            this.rig = rig;
            oil = burner?.Feed;
            var car = rig.Car;
            var tender = car?.couplers?.Length > 1 ? car.rearCoupler.CoupledCar() : null;
            // Another engine coupled behind keeps its own. (Not every custom tender passes the game's test for one.)
            if (tender?.SimController?.firebox != null) tender = null;
            if (tender != null && Net.Follows(tender)) tender = null;
            var sim = car?.SimController;
            pile = sim?.coalPile ?? tender?.SimController?.coalPile;
            multiplier = sim?.firebox != null && sim.firebox.coalConsumptionMultiplier > 0f ? sim.firebox.coalConsumptionMultiplier : 1f;
            tank = Tank(car) ?? Tank(tender);
            liters = rig.TenderPerKg;
        }

        private static ResourceContainer Tank(TrainCar car) =>
            car?.SimController?.SimulationFlow?.OrderedSimComps.OfType<ResourceContainer>().FirstOrDefault(c => c.resourceType == ResourceContainerType.WATER);

        internal float Fuel => oil != null ? oil.TenderFuel : pile != null ? pile.CoalAvailable() / multiplier : 0f;
        // With the game's resource consumption at nothing, a tank with water in it is never drawn down.
        internal float Water => tank != null ? tank.amountReadOut.Value / (liters > 0f ? liters : 1f) : 0f;
        internal float TakeCoal(float kg) => pile != null ? pile.TryRemoveCoal(kg * multiplier) / multiplier : 0f;

        internal float Feed(float kg)
        {
            var amount = Mathf.Min(kg, Water);
            if (!(amount > 0f)) return 0f;
            if (!(liters > 0f))
            {
                rig.AddWatchWater(amount);
                return amount;
            }
            var before = tank.amountReadOut.Value;
            tank.consumeExtIn.Value = amount * liters;
            var taken = (before - tank.amountReadOut.Value) / liters;
            if (taken > 0f) rig.AddWatchWater(taken);
            return taken;
        }
    }
}
