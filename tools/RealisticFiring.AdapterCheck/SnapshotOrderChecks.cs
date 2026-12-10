using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The host's snapshots shown in the order it sent them (AUDIT-3,
    /// 2026-12-02): counted as sent, an older one dropped on a guest, and a
    /// car's never shown on another that has its network ID since. What is shown
    /// is noted in place of <see cref="ClientMirror.Apply(TrainCar, byte[])"/>.
    /// </summary>
    internal static class SnapshotOrderChecks
    {
        private static readonly List<(TrainCar Car, byte Data)> Shown = new List<(TrainCar, byte)>();

        private const string GuidA = "0a3c1f50-1111-4222-8333-944455556666";
        private const string GuidB = "7be2d9aa-aaaa-4bbb-8ccc-dddddddddddd";

        private static bool InsteadOfShowing(TrainCar car, byte[] data)
        {
            Shown.Add((car, data[0]));
            return false;
        }

        private static bool InsteadOfDeleting() => false;

        private static bool InsteadOfNumbering() => false;

        internal static void Run(Action<bool, string> check)
        {
            // The packet, and one cut short.
            var packet = new Multiplayer.SnapshotPacket { Car = 300, Sequence = uint.MaxValue - 1, CarGuid = new Guid(GuidA), Data = new byte[] { 1, 2, 3 } };
            var wire = Bytes(packet);
            var got = Read(wire, out var whole);
            var cut = Read(wire.Take(wire.Length - 1).ToArray(), out _);
            var cuts = Enumerable.Range(6, wire.Length - 6).All(n => Read(wire.Take(n).ToArray(), out _).Data.Length == 0);
            check(whole && got.Car == 300 && got.Sequence == uint.MaxValue - 1 && got.CarGuid == new Guid(GuidA) && got.Data.SequenceEqual(packet.Data)
                  && cut.Sequence == uint.MaxValue - 1 && cut.Data.Length == 0 && cuts && wire.Length == 2 + 4 + 16 + 4 + 3
                  && Multiplayer.SnapshotPacket.GuidOf(null) == null && Multiplayer.SnapshotPacket.GuidOf("") == null
                  && Multiplayer.SnapshotPacket.GuidOf("no guid") == Guid.Empty && Multiplayer.SnapshotPacket.GuidOf(GuidA.ToUpperInvariant()) == new Guid(GuidA),
                "a snapshot carries its count and its car's GUID whole, and one cut short carries no state");

            var sent = Enumerable.Range(0, 5).Select(i => Multiplayer.Integration.NextSnapshot((ushort)(i % 2), new Guid(GuidA), new byte[] { 9 })).ToList();
            var sends = PatchProcessor.GetOriginalInstructions(typeof(Multiplayer.Integration).GetMethod("SendSnapshots", BindingFlags.NonPublic | BindingFlags.Static))
                .Any(i => (i.operand as MethodInfo)?.Name == nameof(Multiplayer.Integration.NextSnapshot));
            check(sends && sent.Zip(sent.Skip(1), (a, b) => b.Sequence == unchecked(a.Sequence + 1)).All(up => up) && sent[1].Car == 1 && sent[1].CarGuid == new Guid(GuidA) && sent[1].Data[0] == 9,
                "each snapshot the host sends, of any car, counts one more than the last");

            var order = new Multiplayer.SnapshotOrder();
            var any = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
            bool Accept(ushort id, uint sequence) => order.Accept(any, id, sequence);
            var first = Accept(5, 10);
            var again = Accept(5, 10);
            var older = Accept(5, 9);
            var newer = Accept(5, 12);
            var between = Accept(5, 11);
            var other = Accept(6, 3);
            var wraps = Accept(7, uint.MaxValue) && Accept(7, 0) && !Accept(7, uint.MaxValue) && Accept(7, 1);
            var zero = Accept(8, 0);
            order.Clear();
            check(first && !again && !older && newer && !between && other && wraps && zero && Accept(7, 1),
                "a guest drops a snapshot no newer than the last of that network ID, each on its own and past the count's wrap, and starts afresh with the session");

            // Where a car's begin: its own, as it spawned, past the count's wrap, and no more once one is shown.
            order.Clear();
            var late = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
            var wrapped = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
            order.HearFloor(uint.MaxValue - 1);
            order.Spawned(late);
            order.HearFloor(0);
            order.HearFloor(uint.MaxValue);
            order.Spawned(wrapped);
            var bound = !order.Accept(late, 1, uint.MaxValue - 1) && order.Accept(late, 1, uint.MaxValue) && Accept(2, 7)
                && !order.Accept(wrapped, 3, uint.MaxValue) && !order.Accept(wrapped, 3, 0) && order.Accept(wrapped, 3, 1) && order.Accept(wrapped, 3, 0x7fffffff) && order.Accept(wrapped, 3, 0xfffffff0);
            // The game's pool: the same object, another car.
            order.HearFloor(40);
            order.Spawned(late);
            bound &= !order.Accept(late, 9, 40) && order.Accept(late, 9, 41);
            order.Spawned(wrapped);
            order.Clear();
            bound &= order.Accept(wrapped, 9, 1);
            order.Spawned(late);
            bound &= order.Accept(late, 10, 1);
            order.HearFloor(3);
            order.Spawned(late);
            bound &= !order.Accept(late, 10, 3) && order.Accept(late, 10, 4);
            var floor = new Multiplayer.SnapshotFloorPacket { Sequence = 0x01020304 };
            var floorWire = Bytes(floor);
            bound &= floorWire.SequenceEqual(new byte[] { 4, 3, 2, 1 }) && Floor(floorWire).Sequence == 0x01020304u
                && Enumerable.Range(0, 4).All(n => Floor(floorWire.Take(n).ToArray()).Sequence == null);
            check(bound, "a car spawned shows none of the snapshots the host had sent before, whichever car they were of; one standing already, all that are its own");

            // The formats the two builds must share are part of what a guest says as it joins.
            var shape = Multiplayer.Integration.Shape();
            var layout = "mirror layout " + ClientMirror.LayoutSignature;
            var before = string.Join(";", new[] { layout }.Concat(shape.Split(';').Skip(1)));
            var differences = (string)typeof(Multiplayer.Integration).GetMethod("Differences", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { before, shape });
            check(Multiplayer.PacketWire.Version == 3 && shape.Split(';')[0] == layout + " wire 3" && before != shape && before.Split(';').Length == shape.Split(';').Length
                  && differences == $"{layout}, host {layout} wire 3" && Multiplayer.HelloPacket.Clean(shape, Multiplayer.HelloPacket.MaxShape) == shape,
                $"the packets' format is said at join: a build with another, or from before it was said, doesn't match, and that alone is named ({differences})");

            CheckInSession(check);
        }

        // Through the add-on's own handlers.
        private static void CheckInSession(Action<bool, string> check)
        {
            const string owner = "RealisticFiring.AdapterCheck.SnapshotOrder";
            const ushort id = 221;
            var instance = AccessTools.Field(AccessTools.TypeByName("MPAPI.MultiplayerAPI"), "_instance");
            var oldInstance = instance.GetValue(null);
            var harmony = new Harmony(owner);
            var warnings = new List<string>();
            MethodInfo numbering = null;
            TrainCar Car(string guid)
            {
                var car = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(car, new IntPtr(1));
                return Number(car, guid);
            }
            // As the game numbers it, the add-on's hook run.
            TrainCar Number(TrainCar car, string guid)
            {
                AccessTools.Field(typeof(TrainCar), "logicCar").SetValue(car, null);
                if (numbering != null)
                    numbering.Invoke(car, new object[] { "L-097", guid });
                var logic = FormatterServices.GetUninitializedObject(AccessTools.Field(typeof(TrainCar), "logicCar").FieldType);
                AccessTools.Field(logic.GetType(), "carGuid").SetValue(logic, guid);
                AccessTools.Field(typeof(TrainCar), "logicCar").SetValue(car, logic);
                return car;
            }
            var here = Car(GuidA);
            TrainCar there = null;
            const ushort thereId = 224;
            object Api(string name, object[] args)
            {
                if (name == "TryGetNetId")
                {
                    args[1] = ReferenceEquals(args[0], here) ? id : (ushort)0;
                    return ReferenceEquals(args[0], here);
                }
                if (name == "TryGetObjectFromNetId")
                {
                    args[1] = (ushort)args[0] == id ? here : (ushort)args[0] == thereId ? there : null;
                    return args[1] != null;
                }
                return name == "get_IsConnected" ? true : name == "get_IsHost" || name == "get_IsSinglePlayer" ? (object)false : null;
            }
            void Hear(uint sequence, byte data, ushort car = id, string guid = GuidA) =>
                Multiplayer.Integration.OnSnapshot(Read(Bytes(new Multiplayer.SnapshotPacket { Car = car, CarGuid = new Guid(guid), Sequence = sequence, Data = new[] { data } }), out _));
            void HearFloor(uint sequence) => Multiplayer.Integration.OnSnapshotFloor(Floor(Bytes(new Multiplayer.SnapshotFloorPacket { Sequence = sequence })));
            try
            {
                instance.SetValue(null, PerLocoUpgradesChecks.Fake.Of("IMultiplayerAPI", Api));
                harmony.Patch(AccessTools.Method(typeof(ClientMirror), nameof(ClientMirror.Apply), new[] { typeof(TrainCar), typeof(byte[]), typeof(bool) }),
                    prefix: new HarmonyMethod(typeof(SnapshotOrderChecks), nameof(InsteadOfShowing)));
                Multiplayer.DeletedCars.Install(owner, warnings.Add);
                var deleting = Multiplayer.DeletedCars.Target();
                harmony.Patch(deleting, prefix: new HarmonyMethod(typeof(SnapshotOrderChecks), nameof(InsteadOfDeleting)) { priority = Priority.Last });
                Multiplayer.NumberedCars.Install(owner, warnings.Add);
                harmony.Patch(Multiplayer.NumberedCars.Target(), prefix: new HarmonyMethod(typeof(SnapshotOrderChecks), nameof(InsteadOfNumbering)) { priority = Priority.Last });
                numbering = Multiplayer.NumberedCars.Target();
                var spawner = FormatterServices.GetUninitializedObject(typeof(CarSpawner));
                Multiplayer.Integration.OnClientStopped();
                Shown.Clear();
                string Seen() => string.Join(" ", Shown.Select(s => s.Data));

                Hear(100, 1);
                Hear(103, 4);
                Hear(101, 2);
                Hear(103, 4);
                Hear(104, 5);
                // For no car here yet, and one cut short, count for nothing.
                Hear(900, 9, 222);
                Multiplayer.Integration.OnSnapshot(new Multiplayer.SnapshotPacket { Car = id, CarGuid = new Guid(GuidA), Sequence = 900 });
                Hear(105, 6);
                check(Seen() == "1 4 5 6" && Shown.All(s => ReferenceEquals(s.Car, here)),
                    $"an older snapshot landing after a newer is not shown on a guest, and the newer ones are ({Seen()})");

                // Deleted, its network ID another's: what was sent of it, newer than the last shown or older, is never the other's.
                foreach (var heardDeleted in new[] { true, false })
                {
                    Multiplayer.Integration.OnClientStopped();
                    here = Car(GuidA);
                    Hear(100, 1);
                    Shown.Clear();
                    var old = here;
                    if (heardDeleted)
                        deleting.Invoke(spawner, new object[] { old });
                    // Still found by its network ID until the frame's end, with no GUID.
                    AccessTools.Field(typeof(TrainCar), "logicCar").SetValue(old, null);
                    Hear(101, 2);
                    var standing = Shown.Count == 0;
                    here = Car(GuidB.ToUpperInvariant());
                    // Before the other's first: none shown, and one past its first doesn't keep that from being shown.
                    Hear(99, 3);
                    Hear(102, 4);
                    Hear(500, 5);
                    Hear(0x7fffffff, 6);
                    var before = Shown.Count == 0;
                    Hear(110, 10, guid: GuidB);
                    // After it, and the other's own order as it was.
                    Hear(99, 11);
                    Hear(109, 12);
                    Hear(111, 13);
                    Hear(800, 14);
                    Hear(109, 15, guid: GuidB);
                    Hear(112, 16, guid: GuidB);
                    check(warnings.Count == 0 && standing && before && Seen() == "10 16" && Shown.All(s => ReferenceEquals(s.Car, here)),
                        $"a deleted car's snapshot landing late is never shown on the car that has its network ID now, before that one's first or after, and doesn't upset its order (deleting {(heardDeleted ? "heard" : "unheard")}: {standing} {before} {Seen()})");
                }

                // The same car brought back, its GUID and network ID as before.
                Shown.Clear();
                deleting.Invoke(spawner, new object[] { here });
                here = Car(GuidB);
                Hear(111, 1, guid: GuidB);
                Hear(113, 2, guid: GuidB);
                check(Seen() == "2", $"a car brought back under its GUID and network ID is not shown what was sent before it went ({Seen()})");
                // The host's text is no GUID: the Multiplayer mod gives the guest's car the empty one.
                Shown.Clear();
                here = Car(Guid.Empty.ToString());
                Hear(120, 1, guid: Multiplayer.SnapshotPacket.GuidOf("no guid").ToString());
                Hear(121, 2, guid: GuidB);
                check(Seen() == "1", $"a car whose GUID can't be read is mirrored as it was ({Seen()})");
                here = Car(GuidA);

                // Astra's case: one of its snapshots still on its way as a car is deleted and spawned again with the
                // same GUID (or none that reads) and network ID, landing before the new one's first; another's, from
                // before that spawn, lands after it.
                foreach (var pooled in new[] { false, true })
                    foreach (var text in new[] { GuidA, "no guid" })
                    {
                        Multiplayer.Integration.OnClientStopped();
                        Shown.Clear();
                        var own = Multiplayer.SnapshotPacket.GuidOf(text).ToString();
                        var other = text == GuidA ? GuidB : own;
                        // As the Multiplayer mod gives a guest's car its GUID.
                        here = Car(own);
                        there = Car(other);
                        var standing = there;
                        Hear(100, 1, guid: own);
                        deleting.Invoke(spawner, new object[] { here });
                        HearFloor(101);
                        here = pooled ? Number(here, own) : Car(own);
                        Hear(101, 2, guid: own);
                        Hear(100, 3, guid: own);
                        Hear(100, 4, thereId, other);
                        var late = Seen();
                        Hear(102, 5, guid: own);
                        Hear(101, 6, guid: own);
                        Hear(103, 7, thereId, other);
                        Hear(104, 8, guid: own);
                        check(late == "1 4" && Seen() == "1 4 5 7 8" && Shown.Where(s => s.Data == 4 || s.Data == 7).All(s => ReferenceEquals(s.Car, standing)),
                            $"a snapshot on its way as its car is deleted and spawned again is not shown on the new one, its {(text == GuidA ? "GUID" : "empty GUID")} and network ID the same{(pooled ? ", and the pooled object" : "")}; the new one's are, and one standing already shows its own from before ({Seen()})");
                    }
                // A car numbered already is left as it was: the game does nothing then.
                Shown.Clear();
                HearFloor(900);
                numbering.Invoke(here, new object[] { "L-097", GuidA });
                var ownNow = Multiplayer.SnapshotPacket.GuidOf("no guid").ToString();
                Hear(105, 1, guid: ownNow);
                check(Seen() == "1", $"a car already numbered keeps where its snapshots begin ({Seen()})");
                // The count of a session left is nothing to the next host's.
                Shown.Clear();
                HearFloor(0x40000000);
                var last = Car(GuidA);
                Multiplayer.Integration.OnClientStopped();
                here = last;
                Hear(1, 1);
                here = Car(GuidA);
                Hear(2, 2);
                HearFloor(5);
                here = Car(GuidA);
                Hear(5, 3);
                Hear(6, 4);
                check(Seen() == "1 2 4", $"a session left takes with it how far its host's snapshots counted ({Seen()})");
                // One cut short says nothing.
                Shown.Clear();
                Multiplayer.Integration.OnSnapshotFloor(new Multiplayer.SnapshotFloorPacket());
                here = Car(GuidA);
                Hear(7, 1);
                var hears = PatchProcessor.GetOriginalInstructions(typeof(Multiplayer.Integration).GetMethod("OnClientStarted", BindingFlags.NonPublic | BindingFlags.Static))
                    .Any(i => (i.operand as MethodInfo)?.Name == nameof(Multiplayer.Integration.OnSnapshotFloor));
                check(hears && Seen() == "1" && warnings.Count == 0, $"a guest hears how far the host's snapshots count, and nothing from one cut short ({Seen()} {string.Join("; ", warnings)})");
                Multiplayer.Integration.OnClientStopped();

                // Disconnected, and another host counting from its own start.
                Shown.Clear();
                Hear(5000, 1);
                Multiplayer.Integration.OnClientStopped();
                Hear(1, 2);
                Hear(0, 3);
                var starts = PatchProcessor.GetOriginalInstructions(typeof(Multiplayer.Integration).GetMethod("OnClientStarted", BindingFlags.NonPublic | BindingFlags.Static))
                    .Any(i => i.operand is MethodInfo m && m.DeclaringType == typeof(Multiplayer.SnapshotOrder) && m.Name == nameof(Multiplayer.SnapshotOrder.Clear));
                check(starts && Seen() == "1 2", $"a session left or joined starts the counts afresh, whatever the last host's were ({Seen()})");
            }
            finally
            {
                harmony.UnpatchAll(owner);
                Multiplayer.Integration.OnClientStopped();
                instance.SetValue(null, oldInstance);
            }
        }

        private static byte[] Bytes(Multiplayer.SnapshotPacket packet) => Written(packet.Serialize);

        private static byte[] Bytes(Multiplayer.SnapshotFloorPacket packet) => Written(packet.Serialize);

        private static byte[] Written(Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                write(writer);
                writer.Flush();
                return stream.ToArray();
            }
        }

        private static Multiplayer.SnapshotFloorPacket Floor(byte[] bytes)
        {
            using (var reader = new BinaryReader(new MemoryStream(bytes)))
            {
                var packet = new Multiplayer.SnapshotFloorPacket();
                packet.Deserialize(reader);
                return packet;
            }
        }

        private static Multiplayer.SnapshotPacket Read(byte[] bytes, out bool whole)
        {
            using (var stream = new MemoryStream(bytes))
            using (var reader = new BinaryReader(stream))
            {
                var packet = new Multiplayer.SnapshotPacket();
                packet.Deserialize(reader);
                whole = stream.Position == stream.Length;
                return packet;
            }
        }
    }
}
