using System.Linq;
using DV.JObjectExtstensions;
using DV.Simulation.Controllers;
using LocoSim.Definitions;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
#if !PUBLIC_RELEASE
using RealisticFiring.Diagnostics;
#endif
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// What a Custom Car Loader stoker definition says: its ID, ports, port
    /// references, and settings. Read once from CCL's definition by
    /// <c>StokerDefinitionPatch</c>, so the stoker itself needs no CCL types.
    /// </summary>
    internal sealed class StokerDefinitionValues
    {
        public string Id;

        /// <summary>Feed at full speed, in tender kg/s (CCL's MaxTransferRate).</summary>
        public float MaxTransferRate;

        public float MaxWorkingPressure;
        public float SmoothTime;

        public PortDefinition SteamConsumptionReadOut;
        public PortDefinition StokingNormalizedReadOut;
        public PortReferenceDefinition Control;
        public PortReferenceDefinition SteamPressure;
        public PortReferenceDefinition FireboxCoalLevel;
        public PortReferenceDefinition FireboxCoalCapacity;
        public PortReferenceDefinition FireboxCoalControl;
        public PortReferenceDefinition CoalAmount;
        public PortReferenceDefinition CoalConsume;
    }

    /// <summary>
    /// Replaces CCL's SteamMechanicalStoker under the same component ID,
    /// ports, and port references, driving a <see cref="Stoker"/>. The cab's
    /// stoker valve is the engine throttle; until the mod's jet controls are
    /// in the cab, the jets stay at the working setting while the stoker runs
    /// and the master jet is cracked while it is shut. Coal is drawn from the
    /// tender through the loco's own firebox multiplier, and the engine and
    /// jets take their steam from the boiler unless the loco already wires the
    /// stoker's steam readout into the boiler's consumption.
    /// </summary>
    internal sealed class RealisticStoker : SimComponent
    {
        // CCL's stoker turns from 2 bar.
        private const float MinWorkingPressure = 2f;

        // With the stoker shut the fireman shuts the jets but leaves the
        // master valve cracked, so the table doesn't overheat.
        private const float CrackedMasterJet = 0.03f;

        // Without a known firebox burn time, for the steam estimate only.
        private const float FallbackBurnTime = 120f;

        // A boiler holds tens of tonnes, where a float steps by about 4 g; the
        // stoker's few grams a tick would round away, so its steam is taken in
        // lots of this size, in kg.
        internal const float SteamLot = 0.25f;

        private readonly Port steamConsumption;
        private readonly Port stokingNormalized;
        private readonly PortReference control;
        private readonly PortReference steamPressure;
        private readonly PortReference fireboxCoalLevel;
        private readonly PortReference fireboxCoalCapacity;
        private readonly PortReference fireboxCoalControl;
        private readonly PortReference coalAmount;
        private readonly PortReference coalConsume;

        private readonly TrainCar car;
        private readonly float maxTransferRate;
        private readonly float fullSpeedPressure;
        private readonly float smoothTime;
        private readonly float coalMultiplier;
        private readonly bool steamWired;
        private readonly bool upgrade;

        private RealisticFirebox firebox;
        private Boiler boiler;
        private Stoker stoker;
        private bool resolved;
        private float pendingSteam;

        // The jet valves' control ports, in StokerJetControls.Valves order;
        // null on locos without them. The operating lever's, if any.
        private Port[] jetPorts;
        private Port reversePort;

        public RealisticStoker(StokerDefinitionValues def, TrainCar car, float coalMultiplier, bool steamWired, bool upgrade = false)
            : base(def.Id)
        {
            this.car = car;
            this.upgrade = upgrade;
            maxTransferRate = def.MaxTransferRate;
            fullSpeedPressure = def.MaxWorkingPressure;
            smoothTime = def.SmoothTime;
            this.coalMultiplier = coalMultiplier > 0f ? coalMultiplier : 1f;
            this.steamWired = steamWired;

            steamConsumption = AddPort(def.SteamConsumptionReadOut);
            stokingNormalized = AddPort(def.StokingNormalizedReadOut);
            control = AddPortReference(def.Control);
            steamPressure = AddPortReference(def.SteamPressure);
            fireboxCoalLevel = AddPortReference(def.FireboxCoalLevel);
            fireboxCoalCapacity = AddPortReference(def.FireboxCoalCapacity);
            fireboxCoalControl = AddPortReference(def.FireboxCoalControl);
            coalAmount = AddPortReference(def.CoalAmount);
            coalConsume = AddPortReference(def.CoalConsume);
        }

        /// <summary>
        /// Whether the stoker is on the engine now: always, but for the stock
        /// S282's, an upgrade bought at a career manager (<see cref="Upgrades.Fittings.HasStoker"/>).
        /// Unfitted, it is built but idle, so buying it fits it at once.
        /// </summary>
        internal bool Fitted
        {
            get
            {
                if (!upgrade)
                    return true;
                var guid = Upgrades.Fittings.CarGuidOf(car);
                if (fittedVersion != Upgrades.Fittings.Version || fittedGuid != guid)
                {
                    fittedVersion = Upgrades.Fittings.Version;
                    fittedGuid = guid;
                    fitted = Upgrades.Fittings.HasStoker(car);
                }
                return fitted;
            }
        }

        private int fittedVersion = -1;
        private string fittedGuid;
        private bool fitted;

        /// <summary>The stoker model, once the first tick has found the firebox; null while it isn't fitted.</summary>
        internal Stoker Model => Fitted ? stoker : null;

        private static readonly HarmonyLib.AccessTools.FieldRef<PortReference, Port> ReferencedPort =
            HarmonyLib.AccessTools.FieldRefAccess<PortReference, Port>("port");

        /// <summary>The stoker engine's throttle port, for the fireman's hand.</summary>
        internal Port ThrottlePort => control.IsConnected ? ReferencedPort(control) : null;

        // A jam is saved, so a reload or a recreated stoker does not clear it
        // without the reversing that clears it (audit 2026-10-10). The stock
        // and Custom Car Loader stokers save nothing, and ignore this.
        public const string JammedSaveKey = "rfJammed";
        private bool savedJam;
        public const string HandlingSaveKey = "rfStokerHandling";
        private StokerState? savedHandling;

        public override bool HasSaveData => true;

        public override JObject GetSaveStateData()
        {
            var data = new JObject();
            if (stoker != null ? stoker.Jammed : savedJam)
                data.SetBool(JammedSaveKey, true);
            var state = stoker != null ? stoker.CaptureState() : savedHandling ?? default;
            if (state.TableCoal > 0f || state.Packing > 0f || state.TableCake > 0f || state.TableWarmth > 0f || state.Jammed)
                data[HandlingSaveKey] = JObject.FromObject(state);
            return data;
        }

        public override void SetSaveStateData(JObject savedData)
        {
            savedJam = savedData != null && savedData.GetBool(JammedSaveKey) == true;
            savedHandling = savedData?[HandlingSaveKey] is JObject handlingData ? ReadHandling(handlingData) : null;
            if (stoker != null) RestoreHandling();
        }

        // In its own method: Harmony cannot put the tick guard's finalizer on
        // a method with an exception filter in it (Patches.TickGuard).
        private static StokerState? ReadHandling(JObject handlingData)
        {
            try { return handlingData.ToObject<StokerState>(); }
            catch (System.Exception e) when (e is System.FormatException || e is Newtonsoft.Json.JsonException || e is System.OverflowException)
            {
                Main.Mod?.Logger.Warning("Invalid stoker handling data; using the legacy jam state");
                return null;
            }
        }

        private void RestoreHandling()
        {
            if (savedHandling.HasValue) stoker.RestoreState(savedHandling.Value);
            else stoker.RestoreState(default);
            if (savedJam && !stoker.Jammed) stoker.Jam();
        }

        /// <summary>Where its coal goes: the zoned fire, or the coal port of a stock firebox.</summary>
        internal bool FeedsZonedFire => firebox != null;

        /// <summary>Gives the stoker its firebox, boiler, and optional operating lever directly, for checks outside the game.</summary>
        internal void Attach(RealisticFirebox realisticFirebox, Boiler steamSource, Port operatingLever = null)
        {
            firebox = realisticFirebox;
            boiler = steamSource;
            reversePort = operatingLever;
            Build();
        }

        /// <summary>
        /// The tender coal the stoker reached on its last tick, in firebox kg,
        /// where it reached it from, and the way its engine was set to run.
        /// </summary>
        public float CoalReached { get; private set; }
        public string CoalFrom { get; private set; } = "none";
        public StokerDirection Direction { get; private set; }

        private bool saidPortEmpty;

        public override void Tick(float delta)
        {
            // On a multiplayer client the host simulates; its ports carry the host's values.
            if (Net.Follows(car))
                return;
#if !PUBLIC_RELEASE
            var start = PerfMeter.Start();
#endif
            Step(delta);
#if !PUBLIC_RELEASE
            PerfMeter.Stop(PerfSection.Stoker, start);
#endif
        }

        private void Step(float delta)
        {
            if (!resolved)
                Resolve();
            if (!(delta > 0f))
                return;
            if (WatchOrder.AtWork(car) != null)
            {
                // The shed crew fire by hand, whatever its valves were left at.
                coalConsume.Value = 0f;
                stokingNormalized.Value = 0f;
                steamConsumption.Value = 0f;
                firebox?.Unstoke();
                return;
            }
            if (!Fitted)
            {
                // Not bought: it feeds nothing, draws no coal or steam, and the
                // fire, gauges, and fireman see no stoker.
                coalConsume.Value = 0f;
                stokingNormalized.Value = 0f;
                steamConsumption.Value = 0f;
                CoalReached = 0f;
                CoalFrom = "none: not fitted";
                firebox?.Unstoke();
                return;
            }

            var modifier = gameParams != null ? gameParams.ResourceConsumptionModifier : 1f;
            // The real pile is authoritative on the host, as for shoveling.
            // A CCL tender relay can be stale but still positive: that used
            // to limit each tick's feed while bypassing the empty-port
            // fallback. Only use the relay when no real pile is available.
            var portCoal = coalAmount.IsConnected ? Mathf.Max(0f, coalAmount.Value) / (coalMultiplier * (modifier > 0f ? modifier : 1f)) : 0f;
            var pile = TenderPile();
            if (pile != null && coalAmount.IsConnected && portCoal <= 0f && pile.CoalAvailable() > 0f && !saidPortEmpty)
            {
                saidPortEmpty = true;
                Main.Mod?.Logger.Log($"{car?.ID}: the stoker's tender port reads no coal; it takes the coal pile's ({pile.CoalAvailable() / coalMultiplier:F0} kg), as the shovel does");
            }
            var available = pile != null ? pile.CoalAvailable() / coalMultiplier : portCoal;
            CoalReached = available;
            CoalFrom = pile != null ? "the coal pile" : coalAmount.IsConnected ? "the tender port" : "none";
            var throttle = Mathf.Clamp01(control.Value);
            var pressure = steamPressure.Value;
            var controls = ReadControls(throttle);
            Direction = controls.Direction;

            StokerFlow flow;
            if (firebox != null)
            {
                flow = firebox.Stoke(stoker, new StokerInputs
                {
                    Controls = controls,
                    BoilerPressure = pressure,
                    TenderCoal = available,
                    CoalMoisture = firebox.Model.FeedMoisture,
                }, delta);
            }
            else
            {
                // A stock firebox takes coal through its port, as from CCL's stoker.
                flow = new StokerFlow();
                var space = Mathf.Max(0f, fireboxCoalCapacity.Value - fireboxCoalLevel.Value);
                var offered = Mathf.Min(stoker.RunEngine(delta, throttle, pressure, controls.Direction) * delta, Mathf.Min(available, space));
                fireboxCoalControl.Value = offered;
                flow.Drawn = offered;
                flow.Fed = offered;
                stoker.ReadGauges(controls, pressure, ref flow);
            }

            if (pile != null)
            {
                // Do not leave a consumption request on the engine's relay
                // as well as debiting the actual pile. Multiplayer already
                // replicates the pile's resulting amount and normalized fill.
                coalConsume.Value = 0f;
                if (flow.Drawn > 0f)
                    pile.TryRemoveCoal(flow.Drawn * coalMultiplier);
            }
            else
            {
                coalConsume.Value = flow.Drawn * coalMultiplier * modifier;
            }
            stokingNormalized.Value = stoker.EngineSpeed;
            steamConsumption.Value = flow.SteamUsed;
            if (!steamWired)
            {
                pendingSteam += flow.SteamUsed * delta;
                var vessel = InjectorRig.VesselOf(boiler);
                if (vessel != null && pendingSteam >= SteamLot)
                {
                    vessel.RemoveSteam(Mathf.Min(pendingSteam, vessel.mass));
                    pendingSteam = 0f;
                }
            }
        }

        // The cab's jet valves when the loco has them; otherwise the working
        // setting while the stoker runs, with the master jet cracked while it
        // is shut, as a fireman would leave it.
        private StokerControls ReadControls(float throttle)
        {
            var controls = StokerControls.Working(throttle);
            if (reversePort != null)
                controls.Direction = StokerJetControls.Direction(reversePort.Value);
            if (jetPorts == null)
            {
                if (throttle <= 0f)
                    controls.MasterJet = CrackedMasterJet;
                return controls;
            }

            var valves = StokerJetControls.Valves;
            for (var i = 0; i < valves.Count; i++)
            {
                var value = Mathf.Clamp01(jetPorts[i].Value);
                switch (valves[i].Jet)
                {
                    case null: controls.MasterJet = value; break;
                    case StokerJet.LeftBack: controls.LeftBack = value; break;
                    case StokerJet.RightBack: controls.RightBack = value; break;
                    case StokerJet.LeftFront: controls.LeftFront = value; break;
                    case StokerJet.RightFront: controls.RightFront = value; break;
                    case StokerJet.Fines: controls.Fines = value; break;
                }
            }
            return controls;
        }

        // The coal pile the stoker draws from: the loco's own, or its tender's
        // behind it, as MagicShoveling finds it; none when uncoupled.
        private CoalPileSimController TenderPile()
        {
            if (car == null)
                return null;
            var own = car.SimController != null ? car.SimController.coalPile : null;
            if (own != null)
                return own;
            var tender = car.rearCoupler != null && car.rearCoupler.coupledTo != null ? car.rearCoupler.coupledTo.train : null;
            return tender != null && tender.SimController != null ? tender.SimController.coalPile : null;
        }

        /// <summary>Gives the stoker its jet valves' ports directly, for checks outside the game.</summary>
        internal void AttachJets(Port[] ports) => jetPorts = ports;

        private void Resolve()
        {
            resolved = true;
            if (car != null)
            {
                FireboxRegistry.TryGet(car, out firebox);
                var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
                boiler = flow != null ? flow.OrderedSimComps.OfType<Boiler>().FirstOrDefault() : null;
                if (flow != null)
                {
                    var ports = StokerJetControls.Valves
                        .Select(valve => flow.TryGetPort(valve.PortId, out var port) ? port : null)
                        .ToArray();
                    jetPorts = ports.All(port => port != null) ? ports : null;
                    reversePort = flow.TryGetPort(StokerJetControls.Reverse.PortId, out var lever) ? lever : null;
                }
            }
            Build();
            if (car != null)
            {
                Main.Mod.Logger.Log(
                    $"{car.ID}: realistic stoker '{id}' feeding {(firebox != null ? "the zoned fire" : "a stock firebox's coal port")}: " +
                    $"{stoker.Spec.MaxFeedRate:F2} kg/s at full speed ({maxTransferRate:F1} tender kg/s over the firebox's multiplier of {coalMultiplier:F0}), " +
                    $"steam {(steamWired ? "through the loco's own wiring" : boiler != null ? "from the boiler" : "nowhere: no boiler found")}, " +
                    $"jets {(jetPorts != null ? "worked from the cab's jet valves" : "fixed at the working setting")}");
            }
        }

        private void Build()
        {
            stoker = NewModel();
            RestoreHandling();
        }

        /// <summary>
        /// A stoker like this one, to draw a guest's from the host's reading
        /// (<see cref="Stoker.Show"/>): never ticked, so it feeds no coal, and
        /// apart from the model, so the mirrored table stands.
        /// </summary>
        internal Stoker NewShown()
        {
            if (!resolved && car != null)
                Resolve();
            return firebox != null ? NewModel() : null;
        }

        private Stoker NewModel()
        {
            var parameters = firebox != null
                ? firebox.Model.Parameters
                : new FireboxParameters(Mathf.Max(1f, fireboxCoalCapacity.Value), FallbackBurnTime);
            var habits = firebox != null ? firebox.Character : null;
            var typical = new StokerSpec(parameters, 1f);
            return new Stoker(new StokerSpec(parameters, maxTransferRate / coalMultiplier)
            {
                // This loco's stoker: whether its back corners run short, and
                // which side its screw sends the lumps.
                BackLaneShare = typical.BackLaneShare * (habits != null ? habits.StokerBackLanes : 1f),
                LumpsLeftBias = habits != null ? habits.StokerLumpsLeft : 0f,
                // Jams need the operating lever to clear them.
                MeanCoalBetweenJams = Main.Session.StokerJams && reversePort != null ? typical.MeanCoalBetweenJams : 0f,
                PackingJams = Main.Session.StokerJams && reversePort != null,
                MinWorkingPressure = MinWorkingPressure,
                FullSpeedPressure = Mathf.Max(MinWorkingPressure + 0.1f, fullSpeedPressure),
                EngineSmoothTime = Mathf.Max(0.1f, smoothTime),
            }, parameters);
        }
    }
}
