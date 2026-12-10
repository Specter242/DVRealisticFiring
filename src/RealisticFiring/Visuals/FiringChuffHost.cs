using System;
using LocoSim.Implementations;
using RealisticChuffs;
using RealisticChuffs.Core;
using RealisticFiring.Core;
using RealisticFiring.Patches;
using RealisticFiring.Sim;
using RealisticStackEffects;

namespace RealisticFiring.Visuals
{
 internal sealed class FiringChuffHost : IChuffHost
    {
        private const string SantaFe2901 = "A.T.&S.F. 2901-A";

        public static void Install()
        {
            ChuffHost.Mod = Main.Mod;
            ChuffHost.Current = new FiringChuffHost();
        }

        public bool On => Main.Settings != null && Main.Settings.RealisticChuffs;
        public float VolumePercent => Main.Settings != null ? Main.Settings.ChuffVolume : 100f;
        public bool Follows(TrainCar car) => Net.Follows(car);

        // Every engine whose cylinders the mod works.
        public bool Takes(TrainCar car, ReciprocatingSteamEngine engine) => EngineCylinders.Works(engine);

        public bool Voices(string livery) =>
            livery != null && !LeftStock.IsExcluded(livery, null) && (FireboxRegistry.IsSupported(livery) || livery == SantaFe2901);

        // The prototype's cylinders where the profile has them; the steam and working pressure of the mod's profile.
        public ChuffEngine Figures(string livery)
        {
            var saturated = EngineSuperheater.IsExempt(livery);
            var prototype = LocomotiveProfiles.For(livery)?.PrototypeCylinders;
            return new ChuffEngine
            {
                PrototypeBore = prototype?.Bore ?? 0f,
                PrototypeStroke = prototype?.Stroke ?? 0f,
                Saturated = saturated,
                FullSuperheat = saturated ? 0f : EngineSuperheater.SpecFor(livery).FullSuperheat,
                WorkingPressure = SafetyValveFit.TryGetFit(livery, out var valve) ? valve.Lift : 0f,
            };
        }

        public int GivenStacks(string livery) => MakerFitRegistry.TryGetStackCount(livery, out var given) ? given : 0;

        public float Chest(TrainCar car, ReciprocatingSteamEngine engine) => ChestFor(engine, EngineCylinders.Of(engine), Net.Follows(car));

        // The pressure on the pistons, bar absolute. The mod's cylinders work it out on the stock engine each tick: on the
        // host in CylinderExhaustPatch, on a multiplayer guest, whose engine doesn't tick, from the host's ports
        // (EngineCylinders.FollowHost). Modded engine subclasses with their own Tick (such as RearrangedS060's
        // S060EngineSlot) never run the stock Tick: there, and on a guest before its first step, the engine's
        // steamChestPressureReadOut port, with the cylinder-cock and crack leak deductions on guests (ChuffSynth.PortChest).
        internal static float ChestFor(ReciprocatingSteamEngine engine, EngineCylinders cylinders, bool isClient)
        {
            if (engine == null)
                return 1f;
            if (cylinders != null && engine.GetType() == typeof(ReciprocatingSteamEngine)
                && (!isClient || cylinders.FollowsHost && EngineCylinders.Works(engine)))
                return cylinders.BeatChest;
            return ChuffSynth.PortChest(engine, isClient);
        }

        public float Leak(ReciprocatingSteamEngine engine) => Leaking(engine, out var cylinders) ? cylinders.Leaks.Leak : 0f;

        public float Blow(ReciprocatingSteamEngine engine) => Leaking(engine, out var cylinders) ? cylinders.SteadyBlow : 0f;

        // Whether the mod's cylinders have worked this engine's tick out (the host's, or from its ports on a guest):
        // then the leaks after cut-off and the steady blow are theirs.
        private static bool Leaking(ReciprocatingSteamEngine engine, out EngineCylinders cylinders)
        {
            cylinders = EngineCylinders.Of(engine);
            return engine != null && cylinders != null && engine.GetType() == typeof(ReciprocatingSteamEngine)
                   && EngineCylinders.Works(engine) && (!Net.Follows(SimCars.Of(engine)) || cylinders.FollowsHost);
        }

        public float Cutoff(ReciprocatingSteamEngine engine) => EngineDrift.Cutoff(engine);

        // The panting of a drifting engine: as hard as its cylinders pump (the drifting drag's mean pressure).
        public float Breath(TrainCar car, ReciprocatingSteamEngine engine)
        {
            var state = EngineDrift.Read(car, engine);
            if (!state.Drifting)
                return 0f;
            var mep = Drifting.Mep(state, EngineDrift.Cutoff(engine), Drifting.PistonSpeed(engine.pistonStroke, engine.crankRpm.Value / 60f));
            return ChuffVoice.Breath(mep, state.SniftingOpen);
        }

        public float WindSpeed => PlumeWeather.Wind.magnitude;
        public float Humidity => PlumeWeather.Air.Humidity;

        public void Fault(string place, TrainCar car, Exception e) => Faults.Report(place, car, e);

        public void SetUp(TrainCar car, string what, Func<string> step) => SetupGuard.Logged(car, what, step);
    }
}
