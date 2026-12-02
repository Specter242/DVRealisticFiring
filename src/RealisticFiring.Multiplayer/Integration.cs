using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using LocoSim.Implementations;
using LocoSim.Resources;
using MPAPI;
using MPAPI.Interfaces;
using MPAPI.Interfaces.Packets;
using MPAPI.Types;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Sim;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticFiring.Multiplayer
{
 public static class Integration
    {
        // A player this close to a loco, in m, may work its fire.
        private const float Reach = 30f;

        // Flue sand in one throw, and coal in one shovelful, at most, in kg.
        private const float MostSand = 20f;
        private const float MostCoal = 60f;

        // Clients' views get each loco's state this often, a second, while a
        // player is within this of it, in m.
        private const int SnapshotsPerSecond = 4;
        private const float SnapshotReach = 250f;

        private static UnityModManager.ModEntry mod;
        private static readonly Dictionary<byte, InjectorRig> PumpingBy = new Dictionary<byte, InjectorRig>();

        public static void Start(UnityModManager.ModEntry modEntry)
        {
            mod = modEntry;
            var api = MultiplayerAPI.Instance;
            if (api == null)
            {
                mod.Logger.Warning("The Multiplayer mod's API is not available; the fire will not be shared in a session");
                Net.AddOnProblem = "the Multiplayer mod's API is not available";
                return;
            }
            CabControlsCompatibility.Install(mod.Info.Id + ".cab-controls", mod.Logger.Log, mod.Logger.Warning);
            SpawnedCarGuid.Install(mod.Info.Id + ".car-spawn", mod.Logger.Warning);
            DeletedCars.Install(mod.Info.Id + ".car-delete", mod.Logger.Warning);
            NumberedCars.Install(mod.Info.Id + ".car-number", mod.Logger.Warning);
            FittingsBeforeSpawn.Install(mod.Info.Id + ".fittings-before-spawn", mod.Logger.Warning);
            api.SetModCompatibility(mod.Info.Id, MultiplayerCompatibility.All);
            StandSync.Start();
            MultiplayerAPI.ServerStarted += OnServerStarted;
            MultiplayerAPI.ClientStarted += OnClientStarted;
            MultiplayerAPI.ClientStopped += OnClientStopped;
            try
            {
                HearServerStopped();
            }
            catch (Exception e)
            {
                // A Multiplayer without the event: a new server still clears
                // the session, and nothing is told outside one.
                mod.Logger.Warning($"The Multiplayer mod does not report a server stopping ({e.GetType().Name}); a session's state is cleared when the next one starts");
            }
            api.OnTick += OnTick;
            // Last (audit 2026-11-09): with these set the mod's fires follow
            // the host on a guest, so nothing that can fail comes after them.
            var shared = ItemSharing.Shared(out var why);
            Net.ItemsSharedCheck = () => shared;
            Net.ClientCheck = IsClient;
            Net.SessionCheck = InSession;
            Net.Sender = Send;
            Net.Broadcaster = Broadcast;
            if (MultiplayerAPI.Server != null)
                OnServerStarted(MultiplayerAPI.Server);
            if (MultiplayerAPI.Client != null)
                OnClientStarted(MultiplayerAPI.Client);
            mod.Logger.Log($"Multiplayer support on (Multiplayer {api.MultiplayerVersion}, its API {MultiplayerAPI.LoadedApiVersion}); " +
                           (shared ? "it shares world items, so a guest's wood crates and rag tins are the host's"
                                   : $"it shares no world items ({why}), so each player's wood crates and rag tins are their own, and a guest's wood and rags go to the host's fire as they go in"));
        }


        // Apart, so a Multiplayer without the event fails here, inside the
        // caller's try, and not when Start itself is compiled.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HearServerStopped() => MultiplayerAPI.ServerStopped += OnServerStopped;

        private static bool IsClient()
        {
            var api = MultiplayerAPI.Instance;
            return api != null && api.IsConnected && !api.IsHost;
        }

        private static bool InSession()
        {
            var api = MultiplayerAPI.Instance;
            return api != null && api.IsConnected && !(api.IsHost && api.IsSinglePlayer);
        }

        /// <summary>
        /// The non-overridable compatibility invariants that both sides must
        /// share: the mirror and packet wire formats, the HUD protocol, and the
        /// installed maker-fit locomotive definitions. Gameplay settings are
        /// inherited automatically from the host for the session via
        /// <see cref="SessionSettingsPacket"/> rather than kicking guests.
        /// First, the formats the two builds must share: the mirror's sections
        /// and the packets'. In one entry, so the ones after it still pair off
        /// cleanly (<see cref="Differences"/>).
        /// </summary>
        internal static string Shape() => string.Join(";", new[]
        {
            $"mirror layout {ClientMirror.LayoutSignature} wire {PacketWire.Version}",
            SessionHudPolicy.Protocol,
            $"maker fits {MakerFitRegistry.SessionFingerprint()}",
        });

        // The handlers below run inside the Multiplayer mod's own events and
        // tick. Each contains its failures (audit 2026-11-09): after a change
        // in that mod's API, one would otherwise throw there, every tick.
        private static void OnServerStarted(IServer server)
        {
            try
            {
                // Nothing a host said in another session is left on one's own.
                ForgetFittingsHeard();
                ForgetSessionSettingsHeard();
                lastHudPolicy = null;
                ForgetSessionSettingsSent();
                ForgetFittingsSent();
                HudPolicy.Reset();
                LighterRule.Reset();
                Items.FireIron.RegisterAsGameItem();
                Items.FiringTablet.RegisterAsGameItem();
                Items.FiringManual.RegisterAsGameItem();
                Items.ChecklistBooklet.RegisterAsGameItem();
                Items.FireStartingItems.Register();
                PumpingBy.Clear();
                Guests.Clear();
                Hellos.Clear();
                server.RegisterSerializablePacket<HelloPacket>(OnHello);
                server.RegisterSerializablePacket<FireActionPacket>(OnFireAction);
                StandSync.OnServerStarted(server);
                StartingFuelSync.Server(server);
                DoorAirSync.Server(server);
                snapshotDue = 0u;
                Leaving.Clear();
                server.OnPlayerConnected += OnPlayerJoined;
                server.OnPlayerDisconnected += OnPlayerLeft;
                HearPlayerReady(server);
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's server start", null, e);
            }
        }

        // The session's state on the host ends with its server. The server
        // stops without reporting each guest gone (Ace's host log,
        // 2026-11-11: a guest was named as unanswered in the main menu).
        private static void OnServerStopped()
        {
            try
            {
                Hellos.Clear();
                Leaving.Clear();
                Guests.Clear();
                foreach (var pumping in PumpingBy)
                    pumping.Value?.RemotePump(pumping.Key, false);
                PumpingBy.Clear();
                lastHudPolicy = null;
                ForgetSessionSettingsSent();
                ForgetFittingsSent();
                snapshotDue = 0u;
                StartingFuelSync.ServerStopped();
                DoorAirSync.Stopped();
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's server stop", null, e);
            }
        }

        private static void OnClientStarted(IClient client)
        {
            try
            {
                // First, so nothing that fails below leaves another session's word.
                ForgetFittingsHeard();
                ForgetSessionSettingsHeard();
                HudPolicy.Reset();
                LighterRule.Reset();
                hudHeard = null;
                hudWaitUntil = null;
                Items.FireIron.RegisterAsGameItem();
                Items.FiringTablet.RegisterAsGameItem();
                Items.FiringManual.RegisterAsGameItem();
                Items.ChecklistBooklet.RegisterAsGameItem();
                Items.FireStartingItems.Register();
                Snapshots.Clear();
                client.RegisterSerializablePacket<NoticePacket>(notice => FireController.Announce(notice.Text));
                client.RegisterSerializablePacket<SnapshotPacket>(OnSnapshot);
                client.RegisterSerializablePacket<SnapshotFloorPacket>(OnSnapshotFloor);
                client.RegisterSerializablePacket<FireEventPacket>(OnFireEvent);
                client.RegisterSerializablePacket<HudPolicyPacket>(OnHudPolicy);
                client.RegisterSerializablePacket<SessionSettingsPacket>(OnSessionSettings);
                client.RegisterSerializablePacket<FittingsPacket>(OnFittings);
                StandSync.OnClientStarted(client);
                StartingFuelSync.Client(client);
                DoorAirSync.Client(client);
                ExpectHost(client);
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's client start", null, e);
            }
        }

        // A session joined: nothing of another's is left, the host is told of this guest, and its settings & fittings awaited.
        private static void ExpectHost(IClient client)
        {
            ForgetFittingsHeard();
            ForgetSessionSettingsHeard();
            Join.Begin(JoinClock());
            WaitForFittings(client);
            StartJoinPump();
        }

        internal static void OnClientStopped()
        {
            try
            {
                ForgetFittingsHeard();
                ForgetSessionSettingsHeard();
                StopWaitingForFittings();
                Join.StopHellos();
                StopJoinPump();
                Snapshots.Clear();
                DoorAirSync.Stopped();
                hudHeard = null;
                hudWaitUntil = null;
                HudPolicy.Reset();
                LighterRule.Reset();
                Shed.ShedNet.Reset();
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's client stop", null, e);
            }
        }

        private static uint snapshotDue;

        private static void OnTick(uint tick)
        {
            try
            {
                ServiceJoin();
                SendHudPolicy();
                SendSessionSettings();
                SendFittings(tick);
                SendSnapshots(tick);
                StartingFuelSync.Tick(tick);
                LookForLateCars(tick);
                WarnAndDisconnect(tick);
                TellOfUnheard(tick);
                StopWaitingForHudPolicy(tick);
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's tick", null, e);
            }
        }

        // The host's rule in the order it was sent, whatever order it lands in.
        private static ushort hudSent;
        private static ushort? hudHeard;
        private static uint? hudWaitUntil;
        private const float HudWaitSeconds = 20f;

        // The host's fittings in the order they were sent.
        private static ushort fittingsSent;
        private static ushort? fittingsHeard;

        // The host's session & live gameplay settings: one revision per authoritative change so targeted
        // replies (repeat hellos, joins) never advance other guests' sequence numbers, and per-guest delivery
        // tracking so a failed send or an A->B->A revert never leaves any guest stale.
        private static ushort settingsSeq;
        private static HostGameplaySettings? authoritativeSettings;
        private static readonly Dictionary<byte, (HostGameplaySettings Settings, ushort Seq)> SettingsTold =
            new Dictionary<byte, (HostGameplaySettings, ushort)>();

        // On a client: the last host settings sequence accepted, and terminal latches preventing late
        // initial settings from flipping sim-shaping session flags after timeout or after cars begin spawning.
        private static ushort? settingsHeard;
        private static bool joinSettingsTimedOut;
        private static bool guestCarSpawnedBeforeSettings;
        private static bool lateSettingsWarned;

        /// <summary>The host's authoritative sim-shaping and live gameplay settings for guests.</summary>
        internal static HostGameplaySettings CurrentHostGameplaySettings() =>
            Main.OwnSession.CaptureHostGameplay(Main.Settings);

        /// <summary>
        /// Builds the authoritative packet for the host's current gameplay settings, advancing
        /// <see cref="settingsSeq"/> only when the authoritative settings actually change.
        /// </summary>
        internal static SessionSettingsPacket CurrentSessionSettingsPacket()
        {
            var now = CurrentHostGameplaySettings();
            if (!authoritativeSettings.HasValue || !authoritativeSettings.Value.SameAs(now))
            {
                authoritativeSettings = now;
                settingsSeq = unchecked((ushort)(settingsSeq + 1));
            }
            return new SessionSettingsPacket { Settings = now, Seq = settingsSeq };
        }

        internal static void OnSessionSettings(SessionSettingsPacket packet)
        {
            try
            {
                var api = MultiplayerAPI.Instance;
                if (api != null && api.IsHost)
                    return;
                if (packet == null || !packet.Valid)
                    return;
                // Once loading timed out or a guest car spawned before the initial host settings arrived,
                // keep this session on the local configuration rather than building mixed locomotive graphs.
                if (!settingsHeard.HasValue && (joinSettingsTimedOut || guestCarSpawnedBeforeSettings))
                {
                    if (!lateSettingsWarned)
                    {
                        lateSettingsWarned = true;
                        mod?.Logger.Warning("Host's Realistic Firing settings arrived after locomotives began loading; keeping this player's own settings for this session (rejoin so all locomotives match the host's)");
                    }
                    return;
                }
                if (settingsHeard.HasValue && !Shed.ShedNet.Newer(packet.Seq, settingsHeard.Value))
                    return;
                var first = !settingsHeard.HasValue;
                settingsHeard = packet.Seq;
                var local = Main.OwnSession.CaptureHostGameplay(Main.Settings);
                Main.ApplyHostSession(packet.Settings);
                if (first)
                {
                    var diffs = packet.Settings.DescribeOverridesFrom(local);
                    if (!string.IsNullOrEmpty(diffs))
                    {
                        mod?.Logger.Log($"Using host's Realistic Firing settings for this session: {diffs}");
                        FireController.Announce($"Using host's Realistic Firing settings for this session ({diffs})");
                    }
                }
            }
            catch (Exception e)
            {
                Faults.Report("the host's settings", null, e);
            }
            finally
            {
                TryReleaseJoinWait();
            }
        }

        private static void SendSessionSettings()
        {
            var server = MultiplayerAPI.Server;
            var api = MultiplayerAPI.Instance;
            if (Matched.Count == 0 || server == null || api == null || !api.IsHost || !InSession())
                return;
            var packet = CurrentSessionSettingsPacket();
            var inOrder = FittingsBeforeSpawn.Over(server);
            foreach (var pair in Matched.ToList())
            {
                if (SettingsTold.TryGetValue(pair.Key, out var told)
                    && told.Seq == packet.Seq
                    && told.Settings.SameAs(packet.Settings))
                    continue;
                try
                {
                    if (!inOrder(packet, pair.Value))
                        server.SendSerializablePacketToPlayer(packet, pair.Value, reliable: true);
                    SettingsTold[pair.Key] = (packet.Settings, packet.Seq);
                }
                catch (Exception e)
                {
                    Faults.Report("the host's settings to a guest", null, e);
                }
            }
        }

        private static void SendSessionSettingsTo(IPlayer player)
        {
            var server = MultiplayerAPI.Server;
            if (server == null || player == null)
                return;
            SendSessionSettingsTo(server, player, FittingsBeforeSpawn.Over(server));
        }

        private static void SendSessionSettingsTo(IServer server, IPlayer player, Func<ISerializablePacket, IPlayer, bool> inOrder)
        {
            var packet = CurrentSessionSettingsPacket();
            if (!inOrder(packet, player))
                server.SendSerializablePacketToPlayer(packet, player, reliable: true);
            SettingsTold[player.PlayerId] = (packet.Settings, packet.Seq);
        }

        private static void ForgetSessionSettingsSent()
        {
            authoritativeSettings = null;
            SettingsTold.Clear();
        }

        private static void ForgetSessionSettingsHeard()
        {
            settingsHeard = null;
            joinSettingsTimedOut = false;
            guestCarSpawnedBeforeSettings = false;
            lateSettingsWarned = false;
            Main.ClearHostSession();
        }

        private static void TryReleaseJoinWait()
        {
            if (fittingsHeard.HasValue && settingsHeard.HasValue)
                StopWaitingForFittings();
        }

        // On a client: the parts of the host's next word that are here (FittingsPacket.Parts). Its last stands until all are.
        private static readonly WordParts<FittingsPacket> FittingsHere = new WordParts<FittingsPacket>();

        // What the host last told its guests, and when it next looks for a change to its locomotives.
        private static int lastFittingsVersion = -1;
        private static (bool PerLoco, UpgradeMask Fleet)? lastFittings;
        private static (ushort, ushort)[] lastCarFittings;
        private static HostLocomotive[] lastLocomotives;
        private static uint fittingsLook;
        private const int FittingsLooksPerSecond = 2;

        // On the host: the guests whose hello matched, still loading or in the game. The Multiplayer mod's
        // send to all goes to its server's peers, and a guest isn't one until it asks for the world's state.
        private static readonly Dictionary<byte, IPlayer> Matched = new Dictionary<byte, IPlayer>();

        // On a client: cars the host named by a network ID no car here has yet.
        private static readonly Dictionary<ushort, UpgradeMask> LateCars = new Dictionary<ushort, UpgradeMask>();
        private static ushort lateCarsVersion;
        private static uint lateCarsLook;
        private static readonly HashSet<string> Mismatched = new HashSet<string>();

        /// <summary>The fleet-wide fittings guests are told of: every flag, so none can be left out of what counts as a change.</summary>
        internal static (bool PerLoco, UpgradeMask Fleet) FittingsState() =>
            (Upgrades.Fittings.IsPerLocomotive, Upgrades.Fittings.FleetMask);

        // Spawned: cars just spawned, named whether or not anything of the mod's is on them yet, and first.
        private static FittingsPacket BuildFittingsPacket(IEnumerable<TrainCar> spawned = null)
        {
            var perLoco = Upgrades.Fittings.IsPerLocomotive;
            var carFittings = new List<(ushort, ushort)>();
            var locomotives = new List<HostLocomotive>();
            var named = new HashSet<Guid>();
            var api = MultiplayerAPI.Instance;
            foreach (var car in (spawned ?? Enumerable.Empty<TrainCar>()).Concat(ClientMirror.Cars()).Distinct())
            {
                // A deleted car has no logic car, though it stands until the frame's end.
                if (!Upgradable(car) || car.logicCar == null)
                    continue;
                var mask = Upgrades.Fittings.EffectiveMask(car);
                if (HostLocomotive.TryParseGuid(Upgrades.Fittings.CarGuidOf(car), out var guid) && named.Add(guid))
                    locomotives.Add(new HostLocomotive(guid, mask, S282OilConversion.TryBuilt(car, out var oil) ? oil : (bool?)null));
                if (perLoco && api != null && api.TryGetNetId(car, out ushort netId))
                    carFittings.Add((netId, (ushort)mask));
            }
            // An engine the host has bought for but hasn't out: built from its GUID when it is brought back.
            if (perLoco)
                foreach (var (text, mask) in Upgrades.Fittings.BoughtLocomotives())
                    if (HostLocomotive.TryParseGuid(text, out var guid) && named.Add(guid))
                        locomotives.Add(new HostLocomotive(guid, mask));
            return new FittingsPacket
            {
                Arch = Upgrades.Fittings.Arch,
                Jets = Upgrades.Fittings.Jets,
                Stoker = Upgrades.Fittings.Stoker,
                FeedPump = Upgrades.Fittings.FeedPump,
                Booster = Upgrades.Fittings.Booster,
                Snifting = Upgrades.Fittings.Snifting,
                DriftingValve = Upgrades.Fittings.DriftingValve,
                ByPass = Upgrades.Fittings.ByPass,
                AutoFireDoor = Upgrades.Fittings.AutoFireDoor,
                OilBurner = Upgrades.Fittings.OilBurner,
                PerLocomotive = perLoco,
                HostVersion = (ushort)Upgrades.Fittings.Version,
                CarFittings = carFittings.ToArray(),
                Locomotives = locomotives.ToArray(),
            };
        }

        private static bool Upgradable(TrainCar car) =>
            car != null && car.carLivery != null && UpgradeKeys.IsEligibleLivery(car.carLivery.id);

        internal static void OnFittings(FittingsPacket packet)
        {
            var api = MultiplayerAPI.Instance;
            if (api != null && api.IsHost)
                return;
            var here = true;
            try
            {
                here = TakeFittings(packet);
            }
            catch (Exception e)
            {
                Faults.Report("the host's fittings", null, e);
            }
            finally
            {
                // A guest loads no cars on part of a word, nor before the host's session settings arrive.
                if (here)
                    TryReleaseJoinWait();
            }
        }

        // False while the word this is of is still short of a part.
        private static bool TakeFittings(FittingsPacket part)
        {
            if (fittingsHeard.HasValue && !Shed.ShedNet.Newer(part.Seq, fittingsHeard.Value))
                return true;
            var parts = FittingsHere.Take(part.Seq, part.Part, part.Parts, part);
            if (parts == null)
                return false;
            ApplyFittings(FittingsPacket.Join(parts));
            return true;
        }

        private static void ApplyFittings(FittingsPacket packet)
        {
            fittingsHeard = packet.Seq;
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.BrickArch, packet.Arch);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.OverFireJets, packet.Jets);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.S282Stoker, packet.Stoker);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.S282FeedPump, packet.FeedPump);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.S282Booster, packet.Booster);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.SniftingValves, packet.Snifting);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.DriftingValve, packet.DriftingValve);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.ByPassValves, packet.ByPass);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.AutomaticFireDoor, packet.AutoFireDoor);
            Upgrades.Fittings.SetHostOverride(Upgrades.UpgradeId.S282OilBurner, packet.OilBurner);
            Upgrades.Fittings.HostPerLocomotive = packet.PerLocomotive;
            Upgrades.Fittings.SetHostLocomotives(packet.Locomotives);
            LateCars.Clear();
            if (packet.PerLocomotive)
            {
                var resolved = new List<(TrainCar, UpgradeMask)>();
                var api = MultiplayerAPI.Instance;
                foreach (var (netId, mask) in packet.CarFittings ?? new (ushort, ushort)[0])
                {
                    if (api == null || !api.TryGetObjectFromNetId(netId, out TrainCar car) || !Numbered(car))
                        LateCars[netId] = (UpgradeMask)mask;
                    else if (Upgrades.Fittings.HostMaskByNetId(car, (UpgradeMask)mask) is UpgradeMask own)
                        resolved.Add((car, own));
                }
                lateCarsVersion = packet.HostVersion;
                Upgrades.Fittings.ApplyHostPerCar(resolved, packet.HostVersion, replaceAll: true);
            }
            else
            {
                Upgrades.Fittings.ClearHostPerCar();
            }
            Upgrades.Fittings.Changed();
        }

        // A car with its GUID. One deleted has none, and its network ID still finds it until the frame's end.
        private static bool Numbered(TrainCar car) => car != null && Upgrades.Fittings.CarGuidOf(car) != null;

        // On a client: cars spawned since the host named them, and any S282 built otherwise than the host's.
        private static void LookForLateCars(uint tick)
        {
            var api = MultiplayerAPI.Instance;
            if (api == null || !fittingsHeard.HasValue || tick < lateCarsLook || !IsClient())
                return;
            lateCarsLook = tick + Math.Max(1u, api.TICK_RATE);
            if (LateCars.Count > 0)
                ResolveLateCars(netId => api.TryGetObjectFromNetId(netId, out TrainCar car) ? car : null);
            foreach (var car in ClientMirror.Cars())
                TellIfBuiltOtherwise(car);
        }

        /// <summary>On a client: whether an S282 is built otherwise than the host's, found for the first time: logged, and the player told (#124). Its sim can't be rebuilt in a session.</summary>
        internal static bool TellIfBuiltOtherwise(TrainCar car)
        {
            var guid = Upgrades.Fittings.CarGuidOf(car);
            if (!(Upgrades.Fittings.HostBuiltOil(guid) is bool host) || !S282OilConversion.TryBuilt(car, out var here) || here == host || !Mismatched.Add(guid))
                return false;
            mod?.Logger.Warning($"{car.ID}: built here as {(here ? "an oil burner" : "a coal engine")}, {(host ? "an oil burner" : "a coal engine")} on the host; rejoin the host's game to build it alike");
            FireController.Announce($"{car.ID} burns {(host ? "oil" : "coal")} in the host's game but {(here ? "oil" : "coal")} in yours. Leave the session and rejoin.");
            return true;
        }

        /// <summary>
        /// On a client: gives each car named before it spawned the host's mask, its GUID's if the host named it
        /// by GUID: the network ID may be another car's since. A snapshot's newer word stands.
        /// </summary>
        internal static void ResolveLateCars(Func<ushort, TrainCar> carOf)
        {
            foreach (var late in LateCars.ToList())
            {
                var car = carOf(late.Key);
                if (!Numbered(car))
                    continue;
                LateCars.Remove(late.Key);
                if (Upgrades.Fittings.HostMaskByNetId(car, late.Value) is UpgradeMask own)
                    Upgrades.Fittings.SetCarFromHost(car, own, lateCarsVersion);
            }
        }

        /// <summary>On a client, before <paramref name="car"/> is deleted: what the host said of it by GUID or network ID isn't the next car's.</summary>
        internal static void OnCarDeleted(TrainCar car)
        {
            try
            {
                // Never heard on the host.
                if (car == null || !fittingsHeard.HasValue)
                    return;
                if (MultiplayerAPI.Instance != null && MultiplayerAPI.Instance.TryGetNetId(car, out ushort netId))
                    LateCars.Remove(netId);
                var guid = Upgrades.Fittings.CarGuidOf(car);
                if (guid != null)
                    Mismatched.Remove(guid);
                Upgrades.Fittings.ForgetDeletedCar(car);
            }
            catch (Exception e)
            {
                Faults.Report("the host's fittings of a deleted car", null, e);
            }
        }

        private static void SendFittings(uint tick)
        {
            var server = MultiplayerAPI.Server;
            var api = MultiplayerAPI.Instance;
            if (Matched.Count == 0 || server == null || api == null || !api.IsHost || !InSession())
                return;
            var version = Upgrades.Fittings.Version;
            var now = FittingsState();
            var changed = lastFittings != now || lastFittingsVersion != version;
            if (!changed && tick < fittingsLook)
                return;
            fittingsLook = tick + Math.Max(1u, api.TICK_RATE / FittingsLooksPerSecond);
            var packet = BuildFittingsPacket();
            // A car come or gone, or its network ID, changes nothing else here.
            if (!changed && SameLocomotives(packet))
                return;
            TakeAsSent(packet);
            var parts = packet.Split();
            foreach (var guest in Matched.Values)
                SendParts(server, parts, guest, FittingsBeforeSpawn.Over(server));
        }

        // Every part to a guest, in order where the Multiplayer mod's own send can be used, or as its API sends.
        internal static void SendParts(IServer server, FittingsPacket[] parts, IPlayer guest, Func<ISerializablePacket, IPlayer, bool> inOrder)
        {
            foreach (var part in parts)
                if (!inOrder(part, guest))
                    server.SendSerializablePacketToPlayer(part, guest, reliable: true);
        }

        // On the host: the snapshots each guest was last told of. Nothing to tell again until another is sent.
        private static readonly Dictionary<byte, uint> FloorTold = new Dictionary<byte, uint>();

        // On the host: how far its snapshots count, to a guest, as the fittings go. It takes the newest, however they land.
        private static void SendFloor(IServer server, byte id, IPlayer guest, Func<ISerializablePacket, IPlayer, bool> inOrder)
        {
            if (!(SnapshotFloor is uint floor) || FloorTold.TryGetValue(id, out var told) && told == floor)
                return;
            var packet = new SnapshotFloorPacket { Sequence = floor };
            if (inOrder(packet, guest))
                FloorTold[id] = floor;
            else
                server.SendSerializablePacketToPlayer(packet, guest, reliable: true);
        }

        // In any order: cars just spawned are named first.
        private static bool SameLocomotives(FittingsPacket packet) =>
            lastCarFittings != null && SameEntries(packet.CarFittings, lastCarFittings) && SameEntries(packet.Locomotives, lastLocomotives);

        private static bool SameEntries<T>(T[] now, T[] before) => now.Length == before.Length && new HashSet<T>(now).SetEquals(before);

        private static void TakeAsSent(FittingsPacket packet)
        {
            lastFittings = FittingsState();
            lastFittingsVersion = Upgrades.Fittings.Version;
            lastCarFittings = packet.CarFittings;
            lastLocomotives = packet.Locomotives;
            packet.Seq = ++fittingsSent;
        }

        /// <summary>
        /// On the host, as the Multiplayer mod is about to send <paramref name="set"/> to be spawned: the guests
        /// are told how its locomotives are built and fitted first. A set new in the world always says so (a
        /// guest has forgotten how a deleted one was built); one sent to a guest that joins, only if anything
        /// changed since the last word. Ahead of any set, whatever its cars (a caboose's stove is mirrored too, and
        /// what is on a car may not be there yet), how far the snapshots count.
        /// </summary>
        internal static void BeforeSpawn(IEnumerable<TrainCar> set, bool newInWorld, Func<ISerializablePacket, IPlayer, bool> inOrder)
        {
            try
            {
                var server = MultiplayerAPI.Server;
                var api = MultiplayerAPI.Instance;
                if (Matched.Count == 0 || server == null || api == null || !api.IsHost || !InSession())
                    return;
                foreach (var guest in Matched)
                    SendFloor(server, guest.Key, guest.Value, inOrder);
                var spawned = (set ?? Enumerable.Empty<TrainCar>()).Where(Upgradable).ToList();
                if (spawned.Count == 0)
                    return;
                var packet = BuildFittingsPacket(spawned);
                // The last word named every one of them, in as many parts as it took.
                if (!newInWorld && lastFittings == FittingsState() && lastFittingsVersion == Upgrades.Fittings.Version && SameLocomotives(packet))
                    return;
                TakeAsSent(packet);
                var parts = packet.Split();
                foreach (var guest in Matched.Values)
                    SendParts(server, parts, guest, inOrder);
            }
            catch (Exception e)
            {
                Faults.Report("the fittings sent ahead of a spawned car", null, e);
            }
        }

        /// <summary>
        /// On the host, as a joining guest asks for the world's trainsets (<c>ReadyForTrainSets</c>):
        /// sends the current fittings, and how far the snapshots count, in order ahead of the trainset batch, even if
        /// another mod (such as MultiplayerFixes MP-3) bypasses <c>SendSpawnTrainset</c> and writes trainset packets
        /// directly.
        /// </summary>
        internal static void BeforeJoinTrainSets(object peer, Func<ISerializablePacket, IPlayer, bool> inOrder, Func<IPlayer, object> peerOf)
        {
            try
            {
                var server = MultiplayerAPI.Server;
                var api = MultiplayerAPI.Instance;
                if (peer == null || Matched.Count == 0 || server == null || api == null || !api.IsHost || !InSession())
                    return;
                IPlayer joining = null;
                byte id = 0;
                foreach (var guest in Matched)
                {
                    if (ReferenceEquals(peerOf(guest.Value), peer))
                    {
                        joining = guest.Value;
                        id = guest.Key;
                        break;
                    }
                }
                if (joining == null)
                    return;
                SendSessionSettingsTo(server, joining, inOrder);
                SendFloor(server, id, joining, inOrder);
                var packet = BuildFittingsPacket();
                packet.Seq = ++fittingsSent;
                SendParts(server, packet.Split(), joining, inOrder);
            }
            catch (Exception e)
            {
                Faults.Report("the fittings sent ahead of a joining guest's trainsets", null, e);
            }
        }

        private static void SendFittingsTo(IPlayer player)
        {
            var server = MultiplayerAPI.Server;
            if (server == null)
                return;
            var inOrder = FittingsBeforeSpawn.Over(server);
            SendFloor(server, player.PlayerId, player, inOrder);
            var packet = BuildFittingsPacket();
            packet.Seq = ++fittingsSent;
            SendParts(server, packet.Split(), player, inOrder);
        }

        // On the host: a guest has finished loading, its cars spawned.
        private static void OnPlayerReady(IPlayer player)
        {
            try
            {
                if (player != null && !player.IsHost && Matched.ContainsKey(player.PlayerId))
                    SendFittingsTo(player);
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's player ready", null, e);
            }
        }

        private static void ForgetFittingsSent()
        {
            Matched.Clear();
            FloorTold.Clear();
            lastFittings = null;
            lastFittingsVersion = -1;
            lastCarFittings = null;
            lastLocomotives = null;
            fittingsLook = 0u;
        }

        private static void ForgetFittingsHeard()
        {
            fittingsHeard = null;
            FittingsHere.Clear();
            LateCars.Clear();
            lateCarsVersion = 0;
            lateCarsLook = 0u;
            Mismatched.Clear();
            Upgrades.Fittings.ClearHostOverrides();
        }

        // A client loads no cars until it has the host's fittings: an S282 is built for coal or oil as it
        // spawns, for good. The wait ends with the first of them, or without them (a host whose add-on
        // isn't running never sends any).
        private static IClient fittingsBlock;

        // The wait and the hello that ends it, by a clock that runs whether or not the Multiplayer mod's tick does.
        private static readonly JoinWait Join = new JoinWait();
        private static readonly Stopwatch JoinTime = Stopwatch.StartNew();

        /// <summary>The wait's clock, in s; the check's own there.</summary>
        internal static Func<double> JoinClock = () => JoinTime.Elapsed.TotalSeconds;

        private static void WaitForFittings(IClient client)
        {
            var api = MultiplayerAPI.Instance;
            if (api == null || api.IsHost)
                return;
            // Start the 30 s deadline regardless of whether the Multiplayer mod accepts the ready block,
            // so a late settings packet can never flip sim graphs after the deadline even if Block() throws.
            Join.Wait();
            try
            {
                Block(client);
                fittingsBlock = client;
            }
            catch (Exception e)
            {
                mod.Logger.Warning($"The Multiplayer mod can't wait for the host's fittings ({e.GetType().Name}); S282s that spawn before them are built as the host's fleet is");
            }
        }

        private static void StopWaitingForFittings()
        {
            var client = fittingsBlock;
            fittingsBlock = null;
            Join.StopWaiting();
            if (client == null)
                return;
            try
            {
                Unblock(client);
            }
            catch (Exception e)
            {
                Faults.Report("the end of the wait for the host's fittings", null, e);
            }
        }

        // From the Multiplayer mod's tick and from the mod manager's update, whichever comes: another mod that throws
        // in api.OnTick ahead of this one keeps it from ever being called there (review, 2026-12-02), and a guest's
        // loading then waited for good. Each step on its own, so a hello that can't be sent doesn't keep the wait.
        private static void ServiceJoin()
        {
            if (!Join.Active)
                return;
            Join.Advance(JoinClock());
            try
            {
                StopOverdueWaitForFittings();
            }
            catch (Exception e)
            {
                Faults.Report("the wait for the host's fittings", null, e);
            }
            try
            {
                SendHello();
            }
            catch (Exception e)
            {
                Faults.Report("the hello to the host", null, e);
            }
        }

        private static void StopOverdueWaitForFittings()
        {
            if (!Join.Overdue)
                return;
            var missingSettings = !settingsHeard.HasValue;
            var missingFittings = !fittingsHeard.HasValue;
            if (missingSettings)
            {
                joinSettingsTimedOut = true;
                Join.StopHellos();
            }
            StopWaitingForFittings();
            if (missingSettings && missingFittings)
                mod.Logger.Warning($"No settings or fittings from the host after {JoinWait.Seconds:F0} s (does the host have Realistic Firing {mod.Info.Version}?); locomotives will be built by this player's own settings for this session (rejoin to inherit the host's)");
            else if (missingSettings)
                mod.Logger.Warning($"No settings from the host after {JoinWait.Seconds:F0} s (fittings arrived); locomotives will be built by this player's own settings for this session (rejoin to inherit the host's)");
            else
                mod.Logger.Warning($"No fittings from the host after {JoinWait.Seconds:F0} s (host settings are active); S282s will be built by this player's own fleet rule until the host's fittings arrive");
        }

        // The mod manager calls each mod's update apart from the others', every frame, in every scene. A coroutine on
        // the game's CoroutineManager would not do: that isn't kept across scenes, and the wait runs from the main menu
        // into the world.
        private static void StartJoinPump()
        {
            StopJoinPump();
            mod.OnUpdate += JoinPump;
        }

        private static void StopJoinPump()
        {
            if (mod != null)
                mod.OnUpdate -= JoinPump;
        }

        private static void JoinPump(UnityModManager.ModEntry entry, float delta)
        {
            ServiceJoin();
            if (!Join.Active)
                StopJoinPump();
        }

        // Apart, as HearServerStopped is, for a Multiplayer without them.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Block(IClient client) => client.RegisterReadyBlock(mod.Info);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Unblock(IClient client) => client.CancelReadyBlock(mod.Info);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void HearPlayerReady(IServer server) => server.OnPlayerReady += OnPlayerReady;

        private static void OnHudPolicy(HudPolicyPacket packet)
        {
            if (hudHeard.HasValue && !Shed.ShedNet.Newer(packet.Seq, hudHeard.Value))
                return;
            hudHeard = packet.Seq;
            HudPolicy.Receive(packet.Hidden);
            LighterRule.Receive(packet.LighterLightsCoal);
        }

        // A guest waits for the host's rule before showing its displays. A
        // host whose add-on is not running never sends one, and the guest's
        // displays stayed hidden for the session (audit 2026-11-09).
        private static void StopWaitingForHudPolicy(uint tick)
        {
            var api = MultiplayerAPI.Instance;
            if (api == null || !IsClient() || HudPolicy.Received)
                return;
            if (!hudWaitUntil.HasValue)
            {
                hudWaitUntil = tick + (uint)(HudWaitSeconds * Math.Max(1u, api.TICK_RATE));
                return;
            }
            if (tick < hudWaitUntil.Value)
                return;
            HudPolicy.Receive(false);
            mod.Logger.Warning($"No display rule from the host after {HudWaitSeconds:F0} s (does the host have Realistic Firing {mod.Info.Version}?); showing this player's own displays");
        }

        // A guest who has not said hello: without Realistic Firing, or with
        // a version that does not answer. The host is told; such a guest was
        // never checked, and its fires ran on their own (audit 2026-11-09).
        // Not kicked: the Multiplayer mod's own mod list decides who may
        // join. The hello can come before the join (HelloWatch).
        private static readonly HelloWatch<IPlayer> Hellos = new HelloWatch<IPlayer>();
        private const float HelloSeconds = 45f;

        private static void OnPlayerJoined(IPlayer player)
        {
            try
            {
                var api = MultiplayerAPI.Instance;
                if (player == null || player.IsHost || api == null)
                    return;
                Hellos.Joined(player.PlayerId, player, api.CurrentTick + (uint)(HelloSeconds * Math.Max(1u, api.TICK_RATE)));
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's player join", null, e);
            }
        }

        private static void TellOfUnheard(uint tick)
        {
            if (Hellos.Waiting == 0)
                return;
            var api = MultiplayerAPI.Instance;
            var server = MultiplayerAPI.Server;
            var hosting = api != null && server != null && api.IsHost && InSession();
            foreach (var player in Hellos.Overdue(tick, hosting))
            {
                var name = HelloPacket.Clean(player?.DisplayName, HelloPacket.MaxVersion);
                mod.Logger.Warning($"{name}: Realistic Firing didn't answer from their game in {HelloSeconds:F0} s; they may not have it installed, or have another version. Their fires may not match the host's");
                FireController.Announce($"{name}: Realistic Firing didn't answer from their game. They may not have it installed, or have another version.");
                server.SendWhisperChatMessage(
                    $"The host's Realistic Firing got no answer from your game. Install Realistic Firing {mod.Info.Version}, restart, and rejoin.", player);
            }
        }

        private static (bool Hidden, bool LighterLightsCoal)? lastHudPolicy;

        private static HudPolicyPacket SessionRules() => new HudPolicyPacket
        {
            Hidden = Main.Settings.HostHidesHud,
            LighterLightsCoal = Main.Settings.LighterLightsCoal,
            Seq = ++hudSent,
        };

        private static void SendHudPolicy()
        {
            var server = MultiplayerAPI.Server;
            var api = MultiplayerAPI.Instance;
            if (server == null || api == null || !api.IsHost || !InSession())
                return;
            var rules = (Main.Settings.HostHidesHud, Main.Settings.LighterLightsCoal);
            if (lastHudPolicy == rules)
                return;
            lastHudPolicy = rules;
            server.SendSerializablePacketToAll(SessionRules(), reliable: true, excludeSelf: true);
        }

        // A player who joined with another version or other settings: told why
        // on screen for a while (a notice lasts 4 s, so it is sent again), then
        // disconnected. Kicked at once, they saw only "You were kicked!", the
        // whispered reason gone with them (a player, 2026-10-14).
        private sealed class Leaver
        {
            public IPlayer Player;
            public string Reason;
            public uint Next;
            public uint Kick;
        }

        private static readonly List<Leaver> Leaving = new List<Leaver>();
        private const float WarningSeconds = 12f;
        private const float NoticeEvery = 3f;

        private static void WarnAndDisconnect(uint tick)
        {
            var api = MultiplayerAPI.Instance;
            var server = MultiplayerAPI.Server;
            if (Leaving.Count == 0 || api == null || server == null)
                return;
            foreach (var leaver in Leaving.ToList())
            {
                if (tick >= leaver.Kick)
                {
                    Leaving.Remove(leaver);
                    server.KickPlayer(leaver.Player);
                }
                else if (tick >= leaver.Next)
                {
                    leaver.Next = tick + (uint)Math.Max(1f, NoticeEvery * api.TICK_RATE);
                    server.SendSerializablePacketToPlayer(new NoticePacket { Text = leaver.Reason }, leaver.Player);
                }
            }
        }

        // On the host: each loco a player is near, a few times a second.
        private static void SendSnapshots(uint tick)
        {
            var api = MultiplayerAPI.Instance;
            var server = MultiplayerAPI.Server;
            if (api == null || server == null || !api.IsHost || server.PlayerCount < 2 || tick < snapshotDue)
                return;
            snapshotDue = tick + Math.Max(1u, api.TICK_RATE / SnapshotsPerSecond);
            foreach (var car in ClientMirror.Cars())
            {
                if (server.AnyPlayerSqrMag(car.gameObject) > SnapshotReach * SnapshotReach || !api.TryGetNetId(car, out ushort netId))
                    continue;
                // Being deleted, it has none, and nothing is left to show.
                if (!(SnapshotPacket.GuidOf(Upgrades.Fittings.CarGuidOf(car)) is Guid guid))
                    continue;
                var data = ClientMirror.Capture(car, out var reliable);
                if (data != null)
                    server.SendSerializablePacketToAll(NextSnapshot(netId, guid, data), reliable: reliable, excludeSelf: true);
            }
        }

        // On the host: the snapshots sent, for a guest to tell an older from a newer. Never started over, so a
        // car's always rise; a guest starts over with each session.
        private static uint snapshotsSent;
        private static bool hasSnapshotsSent;

        /// <summary>The last snapshot's count; null before any is sent (the count wraps, so 0 is one of them).</summary>
        internal static uint? SnapshotFloor => hasSnapshotsSent ? snapshotsSent : (uint?)null;

        internal static SnapshotPacket NextSnapshot(ushort netId, Guid guid, byte[] data)
        {
            hasSnapshotsSent = true;
            return new SnapshotPacket { Car = netId, CarGuid = guid, Sequence = unchecked(++snapshotsSent), Data = data };
        }

        // On a client: the last shown of each car, and where each car's begin.
        private static readonly SnapshotOrder Snapshots = new SnapshotOrder();

        internal static void OnSnapshotFloor(SnapshotFloorPacket packet)
        {
            if (packet.Sequence is uint floor)
                Snapshots.HearFloor(floor);
        }

        /// <summary>On a client, as <paramref name="car"/> is given its GUID: none of the snapshots sent before its spawn is of it.</summary>
        internal static void OnCarNumbered(TrainCar car)
        {
            // Never heard on the host: its cars have none.
            if (!(car is null))
            {
                if (!settingsHeard.HasValue)
                    guestCarSpawnedBeforeSettings = true;
                Snapshots.Spawned(car);
            }
        }

        internal static void OnSnapshot(SnapshotPacket packet)
        {
            try
            {
                // One cut short carries nothing to show, and counts for nothing.
                if (packet.Data == null || packet.Data.Length == 0)
                    return;
                // Nor does one of a car gone since, its network ID another's now (or its own still, until the frame's end).
                if (MultiplayerAPI.Instance != null && MultiplayerAPI.Instance.TryGetObjectFromNetId(packet.Car, out TrainCar car) && car != null
                    && SnapshotPacket.GuidOf(Upgrades.Fittings.CarGuidOf(car)) == packet.CarGuid
                    && Snapshots.Accept(car, packet.Car, packet.Sequence))
                    ClientMirror.Apply(car, packet.Data);
            }
            catch (Exception e)
            {
                Faults.Report("the host's state of a loco", null, e);
            }
        }

        // On the host: what a loco's fire did, for everyone else.
        private static void Broadcast(TrainCar car, FireEvent fireEvent, float value)
        {
            var api = MultiplayerAPI.Instance;
            var server = MultiplayerAPI.Server;
            if (api == null || server == null || !api.IsHost || server.PlayerCount < 2 || !api.TryGetNetId(car, out ushort netId))
                return;
            server.SendSerializablePacketToAll(new FireEventPacket { Car = netId, Event = (byte)fireEvent, Value = value }, reliable: true, excludeSelf: true);
        }

        private static void OnFireEvent(FireEventPacket packet)
        {
            try
            {
                if (MultiplayerAPI.Instance != null && MultiplayerAPI.Instance.TryGetObjectFromNetId(packet.Car, out TrainCar car) && car != null)
                    Net.Receive(car, (FireEvent)packet.Event, packet.Value);
            }
            catch (Exception e)
            {
                Faults.Report("a fire event from the host", null, e);
            }
        }

        // The hello goes once the client is connected; the host needs none.
        // Sent again until the host answers: the API reports a client connected
        // as soon as it runs, before it has a server to send to, and what is
        // sent then is lost.
        private static void SendHello()
        {
            if (!Join.HelloPending)
                return;
            var client = MultiplayerAPI.Client;
            var api = MultiplayerAPI.Instance;
            if (client == null || !client.IsConnected)
                return;
            if (api == null || api.IsHost || (fittingsHeard.HasValue && settingsHeard.HasValue))
            {
                Join.StopHellos();
                return;
            }
            if (Join.TakeHello())
                client.SendSerializablePacketToServer(new HelloPacket { Version = mod.Info.Version, Shape = Shape() });
        }

        private static void OnHello(HelloPacket hello, IPlayer sender)
        {
            try
            {
                Hello(hello, sender);
            }
            catch (Exception e)
            {
                Faults.Report("a joining player's hello", null, e);
            }
        }

        private static void Hello(HelloPacket hello, IPlayer sender)
        {
            if (sender == null || sender.IsHost)
                return;
            Hellos.Heard(sender.PlayerId);
            var version = mod.Info.Version;
            var shape = Shape();
            if (hello.Version == version && hello.Shape == shape)
            {
                if (!Matched.ContainsKey(sender.PlayerId))
                    mod.Logger.Log($"{sender.DisplayName} joined with Realistic Firing {hello.Version}");
                StandSync.SendStands(sender);
                MultiplayerAPI.Server?.SendSerializablePacketToPlayer(SessionRules(), sender);
                Matched[sender.PlayerId] = sender;
                // Whatever one with its ID was told before.
                FloorTold.Remove(sender.PlayerId);
                SettingsTold.Remove(sender.PlayerId);
                SendSessionSettingsTo(sender);
                SendFittingsTo(sender);
                return;
            }
            // A hello sent again leaves the time the first one gave them.
            if (Leaving.Any(l => l.Player.PlayerId == sender.PlayerId))
                return;
            var reason = hello.Version != version
                ? $"Realistic Firing {hello.Version} against the host's {version}"
                : $"Realistic Firing setup differs from the host's ({Differences(hello.Shape, shape)})";
            mod.Logger.Warning($"{sender.DisplayName}: {reason}; disconnecting them");
            var server = MultiplayerAPI.Server;
            var tell = $"{reason}. Match the host's, restart, and rejoin. Disconnecting in {WarningSeconds:F0} s.";
            server?.SendWhisperChatMessage(tell, sender);
            FireController.Announce($"{sender.DisplayName}: {reason}; disconnecting them in {WarningSeconds:F0} s");
            var api = MultiplayerAPI.Instance;
            var now = api != null ? api.CurrentTick : 0u;
            var rate = api != null ? api.TICK_RATE : 1u;
            Leaving.Add(new Leaver { Player = sender, Reason = tell, Next = now, Kick = now + (uint)(WarningSeconds * rate) });
        }

        private static string Differences(string theirs, string ours)
        {
            var mine = (ours ?? "").Split(';');
            var other = (theirs ?? "").Split(';');
            if (mine.Length != other.Length && mine.Length > 0 && other.Length > 0 && mine[0] != other[0])
                return $"{other[0]}, host {mine[0]}";
            var diffs = mine.Zip(other, (a, b) => a == b ? null : $"{b}, host {a}").Where(d => d != null).ToList();
            if (diffs.Count == 0 && mine.Length != other.Length)
                diffs.Add("different build");
            return string.Join(", ", diffs);
        }

        // On a client: what the player did to a fire, for the host.
        private static void Send(TrainCar car, FireAction action, int zone, int direction, float value)
        {
            var api = MultiplayerAPI.Instance;
            var client = MultiplayerAPI.Client;
            if (api == null || client == null || !api.TryGetNetId(car, out ushort netId))
            {
                mod.Logger.Warning($"{car?.ID}: could not send {action} to the host (no network ID for the car)");
                return;
            }
            client.SendSerializablePacketToServer(new FireActionPacket
            {
                Car = netId,
                Action = (byte)action,
                Zone = (sbyte)Mathf.Clamp(zone, -1, GrateLayout.ZoneCount - 1),
                Direction = (sbyte)Mathf.Clamp(direction, -1, 3),
                Value = value,
                Seq = ++actionsSent,
            });
        }

        private static ushort actionsSent;

        // What the host has heard from each guest, to take its actions in
        // order and no faster than a hand works.
        private static readonly GuestActions Guests = new GuestActions();

        // On the host: a client's action, carried out with the same methods
        // the host's own player uses, for a player on or near the loco.
        private static void OnFireAction(FireActionPacket packet, IPlayer sender)
        {
            try
            {
                FireActionFrom(packet, sender);
            }
            catch (Exception e)
            {
                Faults.Report("a guest's action on a fire", null, e);
            }
        }

        private static void FireActionFrom(FireActionPacket packet, IPlayer sender)
        {
            var api = MultiplayerAPI.Instance;
            if (sender == null || api == null || !api.TryGetObjectFromNetId(packet.Car, out TrainCar car) || car == null)
                return;
            // A guest is not trusted (audit 2026-11-09): a value that is no
            // number is dropped (a NaN went through the clamps and emptied
            // the sand box), a hand pump's On and Off are taken in the order
            // they were sent, and the rest no faster than a hand works.
            if (!Guests.Accept(sender.PlayerId, (FireAction)packet.Action, packet.Value, packet.Seq, api.CurrentTick, api.TICK_RATE))
                return;
            // Letting go of the hand pump is always allowed, from anywhere.
            if ((FireAction)packet.Action != FireAction.HandPumpOff && !Near(sender, car))
            {
                mod.Logger.Warning($"{sender.DisplayName} tried to work {car.ID}'s fire from too far away");
                return;
            }
            var action = (FireAction)packet.Action;
            var zone = packet.Zone >= 0 && packet.Zone < GrateLayout.ZoneCount ? (GrateZone?)packet.Zone : null;
            FireboxRegistry.TryGet(car, out var firebox);
            InjectorRig.TryGet(car, out var rig);
            switch (action)
            {
                case FireAction.Shake:
                    firebox?.ShakeGrate();
                    break;
                case FireAction.Wiggle:
                    firebox?.ShakeGrate(ShakeStroke.Wiggle);
                    break;
                case FireAction.Rake when zone.HasValue:
                    firebox?.Rake(zone.Value);
                    break;
                case FireAction.Slice when zone.HasValue:
                    firebox?.Slice(zone.Value);
                    break;
                case FireAction.Push when zone.HasValue && Enum.IsDefined(typeof(GrateDirection), (int)packet.Direction):
                    firebox?.Push(zone.Value, (GrateDirection)packet.Direction);
                    break;
                case FireAction.HandPumpOn:
                case FireAction.HandPumpOff:
                    // A player pumps one boiler at a time: any other they were
                    // pumping is let go, and only their own hand comes off.
                    if (PumpingBy.TryGetValue(sender.PlayerId, out var pumped) && (pumped != rig || action == FireAction.HandPumpOff))
                    {
                        pumped.RemotePump(sender.PlayerId, false);
                        PumpingBy.Remove(sender.PlayerId);
                    }
                    if (action == FireAction.HandPumpOn && rig != null)
                    {
                        rig.RemotePump(sender.PlayerId, true);
                        PumpingBy[sender.PlayerId] = rig;
                        // Why it does nothing, if it does, as the host's own press is told.
                        Tell(sender, HandPump.Notice(rig.HandPumpStop, InjectorRig.HandPumpMaxPressure - 1f, rig.OwnTanks));
                    }
                    break;
                case FireAction.Hydrant:
                    // An old client's key: the stand's water hose does it now.
                    Tell(sender, FireController.HydrantHint);
                    break;
                case FireAction.SteamLine:
                    if (RealisticOilFirebox.TryGet(car, out var lined))
                        Tell(sender, FireController.ToggleSteamLine(lined));
                    break;
                case FireAction.Shovelful:
                    firebox?.DeliverShovelful(Mathf.Clamp(packet.Value, 0f, MostCoal), zone);
                    break;
                // A guest's own piece of wood or rag, its Multiplayer sharing no items (0.1.16).
                case FireAction.Wood when zone.HasValue:
                    FuelFireboxIntake.Take(car, StartingFuelKind.Wood, 0f, false, zone.Value);
                    break;
                case FireAction.Rag when zone.HasValue:
                    FuelFireboxIntake.Take(car, StartingFuelKind.Rag, Mathf.Clamp(packet.Value, 0f, RagFuel.OilCapacity), packet.Direction == 1, zone.Value);
                    break;
                case FireAction.StoveWood:
                    if (CabooseStoveRig.TryGet(car, out var stoveWood))
                        stoveWood.TakeFuel(StartingFuelKind.Wood, 0f, false);
                    break;
                case FireAction.StoveRag:
                    if (CabooseStoveRig.TryGet(car, out var stoveRag))
                        stoveRag.TakeFuel(StartingFuelKind.Rag, Mathf.Clamp(packet.Value, 0f, RagFuel.OilCapacity), packet.Direction == 1);
                    break;
                case FireAction.StoveIgnite:
                    if (CabooseStoveRig.TryGet(car, out var stoveIgnite))
                        stoveIgnite.TryIgniteFromHost();
                    break;
                case FireAction.StoveDoorToggle:
                    if (CabooseStoveRig.TryGet(car, out var stoveDoor) && stoveDoor.ToggleFallbackDoorFromHost())
                        Tell(sender, stoveDoor.FallbackDoorOpen ? "Caboose stove door opened" : "Caboose stove door shut");
                    break;
                case FireAction.FiremanMode when FiremanRig.TryGet(car, out var fireman)
                                                 && Enum.IsDefined(typeof(FiremanMode), (int)packet.Value):
                    fireman.SetMode((FiremanMode)(int)packet.Value);
                    Tell(sender, $"Fireman: {(FiremanMode)(int)packet.Value}");
                    break;
                case FireAction.FiremanCall when FiremanRig.TryGet(car, out var called)
                                                 && Enum.IsDefined(typeof(FiremanCall), (int)packet.Value):
                    called.Fireman.Call = (FiremanCall)(int)packet.Value;
                    break;
                case FireAction.Sand:
                    if (RealisticOilFirebox.TryGet(car, out var oil))
                    {
                        var thrown = TakeSand(car, Mathf.Clamp(packet.Value, 0f, MostSand));
                        if (thrown > 0f)
                            oil.ThrowSand(thrown);
                    }
                    break;
            }
        }

        private static void Tell(IPlayer player, string text)
        {
            if (!string.IsNullOrEmpty(text))
                MultiplayerAPI.Server?.SendSerializablePacketToPlayer(new NoticePacket { Text = text }, player);
        }

        // On the loco, on a car coupled to it (its tender), or within reach.
        private static bool Near(IPlayer player, TrainCar car)
        {
            var on = player.OccupiedCar;
            if (on == car)
                return true;
            if (on != null && new[] { car.frontCoupler, car.rearCoupler }.Any(c => c != null && c.coupledTo != null && c.coupledTo.train == on))
                return true;
            return (player.Position - car.transform.position).sqrMagnitude <= Reach * Reach;
        }

        // The loco's own sand, taken on the host for a client's throw.
        private static float TakeSand(TrainCar car, float kg)
        {
            var flow = car.SimController != null ? car.SimController.SimulationFlow : null;
            var sand = flow?.OrderedSimComps.OfType<ResourceContainer>().FirstOrDefault(c => c.resourceType == ResourceContainerType.SAND);
            if (sand == null)
                return 0f;
            var taken = Mathf.Min(kg, Mathf.Max(0f, sand.amountReadOut.Value));
            if (taken > 0f)
                sand.consumeExtIn.Value = taken;
            return taken;
        }

        // A player who leaves lets go of the hand pump.
        private static void OnPlayerLeft(IPlayer player)
        {
            try
            {
                StandSync.PlayerLeft(player);
                if (player == null)
                    return;
                Leaving.RemoveAll(l => l.Player.PlayerId == player.PlayerId);
                Matched.Remove(player.PlayerId);
                FloorTold.Remove(player.PlayerId);
                SettingsTold.Remove(player.PlayerId);
                Hellos.Left(player.PlayerId);
                Guests.Forget(player.PlayerId);
                StartingFuelSync.Forget(player.PlayerId);
                if (PumpingBy.TryGetValue(player.PlayerId, out var rig))
                {
                    rig.RemotePump(player.PlayerId, false);
                    PumpingBy.Remove(player.PlayerId);
                }
            }
            catch (Exception e)
            {
                Faults.Report("the multiplayer add-on's player leave", null, e);
            }
        }
    }

    /// <summary>
    /// On a client, the Multiplayer mod instantiates a car before it gives it
    /// the host's GUID, and <c>TrainCar.Awake</c> builds its sim there, so the
    /// GUID is told to the S282's conversion for as long as the car is built
    /// (as <c>CarSpawner.SpawnLoadedCar</c>'s is for a save's).
    /// </summary>
    internal static class SpawnedCarGuid
    {
        private static FieldInfo carGuid;

        internal static MethodInfo Target()
        {
            var method = AccessTools.Method(AccessTools.TypeByName("Multiplayer.Components.Networking.Train.NetworkedCarSpawner"), "SpawnCar");
            var part = method?.GetParameters().FirstOrDefault()?.ParameterType;
            carGuid = part != null ? AccessTools.Field(part, "CarGuid") : null;
            return carGuid?.FieldType == typeof(string) ? method : null;
        }

        internal static void Install(string harmonyId, Action<string> warning)
        {
            try
            {
                var target = Target();
                if (target == null)
                {
                    warning("The Multiplayer mod's car spawning isn't as expected; a guest's S282s are built for coal or oil as the host's fleet is");
                    return;
                }
                new Harmony(harmonyId).Patch(target,
                    prefix: new HarmonyMethod(typeof(SpawnedCarGuid), nameof(Before)),
                    finalizer: new HarmonyMethod(typeof(SpawnedCarGuid), nameof(After)));
            }
            catch (Exception e)
            {
                warning("Could not follow the Multiplayer mod's car spawning; a guest's S282s are built for coal or oil as the host's fleet is: " + e.Message);
            }
        }

        private static void Before(object[] __args, out S282OilConversion.SpawnScope __state) =>
            __state = S282OilConversion.Spawning(carGuid.GetValue(__args[0]) as string);

        private static Exception After(Exception __exception, S282OilConversion.SpawnScope __state)
        {
            S282OilConversion.Spawned(__state);
            return __exception;
        }
    }

    /// <summary>Tells <see cref="Integration.OnCarDeleted"/> of each car as the game deletes it, its GUID and network ID still on it.</summary>
    internal static class DeletedCars
    {
        internal static MethodInfo Target() => AccessTools.Method(typeof(CarSpawner), "FireCarAboutToBeDeleted", new[] { typeof(TrainCar) });

        internal static void Install(string harmonyId, Action<string> warning)
        {
            try
            {
                var target = Target();
                if (target == null)
                {
                    warning("The game's car deleting isn't as expected; an S282 brought back in a session may be built on a guest as it was before");
                    return;
                }
                new Harmony(harmonyId).Patch(target, prefix: new HarmonyMethod(typeof(DeletedCars), nameof(Before)));
            }
            catch (Exception e)
            {
                warning("Could not follow the game's car deleting; an S282 brought back in a session may be built on a guest as it was before: " + e.Message);
            }
        }

        private static void Before(TrainCar __0) => Integration.OnCarDeleted(__0);
    }

    /// <summary>
    /// Tells <see cref="Integration.OnCarNumbered"/> of each car as the game gives it an existing GUID, as the
    /// Multiplayer mod does a guest's car it spawns, pooled ones again: the only way a guest's comes by one, and a
    /// snapshot is shown on none without.
    /// </summary>
    internal static class NumberedCars
    {
        internal static MethodInfo Target() => AccessTools.Method(typeof(TrainCar), nameof(TrainCar.InitializeExistingLogicCar), new[] { typeof(string), typeof(string) });

        internal static void Install(string harmonyId, Action<string> warning)
        {
            try
            {
                var target = Target();
                if (target == null)
                {
                    warning("The game's car numbering isn't as expected; a car brought back in a session may show a guest its last state from before, for a moment");
                    return;
                }
                new Harmony(harmonyId).Patch(target, prefix: new HarmonyMethod(typeof(NumberedCars), nameof(Before)));
            }
            catch (Exception e)
            {
                warning("Could not follow the game's car numbering; a car brought back in a session may show a guest its last state from before, for a moment: " + e.Message);
            }
        }

        // A car that has one keeps it: the game does nothing then.
        private static void Before(TrainCar __instance)
        {
            if (__instance.logicCar == null)
                Integration.OnCarNumbered(__instance);
        }
    }

    /// <summary>
    /// On the host, the fittings and the snapshots' count go ahead of each trainset the Multiplayer mod sends to be
    /// spawned (<see cref="Integration.BeforeSpawn"/>). Its API sends reliably but unordered, and the trainset goes
    /// in order, so they could still land after it: they are sent here as the API sends them but in
    /// order too, on the trainset's own channel. Where the mod's parts for that aren't as expected, the
    /// API's send is used.
    /// </summary>
    internal static class FittingsBeforeSpawn
    {
        // How a packet of one type is sent in order: in the mod's wrapper of it, by its send of that.
        private sealed class Route
        {
            public Type Wrapper;
            public PropertyInfo Packet;
            public MethodInfo Send;
        }

        private static readonly Dictionary<Type, Route> Routes = new Dictionary<Type, Route>();
        private static MethodInfo peerOf;
        private static FieldInfo providerServer;
        private static object ordered;
        private static PropertyInfo loadStateProp;
        private static object readyForTrainSets;

        internal static MethodInfo Target()
        {
            var method = AccessTools.Method(AccessTools.TypeByName("Multiplayer.Networking.Managers.Server.NetworkServer"), "SendSpawnTrainset");
            var parts = method?.GetParameters();
            return parts != null && parts.Length >= 3 && parts[0].ParameterType == typeof(List<TrainCar>) && parts[2].ParameterType == typeof(bool) ? method : null;
        }

        internal static MethodInfo LoadStateTarget()
        {
            var method = AccessTools.Method(AccessTools.TypeByName("Multiplayer.Networking.Managers.Server.NetworkServer"), "OnServerboundLoadStateUpdatePacket");
            var parts = method?.GetParameters();
            if (parts == null || parts.Length != 2)
                return null;
            var prop = AccessTools.Property(parts[0].ParameterType, "LoadState");
            if (prop == null || !prop.PropertyType.IsEnum)
                return null;
            try
            {
                readyForTrainSets = Enum.Parse(prop.PropertyType, "ReadyForTrainSets");
                loadStateProp = prop;
                return method;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Finds what an ordered send takes; false if the mod's parts aren't as expected.</summary>
        internal static bool Bind()
        {
            Routes.Clear();
            try
            {
                var open = AccessTools.TypeByName("Multiplayer.API.ExternalSerializablePacketWrapper`1");
                var server = AccessTools.TypeByName("Multiplayer.Networking.Managers.Server.NetworkServer");
                var generic = AccessTools.Method(AccessTools.TypeByName("Multiplayer.Networking.Managers.NetworkManager"), "SendNetSerializablePacket");
                peerOf = AccessTools.PropertyGetter(AccessTools.TypeByName("Multiplayer.API.ServerPlayerWrapper"), "Peer");
                providerServer = AccessTools.Field(AccessTools.TypeByName("Multiplayer.API.ServerAPIProvider"), "server");
                var parts = generic?.GetParameters();
                if (open == null || server == null || peerOf == null || generic == null || !generic.IsGenericMethodDefinition || parts.Length != 3
                    || !parts[0].ParameterType.IsAssignableFrom(peerOf.ReturnType) || !parts[2].ParameterType.IsEnum || !generic.DeclaringType.IsAssignableFrom(server))
                    return false;
                ordered = Enum.Parse(parts[2].ParameterType, "ReliableOrdered");
                foreach (var type in new[] { typeof(SessionSettingsPacket), typeof(FittingsPacket), typeof(SnapshotFloorPacket) })
                {
                    var wrapper = open.MakeGenericType(type);
                    var packet = AccessTools.Property(wrapper, "Packet");
                    if (packet == null)
                    {
                        Routes.Clear();
                        return false;
                    }
                    Routes[type] = new Route { Wrapper = wrapper, Packet = packet, Send = generic.MakeGenericMethod(wrapper) };
                }
                return true;
            }
            catch
            {
                Routes.Clear();
                return false;
            }
        }

        internal static void Install(string harmonyId, Action<string> warning)
        {
            try
            {
                var target = Target();
                if (target == null)
                {
                    warning("The Multiplayer mod's sending of spawned cars isn't as expected; its guests hear of one's fittings within half a second");
                    return;
                }
                if (!Bind())
                    warning("The Multiplayer mod's sending isn't as expected; a spawned car's fittings are sent ahead of it, but could land after it");
                var harmony = new Harmony(harmonyId);
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(FittingsBeforeSpawn), nameof(Before)));
                var loadState = LoadStateTarget();
                if (loadState != null)
                    harmony.Patch(loadState, prefix: new HarmonyMethod(typeof(FittingsBeforeSpawn), nameof(BeforeLoadState)) { priority = Priority.First });
            }
            catch (Exception e)
            {
                warning("Could not follow the Multiplayer mod's sending of spawned cars; its guests hear of one's fittings within half a second: " + e.Message);
            }
        }

        /// <summary>The in-order send of the API's server; one that sends nothing where its parts aren't as expected.</summary>
        internal static Func<ISerializablePacket, IPlayer, bool> Over(IServer apiServer)
        {
            object networkServer = providerServer != null && apiServer != null && providerServer.DeclaringType.IsInstanceOfType(apiServer)
                ? providerServer.GetValue(apiServer)
                : null;
            return (packet, guest) => networkServer != null && InOrder(networkServer, packet, guest);
        }

        private static void Before(object __instance, List<TrainCar> __0, bool __2) =>
            Integration.BeforeSpawn(__0, __2, (packet, guest) => InOrder(__instance, packet, guest));

        private static void BeforeLoadState(object __instance, object __0, object __1)
        {
            if (__0 == null || loadStateProp == null || !Equals(loadStateProp.GetValue(__0), readyForTrainSets))
                return;
            Integration.BeforeJoinTrainSets(__1, (packet, guest) => InOrder(__instance, packet, guest), PeerOf);
        }

        private static object PeerOf(IPlayer guest) =>
            peerOf != null && guest != null && peerOf.DeclaringType.IsInstanceOfType(guest) ? peerOf.Invoke(guest, null) : null;

        private static bool InOrder(object server, ISerializablePacket packet, IPlayer guest)
        {
            if (!Routes.TryGetValue(packet.GetType(), out var route) || guest == null || !peerOf.DeclaringType.IsInstanceOfType(guest))
                return false;
            try
            {
                var peer = peerOf.Invoke(guest, null);
                if (peer == null)
                    return false;
                var wrap = Activator.CreateInstance(route.Wrapper);
                route.Packet.SetValue(wrap, packet);
                route.Send.Invoke(server, new[] { peer, wrap, ordered });
                return true;
            }
            catch (Exception e)
            {
                Faults.Report("what is sent in order ahead of a spawned car", null, e);
                return false;
            }
        }
    }
}
