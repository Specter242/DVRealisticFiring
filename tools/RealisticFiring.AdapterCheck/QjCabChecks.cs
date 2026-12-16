using System;
using System.IO;
using System.Linq;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
    internal static class QjCabChecks
    {
        private static void CheckFittings(Action<bool, string> check)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "fx", "models", QjStokerCab.ModelFile)))
                dir = dir.Parent;
            check(dir != null, "QJ cab fittings asset is present");
            if (dir == null) return;
            var model = S282CabFittingsModel.LoadFromFile(Path.Combine(dir.FullName, "fx", "models", QjStokerCab.ModelFile));
            var id = QjStokerCab.Livery;
            var pump = FeedPumpCab.SpotFor(id);
            var pumpAt = new Vector3(pump.Gauge.x, pump.Gauge.y, QjStokerCab.GaugeDepth);
            var gauges = QjStokerCab.GaugeSeats.Concat(new[] { pumpAt }).ToArray();
            var seats = model.Fittings;
            check(seats["qjOverhead"].Origin == QjStokerCab.SeatFor(id).At
                  && QjStokerCab.SeatFor(id).Turns == new Vector3(-15f, 0f, 0f)
                  && seats["qjPumpValve"].Origin == (Vector3)pump.Valve
                  && seats["qjSteam"].Origin == QjStokerCab.StokerSeatFor(id)
                  && seats["qjPump"].Origin == pumpAt
                  && StokerCab.PlacementFor(id).OffsetCm == new Vector3(0f, 10f, -4f),
                "QJ sockets match the baked seats and the overhead panel slope");
            check(DropGrateCab.SeatFor(id) == new Vector3(.95f, -.17f, -.3f)
                  && StokerCab.LeverMoveFor(id) == new Vector3(-.38f, 0f, 0f)
                  && LocomotiveProfiles.For(id).Cab.AshpanNoHanger
                  && AshpanLever.TrySeat(id, out var pull) && pull == new Vector3(-1.4f, 1.44f, -0.11f)
                  && InjectorSteamCab.SeatFor(id).Move == new Vector3(-.2f, 0f, -.008f),
                "QJ ashpan rod clears the running board and injector pivot stands on its flange");
            var keys = new[] { "qjOverhead", "qjRail", "qjPump", "qjSteam", "qjPumpValve", "qjPedestal", "qjInjector" };
            foreach (var lod in new[] { 0, 1 })
            {
                check(keys.All(k => seats[k].Meshes.Count(m => m.Lod == lod && m.Triangles.Length > 0) == 1),
                    $"QJ LOD{lod} has all seven supports and sockets");
                var gap = gauges.SelectMany((g, i) => gauges.Skip(i + 1).Select(other =>
                    (g - other).magnitude - 2f * .0422f)).Min();
                check(gap >= .019f, $"QJ LOD{lod} minimum bezel clearance across four gauges is {gap * 1000f:F1} mm");
                // Each cup lip reaches the back of the half-size S282 case, 7.5 mm behind its pivot.
                check(gauges.All(g =>
                {
                    var part = seats[g == pumpAt ? "qjPump" : "qjRail"].Meshes.Single(m => m.Lod == lod);
                    var x = g == pumpAt ? 0f : g.x;
                    return part.Vertices.Count(v => Math.Abs(v[2] - g.z - .007f) < .0001f
                        && Math.Abs(Math.Sqrt((v[0] - x) * (v[0] - x) + v[1] * v[1]) - .033) < .0001) >= 12;
                }), $"QJ LOD{lod} all four cases sit on matching backing cups");
            }
        }

        internal static void Run(Action<bool, string> check)
        {
            CheckFittings(check);
            var wheels = QjStokerCab.Wheels;
            check(wheels.Count == 6 && wheels.Select(w => w.Holder).Distinct().Count() == 6
                  && wheels.Select(w => w.Port).Distinct().Count() == 6
                  && wheels.Select(w => w.Jet).OrderBy(i => i).SequenceEqual(Enumerable.Range(0, 6)),
                "QJ bank preserves six distinct native functions and provides each of the six stoker jets once");
            var expected = new[]
            {
                ("Blowdown", "blowdown.EXT_IN", StokerJetControls.Master.Id),
                ("Dynamo", "dynamoControl.EXT_IN", "rfStokerJetLeftBack"),
                ("Injector", "injector.EXT_IN", "rfStokerJetRightBack"),
                ("Compressor", "compressorControl.EXT_IN", "rfStokerJetLeftFront"),
                ("Stoker", "stokerControl.EXT_IN", "rfStokerJetRightFront"),
                ("Blower", "blower.EXT_IN", "rfStokerJetFines"),
            };
            check(expected.All(e => wheels.Any(w => w.Holder == e.Item1 && w.Port == e.Item2 && StokerJetControls.Valves[w.Jet].Id == e.Item3)),
                "QJ triangle reads as the grate: master at the top middle, front outer pair, back middle pair and fines below");
            var overhead = wheels.Where(w => w.Seat == QjStokerCab.ControlSeat.Overhead).ToArray();
            check(overhead.OrderBy(w => w.Overhead.x).Select(w => w.Holder)
                      .SequenceEqual(new[] { "Dynamo", "Compressor", "Blowdown", "Blower" })
                  && overhead.All(w => w.Overhead.y == 0f)
                  && overhead.Select(w => w.Overhead.x).OrderBy(x => x).SequenceEqual(new[] { -.3f, -.1f, .1f, .3f }),
                "QJ four auxiliary wheels form one row on the overhead panel with 20 cm center spacing");
            check(wheels.Single(w => w.Holder == "Stoker").Seat == QjStokerCab.ControlSeat.Stoker
                  && wheels.Single(w => w.Holder == "Injector").Seat == QjStokerCab.ControlSeat.FeedPump,
                "QJ stoker engine and spare injector wheel belong to the fireman's stoker and feed-pump controls");
            check(QjStokerCab.Livery == "S2102-870" && QjStokerCab.NativeBank == "Controls/fireman/",
                "QJ cab rearrangement is restricted to the inspected S2102-870 fireman-side bank");

            // The left jets ride the cab's compressor and dynamo switches (two positions over 90 degrees in
            // LittleNiko36's 1.0.2): each jet's wheel takes the right front jet's steps (whydidimake, 16 Nov).
            check(StokerJetControls.Valves[wheels.Single(w => w.Holder == QjStokerCab.RightJetHolder).Jet].Id == "rfStokerJetRightFront",
                "QJ jets take the steps of the right front jet's wheel (the cab's stoker wheel)");
            DV.CabControls.Spec.Rotary Wheel(int notches, float travel, float scroll)
            {
                var rotary = (DV.CabControls.Spec.Rotary)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(DV.CabControls.Spec.Rotary));
                rotary.useSteppedJoint = true;
                rotary.notches = notches;
                rotary.jointLimitMin = 0f;
                rotary.jointLimitMax = travel;
                rotary.scrollWheelHoverScroll = scroll;
                return rotary;
            }
            var right = Wheel(11, 177f, 0.025f);
            var left = Wheel(2, 90f, 1f);
            QjStokerCab.StepAsJet(left, right);
            check(left.notches == 11 && left.jointLimitMax == 177f && left.scrollWheelHoverScroll == 0.025f && left.useSteppedJoint,
                $"a QJ jet on a two-position switch steps as the right-hand jets do ({left.notches} steps over {left.jointLimitMax} degrees, scroll {left.scrollWheelHoverScroll})");
            var blowdown = Wheel(11, 177f, 0.05f);
            QjStokerCab.StepAsJet(blowdown, right);
            QjStokerCab.StepAsJet(null, right);
            QjStokerCab.StepAsJet(Wheel(2, 90f, 1f), null);
            check(blowdown.notches == 11 && blowdown.scrollWheelHoverScroll == 0.05f,
                "a QJ jet wheel that already steps as the right-hand ones keeps its own wheel, and a missing wheel is passed by");
        }
    }
}
