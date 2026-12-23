using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using RealisticChuffs;
using RealisticChuffs.Core;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The chuff synthesizer on each engine from its own figures (ChuffSynth,
    /// ExhaustSpecs): which engines it is heard on, and the exhaust it builds
    /// for each from the game's engine definition and the mod's profile.
    /// </summary>
    internal static class ChuffSynthEngineChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            // The chuffs' code is shared with Realistic Chuffs; this mod hosts it as on load.
            FiringChuffHost.Install();
            CheckSharedTable(check);

            check(ChuffSynth.Voices("LocoS282A") && ChuffSynth.Voices("LocoS060"),
                "the chuff synthesizer is heard on the S282 and the S060");
            check(ChuffSynth.Voices("Jk3A") && ChuffSynth.Voices("FEF-3") && ChuffSynth.Voices("S484-840A")
                  && ChuffSynth.Voices("S464-730") && ChuffSynth.Voices("em_lms_8f_loc_grey") && ChuffSynth.Voices("A.T.&S.F. 2901-A"),
                "and on every other engine the mod fires, coal and the oil-fired 2901");
            check(!ChuffSynth.Voices("S484-841A") && !ChuffSynth.Voices("S040F") && !ChuffSynth.Voices("LocoDE2")
                  && !ChuffSynth.Voices("GWI40xx") && !ChuffSynth.Voices(null),
                "but never the GS-4 or C-16 (not the mod's), a diesel, or an engine the mod doesn't fire");

            var s282 = ChuffSynth.Spec("LocoS282A", 2, 0.61f, 0.711f);
            check(s282.Bore == 0.66f && s282.Stroke == 0.762f && s282.Cylinders == 2 && s282.Clearance == 0.09f
                  && Math.Abs(s282.NozzleDiameter - 0.15f) < 1e-4f && Math.Abs(s282.ChimneyDiameter - 0.48f) < 1e-4f
                  && Math.Abs(s282.ChimneyLength - 1.6f) < 1e-4f && s282.Superheated
                  && s282.SteamTemperature > 327f && s282.SteamTemperature < 335f,
                $"the S282's exhaust is the one the owner passed: {ChuffSynth.Describe(s282)}");

            var s060 = ChuffSynth.Spec("LocoS060", 2, 0.42f, 0.61f);
            check(s060.Bore == 0.419f && s060.Stroke == 0.610f && !s060.Superheated
                  && Math.Abs(s060.NozzleDiameter - 0.15f * 0.419f / 0.66f) < 1e-4f
                  && s060.ChimneyDiameter < 0.32f && s060.ChimneyLength < 1.05f,
                $"the S060's is its own, saturated, its nozzle the S282's share of its piston: {ChuffSynth.Describe(s060)}");

            // Multiplayer guests skip ReciprocatingSteamEngine.Tick, so EngineCylinders.Chest stays at 0;
            // ChuffSynth must read the host-replicated steamChestPressureReadOut port (with cock/crack leaks) instead.
            var engine = (ReciprocatingSteamEngine)new ReciprocatingSteamEngineDefinition
            {
                ID = "steamEngine", numCylinders = 2, cylinderBore = 0.61f, pistonStroke = 0.711f,
                minCutoff = 0.05f, maxCutoff = 0.9f, steamChestVolume = 1000f, throttleMaxFlow = 6f,
            }.InstantiateImplementation();
            var convertible = (RearrangedS282.CompoundMainEngine)System.Runtime.Serialization.FormatterServices
                .GetUninitializedObject(typeof(RearrangedS282.CompoundMainEngine));
            var drive = ChuffSynth.TurbineField(convertible);
            var piston = drive != null && drive.GetValue(convertible) == null;
            convertible.Turbine = new object();
            var turbine = drive?.GetValue(convertible) != null;
            convertible.Turbine = null;
            check(piston && turbine && drive.GetValue(convertible) == null && ChuffSynth.TurbineField(engine) == null,
                "S282 piston voice follows a live S2 conversion and reversal without muting stock cranks");
            var triple = ChuffSynth.Spec("LocoS282A", 3, 0.5f, 0.711f);
            check(triple.Cylinders == 3 && triple.Bore == 0.5f && triple.Stroke == 0.711f,
                "a converted S282 voice gets six beats per turn at its maker’s bore and stroke");

            var cocks = new Port("cocks", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 0f);
            var rpm = new Port("traction", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.RPM, "WHEEL_RPM_EXT_IN"), 120f);
            var reverser = new Port("reverser", new PortDefinition(PortType.EXTERNAL_IN, PortValueType.CONTROL, "EXT_IN"), 0.5f);
            engine.GetAllPortReferences().Single(r => r.id == "steamEngine.CYLINDER_COCK_CONTROL").SetPortReference(cocks);
            engine.GetAllPortReferences().Single(r => r.id == "steamEngine.CRANK_RPM").SetPortReference(rpm);
            engine.GetAllPortReferences().Single(r => r.id == "steamEngine.REVERSER_CONTROL").SetPortReference(reverser);
            var cylinders = EngineCylinders.Of(engine);
            engine.steamChestPressureReadOut.Value = 12f;

            var hostUninit = FiringChuffHost.ChestFor(engine, cylinders, isClient: false);
            var guestClosed = FiringChuffHost.ChestFor(engine, cylinders, isClient: true);
            cocks.ExternalValueUpdate(1f);
            var guestCocksOpen = FiringChuffHost.ChestFor(engine, cylinders, isClient: true);
            engine.isCylinderCrackedReadOut.Value = 1f;
            var guestCracked = FiringChuffHost.ChestFor(engine, cylinders, isClient: true);
            cylinders.Chest = 2.1f;
            cylinders.BeatChest = 9.5f;
            var hostTicked = FiringChuffHost.ChestFor(engine, cylinders, isClient: false);

            check(hostUninit == 0f && Math.Abs(hostTicked - 9.5f) < 1e-4f,
                $"host chuff synth reads EngineCylinders.BeatChest, not the working Chest ({hostTicked:F1} bar; #175)");
            check(Math.Abs(guestClosed - 12f) < 1e-4f && Math.Abs(guestCocksOpen - 10.9f) < 1e-3f && Math.Abs(guestCracked - 5.4f) < 1e-3f,
                $"guest chuff synth reads replicated steam chest pressure with cock/crack leaks ({guestClosed:F1} -> {guestCocksOpen:F1} -> {guestCracked:F1} bar)");
            check(FiringChuffHost.ChestFor(null, null, isClient: true) == 1f && FiringChuffHost.ChestFor(engine, null, isClient: false) == 12f,
                "chuff synth chest lookup tolerates null engine or cylinders");

            // Host-only wheelslip: guest local crankRpm stays at 120 rpm (2 turns/s) while host chuffFrequencyReadOut is 16 beats/s (4 turns/s).
            engine.chuffFrequencyReadOut.Value = 16f;
            var hostTurns = ChuffSynth.TurnsFor(engine, isClient: false);
            var guestSlipTurns = ChuffSynth.TurnsFor(engine, isClient: true);
            rpm.ExternalValueUpdate(0f);
            reverser.ExternalValueUpdate(-0.5f);
            var guestReverseSlip = ChuffSynth.TurnsFor(engine, isClient: true);
            check(Math.Abs(hostTurns - 2f) < 1e-4f && Math.Abs(guestSlipTurns - 4f) < 1e-4f && Math.Abs(guestReverseSlip - (-4f)) < 1e-4f,
                $"guest chuff synth reads host chuffFrequencyReadOut during wheelslip ({guestSlipTurns:F1} fwd, {guestReverseSlip:F1} rev vs local {hostTurns:F1})");

            CheckHostOnlySlip(check, engine, rpm);
            CheckGuestCylinders(check);

            // Attached mirrored EngineSteamPath must NOT overwrite a guest's replicated steamChestPressureReadOut.
            var savedClient = Net.ClientCheck;
            var savedSettings = Main.Settings;
            try
            {
                Main.Settings = new Settings();
                Net.ClientCheck = () => true;
                EngineSteamPath.TryFit("LocoS282A", 300f, 6f, out var pathSpec);
                var path = EngineSteamPath.Attach(engine, pathSpec);
                var snap = new SteamPathSnapshot
                {
                    Active = true, PipeVolume = pathSpec.PipeVolume, ChestVolume = pathSpec.ChestVolume,
                    Layout = (int)pathSpec.Regulator + 1, AdmissionPressure = 4f,
                };
                engine.steamChestPressureReadOut.Value = 12f;
                path.Apply(snap);
                var afterApply = engine.steamChestPressureReadOut.Value;
                EngineSteamPath.BeginTick(engine, 0.02f);
                var afterTick = engine.steamChestPressureReadOut.Value;
                check(Math.Abs(afterApply - 12f) < 1e-4f && Math.Abs(afterTick - 12f) < 1e-4f,
                    $"mirrored EngineSteamPath leaves guest steamChestPressureReadOut intact ({afterApply:F1}, {afterTick:F1} bar)");
            }
            finally
            {
                Net.ClientCheck = savedClient;
                Main.Settings = savedSettings;
            }
        }

        // Realistic Chuffs voices the engines this mod does, with the same figures (ChuffEngines): its table against this
        // mod's profiles, with no maker fits loaded (those are this mod's alone).
        private static void CheckSharedTable(Action<bool, string> check)
        {
            var host = new FiringChuffHost();
            var liveries = FireboxRegistry.SupportedLiveries.Concat(LocomotiveProfiles.ListedLiveries).Concat(ChuffEngines.Liveries)
                .Concat(new[] { "S040F", "S484-841A", "LocoDE2", "LocoDH4" }).Distinct().OrderBy(l => l, StringComparer.Ordinal).ToList();
            var differ = liveries.Where(l => host.Voices(l) != ChuffEngines.Voices(l)).ToList();
            check(differ.Count == 0 && ChuffEngines.Liveries.Count > 10,
                $"Realistic Chuffs voices the engines this mod voices, {ChuffEngines.Liveries.Count} liveries" +
                (differ.Count > 0 ? $"; they differ on {string.Join(", ", differ)}" : ""));
            var figures = ChuffEngines.Liveries.Where(l =>
            {
                ChuffEngines.TryGet(l, out var theirs);
                var mine = host.Figures(l);
                return !mine.Equals(theirs) || !SameSpec(ChuffSynth.Spec(l, 2, 0.5f, 0.7f), ExhaustSpecs.For(theirs.Figures(2, 0.5f, 0.7f, 1)));
            }).ToList();
            check(figures.Count == 0,
                "and with this mod's figures for each: the prototype's cylinders, its superheat, and its safety valves' lift" +
                (figures.Count > 0 ? $"; they differ on {string.Join(", ", figures)}" : ""));
            check(!ChuffEngines.Voices("S484-841A") && !ChuffEngines.Voices("S040F") && !ChuffEngines.Voices("LocoS282A", "S484-841A"),
                "the shared table lists neither the GS-4 nor the C-16 (Realistic Chuffs gives them the game's own figures)");
        }

        private static bool SameSpec(ExhaustSpec a, ExhaustSpec b) =>
            ChuffSynth.Describe(a) == ChuffSynth.Describe(b) && a.Bore == b.Bore && a.Stroke == b.Stroke
            && a.SteamTemperature == b.SteamTemperature && a.Superheated == b.Superheated && a.NozzleDiameter == b.NozzleDiameter;

        // A slip on the host alone: its crank spins 5 turns a second, the guest's wheels roll at 2.
        private static void CheckHostOnlySlip(Action<bool, string> check, ReciprocatingSteamEngine engine, Port rpm)
        {
            const float perTurn = 4.5f;
            rpm.ExternalValueUpdate(120f);
            engine.chuffFrequencyReadOut.Value = 20f;
            var host = ChuffSynth.TurnsFor(engine, isClient: true);
            var local = ChuffSynth.LocalTurns(engine);
            var speed = local * perTurn;
            float known = ChuffSynth.LearnMetresPerTurn(0f, speed, local, gripping: true), learned = known;
            for (var i = 0; i < 600; i++)
                known = ChuffSynth.LearnMetresPerTurn(known, speed, ChuffSynth.LocalTurns(engine), gripping: true);
            var beats = ChuffSynth.GroundBeats(known, speed, local);
            double Gain(double at) => ExhaustVoice.MergedGain(at, false);
            // What the host's crank would have taught it.
            var spoiled = ChuffSynth.GroundBeats(speed / host, speed, host);
            var merge = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(ChuffSynth), "Merge")).Select(i => (i.operand as MethodInfo)?.Name).ToList();
            check(Math.Abs(host - 5f) < 1e-4f && Math.Abs(local - 2f) < 1e-4f && Math.Abs(learned - perTurn) < 1e-4f && Math.Abs(known - perTurn) < 1e-3f
                  && Math.Abs(beats - 8f) < 1e-2f && Gain(beats) > Gain(spoiled) + 0.1 && merge.Contains("LocalTurns") && !merge.Contains("TurnsFor"),
                $"a slip on the host alone leaves a guest's metres a turn as its own wheels have them ({known:F2}) and the slip as loud as its ground speed makes it ({Gain(beats):F2}, not {Gain(spoiled):F2})");
            rpm.ExternalValueUpdate(float.NaN);
            check(ChuffSynth.LocalTurns(engine) == 0f && ChuffSynth.LocalTurns(null) == 0f, "a crank speed that is no number is none");
            rpm.ExternalValueUpdate(0f);
        }

        private sealed class Bench
        {
            public ReciprocatingSteamEngine Engine;
            public Port Rpm, Cocks, Throttle, Reverser, Pressure, Temperature;

            public Bench(bool path, bool superheated)
            {
                var def = new ReciprocatingSteamEngineDefinition
                {
                    ID = "steamEngine", numCylinders = 2, cylinderBore = 0.61f, pistonStroke = 0.711f,
                    minCutoff = 0.05f, maxCutoff = 0.9f, steamChestVolume = 1000f, throttleMaxFlow = 6f,
                };
                Engine = (ReciprocatingSteamEngine)def.InstantiateImplementation();
                Engine.SetGameParams(new SimGameParams(false, false, false, 1f, 1f));
                Port Wire(PortReferenceDefinition reference, PortValueType type, float value)
                {
                    var port = new Port(reference.ID.ToLowerInvariant(), new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value);
                    Engine.GetAllPortReferences().Single(r => r.id == $"{def.ID}.{reference.ID}").SetPortReference(port);
                    return port;
                }
                Throttle = Wire(def.throttleControl, PortValueType.CONTROL, 1f);
                Reverser = Wire(def.reverserControl, PortValueType.CONTROL, 0.5f);
                Cocks = Wire(def.cylinderCockControl, PortValueType.CONTROL, 0f);
                Pressure = Wire(def.intakePressure, PortValueType.PRESSURE, 14f);
                Temperature = Wire(def.intakeTemperature, PortValueType.TEMPERATURE, superheated ? 350f : 195f);
                Wire(def.intakeQuality, PortValueType.GENERIC, 1f);
                Rpm = Wire(def.crankRpm, PortValueType.RPM, 120f);
                Wire(def.lubricationNormalized, PortValueType.OIL, 1f);
                if (path)
                {
                    EngineSteamPath.TryFit("LocoS282A", 1000f, 6f, out var spec);
                    EngineSteamPath.Attach(Engine, spec);
                }
            }

            public void Follow(Bench host)
            {
                // Only what the host sends, 24 times a second; this engine's own wheels don't slip with it.
                foreach (var (mine, theirs) in Engine.GetAllPorts().Zip(host.Engine.GetAllPorts(), (a, b) => (a, b)))
                    mine.Value = theirs.Value;
                foreach (var (mine, theirs) in new[] { (Cocks, host.Cocks), (Throttle, host.Throttle), (Reverser, host.Reverser), (Pressure, host.Pressure), (Temperature, host.Temperature) })
                    mine.Value = theirs.Value;
            }

            public float[] Ports => Engine.GetAllPorts().Select(p => p.Value).ToArray();
        }

        // A guest's cylinders against the host's, over the same ports: the pressure on the pistons, the diagram, and the steam.
        private static void CheckGuestCylinders(Action<bool, string> check)
        {
            var savedClient = Net.ClientCheck;
            var savedSettings = Main.Settings;
            var harmony = new Harmony("RealisticFiring.AdapterCheck.GuestCylinders");
            try
            {
                Main.Settings = new Settings();
                foreach (var patch in new[] { typeof(Patches.CylinderAdmissionPatch), typeof(Patches.CylinderMeanTorquePatch), typeof(Patches.CylinderPistonForcePatch),
                    typeof(Patches.CylinderExhaustPatch), typeof(Patches.CylinderCockLeakPatch), typeof(Patches.CylinderLeakSteamPatch),
                    typeof(Patches.SuperheaterTickPatch), typeof(Patches.SteamPathChestPatch), typeof(GuestTickSkip) })
                    harmony.CreateClassProcessor(patch).Patch();
                var fields = new[] { "steamMassPerChuff", "admissionPressure", "cutoff", "crankRotation" }.Select(n => AccessTools.Field(typeof(ReciprocatingSteamEngine), n)).ToList();
                foreach (var path in new[] { false, true })
                foreach (var superheated in new[] { false, true })
                {
                    var host = new Bench(path, superheated);
                    var guest = new Bench(path, superheated);
                    double chest = 0, mean = 0, admitted = 0, wet = 0, usual = 0, usualMean = 0, upstream = 0, leak = 0, blown = 0;
                    var same = true;
                    var noFlat = true;
                    var leaked = false;
                    var kept = true;
                    var samples = 0;
                    for (var i = 0; i < 1500; i++)
                    {
                        // Opened up, notched, worked hard, the cocks opened, and slipping at the end.
                        host.Throttle.Value = i < 300 ? 0.4f : 1f;
                        host.Reverser.Value = i < 600 ? 1f : 0.4f;
                        host.Cocks.Value = i >= 900 && i < 1200 ? 1f : 0f;
                        // Worn rings and valves from the middle on, mirrored to the guest as the host sends them.
                        EngineBlow.Of(host.Engine).Model.Restore(i >= 750 ? 0.8f : 0f);
                        EngineBlow.Of(guest.Engine).Mirror(EngineBlow.Of(host.Engine).Effective);
                        host.Rpm.Value = i < 1200 ? 60f + i * 0.15f : 300f;
                        guest.Rpm.Value = 60f + Math.Min(i, 1200) * 0.15f;
                        Net.ClientCheck = () => false;
                        host.Engine.Tick(0.02f);
                        Net.ClientCheck = () => true;
                        guest.Follow(host);
                        if (path && i % 12 == 0 && EngineSteamPath.TryGet(host.Engine, out var theirs) && EngineSteamPath.TryGet(guest.Engine, out var mine))
                            mine.Apply(theirs.Snapshot());
                        var ports = guest.Ports;
                        var own = fields.Select(f => (float)f.GetValue(guest.Engine)).ToArray();
                        guest.Engine.Tick(0.02f);
                        kept &= ports.SequenceEqual(guest.Ports) && own.SequenceEqual(fields.Select(f => (float)f.GetValue(guest.Engine)));
                        if (i < 100)
                            continue;
                        var h = EngineCylinders.Of(host.Engine);
                        var g = EngineCylinders.Of(guest.Engine);
                        samples++;
                        chest = Math.Max(chest, Math.Abs(g.Chest - h.Chest) / h.Chest);
                        usual += Math.Abs(g.Chest - h.Chest) / h.Chest;
                        usualMean += Math.Abs(g.Cycle.MeanEffectivePressure - h.Cycle.MeanEffectivePressure);
                        // The steam chest's port alone, before the valves, as the chuffs had it.
                        upstream += Math.Abs(ExhaustVoice.EffectiveChest(guest.Engine.steamChestPressureReadOut.Value, guest.Cocks.Value, false) - h.Chest) / h.Chest;
                        same &= FiringChuffHost.ChestFor(guest.Engine, g, isClient: true) == g.Chest && FiringChuffHost.ChestFor(host.Engine, h, isClient: false) == h.Chest;
                        mean = Math.Max(mean, Math.Abs(g.Cycle.MeanEffectivePressure - h.Cycle.MeanEffectivePressure));
                        // The leaks: the same on both, and the stock's flat tenth off for open cocks gone on the host.
                        leak = Math.Max(leak, Math.Abs(g.Leaks.Leak - h.Leaks.Leak) / Math.Max(1e-3f, h.Leaks.Leak));
                        blown = Math.Max(blown, Math.Abs(g.SteadyBlow - h.SteadyBlow) / Math.Max(0.01f, h.SteadyBlow));
                        leaked |= host.Cocks.Value > 0f && h.Leaks.CockRate > 0f && h.Retained < 1f;
                        if (host.Cocks.Value > 0f)
                            noFlat &= Math.Abs(h.Chest - Math.Max(1f, (float)fields[1].GetValue(host.Engine))) < 1e-4f;
                        admitted = Math.Max(admitted, Math.Abs(g.Admitted - h.Admitted) / Math.Max(0.01f, h.Admitted));
                        wet = Math.Max(wet, Math.Abs(g.Condensed / g.Admitted - h.Condensed / h.Admitted));
                        kept &= Math.Abs(g.Cycle.Events.Cutoff - h.Cycle.Events.Cutoff) < 1e-4f && g.Admitted > 0f;
                    }
                    usual /= samples;
                    usualMean /= samples;
                    upstream /= samples;
                    // A tick's change of notch or slip shows a tick later: the worst is looser than the usual.
                    check(leaked && noFlat && leak < 0.08 && blown < 0.1,
                        $"open cocks and worn rings leak the same on a guest as on the host, and no flat loss is taken off the pistons ({(path ? "with" : "without")} the steam path, " +
                        $"{(superheated ? 350 : 195)} °C: leak off by {leak:P1}, steady blow {blown:P1} at worst)");
                    check(kept && same && usual < 0.012 && usualMean < 0.1 && upstream > 10 * usual && chest < 0.08 && mean < 0.8 && admitted < 0.08 && wet < 0.02,
                        "a guest's cylinders follow the host's from its ports alone, writing none of them, a slip on the host alone included " +
                        $"({(path ? "with" : "without")} the steam path, {(superheated ? 350 : 195)} °C: chest off by {usual:P2} ({chest:P1} at worst; the port alone {upstream:P1}), " +
                        $"mean {usualMean:F2} bar ({mean:F2}), admitted {admitted:P1}, wetness {wet:P1})");
                }

                // A port that is no number leaves the last tick's; a chest at the atmosphere has no steam to call wet.
                var odd = new Bench(false, false);
                Net.ClientCheck = () => true;
                odd.Engine.steamChestPressureReadOut.Value = 10f;
                odd.Engine.chuffFrequencyReadOut.Value = 8f;
                var before = EngineCylinders.Of(odd.Engine);
                var unstepped = FiringChuffHost.ChestFor(odd.Engine, before, isClient: true);
                odd.Engine.Tick(0.02f);
                var stepped = before.Chest;
                odd.Engine.exhaustFlowReadOut.Value = float.NaN;
                odd.Engine.Tick(0.02f);
                var held = before.Chest == stepped;
                odd.Engine.exhaustFlowReadOut.Value = 0f;
                odd.Engine.steamChestPressureReadOut.Value = 1f;
                odd.Engine.Tick(0.02f);
                check(unstepped == 10f && stepped > 1f && stepped < 10f && held && before.Chest == 1f && before.Admitted == 0f,
                    $"a guest's chuffs use its replicated chest until its cylinders are worked out ({unstepped:F1}, then {stepped:F2} bar), a port that is no number keeps the last, and an empty chest admits nothing");
                Main.Settings.RealisticCylinders = false;
                odd.Engine.steamChestPressureReadOut.Value = 9f;
                check(FiringChuffHost.ChestFor(odd.Engine, before, isClient: true) == 9f, "with the realistic cylinders off a guest's chuffs use its replicated chest");
            }
            finally
            {
                harmony.UnpatchAll(harmony.Id);
                Net.ClientCheck = savedClient;
                Main.Settings = savedSettings;
            }
        }

        // As the Multiplayer mod keeps a guest's stock components from ticking.
        [HarmonyPatch(typeof(ReciprocatingSteamEngine), nameof(ReciprocatingSteamEngine.Tick))]
        private static class GuestTickSkip
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix() => !Net.IsGuest;
        }
    }
}

// The optional maker assembly is absent from the checker. Mirror only its engine name and live drive field.
namespace RearrangedS282
{
    internal sealed class CompoundMainEngine : ReciprocatingSteamEngine
    {
        private CompoundMainEngine() : base(null) { }
        internal object Turbine;
    }
}
