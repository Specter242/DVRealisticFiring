using System;
using System.IO;
using System.Linq;
using RealisticFiring.Visuals;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Offline schema, LOD, anchor and wiring checks for the S282 fittings and modeled stoker manifolds.
    /// </summary>
    internal static class S282CabFittingsChecks
    {
        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "fx", "models", "S282CabFittings.json")))
                dir = dir.Parent;
            return dir?.FullName;
        }

        private static void CheckSantaFeAndBr95(string root, Action<bool, string> check)
        {
            var file = Path.Combine(root, "fx", "models", SantaFeBr95Fittings.FileName);
            var fittings = S282CabFittingsModel.LoadFromFile(file).Fittings;
            var keys = new[] { "oil2901", "injector2901", "worthington2901", "knorr95", "injector95", "grate95", "ashpan95" };
            check(keys.All(k => fittings[k].Meshes.Select(m => m.Lod).OrderBy(i => i).SequenceEqual(new[] { 0, 1 })),
                "2901 and BR95 have both detail levels for every fitting");
            var santaFe = LocomotiveProfiles.For(SantaFeBr95Fittings.SantaFe);
            var oil = santaFe.Cab.OilBurnerLooseWheels;
            check(oil[OilBurnerFit.Atomizer.Id] == "HW.014" && oil[OilBurnerFit.Heater.Id] == "HW.017"
                  && !oil.ContainsKey(OilBurnerFit.ShopSteam.Id)
                  && santaFe.Cab.InjectorDummyWheel?.Name == "Injector 2"
                  && fittings["oil2901"].Plates.Select(p => p.Text).SequenceEqual(new[] { "ATOMIZER", "OIL HEATER" }),
                "2901 keeps its atomizer and oil heater valve assignments, header plates and second injector wheel (no cab shop steam)");
            var br = LocomotiveProfiles.For(SantaFeBr95Fittings.Br95).Cab;
            var pump = fittings["knorr95"];
            var wall = fittings["worthington2901"];
            check(br.FeedPumpSpot?.ValveInCar == pump.Origin && pump.Gauge.At[1] == br.FeedPumpSpot.Value.Gauge.y
                  && pump.Gauge.At[1] - pump.Gauge.Radius - .06f * pump.Wheel.Scale > .05f
                  && pump.Gauge.Radius >= .04222f && wall.Gauge.Radius >= .04222f && wall.Seat[3] == -90f
                  && Math.Abs(wall.Seat[1] - 2.96506f - FeedPumpCab.LeverGaugeSeatFor(santaFe.Id).y) < .0001f,
                "pump stands match their seats, allow for full bezels and clear the Knorr valve target by 50 mm vertically");
            var grate = fittings["grate95"].Seat;
            var move = br.DropGrateOffset.Value;
            check(Math.Abs(grate[0] + .81498f - move.x) < .0001f && Math.Abs(grate[2] + 3.82766f - move.z) < .0001f
                  && br.AshpanNoHanger && br.AshpanPull.Value.x < fittings["ashpan95"].Seat[0] - .1f
                  && fittings["injector95"].Plate.Text == "INJ STEAM",
                "BR95 deck socket follows the shaker offset and the ashpan pull clears the guide");
        }

        internal static void Run(Action<bool, string> check)
        {
            var root = RepoRoot();
            check(root != null, "S282CabFittings.json exists in fx/models");
            if (root == null)
                return;

            CheckSantaFeAndBr95(root, check);

            var fittingsPath = Path.Combine(root, "fx", "models", S282CabFittingsModel.ModelFile);
            var fittings = S282CabFittingsModel.LoadFromFile(fittingsPath);
            var requiredKeys = new[]
            {
                "drifting",
                "jets",
                "feedPumpTwoPerson",
                "feedPumpTwoPersonFloor",
                "feedPumpOnePerson",
                "booster",
            };
            check(requiredKeys.All(k => fittings.Fittings.ContainsKey(k)),
                $"S282CabFittings.json carries all {requiredKeys.Length} modeled cab stands");
            check(requiredKeys.All(k => fittings.Fittings[k].Meshes.Any(m => m.Lod == 0) && fittings.Fittings[k].Meshes.Any(m => m.Lod == 1)),
                "every S282 cab fitting provides both LOD0 and LOD1 meshes");
            check(requiredKeys.All(k => fittings.Fittings[k].Wheel != null && fittings.Fittings[k].Wheel.Scale > 0.5f),
                "every S282 cab fitting defines a valid handwheel spindle anchor");
            check(fittings.Fittings["drifting"].Plate != null && fittings.Fittings["jets"].Plate != null,
                "drifting and over-fire jets stands carry integrated nameplate anchors");
            check(fittings.Fittings["feedPumpTwoPerson"].Gauge != null
                  && fittings.Fittings["feedPumpTwoPersonFloor"].Gauge != null
                  && fittings.Fittings["feedPumpOnePerson"].Gauge != null,
                "all three feed pump stands define gauge anchors");
            check(fittings.Fittings["booster"].Latch != null
                  && fittings.Fittings["booster"].Gauge != null
                  && fittings.Fittings["booster"].Plates?.Length == 2,
                "booster wall stand defines latch, gauge, idling wheel and two nameplate anchors");
            check(fittings.Fittings.ContainsKey("firemanGlass")
                  && fittings.Fittings["firemanGlass"].Meshes.Any(m => m.Lod == 0)
                  && fittings.Fittings["firemanGlass"].Meshes.Any(m => m.Lod == 1),
                "S282CabFittings.json carries modeled LOD0/LOD1 plumbing for the 2P fireman sight glass");

            check(S282ManifoldModel.FileFor("S464-730", false) == S282ManifoldModel.HudsonFile
                  && S282ManifoldModel.FileFor("FEF-3", false) == S282ManifoldModel.FefFile
                  && S282ManifoldModel.FileFor("S484-840A", false) == S282ManifoldModel.S484File
                  && S282ManifoldModel.FileFor("unknown", false) == null
                  && S282ManifoldModel.FileFor("LocoS282A", false) == S282ManifoldModel.OnePersonModelFile
                  && S282ManifoldModel.FileFor("LocoS282A", true) == S282ManifoldModel.ModelFile,
                "Manifold selection keeps the Hudson, stock layouts and parts-built cabs distinct");
            check(!StokerCab.UsesModeledLever("S484-840A")
                  && StokerCab.UsesModeledLever("FEF-3")
                  && StokerCab.UsesModeledLever("S464-730")
                  && !StokerCab.UsesModeledLever("LocoS282A"),
                "S484-840A keeps the stock floor stoker reverser while FEF-3 and Hudson use their modeled levers");
            foreach (var (file, place) in new[]
            {
                (S282ManifoldModel.ModelFile, "seatfront"),
                (S282ManifoldModel.OnePersonModelFile, "rightshelf"),
                (S282ManifoldModel.HudsonFile, "hudson"),
                (S282ManifoldModel.FefFile, "FEF-3"),
                (S282ManifoldModel.S484File, "S484-840A"),
            })
            {
                var path = Path.Combine(root, "fx", "models", file);
                var model = S282ManifoldModel.LoadFromFile(path);
                check(model.Place == place, $"{file} is built for place '{place}'");
                check(model.Meshes.Any(m => m.Lod == 0) && model.Meshes.Any(m => m.Lod == 1),
                    $"{file} provides both LOD0 and LOD1 meshes");
                if (place == "hudson")
                {
                    var dials = model.Gauges.OrderBy(g => g.At[0]).ToArray();
                    check(dials.All(g => g.Radius >= .04222f)
                          && dials.Zip(dials.Skip(1), (a, b) => b.At[0] - a.At[0] - a.Radius - b.Radius).All(gap => gap >= .010f),
                        "Hudson cloned pressure gauge bezels have at least 10 mm between rims");
                    check(model.FeedBracket.Select(m => m.Lod).OrderBy(lod => lod).SequenceEqual(new[] { 0, 1 }),
                        "Hudson feedwater gauge has a modeled bracket at both detail levels");
                    var upper = model.Valves.Where(v => v.Valve != "master" && v.At[1] > -.05f)
                        .OrderBy(v => v.At[0]).Select(v => v.Valve);
                    var lower = model.Valves.Where(v => v.At[1] <= -.05f).OrderBy(v => v.At[0]).Select(v => v.Valve);
                    check(upper.SequenceEqual(new[] { "leftBack", "fines", "rightBack" })
                          && lower.SequenceEqual(new[] { "leftFront", "rightFront" }),
                        "Hudson HT jets follow the staggered valve order in the firing course");
                    var master = model.Valves.Single(v => v.Valve == "master");
                    var leftBack = model.Valves.Single(v => v.Valve == "leftBack");
                    check(Math.Abs(master.At[0] - leftBack.At[0]) < .001f && master.At[1] - leftBack.At[1] >= .08f,
                        "Hudson master sits above the left back jet, inboard of the native throttle");
                    check(model.ReverseStand != null && model.ReverseLever != null
                          && model.ReverseLever.Vertices.Any(v => v[0] > .15f && v[2] < -.15f),
                        "Hudson has an independent valve stand and bent operating handle");
                }
                var expected = S282ManifoldModel.Plates.Keys.Where(k => k != "engine" || (place != "hudson" && !model.IsNorthern)).ToList();
                if (model.IsNorthern)
                {
                    if (place == "FEF-3")
                        expected.Add("copy");
                    var dials = model.Gauges.OrderBy(g => g.At[0]).ToArray();
                    check(dials.Select(g => g.Reading).SequenceEqual(S282ManifoldModel.GaugeOrder)
                          && model.FeedGauge.Reading == "coldPump" && model.FeedValve.Valve == "pump"
                          && Math.Abs(model.FeedGauge.At[1] - model.FeedValve.At[1] - .12f) < .0001f,
                        $"{place} carries three stoker dials and a Worthington dial above its own valve");
                    check(model.ReverseStand != null && model.ReverseLever != null
                          && Math.Abs(model.ReversePivot[1] - .265f - (place == "FEF-3" ? 2.32651f : 2.1748f)) < .0001f,
                        $"{place} has a separate reverse handle and pedestal on its deck");
                    foreach (var mesh in model.Meshes)
                    {
                        // Round up the actual half-size S282 bezel. The mesh check also includes the top lug.
                        var all = dials.Concat(new[] { model.FeedGauge }).ToList();
                        var gap = all.SelectMany((a, i) => all.Skip(i + 1).Select(b =>
                            Math.Sqrt(Math.Pow(a.At[0] - b.At[0], 2) + Math.Pow(a.At[1] - b.At[1], 2)) - .0846)).Min();
                        check(gap >= .025 && all.All(g => g.Radius >= .0423f && mesh.Vertices.Any(v =>
                            Math.Abs(v[0] - g.At[0]) < .034f && Math.Abs(v[1] - g.At[1]) < .034f && v[2] > .135f)),
                            $"{place} LOD{mesh.Lod} has at least 25 mm between bezels and a support behind every gauge");
                    }
                }
                check(model.Valves.Length == expected.Count && expected.All(k => model.Valves.Any(v => v.Valve == k)),
                    $"{file} defines exactly the {expected.Count} stoker valves fitted to this cab");
                check(model.Gauges != null && model.Gauges.Length == 3
                      && S282ManifoldModel.GaugeOrder.All(r => model.Gauges.Any(g => g.Reading == r)),
                    $"{file} defines all 3 stoker gauge anchors");
            }

            check(S282CabFittingsModel.PickInteriorMaterialName(new[] { "LocoS282A_Interior", "LocoS282AMuseumNew_Interior" }) == "LocoS282AMuseumNew_Interior"
                  && S282CabFittingsModel.PickInteriorMaterialName(new[] { "LocoS282ADVRTNew_Interior (Instance)" }) == "LocoS282ADVRTNew_Interior (Instance)"
                  && S282CabFittingsModel.PickInteriorMaterialName(new[] { "LocoS282A_Interior (Instance)" }) == "LocoS282A_Interior (Instance)",
                "S282CabFittingsModel prefers painted cab interior materials over default donors");
        }
    }
}
