using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LocoSim.Implementations;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// Stands in for the CCL stoker an oil burner fakes its feed with,
    /// under the same component ID, ports, and port references. Its control
    /// (the cab's "stoker" valve) is now the firing valve, which the
    /// <see cref="RealisticOilFirebox"/> reads; the firebox draws its oil
    /// through here from the tender at the stoker's own multiplier, as CCL's
    /// stoker would (it takes amount × multiplier from the tender for amount
    /// into the firebox), so each mod keeps its fuel economy. The atomizer's
    /// and heater's steam goes through the stoker's steam read-out where the
    /// loco wires it into the boiler's consumption, and straight from the
    /// boiler otherwise. With no tender ports (an S282 converted to oil,
    /// <see cref="StockOilConversion"/>), the oil is the tender's coal pile's.
    /// </summary>
    internal sealed class OilFeed : SimComponent
    {
        private static readonly AccessTools.FieldRef<PortReference, Port> ReferencedPort =
            AccessTools.FieldRefAccess<PortReference, Port>("port");

        // Each car's feed, so its firebox joins it whichever is built first:
        // a feed built first otherwise joined only on the host's first tick,
        // and a client, which does not simulate it, never (Vincent5482 on
        // Nexus, 2026-10-21: no firing valve percentage as a client).
        private static readonly ConditionalWeakTable<TrainCar, OilFeed> ByCar = new ConditionalWeakTable<TrainCar, OilFeed>();

        private readonly Port steamConsumption;
        private readonly Port stokingNormalized;
        private readonly PortReference control;
        private readonly PortReference coalAmount;
        private readonly PortReference coalConsume;

        private readonly TrainCar car;
        private readonly float multiplier;
        private readonly bool steamWired;
        private RealisticOilFirebox firebox;
        private Boiler boiler;
        private bool resolved;
        private float pendingSteam;

        // A tender pile holds tonnes, where a float steps by a gram or so; the
        // feed's few grams a tick are taken from it in lots of this size, in
        // tender units.
        private const float PileLot = 0.05f;
        private float pendingPile;

        public OilFeed(StokerDefinitionValues def, TrainCar car, float tenderPerFireboxKg, bool steamWired)
            : base(def.Id)
        {
            this.car = car;
            multiplier = tenderPerFireboxKg > 0f ? tenderPerFireboxKg : 1f;
            this.steamWired = steamWired;
            ControlName = def.Control != null ? def.Control.ID : "";

            steamConsumption = AddPort(def.SteamConsumptionReadOut);
            stokingNormalized = AddPort(def.StokingNormalizedReadOut);
            control = AddPortReference(def.Control);
            AddPortReference(def.SteamPressure);
            AddPortReference(def.FireboxCoalLevel);
            AddPortReference(def.FireboxCoalCapacity);
            AddPortReference(def.FireboxCoalControl);
            coalAmount = AddPortReference(def.CoalAmount);
            coalConsume = AddPortReference(def.CoalConsume);

            if (car != null)
            {
                ByCar.Remove(car);
                ByCar.Add(car, this);
            }
        }

        /// <summary>The control its firing valve is, by the stoker's reference name.</summary>
        public string ControlName { get; }

        /// <summary>The cab control's port the firing valve is, once the graph is connected; null before.</summary>
        public string ControlPortId => control.IsConnected ? ReferencedPort(control)?.id : null;

        /// <summary>The firing valve's cab port, for the fireman's hand.</summary>
        internal Port ControlPort => control.IsConnected ? ReferencedPort(control) : null;

        /// <summary>The firing valve, 0 shut to 1 wide open: never under its stop.</summary>
        public float FiringValve => firebox != null ? firebox.Stop.Limit(control.Value) : Mathf.Clamp01(control.Value);

        /// <summary>Fuel the tender can give, in firebox kg.</summary>
        public float TenderFuel
        {
            get
            {
                if (coalAmount.IsConnected)
                    return Mathf.Max(0f, coalAmount.Value) / (multiplier * Modifier);
                // The pile's own reading takes the game's consumption modifier off.
                var pile = StockOilConversion.TenderPile(car);
                return pile != null ? Mathf.Max(0f, pile.CoalAvailable() - pendingPile) / multiplier : 0f;
            }
        }

        /// <summary>Whether the oil comes from the tender's coal pile (no tender ports on the engine).</summary>
        public bool FromPile => !coalAmount.IsConnected;

        private float Modifier
        {
            get
            {
                var modifier = gameParams != null ? gameParams.ResourceConsumptionModifier : 1f;
                return modifier > 0f ? modifier : 1f;
            }
        }

        public override void Tick(float delta)
        {
            // On a multiplayer client the host simulates; its ports carry the host's values.
            if (Net.Follows(car))
                return;
            if (!resolved)
                Resolve();
            stokingNormalized.Value = FiringValve;
        }

        /// <summary>Takes <paramref name="fireboxKg"/> of oil from the tender, and the burner's steam.</summary>
        public void Draw(float fireboxKg, float steamPerSecond, float delta)
        {
            if (FromPile)
            {
                // The pile, as the shovel takes from it; Multiplayer carries its amount.
                pendingPile += Mathf.Max(0f, fireboxKg) * multiplier;
                var pile = pendingPile >= PileLot ? StockOilConversion.TenderPile(car) : null;
                if (pile != null)
                {
                    pile.TryRemoveCoal(pendingPile);
                    pendingPile = 0f;
                }
            }
            else
            {
                // Every tick, nothing included, as CCL's stoker writes it: a fuel
                // container takes and resets it, a tender's forwarded port is read.
                coalConsume.Value = Mathf.Max(0f, fireboxKg) * multiplier * Modifier;
            }
            steamConsumption.Value = steamPerSecond;
            if (steamWired || !(delta > 0f))
                return;
            pendingSteam += steamPerSecond * delta;
            var vessel = InjectorRig.VesselOf(boiler);
            if (vessel != null && pendingSteam >= RealisticStoker.SteamLot)
            {
                vessel.RemoveSteam(Mathf.Min(pendingSteam, vessel.mass));
                pendingSteam = 0f;
            }
        }

        private void Resolve()
        {
            resolved = true;
            if (car == null)
                return;
            if (RealisticOilFirebox.TryGet(car, out var built))
                Join(built);
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            boiler = flow != null ? flow.OrderedSimComps.OfType<Boiler>().FirstOrDefault() : null;
        }

        /// <summary>Joins the firebox at once, before either ticks, if it is built yet; it joins this when built after.</summary>
        internal void JoinFirebox()
        {
            if (car != null && RealisticOilFirebox.TryGet(car, out var built))
                Join(built);
        }

        /// <summary>The feed built for <paramref name="car"/>, for its firebox built after it; null with none.</summary>
        internal static OilFeed Of(TrainCar car) => car != null && ByCar.TryGetValue(car, out var feed) ? feed : null;

        /// <summary>Joins <paramref name="oil"/>, its car's firebox, both ways.</summary>
        internal void Join(RealisticOilFirebox oil)
        {
            firebox = oil;
            oil.Feed = this;
        }
    }
}
