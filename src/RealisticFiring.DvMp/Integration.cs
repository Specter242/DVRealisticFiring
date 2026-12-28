using System;
using System.Collections.Generic;
using System.Linq;
using DvMp.Api;
using RealisticFiring.Sim;
using UnityEngine;
using UnityModManagerNet;

namespace RealisticFiring.DvMp
{
 public static class Integration
    {
        private static UnityModManager.ModEntry mod;

        // The cars with something of the mod's, looked for again this often, in s.
        private const float CarsLookAgain = 1f;
        private static readonly List<TrainCar> cars = new List<TrainCar>();
        private static float carsDue;

        // The world this game joined as a guest (its streaming root): the host's, until it unloads, also after the
        // session ends, when DvMp gives the player's own settings back and leaves them in it (#204).
        private static WorldStreamingInit hostsWorld;
        private static bool hostsWorldSeen;
        private static float hostsWorldDue;

        internal static IReadOnlyList<TrainCar> Cars => cars;

        internal static void Log(string text) => mod?.Logger.Log(text);

        internal static void Warn(string text) => mod?.Logger.Warning(text);

        public static void Start(UnityModManager.ModEntry modEntry)
        {
            mod = modEntry;
            if (!DvMpApi.IsLoaded)
                Warn("DvMp's interface is not attached yet; the fire is shared once a session starts");
            FireStream.Register();
            FireActions.Register();
            SessionRules.Register();
            StandSync.Register();
            DoorAirSync.Register();
            CarStateSync.Register();
            StartingFuelSync.Register();
            FeeSync.Register();
            DvMpApi.SessionStarted += Guarded("the session's start", OnSessionStarted);
            DvMpApi.SessionEnded += Guarded("the session's end", OnSessionEnded);
            DvMpApi.PlayerLeft += player => Guard("a player's leaving", () => OnPlayerLeft(player));
            // The shape's join settings are set from the first frame on (SessionRules.Tick): the
            // maker fits it names load after this add-on starts.
            var runner = new GameObject("RealisticFiring.DvMp");
            UnityEngine.Object.DontDestroyOnLoad(runner);
            runner.AddComponent<Runner>();
            // Last (audit 2026-11-09): with these set the mod's fires follow
            // their owners, so nothing that can fail comes after them.
            Net.Simulator = "driver";
            Net.PulsesByRequest = true;
            Net.SessionCheck = () => DvMpApi.InSession;
            Net.GuestCheck = () => DvMpApi.IsGuest;
            Net.HostsWorldCheck = () => DvMpApi.IsGuest || DvMpApi.IsJoining || hostsWorld != null;
            // A car that cannot be named is this game's: there is nothing to follow.
            Net.SimulatedHereCheck = car => car == null || DvMpApi.IsSimulatedHere(car);
            Net.OthersAboardCheck = car => DvMpApi.InSession
                && DvMpApi.Players.Any(p => !p.IsLocal && DvMpApi.TryGetPlace(p.Id, out _, out var inCar) && inCar == car);
            Net.Sender = FireActions.Send;
            Net.Broadcaster = FireStream.Broadcast;
            Net.DoorAirSender = DoorAirSync.Send;
            Items.StartingFuelItem.SendAction = StartingFuelSync.SendAction;
            Net.FeeSender = FeeSync.AddUnits;
            Net.PlantFeeSender = FeeSync.AddPlant;
            // DvMp shares every player's item and says, per item, which game simulates it.
            Net.ItemSimulatedHereCheck = item => DvMpApi.IsItemSimulatedHere(item);
            Net.ItemsSharedCheck = () => DvMpApi.ItemsShared;
            if (DvMpApi.InSession)
                Guard("the session's start", OnSessionStarted);
            Log($"DvMp support on (its interface {DvMpApi.Version}): whoever drives a loco simulates its fire");
        }

        private static void OnSessionStarted()
        {
            if (DvMpApi.IsGuest)
            {
                hostsWorld = UnityEngine.Object.FindObjectOfType<WorldStreamingInit>();
                Log($"in the host's world{(hostsWorld == null ? " (its streaming not found: only while the session lasts)" : "")}: nothing here rebuilds the host's cars until it unloads");
            }
            RegisterItems();
            NetActions.Forget();
            FireActions.Clear();
            DoorAirSync.Clear();
            FireStream.Clear();
            Shed.ShedNet.Reset();
            SessionRules.Started();
            StandSync.Started();
            CarStateSync.Started();
            StartingFuelSync.Clear();
            FeeSync.Clear();
            carsDue = 0f;
            Log($"In a DvMp session as {DvMpApi.Role}");
        }

        private static void OnSessionEnded()
        {
            NetActions.LetGoAll();
            FireActions.Clear();
            DoorAirSync.Clear();
            FireStream.Clear();
            SessionRules.Ended();
            CarStateSync.Ended();
            StartingFuelSync.Clear();
            FeeSync.Clear();
            Shed.ShedNet.Reset();
        }

        private static void OnPlayerLeft(byte player)
        {
            NetActions.LetGo(player);
            FireActions.Forget(player);
            DoorAirSync.Forget(player);
            StartingFuelSync.Forget(player);
            Shed.ShedNet.PlayerLeft(player);
        }

        private static bool itemsListed;
        private static float itemsDue;
        private const float ItemsLookAgain = 2f;

        private static void RegisterItems()
        {
            var listed = Items.FireIron.RegisterAsGameItem();
            listed &= Items.FiringTablet.RegisterAsGameItem();
            listed &= Items.FiringManual.RegisterAsGameItem();
            listed &= Items.ChecklistBooklet.RegisterAsGameItem();
            listed &= Items.FireStartingItems.Register();
            itemsListed = listed;
        }

        /// <summary>Each frame, from <see cref="Runner"/>.</summary>
        private static void Tick()
        {
            var now = Time.unscaledTime;
            if (!itemsListed && now >= itemsDue && DV.Globals.G?.Items?.items != null)
            {
                itemsDue = now + ItemsLookAgain;
                RegisterItems();
            }
            SessionRules.Tick(now);
            // A guest's world loads after its session starts: find it once it is there.
            if (hostsWorld == null && DvMpApi.IsGuest && now >= hostsWorldDue)
            {
                hostsWorldDue = now + 1f;
                hostsWorld = UnityEngine.Object.FindObjectOfType<WorldStreamingInit>();
                if (hostsWorld != null)
                    Log("the host's world is loaded here: nothing here rebuilds its cars until it unloads");
            }
            if (hostsWorldSeen && hostsWorld == null)
            {
                hostsWorldSeen = false;
                Log("the host's world unloaded: this game's own again");
            }
            else if (hostsWorld != null)
                hostsWorldSeen = true;
            if (!DvMpApi.InSession)
                return;
            if (now >= carsDue)
            {
                carsDue = now + CarsLookAgain;
                cars.Clear();
                cars.AddRange(ClientMirror.Cars());
            }
            FollowFires();
            FireStream.Tick(now);
            CarStateSync.Tick(now);
            StartingFuelSync.Tick(now);
            FeeSync.Tick(now);
        }

        // A followed loco's sim is off (DvMp): the mod steps its shadow itself, as the game's sim would.
        private static void FollowFires()
        {
            if (!DV.TimeUtil.IsFlowing)
                return;
            foreach (var car in cars)
            {
                if (car == null || car.SimController == null || car.SimController.enabled || !Net.Follows(car))
                    continue;
                try
                {
                    FollowerTick.Step(car, Time.deltaTime * car.SimController.simTimeMultiplier);
                }
                catch (Exception e)
                {
                    Faults.Report("following a loco's fire", car, e);
                }
            }
        }

        private static Action Guarded(string what, Action action) => () => Guard(what, action);

        // Each handler contains its failures, as the Multiplayer add-on's do (audit 2026-11-09).
        internal static void Guard(string what, Action action)
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Faults.Report($"the DvMp add-on's {what}", null, e);
            }
        }

        /// <summary>A message handler that contains its failures and drops what comes outside a session.</summary>
        internal static MessageHandler Handler(string what, MessageHandler handler) => (player, payload) =>
        {
            if (!DvMpApi.InSession)
                return;
            try
            {
                handler(player, payload);
            }
            catch (Exception e)
            {
                Faults.Report(what, null, e);
            }
        };

        private sealed class Runner : MonoBehaviour
        {
            private void Update()
            {
                try
                {
                    Tick();
                }
                catch (Exception e)
                {
                    Faults.Report("the DvMp add-on's frame", null, e);
                }
            }
        }
    }
}
