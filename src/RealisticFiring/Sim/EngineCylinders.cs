using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LocoSim.Implementations;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
 internal sealed class EngineCylinders
    {
        private static readonly ConditionalWeakTable<ReciprocatingSteamEngine, EngineCylinders> Engines =
            new ConditionalWeakTable<ReciprocatingSteamEngine, EngineCylinders>();

        /// <summary>How the cylinders are built: one long-lap valve gear for every engine, sized by its bore.</summary>
        public static readonly CylinderSpec Spec = new CylinderSpec();

        private static readonly object StockSteamMark = new object();
        private static readonly ConditionalWeakTable<ReciprocatingSteamEngine, object> StockSteamEngines =
            new ConditionalWeakTable<ReciprocatingSteamEngine, object>();

        internal static bool UsesStockSteam(string livery) =>
            (LocomotiveProfiles.TryGet(livery, out var profile) && profile.TakesStockSteam)
            || MakerFitRegistry.UsesStockSteamPerStroke(livery);

        /// <summary>Marks <paramref name="car"/>'s engines to take the stock engine's steam, if its livery's boiler was balanced for it.</summary>
        public static void MarkStockSteam(TrainCar car, SimulationFlow flow)
        {
            var livery = car != null ? car.carLivery : null;
            if (flow == null || livery == null || !UsesStockSteam(livery.id))
                return;
            foreach (var engine in flow.OrderedSimComps.OfType<ReciprocatingSteamEngine>())
                StockSteamEngines.GetValue(engine, _ => StockSteamMark);
        }

        /// <summary>Whether <paramref name="engine"/> takes the stock engine's steam a stroke.</summary>
        public static bool TakesStockSteam(ReciprocatingSteamEngine engine) =>
            engine != null && StockSteamEngines.TryGetValue(engine, out _);

        private readonly ReciprocatingSteamEngine engine;
        private SteamCylinders model;
        private float bore, stroke, maxFlow;

        private EngineCylinders(ReciprocatingSteamEngine engine)
        {
            this.engine = engine;
            Build();
        }

        public static bool Enabled => Main.EffectiveRealisticCylinders;

        /// <summary>Whether the model works <paramref name="engine"/>: the setting is on and its loco is not left stock.</summary>
        public static bool Works(ReciprocatingSteamEngine engine) => Enabled && engine != null && !LeftStock.Kept(engine);

 public SteamCylinders Model
        {
            get
            {
                if (engine.cylinderBore != bore || engine.pistonStroke != stroke || engine.throttleMaxFlow != maxFlow)
                {
                    var before = model;
                    Build();
                    model.WallCondensation = before.WallCondensation;
                    Main.Mod?.Logger.Log($"{engine.id}: cylinders now {bore * 1000f:F0} mm by {stroke * 1000f:F0} mm, throttle {maxFlow:F2} kg/s");
                }
                return model;
            }
        }

        private void Build()
        {
            bore = engine.cylinderBore;
            stroke = engine.pistonStroke;
            maxFlow = engine.throttleMaxFlow;
            model = new SteamCylinders(Spec, bore, stroke, maxFlow);
        }

        /// <summary>This tick's indicator diagram at the pressure acting on the pistons.</summary>
        public CylinderCycle Cycle { get; internal set; }

        /// <summary>The pressure acting on the pistons this tick, after the cocks' and a crack's leaks, bar absolute.</summary>
        public float Chest { get; internal set; }

        /// <summary>Steam admitted a stroke this tick, in kg.</summary>
        public float Admitted { get; internal set; }

        /// <summary>Of that, steam the cylinder walls condensed, in kg.</summary>
        public float Condensed { get; internal set; }

        /// <summary>Whether these have been worked out from the host's ports, on a multiplayer guest (<see cref="FollowHost"/>).</summary>
        public bool FollowsHost { get; private set; }

        /// <summary>
        /// The steam's temperature at the cylinders, °C: the chest's on a
        /// <paramref name="path"/> that has steam in it, else the superheater's, else the boiler's.
        /// </summary>
        internal float SteamTemperature(EngineSteamPath path) =>
            path != null ? (float)path.Model.ChestTemperature
            : EngineSuperheater.TryGet(engine, out var superheater) ? superheater.SteamTemperature(engine.intakePressure.Value)
            : engine.intakeTemperature.Value;

        /// <summary>
        /// On a multiplayer guest, whose engine doesn't tick: this tick's admission and diagram from the ports the host
        /// sends, as <c>CylinderAdmissionPatch</c> and <c>CylinderExhaustPatch</c> work them out there. For the guest's
        /// own chuffs, overlay, and plume: it writes no port and none of the engine's own fields.
        /// </summary>
        internal void FollowHost()
        {
            var cutoff = EngineDrift.Cutoff(engine);
            var turns = Mathf.Abs(Visuals.ChuffSynth.TurnsFor(engine, isClient: true));
            var chest = Mathf.Max(1f, engine.steamChestPressureReadOut.Value);
            var intake = engine.intakePressure.Value;
            var stored = EngineSteamPath.TryGet(engine, out var path) && path.Active;
            var temperature = SteamTemperature(stored && path.Model.State.ChestMass > 0 ? path : null);
            var exhaust = engine.exhaustFlowReadOut.Value;
            // A port that is no number leaves the last tick's.
            if (!Finite(cutoff) || !Finite(turns) || !Finite(chest) || !Finite(intake) || !Finite(temperature) || !Finite(exhaust))
                return;
            var model = Model;
            model.Set(cutoff, exhaust, intake, temperature);
            var pressure = chest;
            if (cutoff != 0f && turns != 0f)
            {
                var admission = model.Admit(chest, ChestMassAt(chest), engine.steamChestVolume, CylinderVolume(engine), turns, SteamVolume, SteamPressure);
                pressure = admission.Pressure;
                Admitted = admission.Mass;
                Condensed = admission.Condensed;
            }
            Chest = ExhaustVoice.EffectiveChest(pressure, engine.cylinderCockControl.Value, engine.isCylinderCrackedReadOut.Value > 0f);
            Cycle = model.Cycle(Chest);
            FollowsHost = true;
        }

        // The steam a chest at this pressure holds, kg, in the game's chest and the steam path's alike (its admission
        // mass is the same chest's). The path's own mass comes four times a second, at whatever moment between strokes,
        // and only near a player: 2.5 to 3.5 % off on the pistons, against under 1 % for this (adapter check, 2026-12-02).
        // At the atmosphere it may be all but empty: the game reads one bar of any less, and drifting draws it down.
        private float ChestMassAt(float pressure) => pressure > 1f ? engine.steamChestVolume / SteamVolume(pressure) : 0f;

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static readonly AccessTools.FieldRef<ReciprocatingSteamEngine, float> CylinderVolume =
            AccessTools.FieldRefAccess<ReciprocatingSteamEngine, float>("cylinderVolume");

        public static EngineCylinders Of(ReciprocatingSteamEngine engine) =>
            Engines.GetValue(engine, e => new EngineCylinders(e));

        public static bool TryGet(ReciprocatingSteamEngine engine, out EngineCylinders cylinders) =>
            Engines.TryGetValue(engine, out cylinders);

        /// <summary>The engine of <paramref name="car"/> and its cylinders, once the model has worked them.</summary>
        public static bool TryGet(TrainCar car, out ReciprocatingSteamEngine engine, out EngineCylinders cylinders)
        {
            cylinders = null;
            var flow = car != null && car.SimController != null ? car.SimController.SimulationFlow : null;
            engine = flow != null ? flow.OrderedSimComps.OfType<ReciprocatingSteamEngine>().FirstOrDefault() : null;
            return Works(engine) && TryGet(engine, out cylinders);
        }

        // The game's steam table, as its steam chest uses it: L/kg from absolute bar, and back.
        internal static float SteamVolume(float pressure) => SteamTables.SteamSpecificVolume(pressure);
        internal static float SteamPressure(float volume) => SteamTables.SteamSpecificVolumeToPressure(volume);
    }
}
