using System;
using System.IO;
using System.Linq;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>
    /// Offline schema, LOD, anchor and wiring checks for the S282 modeled cab fittings
    /// (S282CabFittings.json) and the one-person and two-person modeled stoker manifolds
    /// (S282StokerManifoldOnePerson.json, S282StokerManifold.json).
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

        internal static void Run(Action<bool, string> check)
        {
            var root = RepoRoot();
            check(root != null, "S282CabFittings.json exists in fx/models");
            if (root == null)
                return;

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

            foreach (var (file, place) in new[]
            {
                (S282ManifoldModel.ModelFile, "seatfront"),
                (S282ManifoldModel.OnePersonModelFile, "rightshelf"),
            })
            {
                var path = Path.Combine(root, "fx", "models", file);
                var model = S282ManifoldModel.LoadFromFile(path);
                check(model.Place == place, $"{file} is built for place '{place}'");
                check(model.Meshes.Any(m => m.Lod == 0) && model.Meshes.Any(m => m.Lod == 1),
                    $"{file} provides both LOD0 and LOD1 meshes");
                check(model.Valves.Length == 7 && S282ManifoldModel.Plates.Keys.All(k => model.Valves.Any(v => v.Valve == k)),
                    $"{file} defines all 7 stoker valve anchors");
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
