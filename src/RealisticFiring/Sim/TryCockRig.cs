using System.Collections.Generic;
using System.Linq;
using LocoSim.Implementations;
using RealisticFiring.Core;

namespace RealisticFiring.Sim
{
 internal sealed class TryCockRig
    {
        /// <summary>The cocks' controls: the try cocks top to bottom, then the glass's top and bottom cocks.</summary>
        public static readonly IReadOnlyList<StokerJetControls.Valve> Valves = new[]
        {
            new StokerJetControls.Valve("rfTryCockTop", "Top try cock", null, 0f),
            new StokerJetControls.Valve("rfTryCockMiddle", "Middle try cock", null, 0f),
            new StokerJetControls.Valve("rfTryCockBottom", "Bottom try cock", null, 0f),
            new StokerJetControls.Valve("rfGlassCockTop", "Glass top cock", null, 0f),
            new StokerJetControls.Valve("rfGlassCockBottom", "Glass bottom cock", null, 0f),
        };

        /// <summary>
        /// The fireman's glass's two cocks, at its top and foot (#159, the S282's two-person cab): a second glass on
        /// the fireman's side of the backhead, its cocks blowing it through as the stock glass's do. In every graph
        /// that has try cocks, unsaved; worked only where the cab draws that glass.
        /// </summary>
        public static readonly IReadOnlyList<StokerJetControls.Valve> FiremanGlassValves = new[]
        {
            new StokerJetControls.Valve("rfFiremanGlassTop", "Fireman's glass top cock", null, 0f),
            new StokerJetControls.Valve("rfFiremanGlassBottom", "Fireman's glass bottom cock", null, 0f),
        };

        /// <summary>How many of <see cref="Valves"/> are try cocks; the rest are the glass's.</summary>
        public const int TryCocks = 3;

        /// <summary>The glass's top cock's index in <see cref="Valves"/>.</summary>
        public const int GlassTop = 3;

        /// <summary>The glass's bottom cock's index in <see cref="Valves"/>.</summary>
        public const int GlassBottom = 4;

        /// <summary>An engine's cocks: the cab's valve meshes and their heights in the boiler, top to bottom.</summary>
        internal readonly struct Fit
        {
            public Fit(string[] meshes, float[] levels)
            {
                Meshes = meshes;
                Levels = levels;
            }

            /// <summary>The cab's own loose valve wheel for each cock.</summary>
            public string[] Meshes { get; }

            /// <summary>
            /// Each cock's height on the boiler's level scale (the one the
            /// glass reads, 0 to 1): a try cock's from its wheel's center on
            /// the glass, the glass's drawn length spanning its indicator's
            /// range; the glass's own at its range's top and foot, where its
            /// connections are.
            /// </summary>
            public float[] Levels { get; }
        }

        private static readonly Dictionary<TrainCar, TryCockRig> ByCar = new Dictionary<TrainCar, TryCockRig>();

        private readonly Port[] ports;
        private Port[] firemanPorts;
        private readonly BoilerWaterRig water;
        private readonly Boiler boiler;

        private TryCockRig(TrainCar car, BoilerWaterRig water, Boiler boiler, Fit fit, Port[] ports)
        {
            Car = car;
            this.water = water;
            this.boiler = boiler;
            Levels = fit.Levels;
            Meshes = fit.Meshes;
            this.ports = ports;
        }

        public TrainCar Car { get; }

        /// <summary>The boiler water rig these cocks serve.</summary>
        public BoilerWaterRig Water => water;

        /// <summary>Each cock's height on the boiler's level scale, top to bottom.</summary>
        public float[] Levels { get; }

        /// <summary>The cab's valve wheel for each cock, top to bottom.</summary>
        public string[] Meshes { get; }

        /// <summary>Whether engines of <paramref name="livery"/> have try cocks to work.</summary>
        public static bool Fits(string livery) =>
            LocomotiveProfiles.TryGet(livery, out var profile) && profile.TryCocks.HasValue;

        public static bool TryGet(TrainCar car, out TryCockRig rig)
        {
            rig = null;
            return car != null && ByCar.TryGetValue(car, out rig);
        }

        /// <summary>Sets up <paramref name="car"/>'s try cocks on its boiler. Returns a line for the log, or null for an engine without them.</summary>
        public static string Attach(TrainCar car, SimulationFlow flow)
        {
            foreach (var gone in ByCar.Keys.Where(c => c == null).ToList())
                ByCar.Remove(gone);
            var livery = car != null && car.carLivery != null ? car.carLivery.id : null;
            if (!LocomotiveProfiles.TryGet(livery, out var profile) || !(profile.TryCocks is Fit fit) || flow == null)
                return null;
            var boiler = flow.OrderedSimComps.OfType<Boiler>().FirstOrDefault();
            if (boiler == null || !BoilerWaterRig.TryGet(boiler, out var water))
                return "no boiler water to put try cocks on";
            var ports = Valves.Select(v => flow.TryGetPort(v.PortId, out var port, canBeNullOrEmpty: true) ? port : null).ToArray();
            if (ports.Any(p => p == null))
                return "try cocks' controls missing from the sim; none fitted";
            var rig = new TryCockRig(car, water, boiler, fit, ports);
            var fireman = FiremanGlassValves.Select(v => flow.TryGetPort(v.PortId, out var port, canBeNullOrEmpty: true) ? port : null).ToArray();
            rig.firemanPorts = fireman.All(p => p != null) ? fireman : null;
            ByCar[car] = rig;
            water.TryCocks = rig;
            return $"try cocks at {string.Join(", ", fit.Levels.Take(TryCocks).Select(l => l.ToString("F2")))} of the boiler, the glass's cocks at " +
                   $"{fit.Levels[GlassTop]:F2} and {fit.Levels[GlassBottom]:F2} (crown sheet at {water.CrownSheetLevelNormalized:F2})";
        }

        /// <summary>The boiler readout the glass shows.</summary>
        public string WaterLevelPortId => boiler.waterLevelReadOut.id;

        /// <summary>Cock <paramref name="index"/>'s control port.</summary>
        public Port PortOf(int index) => ports[index];

        /// <summary>How far cock <paramref name="index"/> is open, 0 to 1.</summary>
        public float Opening(int index) => Smoothing.Clamp01(Smoothing.Finite(ports[index].Value));

        /// <summary>Whether the sim has the fireman's glass's cocks (<see cref="FiremanGlassValves"/>).</summary>
        public bool HasFiremanGlass => firemanPorts != null;

        /// <summary>The fireman's glass's cock <paramref name="index"/> (0 top, 1 foot)'s control port, or null.</summary>
        public Port FiremanPortOf(int index) => firemanPorts?[index];

        /// <summary>How far the fireman's glass's cock <paramref name="index"/> (0 top, 1 foot) is open, 0 to 1.</summary>
        public float FiremanOpening(int index) => firemanPorts != null ? Smoothing.Clamp01(Smoothing.Finite(firemanPorts[index].Value)) : 0f;

        /// <summary>
        /// How far the glass cocks at the glasses' top (or foot) are open, the wider of the two glasses': both
        /// glasses stand on the same water and steam connections' heights, and the standing column they show is
        /// one (<see cref="BoilerWaterRig.GlassChoke"/>), so blowing either through flushes it.
        /// </summary>
        public float GlassCockOpening(bool bottom) =>
            System.Math.Max(Opening(bottom ? GlassBottom : GlassTop), FiremanOpening(bottom ? 1 : 0));

        /// <summary>What the fireman's glass's cock <paramref name="index"/> (0 top, 1 foot) lets out now: as the stock glass's at its height.</summary>
        public TryCockFlow FiremanFlow(int index) => FlowAt(FiremanOpening(index), Levels[index == 0 ? GlassTop : GlassBottom]);

        /// <summary>Whether any cock is open.</summary>
        public bool AnyOpen
        {
            get
            {
                // Read every tick: no enumerator.
                for (var i = 0; i < ports.Length; i++)
                {
                    if (ports[i].Value > 0f)
                        return true;
                }
                if (firemanPorts != null)
                    for (var i = 0; i < firemanPorts.Length; i++)
                    {
                        if (firemanPorts[i].Value > 0f)
                            return true;
                    }
                return false;
            }
        }

        /// <summary>
        /// What cock <paramref name="index"/> lets out now: the try cocks tap
        /// the boiler directly and always read the true boiler surface (water,
        /// swell, and foam, unaffected by a choked gauge glass), on both host
        /// and multiplayer guests (mirrored via <see cref="ClientMirror"/>).
        /// </summary>
        public TryCockFlow Flow(int index) => FlowAt(Opening(index), Levels[index]);

        private TryCockFlow FlowAt(float opening, float level)
        {
            var foam = water.FoamNow;
            var surface = water.HasTrueSurface ? water.TrueSurfaceLevel : boiler.waterLevelReadOut.Value;
            return TryCock.Flow(opening, surface - level, foam,
                boiler.pressureReadOut.Value, boiler.temperatureReadOut.Value);
        }

        /// <summary>Creates a rig directly on a boiler and five valve ports, for checks outside the game.</summary>
        internal static TryCockRig Create(BoilerWaterRig water, Boiler boiler, Port[] ports, string livery = "LocoS282A")
        {
            var fit = LocomotiveProfiles.For(livery).TryCocks.Value;
            var rig = new TryCockRig(null, water, boiler, fit, ports);
            water.TryCocks = rig;
            return rig;
        }

        /// <summary>Everything the cocks let out now, kg/s: boiler water and steam.</summary>
        public (float Water, float Steam) Total()
        {
            var water = 0f;
            var steam = 0f;
            for (var i = 0; i < ports.Length; i++)
            {
                if (!(ports[i].Value > 0f))
                    continue;
                var flow = Flow(i);
                water += flow.Water;
                steam += flow.Steam;
            }
            if (firemanPorts != null)
                for (var i = 0; i < firemanPorts.Length; i++)
                {
                    if (!(firemanPorts[i].Value > 0f))
                        continue;
                    var flow = FiremanFlow(i);
                    water += flow.Water;
                    steam += flow.Steam;
                }
            return (water, steam);
        }
    }
}
