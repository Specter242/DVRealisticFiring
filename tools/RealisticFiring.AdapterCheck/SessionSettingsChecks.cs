using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Verifies automatic host-settings inheritance for multiplayer sessions:
    /// wire validation, guest session overlay without mutating saved Settings,
    /// mid-session live updates, clean restore on disconnect, terminal timeout
    /// and pre-settings car-spawn guards, per-guest delivery &amp; sequence stability,
    /// shovel wheel preservation, preset/tablet guards, pending restart-only visual
    /// isolation, canonical shovelful precision, and Shape() compatibility.
    /// </summary>
    internal static class SessionSettingsChecks
    {
        private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Static;

        public static void Run(Action<bool, string> check)
        {
            CheckPacketWire(check);
            CheckGuestOverrideAndRestore(check);
            CheckLateTimeoutAndPreSpawnGuards(check);
            CheckHostDeliveryAndSequenceStability(check);
            CheckWheelAndPresetAndVisualAndPrecisionGuards(check);
            CheckShapeAndDifferences(check);
            CheckRegistrationAndOrderedRoute(check);
        }

        private static byte[] Serialize(Multiplayer.SessionSettingsPacket packet)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                packet.Serialize(w);
                return ms.ToArray();
            }
        }

        private static Multiplayer.SessionSettingsPacket Deserialize(byte[] data)
        {
            var packet = new Multiplayer.SessionSettingsPacket();
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms))
                packet.Deserialize(r);
            return packet;
        }

        private static void CheckPacketWire(Action<bool, string> check)
        {
            var expected = new HostGameplaySettings(
                SessionFlags.AllMask,
                LiveSettingsFlags.RealisticCylinders | LiveSettingsFlags.StartupShovelBoost,
                7.5f);
            var sent = new Multiplayer.SessionSettingsPacket { Settings = expected, Seq = 42 };
            var bytes = Serialize(sent);
            var got = Deserialize(bytes);
            check(bytes.Length == Multiplayer.SessionSettingsPacket.WireBytes
                  && bytes.Length == 9
                  && got.Valid && got.Seq == 42 && got.Settings == expected,
                "SessionSettingsPacket round-trips all 13 session flags, live flags, shovelful, and seq in 9 bytes");

            var shortRejected = Enumerable.Range(0, bytes.Length).All(n => !Deserialize(bytes.Take(n).ToArray()).Valid);
            var extraRejected = !Deserialize(bytes.Concat(new byte[] { 0 }).ToArray()).Valid;
            check(shortRejected && extraRejected,
                "SessionSettingsPacket rejects any truncated or trailing-byte payload");

            byte[] Raw(ushort sessionBits, byte liveBits, float shovelful, ushort seq)
            {
                using (var ms = new MemoryStream())
                using (var w = new BinaryWriter(ms))
                {
                    w.Write(sessionBits);
                    w.Write(liveBits);
                    w.Write(shovelful);
                    w.Write(seq);
                    return ms.ToArray();
                }
            }
            var badSessionBit = !Deserialize(Raw((ushort)(1 << 15), 0, 6f, 1)).Valid;
            var badLiveBit = !Deserialize(Raw(0, (byte)(1 << 4), 6f, 1)).Valid;
            var badNaN = !Deserialize(Raw(0, 0, float.NaN, 1)).Valid;
            var badInf = !Deserialize(Raw(0, 0, float.PositiveInfinity, 1)).Valid;
            var badLow = !Deserialize(Raw(0, 0, 0.5f, 1)).Valid;
            var badHigh = !Deserialize(Raw(0, 0, 9.0f, 1)).Valid;
            check(badSessionBit && badLiveBit && badNaN && badInf && badLow && badHigh,
                "SessionSettingsPacket rejects unknown flag bits, non-finite values, and out-of-range shovelful");
            var plain = new Settings();
            var hot = new Settings { HotWaterAtEveryStand = true };
            check(!plain.HotWaterAtEveryStand && !Session.From(plain).HotWaterStands
                && (Session.From(hot).ToFlags() & SessionFlags.HotWaterStands) != 0,
                "hot water at every stand is off as it comes, and a player's choice of it goes to guests as a session flag (tracker #182)");
        }

        private static void CheckGuestOverrideAndRestore(Action<bool, string> check)
        {
            var savedSettings = Main.Settings;
            var sessionField = typeof(Main).GetField("session", Hidden);
            var savedSession = sessionField?.GetValue(null);
            try
            {
                Multiplayer.Integration.OnClientStopped();
                var guest = new Settings
                {
                    ReplaceStockFireboxes = false,
                    RealisticSmoke = true,
                    CustomSmokeEffects = true,
                    RealisticInjectors = false,
                    SeparateInjectorSteamValve = false,
                    FusiblePlugs = false,
                    RealisticOilBurners = false,
                    FitBoosters = false,
                    FitFeedPumps = false,
                    S282Stoker = Upgrades.UpgradeRule.NeverFitted,
                    StokerJams = false,
                    S282FeedPump = Upgrades.UpgradeRule.NeverFitted,
                    S282Booster = Upgrades.UpgradeRule.NeverFitted,
                    S282OilBurner = Upgrades.UpgradeRule.NeverFitted,
                    S060OilBurner = Upgrades.UpgradeRule.NeverFitted,
                    UnlistedLocomotives = false,
                    RealisticCylinders = false,
                    CabooseStove = false,
                    StartupShovelBoost = false,
                    ShovelfulMass = 3f,
                    ScoopMass = 0f,
                };
                Main.Settings = guest;
                sessionField?.SetValue(null, Session.From(guest));
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);

                // Invalid packet ignored before any valid host settings.
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Valid = false, Seq = 1 });
                var ignoredInvalid = !Main.HostOverridesActive && !Main.ReplacementEnabled;

                // Valid host settings override all 13 sim flags + 4 live settings without mutating guest Settings.
                var hostFirst = new HostGameplaySettings(
                    SessionFlags.AllMask,
                    LiveSettingsFlags.AllMask,
                    7.5f);
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = hostFirst, Seq = 10 });

                var sessionApplied = Main.HostOverridesActive
                    && guest.HostOverridesActive
                    && Main.Session.RealisticFireboxes
                    && Main.Session.RealisticInjectors
                    && Main.Session.InjectorSteamValves
                    && Main.Session.FusiblePlugs
                    && Main.Session.RetrofitS282Stoker
                    && Main.Session.StokerJams
                    && Main.Session.S282FeedPump
                    && Main.Session.S282Booster
                    && Main.Session.S282OilBurner
                    && Main.Session.S060OilBurner
                    && Main.Session.FitBoosters
                    && Main.Session.FitFeedPumps
                    && Main.Session.RealisticOilBurners
                    && Main.Session.UnlistedEngines
                    && Main.Session.HotWaterStands
                    && Main.Session.RealisticSmoke
                    && Main.Session.CustomSmokeEffects
                    && Main.ReplacementEnabled
                    && Main.RealisticInjectorsEnabled
                    && Main.RealisticSmokeEnabled;

                var liveApplied = Main.EffectiveRealisticCylinders
                    && Main.EffectiveCabooseStove
                    && Main.EffectiveStartupShovelBoost
                    && Math.Abs(Main.EffectiveShovelful - 7.5f) < 1e-4f
                    && Math.Abs(Main.Settings.Scoop - 7.5f) < 1e-4f
                    && StartingSupplies.SuppliesEnabled;

                var savedUntouched = !guest.ReplaceStockFireboxes
                    && !guest.HotWaterAtEveryStand
                    && !guest.RealisticInjectors
                    && !guest.RealisticCylinders
                    && !guest.CabooseStove
                    && !guest.StartupShovelBoost
                    && Math.Abs(guest.ShovelfulMass - 3f) < 1e-4f;

                check(ignoredInvalid && sessionApplied && liveApplied && savedUntouched,
                    "OnSessionSettings overrides guest session and live gameplay settings without mutating saved Settings");

                // Out-of-order / stale seq is ignored.
                var stale = new HostGameplaySettings(SessionFlags.None, LiveSettingsFlags.None, 2f);
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = stale, Seq = 9 });
                var staleRejected = Main.EffectiveCabooseStove && Math.Abs(Main.EffectiveShovelful - 7.5f) < 1e-4f;

                // Newer mid-session live update updates Live + Shovelful while keeping initial host SessionFlags frozen.
                var liveUpdate = new HostGameplaySettings(SessionFlags.None, LiveSettingsFlags.None, 4.0f);
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = liveUpdate, Seq = 11 });
                var liveUpdated = Main.Session.RealisticFireboxes
                    && Main.ReplacementEnabled
                    && !Main.EffectiveRealisticCylinders
                    && !Main.EffectiveCabooseStove
                    && !Main.EffectiveStartupShovelBoost
                    && Math.Abs(Main.EffectiveShovelful - 4.0f) < 1e-4f
                    && Math.Abs(Main.Settings.Scoop - 4.0f) < 1e-4f;

                check(staleRejected && liveUpdated,
                    "SessionSettingsPacket enforces wrapping Seq order and updates live settings mid-session while keeping host session flags frozen");

                // Disconnect restores guest's own session & live settings cleanly.
                Multiplayer.Integration.OnClientStopped();
                var restored = !Main.HostOverridesActive
                    && !guest.HostOverridesActive
                    && !Main.Session.RealisticFireboxes
                    && !Main.Session.RealisticInjectors
                    && !Main.ReplacementEnabled
                    && !Main.RealisticInjectorsEnabled
                    && !Main.RealisticSmokeEnabled
                    && !Main.EffectiveRealisticCylinders
                    && !Main.EffectiveCabooseStove
                    && !Main.EffectiveStartupShovelBoost
                    && Math.Abs(Main.EffectiveShovelful - 3f) < 1e-4f
                    && Math.Abs(Main.Settings.Scoop - 3f) < 1e-4f
                    && !StartingSupplies.SuppliesEnabled;
                check(restored,
                    "OnClientStopped clears host overrides and restores the guest's own session and gameplay settings");
            }
            finally
            {
                Multiplayer.Integration.OnClientStopped();
                Main.Settings = savedSettings;
                sessionField?.SetValue(null, savedSession);
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);
            }
        }

        private static void CheckLateTimeoutAndPreSpawnGuards(Action<bool, string> check)
        {
            var savedSettings = Main.Settings;
            var sessionField = typeof(Main).GetField("session", Hidden);
            var savedSession = sessionField?.GetValue(null);
            var integration = typeof(Multiplayer.Integration);
            var joinField = integration.GetField("Join", Hidden);
            var timedOutField = integration.GetField("joinSettingsTimedOut", Hidden);
            var modField = integration.GetField("mod", Hidden);
            var oldMod = modField.GetValue(null);
            var entry = new UnityModManagerNet.UnityModManager.ModEntry(
                new UnityModManagerNet.UnityModManager.ModInfo { Id = "RealisticFiring", Version = "1.0.0" }, "");
            try
            {
                modField.SetValue(null, entry);
                var guest = new Settings { ReplaceStockFireboxes = false, CabooseStove = false };
                Main.Settings = guest;
                sessionField?.SetValue(null, Session.From(guest));
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);

                // Case 1: 30s timeout fires before host settings arrive -> terminal for this join.
                Multiplayer.Integration.OnClientStopped();
                var join = (JoinWait)joinField.GetValue(null);
                join.Begin(0.0);
                join.Wait();
                for (var t = 1.0; t <= 31.0; t += 1.0)
                    join.Advance(t);
                integration.GetMethod("StopOverdueWaitForFittings", Hidden).Invoke(null, null);
                var timedOutLatch = (bool)timedOutField.GetValue(null) && !join.HelloPending;

                var hostSettings = new HostGameplaySettings(SessionFlags.AllMask, LiveSettingsFlags.AllMask, 7.0f);
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = hostSettings, Seq = 5 });
                var rejectedAfterTimeout = !Main.HostOverridesActive && !Main.ReplacementEnabled && !Main.EffectiveCabooseStove;

                // Case 2: a guest car spawns via OnCarNumbered before host settings arrive -> late settings cannot flip sim graphs mid-session.
                Multiplayer.Integration.OnClientStopped();
                var dummyCar = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
                Multiplayer.Integration.OnCarNumbered(dummyCar);
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = hostSettings, Seq = 6 });
                var rejectedAfterSpawn = !Main.HostOverridesActive && !Main.ReplacementEnabled && !Main.EffectiveCabooseStove;

                // Case 3: failed RegisterReadyBlock STILL arms the 30 s settings deadline, so a late packet after 30 s is rejected.
                Multiplayer.Integration.OnClientStopped();
                var mpApiType = AccessTools.TypeByName("MPAPI.MultiplayerAPI");
                var instanceField = AccessTools.Field(mpApiType, "_instance");
                var oldInstance = instanceField.GetValue(null);
                try
                {
                    instanceField.SetValue(null, PerLocoUpgradesChecks.Fake.Of("IMultiplayerAPI", (name, _) =>
                        name == "get_IsHost" ? (object)false : null));
                    var throwingClient = PerLocoUpgradesChecks.Fake.Of("IClient", (name, _) =>
                    {
                        if (name == "RegisterReadyBlock")
                            throw new NotSupportedException("simulated RegisterReadyBlock failure");
                        return null;
                    });
                    join.Begin(0.0);
                    integration.GetMethod("WaitForFittings", Hidden).Invoke(null, new[] { throwingClient });
                    var armedDespiteBlockError = join.Waiting;
                    for (var t = 1.0; t <= 31.0; t += 1.0)
                        join.Advance(t);
                    integration.GetMethod("StopOverdueWaitForFittings", Hidden).Invoke(null, null);
                    Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = hostSettings, Seq = 60 });
                    var rejectedAfterBlockFailureTimeout = armedDespiteBlockError && (bool)timedOutField.GetValue(null) && !Main.HostOverridesActive;

                    // Case 4: partial timeout (settings arrived, fittings timed out) preserves active host settings and does NOT set joinSettingsTimedOut.
                    Multiplayer.Integration.OnClientStopped();
                    join.Begin(0.0);
                    join.Wait();
                    Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = hostSettings, Seq = 61 });
                    for (var t = 1.0; t <= 31.0; t += 1.0)
                        join.Advance(t);
                    integration.GetMethod("StopOverdueWaitForFittings", Hidden).Invoke(null, null);
                    var partialKeptHostSettings = Main.HostOverridesActive && !(bool)timedOutField.GetValue(null);

                    // Case 5: fresh session clears all latches and accepts host settings normally.
                    Multiplayer.Integration.OnClientStopped();
                    Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = hostSettings, Seq = 7 });
                    var acceptedFresh = Main.HostOverridesActive && Main.ReplacementEnabled && Main.EffectiveCabooseStove;

                    check(timedOutLatch && rejectedAfterTimeout && rejectedAfterSpawn && rejectedAfterBlockFailureTimeout && partialKeptHostSettings && acceptedFresh,
                        $"late host settings after 30 s timeout (even if RegisterReadyBlock fails) or after first guest car spawn are rejected until a fresh join, while partial fittings timeout keeps active host settings ({timedOutLatch} {rejectedAfterTimeout} {rejectedAfterSpawn} {rejectedAfterBlockFailureTimeout} {partialKeptHostSettings} {acceptedFresh})");
                }
                finally
                {
                    instanceField.SetValue(null, oldInstance);
                }
            }
            finally
            {
                Multiplayer.Integration.OnClientStopped();
                modField.SetValue(null, oldMod);
                Main.Settings = savedSettings;
                sessionField?.SetValue(null, savedSession);
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);
            }
        }

        private static void CheckHostDeliveryAndSequenceStability(Action<bool, string> check)
        {
            var savedSettings = Main.Settings;
            var sessionField = typeof(Main).GetField("session", Hidden);
            var savedSession = sessionField?.GetValue(null);
            var integration = typeof(Multiplayer.Integration);
            var mpApiType = AccessTools.TypeByName("MPAPI.MultiplayerAPI");
            var instanceField = AccessTools.Field(mpApiType, "_instance");
            var serverField = AccessTools.Field(mpApiType, "_server");
            var oldInstance = instanceField.GetValue(null);
            var oldServer = serverField.GetValue(null);
            var matched = (IDictionary)integration.GetField("Matched", Hidden).GetValue(null);
            var routes = (IDictionary)typeof(Multiplayer.FittingsBeforeSpawn).GetField("Routes", Hidden).GetValue(null);
            var sendTo = integration.GetMethods(Hidden).Single(m => m.Name == "SendSessionSettingsTo" && m.GetParameters().Length == 1);
            var sendTick = integration.GetMethod("SendSessionSettings", Hidden);
            var forgetSent = integration.GetMethod("ForgetSessionSettingsSent", Hidden);

            try
            {
                routes.Clear();
                matched.Clear();
                forgetSent.Invoke(null, null);

                var host = new Settings { CabooseStove = true, RealisticCylinders = true, StartupShovelBoost = true, ShovelfulMass = 6f };
                Main.Settings = host;
                sessionField?.SetValue(null, Session.From(host));

                var sentByPlayer = new Dictionary<byte, List<Multiplayer.SessionSettingsPacket>>
                {
                    [1] = new List<Multiplayer.SessionSettingsPacket>(),
                    [2] = new List<Multiplayer.SessionSettingsPacket>(),
                };
                byte throwForPlayer = 0;

                object MakePlayer(byte id) => PerLocoUpgradesChecks.Fake.Of("IPlayer", (name, _) =>
                {
                    switch (name)
                    {
                        case "get_PlayerId": return id;
                        case "get_IsHost": return false;
                        case "get_DisplayName": return "Guest" + id;
                        default: return null;
                    }
                });
                var g1 = MakePlayer(1);
                var g2 = MakePlayer(2);

                var fakeApi = PerLocoUpgradesChecks.Fake.Of("IMultiplayerAPI", (name, _) =>
                {
                    switch (name)
                    {
                        case "get_IsConnected": return true;
                        case "get_IsHost": return true;
                        case "get_IsSinglePlayer": return false;
                        default: return null;
                    }
                });
                var fakeServer = PerLocoUpgradesChecks.Fake.Of("IServer", (name, args) =>
                {
                    if (name == "SendSerializablePacketToPlayer" && args[0] is Multiplayer.SessionSettingsPacket pkt)
                    {
                        var pid = (byte)args[1].GetType().GetProperty("PlayerId").GetValue(args[1]);
                        if (pid == throwForPlayer)
                            throw new InvalidOperationException("simulated send failure");
                        sentByPlayer[pid].Add(pkt);
                    }
                    return null;
                });
                instanceField.SetValue(null, fakeApi);
                serverField.SetValue(null, fakeServer);

                // 1. Sequence stability: 500 repeated targeted replies (repeat hellos / joins) with unchanged settings
                // reuse the exact same authoritative Seq and never drift connected guests.
                matched[(byte)1] = g1;
                sendTo.Invoke(null, new object[] { g1 });
                var seqA = sentByPlayer[1].Last().Seq;
                for (var i = 0; i < 500; i++)
                    sendTo.Invoke(null, new object[] { g2 });
                var seqStable = sentByPlayer[2].Count == 500 && sentByPlayer[2].All(p => p.Seq == seqA);

                // 2. A -> B -> A divergence: Guest 1 has A, host changes to B and Guest 2 joins on B, host returns
                // to A before next tick -> next SendSessionSettings updates Guest 2 back to A with a newer Seq.
                sentByPlayer[1].Clear();
                sentByPlayer[2].Clear();
                host.CabooseStove = false; // B
                matched[(byte)2] = g2;
                sendTo.Invoke(null, new object[] { g2 });
                var g2GotB = sentByPlayer[2].Count == 1 && !sentByPlayer[2][0].Settings.CabooseStove && Shed.ShedNet.Newer(sentByPlayer[2][0].Seq, seqA);
                var seqB = sentByPlayer[2][0].Seq;
                host.CabooseStove = true; // back to A before tick!
                sendTick.Invoke(null, null);
                var g2RevertedToA = sentByPlayer[2].Count == 2 && sentByPlayer[2][1].Settings.CabooseStove && Shed.ShedNet.Newer(sentByPlayer[2][1].Seq, seqB);

                // 3. Send failure resilience: throwing on Guest 1 does not skip Guest 2 on the same tick,
                // and Guest 1 is retried cleanly on the next tick once the failure clears.
                sentByPlayer[1].Clear();
                sentByPlayer[2].Clear();
                host.RealisticCylinders = false; // C
                throwForPlayer = 1;
                sendTick.Invoke(null, null);
                var g2StillGotC = sentByPlayer[2].Count == 1 && !sentByPlayer[2][0].Settings.RealisticCylinders;
                var g1FailedFirst = sentByPlayer[1].Count == 0;
                throwForPlayer = 0;
                sendTick.Invoke(null, null);
                var g1RetriedAndSucceeded = sentByPlayer[1].Count == 1 && !sentByPlayer[1][0].Settings.RealisticCylinders
                    && sentByPlayer[2].Count == 1; // Guest 2 not sent a duplicate

                check(seqStable && g2GotB && g2RevertedToA && g2StillGotC && g1FailedFirst && g1RetriedAndSucceeded,
                    $"host settings delivery keeps Seq stable across repeat hellos, resolves A->B->A divergence, and isolates/retries failed sends ({seqStable} {g2GotB} {g2RevertedToA} {g2StillGotC} {g1FailedFirst} {g1RetriedAndSucceeded})");
            }
            finally
            {
                matched.Clear();
                forgetSent.Invoke(null, null);
                instanceField.SetValue(null, oldInstance);
                serverField.SetValue(null, oldServer);
                Main.Settings = savedSettings;
                sessionField?.SetValue(null, savedSession);
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);
            }
        }

        private static void CheckWheelAndPresetAndVisualAndPrecisionGuards(Action<bool, string> check)
        {
            var savedSettings = Main.Settings;
            var sessionField = typeof(Main).GetField("session", Hidden);
            var savedSession = sessionField?.GetValue(null);
            try
            {
                Multiplayer.Integration.OnClientStopped();

                // 1. Canonical shovelful precision: host 4.54f normalizes identically to 4.5f everywhere.
                var precSettings = new Settings { ShovelfulMass = 4.54f };
                Main.Settings = precSettings;
                sessionField?.SetValue(null, Session.From(precSettings));
                var hostCaptured = Multiplayer.Integration.CurrentHostGameplaySettings();
                var canonicalMatch = Math.Abs(precSettings.Shovelful - 4.5f) < 1e-4f
                    && Math.Abs(Main.EffectiveShovelful - 4.5f) < 1e-4f
                    && Math.Abs(hostCaptured.Shovelful - 4.5f) < 1e-4f;

                // 2. Pending restart-only smoke preferences do NOT leak early when joining a host.
                var guest = new Settings
                {
                    ReplaceStockFireboxes = false,
                    RealisticSmoke = true,
                    CustomSmokeEffects = false,
                    StokerJams = true,
                    ShovelfulMass = 8f,
                    ScoopMass = 5f,
                };
                Main.Settings = guest;
                sessionField?.SetValue(null, Session.From(guest));
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);
                // Mutate restart-only visual preferences AFTER load (without restarting).
                guest.RealisticSmoke = false;
                guest.CustomSmokeEffects = true;

                var host = new HostGameplaySettings(SessionFlags.AllMask, LiveSettingsFlags.AllMask, 3.0f);
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket { Settings = host, Seq = 20 });
                var visualsFrozen = Main.Session.RealisticSmoke && !Main.Session.CustomSmokeEffects;

                // 3. Wheel click at limit (and wheel scroll in MP) never erases guest's saved 5 kg ScoopMass.
                var saveOnLimit = ShovelfulWheel.ApplyWheelStep(guest, up: true, out var upAfter, out var upLargest, out var upFull, out var upAtLimit);
                var limitPreserved = !saveOnLimit && upAtLimit && upFull && Math.Abs(upAfter - 3.0f) < 1e-4f
                    && Math.Abs(upLargest - 3.0f) < 1e-4f && Math.Abs(guest.ScoopMass - 5f) < 1e-4f;

                var saveOnDown = ShovelfulWheel.ApplyWheelStep(guest, up: false, out var downAfter, out _, out var downFull, out var downAtLimit);
                var downInMemoryOnly = !saveOnDown && !downAtLimit && !downFull
                    && Math.Abs(downAfter - 2.5f) < 1e-4f
                    && Math.Abs(guest.Scoop - 2.5f) < 1e-4f
                    && Math.Abs(guest.ScoopMass - 5f) < 1e-4f;

                // 4. Difficulty presets preserve locked StokerJams while host overrides are active.
                guest.StokerJams = true;
                guest.ApplyRelaxed();
                var relaxedPreserved = guest.StokerJams;
                guest.StokerJams = false;
                guest.ApplyStandard();
                var standardPreserved = !guest.StokerJams;

                // 5. Prototype and maker-fit automatic fire doors follow the host's rule in both directions.
                var cachedPtr = AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");
                var hudson = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
                cachedPtr.SetValue(hudson, new IntPtr(9101));
                var hudsonLivery = (DV.ThingTypes.TrainCarLivery)FormatterServices.GetUninitializedObject(typeof(DV.ThingTypes.TrainCarLivery));
                cachedPtr.SetValue(hudsonLivery, new IntPtr(9102));
                hudsonLivery.id = "S464-730";
                hudson.carLivery = hudsonLivery;
                guest.AutomaticFireDoor = Upgrades.UpgradeRule.NeverFitted;
                // Host has PrototypeAutoFireDoor = true -> guest can work Hudson door despite local NeverFitted.
                var hostDoorOn = AutoFireDoorFit.Has(hudson) && Main.EffectivePrototypeAutoFireDoor;
                // Host switches PrototypeAutoFireDoor = false -> guest cannot work Hudson door even if local is BuyInCareer.
                guest.AutomaticFireDoor = Upgrades.UpgradeRule.BuyInCareer;
                Multiplayer.Integration.OnSessionSettings(new Multiplayer.SessionSettingsPacket
                {
                    Settings = new HostGameplaySettings(SessionFlags.AllMask, LiveSettingsFlags.RealisticCylinders, 3.0f),
                    Seq = 21,
                });
                var hostDoorOff = !AutoFireDoorFit.Has(hudson) && !Main.EffectivePrototypeAutoFireDoor;

                // Disconnect restores guest's 5 kg Scoop and local AutomaticFireDoor rule cleanly.
                Multiplayer.Integration.OnClientStopped();
                var scoopRestored = Math.Abs(guest.ScoopMass - 5f) < 1e-4f && Math.Abs(guest.Scoop - 5f) < 1e-4f
                    && AutoFireDoorFit.Has(hudson) && Main.EffectivePrototypeAutoFireDoor;

                check(canonicalMatch && visualsFrozen && limitPreserved && downInMemoryOnly && relaxedPreserved && standardPreserved && hostDoorOn && hostDoorOff && scoopRestored,
                    $"canonical shovelful, startup-frozen visuals, wheel limit/MP preservation, preset lock, and prototype auto-fire-door host rule all hold ({canonicalMatch} {visualsFrozen} {limitPreserved} {downInMemoryOnly} {relaxedPreserved} {standardPreserved} {hostDoorOn} {hostDoorOff} {scoopRestored})");
            }
            finally
            {
                Multiplayer.Integration.OnClientStopped();
                Main.Settings = savedSettings;
                sessionField?.SetValue(null, savedSession);
                typeof(Main).GetMethod("SyncSessionFlags", Hidden)?.Invoke(null, null);
            }
        }

        private static void CheckShapeAndDifferences(Action<bool, string> check)
        {
            var savedSettings = Main.Settings;
            try
            {
                Main.Settings = new Settings
                {
                    ReplaceStockFireboxes = true,
                    RealisticCylinders = true,
                    CabooseStove = true,
                    StartupShovelBoost = true,
                    ShovelfulMass = 8f,
                };
                var shapeA = Multiplayer.Integration.Shape();

                Main.Settings = new Settings
                {
                    ReplaceStockFireboxes = false,
                    RealisticCylinders = false,
                    CabooseStove = false,
                    StartupShovelBoost = false,
                    ShovelfulMass = 2f,
                };
                var shapeB = Multiplayer.Integration.Shape();

                var parts = shapeA.Split(';');
                check(shapeA == shapeB && parts.Length == 4
                      && parts[0] == $"mirror layout {ClientMirror.LayoutSignature} wire {Multiplayer.PacketWire.Version}"
                      && parts[1] == SessionHudPolicy.Protocol
                      && parts[2].StartsWith("maker fits ", StringComparison.Ordinal)
                      && parts[3] == "parts left stock none",
                    "Integration.Shape() contains only wire/mirror layout, HUD protocol, maker fits, and parts left stock so differing gameplay settings do not kick guests");

                // #450: a game whose own patches failed is told apart from the host's, both ways and in both add-ons.
                try
                {
                    Patches.CorePatches.Note(new[] { typeof(Patches.InjectorPatch).FullName });
                    var failed = Multiplayer.Integration.Shape();
                    var dvMp = SessionShape.Text();
                    var named = (string)typeof(Multiplayer.Integration).GetMethod("Differences", Hidden).Invoke(null, new object[] { failed, shapeA });
                    string Compared(Type failing)
                    {
                        Patches.CorePatches.Note(new[] { failing.FullName });
                        return Multiplayer.Integration.Shape();
                    }
                    check(Compared(typeof(Patches.StokerDefinitionPatch)) != Compared(typeof(Patches.StockOilBurnerPatch))
                          && Compared(typeof(Patches.BlowerPatch)) != shapeA && Compared(typeof(Patches.CabRopePatch)) == shapeA,
                        "games that leave the same part stock for different patches are told apart, as is one without any other of the engine's, and one without a cab fitting is not");
                    foreach (var spawn in StockOilConversion.SpawnPatches)
                        check(Compared(spawn) != shapeA && spawn.IsDefined(typeof(HarmonyLib.HarmonyPatch), false),
                            $"a game that can't tell which engine is being built, and may build coal for its host's oil, is told apart ({spawn.Name})");
                    var many = typeof(Patches.CorePatches).Assembly.GetTypes().Where(t => t.Namespace == typeof(Patches.CorePatches).Namespace && t.IsDefined(typeof(HarmonyLib.HarmonyPatch), false))
                        .Select(t => t.FullName).OrderBy(n => n, StringComparer.Ordinal).ToList();
                    string AllBut(string one)
                    {
                        Patches.CorePatches.Note(many.Where(n => n != one).Concat(one == null ? new string[0] : new[] { typeof(StockOilConversion).FullName + "+SpawningLoaded" }));
                        return Multiplayer.Integration.Shape();
                    }
                    var last = many.Last(n => Compared(typeof(Patches.CorePatches).Assembly.GetType(n)) != shapeA);
                    check(AllBut(null) != AllBut(last) && AllBut(null) == AllBut(null) && AllBut(null).Length <= Multiplayer.HelloPacket.MaxShape,
                        "two games whose lists of failed patches differ only past what is sent of them are told apart");
                    Patches.CorePatches.Note(new string[0]);
                    check(named == "parts left stock the injectors (1 failed: InjectorPatch), host parts left stock none" && dvMp.Contains("parts left stock the injectors") && SessionShape.Text() != dvMp,
                        $"a player whose injector patches failed differs from a host whose are in, and is told so ({named})");
                }
                finally
                {
                    Patches.CorePatches.Note(new string[0]);
                }

                var oldWire2Shape = $"mirror layout {ClientMirror.LayoutSignature} wire 2;{SessionHudPolicy.Protocol};realistic fireboxes True;maker fits none";
                var differences = (string)typeof(Multiplayer.Integration)
                    .GetMethod("Differences", Hidden)
                    .Invoke(null, new object[] { oldWire2Shape, shapeA });
                check(differences == $"mirror layout {ClientMirror.LayoutSignature} wire 2, host mirror layout {ClientMirror.LayoutSignature} wire 3",
                    $"Differences() cleanly reports wire mismatch against older longer shapes without mis-pairing indices ({differences})");
            }
            finally
            {
                Main.Settings = savedSettings;
            }
        }

        private static void CheckRegistrationAndOrderedRoute(Action<bool, string> check)
        {
            var onClientStarted = typeof(Multiplayer.Integration).GetMethod("OnClientStarted", Hidden);
            var registersPacket = PatchProcessor.GetOriginalInstructions(onClientStarted).Any(i =>
                i.operand is MethodInfo mi && mi.IsGenericMethod
                && mi.Name == "RegisterSerializablePacket"
                && mi.GetGenericArguments().SequenceEqual(new[] { typeof(Multiplayer.SessionSettingsPacket) }));

            var bound = Multiplayer.FittingsBeforeSpawn.Bind();
            var routes = (IDictionary)typeof(Multiplayer.FittingsBeforeSpawn)
                .GetField("Routes", Hidden)
                .GetValue(null);
            check(registersPacket && bound && routes.Contains(typeof(Multiplayer.SessionSettingsPacket)),
                "OnClientStarted registers SessionSettingsPacket and FittingsBeforeSpawn binds it for ReliableOrdered delivery");
        }
    }
}
