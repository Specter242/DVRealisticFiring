using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using DV.Logic.Job;
using DV.ServicePenalty.UI;
using DV.ThingTypes;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Upgrades;
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
 internal static class PerLocoUpgradesChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            CheckJsonSaveMigration(check);
            CheckPerCarResolutionAndHostSync(check);
            CheckLateCarGuidCabFittings(check);
            OilDriftingValveChecks.Run(check);
            CheckOwnedEngines(check);
            CheckUpgradesScreenOwnedList(check);
            CheckBackToCoal(check);
            CheckClientMirrorFittingsSection(check);
        }

        private const string CoalGuid = "0a3c1f50-1111-4222-8333-944455556666";
        internal const string OilGuid = "7be2d9aa-aaaa-4bbb-8ccc-dddddddddddd";

        /// <summary>The host's S282s on a joining guest (RF-1, 2026-12-02), with Multiplayer's assemblies resolved.</summary>
        internal static void RunWithMultiplayer(Assembly multiplayer, Action<bool, string> check)
        {
            var prevSettings = Main.Settings;
            var session = AccessTools.Field(typeof(Main), "session");
            var prevSession = session.GetValue(null);
            var prevInCareer = Fittings.InCareerOverride;
            try
            {
                // The guest's own rule would make every S282 an oil burner, as in the reported session.
                Main.Settings = new Settings { S282OilBurner = UpgradeRule.AlwaysFitted };
                session.SetValue(null, Session.From(Main.Settings));
                Fittings.InCareerOverride = true;
                Fittings.LoadLocalForTests(UpgradeMask.None);
                CheckFittingsPacket(check);
                CheckFittingsBeforeSpawn(check);
                CheckSecondAirPumpFromHost(check);
                Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None,
                    new HostLocomotive(new Guid(OilGuid), UpgradeMask.S060OilBurner, true),
                    new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S060OilBurner, false)));
                var tank = Spawn(OilGuid, livery: "LocoS060");
                var due = Spawn(CoalGuid, livery: "LocoS060");
                check(tank.Oil && OilBurnerFit.IsOilBurner(tank.Car) && !FireboxRegistry.IsSupported(tank.Car)
                      && !due.Oil && StockOilConversion.Pending(due.Car) && FireboxRegistry.IsSupported(due.Car),
                    "guest S060 builds the host's oil or still-coal graph before its GUID is assigned, including pending conversion");
                Fittings.ClearHost();
                CheckUnlistedFleetWideFittings(check);
                CheckLeftOverWord(check);
                CheckSpawnedCarGuid(multiplayer, check);
                CheckNestedSpawns(check);
                CheckReusedNetworkIds(check);
                CheckDeletedAndRespawned(check);
                FittingsPartsChecks.CheckWordInParts(check);
                CheckFittingsSent(check);
                CheckFittingsBeforeSpawn(multiplayer, check);
            }
            catch (Exception e)
            {
                check(false, "the host's fittings on a joining guest: " + e);
            }
            finally
            {
                Multiplayer.Integration.OnClientStopped();
                Fittings.ClearLocalForTests();
                Fittings.InCareerOverride = prevInCareer;
                session.SetValue(null, prevSession);
                Main.Settings = prevSettings;
            }
        }

        private static ushort heardSeq;

        internal static Multiplayer.FittingsPacket Word(bool perLoco, UpgradeMask fleet, params HostLocomotive[] locomotives) => new Multiplayer.FittingsPacket
        {
            PerLocomotive = perLoco,
            Stoker = (fleet & UpgradeMask.S282Stoker) != 0,
            OilBurner = (fleet & UpgradeMask.S282OilBurner) != 0,
            HostVersion = 5,
            Seq = ++heardSeq,
            Locomotives = locomotives,
        };

        internal static byte[] Bytes(Multiplayer.FittingsPacket packet)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                packet.Serialize(writer);
                return stream.ToArray();
            }
        }

        internal static Multiplayer.FittingsPacket Parsed(byte[] data, out long left)
        {
            var packet = new Multiplayer.FittingsPacket();
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                packet.Deserialize(reader);
                left = reader.BaseStream.Length - reader.BaseStream.Position;
            }
            return packet;
        }

        private static void CheckFittingsPacket(Action<bool, string> check)
        {
            var sent = Word(true, UpgradeMask.S282OilBurner,
                new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282Stoker, false), new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282OilBurner, true));
            sent.CarFittings = new[] { ((ushort)221, (ushort)UpgradeMask.S282Stoker) };
            var data = Bytes(sent);
            var got = Parsed(data, out var left);
            var fleetWide = Parsed(Bytes(Word(false, UpgradeMask.None, sent.Locomotives)), out var fleetLeft);
            check(left == 0 && got.PerLocomotive && got.OilBurner && got.CarFittings.SequenceEqual(sent.CarFittings) && got.Locomotives.SequenceEqual(sent.Locomotives)
                  && fleetLeft == 0 && !fleetWide.PerLocomotive && fleetWide.CarFittings.Length == 0 && fleetWide.Locomotives.SequenceEqual(sent.Locomotives),
                "the host's fittings carry each locomotive's GUID, mask and built state, per locomotive and fleet-wide");

            // The bytes of PacketWire.Version 3 (FittingsPacket unchanged from v2): a change to them is another version. The locomotives (a count, then 19
            // bytes each), and which part of how many, always.
            var start = new byte[] { 0, (byte)sent.Seq, (byte)(sent.Seq >> 8), 0, 0, 0, 0, 0, 0, 0, 0, 1, 5, 0, 1, 0, 221, 0, (byte)UpgradeMask.S282Stoker, 0, 1, 2, 0 };
            var end = new byte[] { 0, 0, 1, 0 };
            check(Multiplayer.PacketWire.Version == 3 && data.Take(start.Length).SequenceEqual(start) && data.Skip(start.Length + 2 * 19).SequenceEqual(end) && got.Part == 0 && got.Parts == 1,
                "the fittings packet is written as its wire version has it, its part and their number always last");
            FittingsPartsChecks.CheckCutShort(data, end, check);
        }

        // An S282 as the Multiplayer mod builds it: the sim first (IsOil), then its GUID.
        internal static (TrainCar Car, bool Oil) Spawn(string guid, bool guest = true, string livery = "LocoS282A")
        {
            var wasClient = Net.ClientCheck;
            Net.ClientCheck = () => guest;
            try
            {
                return SpawnHere(guid, livery);
            }
            finally
            {
                Net.ClientCheck = wasClient;
            }
        }

        private static (TrainCar Car, bool Oil) SpawnHere(string guid, string livery = "LocoS282A")
        {
            var car = MakeCar(livery, null, null);
            var scope = StockOilConversion.Spawning(guid);
            var oil = StockOilConversion.IsOil(car);
            StockOilConversion.Spawned(scope);
            var logic = (Car)FormatterServices.GetUninitializedObject(typeof(Car));
            AccessTools.Field(typeof(Car), "carGuid").SetValue(logic, guid);
            AccessTools.Field(typeof(Car), "ID").SetValue(logic, "L-097");
            car.logicCar = logic;
            return (car, oil);
        }

        private static void CheckFittingsBeforeSpawn(Action<bool, string> check)
        {
            Fittings.ClearHost();
            var unheard = Spawn(CoalGuid).Oil;

            // Per locomotive, heard before either is spawned: coal with a stoker, and oil.
            Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None,
                new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282Stoker | UpgradeMask.OverFireJets, false),
                new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282OilBurner, true)));
            var byGuid = Fittings.HasForGuid(UpgradeMask.S282Stoker, CoalGuid) && !Fittings.HasForGuid(UpgradeMask.S282OilBurner, CoalGuid)
                && Fittings.HasForGuid(UpgradeMask.S282OilBurner, OilGuid.ToUpperInvariant()) && !Fittings.HasForGuid(UpgradeMask.S282Stoker, OilGuid)
                && !Fittings.HasForGuid(UpgradeMask.OverFireJets, CoalGuid) && !Fittings.HasForGuid(UpgradeMask.S282OilBurner, null);
            var (coal, coalOil) = Spawn(CoalGuid);
            var (oil, oilOil) = Spawn(OilGuid);
            check(unheard && byGuid && !coalOil && oilOil
                  && Fittings.HasStoker(coal) && !Fittings.HasOilBurner(coal) && Fittings.EffectiveMask(coal) == UpgradeMask.S282Stoker
                  && Fittings.HasOilBurner(oil) && !Fittings.HasStoker(oil)
                  && !StockOilConversion.Pending(coal) && !StockOilConversion.Pending(oil),
                "the host's word heard before an S282 spawns builds it for coal or oil as the host's and fits it as the host's, whatever the guest's own rule");

            // A conversion due on the host waits out the session: the guest builds what the host runs, in either scope.
            Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None, new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282OilBurner, false)));
            var (due, dueOil) = Spawn(CoalGuid);
            var duePending = StockOilConversion.Pending(due);
            Multiplayer.Integration.OnFittings(Word(false, UpgradeMask.S282OilBurner, new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282OilBurner, false)));
            var fleetDue = Spawn(CoalGuid);
            var fleetNew = Spawn("11112222-3333-4444-8555-666677778888");
            Multiplayer.Integration.OnFittings(Word(false, UpgradeMask.None, new HostLocomotive(new Guid(OilGuid), UpgradeMask.None, true)));
            var backToCoal = Spawn(OilGuid);
            check(!dueOil && duePending && !fleetDue.Oil && StockOilConversion.ConvertedNow(due) == false && fleetNew.Oil && backToCoal.Oil,
                "an S282 due for conversion on the host is built on the guest as the host still runs it; one the host hasn't named takes the fleet's");

            // Named by a network ID alone before it spawns, and by a snapshot since.
            var late = MakeCar("LocoS060", "S060-001", "guid-not-parsable");
            var snapped = MakeCar("LocoS060", "S060-002", "guid-not-parsable-2");
            var named = Word(true, UpgradeMask.None);
            named.CarFittings = new[] { ((ushort)221, (ushort)UpgradeMask.SniftingValves), ((ushort)222, (ushort)UpgradeMask.BrickArch), ((ushort)223, (ushort)UpgradeMask.BrickArch) };
            Multiplayer.Integration.OnFittings(named);
            var before = !Fittings.HasSnifting(late);
            Multiplayer.Integration.ResolveLateCars(id => null);
            Fittings.SetCarFromHost(snapped, UpgradeMask.ByPassValves, hostVersion: 6);
            Multiplayer.Integration.ResolveLateCars(id => id == 221 ? late : id == 222 ? snapped : null);
            var asked = new List<ushort>();
            Multiplayer.Integration.ResolveLateCars(id => { asked.Add(id); return null; });
            check(before && Fittings.HasSnifting(late) && Fittings.HasByPass(snapped) && !Fittings.HasArch(snapped) && asked.SequenceEqual(new ushort[] { 223 }),
                "a car named by network ID before it spawns takes the host's mask once it has, unless a newer snapshot came first");

            // An older packet landing late is dropped; the session's end clears everything.
            var stale = Word(true, UpgradeMask.None, new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282OilBurner, true));
            Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None, new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282Stoker, false)));
            Multiplayer.Integration.OnFittings(stale);
            var kept = Fittings.HostBuiltOil(CoalGuid) == false && Fittings.HasForGuid(UpgradeMask.S282Stoker, CoalGuid);
            Multiplayer.Integration.OnClientStopped();
            asked.Clear();
            Multiplayer.Integration.ResolveLateCars(id => { asked.Add(id); return null; });
            check(kept && Fittings.HostBuiltOil(CoalGuid) == null && Fittings.HostPerLocomotive == null && Fittings.GetHostOverride(UpgradeId.S282OilBurner) == null
                  && asked.Count == 0 && Fittings.HasForGuid(UpgradeMask.S282OilBurner, CoalGuid) && Spawn(CoalGuid).Oil,
                "an older word of the host's is dropped, and leaving the session clears every one: the guest's own rule stands again");
        }

        private static void CheckSecondAirPumpFromHost(Action<bool, string> check)
        {
            Fittings.ClearHost();
            var prevRule = Main.Settings.S282SecondAirPump;
            Main.Settings.S282SecondAirPump = UpgradeRule.AlwaysFitted;
            try
            {
                Multiplayer.Integration.OnFittings(Word(false, UpgradeMask.S282Stoker,
                    new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282Stoker | UpgradeMask.S282SecondAirPump, false),
                    new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282OilBurner, true)));
                var coal = Spawn(CoalGuid).Car;
                var oil = Spawn(OilGuid).Car;
                var fleetWide = Fittings.HasS282SecondAirPump(coal) && !Fittings.HasS282SecondAirPump(oil)
                                && Fittings.GetHostOverride(UpgradeId.S282SecondAirPump) == null && Fittings.HasStoker(coal);
                Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None,
                    new HostLocomotive(new Guid(CoalGuid), UpgradeMask.None, false),
                    new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282OilBurner | UpgradeMask.S282SecondAirPump, true)));
                var perLoco = !Fittings.HasS282SecondAirPump(coal) && Fittings.HasS282SecondAirPump(oil)
                              && Fittings.HasForGuid(UpgradeMask.S282SecondAirPump, OilGuid);
                check(fleetWide && perLoco && (Fittings.FromHostPerLocomotiveOnly & UpgradeMask.S282SecondAirPump) != 0,
                    "a guest's S282 has its second air pump by the host's word on that locomotive, fleet-wide and per locomotive, whatever the guest's own rule");
            }
            finally
            {
                Main.Settings.S282SecondAirPump = prevRule;
                Multiplayer.Integration.OnClientStopped();
            }
        }

        // DvMp, fleet-wide (#236): the host's flags leave out the two-person cab and second air pump, so the guest takes the
        // fleet's from the engines the host lists. An engine the list doesn't name, such as a copy built again since, and
        // a GUID asked before its car is built, have the fleet's too, as the engines listed have.
        private static void CheckUnlistedFleetWideFittings(Action<bool, string> check)
        {
            Fittings.ClearHost();
            var prevRule = Main.Settings.S282SecondAirPump;
            Main.Settings.S282SecondAirPump = UpgradeRule.NeverFitted;
            try
            {
                var listed = MakeCar("LocoS282A", "L-054", "aaaa0000-0000-4000-8000-000000000054");
                var rebuilt = MakeCar("LocoS282A", "L-054", "aaaa0000-0000-4000-8000-000000000054");
                const string unbuilt = "aaaa0000-0000-4000-8000-000000000071";
                // As SessionRules.HeardFittings: the ten flags, then the three from the listed engines' common mask.
                foreach (var spec in Fittings.All)
                    Fittings.SetHostOverride(spec.Id, spec.Id == UpgradeId.S282Stoker);
                Fittings.SetHostOverride(UpgradeId.S282TwoPersonCab, true);
                Fittings.SetHostOverride(UpgradeId.S282SecondAirPump, true);
                Fittings.SetHostOverride(UpgradeId.S060OilBurner, true);
                Fittings.SetHostOverride(UpgradeId.Speedometer, true);
                Fittings.HostPerLocomotive = false;
                Fittings.ApplyHostPerCar(new[] { (listed, UpgradeMask.S282Stoker | Fittings.FromHostPerLocomotiveOnly) }, 1, replaceAll: true);
                var fitted = Fittings.HasS282SecondAirPump(listed) && Fittings.HasS282SecondAirPump(rebuilt) && Fittings.HasTwoPersonCab(rebuilt)
                             && Fittings.HasForGuid(UpgradeMask.S282SecondAirPump, unbuilt) && Fittings.HasForGuid(UpgradeMask.S282TwoPersonCab, unbuilt)
                             && (Fittings.EffectiveMask(rebuilt) & Fittings.FromHostPerLocomotiveOnly) == Fittings.FromHostPerLocomotiveOnly;
                // The fleet without them: none has them, whatever the guest's own rule.
                Main.Settings.S282SecondAirPump = UpgradeRule.AlwaysFitted;
                Fittings.SetHostOverride(UpgradeId.S282TwoPersonCab, false);
                Fittings.SetHostOverride(UpgradeId.S282SecondAirPump, false);
                Fittings.SetHostOverride(UpgradeId.S060OilBurner, false);
                Fittings.SetHostOverride(UpgradeId.Speedometer, false);
                Fittings.ApplyHostPerCar(new[] { (listed, UpgradeMask.S282Stoker) }, 2, replaceAll: true);
                var bare = !Fittings.HasSpeedometer(rebuilt) && !Fittings.HasS282SecondAirPump(listed) && !Fittings.HasS282SecondAirPump(rebuilt) && !Fittings.HasTwoPersonCab(rebuilt)
                           && !Fittings.HasForGuid(UpgradeMask.S282SecondAirPump, unbuilt);
                check(fitted && bare,
                    "fleet-wide under DvMp, an engine the host's list doesn't name (rebuilt, or not built yet) has the fleet's two-person cab, speedometer and second air pump (#236)");
            }
            finally
            {
                Main.Settings.S282SecondAirPump = prevRule;
                Multiplayer.Integration.OnClientStopped();
            }
        }

        // Another session's word, left by one that never ended: off a guest it decides nothing, and each session's start and end forgets it (#124).
        private static void CheckLeftOverWord(Action<bool, string> check)
        {
            Multiplayer.Integration.OnClientStopped();
            var word = new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282OilBurner, false);
            void Leave()
            {
                Multiplayer.Integration.OnFittings(Word(false, UpgradeMask.S282OilBurner, word));
            }
            bool Left() => Fittings.HostBuiltOil(CoalGuid) != null || Fittings.GetHostOverride(UpgradeId.S282OilBurner) != null;
            Leave();
            var guest = Spawn(CoalGuid).Oil;
            var host = Spawn(CoalGuid, guest: false).Oil;
            var forgotten = new List<string>();
            foreach (var edge in new[] { "OnServerStarted", "OnClientStarted", "OnClientStopped" })
            {
                Leave();
                var left = Left();
                var method = AccessTools.Method(typeof(Multiplayer.Integration), edge);
                // Nothing to register with: the forgetting comes before anything that can fail.
                method.Invoke(null, method.GetParameters().Length == 0 ? null : new object[] { null });
                if (!left || Left())
                    forgotten.Add(edge);
            }
            check(!guest && host && forgotten.Count == 0,
                "a host's word left over builds nothing off a guest, and is forgotten first as a server or client starts and as a client stops: " + string.Join(", ", forgotten));
            Multiplayer.Integration.OnClientStopped();

            // Built before the host's word of it: found as the word comes, once; one built alike, or unheard of, never.
            var (early, earlyOil) = Spawn(CoalGuid);
            var unheard = Multiplayer.Integration.TellIfBuiltOtherwise(early);
            Multiplayer.Integration.OnFittings(Word(false, UpgradeMask.S282OilBurner, word));
            var first = Multiplayer.Integration.TellIfBuiltOtherwise(early);
            var again = Multiplayer.Integration.TellIfBuiltOtherwise(early);
            Multiplayer.Integration.OnFittings(Word(false, UpgradeMask.S282OilBurner, word, new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282OilBurner, true)));
            var alike = Multiplayer.Integration.TellIfBuiltOtherwise(Spawn(OilGuid).Car);
            check(earlyOil && !unheard && first && !again && !alike, "an S282 built before the host's word, and not as the host's, is told of once, and one built alike never");
            Multiplayer.Integration.OnClientStopped();
        }

        private static string guidInSpawn;

        private static bool InsteadOfSpawning()
        {
            guidInSpawn = (string)AccessTools.Field(typeof(StockOilConversion), "spawningGuid").GetValue(null);
            if (guidInSpawn == OilGuid)
                throw new InvalidOperationException("a spawn that fails");
            return false;
        }

        private static void CheckSpawnedCarGuid(Assembly multiplayer, Action<bool, string> check)
        {
            const string owner = "RealisticFiring.AdapterCheck.CarSpawn";
            var harmony = new Harmony(owner);
            var warnings = new List<string>();
            try
            {
                var target = Multiplayer.SpawnedCarGuid.Target();
                Multiplayer.SpawnedCarGuid.Install(owner, warnings.Add);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(PerLocoUpgradesChecks), nameof(InsteadOfSpawning)) { priority = Priority.Last });
                var follows = Multiplayer.Integration.Shape();
                Multiplayer.SpawnedCarGuid.Install(null, _ => { });
                var lost = Multiplayer.Integration.Shape();
                AccessTools.Property(typeof(Multiplayer.SpawnedCarGuid), "Failed").SetValue(null, false);
                check(!follows.Contains("GUID") && lost.Contains("GUID") && Multiplayer.Integration.Shape() == follows,
                    "a guest whose game can't follow the Multiplayer mod's car spawning says so in its hello");
                var part = FormatterServices.GetUninitializedObject(multiplayer.GetType("Multiplayer.Networking.Data.Train.TrainsetSpawnPart", true));
                object Spawned(string guid)
                {
                    AccessTools.Field(part.GetType(), "CarGuid").SetValue(part, guid);
                    target.Invoke(null, new[] { part, true });
                    return AccessTools.Field(typeof(StockOilConversion), "spawningGuid").GetValue(null);
                }
                var after = Spawned(CoalGuid);
                var during = guidInSpawn;
                var threw = false;
                try
                {
                    Spawned(OilGuid);
                }
                catch (TargetInvocationException)
                {
                    threw = true;
                }
                var cleared = AccessTools.Field(typeof(StockOilConversion), "spawningGuid").GetValue(null) == null;
                // Instantiated (its sim built) before the GUID is on it: why the GUID is taken ahead.
                var calls = PatchProcessor.GetOriginalInstructions(target).Select(i => (i.operand as MethodInfo)?.Name).ToList();
                var instantiates = calls.IndexOf("GetFromPool");
                var numbers = calls.IndexOf("InitializeExistingLogicCar");
                check(warnings.Count == 0 && during == CoalGuid && after == null && threw && cleared && instantiates >= 0 && numbers > instantiates,
                    "the installed Multiplayer builds a guest's car before numbering it, and its GUID is known while it is built and no longer, a failed spawn included"
                    + (warnings.Count > 0 ? ": " + string.Join("; ", warnings) : ""));
            }
            finally
            {
                harmony.UnpatchAll(owner);
                ForgetSpawning();
            }
        }

        private static readonly FieldInfo SpawningGuid = AccessTools.Field(typeof(StockOilConversion), "spawningGuid");

        private static string SpawningNow => (string)SpawningGuid.GetValue(null);

        private static void ForgetSpawning() => SpawningGuid.SetValue(null, null);

        // What a spawn does while it runs: a list of spawns begun inside it, the last of which may fail.
        private static readonly List<string> seenInSpawn = new List<string>();
        private static Action insideSpawn;

        private static bool InsteadOfNesting()
        {
            seenInSpawn.Add(SpawningNow);
            var inside = insideSpawn;
            insideSpawn = null;
            inside?.Invoke();
            seenInSpawn.Add(SpawningNow);
            return false;
        }

        // A spawn begun by a handler of another's: each of the game's hooks, and the Multiplayer mod's, inside one another.
        private static void CheckNestedSpawns(Action<bool, string> check)
        {
            const string owner = "RealisticFiring.AdapterCheck.NestedSpawn";
            var harmony = new Harmony(owner);
            var warnings = new List<string>();
            try
            {
                ForgetSpawning();
                var loaded = AccessTools.Method(typeof(CarSpawner), nameof(CarSpawner.SpawnLoadedCar));
                var nearest = AccessTools.Method(typeof(CarSpawner), nameof(CarSpawner.SpawnLoadedCarAtNearestAvailableSpace));
                var unique = AccessTools.Method(typeof(CarSpawner), "BaseSpawn");
                foreach (var name in new[] { "SpawningLoaded", "SpawningNearest", "SpawningUnique" })
                    harmony.CreateClassProcessor(AccessTools.Inner(typeof(StockOilConversion), name)).Patch();
                var guest = Multiplayer.SpawnedCarGuid.Target();
                Multiplayer.SpawnedCarGuid.Install(owner, warnings.Add);
                foreach (var target in new[] { loaded, nearest, unique, guest })
                    harmony.Patch(target, prefix: new HarmonyMethod(typeof(PerLocoUpgradesChecks), nameof(InsteadOfNesting)) { priority = Priority.Last });
                var spawner = FormatterServices.GetUninitializedObject(typeof(CarSpawner));

                void Spawned(MethodInfo target, string guid)
                {
                    var args = target.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
                    if (target == guest)
                    {
                        args[0] = FormatterServices.GetUninitializedObject(target.GetParameters()[0].ParameterType);
                        AccessTools.Field(args[0].GetType(), "CarGuid").SetValue(args[0], guid);
                    }
                    else if (target != unique)
                    {
                        args[Array.FindIndex(target.GetParameters(), p => p.Name == "carGuid")] = guid;
                    }
                    target.Invoke(target.IsStatic ? null : spawner, args);
                }

                var wrong = new List<string>();
                foreach (var outer in new[] { loaded, nearest, guest })
                {
                    foreach (var inner in new[] { loaded, nearest, unique, guest })
                    {
                        foreach (var fails in new[] { false, true })
                        {
                            seenInSpawn.Clear();
                            // A failing inner spawn: its own inside throws, and the outer's handler catches it.
                            insideSpawn = () =>
                            {
                                if (fails)
                                    insideSpawn = () => throw new InvalidOperationException("a nested spawn that fails");
                                try
                                {
                                    Spawned(inner, OilGuid);
                                }
                                catch (TargetInvocationException)
                                {
                                }
                            };
                            Spawned(outer, CoalGuid);
                            var innerGuid = inner == unique ? null : OilGuid;
                            var expected = fails ? new[] { CoalGuid, innerGuid, CoalGuid } : new[] { CoalGuid, innerGuid, innerGuid, CoalGuid };
                            if (!seenInSpawn.SequenceEqual(expected) || SpawningNow != null)
                                wrong.Add($"{outer.Name} > {inner.Name}{(fails ? " failing" : "")}: {string.Join(", ", seenInSpawn.Select(g => g ?? "none"))}; after {SpawningNow ?? "none"}");
                            ForgetSpawning();
                        }
                    }
                }
                check(warnings.Count == 0 && wrong.Count == 0,
                    "a car spawned inside another's spawn, failed or not, leaves the outer one its GUID, whichever hooks either goes through"
                    + (wrong.Count > 0 ? ": " + string.Join("; ", wrong) : ""));
            }
            finally
            {
                insideSpawn = null;
                harmony.UnpatchAll(owner);
                ForgetSpawning();
            }
        }

        // The Multiplayer mod uses a network ID again once its car is gone.
        private static void CheckReusedNetworkIds(Action<bool, string> check)
        {
            const string other = "3c3c3c3c-3333-4333-8333-333333333333";
            Fittings.ClearHost();
            var named = Word(true, UpgradeMask.None,
                new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282Stoker, false), new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282FeedPump, false));
            named.CarFittings = new[]
            {
                ((ushort)221, (ushort)UpgradeMask.S282Stoker), ((ushort)222, (ushort)UpgradeMask.S282Stoker),
                ((ushort)223, (ushort)UpgradeMask.S282Stoker), ((ushort)224, (ushort)UpgradeMask.BrickArch), ((ushort)225, (ushort)UpgradeMask.BrickArch),
            };
            Multiplayer.Integration.OnFittings(named);
            var right = Spawn(CoalGuid).Car;
            var reused = Spawn(OilGuid).Car;
            var unnamed = Spawn(other).Car;
            var noGuid = MakeCar("LocoS060", "S060-001", "guid-not-parsable");
            var deleted = MakeCar("LocoS060", "S060-002", null);
            var cars = new Dictionary<ushort, TrainCar> { { 221, right }, { 222, reused }, { 223, unnamed }, { 224, noGuid }, { 225, deleted } };
            Multiplayer.Integration.ResolveLateCars(id => cars[id]);
            var asked = new List<ushort>();
            Multiplayer.Integration.ResolveLateCars(id => { asked.Add(id); return null; });
            check(Fittings.EffectiveMask(right) == UpgradeMask.S282Stoker && Fittings.EffectiveMask(reused) == UpgradeMask.S282FeedPump
                  && Fittings.EffectiveMask(unnamed) == UpgradeMask.None && Fittings.HasArch(noGuid) && asked.SequenceEqual(new ushort[] { 225 }),
                "a network ID used again for another locomotive gives it its own GUID's mask, or none the host didn't name, and a deleted one still standing takes nothing");

            // The next word replaces every network ID waited for.
            Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None, new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282Stoker, false)));
            asked.Clear();
            Multiplayer.Integration.ResolveLateCars(id => { asked.Add(id); return null; });
            check(asked.Count == 0, "a network ID waited for goes with the host's next word");
        }

        private static void CheckDeletedAndRespawned(Action<bool, string> check)
        {
            const string owner = "RealisticFiring.AdapterCheck.CarDelete";
            var mpapi = AccessTools.TypeByName("MPAPI.MultiplayerAPI");
            var instance = AccessTools.Field(mpapi, "_instance");
            var oldInstance = instance.GetValue(null);
            var harmony = new Harmony(owner);
            var warnings = new List<string>();
            var ids = new Dictionary<TrainCar, ushort>();
            object Api(string name, object[] args)
            {
                if (name == "TryGetNetId")
                {
                    args[1] = ids.TryGetValue((TrainCar)args[0], out var id) ? id : (ushort)0;
                    return ids.ContainsKey((TrainCar)args[0]);
                }
                if (name == "TryGetObjectFromNetId")
                {
                    args[1] = ids.Where(p => p.Value == (ushort)args[0]).Select(p => p.Key).FirstOrDefault();
                    return args[1] != null;
                }
                return name == "get_IsConnected" ? true : name == "get_IsHost" || name == "get_IsSinglePlayer" ? (object)false : null;
            }
            try
            {
                instance.SetValue(null, Fake.Of("IMultiplayerAPI", Api));
                Multiplayer.DeletedCars.Install(owner, warnings.Add);
                var target = Multiplayer.DeletedCars.Target();
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(PerLocoUpgradesChecks), nameof(InsteadOfNesting)) { priority = Priority.Last });
                var spawner = FormatterServices.GetUninitializedObject(typeof(CarSpawner));
                void Delete(TrainCar car) => target.Invoke(spawner, new object[] { car });

                // Coal on the host, then bought for: the engine standing is still coal, one spawned again with its GUID is oil.
                var results = new List<bool>();
                foreach (var perLoco in new[] { true, false })
                {
                    Fittings.ClearHost();
                    Multiplayer.Integration.OnFittings(Word(perLoco, perLoco ? UpgradeMask.None : UpgradeMask.S282OilBurner,
                        new HostLocomotive(new Guid(CoalGuid), UpgradeMask.S282OilBurner, false), new HostLocomotive(new Guid(OilGuid), UpgradeMask.S282OilBurner, false)));
                    var (standing, standingOil) = Spawn(CoalGuid);
                    Delete(standing);
                    results.Add(!standingOil && Fittings.HostBuiltOil(CoalGuid) == null && Spawn(CoalGuid).Oil);
                    // Another still standing on the host is as it was.
                    results.Add(Fittings.HostBuiltOil(OilGuid) == false && !Spawn(OilGuid).Oil);
                    // Back to coal, the same.
                    Multiplayer.Integration.OnFittings(Word(perLoco, UpgradeMask.None, new HostLocomotive(new Guid(CoalGuid), UpgradeMask.None, true)));
                    var (oil, oilBuilt) = Spawn(CoalGuid);
                    Delete(oil);
                    results.Add(oilBuilt && !Spawn(CoalGuid).Oil);
                }
                check(warnings.Count == 0 && results.All(r => r),
                    "an S282 deleted on a guest leaves nothing of how it was built: one spawned again with its GUID, ahead of the host's word, is built as it is converted now, in either scope"
                    + $" ({string.Join(" ", results)} {string.Join("; ", warnings)})");

                // Named by network ID, spawned and deleted before it was looked for; the network ID is another car's next.
                var bare = Word(true, UpgradeMask.None);
                bare.CarFittings = new[] { ((ushort)221, (ushort)UpgradeMask.BrickArch) };
                Multiplayer.Integration.OnFittings(bare);
                var first = Spawn(CoalGuid).Car;
                ids[first] = 221;
                Fittings.SetCarFromHost(first, UpgradeMask.S282Stoker, hostVersion: 6);
                var had = Fittings.HasStoker(first);
                Delete(first);
                var gone = !Fittings.HasStoker(first);
                ids.Clear();
                var next = Spawn(OilGuid).Car;
                ids[next] = 221;
                Multiplayer.Integration.ResolveLateCars(id => next);
                check(had && gone && !Fittings.HasArch(next),
                    "a car deleted on a guest takes its masks and its network ID's with it, an older host's included");
            }
            finally
            {
                harmony.UnpatchAll(owner);
                Multiplayer.Integration.OnClientStopped();
                instance.SetValue(null, oldInstance);
            }
        }

        private static readonly List<string> sentInOrder = new List<string>();

        private static bool InsteadOfSpawnSend()
        {
            sentInOrder.Add("spawn");
            return false;
        }

        private static bool InsteadOfJoinBatch()
        {
            sentInOrder.Add("batch");
            return false;
        }

        // The host's word goes ahead of a trainset sent to be spawned, on the trainset's own channel.
        private static void CheckFittingsBeforeSpawn(Assembly multiplayer, Action<bool, string> check)
        {
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
            const string owner = "RealisticFiring.AdapterCheck.FittingsBeforeSpawn";
            var integration = typeof(Multiplayer.Integration);
            var mpapi = AccessTools.TypeByName("MPAPI.MultiplayerAPI");
            var instance = AccessTools.Field(mpapi, "_instance");
            var serverField = AccessTools.Field(mpapi, "_server");
            var matched = (System.Collections.IDictionary)integration.GetField("Matched", hidden).GetValue(null);
            var (oldInstance, oldServer) = (instance.GetValue(null), serverField.GetValue(null));
            var harmony = new Harmony(owner);
            var warnings = new List<string>();
            var single = new List<Multiplayer.FittingsPacket>();
            var floorsByApi = new List<uint?>();
            var isHost = true;
            object Api(string name, object[] args)
            {
                switch (name)
                {
                    case "get_IsConnected": return true;
                    case "get_IsHost": return isHost;
                    case "get_IsSinglePlayer": return false;
                    case "get_TICK_RATE": return 24u;
                    case "TryGetNetId": args[1] = (ushort)0; return false;
                    default: return null;
                }
            }
            object Server(string name, object[] args)
            {
                if (name == "SendSerializablePacketToPlayer" && args[0] is Multiplayer.FittingsPacket packet)
                {
                    single.Add(packet);
                    sentInOrder.Add("unordered");
                }
                if (name == "SendSerializablePacketToPlayer" && args[0] is Multiplayer.SnapshotFloorPacket floor)
                {
                    floorsByApi.Add(floor.Sequence);
                    sentInOrder.Add("unordered");
                }
                return null;
            }
            try
            {
                instance.SetValue(null, Fake.Of("IMultiplayerAPI", Api));
                serverField.SetValue(null, Fake.Of("IServer", Server));
                Fittings.ClearHost();
                Main.Settings.UpgradeScope = UpgradeScope.PerLocomotive;
                Main.Settings.S282OilBurner = UpgradeRule.BuyInCareer;
                Fittings.LoadLocalForTests(UpgradeMask.None);
                integration.GetMethod("ForgetFittingsSent", hidden).Invoke(null, null);
                // No snapshot sent yet: nothing to say of them.
                integration.GetField("hasSnapshotsSent", hidden).SetValue(null, false);
                sentInOrder.Clear();
                Multiplayer.FittingsBeforeSpawn.Install(owner, warnings.Add);
                var bound = Multiplayer.FittingsBeforeSpawn.Bind();
                var target = Multiplayer.FittingsBeforeSpawn.Target();
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(PerLocoUpgradesChecks), nameof(InsteadOfSpawnSend)) { priority = Priority.Last });

                // The installed mod's own send, as far as its transport.
                var server = FormatterServices.GetUninitializedObject(target.DeclaringType);
                foreach (var name in new[] { "netPacketProcessor", "cachedWriter" })
                {
                    var field = AccessTools.Field(target.DeclaringType, name);
                    field.SetValue(server, Activator.CreateInstance(field.FieldType));
                }
                byte[] bytes = null;
                var onWire = new List<byte[]>();
                object Peer(string name, object[] args)
                {
                    if (name != "Send")
                        return null;
                    sentInOrder.Add(args[1].ToString());
                    bytes = (byte[])AccessTools.Method(args[0].GetType(), "CopyData").Invoke(args[0], null);
                    onWire.Add(bytes);
                    return null;
                }
                var playerType = multiplayer.GetType("Multiplayer.API.ServerPlayerWrapper", true);
                var player = FormatterServices.GetUninitializedObject(playerType);
                var serverPlayer = AccessTools.Field(playerType, "_serverPlayer");
                var inner = FormatterServices.GetUninitializedObject(serverPlayer.FieldType);
                AccessTools.PropertySetter(serverPlayer.FieldType, "Peer").Invoke(inner, new[] { Fake.Of(AccessTools.PropertyGetter(serverPlayer.FieldType, "Peer").ReturnType, Peer) });
                serverPlayer.SetValue(player, inner);

                var wagon = MakeCar("BoxcarBrown", "BX-1", "5d5d5d5d-5555-4555-8555-555555555555");
                var (engine, engineOil) = Spawn(CoalGuid);
                void SendSpawn(bool everyone, params TrainCar[] cars) => target.Invoke(server, new object[] { cars.ToList(), false, everyone, null });
                Multiplayer.FittingsPacket Sent()
                {
                    var last = (HostLocomotive[])integration.GetField("lastLocomotives", hidden).GetValue(null);
                    return new Multiplayer.FittingsPacket { Locomotives = last ?? new HostLocomotive[0] };
                }
                bool Took(params string[] expected)
                {
                    var same = sentInOrder.SequenceEqual(expected);
                    if (!same)
                        warnings.Add($"sent {string.Join(", ", sentInOrder)}, not {string.Join(", ", expected)}");
                    sentInOrder.Clear();
                    return same;
                }

                SendSpawn(true, wagon, engine);
                var nobody = Took("spawn");
                matched[(byte)7] = player;
                SendSpawn(true, wagon);
                var noLocomotive = Took("spawn");
                SendSpawn(true, wagon, engine);
                var ahead = Took("ReliableOrdered", "spawn") && Sent().Locomotives.Any(l => l.Guid == new Guid(CoalGuid) && l.BuiltOil == false && l.Mask == UpgradeMask.None);

                // Deleted, bought for, and back under its GUID: its new word is ahead of the new car.
                Fittings.LoadLocalForTests(UpgradeMask.None, new[] { new KeyValuePair<string, UpgradeMask>(CoalGuid, UpgradeMask.S282OilBurner) });
                engine.logicCar = null;
                var (again, againOil) = Spawn(CoalGuid);
                SendSpawn(true, again);
                var respawned = Took("ReliableOrdered", "spawn") && againOil && !engineOil
                    && Sent().Locomotives.Any(l => l.Guid == new Guid(CoalGuid) && l.BuiltOil == true && (l.Mask & UpgradeMask.S282OilBurner) != 0);
                // As the Multiplayer mod's own wrapper, what it sent to the guest reads back.
                var text = bytes != null ? BitConverter.ToString(bytes) : "";
                var carries = text.Contains(BitConverter.ToString(new Guid(CoalGuid).ToByteArray()));

                // To one guest that joins: nothing new to say, then something.
                SendSpawn(false, again);
                var joinQuiet = Took("spawn");
                Fittings.Changed();
                SendSpawn(false, again);
                var joinTold = Took("ReliableOrdered", "spawn");
                // New in the world: always said, though nothing differs from the last word.
                SendSpawn(true, again);
                var always = Took("ReliableOrdered", "spawn");
                var engine2 = Spawn(OilGuid).Car;

                // More locomotives out than a packet carries: in parts, all ahead of the set, which is named first, and once each.
                var knownCars = (List<WeakReference<TrainCar>>)AccessTools.Field(typeof(EngineSteamPath), "KnownCars").GetValue(null);
                var many = Enumerable.Range(1, HostLocomotives.Max + 60).Select(i => MakeCar("LocoS060", "S060-" + i, new Guid(i, 0, 0, new byte[8]).ToString())).ToList();
                bool crowded;
                var mpSettings = AccessTools.Field(multiplayer.GetType("Multiplayer.Multiplayer", true), "Settings");
                var oldMpSettings = mpSettings.GetValue(null);
                try
                {
                    knownCars.AddRange(many.Select(c => new WeakReference<TrainCar>(c)));
                    knownCars.Add(new WeakReference<TrainCar>(again));
                    // Past 1 KB the installed mod compresses, and looks at its settings to log it.
                    mpSettings.SetValue(null, FormatterServices.GetUninitializedObject(mpSettings.FieldType));
                    SendSpawn(true, wagon, again, many[many.Count - 1]);
                    var carried = Sent().Locomotives;
                    crowded = Took("ReliableOrdered", "ReliableOrdered", "spawn") && carried.Length > HostLocomotives.Max
                        && carried[0].Guid == new Guid(CoalGuid) && carried[0].BuiltOil == true && carried[1].Guid == new Guid(many.Count, 0, 0, new byte[8])
                        && carried.Select(l => l.Guid).Distinct().Count() == carried.Length;
                    // To one that joins, nothing changed: every one of them was in the last word, so none is said again.
                    SendSpawn(false, many[many.Count - 2]);
                    SendSpawn(false, many[0], many[1]);
                    SendSpawn(false, again);
                    crowded &= Took("spawn", "spawn", "spawn");
                    Fittings.Changed();
                    SendSpawn(false, many[0]);
                    crowded &= Took("ReliableOrdered", "ReliableOrdered", "spawn");
                }
                finally
                {
                    knownCars.RemoveAll(w => !w.TryGetTarget(out var c) || many.Contains(c) || c == again);
                    mpSettings.SetValue(null, oldMpSettings);
                    GC.KeepAlive(many);
                }
                SendSpawn(true, again);
                Took("ReliableOrdered", "spawn");
                // Named in another order, the same locomotives are no change.
                SendSpawn(true, engine2, again);
                Took("ReliableOrdered", "spawn");
                SendSpawn(false, again, engine2);
                var sameAnyOrder = Took("spawn");

                // A guest whose connection can't be found is told by the API.
                matched[(byte)7] = null;
                SendSpawn(true, again);
                var fallback = Took("unordered", "spawn") && single.Count == 1;

                // Periodic SendFittings also sends in order through ServerAPIProvider, preventing unordered overtaking.
                matched[(byte)7] = player;
                var providerType = multiplayer.GetType("Multiplayer.API.ServerAPIProvider", true);
                var provider = FormatterServices.GetUninitializedObject(providerType);
                AccessTools.Field(providerType, "server").SetValue(provider, server);
                serverField.SetValue(null, provider);
                Fittings.Changed();
                integration.GetMethod("SendFittings", hidden).Invoke(null, new object[] { 100u });
                var periodicOrdered = Took("ReliableOrdered");

                // A joining guest requesting ReadyForTrainSets gets fittings in order BEFORE a downstream batch prefix (MP-3).
                var loadStateTarget = Multiplayer.FittingsBeforeSpawn.LoadStateTarget();
                var batchRecorded = false;
                if (loadStateTarget != null)
                {
                    harmony.Patch(loadStateTarget, prefix: new HarmonyMethod(typeof(PerLocoUpgradesChecks), nameof(InsteadOfJoinBatch)));
                    var pktType = loadStateTarget.GetParameters()[0].ParameterType;
                    var pkt = Activator.CreateInstance(pktType);
                    var stateProp = AccessTools.Property(pktType, "LoadState");
                    stateProp.SetValue(pkt, Enum.Parse(stateProp.PropertyType, "ReadyForTrainSets"));
                    var guestPeer = AccessTools.PropertyGetter(playerType, "Peer").Invoke(player, null);
                    loadStateTarget.Invoke(server, new[] { pkt, guestPeer });
                    batchRecorded = Took("ReliableOrdered", "ReliableOrdered", "batch");
                }
                var most = Enumerable.Range(1, HostLocomotives.Max + 1).Select(i => new Guid(i, 7, 0, new byte[8]).ToString()).ToList();
                var bulk = new List<string>();
                try
                {
                    mpSettings.SetValue(null, FormatterServices.GetUninitializedObject(mpSettings.FieldType));
                    foreach (var oddOil in new[] { true, false })
                        bulk.Add(FittingsPartsChecks.CheckBulkJoin(multiplayer, oddOil, most, knownCars, onWire, e => Took(e), (everyone, set) => SendSpawn(everyone, set), () =>
                        {
                            if (loadStateTarget == null)
                                return;
                            var packet = Activator.CreateInstance(loadStateTarget.GetParameters()[0].ParameterType);
                            var state = AccessTools.Property(packet.GetType(), "LoadState");
                            state.SetValue(packet, Enum.Parse(state.PropertyType, "ReadyForTrainSets"));
                            loadStateTarget.Invoke(server, new[] { packet, AccessTools.PropertyGetter(playerType, "Peer").Invoke(player, null) });
                        }, tick => integration.GetMethod("SendFittings", hidden).Invoke(null, new object[] { tick }), host => isHost = host));
                }
                finally
                {
                    mpSettings.SetValue(null, oldMpSettings);
                }
                check(bulk.All(b => b == ""),
                    $"a fleet of {most.Count} S282s is told whole, in order, before a bulk join's trainsets, one spawning set's, the twice-a-second look's and a hello's: the last, built otherwise than the fleet, is built so on the guest, "
                    + "and an unchanged fleet past a packet is not told again at each set (" + string.Join("; ", bulk) + ")");
                serverField.SetValue(null, Fake.Of("IServer", Server));

                // How far the snapshots count, ahead of any set, once to a guest for each count: a wagon's, a caboose's, whatever is on them yet.
                Multiplayer.SnapshotFloorPacket Floor(int index = 0)
                {
                    var wrapperType = multiplayer.GetType("Multiplayer.API.ExternalSerializablePacketWrapper`1", true).MakeGenericType(typeof(Multiplayer.SnapshotFloorPacket));
                    var read = AccessTools.Method(wrapperType, "Deserialize");
                    var reader = Activator.CreateInstance(read.GetParameters()[0].ParameterType, onWire[index]);
                    AccessTools.Method(reader.GetType(), "GetULong", Type.EmptyTypes).Invoke(reader, null);
                    var wrapper = Activator.CreateInstance(wrapperType);
                    read.Invoke(wrapper, new[] { reader });
                    onWire.Clear();
                    return (Multiplayer.SnapshotFloorPacket)AccessTools.Property(wrapperType, "Packet").GetValue(wrapper);
                }
                Multiplayer.SessionSettingsPacket ReadSessionSettings(int index = 0)
                {
                    var wrapperType = multiplayer.GetType("Multiplayer.API.ExternalSerializablePacketWrapper`1", true).MakeGenericType(typeof(Multiplayer.SessionSettingsPacket));
                    var read = AccessTools.Method(wrapperType, "Deserialize");
                    var reader = Activator.CreateInstance(read.GetParameters()[0].ParameterType, onWire[index]);
                    AccessTools.Method(reader.GetType(), "GetULong", Type.EmptyTypes).Invoke(reader, null);
                    var wrapper = Activator.CreateInstance(wrapperType);
                    read.Invoke(wrapper, new[] { reader });
                    return (Multiplayer.SessionSettingsPacket)AccessTools.Property(wrapperType, "Packet").GetValue(wrapper);
                }
                uint Snapshot() => Multiplayer.Integration.NextSnapshot(221, Guid.Empty, new byte[1]).Sequence;
                var caboose = MakeCar("CarCabooseRed", "CAB-1", "6e6e6e6e-6666-4666-8666-666666666666");
                var floors = new List<bool>();
                onWire.Clear();
                SendSpawn(true, caboose);
                floors.Add(Took("spawn") && onWire.Count == 0);
                var count = Snapshot();
                SendSpawn(true, caboose);
                floors.Add(Took("ReliableOrdered", "spawn") && Floor().Sequence == count);
                SendSpawn(true, caboose);
                SendSpawn(false, wagon);
                floors.Add(Took("spawn", "spawn"));
                Snapshot();
                count = Snapshot();
                SendSpawn(false, wagon);
                floors.Add(Took("ReliableOrdered", "spawn") && Floor().Sequence == count);
                // Ahead of a locomotive's own word, and of a bulk join's batch.
                count = Snapshot();
                SendSpawn(true, again);
                floors.Add(Took("ReliableOrdered", "ReliableOrdered", "spawn") && Floor().Sequence == count);
                if (loadStateTarget != null)
                {
                    count = Snapshot();
                    var ready = Activator.CreateInstance(loadStateTarget.GetParameters()[0].ParameterType);
                    var state = AccessTools.Property(ready.GetType(), "LoadState");
                    state.SetValue(ready, Enum.Parse(state.PropertyType, "ReadyForTrainSets"));
                    loadStateTarget.Invoke(server, new[] { ready, AccessTools.PropertyGetter(playerType, "Peer").Invoke(player, null) });
                    var gotSettings = ReadSessionSettings(0);
                    floors.Add(Took("ReliableOrdered", "ReliableOrdered", "ReliableOrdered", "batch")
                        && gotSettings.Valid
                        && gotSettings.Settings == Multiplayer.Integration.CurrentHostGameplaySettings()
                        && Floor(1).Sequence == count);
                }
                // The count past its wrap: 0 is a count as any other, and not none.
                integration.GetField("snapshotsSent", hidden).SetValue(null, uint.MaxValue);
                count = Snapshot();
                SendSpawn(true, caboose);
                floors.Add(count == 0 && Took("ReliableOrdered", "spawn") && Floor().Sequence == 0u);
                // Another guest, or that one again, is told afresh; one that can't be sent to in order, by the API.
                integration.GetMethod("ForgetFittingsSent", hidden).Invoke(null, null);
                matched[(byte)7] = player;
                SendSpawn(true, caboose);
                floors.Add(Took("ReliableOrdered", "spawn") && Floor().Sequence == 0u);
                matched[(byte)8] = null;
                floorsByApi.Clear();
                SendSpawn(true, caboose);
                floors.Add(Took("unordered", "spawn") && floorsByApi.SequenceEqual(new uint?[] { 0u }));
                // An unordered fallback must not suppress the next ordered send once the ordered route is available again.
                matched[(byte)8] = player;
                SendSpawn(true, caboose);
                floors.Add(Took("ReliableOrdered", "spawn") && Floor().Sequence == 0u);
                SendSpawn(true, caboose);
                floors.Add(Took("spawn"));
                matched.Remove((byte)8);
                check(floors.All(f => f), $"the host tells its guests how far its snapshots count, in order, ahead of any set it sends and of a bulk join's, and only when there is more to tell ({string.Join(" ", floors)} {string.Join("; ", warnings)})");

                isHost = false;
                SendSpawn(true, again);
                var guest = Took("spawn");
                check(warnings.Count == 0 && bound && nobody && noLocomotive && ahead && respawned && carries && joinQuiet && joinTold && always && crowded && sameAnyOrder && fallback && periodicOrdered && batchRecorded && guest,
                    "the host tells its guests how a locomotive is built ahead of sending it to be spawned (including periodic sends and ReadyForTrainSets join batches), in order with it through the installed Multiplayer's own send"
                    + $" ({bound} {nobody} {noLocomotive} {ahead} {respawned} {carries} {joinQuiet} {joinTold} {always} {crowded} {sameAnyOrder} {fallback} {periodicOrdered} {batchRecorded} {guest} {string.Join("; ", warnings)})");
            }
            finally
            {
                harmony.UnpatchAll(owner);
                integration.GetMethod("ForgetFittingsSent", hidden).Invoke(null, null);
                instance.SetValue(null, oldInstance);
                serverField.SetValue(null, oldServer);
                ForgetSpawning();
            }
        }

        // A Multiplayer API interface answered by a function: its types are the add-on's alone here.
        internal sealed class Fake : RealProxy
        {
            private readonly Func<string, object[], object> answer;

            private Fake(Type type, Func<string, object[], object> answer)
                : base(type)
            {
                this.answer = answer;
            }

            internal static object Of(string type, Func<string, object[], object> answer) => Of(AccessTools.TypeByName("MPAPI.Interfaces." + type), answer);

            internal static object Of(Type type, Func<string, object[], object> answer) => new Fake(type, answer).GetTransparentProxy();

            public override IMessage Invoke(IMessage message)
            {
                var call = (IMethodCallMessage)message;
                return new ReturnMessage(answer(call.MethodName, call.Args), call.Args, call.ArgCount, call.LogicalCallContext, call);
            }
        }

        private static void CheckFittingsSent(Action<bool, string> check)
        {
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
            var integration = typeof(Multiplayer.Integration);
            var mpapi = AccessTools.TypeByName("MPAPI.MultiplayerAPI");
            var instance = AccessTools.Field(mpapi, "_instance");
            var serverField = AccessTools.Field(mpapi, "_server");
            var clientField = AccessTools.Field(mpapi, "_client");
            var modField = integration.GetField("mod", hidden);
            var matched = (System.Collections.IDictionary)integration.GetField("Matched", hidden).GetValue(null);
            var (oldInstance, oldServer, oldClient, oldMod) = (instance.GetValue(null), serverField.GetValue(null), clientField.GetValue(null), modField.GetValue(null));
            var isHost = true;
            var sent = new List<Multiplayer.FittingsPacket>();
            var blocks = new List<string>();
            var hellos = 0;
            var failHellos = false;
            var now = 5000.0;
            var joinClock = Multiplayer.Integration.JoinClock;
            object Api(string name, object[] args)
            {
                switch (name)
                {
                    case "get_IsConnected": return true;
                    case "get_IsHost": return isHost;
                    case "get_IsSinglePlayer": return false;
                    case "get_TICK_RATE": return 24u;
                    case "get_CurrentTick": return 0u;
                    case "TryGetNetId": args[1] = (ushort)0; return false;
                    case "TryGetObjectFromNetId": args[1] = null; return false;
                    default: return null;
                }
            }
            object Server(string name, object[] args)
            {
                if (name == "SendSerializablePacketToPlayer" && args[0] is Multiplayer.FittingsPacket packet)
                    sent.Add(packet);
                return null;
            }
            object Client(string name, object[] args)
            {
                if (name == "RegisterReadyBlock" || name == "CancelReadyBlock")
                    blocks.Add(name);
                else if (name == "SendSerializablePacketToServer")
                {
                    hellos++;
                    if (failHellos)
                        throw new InvalidOperationException("no server to send to");
                }
                return name == "get_IsConnected" ? (object)true : null;
            }
            try
            {
                instance.SetValue(null, Fake.Of("IMultiplayerAPI", Api));
                serverField.SetValue(null, Fake.Of("IServer", Server));
                modField.SetValue(null, new UnityModManagerNet.UnityModManager.ModEntry(
                    new UnityModManagerNet.UnityModManager.ModInfo { Id = "RealisticFiring", DisplayName = "Realistic Firing", Version = "1.0.0" }, ""));
                void Send(uint tick) => integration.GetMethod("SendFittings", hidden).Invoke(null, new object[] { tick });

                integration.GetMethod("ForgetFittingsSent", hidden).Invoke(null, null);
                Fittings.ClearHost();
                Main.Settings.S282OilBurner = UpgradeRule.NeverFitted;
                Send(1);
                var nobody = sent.Count == 0;
                matched[(byte)7] = null;
                Send(2);
                var first = sent.Count == 1 && !sent[0].OilBurner;
                Send(100);
                var unchanged = sent.Count == 1;
                // The rule turned without Fittings.Version: the flag alone is a change.
                var version = Fittings.Version;
                var stateBefore = Multiplayer.Integration.FittingsState();
                Main.Settings.S282OilBurner = UpgradeRule.AlwaysFitted;
                var stateAfter = Multiplayer.Integration.FittingsState();
                Send(101);
                var oil = sent.Count == 2 && sent[1].OilBurner && Fittings.Version == version && sent[1].Seq != sent[0].Seq;
                Main.Settings.S282OilBurner = UpgradeRule.NeverFitted;
                Send(102);
                var back = sent.Count == 3 && !sent[2].OilBurner && Fittings.Version == version;
                check(nobody && first && unchanged && !stateBefore.Equals(stateAfter) && oil && back,
                    "the S282's conversion to oil turned on or off is sent to the guests though Fittings.Version stands, once each, and to nobody before a guest has answered");

                // A locomotive come since: told of with nothing else changed.
                Main.Settings.UpgradeScope = UpgradeScope.PerLocomotive;
                Send(103);
                var scope = sent.Count == 4 && sent[3].PerLocomotive && sent[3].Locomotives.Length == sent[2].Locomotives.Length;
                var heldVersion = Fittings.Version;
                Fittings.LoadLocalForTests(UpgradeMask.None, new[] { new KeyValuePair<string, UpgradeMask>(OilGuid, UpgradeMask.S282Stoker) });
                AccessTools.PropertySetter(typeof(Fittings), nameof(Fittings.Version)).Invoke(null, new object[] { heldVersion });
                Send(104);
                var throttled = sent.Count == 4;
                Send(200);
                var told = sent.Count == 5 && sent[4].Locomotives.Any(l => l.Guid == new Guid(OilGuid) && (l.Mask & UpgradeMask.S282Stoker) != 0 && l.BuiltOil == null);
                Send(300);
                check(scope && throttled && told && sent.Count == 5,
                    "a change to the host's locomotives alone reaches the guests at the next look, one not out on the host by its GUID");

                // A guest's loading waits for the first fittings; the hello is sent until they come.
                isHost = false;
                serverField.SetValue(null, null);
                var client = Fake.Of("IClient", Client);
                clientField.SetValue(null, client);
                Multiplayer.Integration.JoinClock = () => now;
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                // The mod's tick never comes: another mod threw in api.OnTick ahead of it. The mod manager's update alone.
                var entry = (UnityModManagerNet.UnityModManager.ModEntry)modField.GetValue(null);
                void Frames(double seconds, bool ticks = false)
                {
                    for (var until = now + seconds; now < until - 1e-6;)
                    {
                        now += 0.05;
                        if (ticks)
                            integration.GetMethod("OnTick", hidden).Invoke(null, new object[] { 1u });
                        entry.OnUpdate?.Invoke(entry, 0.05f);
                        if (ticks)
                            integration.GetMethod("OnTick", hidden).Invoke(null, new object[] { 1u });
                    }
                }
                ushort settingsSeq = 0;
                Multiplayer.SessionSettingsPacket HostSettingsPacket() => new Multiplayer.SessionSettingsPacket
                {
                    Settings = Multiplayer.Integration.CurrentHostGameplaySettings(),
                    Seq = ++settingsSeq,
                };
                Frames(0.1);
                var once = hellos == 1;
                Frames(3.1);
                var again = hellos == 2;
                var blocked = blocks.SequenceEqual(new[] { "RegisterReadyBlock" });
                // Fittings alone (without host session settings) must NOT release the ready block.
                Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None));
                var heldForSettings = blocks.SequenceEqual(new[] { "RegisterReadyBlock" });
                // Invalid session settings must NOT release the ready block either.
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Valid = false, Seq = ++settingsSeq });
                heldForSettings &= blocks.SequenceEqual(new[] { "RegisterReadyBlock" });
                Multiplayer.Integration.OnSessionSettings(HostSettingsPacket());
                Frames(10);
                var released = heldForSettings && blocks.SequenceEqual(new[] { "RegisterReadyBlock", "CancelReadyBlock" }) && hellos == 2 && entry.OnUpdate == null;
                Multiplayer.Integration.OnFittings(Word(true, UpgradeMask.None));
                Multiplayer.Integration.OnSessionSettings(HostSettingsPacket());
                var releasedOnce = blocks.Count == 2;

                // Reverse order: session settings arriving BEFORE fittings still waits for fittings (and all its parts).
                blocks.Clear();
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                Multiplayer.Integration.OnSessionSettings(HostSettingsPacket());
                var heldForFittings = blocks.SequenceEqual(new[] { "RegisterReadyBlock" });
                var inParts = Word(true, UpgradeMask.None, Enumerable.Range(1, 2 * HostLocomotives.Max + 1)
                    .Select(i => new HostLocomotive(new Guid(i, 5, 0, new byte[8]), UpgradeMask.None, true)).ToArray()).Split();
                Multiplayer.Integration.OnFittings(inParts[0]);
                Multiplayer.Integration.OnFittings(inParts[1]);
                Frames(1);
                var partHeld = heldForFittings && inParts.Length == 3 && blocks.SequenceEqual(new[] { "RegisterReadyBlock" });
                Multiplayer.Integration.OnFittings(inParts[2]);
                var partReleased = blocks.SequenceEqual(new[] { "RegisterReadyBlock", "CancelReadyBlock" })
                    && Fittings.HostBuiltOil(new Guid(2 * HostLocomotives.Max + 1, 5, 0, new byte[8]).ToString()) == true;
                // One that never comes whole ends with the 30 s, as none does.
                blocks.Clear();
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                Multiplayer.Integration.OnSessionSettings(HostSettingsPacket());
                inParts = Word(true, UpgradeMask.None, Enumerable.Range(1, 2 * HostLocomotives.Max + 1)
                    .Select(i => new HostLocomotive(new Guid(i, 5, 0, new byte[8]), UpgradeMask.None, true)).ToArray()).Split();
                Multiplayer.Integration.OnFittings(inParts[0]);
                Frames(29.8);
                partHeld &= blocks.Count == 1;
                Frames(0.5);
                check(partHeld && partReleased && blocks.Count == 2,
                    $"a guest's cars wait for both host session settings and every part of the host's first fittings word, at most 30 s ({partHeld} {partReleased} {blocks.Count})");

                blocks.Clear();
                hellos = 0;
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                Frames(29.8);
                var waiting = blocks.Count == 1 && hellos == 10;
                Frames(0.5);
                var overdue = blocks.SequenceEqual(new[] { "RegisterReadyBlock", "CancelReadyBlock" });
                Frames(30);
                var bounded = hellos == 10 && blocks.Count == 2 && entry.OnUpdate == null;

                // Both running: one clock, so no hello twice. And the tick alone, as before.
                blocks.Clear();
                hellos = 0;
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                Frames(8.9, ticks: true);
                var noDoubles = hellos == 3 && blocks.Count == 1;
                entry.OnUpdate = null;
                for (var i = 0; i < 220; i++)
                {
                    now += 0.1;
                    integration.GetMethod("OnTick", hidden).Invoke(null, new object[] { 1u });
                }
                var tickAlone = hellos == 10 && blocks.Count == 2;

                // A hello that can't be sent doesn't keep the loading waiting, and a scene's long frame doesn't end the wait.
                blocks.Clear();
                hellos = 0;
                failHellos = true;
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                now += 60;
                entry.OnUpdate?.Invoke(entry, 60f);
                var longFrame = blocks.Count == 1;
                Frames(30);
                failHellos = false;
                var despite = blocks.Count == 2 && hellos == 10;

                // Each session has its own.
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                var onePump = entry.OnUpdate != null && entry.OnUpdate.GetInvocationList().Length == 1;
                Multiplayer.Integration.OnClientStopped();
                var pumpStopped = entry.OnUpdate == null;

                blocks.Clear();
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                Multiplayer.Integration.OnClientStopped();
                var stopped = blocks.SequenceEqual(new[] { "RegisterReadyBlock", "CancelReadyBlock" });
                var expects = PatchProcessor.GetOriginalInstructions(integration.GetMethod("OnClientStarted", hidden)).Any(i => (i.operand as MethodInfo)?.Name == "ExpectHost");
                isHost = true;
                blocks.Clear();
                integration.GetMethod("ExpectHost", hidden).Invoke(null, new[] { client });
                check(expects && once && again && blocked && released && releasedOnce && waiting && overdue && bounded && stopped && blocks.Count == 0,
                    "a guest's cars wait for the host's fittings, at most 30 s, its hello sent again until they come (ten at most), though the Multiplayer mod's tick never reaches this one; the wait ends with the session, and the host's own client never waits"
                    + $" ({expects} {once} {again} {blocked} {released} {releasedOnce} {waiting} {overdue} {bounded} {stopped} {blocks.Count})");
                check(noDoubles && tickAlone && longFrame && despite && onePump && pumpStopped,
                    "the tick and the mod manager's update share the wait: no hello twice, either alone enough, a hello that can't be sent or a scene's long frame no matter, and nothing left running when it ends"
                    + $" ({noDoubles} {tickAlone} {longFrame} {despite} {onePump} {pumpStopped})");
            }
            finally
            {
                isHost = false;
                Multiplayer.Integration.OnClientStopped();
                Multiplayer.Integration.JoinClock = joinClock;
                integration.GetMethod("ForgetFittingsSent", hidden).Invoke(null, null);
                instance.SetValue(null, oldInstance);
                serverField.SetValue(null, oldServer);
                clientField.SetValue(null, oldClient);
                modField.SetValue(null, oldMod);
            }
        }

        private static void CheckJsonSaveMigration(Action<bool, string> check)
        {
            // 1. Legacy save with fleet-wide flags only + an unknown key.
            var legacy = new JObject
            {
                ["brickArch"] = true,
                ["s282Stoker"] = true,
                ["futureFeature"] = 42,
            };
            var ledger = new UpgradeLedger();
            Fittings.ReadJson(legacy, ledger);
            check(ledger.FleetBought == (UpgradeMask.BrickArch | UpgradeMask.S282Stoker)
                  && ledger.LocomotiveBought.Count == 0,
                "a legacy fleet-wide upgrades save loads cleanly with no per-locomotive entries");

            // 2. Prior fleet-wide purchases stay fitted in PerLocomotive mode and are not duplicated;
            //    new per-locomotive purchases apply only to their own GUID and round-trip alongside legacy flags.
            var duplicateFleetBuy = ledger.Buy(UpgradeMask.BrickArch, UpgradeScope.PerLocomotive, "guid-s282-042");
            ledger.Buy(UpgradeMask.OverFireJets, UpgradeScope.PerLocomotive, "guid-s282-042");
            ledger.Buy(UpgradeMask.S282Booster, UpgradeScope.PerLocomotive, "guid-s282-042");
            ledger.Buy(UpgradeMask.SniftingValves, UpgradeScope.PerLocomotive, "guid-s060-011");

            var saved = Fittings.WriteJson(legacy, ledger);
            var reloaded = new UpgradeLedger();
            Fittings.ReadJson(saved, reloaded);
            check(!duplicateFleetBuy
                  && saved["futureFeature"]?.Value<int>() == 42
                  && reloaded.FleetBought == (UpgradeMask.BrickArch | UpgradeMask.S282Stoker)
                  && reloaded.LocomotiveBought.Count == 2
                  && reloaded.LocomotiveBought["guid-s282-042"] == (UpgradeMask.OverFireJets | UpgradeMask.S282Booster)
                  && reloaded.LocomotiveBought["guid-s060-011"] == UpgradeMask.SniftingValves
                  && reloaded.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, "guid-s282-042")
                     == (UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.S282Stoker | UpgradeMask.S282Booster)
                  && reloaded.Resolve(UpgradeRulesSet.Default, UpgradeScope.PerLocomotive, inCareer: true, "guid-s060-011")
                     == (UpgradeMask.BrickArch | UpgradeMask.S282Stoker | UpgradeMask.SniftingValves),
                "per-locomotive upgrades save alongside legacy fleet-wide flags and unknown keys, keep prior fleet purchases fitted, and round-trip cleanly");

            // 3. Lenient booleans (hand-edited saves) are read cleanly, while malformed entries are skipped without throwing.
            var lenientAndMalformed = new JObject
            {
                ["brickArch"] = "not-a-bool",
                ["overFireJets"] = "true",
                ["s282Stoker"] = 1,
                ["s282FeedPump"] = 0,
                ["s282Booster"] = "false",
                ["sniftingValves"] = JValue.CreateNull(),
                ["driftingValve"] = new JObject(),
                ["byPassValves"] = new JArray(),
                ["locomotives"] = new JObject
                {
                    ["bad-entry"] = "wrong",
                    ["good-loco"] = new JObject
                    {
                        ["automaticFireDoor"] = "True",
                        ["driftingValve"] = 1,
                        ["s282Stoker"] = "nope",
                    },
                },
            };
            var safe = new UpgradeLedger();
            Fittings.ReadJson(lenientAndMalformed, safe);
            check(safe.FleetBought == (UpgradeMask.OverFireJets | UpgradeMask.S282Stoker)
                  && safe.LocomotiveBought.Count == 1
                  && safe.LocomotiveBought["good-loco"] == (UpgradeMask.AutomaticFireDoor | UpgradeMask.DriftingValve),
                "lenient hand-edited boolean tokens are accepted while malformed save entries are skipped without throwing");
        }

        private static void CheckPerCarResolutionAndHostSync(Action<bool, string> check)
        {
            var prevSettings = Main.Settings;
            try
            {
                Main.Settings = new Settings { UpgradeScope = UpgradeScope.PerLocomotive };

                var unnumbered = MakeCar("LocoS282A", null, null);
                var carA = MakeCar("LocoS282A", "S282-042", "guid-car-a");
                var carB = MakeCar("LocoS060", "S060-012", "guid-car-b");

                check(Fittings.CarGuidOf(unnumbered) == null && Fittings.CarGuidOf(carA) == "guid-car-a" && Fittings.CarGuidOf(carB) == "guid-car-b",
                    "CarGuidOf returns null before logicCar is assigned and the persistent carGuid once assigned");

                // Host per-locomotive authority: Car A has Arch+Jets+Stoker+FeedPump+Booster, Car B has AutoFireDoor+Snifting+ByPass.
                Fittings.ClearHost();
                Fittings.HostPerLocomotive = true;
                Fittings.ApplyHostPerCar(new[]
                {
                    (carA, UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.S282Stoker | UpgradeMask.S282FeedPump | UpgradeMask.S282Booster),
                    // Jets set without Arch on Car B: prerequisite enforcement must clear Jets on Car B.
                    (carB, UpgradeMask.OverFireJets | UpgradeMask.AutomaticFireDoor | UpgradeMask.SniftingValves | UpgradeMask.ByPassValves),
                }, hostVersion: 10, replaceAll: true);

                var carAOk = Fittings.HasArch(carA) && Fittings.HasJets(carA) && Fittings.HasStoker(carA)
                    && Fittings.HasFeedPump(carA) && Fittings.HasBooster(carA)
                    && !Fittings.HasAutoFireDoor(carA) && !Fittings.HasSnifting(carA) && !Fittings.HasDriftingValve(carA) && !Fittings.HasByPass(carA);
                var carBOk = !Fittings.HasArch(carB) && !Fittings.HasJets(carB) && !Fittings.HasStoker(carB)
                    && Fittings.HasAutoFireDoor(carB) && Fittings.HasSnifting(carB) && Fittings.HasByPass(carB) && !Fittings.HasDriftingValve(carB);
                var consumersOk = !DriftingFittings.Snifting(carA) && DriftingFittings.Snifting(carB)
                    && !DriftingFittings.ByPass(carA) && DriftingFittings.ByPass(carB)
                    && !AutoFireDoorFit.Has(carA) && AutoFireDoorFit.Has(carB);
                check(carAOk && carBOk && consumersOk,
                    "per-locomotive host masks resolve independently per TrainCar across Fittings, DriftingFittings, and AutoFireDoorFit, enforcing the arch prerequisite per car");

                // Two RealisticFireboxes on distinct S282s refit independently, and a firebox built before logicCar assignment refits as soon as logicCar arrives.
                var def = new LocoSim.Definitions.FireboxDefinition { ID = "firebox" };
                var boxA = new RealisticFirebox(def, carA);
                var boxB = new RealisticFirebox(def, carB);
                var lateCar = MakeCar("LocoS282A", null, null);
                var boxLate = new RealisticFirebox(def, lateCar);
                var beforeLateLogic = !boxLate.ArchFitted;
                var lateLogic = (Car)FormatterServices.GetUninitializedObject(typeof(Car));
                AccessTools.Field(typeof(Car), "carGuid").SetValue(lateLogic, "guid-late");
                AccessTools.Field(typeof(Car), "ID").SetValue(lateLogic, "S282-099");
                lateCar.logicCar = lateLogic;
                Fittings.SetCarFromHost(lateCar, UpgradeMask.BrickArch | UpgradeMask.OverFireJets, hostVersion: 10);
                boxA.RefreshFittings();
                boxB.RefreshFittings();
                boxLate.RefreshFittings();
                check(boxA.ArchFitted && boxA.JetsFitted && !boxB.ArchFitted && !boxB.JetsFitted
                      && beforeLateLogic && boxLate.ArchFitted && boxLate.JetsFitted,
                    "RealisticFirebox refits ArchFitted and JetsFitted independently per TrainCar and picks up upgrades once logicCar is assigned");

                // RealisticBooster and RealisticStoker evaluate Fitted per TrainCar.
                var carS282B = MakeCar("LocoS282A", "S282-088", "guid-s282-b");
                Fittings.SetCarFromHost(carS282B, UpgradeMask.None, hostVersion: 10);
                var boosterA = new RealisticBooster(new RealisticBoosterDefinition { ID = "rfBooster" }, carA);
                var boosterB = new RealisticBooster(new RealisticBoosterDefinition { ID = "rfBooster" }, carS282B);
                var stokerDef = new StokerDefinitionValues
                {
                    Id = "stoker",
                    MaxTransferRate = 2f,
                    MaxWorkingPressure = 14f,
                    SmoothTime = 1f,
                    SteamConsumptionReadOut = new LocoSim.Definitions.PortDefinition(LocoSim.Definitions.PortType.READONLY_OUT, LocoSim.Definitions.PortValueType.MASS_RATE, "STEAM"),
                    StokingNormalizedReadOut = new LocoSim.Definitions.PortDefinition(LocoSim.Definitions.PortType.READONLY_OUT, LocoSim.Definitions.PortValueType.STATE, "NORM"),
                    Control = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.CONTROL, "CTRL"),
                    SteamPressure = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.PRESSURE, "PRES"),
                    FireboxCoalLevel = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.COAL, "LVL"),
                    FireboxCoalCapacity = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.COAL, "CAP"),
                    FireboxCoalControl = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.COAL, "ADD", writeAllowed: true),
                    CoalAmount = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.COAL, "AMT"),
                    CoalConsume = new LocoSim.Definitions.PortReferenceDefinition(LocoSim.Definitions.PortValueType.COAL, "CON", writeAllowed: true),
                };
                var stokerA = new RealisticStoker(stokerDef, carA, 4f, false, upgrade: true);
                var stokerB = new RealisticStoker(stokerDef, carS282B, 4f, false, upgrade: true);
                check(boosterA.Fitted && !boosterB.Fitted && stokerA.Fitted && !stokerB.Fitted,
                    "RealisticBooster and RealisticStoker evaluate Fitted independently per S282 locomotive");

                // Stale ClientMirror update (hostVersion 9 < 10) must be ignored; newer (hostVersion 11) applies and bumps Version.
                // An out-of-order unreliable snapshot (V-1 = 10) arriving after V = 11 must be rejected so it never reverts a purchase or double-refits.
                var versionBefore = Fittings.Version;
                var staleApplied = Fittings.SetCarFromHost(carB, UpgradeMask.BrickArch, hostVersion: 9);
                var sameApplied = Fittings.SetCarFromHost(carA, Fittings.EffectiveMask(carA), hostVersion: 10);
                var freshApplied = Fittings.SetCarFromHost(carB, UpgradeMask.BrickArch | UpgradeMask.DriftingValve, hostVersion: 11);
                var lateReverted = Fittings.SetCarFromHost(carB, UpgradeMask.None, hostVersion: 10);
                // Even an older reliable batch at hostVersion 10 must not overwrite carB's newer version 11 state.
                Fittings.ApplyHostPerCar(new[] { (carA, Fittings.EffectiveMask(carA)), (carB, UpgradeMask.None) }, hostVersion: 10, replaceAll: false);
                check(!staleApplied && !sameApplied && freshApplied && !lateReverted && Fittings.Version == versionBefore + 1
                      && Fittings.HasArch(carB) && DriftingFittings.Valve(carB) && !DriftingFittings.Valve(carA),
                    "stale host per-car snapshots and out-of-order V-1 snapshots after V are rejected without reverting masks or bumping Version");

                // Wrapping 16-bit host version: 65535 -> 0 accepts 0 and rejects a late 65535 snapshot.
                var wrapCar = MakeCar("LocoS060", "S060-099", "guid-wrap");
                Fittings.ClearHost();
                Fittings.HostPerLocomotive = true;
                var wrapBefore = Fittings.Version;
                var wrapOld = Fittings.SetCarFromHost(wrapCar, UpgradeMask.BrickArch, hostVersion: 65535);
                var wrapNew = Fittings.SetCarFromHost(wrapCar, UpgradeMask.BrickArch | UpgradeMask.OverFireJets, hostVersion: 0);
                var wrapLate = Fittings.SetCarFromHost(wrapCar, UpgradeMask.BrickArch, hostVersion: 65535);
                check(wrapOld && wrapNew && !wrapLate && Fittings.Version == wrapBefore + 2
                      && Fittings.HasArch(wrapCar) && Fittings.HasJets(wrapCar),
                    "wrapping 16-bit per-car host versions accept 0 after 65535 and reject a late 65535 snapshot");

                // Payment screen quote scope validation: switching scope while the payment screen is open invalidates the quote.
                Fittings.ClearHost();
                Main.Settings = new Settings { UpgradeScope = UpgradeScope.PerLocomotive };
                var paying = (UpgradePayingScreen)FormatterServices.GetUninitializedObject(typeof(UpgradePayingScreen));
                paying.Sell(UpgradesScreen.Arch, UpgradeScope.PerLocomotive, carA, "S282-042");
                var matchesBefore = paying.QuoteScopeMatches;
                Main.Settings.UpgradeScope = UpgradeScope.FleetWide;
                var matchesAfter = paying.QuoteScopeMatches;
                check(matchesBefore && !matchesAfter,
                    "UpgradePayingScreen captures its quote scope and detects a mid-payment scope switch before charging");

                // Eligibility list is centralized in UpgradeKeys and shared by DriftingFittings and AutoFireDoorFit.
                var carOther = MakeCar("LocoS282B", "S282-T", "guid-tender");
                var carHudson = MakeCar("S464-730", "HUD-1", "guid-hudson");
                Main.Settings = new Settings { AutomaticFireDoor = UpgradeRule.BuyInCareer };
                Fittings.ClearHost();
                Fittings.HostPerLocomotive = true;
                Fittings.ApplyHostPerCar(new[] { (carA, UpgradeMask.None), (carB, UpgradeMask.AutomaticFireDoor) }, hostVersion: 1, replaceAll: true);
                check(UpgradeKeys.IsEligibleLivery("LocoS282A") == DriftingFittings.Upgradable("LocoS282A")
                      && UpgradeKeys.IsEligibleLivery("LocoS060") == DriftingFittings.Upgradable("LocoS060")
                      && !DriftingFittings.Upgradable("LocoS282B")
                      && !AutoFireDoorFit.Has(carA) && AutoFireDoorFit.Has(carB)
                      && !AutoFireDoorFit.Has(carOther) && AutoFireDoorFit.Has(carHudson),
                    "career upgrade livery eligibility is centralized in UpgradeKeys and shared by DriftingFittings and AutoFireDoorFit");

                Fittings.ClearHost();
                check(Fittings.HostPerLocomotive == null, "ClearHost resets per-locomotive host override state cleanly");
            }
            finally
            {
                Fittings.ClearHost();
                Main.Settings = prevSettings;
            }
        }

        private static void CheckLateCarGuidCabFittings(Action<bool, string> check)
        {
            var prevSettings = Main.Settings;
            var prevInCareer = Fittings.InCareerOverride;
            var lateCar = MakeCar("LocoS282A", null, null);
            var fakeLoadedInterior = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(fakeLoadedInterior, new IntPtr(++nextObjectId));
            AccessTools.PropertySetter(typeof(TrainCar), nameof(TrainCar.loadedInterior)).Invoke(lateCar, new object[] { fakeLoadedInterior });
            var fakeInterior = (Transform)FormatterServices.GetUninitializedObject(typeof(Transform));
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(fakeInterior, new IntPtr(++nextObjectId));

            var def = new LocoSim.Definitions.FireboxDefinition { ID = "firebox" };
            var driftEvents = new List<(TrainCar Car, Transform Interior, bool ShouldHave)>();
            var jetsEvents = new List<(TrainCar Car, Transform Interior, bool ShouldHave)>();
            try
            {
                Fittings.ClearHost();
                Fittings.InCareerOverride = true;
                Main.Settings = new Settings
                {
                    UpgradeScope = UpgradeScope.PerLocomotive,
                    BrickArch = UpgradeRule.BuyInCareer,
                    OverFireJets = UpgradeRule.BuyInCareer,
                    DriftingValve = UpgradeRule.BuyInCareer,
                };
                Fittings.LoadLocalForTests(UpgradeMask.None, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-late-cab", UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.DriftingValve),
                });

                var lateFirebox = new RealisticFirebox(def, lateCar);
                FireboxRegistry.Register(lateFirebox);

                DriftingValveCab.Valve.SyncHook = (c, i, fitted) => driftEvents.Add((c, i, fitted));
                JetsCab.Valve.SyncHook = (c, i, fitted) => jetsEvents.Add((c, i, fitted));

                // Cab interior loads BEFORE logicCar is assigned: valves cannot see the per-loco purchase yet.
                DriftingValveCab.Valve.TrackInterior(lateCar, fakeInterior);
                JetsCab.Valve.TrackInterior(lateCar, fakeInterior);
                StokerCab.TrackInterior(lateCar, fakeInterior);
                FeedPumpCab.TrackUpgradeCar(lateCar);
                BoosterCab.TrackInterior(lateCar, fakeInterior);

                var versionBefore = Fittings.Version;
                var driftBefore = DriftingFittings.Valve(lateCar);
                var jetsBefore = Fittings.HasJets(lateCar);
                DriftingValveCab.EnsureFitted();
                JetsCab.EnsureFitted();
                var noResyncBeforeGuid = driftEvents.Count == 0 && jetsEvents.Count == 0
                    && !StokerCab.AnyGuidChanged() && !FeedPumpCab.AnyGuidChanged() && !BoosterCab.AnyGuidChanged();

                // Assigning logicCar.carGuid later does NOT bump Fittings.Version, yet all cab fittings must detect it.
                var logic = (Car)FormatterServices.GetUninitializedObject(typeof(Car));
                AccessTools.Field(typeof(Car), "carGuid").SetValue(logic, "guid-late-cab");
                AccessTools.Field(typeof(Car), "ID").SetValue(logic, "S282-077");
                lateCar.logicCar = logic;

                var versionUnchanged = Fittings.Version == versionBefore;
                var otherCabsDetected = StokerCab.AnyGuidChanged() && FeedPumpCab.AnyGuidChanged() && BoosterCab.AnyGuidChanged();
                DriftingValveCab.EnsureFitted();
                JetsCab.EnsureFitted();
                // Second call with unchanged version and GUID must be a no-op.
                DriftingValveCab.EnsureFitted();
                JetsCab.EnsureFitted();

                check(!driftBefore && !jetsBefore && noResyncBeforeGuid && versionUnchanged && otherCabsDetected
                      && driftEvents.Count == 1 && driftEvents[0].Car == lateCar && driftEvents[0].Interior == fakeInterior && driftEvents[0].ShouldHave
                      && jetsEvents.Count == 1 && jetsEvents[0].Car == lateCar && jetsEvents[0].Interior == fakeInterior && jetsEvents[0].ShouldHave,
                    "cab fittings recheck and attach purchased valves when logicCar.carGuid is assigned after interior load without bumping Fittings.Version");
            }
            finally
            {
                DriftingValveCab.Valve.SyncHook = null;
                JetsCab.Valve.SyncHook = null;
                DriftingValveCab.Valve.Untrack(lateCar);
                JetsCab.Valve.Untrack(lateCar);
                StokerCab.Untrack(lateCar);
                FeedPumpCab.Untrack(lateCar);
                BoosterCab.Untrack(lateCar);
                ((Dictionary<TrainCar, RealisticFirebox>)AccessTools.Field(typeof(FireboxRegistry), "Fireboxes").GetValue(null)).Remove(lateCar);
                Fittings.ClearLocalForTests();
                Fittings.InCareerOverride = prevInCareer;
                Main.Settings = prevSettings;
            }
        }

        private static void CheckOwnedEngines(Action<bool, string> check)
        {
            // The game's Owned Vehicles: unique cars it lists, a restoration engine hidden (preventDebtDisplay) until serviced.
            var owned = MakeCar("LocoS282A", "S282-042", "guid-owned");
            var derelict = MakeCar("LocoS060", "S060-007", "guid-derelict");
            derelict.preventDebtDisplay = true;
            var company = MakeCar("LocoS282A", "S282-900", "guid-company");
            var restoredOnGuest = MakeCar("LocoS060", "S060-012", "guid-restored");
            var diesel = MakeCar("LocoDE2", "DE2-001", "guid-de2");
            var tender = MakeCar("LocoS282B", "S282-042T", "guid-tender");
            var unnumbered = MakeCar("LocoS282A", null, null);
            var listed = new HashSet<TrainCar> { owned, derelict, diesel, tender, unnumbered };
            var locos = new List<TrainCar> { owned, derelict, company, restoredOnGuest, diesel, unnumbered };
            var found = OwnedEngines.Select(locos, listed, car => car == restoredOnGuest);
            check(found.Count == 2 && found.Contains(owned) && found.Contains(restoredOnGuest),
                "the owned list holds the S282s and S060s the game shows as owned (and, on a guest, the restored ones), " +
                "once each; not a restoration engine still hidden, a company engine, a diesel, a tender, or a car without a GUID");
            var empty = OwnedEngines.Select(new List<TrainCar> { company }, new HashSet<TrainCar>(), car => false);
            check(empty.Count == 0, "a career owning no S282 or S060 lists none");
        }

        private static void CheckUpgradesScreenOwnedList(Action<bool, string> check)
        {
            var screen = (UpgradesScreen)FormatterServices.GetUninitializedObject(typeof(UpgradesScreen));
            var mainScreen = (CareerManagerMainScreen)FormatterServices.GetUninitializedObject(typeof(CareerManagerMainScreen));
            var payingScreen = (UpgradePayingScreen)FormatterServices.GetUninitializedObject(typeof(UpgradePayingScreen));
            var infoScreen = (CareerManagerInfoScreen)FormatterServices.GetUninitializedObject(typeof(CareerManagerInfoScreen));

            AccessTools.Field(typeof(UpgradesScreen), "main").SetValue(screen, mainScreen);
            AccessTools.Field(typeof(UpgradesScreen), "paying").SetValue(screen, payingScreen);
            AccessTools.Field(typeof(UpgradesScreen), "info").SetValue(screen, infoScreen);
            foreach (var name in new[] { "picker", "ownedCars", "entries" })
            {
                var field = AccessTools.Field(typeof(UpgradesScreen), name);
                field.SetValue(screen, Activator.CreateInstance(field.FieldType));
            }

            var s282 = MakeCar("LocoS282A", "S282-042", "guid-loco-a");
            var s060 = MakeCar("LocoS060", "S060-012", "guid-loco-b");

            // 1. A fresh visit from the main menu starts on the list, by car ID; nothing is picked for the player.
            var fresh = screen.PrepareForActivation(mainScreen);
            screen.ApplyOwned(new[] { s282, s060 });
            var picker = screen.Picker;
            var listed = fresh && picker.OnList && picker.Engines.Count == 2
                         && picker.Engines[0].Id == "S060-012" && picker.Engines[1].Id == "S282-042";

            // 2. Picking one opens its page; back from paying or its info the page stays.
            var picked = picker.Pick(1) && picker.Picked?.Guid == "guid-loco-a";
            var fromPaying = screen.PrepareForActivation(payingScreen);
            screen.ApplyOwned(new[] { s282, s060 });
            var keptAfterPaying = !fromPaying && picker.PickedGuid == "guid-loco-a";
            var fromInfo = screen.PrepareForActivation(infoScreen);
            screen.ApplyOwned(new[] { s060, s282 });
            var keptAfterInfo = !fromInfo && picker.PickedGuid == "guid-loco-a";

            // 3. Back goes to the list with the engine left highlighted; a fresh visit forgets the pick.
            var left = picker.Back();
            picker.Pick(0);
            var freshAgain = screen.PrepareForActivation(mainScreen);
            var freshForgets = freshAgain && picker.OnList;

            // 4. An engine no longer owned while picked: the list.
            picker.Pick(1);
            screen.ApplyOwned(new[] { s060 });
            var goneToList = picker.OnList && picker.Engines.Count == 1;

            check(listed && picked && keptAfterPaying && keptAfterInfo && left == 1 && freshForgets && goneToList,
                "the per-locomotive Upgrades screen starts on the owned list by car ID, keeps the picked engine's page back from paying or info, " +
                "returns to the list with the engine left, forgets the pick on a fresh visit, and drops an engine no longer owned");

            // 5. Each engine on the list shows how many of its upgrades it has.
            var prevSettings = Main.Settings;
            var prevInCareer = Fittings.InCareerOverride;
            try
            {
                Fittings.ClearHost();
                Fittings.InCareerOverride = true;
                Main.Settings = new Settings { UpgradeScope = UpgradeScope.PerLocomotive };
                Fittings.LoadLocalForTests(UpgradeMask.BrickArch, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-loco-a", UpgradeMask.SniftingValves | UpgradeMask.AutomaticFireDoor),
                });
                var has = AccessTools.Method(typeof(UpgradesScreen), "Has");
                var a = (string)has.Invoke(null, new object[] { new OwnedLocomotive("guid-loco-a", "S282-042", "LocoS282A"), s282 });
                var b = (string)has.Invoke(null, new object[] { new OwnedLocomotive("guid-loco-b", "S060-012", "LocoS060"), s060 });
                check(a == "3/13 fitted" && b == "1/8 fitted",
                    $"the owned list shows each engine's upgrades fitted of those it can take (S282 {a}, S060 {b})");
            }
            finally
            {
                Fittings.ClearLocalForTests();
                Fittings.InCareerOverride = prevInCareer;
                Main.Settings = prevSettings;
            }
        }

        private static void CheckBackToCoal(Action<bool, string> check)
        {
            // The save: the oil key leaves that engine's record, its other keys and unknown ones stay; an emptied record goes.
            var record = new JObject
            {
                ["sniftingValves"] = true,
                ["locomotives"] = new JObject
                {
                    ["guid-oil-a"] = new JObject { ["s282OilBurner"] = true, ["s282Stoker"] = true, ["futureKey"] = 7 },
                    ["guid-oil-b"] = new JObject { ["s282OilBurner"] = true },
                    ["guid-oil-c"] = new JObject { ["s282OilBurner"] = true },
                },
            };
            var ledger = new UpgradeLedger();
            Fittings.ReadJson(record, ledger);
            var revertedA = ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, "guid-oil-a");
            var revertedB = ledger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, "guid-oil-b");
            var saved = Fittings.WriteJson(record, ledger);
            var locos = saved["locomotives"] as JObject;
            var reloaded = new UpgradeLedger();
            Fittings.ReadJson(saved, reloaded);
            check(revertedA && revertedB && locos != null
                  && locos["guid-oil-a"]?["s282OilBurner"] == null && locos["guid-oil-a"]?["s282Stoker"]?.Value<bool>() == true
                  && locos["guid-oil-a"]?["futureKey"]?.Value<int>() == 7
                  && locos["guid-oil-b"] == null && locos["guid-oil-c"]?["s282OilBurner"]?.Value<bool>() == true
                  && saved["sniftingValves"]?.Value<bool>() == true
                  && reloaded.LocomotiveBought["guid-oil-a"] == UpgradeMask.S282Stoker
                  && !reloaded.LocomotiveBought.ContainsKey("guid-oil-b")
                  && reloaded.LocomotiveBought["guid-oil-c"] == UpgradeMask.S282OilBurner,
                "Back to coal takes the oil key out of that engine's saved record alone, keeping its other and unknown keys, and drops a record left empty");

            // Fleet-wide: the fleet's oil key leaves the record's top, its other and unknown keys and the locomotives' records stay.
            var fleetRecord = new JObject
            {
                ["s282OilBurner"] = true,
                ["brickArch"] = true,
                ["futureFleetKey"] = "x",
                ["locomotives"] = new JObject { ["guid-oil-e"] = new JObject { ["s282OilBurner"] = true } },
            };
            var fleetLedger = new UpgradeLedger();
            Fittings.ReadJson(fleetRecord, fleetLedger);
            var fleetReverted = fleetLedger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.FleetWide);
            var fleetSaved = Fittings.WriteJson(fleetRecord, fleetLedger);
            var fleetReloaded = new UpgradeLedger();
            Fittings.ReadJson(fleetSaved, fleetReloaded);
            check(fleetReverted && fleetSaved["s282OilBurner"] == null && fleetSaved["brickArch"]?.Value<bool>() == true
                  && fleetSaved["futureFleetKey"]?.Value<string>() == "x"
                  && fleetSaved["locomotives"]?["guid-oil-e"]?["s282OilBurner"]?.Value<bool>() == true
                  && fleetReloaded.FleetBought == UpgradeMask.BrickArch
                  && fleetReloaded.LocomotiveBought["guid-oil-e"] == UpgradeMask.S282OilBurner,
                "fleet-wide Back to coal takes the oil key out of the record's fleet-wide keys alone, keeping its other and unknown keys and each locomotive's own purchases");

            // The last purchase in a save taken back still reaches the save.
            var only = new JObject { ["locomotives"] = new JObject { ["guid-oil-d"] = new JObject { ["s282OilBurner"] = true } } };
            var onlyLedger = new UpgradeLedger();
            Fittings.ReadJson(only, onlyLedger);
            onlyLedger.Revert(UpgradeMask.S282OilBurner, UpgradeScope.PerLocomotive, "guid-oil-d");
            var onlySaved = Fittings.WriteJson(only, onlyLedger);
            check(!onlyLedger.HasAnyBought && onlySaved != null && onlySaved["locomotives"] == null,
                "a save whose only purchase was one engine's oil burner is written without it once Back to coal is bought");

            // The page: offered on a converted engine's own page under Buy in career, at $10,000; not on the fleet's, nor under the menu's other rules.
            var prevSettings = Main.Settings;
            var prevInCareer = Fittings.InCareerOverride;
            try
            {
                Fittings.ClearHost();
                Fittings.InCareerOverride = true;
                Main.Settings = new Settings { UpgradeScope = UpgradeScope.PerLocomotive, S282OilBurner = UpgradeRule.BuyInCareer };
                var tank = MakeCar("LocoS060", "L-060", "tank");
                Fittings.LoadLocalForTests(UpgradeMask.None);
                var buy = UpgradesScreen.TankBurner.CanBuyFor(tank) && !StockOilConversion.IsOil(tank);
                Fittings.LoadLocalForTests(UpgradeMask.None, new[] { new KeyValuePair<string, UpgradeMask>("tank", UpgradeMask.S060OilBurner) });
                var fresh = MakeCar("LocoS060", "L-060", "tank");
                var pending = StockOilConversion.Pending(tank) && !StockOilConversion.Pending(fresh)
                    && StockOilConversion.IsOil(fresh) && UpgradesScreen.TankCoal.ShownFor(fresh)
                    && Visuals.S282OilTender.IsConverted(fresh) && !Visuals.S282OilTender.IsConverted(tank)
                    && OilBurnerFit.IsOilBurner(fresh) && !OilBurnerFit.IsOilBurner(tank)
                    && UpgradesScreen.Arch.NotFor(fresh) != null && !FireboxRegistry.IsSupported(fresh);
                Fittings.LoadLocalForTests(UpgradeMask.None);
                check(buy && pending && StockOilConversion.FuelCarrier(fresh) == fresh && StockOilConversion.Pending(fresh) && !StockOilConversion.ConvertedNow(fresh)
                      && !StockOilConversion.IsOil(MakeCar("LocoS060", "L-060", "tank")),
                    "the S060 upgrade and return to coal change the next build only, withholding coal fittings while oil-fired");
                var oilCar = MakeCar("LocoS282A", "L-071", "guid-oil-page");
                var coalCar = MakeCar("LocoS282A", "L-072", "guid-coal-page");
                Fittings.LoadLocalForTests(UpgradeMask.None, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-oil-page", UpgradeMask.S282OilBurner | UpgradeMask.S282Stoker),
                });
                var row = UpgradesScreen.BackToCoal;
                var offered = row.ShownFor(oilCar) && row.CanBuyFor(oilCar) && row.ValueFor(oilCar) == "$10,000"
                              && row.Price == 10_000 && !row.IsFittedFor(oilCar) && !row.IsBoughtFor(oilCar)
                              && !row.ShownFor(coalCar) && !row.ShownFor(null) && !row.CanBuyFor(null)
                              && UpgradesScreen.All.Count(u => u.Reverts) == 3
                              && Array.IndexOf(UpgradesScreen.All, row) == Array.IndexOf(UpgradesScreen.All, UpgradesScreen.OilBurner) + 1
                              && UpgradesScreen.Stoker.NotFor(oilCar) != null && !UpgradesScreen.OilBurner.CanBuyFor(oilCar);
                Main.Settings.S282OilBurner = UpgradeRule.AlwaysFitted;
                var always = !row.ShownFor(oilCar) && !row.CanBuyFor(oilCar) && row.StandingFor(oilCar, "L-071").Contains("always fitted");
                Main.Settings.S282OilBurner = UpgradeRule.NeverFitted;
                var never = !row.ShownFor(oilCar) && !row.CanBuyFor(oilCar);
                Main.Settings.S282OilBurner = UpgradeRule.BuyInCareer;
                Fittings.InCareerOverride = false;
                var sandbox = !row.ShownFor(oilCar);
                Fittings.InCareerOverride = true;
                Main.Settings.UpgradeScope = UpgradeScope.FleetWide;
                var fleet = !row.ShownFor(oilCar);
                Main.Settings.UpgradeScope = UpgradeScope.PerLocomotive;

                // Taken back: coal again, its oil for sale at $35,000, and the row gone.
                Fittings.LoadLocalForTests(UpgradeMask.None, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-oil-page", UpgradeMask.S282Stoker),
                });
                var after = !row.ShownFor(oilCar) && UpgradesScreen.OilBurner.CanBuyFor(oilCar) && UpgradesScreen.OilBurner.Price == 35_000
                            && !StockOilConversion.ConvertedNow(oilCar) && Fittings.HasStoker(oilCar);

                // Oil bought for every S282 can't be taken back by one.
                Fittings.LoadLocalForTests(UpgradeMask.S282OilBurner, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-oil-page", UpgradeMask.S282OilBurner),
                });
                var fleetBought = !row.ShownFor(oilCar) && row.StandingFor(oilCar, "L-071").Contains("every S282");

                check(offered && always && never && sandbox && fleet && after && fleetBought,
                    "Back to coal is on a converted S282's own page after its oil burner, at $10,000, never counted as fitted; " +
                    "not on a coal engine's page, nor under Always or Never fitted, in sandbox, on the fleet-wide list for oil bought only per locomotive, or per locomotive for oil bought for every S282; " +
                    "taken back, the engine is coal again with its stoker, and its oil burner is for sale again");

                Main.Settings.UpgradeScope = UpgradeScope.FleetWide;
                Fittings.LoadLocalForTests(UpgradeMask.S282OilBurner, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-oil-page", UpgradeMask.S282OilBurner),
                });
                var fleetOffered = row.ShownFor(null) && row.CanBuyFor(null) && row.ValueFor(null) == "$10,000" && row.StandingFor(null, null) == "$10,000."
                                   && !row.Bought() && !row.Fitted() && UpgradesScreen.OilBurner.Bought() && !UpgradesScreen.OilBurner.CanBuyFor(null)
                                   && UpgradesScreen.Stoker.NotFor(null) != null && !UpgradesScreen.Stoker.CanBuyFor(null);
                Main.Settings.S282OilBurner = UpgradeRule.AlwaysFitted;
                var fleetAlways = !row.ShownFor(null) && !row.CanBuyFor(null);
                Main.Settings.S282OilBurner = UpgradeRule.BuyInCareer;
                // Taken back for the fleet: the stoker and the oil burner for sale again; the engine's own purchase stays for per locomotive.
                Fittings.LoadLocalForTests(UpgradeMask.None, new[]
                {
                    new KeyValuePair<string, UpgradeMask>("guid-oil-page", UpgradeMask.S282OilBurner),
                });
                var fleetAfter = !row.ShownFor(null) && UpgradesScreen.OilBurner.CanBuyFor(null) && UpgradesScreen.Stoker.NotFor(null) == null
                                 && UpgradesScreen.Stoker.CanBuyFor(null) && !Fittings.OilBurner && !StockOilConversion.ConvertedNow(oilCar)
                                 && row.StandingFor(null, null).Contains("no oil burner bought");
                Main.Settings.UpgradeScope = UpgradeScope.PerLocomotive;
                var ownAgain = row.ShownFor(oilCar) && StockOilConversion.ConvertedNow(oilCar);
                check(fleetOffered && fleetAlways && fleetAfter && ownAgain,
                    "fleet-wide, Back to coal is on the fleet's list at $10,000 for oil bought for every S282 (not under Always fitted); " +
                    "taken back, the S282s are coal, the stoker and the oil burner are for sale again, and an engine's own purchase per locomotive stays for that scope");
            }
            finally
            {
                Fittings.ClearLocalForTests();
                Fittings.InCareerOverride = prevInCareer;
                Main.Settings = prevSettings;
            }
        }

        private static void CheckClientMirrorFittingsSection(Action<bool, string> check)
        {
            var sent = UpgradeMask.BrickArch | UpgradeMask.OverFireJets | UpgradeMask.DriftingValve | UpgradeMask.S060OilBurner;
            var data = ClientMirror.Capture(null, null, null, null, null, null, null, carFittings: sent, fittingsVersion: 1234);
            UpgradeMask? gotMask = null;
            ushort gotVersion = 0;
            ClientMirror.Apply(data, null, null, null, null, null, "per-loco-guest", null, null, onFittings: (mask, version) =>
            {
                gotMask = mask;
                gotVersion = version;
            });
            check(gotMask == sent && gotVersion == 1234,
                "ClientMirror carries a locomotive's effective upgrade mask and host version in its Fittings section");
        }

        private static int nextObjectId = 100;

        internal static TrainCar MakeCar(string liveryId, string id, string guid)
        {
            var car = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
            var carId = ++nextObjectId;
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(car, new IntPtr(carId));

            var livery = (TrainCarLivery)FormatterServices.GetUninitializedObject(typeof(TrainCarLivery));
            var liveryIdNum = ++nextObjectId;
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(livery, new IntPtr(liveryIdNum));
            livery.id = liveryId;
            car.carLivery = livery;
            if (guid != null)
            {
                var logic = (Car)FormatterServices.GetUninitializedObject(typeof(Car));
                AccessTools.Field(typeof(Car), "carGuid").SetValue(logic, guid);
                AccessTools.Field(typeof(Car), "ID").SetValue(logic, id ?? liveryId);
                car.logicCar = logic;
            }
            return car;
        }
    }
}
