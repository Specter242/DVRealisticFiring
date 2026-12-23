using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LocoSim.Definitions;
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

        // Under half a 2.5% notch. Return the lever at most twice a second.
        private const float UnderStop = 0.01f;
        private float stopCooldown;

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
                    return Mathf.Max(0f, Mathf.Max(0f, coalAmount.Value) / (multiplier * Modifier) - Owed);
                // The pile's own reading takes the game's consumption modifier off.
                var pile = StockOilConversion.TenderPile(car);
                return pile != null ? Mathf.Max(0f, Mathf.Max(0f, pile.CoalAvailable() - pendingPile) / multiplier - Owed) : 0f;
            }
        }

        /// <summary>Whether the oil comes from the tender's coal pile (no tender ports on the engine).</summary>
        public bool FromPile => !coalAmount.IsConnected;

        /// <summary>What the tender gives up, in its own liters, for a firebox kg of oil.</summary>
        internal float TenderPerFireboxKg => multiplier * Modifier;

        // The game's consumption modifier, for what a store is worth; and as it is, for what it gives up: nothing at 0.
        private float Modifier => Consumption > 0f ? Consumption : 1f;
        private float Consumption => gameParams != null ? Mathf.Max(0f, gameParams.ResourceConsumptionModifier) : 1f;

        public override void Tick(float delta)
        {
            // On a multiplayer client the host simulates; its ports carry the host's values.
            if (Net.Follows(car))
                return;
            if (!resolved)
                Resolve();
            // Only the simulator corrects the port, even when only a guest
            // has the cab loaded. A lagging handle cannot undo a newer opening.
            stopCooldown -= delta;
            if (firebox != null && firebox.Stop.In && !firebox.ValveGrab.Held && stopCooldown <= 0f
                && control.Value < firebox.Stop.At - UnderStop)
            {
                ControlPort?.ExternalValueUpdate(firebox.Stop.At);
                stopCooldown = 0.5f;
            }
            stokingNormalized.Value = FiringValve;
        }

        // Oil a clock skip burned, firebox kg, that waits for the next tick's
        // draw: only where the tender's port is passed on, and read as it ticks.
        // Saved with the fire until then.
        internal float Owed { get; set; }

        // A tender coupled again after a load passes its first draws on to nothing: what is owed waits until its oil
        // has been read for this many ticks running, a second.
        internal const int TicksRead = 50;
        private int ticksRead;

        /// <summary>
        /// Takes <paramref name="fireboxKg"/> of oil a clock skip burned from the
        /// tender: at once from its pile or its own container, so that a save
        /// made before the next tick has it gone; else with the next draw.
        /// </summary>
        internal void Owe(float fireboxKg)
        {
            if (!(fireboxKg > 0f) || float.IsInfinity(fireboxKg))
                return;
            if (FromPile)
            {
                pendingPile += fireboxKg * multiplier;
                var pile = StockOilConversion.TenderPile(car);
                if (pile == null)
                    return;
                pile.TryRemoveCoal(pendingPile);
                pendingPile = 0f;
                return;
            }
            if (Consumption <= 0f)
                return;
            // A container takes a draw as it is written, and sets it back to nothing.
            if (coalConsume.Value == 0f)
            {
                coalConsume.Value = fireboxKg * multiplier * Consumption;
                if (coalConsume.Value == 0f)
                    return;
                coalConsume.Value = 0f;
            }
            Owed += fireboxKg;
        }

        /// <summary>Shuts the firing valve and takes its stop out, as whoever leaves the engine would.</summary>
        internal void Shut()
        {
            firebox?.Stop.Restore(0f);
            var valve = ControlPort;
            if (valve != null && valve.type == PortType.EXTERNAL_IN)
                valve.ExternalValueUpdate(0f);
        }

        /// <summary>Takes <paramref name="fireboxKg"/> of oil from the tender, and the burner's steam.</summary>
        public void Draw(float fireboxKg, float steamPerSecond, float delta)
        {
            fireboxKg = Mathf.Max(0f, fireboxKg);
            ticksRead = !FromPile && coalAmount.Value > 0f ? Mathf.Min(ticksRead + 1, TicksRead) : 0;
            if (Owed > 0f && (FromPile || ticksRead >= TicksRead))
            {
                fireboxKg += Owed;
                Owed = 0f;
            }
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
                coalConsume.Value = Mathf.Max(0f, fireboxKg) * multiplier * Consumption;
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
