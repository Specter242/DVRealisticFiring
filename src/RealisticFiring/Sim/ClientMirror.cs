using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RealisticFiring.Core;

namespace RealisticFiring.Sim
{
 internal static class ClientMirror
    {
        // The first three bytes deliberately look like an impossible section
        // to older readers (tag 255, length 65535), so they drop this packet
        // before interpreting any changed struct fields.
        internal const int HeaderSize = 11;
        private static readonly ulong LayoutHash = HashLayout("sections-v17-valvestop-fouling-fittings-glasschoke-impurities-care-flags-slice-cinders-caboose-fireman-blow-run" + StarterFuel.StateLength + ";" + Codec<StokerFlow>.Layout
            + Codec<InjectorFlow>.Layout + Codec<FeedPumpFlow>.Layout + Codec<BoosterFlow>.Layout + Codec<OilFireState>.Layout
            + Codec<SteamPathSnapshot>.Layout + Codec<CabooseStoveSnapshot>.Layout + Codec<FiremanState>.Layout
            + Codec<FiringRunState>.Layout);
        internal static string LayoutSignature => LayoutHash.ToString("x16");

        private static ulong HashLayout(string layout)
        {
            var hash = 14695981039346656037UL;
            foreach (var c in layout) hash = unchecked((hash ^ c) * 1099511628211UL);
            return hash;
        }

        private const byte Firebox = 1;
        private const byte Injector = 2;
        private const byte Water = 3;
        private const byte Booster = 4;
        private const byte Oil = 5;
        private const byte InjectorCircuits = 6;
        private const byte Throttle = 7;
        private const byte Fireman = 8;
        private const byte Fittings = 9;
        private const byte Superheater = 10;
        private const byte CabooseStove = 11;
        private const byte Blow = 12;
        private const byte Run = 13;

        /// <summary>
        /// Every car with something of the mod's to mirror: each part that
        /// captures a section, so a loco with only boiler water or a booster
        /// (the fireboxes or injectors turned off) is not missed.
        /// </summary>
        public static IEnumerable<TrainCar> Cars() =>
            FireboxRegistry.All.Select(f => f.Car)
                .Concat(InjectorRig.All.Select(r => r.Car))
                .Concat(BoilerWaterRig.All.Select(w => w.Car))
                .Concat(RealisticBooster.All.Select(b => b.Car))
                .Concat(RealisticOilFirebox.All.Select(o => o.Car))
                .Concat(EngineSteamPath.AllCars())
                .Concat(CabooseStoveRig.All.Where(s => s.ShouldMirror).Select(s => s.Car))
                .Where(car => car != null)
                .Distinct();

        /// <summary>On the host: the car's state for clients; null with nothing to send.</summary>
        public static byte[] Capture(TrainCar car) => Capture(car, out _);

        // The car's steam engine's rings and valves, for a steam engine the mod's cylinders work.
        private static EngineBlow BlowOf(TrainCar car)
        {
            var flow = car != null && car.SimController != null ? car.SimController.SimulationFlow : null;
            var engine = flow != null ? flow.OrderedSimComps.OfType<LocoSim.Implementations.ReciprocatingSteamEngine>().FirstOrDefault() : null;
            return EngineCylinders.Works(engine) ? EngineBlow.Of(engine) : null;
        }

        /// <summary>
        /// On the host: the car's state for clients; null with nothing to send.
        /// Sets <paramref name="reliable"/> when the snapshot carries a final
        /// cold/closed caboose stove transition that must be delivered reliably.
        /// </summary>
        public static byte[] Capture(TrainCar car, out bool reliable)
        {
            FireboxRegistry.TryGet(car, out var firebox);
            InjectorRig.TryGet(car, out var rig);
            BoilerWaterRig.TryGet(car, out var water);
            RealisticBooster.TryGet(car, out var booster);
            RealisticOilFirebox.TryGet(car, out var oil);
            EngineSteamPath.TryGet(car, out var throttle);
            EngineSuperheater.TryGet(car, out var superheater);
            CabooseStoveRig.TryGet(car, out var stove);
            UpgradeMask? carFittings = car != null && car.carLivery != null && UpgradeKeys.IsEligibleLivery(car.carLivery.id)
                ? Upgrades.Fittings.EffectiveMask(car)
                : (UpgradeMask?)null;
            return Capture(firebox, rig, water, booster, oil, throttle,
                FiremanRig.TryGet(car, out var fireman) ? fireman.Fireman : null,
                stove, out reliable, superheater, carFittings, (ushort)Upgrades.Fittings.Version, fireman?.Held, BlowOf(car));
        }

        internal static byte[] Capture(RealisticFirebox firebox, InjectorRig rig, BoilerWaterRig water, RealisticBooster booster, RealisticOilFirebox oil,
            EngineSteamPath throttle, AutoFiremanBase fireman, CabooseStoveRig stove, out bool reliable,
            EngineSuperheater superheater = null, UpgradeMask? carFittings = null, ushort fittingsVersion = 0,
            IReadOnlyList<(string Name, float Left)> held = null, EngineBlow blow = null)
        {
            var mirrorStove = stove != null && stove.ShouldMirror;
            reliable = mirrorStove && stove.NeedsReliableMirror;
            var data = Capture(firebox, rig, water, booster, oil, throttle, fireman, superheater, carFittings, fittingsVersion,
                stove: mirrorStove ? stove.Model : null,
                fallbackDoorOpen: mirrorStove && stove.FallbackDoorOpen,
                includeColdStove: mirrorStove, held: held, blow: blow);
            if (mirrorStove && data != null)
                stove.MarkMirrorSent();
            if (data == null)
                reliable = false;
            return data;
        }

 public static void Apply(TrainCar car, byte[] data, bool fittings = true)
        {
            if (car == null)
                return;
            FireboxRegistry.TryGet(car, out var firebox);
            InjectorRig.TryGet(car, out var rig);
            BoilerWaterRig.TryGet(car, out var water);
            RealisticBooster.TryGet(car, out var booster);
            RealisticOilFirebox.TryGet(car, out var oil);
            EngineSteamPath.TryGet(car, out var throttle);
            EngineSuperheater.TryGet(car, out var superheater);
            CabooseStoveRig.TryGet(car, out var stove);
            Apply(data, firebox, rig, water, booster, oil, car.ID, throttle,
                FiremanRig.TryGet(car, out var fireman) ? fireman.Fireman : null,
                superheater,
                onFittings: (mask, version) =>
                {
                    if (fittings && Upgrades.Fittings.HostPerLocomotive == true)
                        Upgrades.Fittings.SetCarFromHost(car, mask, version);
                },
                stove: stove != null ? stove.Model : null,
                setFallbackDoor: stove != null ? (Action<bool>)(open => stove.FallbackDoorOpen = open) : null,
                onHeld: fireman != null ? (Action<IReadOnlyList<(string Name, float Left)>>)fireman.MirrorHeld : null,
                blow: BlowOf(car));
        }

        /// <summary>The state of these parts (any may be null); null with nothing to send.</summary>
        internal static byte[] Capture(RealisticFirebox firebox, InjectorRig rig, BoilerWaterRig water, RealisticBooster booster, RealisticOilFirebox oil,
            EngineSteamPath throttle = null, AutoFiremanBase fireman = null, EngineSuperheater superheater = null,
            UpgradeMask? carFittings = null, ushort fittingsVersion = 0,
            CabooseStoveModel stove = null, bool fallbackDoorOpen = false, bool includeColdStove = false,
            IReadOnlyList<(string Name, float Left)> held = null, EngineBlow blow = null)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((byte)255); writer.Write(ushort.MaxValue); writer.Write(LayoutHash);
                if (firebox != null)
                    Section(writer, Firebox, w =>
                    {
                        var model = firebox.Model;
                        w.Write(model.FireOn);
                        foreach (var value in model.SaveZones())
                            w.Write(value);
                        w.Write(model.Ashpan);
                        w.Write(firebox.LastStoker.HasValue);
                        if (firebox.LastStoker is StokerFlow flow)
                            Codec<StokerFlow>.Write(w, flow);
                        w.Write(firebox.StokerEngineSpeed);
                        foreach (var value in model.SaveStarters()) w.Write(value);
                        foreach (var starter in model.Starters) { w.Write(starter.Heat); w.Write(starter.Smoke); }
                        w.Write(firebox.SlicedRecently);
                        w.Write(model.ShakeCinders);
                    });
                if (rig != null)
                {
                    Section(writer, Injector, w =>
                    {
                        Codec<InjectorFlow>.Write(w, rig.Flow);
                        Codec<FeedPumpFlow>.Write(w, rig.PumpFlow);
                        w.Write(rig.HoseFilling);
                        w.Write(rig.HandPumping || rig.RemoteHandPumping);
                        w.Write(rig.FillRate);
                        w.Write(rig.HoseIn);
                        w.Write(rig.HoseOpening);
                        w.Write(rig.HoseHot);
                        w.Write(rig.HoseSteam);
                        w.Write(rig.SteamRate);
                        w.Write(rig.Steaming);
                        w.Write(rig.SteamFull);
                    });
                    if (rig.Circuits.Count > 1)
                        Section(writer, InjectorCircuits, w =>
                        {
                            w.Write((byte)rig.Circuits.Count);
                            foreach (var circuit in rig.Circuits)
                            {
                                w.Write(circuit.Control.id);
                                Codec<InjectorFlow>.Write(w, circuit.Flow);
                            }
                        });
                }
                if (water != null)
                    Section(writer, Water, w =>
                    {
                        w.Write(water.PlugVent);
                        w.Write(water.Plug != null && water.Plug.Melted);
                        w.Write(water.Alarm != null && water.Alarm.Sounding);
                        w.Write(water.ImpuritiesActive);
                        w.Write(water.HasTrueSurface);
                        w.Write(water.TrueSurfaceLevel);
                        w.Write(water.FoamNow);
                        w.Write(water.FoamingConcentrationNow);
                        w.Write(water.GlassChoke.Choke);
                        w.Write(water.GlassChoke.HasLevel);
                        w.Write(water.GlassChoke.HasLevel ? water.GlassChoke.ColumnLevel : 0f);
                        w.Write(water.GlassChoke.TimeSinceBlowThrough);
                        w.Write(water.GlassChoke.Blowing);
                        w.Write(water.ThermalShockActive);
                        w.Write(water.ThermalShock.Wear);
                        w.Write(water.ThermalShock.Stress);
                        w.Write(water.ThermalShock.WarmingTooFast);
                        w.Write(water.TubeLeakRate);
                        w.Write(water.Fouling.ScaleMass);
                        w.Write(water.Fouling.SootLoss);
                        w.Write(water.Plug != null ? water.Plug.CoreTemperature : 0f);
                    });
                if (booster != null)
                    Section(writer, Booster, w =>
                    {
                        Codec<BoosterFlow>.Write(w, booster.Flow);
                        w.Write(booster.Clashes);
                        w.Write(booster.Model.Warmth);
                    });
                if (oil != null)
                    Section(writer, Oil, w =>
                    {
                        Codec<OilFireState>.Write(w, oil.Model.Snapshot());
                        w.Write(oil.FlarebackSmoke);
                        w.Write(oil.Stop.At);
                    });
                // The run's figures: only the game simulating the engine adds them up.
                if ((firebox?.Run ?? oil?.Run) is EngineRun run)
                    Section(writer, Run, w => Codec<FiringRunState>.Write(w, run.Report));
                if (throttle != null)
                    Section(writer, Throttle, w => Codec<SteamPathSnapshot>.Write(w, throttle.Snapshot()));
                // The fireman's mode and call: a guest's panel and tablet
                // showed its own last order, Off until it gave one, whatever
                // the host's fireman was doing (audit 2026-11-09). And what
                // they show of his decisions: a guest's own never works, so
                // its targets and a call's time left never moved (AUDIT-3,
                // 2026-12-02).
                if (fireman != null)
                    Section(writer, Fireman, w =>
                    {
                        w.Write((byte)fireman.Mode);
                        w.Write((byte)fireman.Call);
                        Codec<FiremanState>.Write(w, fireman.Snapshot());
                        var yours = held?.Take(MostHeld).ToList();
                        w.Write((byte)(yours?.Count ?? 0));
                        if (yours != null)
                            foreach (var (name, left) in yours)
                            {
                                w.Write(name);
                                w.Write(FiremanHand.BoundLeft(left));
                            }
                    });
                if (carFittings.HasValue)
                    Section(writer, Fittings, w =>
                    {
                        w.Write((ushort)carFittings.Value);
                        w.Write(fittingsVersion);
                    });
                if (superheater != null && !superheater.Model.Spec.Saturated)
                    Section(writer, Superheater, w =>
                    {
                        var model = superheater.Model;
                        w.Write(superheater.SuperheaterCareActive);
                        w.Write(model.Elements);
                        w.Write(model.Superheat);
                        w.Write(model.ElementTemperature);
                        w.Write(model.Wear);
                        w.Write(model.Overheating);
                        w.Write(model.ApproachingOverheat);
                    });
                // The rings' and valves' wear as the cylinders leak by it: none with the host's setting off.
                if (blow != null)
                    Section(writer, Blow, w => w.Write(blow.Effective));
                if (stove != null && (includeColdStove || stove.HasActiveState || stove.DoorOpening > 0.01f || fallbackDoorOpen))
                    Section(writer, CabooseStove, w =>
                    {
                        Codec<CabooseStoveSnapshot>.Write(w, stove.Snapshot());
                        w.Write(fallbackDoorOpen);
                    });
                writer.Flush();
                // Keep the sentinel length impossible for an old section reader.
                if (stream.Length >= ushort.MaxValue) throw new InvalidDataException("mirror packet too large");
                return stream.Length > HeaderSize ? stream.ToArray() : null;
            }
        }

        /// <summary>Shows captured state on these parts (any may be null).</summary>
        internal static void Apply(byte[] data, RealisticFirebox firebox, InjectorRig rig, BoilerWaterRig water, RealisticBooster booster,
            RealisticOilFirebox oil, string carName = null, EngineSteamPath throttle = null, AutoFiremanBase fireman = null,
            EngineSuperheater superheater = null, Action<UpgradeMask, ushort> onFittings = null,
            CabooseStoveModel stove = null, Action<bool> setFallbackDoor = null,
            Action<IReadOnlyList<(string Name, float Left)>> onHeld = null, EngineBlow blow = null)
        {
            if (data == null || data.Length < HeaderSize || data[0] != 255 || data[1] != 255 || data[2] != 255)
                return;
            // Version/settings mismatch removal is delayed to show its notice.
            // Reject incompatible state immediately, before mutating any model.
            using (var headerReader = new BinaryReader(new MemoryStream(data, 3, 8, writable: false)))
                if (headerReader.ReadUInt64() != LayoutHash) return;
            const int header = 3;
            var at = HeaderSize;
            while (at < data.Length)
            {
                if (data.Length - at < header)
                {
                    if (data[at] == Fireman)
                        fireman?.HostUnheard();
                    Main.Mod?.Logger.Warning($"{carName}: the host's state ends in a broken section header");
                    return;
                }
                var tag = data[at];
                var length = data[at + 1] | data[at + 2] << 8;
                at += header;
                if (length > data.Length - at)
                {
                    if (tag == Fireman)
                        fireman?.HostUnheard();
                    Main.Mod?.Logger.Warning($"{carName}: the host's state section {tag} runs past the end");
                    return;
                }
                try
                {
                    using (var reader = new BinaryReader(new MemoryStream(data, at, length, writable: false)))
                        ApplySection(tag, reader, firebox, rig, water, booster, oil, throttle, fireman, superheater, onFittings, stove, setFallbackDoor, onHeld, blow);
                }
                catch (Exception e) when (e is EndOfStreamException || e is IOException || e is InvalidDataException || e is FormatException)
                {
                    if (tag == Fireman)
                        fireman?.HostUnheard();
                    // Once for each car's section: it comes four times a second.
                    if (Unread.Add($"{carName}/{tag}"))
                        Main.Mod?.Logger.Warning($"{carName}: the host's state section {tag} did not read");
                }
                at += length;
            }
        }

        // The controls a fireman may leave to the player, and a name's length, at most.
        private const int MostHeld = 32;
        private const int MostHeldName = 40;

        private static readonly HashSet<string> Unread = new HashSet<string>();

        private static void ApplySection(byte tag, BinaryReader r, RealisticFirebox firebox, InjectorRig rig, BoilerWaterRig water,
            RealisticBooster booster, RealisticOilFirebox oil, EngineSteamPath throttle, AutoFiremanBase fireman,
            EngineSuperheater superheater, Action<UpgradeMask, ushort> onFittings,
            CabooseStoveModel stove, Action<bool> setFallbackDoor, Action<IReadOnlyList<(string Name, float Left)>> onHeld,
            EngineBlow blow)
        {
            switch (tag)
            {
                case Blow when blow != null:
                    blow.Mirror(Finite(r));
                    break;
                case Fittings when onFittings != null:
                {
                    var mask = (UpgradeMask)r.ReadUInt16();
                    var version = r.ReadUInt16();
                    onFittings(mask, version);
                    break;
                }
                case Fireman when fireman != null:
                {
                    var mode = r.ReadByte();
                    var call = r.ReadByte();
                    if (!Enum.IsDefined(typeof(FiremanMode), (int)mode) || !Enum.IsDefined(typeof(FiremanCall), (int)call))
                        throw new InvalidDataException("no such fireman mode or call");
                    var state = Codec<FiremanState>.Read(r);
                    if (!state.Valid)
                        throw new InvalidDataException("a fireman's figure out of bounds");
                    var count = r.ReadByte();
                    if (count > MostHeld)
                        throw new InvalidDataException("more controls than a cab has");
                    var held = new List<(string Name, float Left)>();
                    for (var i = 0; i < count; i++)
                    {
                        var name = r.ReadString();
                        var left = Finite(r);
                        if (name.Length == 0 || name.Length > MostHeldName || name.Any(char.IsControl) || left < 0f || left > FiremanHand.YieldTime)
                            throw new InvalidDataException("no such control in the player's hands");
                        held.Add((name, left));
                    }
                    fireman.Mode = (FiremanMode)mode;
                    if (fireman.Call != (FiremanCall)call)
                        fireman.Call = (FiremanCall)call;
                    fireman.Mirror(state);
                    onHeld?.Invoke(held);
                    break;
                }
                // Each section is read whole before any of it is shown.
                case Firebox when firebox != null:
                {
                    var fireOn = r.ReadBoolean();
                    var zones = new float[GrateLayout.ZoneCount * 4];
                    for (var i = 0; i < zones.Length; i++)
                        zones[i] = Finite(r);
                    var ashpan = Finite(r);
                    var stoker = r.ReadBoolean() ? Codec<StokerFlow>.Read(r) : (StokerFlow?)null;
                    var speed = Finite(r);
                    var starters = new float[GrateLayout.ZoneCount * StarterFuel.StateLength];
                    for (var i = 0; i < starters.Length; i++) starters[i] = Finite(r);
                    var starterOutputs = new float[GrateLayout.ZoneCount * 2];
                    for (var i = 0; i < starterOutputs.Length; i++) starterOutputs[i] = Finite(r);
                    var slicedRecently = r.ReadBoolean();
                    var shakeCinders = Finite(r);
                    firebox.Model.RestoreStarters(starters);
                    for (var i = 0; i < GrateLayout.ZoneCount; i++) firebox.Model.Starters[i].MirrorOutput(starterOutputs[i * 2], starterOutputs[i * 2 + 1]);
                    firebox.Model.MirrorZones(fireOn, zones);
                    firebox.MirrorSlicedRecently(slicedRecently);
                    firebox.MirrorShakeCinders(shakeCinders);
                    firebox.Model.RestoreAshpan(ashpan);
                    firebox.LastStoker = stoker;
                    firebox.StokerEngineSpeed = speed;
                    break;
                }
                case Injector when rig != null:
                {
                    var flow = Codec<InjectorFlow>.Read(r);
                    var pump = Codec<FeedPumpFlow>.Read(r);
                    var hose = r.ReadBoolean();
                    var pumping = r.ReadBoolean();
                    var fill = Finite(r);
                    var hoseIn = r.ReadBoolean();
                    var opening = Math.Max(0f, Math.Min(1f, Finite(r)));
                    var hot = r.ReadBoolean();
                    var steam = Math.Max(0f, Math.Min(1f, Finite(r)));
                    var steamRate = Math.Max(0f, Finite(r));
                    var steaming = r.ReadBoolean();
                    var steamFull = r.ReadBoolean();
                    rig.Flow = flow;
                    rig.PumpFlow = pump;
                    rig.HoseFilling = hose;
                    rig.HandPumping = pumping;
                    rig.FillRate = fill;
                    rig.HoseIn = hoseIn;
                    rig.HoseOpening = opening;
                    rig.HoseHot = hot;
                    rig.HoseSteam = steam;
                    rig.SteamRate = steamRate;
                    rig.Steaming = steaming;
                    rig.SteamFull = steamFull;
                    break;
                }
                case InjectorCircuits when rig != null:
                {
                    var count = r.ReadByte();
                    var flows = new List<(InjectorCircuit, InjectorFlow)>();
                    for (var i = 0; i < count; i++)
                        flows.Add((rig.CircuitFor(r.ReadString()), Codec<InjectorFlow>.Read(r)));
                    foreach (var (circuit, flow) in flows)
                        if (circuit != null)
                            circuit.Flow = flow;
                    break;
                }
                case Water when water != null:
                {
                    var vent = Finite(r);
                    var melted = r.ReadBoolean();
                    var sounding = r.ReadBoolean();
                    var impuritiesActive = r.ReadBoolean();
                    var hasSurface = r.ReadBoolean();
                    var trueSurface = Finite(r);
                    var foam = Math.Max(0f, Math.Min(1f, Finite(r)));
                    var foamingPpm = Math.Max(0f, Finite(r));
                    var choke = Math.Max(0f, Math.Min(1f, Finite(r)));
                    var hasColumn = r.ReadBoolean();
                    var column = Finite(r);
                    var blowAge = Math.Max(0f, Finite(r));
                    var blowing = r.ReadBoolean();
                    var shockActive = r.ReadBoolean();
                    var shockWear = Finite(r);
                    var shockStress = Finite(r);
                    var warmingTooFast = r.ReadBoolean();
                    var tubeLeakRate = Finite(r);
                    var scale = Finite(r);
                    var soot = Finite(r);
                    var plugCore = Finite(r);
                    water.PlugVent = vent;
                    water.Plug?.Restore(melted, plugCore);
                    water.Fouling.Restore(scale, soot);
                    water.Alarm?.Mirror(sounding);
                    water.MirrorGlass(impuritiesActive, hasSurface, trueSurface, foam, foamingPpm, choke, hasColumn ? column : float.NaN, blowAge, blowing);
                    water.MirrorThermalShock(shockWear, shockStress, warmingTooFast, tubeLeakRate, shockActive);
                    break;
                }
                case Superheater when superheater != null:
                {
                    var careActive = r.ReadBoolean();
                    var elements = Finite(r);
                    var superheat = Finite(r);
                    var elementTemp = Finite(r);
                    var wear = Finite(r);
                    var overheating = r.ReadBoolean();
                    var approaching = r.ReadBoolean();
                    superheater.Mirror(elements, superheat, elementTemp, wear, overheating, approaching, careActive);
                    break;
                }
                case Booster when booster != null:
                {
                    var flow = Codec<BoosterFlow>.Read(r);
                    var clashes = r.ReadInt32();
                    var warmth = Finite(r);
                    booster.Flow = flow;
                    booster.Clashes = clashes;
                    booster.Model.MirrorWarmth(warmth);
                    break;
                }
                case Throttle when throttle != null:
                {
                    var state = Codec<SteamPathSnapshot>.Read(r);
                    if (!throttle.Apply(state)) throw new InvalidDataException("invalid throttle inventory or volume budget");
                    break;
                }
                case Oil when oil != null:
                {
                    var state = Codec<OilFireState>.Read(r);
                    var smoke = Finite(r);
                    var stop = Finite(r);
                    if (stop < 0f || stop > 1f) throw new InvalidDataException("invalid firing valve stop");
                    oil.Model.Mirror(state);
                    oil.MirrorFlarebackSmoke(smoke);
                    oil.Stop.Restore(stop);
                    break;
                }
                case Run when (firebox?.Run ?? oil?.Run) is EngineRun run:
                {
                    var state = Codec<FiringRunState>.Read(r);
                    if (!state.Valid)
                        throw new InvalidDataException("a run's figure out of bounds");
                    run.Mirror(state);
                    break;
                }
                case CabooseStove when stove != null:
                {
                    var state = Codec<CabooseStoveSnapshot>.Read(r);
                    var fallbackOpen = r.ReadBoolean();
                    stove.Mirror(state);
                    setFallbackDoor?.Invoke(fallbackOpen);
                    break;
                }
            }
        }

        // A number from the host that must be a number.
        private static float Finite(BinaryReader r)
        {
            var value = r.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidDataException("not a finite number");
            return value;
        }

        private static void Section(BinaryWriter writer, byte tag, Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            using (var section = new BinaryWriter(stream))
            {
                write(section);
                section.Flush();
                writer.Write(tag);
                writer.Write((ushort)stream.Length);
                writer.Write(stream.ToArray());
            }
        }

        /// <summary>
        /// Writes and reads a struct of numbers, flags, and enums field by
        /// field, in declaration order; both sides run the same build.
        /// </summary>
        private static class Codec<T> where T : struct
        {
            private static readonly FieldInfo[] Fields = typeof(T)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .OrderBy(f => f.MetadataToken)
                .ToArray();

            internal static readonly string Layout = typeof(T).FullName + ":" + string.Join(",", Fields.Select(f =>
                f.Name + ":" + f.FieldType.FullName + (f.FieldType.IsEnum
                    ? "=" + string.Join("/", Enum.GetValues(f.FieldType).Cast<object>().Select(v => Convert.ToInt32(v).ToString())) : ""))) + ";";

            public static void Write(BinaryWriter w, T value)
            {
                object boxed = value;
                foreach (var field in Fields)
                {
                    var type = field.FieldType;
                    var v = field.GetValue(boxed);
                    if (type == typeof(float))
                        w.Write((float)v);
                    else if (type == typeof(double))
                        w.Write((double)v);
                    else if (type == typeof(bool))
                        w.Write((bool)v);
                    else if (type == typeof(int))
                        w.Write((int)v);
                    else if (type.IsEnum)
                        w.Write(Convert.ToInt32(v));
                    else
                        throw new InvalidOperationException($"{typeof(T).Name}.{field.Name} is a {type.Name}, which the codec does not carry");
                }
            }

            public static T Read(BinaryReader r)
            {
                object boxed = default(T);
                foreach (var field in Fields)
                {
                    var type = field.FieldType;
                    if (type == typeof(float))
                        field.SetValue(boxed, Finite(r));
                    else if (type == typeof(double))
                    {
                        var number = r.ReadDouble();
                        if (double.IsNaN(number) || double.IsInfinity(number)) throw new InvalidDataException("not a finite number");
                        field.SetValue(boxed, number);
                    }
                    else if (type == typeof(bool))
                        field.SetValue(boxed, r.ReadBoolean());
                    else if (type == typeof(int))
                        field.SetValue(boxed, r.ReadInt32());
                    else if (type.IsEnum)
                    {
                        var raw = r.ReadInt32();
                        if (!Enum.IsDefined(type, raw))
                            throw new InvalidDataException($"no {type.Name} {raw}");
                        field.SetValue(boxed, Enum.ToObject(type, raw));
                    }
                    else
                        throw new InvalidDataException($"{typeof(T).Name}.{field.Name} is a {type.Name}, which the codec does not carry");
                }
                return (T)boxed;
            }
        }
    }
}
