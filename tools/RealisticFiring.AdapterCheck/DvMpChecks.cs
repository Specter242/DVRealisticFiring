#if DVMP
using System;
using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.DvMp;
using RealisticFiring.Shed;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// The DvMp add-on, offline (no session, no DvMp): its messages and
    /// states carried whole and damaged ones dropped, the session's shape the
    /// Multiplayer add-on's hello carries and within DvMp's join settings'
    /// limits, and nothing of DvMp's ways on under the Multiplayer mod.
    /// </summary>
    internal static class DvMpChecks
    {
        private static bool AddRangeAnd<T>(this List<T> list, IEnumerable<T> items)
        {
            list.AddRange(items);
            return true;
        }

        internal static void Run(Action<bool, string> check)
        {
            var engines = new[] { new HostLocomotive(Guid.NewGuid(), UpgradeMask.S060OilBurner, true),
                new HostLocomotive(Guid.NewGuid(), UpgradeMask.S060OilBurner, false) };
            var built = Wire.BuiltState(engines);
            check(Wire.ReadBuilt(built, out var received) && engines.SequenceEqual(received)
                  && !Wire.ReadBuilt(built.Take(built.Length - 1).ToArray(), out _)
                  && !Wire.ReadBuilt(built.Concat(new byte[] { 0 }).ToArray(), out _),
                "DvMp keeps the S060's running firebox distinct from a pending purchase by GUID and drops broken lists");

            var data = new byte[] { 1, 2, 3, 250 };
            var mirrored = Wire.ReadMirror(Wire.MirrorMessage(400000u, data), out var mirrorCar, out var mirrorData)
                           && mirrorCar == 400000u && mirrorData.SequenceEqual(data) && !Wire.ReadMirror(new byte[3], out _, out _);
            var evented = Wire.ReadEvent(Wire.EventMessage(70000u, FireEvent.PlugMelted, 1.5f), out var eventCar, out var fireEvent, out var eventValue)
                          && eventCar == 70000u && fireEvent == FireEvent.PlugMelted && eventValue == 1.5f
                          && !Wire.ReadEvent(Wire.EventMessage(1u, (FireEvent)200, 0f), out _, out _, out _)
                          && !Wire.ReadEvent(Wire.EventMessage(1u, FireEvent.Flareback, float.NaN), out _, out _, out _);
            check(mirrored && evented, "a loco's mirror and its fire events reach a DvMp follower whole by a car ID past 65535; a damaged or unknown one is dropped");

            var sent = new Wire.ActionMessage
            {
                Car = 123456u, Action = FireAction.Ignite, Zone = 4, Direction = 2, Value = 2.5f, Seq = 65535, Origin = 3, Relayed = true,
            };
            var action = Wire.Write(sent);
            var read = Wire.ReadAction(action, out var got) && got.Car == sent.Car && got.Action == FireAction.Ignite && got.Zone == 4
                       && got.Direction == 2 && got.Value == 2.5f && got.Seq == 65535 && got.Origin == 3 && got.Relayed;
            var longer = action.Concat(new byte[] { 0 }).ToArray();
            var shorter = action.Take(action.Length - 1).ToArray();
            sent.Value = float.PositiveInfinity;
            var infinite = Wire.Write(sent);
            sent.Value = 0f;
            sent.Action = (FireAction)250;
            var unknown = Wire.Write(sent);
            check(read && !Wire.ReadAction(longer, out _) && !Wire.ReadAction(shorter, out _) && !Wire.ReadAction(infinite, out _)
                  && !Wire.ReadAction(unknown, out _) && (int)FireAction.Ignite == 19,
                "a fire action to a loco's owner carries its order, its first sender, and whether it was passed on; one too long, short, unfinite, or unknown is dropped; the Multiplayer add-on's actions keep their numbers");

            var shovel = new Wire.ActionMessage { Action = FireAction.Shovelful, Zone = (sbyte)GrateZone.BackLeft,
                Direction = NetActions.HalfRow, Value = 6f, Relayed = true };
            check(Wire.ReadAction(Wire.Write(shovel), out var receivedShovel) && receivedShovel.Action == shovel.Action
                  && receivedShovel.Zone == shovel.Zone && receivedShovel.Direction == NetActions.HalfRow
                  && receivedShovel.Value == shovel.Value && receivedShovel.Relayed,
                "DvMp carries the two-column shovel target and its mass through a relay");

            var notice = Wire.ReadNotice(Wire.NoticeMessage("Fireman: Road\n" + new string('x', 1000)));
            check(notice != null && notice.Length == Wire.MaxNotice && !notice.Any(char.IsControl) && Wire.ReadNotice(new byte[] { 0xff, 0xfe }) == null,
                "a notice from a loco's owner is cut to length and to printable characters; one that is no text is dropped");

            var air = Wire.ReadDoorAir(Wire.DoorAirMessage(90000u, (byte)AutoFireDoorAir.Exhausted, 65534), out var airCar, out var airKind, out var airSeq)
                      && airCar == 90000u && airKind == (byte)AutoFireDoorAir.Exhausted && airSeq == 65534;
            var heard = new Dictionary<uint, (byte Source, ushort Seq)>();
            var fresh = DoorAirSync.Fresh(90000u, 3, 11, heard) && !DoorAirSync.Fresh(90000u, 3, 10, heard) && DoorAirSync.Fresh(90000u, 3, 12, heard)
                        && DoorAirSync.Fresh(90000u, 4, 1, heard) && DoorAirSync.Fresh(90001u, 3, 65535, heard) && DoorAirSync.Fresh(90001u, 3, 0, heard);
            check(air && fresh && !DoorAirSync.Known(0) && DoorAirSync.Known((byte)AutoFireDoorAir.Admitted),
                "a fire door's air reaches the other DvMp players whole, and one older than the last from that player is dropped");

            var rules = Wire.ReadRules(Wire.RulesState(true, false), out var hides, out var lights) && hides && !lights
                        && !Wire.ReadRules(new byte[] { 2, 0 }, out _, out _) && !Wire.ReadRules(new byte[] { 1 }, out _, out _);
            check(rules, "the host's display and lighter rules are read from its world state whole, and a damaged one is dropped");

            var save = "{\"sim\":{\"firebox\":{\"coal\":12.5}},\"rfBoilerWater\":{\"solids\":3}," + new string(' ', 5000) + "\"dmg\":{}}";
            var state = Wire.Write(new Wire.CarStateMessage { Ending = true, Layout = ClientMirror.LayoutSignature, Save = save });
            var packed = Wire.ReadCarState(state, out var car) && car.Ending && car.Layout == ClientMirror.LayoutSignature && car.Save == save;
            var damaged = (byte[])state.Clone();
            damaged[damaged.Length - 5] ^= 0x5a;
            var otherVersion = (byte[])state.Clone();
            otherVersion[0] = 2;
            check(packed && state.Length < save.Length / 2 && !Wire.ReadCarState(damaged, out _) && !Wire.ReadCarState(otherVersion, out _),
                $"a loco's save is kept packed as its DvMp car state ({save.Length} bytes in {state.Length}) and read back whole; a damaged one or another format's is dropped");

            var report = new PlugReport
            {
                Place = PlugPlace.InEngine, Holder = 2, Car = 300000u, Position = new Vector3(1234.5f, 120.25f, -6789.75f),
                Rotation = new Quaternion(0f, 0.7071068f, 0f, 0.7071068f), Settled = true, Seq = 40000,
            };
            var plug = StandSync.ReadPlug(StandSync.PlugMessage("HB-T1-03", report, true), out var key, out var gotPlug, out var poseOnly)
                       && key == "HB-T1-03" && poseOnly && gotPlug.Place == PlugPlace.InEngine && gotPlug.Holder == 2 && gotPlug.Car == 300000u
                       && gotPlug.Position == report.Position && Quaternion.Angle(gotPlug.Rotation, report.Rotation) < 0.01f && gotPlug.Settled && gotPlug.Seq == 40000;
            report.Position = new Vector3(float.NaN, 0f, 0f);
            var notANumber = StandSync.ReadPlug(StandSync.PlugMessage("x", report, false), out _, out _, out _);
            report.Position = Vector3.zero;
            report.Rotation = new Quaternion(0f, 0f, 0f, 0f);
            var noTurn = StandSync.ReadPlug(StandSync.PlugMessage("x", report, false), out _, out _, out _);
            report.Rotation = Quaternion.identity;
            report.Place = (PlugPlace)9;
            var noPlace = StandSync.ReadPlug(StandSync.PlugMessage("x", report, false), out _, out _, out _);
            var valve = StandSync.ReadValve(StandSync.ValveMessage("HB-T1-03", 1.7f, 12), out var valveKey, out var valveValue, out var valveSeq)
                        && valveKey == "HB-T1-03" && valveValue == 1f && valveSeq == 12
                        && !StandSync.ReadValve(StandSync.ValveMessage("x", float.NaN, 1), out _, out _, out _);
            check(plug && !notANumber && !noTurn && !noPlace && valve,
                "a shed stand's plug (in an engine past car 65535) and valve reach the host and back whole; a pose not a number, no turn, or an unknown place is dropped");

            var parts = SessionShape.Parts().ToList();
            var keys = parts.Select(p => Wire.ShapePrefix + p.Key).ToList();
            check(parts.Count == SessionShape.Text().Split(';').Length
                  && keys.Distinct().Count() == keys.Count && keys.All(k => k.Length <= global::DvMp.Api.DvMpApi.MaxKey)
                  && parts.All(p => (p.Value ?? "yes").Length <= global::DvMp.Api.DvMpApi.MaxJoinSettingValue)
                  && parts.Count <= global::DvMp.Api.DvMpApi.MaxJoinSettings,
                $"the session's shape goes part by part, as in the Multiplayer add-on's hello, and each part fits a DvMp join setting ({parts.Count} parts)");

            var fuelAction = Wire.ReadFuelAction(Wire.FuelActionMessage(500000u, 65535, (byte)Items.StartingFuelItem.FillAction), out var fuelItem, out var fuelSeq, out var fuelKind)
                             && fuelItem == 500000u && fuelSeq == 65535 && fuelKind == Items.StartingFuelItem.FillAction
                             && !Wire.ReadFuelAction(Wire.FuelActionMessage(1u, 1, (byte)(Items.StartingFuelItem.LastAction + 1)), out _, out _, out _)
                             && !Wire.ReadFuelAction(Wire.FuelActionMessage(0u, 1, 0), out _, out _, out _);
            var entries = Enumerable.Range(1, 200).Select(i => new Wire.FuelEntry { Item = (uint)(70000 + i), Oil = i * 0.001f, Lit = i % 2 == 0, Count = (byte)(i % 13) }).ToList();
            var fuelMessages = Enumerable.Range(0, 3).Select(k => Wire.FuelStateMessage(7, entries, k * Wire.MostFuelEntries, Math.Min(Wire.MostFuelEntries, entries.Count - k * Wire.MostFuelEntries))).ToList();
            var fuelBack = new List<Wire.FuelEntry>();
            var fuelRead = fuelMessages.All(m => Wire.ReadFuelState(m, out var seq, out var got) && seq == 7 && fuelBack.AddRangeAnd(got));
            var badOil = new List<Wire.FuelEntry> { new Wire.FuelEntry { Item = 1, Oil = float.NaN } };
            var badCount = new List<Wire.FuelEntry> { new Wire.FuelEntry { Item = 1, Count = 13 } };
            check(fuelAction && fuelRead && fuelBack.Count == 200 && fuelBack.Zip(entries, (x, y) => x.Item == y.Item && x.Oil == y.Oil && x.Lit == y.Lit && x.Count == y.Count).All(b => b)
                  && fuelMessages.All(m => m.Length <= global::DvMp.Api.DvMpApi.MaxUnreliable)
                  && !Wire.ReadFuelState(Wire.FuelStateMessage(1, badOil, 0, 1), out _, out _) && !Wire.ReadFuelState(Wire.FuelStateMessage(1, badCount, 0, 1), out _, out _),
                $"a request to the game simulating a starting fuel item, and the fuel and counts of 200 items in {fuelMessages.Count} unreliable messages within DvMp's {(global::DvMp.Api.DvMpApi.MaxUnreliable)} bytes, arrive whole; an unknown action, an oil not a number, or a count past a crate's is dropped");

            var fee = new Wire.FeeMessage { Car = 300000u, Units = 12.25, SteamKg = 40.5f, HotKg = 3f };
            var feeRead = Wire.ReadFee(Wire.Write(fee), out var feeBack) && feeBack.Car == fee.Car && feeBack.Units == fee.Units && feeBack.SteamKg == fee.SteamKg && feeBack.HotKg == fee.HotKg;
            var feeBad = new[]
            {
                new Wire.FeeMessage { Car = 1, Units = double.NaN },
                new Wire.FeeMessage { Car = 1, Units = -1.0 },
                new Wire.FeeMessage { Car = 1, Units = Wire.MostFeeUnits * 2 },
                new Wire.FeeMessage { Car = 1, SteamKg = float.PositiveInfinity },
                new Wire.FeeMessage { Car = 1 },
                new Wire.FeeMessage { Car = 0, Units = 1.0 },
            }.All(m => !Wire.ReadFee(Wire.Write(m), out _));
            check(feeRead && feeBad,
                "a guest owner's fees reach the host whole (units at the career manager, the plant's steam and hot water); none, a negative, unfinite or outsize amount, or no car is dropped");

            check(!Net.PulsesByRequest && Net.Simulator == "host",
                "without the DvMp add-on a guest's lighter goes by its port and notices name the host, as under the Multiplayer mod");

            // A loco this game simulates is not stepped as a follower's.
            var savedGuest = Net.GuestCheck;
            var savedHere = Net.SimulatedHereCheck;
            try
            {
                Net.GuestCheck = () => true;
                Net.SimulatedHereCheck = _ => true;
                var threw = false;
                try
                {
                    FollowerTick.Step(null, 1f);
                }
                catch (Exception)
                {
                    threw = true;
                }
                check(!threw && !Net.Follows(null),
                    "under DvMp a guest steps no fire as a follower's where it simulates the loco, and a car that cannot be named is its own");
            }
            finally
            {
                Net.GuestCheck = savedGuest;
                Net.SimulatedHereCheck = savedHere;
            }
        }
    }
}
#endif
