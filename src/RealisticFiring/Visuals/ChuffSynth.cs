using System;
using System.Collections.Generic;
using System.Linq;
using DV.ModularAudioCar;
using DV.Wheels;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 [DisallowMultipleComponent]
    internal sealed class ChuffSynth : MonoBehaviour
    {
        private const string SantaFe2901 = "A.T.&S.F. 2901-A";

        /// <summary>Whether it is heard in place of the recordings; the game check turns it off to compare them.</summary>
        internal static bool Heard = true;

        internal static float LinesideGain = 1.3f;
        internal static float CabGain = 2.4f;

        /// <summary>For the game check, whose listener stands beside the moving engine: whether to hear as from the cab.</summary>
        internal static bool? ForceInCab;

        private static readonly List<ChuffSynth> All = new List<ChuffSynth>();
        private static AudioClip steady;

        private TrainCar car;
        private ReciprocatingSteamEngine engine;
        private EngineCylinders cylinders;
        private AudioSource source;
        private ExhaustVoice voice;
        private WheelslipController wheelslip;
        // Metres the engine goes a crank turn, learned while its wheels grip: its ground speed in turns a second, which a
        // slip's spin doesn't raise. 0 until learned.
        private float metresPerTurn;
        private float mergeCab = 1f, mergeLineside = 1f;
        private float reach;
        private bool awake;
        private bool told;
        private float onSince = -1f;
        // The loudest block over the working stretch Tell watches: one block between slow beats is silent.
        private double loudest;
        private CrankClock crankClock;
        private volatile Exception failure;

        /// <summary>Whether the synthesizer is heard on <paramref name="livery"/>.</summary>
        internal static bool Voices(string livery) =>
            livery != null && !LeftStock.IsExcluded(livery, null) && (FireboxRegistry.IsSupported(livery) || livery == SantaFe2901);

        /// <summary>The voice for <paramref name="car"/> if it is one of the engines it is heard on; null otherwise.</summary>
        internal static ChuffSynth For(ChuffSpace space, TrainCar car, ReciprocatingSteamEngine engine,
            ChuffClipsSimReader.IndividualChuffAudioSourceConfig config)
        {
            if (car.carLivery == null || !Voices(car.carLivery.id))
                return null;
            var synth = space.GetComponentInChildren<ChuffSynth>(true);
            if (synth == null)
            {
                var host = new GameObject("RF chuff synth");
                host.transform.SetParent(space.transform, false);
                // The source and this first, so the filters the space adds work on the sound.
                var source = host.AddComponent<AudioSource>();
                synth = host.AddComponent<ChuffSynth>();
                synth.source = source;
                var stacks = StackCount(car);
                var spec = engine != null
                    ? Spec(car.carLivery.id, engine.numCylinders, engine.cylinderBore, engine.pistonStroke, stacks)
                    : Spec(car.carLivery.id, 2, 0f, 0f, stacks);
                synth.voice = new ExhaustVoice(spec, new ExhaustTuning(), AudioSettings.outputSampleRate, Seed(car));
                Main.Mod?.Logger.Log($"{car.ID}: chuff synth from its own figures: {Describe(spec)}");
                All.Add(synth);
            }
            space.Carry(synth.source, config);
            synth.source.clip = Steady();
            synth.source.loop = true;
            // Playing all the time, it must never be the voice the audio engine drops when many sounds play at once.
            synth.source.priority = 0;
            synth.car = car;
            synth.engine = engine;
            synth.wheelslip = car.GetComponentInChildren<WheelslipController>(true);
            synth.metresPerTurn = 0f;
            // The reader is set up before the engine's first tick, so its cylinders may not exist yet.
            synth.cylinders = EngineCylinders.Of(engine);
            synth.reach = config.maxDistance;
            synth.crankClock.Reset();
            synth.awake = true;
            synth.source.Play();
            return synth;
        }

        /// <summary>The reader let go of its ports: silent until it is set up again.</summary>
        internal void Sleep()
        {
            awake = false;
            crankClock.Reset();
            voice.Open = 0f;
        }

        // The engine's own exhaust: its prototype's cylinders where its profile has them, else the game's definition's;
        // its steam from the mod's profile.
        internal static ExhaustSpec Spec(string livery, int cylinders, float bore, float stroke, int stacks = 1)
        {
            var saturated = EngineSuperheater.IsExempt(livery);
            var prototype = LocomotiveProfiles.For(livery)?.PrototypeCylinders;
            return ExhaustSpecs.For(new ExhaustFigures
            {
                Cylinders = cylinders,
                Bore = prototype?.Bore ?? bore,
                Stroke = prototype?.Stroke ?? stroke,
                Saturated = saturated,
                FullSuperheat = saturated ? 0f : EngineSuperheater.SpecFor(livery).FullSuperheat,
                WorkingPressure = SafetyValveFit.TryGetFit(livery, out var valve) ? valve.Lift : 0f,
                Stacks = stacks,
            });
        }

        // The engine's stacks: a maker fit's count, else its smoke systems grouped by where they emit (StackLayout).
        internal static int StackCount(TrainCar car)
        {
            if (car == null || car.carLivery == null)
                return 1;
            if (Sim.MakerFitRegistry.TryGetStackCount(car.carLivery.id, out var given))
                return given;
            var points = car.GetComponentsInChildren<DV.Simulation.Controllers.SteamSmokeParticlePortReader>(true)
                .Where(r => r != null && r.smokeParticlesParent != null)
                .SelectMany(r => r.smokeParticlesParent.GetComponentsInChildren<ParticleSystem>(true))
                .Where(s => s != null && s.gameObject.name.IndexOf("RSE", StringComparison.Ordinal) < 0)
                .Select(s => car.transform.InverseTransformPoint(s.transform.TransformPoint(s.shape.position)))
                .Select(v => (v.x, v.y, v.z))
                .ToList();
            return Math.Max(1, RealisticStackEffects.Core.StackLayout.Count(points));
        }

        internal static string Describe(ExhaustSpec spec) =>
            $"{spec.Cylinders} cylinders {spec.Bore:0.000} by {spec.Stroke:0.000} m, nozzle {spec.NozzleDiameter * 100f:0.0} cm, " +
            (spec.Stacks > 1 ? $"{spec.Stacks} chimneys each " : "chimney ") + $"{spec.ChimneyDiameter * 100f:0} cm by {spec.ChimneyLength:0.00} m, " +
            (spec.Superheated ? $"superheated to {spec.SteamTemperature:0} °C" : "saturated");

        private static int Seed(TrainCar car)
        {
            unchecked
            {
                var hash = (int)2166136261;
                foreach (var c in car.ID ?? "")
                    hash = (hash ^ c) * 16777619;
                return hash;
            }
        }

        // A second of a steady 1: what the audio engine scales for distance and pans, for the sound to multiply.
        internal static AudioClip Steady()
        {
            if (steady != null)
                return steady;
            var rate = AudioSettings.outputSampleRate;
            steady = AudioClip.Create("RF chuff steady", rate, 1, rate, false);
            var ones = new float[rate];
            for (var i = 0; i < ones.Length; i++)
                ones[i] = 1f;
            steady.SetData(ones, 0);
            return steady;
        }

        private void Update()
        {
            if (failure != null)
            {
                Faults.Report("the chuff synth", car, failure);
                failure = null;
                awake = false;
            }
            if (!awake || car == null || engine == null)
            {
                voice.Open = 0f;
                return;
            }
            var turns = TurnsFor(engine, Net.IsClient);
            if (float.IsNaN(turns) || float.IsInfinity(turns))
                turns = 0f;
            var crank = engine.crankRotationReadOut != null ? engine.crankRotationReadOut.Value : 0f;
            if (float.IsNaN(crank) || float.IsInfinity(crank))
                crank = 0f;
            voice.Post(new ExhaustDrive
            {
                Crank = crank,
                TurnsPerSecond = turns,
                Cutoff = EngineDrift.Cutoff(engine),
                Chest = Chest(),
                Time = crankClock.Stamp(crank, turns, AudioSettings.dspTime),
            });
            var listener = PlayerManager.ActiveCamera != null ? PlayerManager.ActiveCamera.transform : null;
            var near = listener == null || (listener.position - transform.position).sqrMagnitude < reach * reach;
            voice.Open = near && Heard && Main.Settings != null && Main.Settings.RealisticChuffs ? 1f : 0f;
            voice.InCab = (ForceInCab ?? PlayerManager.Car == car) ? 1f : 0f;
            // The player's "Chuff volume, %", at once.
            var volume = Main.Settings != null ? Mathf.Clamp(Main.Settings.ChuffVolume, 0f, 200f) / 100f : 1f;
            Merge();
            voice.LinesideGain = LinesideGain * volume * mergeLineside;
            voice.CabGain = CabGain * volume * mergeCab;
            if (voice.Open > 0f && source.enabled && source.gameObject.activeInHierarchy && !source.isPlaying)
                source.Play();
            Tell(turns);
        }

        /// <summary>
        /// The crank's speed here, turns a second: on a guest, its own wheels', which a slip on the host alone doesn't spin.
        /// </summary>
        internal static float LocalTurns(ReciprocatingSteamEngine engine)
        {
            var turns = engine != null && engine.crankRpm != null ? engine.crankRpm.Value / 60f : 0f;
            return float.IsNaN(turns) || float.IsInfinity(turns) ? 0f : turns;
        }

        // Crank speed in turns per second. On a multiplayer guest, TractionPortsFeeder.Tick overwrites
        // WHEEL_RPM_EXT_IN (crankRpm) locally every frame, so during a host-only wheelslip it diverges from
        // the host's crankRotationReadOut. chuffFrequencyReadOut carries the host's exact beat rate at 24 Hz
        // with no local writer on a stock guest engine.
        internal static float TurnsFor(ReciprocatingSteamEngine engine, bool isClient)
        {
            if (engine == null)
                return 0f;
            var local = LocalTurns(engine);
            if (!isClient || engine.chuffFrequencyReadOut == null)
                return local;
            var beatsPerCycle = Math.Max(1, engine.numCylinders * 2);
            var magnitude = Mathf.Abs(engine.chuffFrequencyReadOut.Value) / beatsPerCycle;
            if (float.IsNaN(magnitude) || float.IsInfinity(magnitude))
                return local;
            var sign = local != 0f
                ? (local < 0f ? -1f : 1f)
                : (engine.reverserControl != null && engine.reverserControl.Value < 0f ? -1f : 1f);
            return sign * magnitude;
        }

        // The pressure on the pistons, bar absolute. The mod's cylinders work it out on the stock engine each tick: on the
        // host in CylinderExhaustPatch, on a multiplayer guest, whose engine doesn't tick, from the host's ports
        // (EngineCylinders.FollowHost). Modded engine subclasses with their own Tick (such as RearrangedS060's
        // S060EngineSlot) never run the stock Tick: there, and on a guest before its first step, the engine's
        // steamChestPressureReadOut port, with the cylinder-cock and crack leak deductions on guests.
        private float Chest() => ChestFor(engine, cylinders, Net.IsClient);

        internal static float ChestFor(ReciprocatingSteamEngine engine, EngineCylinders cylinders, bool isClient)
        {
            if (engine == null)
                return 1f;
            if (cylinders != null && engine.GetType() == typeof(ReciprocatingSteamEngine)
                && (!isClient || cylinders.FollowsHost && EngineCylinders.Works(engine)))
                return cylinders.Chest;
            var pressure = engine.steamChestPressureReadOut != null ? engine.steamChestPressureReadOut.Value : 1f;
            if (!isClient)
                return Mathf.Max(1f, pressure);
            var cocks = engine.cylinderCockControl != null ? engine.cylinderCockControl.Value : 0f;
            var cracked = engine.isCylinderCrackedReadOut != null && engine.isCylinderCrackedReadOut.Value > 0f;
            return ExhaustVoice.EffectiveChest(pressure, cocks, cracked);
        }

        // The merged sound at speed, eased down by the engine's ground speed (ExhaustVoice.MergedGain), over half a second.
        // The crank's turns and the wheels' grip are both this player's own: the host's crank, spinning in a slip that a
        // guest's wheels don't have, would teach it too few metres a turn and quiet the slip.
        private void Merge()
        {
            var speed = Mathf.Abs(car.GetForwardSpeed());
            var turns = LocalTurns(engine);
            var gripping = wheelslip == null || wheelslip.wheelslip < 0.05f;
            metresPerTurn = LearnMetresPerTurn(metresPerTurn, speed, turns, gripping);
            var beats = GroundBeats(metresPerTurn, speed, turns);
            var ease = 1f - Mathf.Exp(-Time.deltaTime / 0.5f);
            mergeCab += ((float)ExhaustVoice.MergedGain(beats, true) - mergeCab) * ease;
            mergeLineside += ((float)ExhaustVoice.MergedGain(beats, false) - mergeLineside) * ease;
        }

        /// <summary>Metres the engine goes a crank turn, learned a step further at this speed and crank.</summary>
        internal static float LearnMetresPerTurn(float known, float speed, float turns, bool gripping)
        {
            var spin = Mathf.Abs(turns);
            if (!gripping || spin <= 0.5f || speed <= 0.5f)
                return known;
            return known > 0f ? Mathf.Lerp(known, speed / spin, 0.05f) : speed / spin;
        }

        /// <summary>The beats a second the engine's ground speed makes; its crank's until the metres a turn are learned.</summary>
        internal static float GroundBeats(float metresPerTurn, float speed, float turns) =>
            (metresPerTurn > 0f ? speed / metresPerTurn : Mathf.Abs(turns)) / 0.25f;

        // Once a session for each engine the player works under steam: whether its voice is heard, for a report's log.
        private void Tell(float turns)
        {
            var working = PlayerManager.Car == car && Mathf.Abs(turns) * 4f > 0.5f && Chest() > 2f;
            if (!working || told)
            {
                onSince = working ? onSince : -1f;
                loudest = 0.0;
                return;
            }
            if (onSince < 0f)
                onSince = Time.time;
            loudest = Math.Max(loudest, voice.LastLevel);
            if (Time.time - onSince < 3f)
                return;
            told = true;
            var listener = PlayerManager.ActiveCamera != null ? PlayerManager.ActiveCamera.transform.position : transform.position;
            var quiet = !source.isPlaying || source.isVirtual || loudest < 1e-4;
            var line = $"{car.ID}: chuff synth at {Mathf.Abs(turns) * 4f:0.0} beats a second, chest {Chest() - 1f:0.0} bar: " +
                       $"{(source.isPlaying ? "playing" : "NOT playing")}{(source.isVirtual ? ", virtual (dropped by the audio engine)" : "")}, " +
                       $"open {voice.Open:0}, loudest {loudest:0.000} over 3 s before distance, lift {voice.Lift:0.0}, {Vector3.Distance(listener, transform.position):0} m from the listener, " +
                       $"volume {source.volume:0.00}, mixer {(source.outputAudioMixerGroup != null ? source.outputAudioMixerGroup.name : "none")}";
            if (quiet)
                Main.Mod.Logger.Warning(line);
            else
                Main.Mod.Logger.Log(line);
        }

        private void OnAudioFilterRead(float[] data, int channels)
        {
            if (voice == null)
                return;
            try
            {
                voice.Fill(data, channels, AudioSettings.dspTime);
            }
            catch (Exception e)
            {
                failure = e;
                Array.Clear(data, 0, data.Length);
            }
        }

        private void OnDestroy() => All.Remove(this);
    }
}
