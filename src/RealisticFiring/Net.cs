using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using DV.CabControls;
using RealisticFiring.Core;
using UnityModManagerNet;

[assembly: InternalsVisibleTo("RealisticFiring.Multiplayer")]
[assembly: InternalsVisibleTo("RealisticFiring.DvMp")]
[assembly: InternalsVisibleTo("RealisticFiring.StackEffects")]

namespace RealisticFiring
{
    /// <summary>What a multiplayer client asks the host to do to a loco's fire.</summary>
    internal enum FireAction : byte
    {
        Shake,
        Wiggle,
        Rake,
        Slice,
        Push,
        HandPumpOn,
        HandPumpOff,
        // An old client's hydrant key, answered with where the water hose is.
        Hydrant,
        Sand,
        Shovelful,
        SteamLine,
        FiremanMode,
        FiremanCall,
        // A guest's own piece of wood or rag laid or thrown into the box, when the Multiplayer mod shares no items:
        // the zone aimed at; for a rag, its oil (Value) and whether it burns (Direction 1).
        Wood,
        Rag,
        // A guest's firewood, rag, lighter ignition, or fallback door toggle on a caboose stove.
        StoveWood,
        StoveRag,
        StoveIgnite,
        StoveDoorToggle,
        Ignite,
        // Absolute opening of the drifting stop, or zero to remove it.
        SetValveStop,
    }

    /// <summary>Something the host's fire did that players near the loco should see and hear.</summary>
    internal enum FireEvent : byte
    {
        Flareback,
        PlugMelted,
        SmokeWarning,
        SmokeFeeStarted,
    }

 internal static class Net
    {
        private const string AddOnFile = "RealisticFiring.Multiplayer.dll";
        private const string AddOnEntry = "RealisticFiring.Multiplayer.Integration";
        private const string DvMpAddOnFile = "RealisticFiring.DvMp.dll";
        private const string DvMpAddOnEntry = "RealisticFiring.DvMp.Integration";

        /// <summary>Whether this game joined another's session (the host keeps the world's state); set by the add-on.</summary>
        internal static Func<bool> GuestCheck;

        /// <summary>
        /// Whether this game simulates <c>car</c>; set by the add-on. A car
        /// that cannot be named (null) is asked about too: under the
        /// Multiplayer mod a guest follows every car.
        /// </summary>
        internal static Func<TrainCar, bool> SimulatedHereCheck;

        private static Func<bool> clientCheck;

        /// <summary>
        /// The Multiplayer mod's model in one hook: a guest (<c>true</c>)
        /// follows every car, and the host simulates them all. Sets both
        /// <see cref="GuestCheck"/> and <see cref="SimulatedHereCheck"/>;
        /// reads back null once they have been set apart.
        /// </summary>
        internal static Func<bool> ClientCheck
        {
            get => clientCheck != null && GuestCheck == clientCheck ? clientCheck : null;
            set
            {
                clientCheck = value;
                GuestCheck = value;
                SimulatedHereCheck = value == null ? null : (Func<TrainCar, bool>)(_ => !value());
            }
        }

 internal static bool PulsesByRequest;

        /// <summary>Who simulates a loco this game follows, for the player's notices: "host", or "driver" under DvMp.</summary>
        internal static string Simulator = "host";

        /// <summary>A connected host or client, excluding Multiplayer's single-player mode.</summary>
        internal static Func<bool> SessionCheck;
        public static bool InSession => SessionCheck != null && SessionCheck();

        /// <summary>Sends a fire action to the game simulating the car; set by the add-on.</summary>
        internal static Action<TrainCar, FireAction, int, int, float> Sender;

        /// <summary>
        /// Passes this game's automatic fire door air to the other players (the
        /// host to everyone, a guest through the host); set by the add-on in a session.
        /// </summary>
        internal static Action<TrainCar, AutoFireDoorAir> DoorAirSender;

        /// <summary>Sends a fire event to the players near a loco; set by the add-on.</summary>
        internal static Action<TrainCar, FireEvent, float> Broadcaster;

        /// <summary>On the game simulating <paramref name="car"/>: tells the players near it what its fire did.</summary>
        public static void Broadcast(TrainCar car, FireEvent fireEvent, float value = 0f)
        {
            if (car != null && Broadcaster != null && !Follows(car))
                Broadcaster(car, fireEvent, value);
        }

 public static void Receive(TrainCar car, FireEvent fireEvent, float value)
        {
            if (car == null)
                return;
            switch (fireEvent)
            {
                case FireEvent.Flareback:
                    Visuals.OilFlareback.PlayEffects(car, value);
                    break;
                case FireEvent.SmokeWarning:
                case FireEvent.SmokeFeeStarted:
                    Sim.SmokeFees.ShowNotice(car, fireEvent);
                    break;
                case FireEvent.PlugMelted:
                    // Named: every guest hears of it, wherever they are.
                    FireController.Announce($"{Sim.CarNames.LogName(car)}: {Sim.BoilerWaterRig.PlugMeltedNoticeFor(car)}");
                    break;
            }
        }

        /// <summary>True on a game that joined another's session: the host keeps the world's state.</summary>
        public static bool IsGuest => GuestCheck != null && GuestCheck();

        /// <summary>Whether another player is aboard <c>car</c>; set by the add-on.</summary>
        internal static Func<TrainCar, bool> OthersAboardCheck;

        /// <summary>Whether any player is aboard <paramref name="car"/>.</summary>
        internal static bool Aboard(TrainCar car) => PlayerManager.Car == car || OthersAboardCheck != null && OthersAboardCheck(car);

        /// <summary>
        /// Whether the world loaded here is another game's (#204): joining it, joined as a guest, or left in it
        /// after the session ended (the host stopped, or the guest left) until it unloads; set by the add-on.
        /// </summary>
        internal static Func<bool> HostsWorldCheck;

        /// <summary>
        /// True while the loaded world is another game's: its cars are the host's, and nothing here may delete,
        /// rebuild or spawn them again (a guest whose own settings come back as its session ends saw the host's
        /// coal S282s as due for oil, and rebuilt them).
        /// </summary>
        public static bool InHostsWorld => IsGuest || HostsWorldCheck != null && HostsWorldCheck();

        /// <summary>
        /// True when another game simulates <paramref name="car"/> and this
        /// one shows it: every car on a Multiplayer guest, and under DvMp a
        /// car another player drives. False outside a session.
        /// </summary>
        public static bool Follows(TrainCar car) => SimulatedHereCheck != null && !SimulatedHereCheck(car);

        /// <summary>
        /// Whether the players' games share world items; set by the add-on:
        /// the Multiplayer mod's when it does (its 0.1.16 does not), DvMp's always.
        /// </summary>
        internal static Func<bool> ItemsSharedCheck;

        /// <summary>
        /// Whether this game simulates a shared item; set by the DvMp add-on.
        /// Under DvMp the host simulates an item at rest and a player one they
        /// hold, until it settles; an item that is not shared is this game's.
        /// Null under the Multiplayer mod, where the host keeps every item
        /// (<see cref="ItemsRemote"/>).
        /// </summary>
        internal static Func<ItemBase, bool> ItemSimulatedHereCheck;

        /// <summary>Whether the games share world items (<see cref="ItemsSharedCheck"/>).</summary>
        public static bool ItemsShared => ItemsSharedCheck != null && ItemsSharedCheck();

        /// <summary>
        /// A guest whose world items are the host's to keep: neither its
        /// Lost &amp; Found nor items lying loose are its own to clear.
        /// </summary>
        public static bool HostKeepsItems => IsGuest && ItemsShared;

        /// <summary>
        /// Whether a crate, tin, piece, or rag here is the host's, shown by
        /// the Multiplayer mod, so the host acts on it: on a client whose
        /// Multiplayer shares items. Its 0.1.16 shares none (its item packets'
        /// handlers are empty; Ace, DV Discord, 2026-11-19: "they straight up
        /// arent spawning in mp atleast for clients"), so a guest's are its
        /// own, as in single player, and only what it lays in a fire goes to
        /// the host (<see cref="FireAction.Wood"/>, <see cref="FireAction.Rag"/>).
        /// </summary>
        public static bool ItemsRemote => HostKeepsItems && ItemSimulatedHereCheck == null;

        /// <summary>
        /// Whether another game simulates <paramref name="item"/>, so what is
        /// done to it here goes there as a request (<see cref="Items.StartingFuelItem.SendAction"/>)
        /// and its fuel and count come from there. Under DvMp, per item
        /// (<see cref="ItemSimulatedHereCheck"/>); under the Multiplayer mod,
        /// <see cref="ItemsRemote"/>: every item on a guest whose Multiplayer
        /// shares them. False outside a session.
        /// </summary>
        public static bool ItemFollows(ItemBase item) =>
            ItemSimulatedHereCheck != null ? ItemsShared && item != null && !ItemSimulatedHereCheck(item) : ItemsRemote;

 internal static Func<TrainCar, double, bool> FeeSender;

 internal static Func<TrainCar, float, float, bool> PlantFeeSender;

 public static bool HostKeepsFees => InSession && FeeSender != null;

        /// <summary>
        /// On a game following <paramref name="car"/>, sends <paramref name="action"/>
        /// on it to the game simulating it and returns true, so the caller leaves
        /// its own copy alone; in single player or where the car is simulated
        /// returns false, and the caller acts.
        /// </summary>
        public static bool TrySend(TrainCar car, FireAction action, int zone = -1, int direction = -1, float value = 0f)
        {
            if (car == null || Sender == null || !Follows(car))
                return false;
            Sender(car, action, zone, direction, value);
            return true;
        }

        /// <summary>
        /// Why the fire is not shared in a session, when the Multiplayer mod
        /// runs and the add-on does not; null when all is well. Shown once in
        /// game: only the log said so, and such a guest's fires ran on their
        /// own with no word to anyone (audit 2026-11-09).
        /// </summary>
        internal static string AddOnProblem;

        /// <summary>
        /// Loads the add-on for the multiplayer mod that runs: DvMp's
        /// (RealisticFiring.DvMp) or the Multiplayer mod's
        /// (RealisticFiring.Multiplayer). Only DvMp's when both run, which
        /// is told. Never throws.
        /// </summary>
        public static void TryStartAddOn(UnityModManager.ModEntry mod)
        {
            try
            {
                var dvmp = UnityModManager.FindMod("DvMp");
                var multiplayer = UnityModManager.FindMod("Multiplayer");
                var dvmpOn = dvmp != null && dvmp.Active;
                var multiplayerOn = multiplayer != null && multiplayer.Active;
                if (!dvmpOn && !multiplayerOn)
                    return;
                var (modName, file, entry) = dvmpOn ? ("DvMp", DvMpAddOnFile, DvMpAddOnEntry) : ("Multiplayer", AddOnFile, AddOnEntry);
                var path = Path.Combine(mod.Path, file);
                if (!File.Exists(path))
                {
                    mod.Logger.Warning($"{modName} is running but {file} is missing; the fire will not be shared in a session");
                    AddOnProblem = $"{file} is missing from the mod's folder";
                    return;
                }
                var start = Assembly.LoadFrom(path).GetType(entry)?.GetMethod("Start", BindingFlags.Public | BindingFlags.Static);
                if (start == null)
                {
                    mod.Logger.Warning($"{file} has no Integration.Start; the fire will not be shared in a session");
                    AddOnProblem = $"{file} is not this build's";
                    return;
                }
                start.Invoke(null, new object[] { mod });
                if (dvmpOn && multiplayerOn)
                {
                    mod.Logger.Warning("Both DvMp and the Multiplayer mod are running; the fire is shared through DvMp only");
                    AddOnProblem = "both DvMp and the Multiplayer mod are running; turn one off";
                }
            }
            catch (Exception e)
            {
                mod.Logger.LogException("The multiplayer add-on failed to start; the fire will not be shared in a session", e);
                AddOnProblem = "its multiplayer add-on failed to start";
            }
        }
    }
}
