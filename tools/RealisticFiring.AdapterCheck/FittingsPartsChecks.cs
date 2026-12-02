using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Upgrades;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The host's fittings past what one packet carries (council review of
    /// RF-5 and RF-6, 2026-12-02): told in parts ahead of every send of cars,
    /// and taken on a guest once all are here. Apart from
    /// <see cref="PerLocoUpgradesChecks"/>, part of which runs before the
    /// Multiplayer mod's assemblies are resolved.
    /// </summary>
    internal static class FittingsPartsChecks
    {
        // The host's fleet, its 513th S282 built otherwise than the rest, as the installed Multiplayer's bytes reach a
        // guest. What failed, or nothing.
        internal static string CheckBulkJoin(Assembly multiplayer, bool oddOil, List<string> guids, List<WeakReference<TrainCar>> knownCars, List<byte[]> onWire,
            Func<string[], bool> took, Action<bool, TrainCar[]> sendSpawn, Action join, Action<uint> look, Action<bool> host)
        {
            var odd = guids.Last();
            var fleet = UpgradeScope.FleetWide;
            var rest = oddOil ? UpgradeMask.None : UpgradeMask.S282OilBurner;
            var failed = new List<string>();
            void Expect(bool ok, string what)
            {
                if (!ok)
                    failed.Add((oddOil ? "oil: " : "coal: ") + what);
            }
            List<Multiplayer.FittingsPacket> Wire()
            {
                var wrapperType = multiplayer.GetType("Multiplayer.API.ExternalSerializablePacketWrapper`1", true).MakeGenericType(typeof(Multiplayer.FittingsPacket));
                var read = AccessTools.Method(wrapperType, "Deserialize");
                var readerType = read.GetParameters()[0].ParameterType;
                var packets = onWire.Select(data =>
                {
                    var reader = Activator.CreateInstance(readerType, data);
                    AccessTools.Method(readerType, "GetULong", Type.EmptyTypes).Invoke(reader, null);
                    var wrapper = Activator.CreateInstance(wrapperType);
                    read.Invoke(wrapper, new[] { reader });
                    return (Multiplayer.FittingsPacket)AccessTools.Property(wrapperType, "Packet").GetValue(wrapper);
                }).ToList();
                onWire.Clear();
                return packets;
            }
            var integration = typeof(Multiplayer.Integration);
            const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Static;
            var prevScope = Main.Settings.UpgradeScope;
            Main.Settings.UpgradeScope = fleet;
            host(true);
            Fittings.ClearHost();
            // The odd one is built, then the fleet's conversion bought or taken back, and the rest built.
            Fittings.LoadLocalForTests(oddOil ? UpgradeMask.S282OilBurner : UpgradeMask.None);
            var oddCar = PerLocoUpgradesChecks.Spawn(odd).Car;
            Fittings.LoadLocalForTests(rest);
            var cars = guids.Take(guids.Count - 1).Select(g => PerLocoUpgradesChecks.Spawn(g).Car).Concat(new[] { oddCar }).ToList();
            // Named in the list's reverse: the odd one last, past what a packet carries.
            var listed = cars.AsEnumerable().Reverse().Select(c => new WeakReference<TrainCar>(c)).ToList();
            try
            {
                knownCars.InsertRange(0, listed);
                onWire.Clear();
                var two = new[] { "ReliableOrdered", "ReliableOrdered" };

                join();
                Expect(took(new[] { "ReliableOrdered" }.Concat(two).Concat(new[] { "batch" }).ToArray()),
                    "a bulk join sends host session settings and the two fittings parts in order ahead of its batch");
                // Drop the leading SessionSettingsPacket from onWire before reading the two FittingsPacket parts.
                var joinSettingsBytes = onWire.Count > 0 ? onWire[0] : null;
                if (onWire.Count > 0)
                    onWire.RemoveAt(0);
                Expect(joinSettingsBytes != null && joinSettingsBytes.Length > 0, "a bulk join puts host session settings first on the wire");
                var joined = Wire();
                // The guest's answer to its hello, and the host's ready, by the same send.
                integration.GetMethod("SendFittingsTo", hidden).Invoke(null, new object[] { ((System.Collections.IDictionary)integration.GetField("Matched", hidden).GetValue(null))[(byte)7] });
                Expect(took(two), "the answer to a hello is in two parts");
                var answered = Wire();
                Fittings.Changed();
                look(100000u);
                Expect(took(two), "the look's word is in two parts");
                var looked = Wire();
                // Unchanged since: no set sent to a guest that joins says it again, nor does the look.
                for (var i = 0; i < 5; i++)
                    sendSpawn(false, new[] { cars[i * 100], oddCar });
                look(200000u);
                Expect(took(new[] { "spawn", "spawn", "spawn", "spawn", "spawn" }) && onWire.Count == 0, "an unchanged fleet is told of again as sets are sent");
                // One set of them all, new in the world.
                sendSpawn(true, cars.ToArray());
                Expect(took(two.Concat(new[] { "spawn" }).ToArray()), "a set's word is in two parts ahead of it");
                var spawned = Wire();

                foreach (var (what, word) in new[] { ("join", joined), ("hello", answered), ("look", looked), ("set", spawned) })
                {
                    Expect(word.Count == 2 && word.Select(p => p.Seq).Distinct().Count() == 1 && word.Select(p => (int)p.Part).SequenceEqual(new[] { 0, 1 }) && word.All(p => p.Parts == 2)
                           && guids.All(g => word.SelectMany(p => p.Locomotives).Count(l => l.Guid == new Guid(g)) == 1)
                           && word.SelectMany(p => p.Locomotives).Single(l => l.Guid == new Guid(odd)).BuiltOil == oddOil
                           && word.All(p => p.Locomotives.Length <= HostLocomotives.Max && p.OilBurner == !oddOil), $"the {what}'s parts carry each locomotive once");
                    if (word.Count != 2)
                        continue;
                    Expect(what == "set" || word[1].Locomotives.Any(l => l.Guid == new Guid(odd)), $"the {what}'s last locomotive is past the first part");
                    // On a guest whose own rule is the other way, and whose first word this is, in either order.
                    foreach (var swapped in new[] { false, true })
                    {
                        host(false);
                        Multiplayer.Integration.OnClientStopped();
                        Multiplayer.Integration.OnFittings(word[swapped ? 1 : 0]);
                        var held = Fittings.HostPerLocomotive == null && Fittings.HostBuiltOil(odd) == null;
                        Multiplayer.Integration.OnFittings(word[swapped ? 0 : 1]);
                        Expect(held && PerLocoUpgradesChecks.Spawn(odd).Oil == oddOil && PerLocoUpgradesChecks.Spawn(guids[0]).Oil != oddOil && PerLocoUpgradesChecks.Spawn(guids[300]).Oil != oddOil
                               && guids.All(g => Fittings.HostBuiltOil(g) == (g == odd ? oddOil : !oddOil)), $"the {what}'s guest builds each as the host's is built, once both parts are there");
                    }
                    Multiplayer.Integration.OnClientStopped();
                    host(true);
                }
                return string.Join(", ", failed);
            }
            finally
            {
                host(true);
                Multiplayer.Integration.OnClientStopped();
                knownCars.RemoveAll(w => !w.TryGetTarget(out var c) || cars.Contains(c));
                Main.Settings.UpgradeScope = prevScope;
                Fittings.LoadLocalForTests(UpgradeMask.None);
                took(new string[0]);
                GC.KeepAlive(cars);
            }
        }

        // A fittings packet cut short anywhere, or with more after it, is no part of a word: not by its GUIDs' bytes read as the part's either.
        internal static void CheckCutShort(byte[] data, byte[] end, Action<bool, string> check)
        {
            var tricky = PerLocoUpgradesChecks.Word(true, UpgradeMask.None, new HostLocomotive(new Guid(0x00010000, 0, 1, new byte[8]), UpgradeMask.None, true));
            var bad = new[] { data, PerLocoUpgradesChecks.Bytes(tricky) }
                .SelectMany(whole => Enumerable.Range(0, whole.Length).Select(n => whole.Take(n).ToArray()).Concat(new[] { whole.Concat(new byte[] { 0 }).ToArray(), whole.Concat(end).ToArray() }))
                .Select(cut => PerLocoUpgradesChecks.Parsed(cut, out _)).ToList();
            var over = (byte[])data.Clone();
            over[15] = 255;
            check(PerLocoUpgradesChecks.Parsed(PerLocoUpgradesChecks.Bytes(tricky), out _).Parts == 1 && bad.All(p => p.Part == 0 && p.Parts == 0) && PerLocoUpgradesChecks.Parsed(over, out _).Parts == 0,
                $"a fittings packet cut short anywhere is no part of a word ({bad.Count(p => p.Parts != 0)} of {bad.Count} are)");
        }

        // A word in parts on a guest: the one before it stands until the last part, and a newer drops one still short.
        internal static void CheckWordInParts(Action<bool, string> check)
        {
            const int cars = HostLocomotives.Max + 1;
            Guid Named(int i) => new Guid(i, 9, 0, new byte[8]);
            Multiplayer.FittingsPacket[] Parts(bool oil, int count = cars)
            {
                var word = PerLocoUpgradesChecks.Word(true, UpgradeMask.None, Enumerable.Range(1, count).Select(i => new HostLocomotive(Named(i), UpgradeMask.S282Stoker, oil)).ToArray());
                word.CarFittings = Enumerable.Range(1, count).Select(i => ((ushort)i, (ushort)UpgradeMask.BrickArch)).ToArray();
                return word.Split().Select(p => PerLocoUpgradesChecks.Parsed(PerLocoUpgradesChecks.Bytes(p), out _)).ToArray();
            }
            bool? Built(int i) => Fittings.HostBuiltOil(Named(i).ToString());
            var asked = new List<ushort>();
            int Late()
            {
                asked.Clear();
                Multiplayer.Integration.ResolveLateCars(id => { asked.Add(id); return null; });
                return asked.Distinct().Count();
            }
            Multiplayer.Integration.OnClientStopped();
            var one = Parts(false);
            var three = Parts(true, 2 * HostLocomotives.Max + 1);
            var exact = Parts(false, HostLocomotives.Max);
            var shapes = one.Length == 2 && three.Length == 3 && exact.Length == 1 && exact[0].Parts == 1
                && one.All(p => p.Parts == 2 && p.CarFittings.Length == p.Locomotives.Length);

            one = Parts(false);
            Multiplayer.Integration.OnFittings(one[0]);
            var held = Built(1) == null && Late() == 0;
            Multiplayer.Integration.OnFittings(one[0]);
            held &= Built(1) == null;
            Multiplayer.Integration.OnFittings(one[1]);
            var whole = Built(1) == false && Built(cars) == false && Late() == cars;
            // The next word: the one before it stands, to its last locomotive, until all of it is here, in any order.
            three = Parts(true, 2 * HostLocomotives.Max + 1);
            Multiplayer.Integration.OnFittings(three[2]);
            Multiplayer.Integration.OnFittings(three[0]);
            var stands = Built(1) == false && Built(cars) == false && Late() == cars;
            Multiplayer.Integration.OnFittings(three[1]);
            var replaced = Built(1) == true && Built(2 * HostLocomotives.Max + 1) == true && Late() == 2 * HostLocomotives.Max + 1;
            // A word still short of a part, and a newer one of one part; the rest of the older lands late.
            var old = Parts(true);
            Multiplayer.Integration.OnFittings(old[0]);
            Multiplayer.Integration.OnFittings(PerLocoUpgradesChecks.Word(true, UpgradeMask.None, new HostLocomotive(Named(1), UpgradeMask.None, false)));
            Multiplayer.Integration.OnFittings(old[1]);
            var newest = Built(1) == false && Built(cars) == null && Late() == 0;
            // Fleet-wide, and with the session left part-way: the rest is no word of the next's.
            var left = Parts(true);
            Multiplayer.Integration.OnFittings(left[0]);
            Multiplayer.Integration.OnClientStopped();
            Multiplayer.Integration.OnFittings(left[1]);
            var session = Built(1) == null && Fittings.HostPerLocomotive == null;
            Multiplayer.Integration.OnClientStopped();
            // A part cut short in its count of parts, and one past them, is no word.
            var sent = Parts(true);
            var past = Parts(true)[1];
            past.Part = past.Parts;
            Multiplayer.Integration.OnFittings(past);
            var damaged = Built(cars) == null && Fittings.HostPerLocomotive == null;
            // All four of those bytes gone: a word of two parts is never one of one, whichever part it is.
            foreach (var piece in sent)
                foreach (var gone in new[] { 1, 2, 3, 4 })
                {
                    var bytes = PerLocoUpgradesChecks.Bytes(piece);
                    var cutPart = PerLocoUpgradesChecks.Parsed(bytes.Take(bytes.Length - gone).ToArray(), out _);
                    Multiplayer.Integration.OnFittings(cutPart);
                    damaged &= cutPart.Parts == 0 && new WordParts<int>().Take(cutPart.Seq, cutPart.Part, cutPart.Parts, 0) == null
                        && Built(1) == null && Built(cars) == null && Fittings.HostPerLocomotive == null;
                }
            // Past 512 the host has named them all: a car it hasn't named takes no network ID's mask.
            foreach (var part in Parts(false))
                Multiplayer.Integration.OnFittings(part);
            var unnamed = Fittings.HostMaskByNetId(PerLocoUpgradesChecks.Spawn(PerLocoUpgradesChecks.OilGuid).Car, UpgradeMask.BrickArch) == null;
            Multiplayer.Integration.OnClientStopped();
            check(shapes && held && whole && stands && replaced && newest && session && damaged && unnamed,
                "the host's word in parts is taken once all are here, in any order: the last word stands until then, a newer one drops it, and a part cut short is none"
                + $" ({shapes} {held} {whole} {stands} {replaced} {newest} {session} {damaged} {unnamed})");
        }
    }
}
