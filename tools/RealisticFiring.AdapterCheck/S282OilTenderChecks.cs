using System;
using System.IO;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Visuals;

namespace RealisticFiring.AdapterCheck
{
    /// <summary>The S282 oil tender's shipped model (fx/models/S282OilTender.json): it loads and validates as the mod loads it.</summary>
    internal static class S282OilTenderChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var path = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "../../../../../fx/models/S282OilTender.json"));
            var bunker = Newtonsoft.Json.JsonConvert.DeserializeObject<S282OilTenderData>(
                File.ReadAllText(Path.Combine(Path.GetDirectoryName(path), S282OilTenderData.BunkerFile)));
            bunker.Validate(tankEngine: true);
            check(Enumerable.Range(0, 4).All(l => bunker.Meshes.Any(p => p.Lod == l && p.Name == "bunker tank" && p.Material == "LocoS060_Body"))
                && bunker.Fillers.Select(f => f.Side).OrderBy(s => s).SequenceEqual(new[] { -1, 1 })
                && bunker.TenderGauges.Length == 1, "the S060 bunker has four painted levels of detail, two service points and a level dial");
            check(new[] { "Center/CoalDump", "LocoS060_Interior_Labels/CoalDump", "Center/FireboxDoor" }.All(bunker.CabHide.Contains),
                "the S060 removes the entire shaker and door assemblies and shaker plate, including their inactive grabs");
            check(new[] { "firing stand", "gauge bracket", "valve flanges", "steam header", "sand locker", "door plate", "atomizer case" }
                    .All(n => Enumerable.Range(0, 2).All(l => bunker.Cab.Any(p => p.Lod == l && p.Name == n)))
                && S282OilTenderData.MovingPieces.Concat(new[] { "firepan", "burner", "door liner", "peephole lining" })
                    .All(n => bunker.Cab.Count(p => p.Name == n) == 1)
                && bunker.CabClones.Length == 2 && bunker.CabLabels.Length == 4 && bunker.CabGauges.Length == 1 && bunker.SandBox != null,
                "both S060 cab levels retain the same working controls, firepan and scoop station");
            check(bunker.Cab.Where(p => p.Name == "steam header").All(p => p.Material == S282OilTenderData.TankInterior)
                && bunker.CabClones.All(c => c.At[2] > -2.04f && c.At[2] < -1.904f)
                && bunker.CabGauges.Single().Pivot[2] > -2f,
                "the S060 oil valves and dial stay against the backhead and its steam lines wear the cab's own brass");
            var atomizer = bunker.CabGauges.Single();
            var faces = bunker.Cab.Where(p => p.Material == "LocoS282A_Gauges").ToArray();
            check(atomizer.Needle == S282OilTenderData.AtomizerNeedle
                && atomizer.Reads.SequenceEqual(new[] { 0f, PressureDial.Atomizer.Metric.FullScaleBar })
                && faces.All(p => p.Name == "atomizer dial")
                && faces.Select(p => p.Lod).OrderBy(l => l).SequenceEqual(new[] { 0, 1 }),
                "the S060's shared atomizer needle and both donor-atlas faces match the switchable pressure dial");
            var share = Sim.LocomotiveProfiles.For("LocoS060").OilPeepholeAreaShare;
            check(share.HasValue && Math.Abs(share.Value - Math.Pow(bunker.Peephole.Radius / 0.263, 2)) < 1e-5,
                "the S060's air opening matches its modeled peephole and round firehole");
            var export = Environment.GetEnvironmentVariable("RF_S060_SCOOP");
            if (!string.IsNullOrEmpty(export))
            {
                var scoop = Items.SandScoopMesh.Geometry();
                File.WriteAllText(export, Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    vertices = scoop.Vertices.Select(v => new[] { v.x, v.y, v.z }), triangles = scoop.Triangles
                }));
            }
            S282OilTenderData data = null;
            string failure = null;
            try
            {
                data = Newtonsoft.Json.JsonConvert.DeserializeObject<S282OilTenderData>(File.ReadAllText(path));
                data.Validate();
            }
            catch (Exception e)
            {
                failure = e.Message;
            }
            check(failure == null, "the shipped S282 oil tender model loads and validates" + (failure != null ? $" ({failure})" : ""));
            if (data == null || failure != null)
                return;
            check(Enumerable.Range(0, 4).All(lod => data.Meshes.Any(p => p.Lod == lod && p.Name == "oil tank")),
                "the oil tank has a piece for each of the tender body's four LODs");
            check(data.Meshes.Select(p => p.Material).Distinct().All(m => S282OilTenderData.Materials.Contains(m)),
                "every oil tender piece wears a stock material the mod can find");
            check(data.Cab != null && data.Cab.Any(p => p.Lod == 0) && data.CabHide.Contains("Center/CoalDump/C_CoalDump/model")
                && data.CabClones.Length > 0 && data.CabLabels.Length >= 3,
                "the oil burner's cab equipment comes with the model: its pieces, the shaker it hides, the cab's own wheel, and its plates");
            check(data.Tank.Front < -0.5f && data.Tank.HalfWidth < 1.393f && data.Tank.Top < 3.7f,
                "the tank stands behind the front sheet, inside the side sheets, and low enough to see over");

            // The burner's working controls (the S282 converted to oil, S282OilCab).
            var moving = S282OilTenderData.MovingPieces.Select(name => data.Cab.FirstOrDefault(p => p.Lod == 0 && p.Name == name)).ToList();
            check(moving.All(p => p != null)
                  && moving.Where(p => p.Name != S282OilTenderData.FiringLink)
                      .All(p => p.Vertices.All(v => Math.Abs(v[0]) < 0.4f && Math.Abs(v[1]) < 0.6f && Math.Abs(v[2]) < 0.4f)),
                "the firing valve's lever, crank, and link rod and the peephole's cover each come as a piece about its own pivot");
            var link = moving[2];
            check(link != null && Math.Abs(link.Vertices.Min(v => v[1])) < 0.001f && Math.Abs(link.Vertices.Max(v => v[1]) - 1f) < 0.001f,
                "the link rod is a metre long up its y from its foot, for the cab to stretch between its pins");
            var f = data.FiringValve;
            check(f != null && f.Shut > 0f && f.Open < 0f && f.Shut - f.Open >= 30f && f.Shown < f.Shut && f.Shown > f.Open
                  && f.Tail > 0f && f.CrankRadius > 0.03f && f.Crank[1] < f.Pivot[1],
                "the firing valve swings from shut toward the backhead to wide open toward the fireman, its crank below its pivot");
            check(data.Peephole != null && data.Peephole.Radius > 0.04f && data.Peephole.Radius < 0.1f,
                "the blanked fire door's peephole has its cover and size");
            var ports = data.CabClones.Select(c => c.Port).ToList();
            check(data.CabClones.All(c => !string.IsNullOrEmpty(c.Holder) && !string.IsNullOrEmpty(c.Control))
                  && ports.Contains(RealisticFiring.Sim.OilBurnerFit.Atomizer.PortId) && ports.Contains(RealisticFiring.Sim.OilBurnerFit.Heater.PortId),
                "the atomizer's and heater's wheels are working copies of the cab's own valves, on the burner's ports");
            var litres = RealisticFiring.Sim.StockOilConversion.LitresPerFireboxKg;
            check(litres > 0.7f && litres < 0.85f,
                $"a firebox kg (the stock coal's heat) takes {litres:F2} L of fuel oil from the tender");
        }
    }
}
