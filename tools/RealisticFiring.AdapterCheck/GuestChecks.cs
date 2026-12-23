using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// A multiplayer guest (audit 2026-11-09): the mod's patches on the
    /// game's sim ticks do nothing of the host's on a guest; the fireman's
    /// mode and call reach a guest's view; and a guest's actions are taken
    /// in order, sound, and no faster than a hand works.
    /// </summary>
    internal static class GuestChecks
    {
        // Tick patches that run on a guest on purpose, and why.
        private static readonly string[] RunOnGuests =
        {
            // Shows the host's mirrored steam path, and steps the guest's own superheater estimate.
            nameof(Patches.SuperheaterTickPatch),
            // Times the tick for the status log; writes nothing.
            nameof(Patches.EngineTimingPatch),
            nameof(Patches.BoilerTimingPatch),
            nameof(Patches.DraftTimingPatch),
        };

        internal static void Run(Action<bool, string> check)
        {
            // The Multiplayer mod skips a guest's stock ticks with a prefix,
            // and Harmony still runs every postfix and every prefix that
            // cannot skip. Each of the mod's on a stock Tick must ask.
            var unguarded = typeof(Main).Assembly.GetTypes()
                .Where(t => t.GetCustomAttributes(typeof(HarmonyPatch), false).Length > 0 && !RunOnGuests.Contains(t.Name))
                .Where(t => HarmonyMethodExtensions.GetFromType(t).Any(h => h.methodName == "Tick"
                    && h.declaringType != null && h.declaringType.Assembly != typeof(Main).Assembly))
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(m => m.Name == "Prefix" || m.Name == "Postfix")
                    .Where(m => !PatchProcessor.GetOriginalInstructions(m).Any(i => i.operand is MethodInfo called
                        && called.DeclaringType == typeof(Net) && called.Name == nameof(Net.Follows)))
                    .Select(m => $"{t.Name}.{m.Name}"))
                .ToList();
            check(unguarded.Count == 0, "each of the mod's patches on a stock sim tick asks whether this game follows the car before it writes" +
                                        (unguarded.Count > 0 ? $" (not: {string.Join(", ", unguarded)})" : ""));

            CheckRoles(check);

            var host = new AutoFireman { Mode = FiremanMode.Road };
            host.Call = FiremanCall.HeavyAhead;
            var guest = new AutoFireman();
            var data = ClientMirror.Capture(null, null, null, null, null, null, host);
            ClientMirror.Apply(data, null, null, null, null, null, "guest", null, guest);
            var idle = new AutoFireman();
            var later = ClientMirror.Capture(null, null, null, null, null, null, idle);
            var shown = guest.Mode == FiremanMode.Road && guest.Call == FiremanCall.HeavyAhead;
            ClientMirror.Apply(later, null, null, null, null, null, "guest", null, guest);
            // The fireman's is the one section: its mode comes first.
            var damaged = (byte[])data.Clone();
            damaged[ClientMirror.HeaderSize + 3] = 200;
            ClientMirror.Apply(damaged, null, null, null, null, null, "guest", null, guest);
            check(shown && guest.Mode == FiremanMode.Off && guest.Call == FiremanCall.None,
                "a guest's view gets the host's fireman's mode and call, and a mode that is none is dropped");

            check(EngineerCalls.Notice("L-022", FiremanCall.HeavyAhead) == "L-022: heavy work ahead"
                  && EngineerCalls.Notice("L-022", FiremanCall.EasingOff) == "L-022: easing off",
                "another player's call is told with the engine's number");
            check(AccessTools.Field(typeof(DV.RerailController), "confirmSound")?.FieldType.Name == "AudioClip",
                "the comms radio still has the tone a call is told with");

            CheckFiremanState(check);

            var actions = new GuestActions();
            const uint rate = 24;
            var on = actions.Accept(1, 5, FireAction.HandPumpOn, 0f, 10, 100, rate);
            var off = actions.Accept(1, 5, FireAction.HandPumpOff, 0f, 11, 100, rate);
            var lateOn = actions.Accept(1, 5, FireAction.HandPumpOn, 0f, 10, 101, rate);
            var other = actions.Accept(2, 5, FireAction.HandPumpOn, 0f, 3, 101, rate);
            var wrapped = actions.Accept(1, 5, FireAction.HandPumpOn, 0f, 2, 102, rate) | true;
            check(on && off && !lateOn && other && wrapped,
                "a guest's hand pump is taken in the order sent: an On that lands after its Off is dropped");
            var call = actions.Accept(1, 5, FireAction.FiremanCall, 1f, 20, 100, rate);
            var calledOff = actions.Accept(1, 5, FireAction.FiremanCall, 0f, 22, 100, rate);
            var lateCall = actions.Accept(1, 5, FireAction.FiremanCall, 2f, 21, 101, rate);
            check(call && calledOff && !lateCall && actions.Accept(2, 5, FireAction.FiremanCall, 1f, 1, 101, rate),
                "a guest's calls are taken in the order sent: one that lands after it was taken back is dropped");
            check(actions.Accept(1, 6, FireAction.FiremanCall, 1f, 19, 101, rate) && actions.Accept(1, 6, FireAction.HandPumpOff, 0f, 1, 101, rate),
                "a guest's call or hand pump on one engine is not dropped for a later one on another");
            actions.Clear();
            check(!actions.Accept(1, 5, FireAction.Sand, float.NaN, 1, 100, rate) && !actions.Accept(1, 5, FireAction.Shovelful, float.PositiveInfinity, 2, 100, rate)
                  && actions.Accept(1, 5, FireAction.Sand, 2f, 3, 100, rate) && !actions.Accept(1, 5, FireAction.Sand, 2f, 4, 102, rate)
                  && actions.Accept(1, 5, FireAction.Shovelful, 3f, 5, 102, rate) && actions.Accept(2, 5, FireAction.Sand, 2f, 1, 102, rate)
                  && actions.Accept(1, 5, FireAction.Sand, 2f, 6, 100 + (uint)(GuestActions.LeastInterval * rate) + 1, rate)
                  && actions.Accept(1, 5, FireAction.FiremanMode, 1f, 7, 100, rate) && actions.Accept(1, 5, FireAction.FiremanMode, 0f, 8, 100, rate),
                "a guest's action with no number for a value is dropped, and the same one comes no faster than a hand works, each guest and action on its own");
            actions.Clear();
            check(actions.Accept(1, 5, FireAction.Wood, 0f, 1, 100, rate) && !actions.Accept(1, 5, FireAction.Wood, 0f, 2, 101, rate)
                  && actions.Accept(1, 5, FireAction.Rag, 0.06f, 3, 101, rate) && !actions.Accept(1, 5, FireAction.Rag, float.NaN, 4, 200, rate)
                  && actions.Accept(1, 5, FireAction.Wood, 0f, 5, 100 + (uint)(GuestActions.LeastInterval * rate) + 1, rate),
                "a guest's own wood and rags go into the host's fire no faster than a hand lays them, and a rag's oil that is no number is dropped");

            var hello = new Multiplayer.HelloPacket { Version = "1.2.3\n" + new string('x', 500), Shape = new string('s', 5000) };
            var got = new Multiplayer.HelloPacket();
            RoundTrip(hello.Serialize, got.Deserialize);
            var action = new Multiplayer.FireActionPacket { Car = 7, Action = (byte)FireAction.HandPumpOn, Zone = 3, Direction = 1, Value = 2.5f, Seq = 65535 };
            var gotAction = new Multiplayer.FireActionPacket();
            var whole = RoundTrip(action.Serialize, gotAction.Deserialize);
            var policy = new Multiplayer.HudPolicyPacket { Hidden = true, Seq = 40000 };
            var gotPolicy = new Multiplayer.HudPolicyPacket();
            whole &= RoundTrip(policy.Serialize, gotPolicy.Deserialize);
            check(got.Version.Length == Multiplayer.HelloPacket.MaxVersion && !got.Version.Any(char.IsControl) && got.Shape.Length == Multiplayer.HelloPacket.MaxShape
                  && whole && gotAction.Car == 7 && gotAction.Zone == 3 && gotAction.Direction == 1 && gotAction.Value == 2.5f && gotAction.Seq == 65535
                  && gotPolicy.Hidden && gotPolicy.Seq == 40000,
                "a guest's hello is cut to length and to printable characters before the host shows it, and the action and display-rule packets carry their order");

            var shovel = new Multiplayer.FireActionPacket { Action = (byte)FireAction.Shovelful, Zone = (sbyte)GrateZone.FrontRight,
                Direction = NetActions.HalfRow, Value = 6f };
            check(RoundTrip(shovel.Serialize, gotAction.Deserialize) && gotAction.Action == shovel.Action
                  && gotAction.Zone == shovel.Zone && gotAction.Direction == NetActions.HalfRow && gotAction.Value == shovel.Value,
                "Multiplayer carries the two-column shovel target and its mass in one request");

            var fittings = new Multiplayer.FittingsPacket { Arch = true, Booster = true, Snifting = true, ByPass = true, AutoFireDoor = true, Seq = 41000 };
            var gotFittings = new Multiplayer.FittingsPacket();
            var perLocoFittings = new Multiplayer.FittingsPacket
            {
                PerLocomotive = true,
                HostVersion = 77,
                Seq = 41001,
                CarFittings = new[]
                {
                    ((ushort)10, (ushort)(UpgradeMask.BrickArch | UpgradeMask.S282Stoker)),
                    ((ushort)22, (ushort)(UpgradeMask.AutomaticFireDoor | UpgradeMask.SniftingValves)),
                },
            };
            var gotPerLoco = new Multiplayer.FittingsPacket();
            check(RoundTrip(fittings.Serialize, gotFittings.Deserialize) && gotFittings.Arch && gotFittings.Booster && gotFittings.Snifting && gotFittings.ByPass && gotFittings.AutoFireDoor
                  && !gotFittings.DriftingValve && !gotFittings.Jets && !gotFittings.Stoker && !gotFittings.FeedPump && !gotFittings.PerLocomotive && gotFittings.Seq == 41000
                  && RoundTrip(perLocoFittings.Serialize, gotPerLoco.Deserialize) && gotPerLoco.PerLocomotive && gotPerLoco.HostVersion == 77 && gotPerLoco.Seq == 41001
                  && gotPerLoco.CarFittings.Length == 2
                  && gotPerLoco.CarFittings[0] == ((ushort)10, (ushort)(UpgradeMask.BrickArch | UpgradeMask.S282Stoker))
                  && gotPerLoco.CarFittings[1] == ((ushort)22, (ushort)(UpgradeMask.AutomaticFireDoor | UpgradeMask.SniftingValves)),
                "the host's fittings reach a guest in both fleet-wide and per-locomotive modes");

            var air = new Multiplayer.DoorAirPacket { Car = 300, Air = (byte)AutoFireDoorAir.Exhausted, Seq = 65534, Source = 3 };
            var gotAir = new Multiplayer.DoorAirPacket();
            var heard = new System.Collections.Generic.Dictionary<ushort, (byte Source, ushort Seq)>();
            var carried = RoundTrip(air.Serialize, gotAir.Deserialize) && gotAir.Car == 300 && gotAir.Air == (byte)AutoFireDoorAir.Exhausted && gotAir.Seq == 65534 && gotAir.Source == 3;
            var own = !Multiplayer.DoorAirSync.Fresh(300, 1, 10, 1, heard);
            var release = Multiplayer.DoorAirSync.Fresh(300, 3, 11, 1, heard);
            var lateRelease = !Multiplayer.DoorAirSync.Fresh(300, 3, 10, 1, heard);
            var nextPress = Multiplayer.DoorAirSync.Fresh(300, 3, 12, 1, heard);
            var otherPlayer = Multiplayer.DoorAirSync.Fresh(300, 4, 1, 1, heard);
            var seqWrapped = Multiplayer.DoorAirSync.Fresh(301, 3, 65535, 1, heard) && Multiplayer.DoorAirSync.Fresh(301, 3, 0, 1, heard);
            check(carried && own && release && lateRelease && nextPress && otherPlayer && seqWrapped
                  && !Multiplayer.DoorAirSync.Known(0) && Multiplayer.DoorAirSync.Known((byte)AutoFireDoorAir.Admitted) && !Multiplayer.DoorAirSync.Known(9),
                "a fire door's air reaches the other players whole: their own is dropped, one older than the last from that player is dropped, and no air that is neither in nor out is taken");
        }

        // The Multiplayer mod's one hook (the host simulates every car) answers both questions as its IsClient did,
        // for any car, in single player, on the host, and on a guest; and DvMp's two answer apart.
        private static void CheckRoles(Action<bool, string> check)
        {
            var client = Net.ClientCheck;
            var guest = Net.GuestCheck;
            var here = Net.SimulatedHereCheck;
            var itemsShared = Net.ItemsSharedCheck;
            var itemHere = Net.ItemSimulatedHereCheck;
            try
            {
                var car = (TrainCar)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(TrainCar));
                var same = true;
                foreach (var role in new bool?[] { null, false, true })
                {
                    Net.ClientCheck = role.HasValue ? (Func<bool>)(() => role.Value) : null;
                    var was = role ?? false;
                    same &= Net.IsGuest == was && Net.Follows(car) == was && Net.Follows(null) == was
                            && (Net.ClientCheck != null) == role.HasValue;
                }
                Net.GuestCheck = () => true;
                Net.SimulatedHereCheck = c => ReferenceEquals(c, car);
                var apart = Net.IsGuest && !Net.Follows(car) && Net.Follows(null) && Net.ClientCheck == null;
                check(same && apart,
                    "the Multiplayer mod's hook answers 'a guest' and 'follows this car' as its IsClient did, alone, hosting and joined; DvMp's answer apart");

                // Items: under the Multiplayer mod every item on a guest whose Multiplayer shares them is the host's
                // (ItemsRemote, as before); under DvMp each is the game's that simulates it.
                var item = (DV.CabControls.ItemBase)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.NonVR.ItemNonVR));
                var other = (DV.CabControls.ItemBase)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.NonVR.ItemNonVR));
                // Alive to Unity's null check, as a live item is.
                var cachedPtr = typeof(UnityEngine.Object).GetField("m_CachedPtr", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                cachedPtr.SetValue(item, new IntPtr(1));
                cachedPtr.SetValue(other, new IntPtr(1));
                var itemsMp = true;
                foreach (var role in new[] { false, true })
                foreach (var shares in new[] { false, true })
                {
                    Net.ClientCheck = () => role;
                    Net.ItemsSharedCheck = () => shares;
                    Net.ItemSimulatedHereCheck = null;
                    var remote = role && shares;
                    itemsMp &= Net.ItemsRemote == remote && Net.HostKeepsItems == remote && Net.ItemFollows(item) == remote && Net.ItemFollows(null) == remote;
                }
                Net.ClientCheck = () => true;
                Net.ItemsSharedCheck = () => true;
                Net.ItemSimulatedHereCheck = i => ReferenceEquals(i, item);
                var itemsDvMp = !Net.ItemsRemote && Net.HostKeepsItems && !Net.ItemFollows(item) && Net.ItemFollows(other) && !Net.ItemFollows(null);
                Net.ItemsSharedCheck = () => false;
                var itemsOutside = !Net.ItemFollows(other) && !Net.HostKeepsItems;
                check(itemsMp && itemsDvMp && itemsOutside,
                    "under the Multiplayer mod a guest's shared items are all the host's, as before; under DvMp an item is the game's that simulates it, and outside a session this game's");
            }
            finally
            {
                Net.GuestCheck = guest;
                Net.SimulatedHereCheck = here;
                Net.ItemsSharedCheck = itemsShared;
                Net.ItemSimulatedHereCheck = itemHere;
                if (client != null)
                    Net.ClientCheck = client;
            }
        }

        // What the host's fireman decided, read and did, through the mirror, coal and oil, and a damaged
        // section dropped whole: the mode, every figure, and the controls in the player's hands.
        private static void CheckFiremanState(Action<bool, string> check)
        {
            const float left = 33f;
            var fields = typeof(FiremanState).GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.MetadataToken).ToArray();
            int Size(FieldInfo f) => f.FieldType == typeof(bool) ? 1 : 4;
            foreach (var oil in new[] { false, true })
            {
                AutoFiremanBase Man() => oil ? new AutoOilFireman() : (AutoFiremanBase)new AutoFireman();
                // Each field its own, told from the others.
                object boxed = new FiremanState();
                for (var i = 0; i < fields.Length; i++)
                {
                    var type = fields[i].FieldType;
                    fields[i].SetValue(boxed, type == typeof(bool) ? true
                        : type == typeof(float) ? 0.01f * (i + 1)
                        : type == typeof(int) ? 5
                        : Enum.GetValues(type).Cast<object>().Last());
                }
                var sent = (FiremanState)boxed;
                sent.Oil = oil;
                var host = Man();
                host.Mode = FiremanMode.Shunting;
                host.Call = FiremanCall.EasingOff;
                host.Mirror(sent);
                sent = host.Snapshot();
                var hands = new[] { ("injector", left), ("blower", 0f) };
                var data = ClientMirror.Capture(null, null, null, null, null, null, host, held: hands);
                var guest = Man();
                System.Collections.Generic.IReadOnlyList<(string Name, float Left)> heard = null;
                void Apply(byte[] bytes) => ClientMirror.Apply(bytes, null, null, null, null, null, "fireman guest", null, guest, onHeld: h => heard = h);
                Apply(data);
                var got = guest.Snapshot();
                var lost = fields.Where(f => !Equals(f.GetValue(got), f.GetValue(sent))).Select(f => f.Name).ToList();
                check(lost.Count == 0 && guest.Mode == FiremanMode.Shunting && guest.Call == FiremanCall.EasingOff && guest.CallLeft == sent.CallLeft
                      && heard != null && heard.SequenceEqual(hands),
                    $"a guest's view gets all the {(oil ? "oil" : "coal")} fireman's card shows: his targets, what he is at, reads and sets, his notices, a call's time left, and the player's controls" +
                    (lost.Count > 0 ? $" (not: {string.Join(", ", lost)})" : ""));

                // Each figure damaged on the wire in turn.
                var at = ClientMirror.HeaderSize + 3 + 2;
                var taken = new System.Collections.Generic.List<string>();
                guest.Mode = FiremanMode.Off;
                var before = guest.Snapshot();
                heard = null;
                foreach (var field in fields)
                {
                    var bad = field.FieldType == typeof(float)
                        ? new[] { float.NaN, float.PositiveInfinity, -1e9f, 1e9f }.Select(BitConverter.GetBytes)
                        : field.FieldType == typeof(bool) ? new byte[0][] : new[] { int.MinValue, int.MaxValue }.Select(BitConverter.GetBytes);
                    foreach (var bytes in bad)
                    {
                        var damaged = (byte[])data.Clone();
                        bytes.CopyTo(damaged, at);
                        Apply(damaged);
                        if (guest.Mode != FiremanMode.Off || heard != null || !guest.Snapshot().Equals(before))
                            taken.Add(field.Name);
                    }
                    at += Size(field);
                }
                // Then the controls: more than a cab has, and a time that is none, or longer than he yields one.
                var tooMany = (byte[])data.Clone();
                tooMany[at] = 200;
                Apply(tooMany);
                foreach (var time in new[] { float.NaN, -1f, FiremanHand.YieldTime + 1f })
                {
                    var damaged = (byte[])data.Clone();
                    BitConverter.GetBytes(time).CopyTo(damaged, at + 1 + 1 + "injector".Length);
                    Apply(damaged);
                }
                Apply(ClientMirror.Capture(null, null, null, null, null, null, host, held: new[] { ("", 1f) }));
                Apply(ClientMirror.Capture(null, null, null, null, null, null, host, held: new[] { (new string('x', 41), 1f) }));
                var cut = data.Take(data.Length - 1).ToArray();
                cut[ClientMirror.HeaderSize + 1]--;
                Apply(cut);
                var dropped = taken.Count == 0 && guest.Mode == FiremanMode.Off && heard == null;
                Apply(data);
                check(dropped && guest.Mode == FiremanMode.Shunting && heard != null,
                    $"the {(oil ? "oil" : "coal")} fireman's section is dropped whole for any figure that is none or out of bounds, a control that is none, or one cut short, and the next good one taken" +
                    (taken.Count > 0 ? $" (taken: {string.Join(", ", taken.Distinct())})" : ""));
            }
        }

        private static bool RoundTrip(Action<BinaryWriter> write, Action<BinaryReader> read)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true))
                    write(writer);
                stream.Position = 0;
                using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
                    read(reader);
                return stream.Position == stream.Length;
            }
        }
    }
}
