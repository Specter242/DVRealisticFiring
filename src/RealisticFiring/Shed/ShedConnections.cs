using System.Collections.Generic;
using System.Linq;
using DV.Simulation.Controllers;
using LocoSim.Implementations;
using RealisticFiring.Visuals;
using RealisticStackEffects;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring.Shed
{
 internal static class ShedConnections
    {
        /// <summary>The house line's steam at the engine, absolute bar: 100 psi (plants at 125 to 150 lb, with losses in the stall drops).</summary>
        public const float HousePressure = 7.9f;

        // The smokebox's middle this far under the stack's smoke emitter, in
        // m; the side looked for from this far out; the fitting's cap stands
        // this far proud of it on its pipe (prototype values).
        private const float UnderStack = 1.2f;
        private const float SideSearch = 3f;
        private const float FittingProud = BlowerFittings.Proud;
        private const float FallbackSide = 1.35f;

        // The water connection's guess: this far ahead of the backhead and
        // under the firehole's foot, near the mud ring, m; on an engine whose
        // cab is not fitted, this far behind the blower line's guess.
        private const float AheadOfBackhead = 1.0f;
        private const float UnderFirehole = 0.5f;
        private const float BehindSmokebox = 6f;
        private const float FallbackFirebox = 1.3f;

        private static readonly string[] CapLiveries = { "LocoDE2", "LocoDH4", "LocoDM3" };
        private const string CapName = "FuelTankCap";
        private const string FittingName = "RealisticFiring Barco fitting";
        private const string FillingName = "RealisticFiring filling connection";
        // QJ 1.0.2's existing hollow fitting, including its backing plate.
        // The mouth was measured from the end-ring vertices, not the mesh's
        // overall center (its side branch makes that center 17 mm off-axis).
        internal const string QjWaterFitting = "Model/QJ body/colliders/Cube.044";
        internal static readonly Vector3 QjWaterMouth = Sim.LocomotiveProfiles.QjWaterMouth;

        // Per-locomotive blower and water connection seats, sides, and
        // exclusions live in Sim.LocomotiveProfiles.
        private static bool TrySeated(string livery, bool water, out (Vector3 At, float Swing, float Down, float Spin, float Out) seat)
        {
            if (Sim.LocomotiveProfiles.TryGet(livery, out var profile))
            {
                var found = water ? profile.Shed.WaterSeat : profile.Shed.BlowerSeat;
                if (found.HasValue)
                {
                    seat = found.Value.AsTuple();
                    return true;
                }
            }
            if (Sim.MakerFitRegistry.TryGetShedSeat(livery, water, out seat))
                return true;
            seat = default;
            return false;
        }

        // Seats set this session on the seating bench (Visuals.SeatingBench, a
        // development tool), by livery: they come first and are never saved.
#if !PUBLIC_RELEASE
        internal static readonly Dictionary<string, (Vector3 At, float Swing, float Down, float Spin, float Out)> DevSeated =
            new Dictionary<string, (Vector3, float, float, float, float)>();
        internal static readonly Dictionary<string, (Vector3 At, float Swing, float Down, float Spin, float Out)> DevWaterSeated =
            new Dictionary<string, (Vector3, float, float, float, float)>();
#endif

        /// <summary>Whether <paramref name="livery"/> gets a shed blower line connection.</summary>
        internal static bool HasBlowerConnection(string livery) =>
            livery == null || ((!Sim.LocomotiveProfiles.TryGet(livery, out var profile) || profile.Shed.HasBlowerConnection) && Sim.MakerFitRegistry.HasShedBlower(livery));

        /// <summary>Whether <paramref name="livery"/> gets a shed water connection.</summary>
        internal static bool HasWaterConnection(string livery) =>
            livery == null || ((!Sim.LocomotiveProfiles.TryGet(livery, out var profile) || profile.Shed.HasWaterConnection) && Sim.MakerFitRegistry.HasShedWater(livery));

        private sealed class Connection
        {
            public TrainCar Car;
            public HoseKind Kind;
            public PlugSocket Socket;
            public Transform Fitting;
            public HighlightTag Outline;
            public Vector3 Guessed;
            public bool NativeFitting;
        }

        private static readonly Dictionary<SteamExhaust, Connection> BlowerSockets = new Dictionary<SteamExhaust, Connection>();
        private static readonly Dictionary<TrainCar, Connection> WaterSockets = new Dictionary<TrainCar, Connection>();

        private static IEnumerable<Connection> Connections => BlowerSockets.Values.Concat(WaterSockets.Values);

        /// <summary>
        /// Whether the shed's water hose is in this engine's connection, how
        /// far its stand's valve is open, 0 to 1 (0 with none in), whether its
        /// water is the plant's hot water, and how far its direct steam valve
        /// is open (a repair stand's).
        /// </summary>
        public static (bool In, float Opening, bool Hot, float Steam) WaterLine(TrainCar car)
        {
            if (car == null || !WaterSockets.TryGetValue(car, out var connection) || connection.Socket == null || !connection.Socket.IsPluggedIn)
                return (false, 0f, false, 0f);
            var plug = connection.Socket.Plug;
            return (true, ShedStands.Opening(plug), ShedStands.IsHot(plug), ShedStands.DirectSteam(plug));
        }

        /// <summary>
        /// How far the house blower line in this engine's connection is open,
        /// 0 to 1, by its stand's valve; 0 with none in.
        /// </summary>
        public static float BlowerLine(SteamExhaust exhaust) =>
            LineIn(exhaust) ? ShedStands.Opening(BlowerSockets[exhaust].Socket.Plug) : 0f;

 public static bool StandReaches(TrainCar car)
        {
            if (car == null)
                return false;
            foreach (var connection in BlowerSockets.Values)
            {
                if (connection.Car == car && connection.Socket != null)
                    return ShedStands.Reaches(connection.Socket.transform.position, HoseKind.BlowerLine.Length * PullsTo, HoseKind.BlowerLine);
            }
            return false;
        }

        // A station hose comes out of the hand pulled past this share of its length (PropHose).
        private const float PullsTo = 1.25f;

        /// <summary>The engine whose water connection, with a hose in, is nearest <paramref name="point"/> within <paramref name="within"/> m, or null.</summary>
        public static TrainCar WaterLineNear(Vector3 point, float within)
        {
            TrainCar nearest = null;
            var best = within * within;
            foreach (var connection in WaterSockets.Values)
            {
                if (connection.Car == null || connection.Socket == null || !connection.Socket.IsPluggedIn)
                    continue;
                var distance = (connection.Socket.transform.position - point).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = connection.Car;
                }
            }
            return nearest;
        }

        // A coupling in the hand is told where it goes on an engine this near, in m.
        private const float HintWithin = 40f;

        /// <summary>
        /// For a player who has just taken a stand's coupling in hand: where
        /// the nearest engine with a free connection for it takes it, in
        /// words; null with no such engine near. Where the hoses go was the
        /// players' most asked question, and still asked after the booklet
        /// gained its table (audit 2026-11-09).
        /// </summary>
        public static string WhereItGoes(HoseKind kind, Vector3 from)
        {
            Connection nearest = null;
            var best = HintWithin * HintWithin;
            foreach (var connection in Connections)
            {
                if (connection.Kind != kind || connection.Car == null || connection.Socket == null || connection.Socket.IsPluggedIn)
                    continue;
                var distance = (connection.Socket.transform.position - from).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = connection;
                }
            }
            if (nearest == null)
                return null;
            var local = nearest.Car.transform.InverseTransformPoint(nearest.Socket.transform.position);
            var name = char.ToUpper(kind.Name[0]) + kind.Name.Substring(1);
            var livery = nearest.Car.carLivery != null ? nearest.Car.carLivery.id : null;
            var place = Describe(livery, kind == HoseKind.Water, local, nearest.Car.Bounds.extents.z);
            return $"{name}: it goes in the connection {place} on {Sim.CarNames.LogName(nearest.Car)}";
        }

        /// <summary>
        /// The outlines of the engines' free connections for a hose of
        /// <paramref name="kind"/> within <paramref name="reach"/> m of
        /// <paramref name="from"/>, into <paramref name="found"/>, emptied first.
        /// </summary>
        public static void InReach(HoseKind kind, Vector3 from, float reach, List<HighlightTag> found)
        {
            found.Clear();
            // Each kept by its own key, so neither loop allocates.
            if (kind == HoseKind.Water)
            {
                foreach (var connection in WaterSockets.Values)
                    AddInReach(connection, from, reach, found);
            }
            else
            {
                foreach (var connection in BlowerSockets.Values)
                    AddInReach(connection, from, reach, found);
            }
        }

        private static void AddInReach(Connection connection, Vector3 from, float reach, List<HighlightTag> found)
        {
            var socket = connection.Socket;
            if (connection.Outline != null && connection.Car != null && socket != null && socket.isActiveAndEnabled && socket.IsFree
                && (socket.transform.position - from).sqrMagnitude <= reach * reach)
                found.Add(connection.Outline);
        }

        // The tag listing the fitting's renderers (BlowerFittings.Outline).
        private static HighlightTag OutlineOf(PlugSocket socket) => socket.GetComponentInChildren<HighlightTag>(true);

        // The landmarks in the readme and booklet's socket table, held in
        // Sim.LocomotiveProfiles. Water and direct steam share the filling
        // socket; the blower has its own line. Unknown engines retain the
        // description of their actual socket position.
        internal static string Describe(string livery, bool water, Vector3 local, float halfLength)
        {
            if (Sim.LocomotiveProfiles.TryGet(livery, out var profile))
            {
                var hint = water ? profile.Shed.WaterHint : profile.Shed.BlowerHint;
                if (hint != null)
                    return hint;
            }
            if (Sim.MakerFitRegistry.TryGetShedLandmark(livery, water, out var landmark))
                return landmark;
            return Describe(local, halfLength);
        }

        /// <summary>
        /// A connection's place on its engine in words, from where it sits in
        /// the engine's own frame (x to its right, y up, z to its front) and
        /// the engine's half length, m.
        /// </summary>
        internal static string Describe(Vector3 local, float halfLength)
        {
            var height = local.y < 1.3f ? "low " : local.y > 2.6f ? "high " : "";
            var side = local.x < -0.2f ? "on the left side" : local.x > 0.2f ? "on the right side" : "on the centerline";
            var third = halfLength > 0f ? local.z / halfLength : 0f;
            var along = third > 0.33f ? ", toward the front" : third < -0.33f ? ", toward the rear" : ", about the middle";
            return height + side + along;
        }

        /// <summary>The connection on <paramref name="car"/> for the hose whose plug carries <paramref name="tag"/>, or null where it has none (or none yet).</summary>
        public static PlugSocket SocketOf(TrainCar car, string tag)
        {
            if (car == null)
                return null;
            foreach (var connection in Connections)
            {
                if (connection.Car == car && connection.Socket != null && connection.Kind.Tag == tag)
                    return connection.Socket;
            }
            return null;
        }

        /// <summary>The engine whose connection <paramref name="socket"/> is, or null.</summary>
        public static TrainCar CarAt(PlugSocket socket)
        {
            if (socket == null)
                return null;
            foreach (var connection in Connections)
            {
                if (connection.Socket == socket)
                    return connection.Car;
            }
            return null;
        }

        /// <summary>Whether a house blower line is in this engine's connection, its valve open or shut.</summary>
        public static bool LineIn(SteamExhaust exhaust) =>
            exhaust != null && BlowerSockets.TryGetValue(exhaust, out var connection) && connection.Socket != null && connection.Socket.IsPluggedIn;

        internal static readonly (Vector3 At, float Down, float Out) OverSecondPump = (new Vector3(-0.810f, 2.38f, 10.32f), 17f, -0.003f);

        /// <summary>
        /// Seats <paramref name="car"/>'s blower connection again, as an upgrade that moves it came or went (the
        /// S282's second air pump); not while a hose is in it. Returns a line for the log, or null.
        /// </summary>
        internal static string Reseat(TrainCar car)
        {
            var connection = ConnectionOf(car, false);
            if (connection == null)
                return null;
            if (connection.Socket.IsPluggedIn)
                return "its blower line connection stays where it is while the shed's hose is in it";
            return Place(connection);
        }

        private static string Place(Connection connection)
        {
            var livery = connection.Car.carLivery != null ? connection.Car.carLivery.id : "";
            var water = connection.Kind == HoseKind.Water;
            var swing = 0f;
            var down = 0f;
            var spin = 0f;
            var further = 0f;
            Vector3 at;
            string how;
#if PUBLIC_RELEASE
            if (TrySeated(livery, water, out var seat))
#else
            if ((water ? DevWaterSeated : DevSeated).TryGetValue(livery, out var seat)
                || TrySeated(livery, water, out seat))
#endif
            {
                at = seat.At;
                swing = seat.Swing;
                down = seat.Down;
                spin = seat.Spin;
                further = seat.Out;
                how = "seated for the livery";
            }
            else
            {
                at = connection.Guessed;
                how = water ? "guessed low on the firebox" : "guessed under the stack";
            }
            if (!water && Sim.LocomotiveProfiles.For(livery)?.Shed.BlowerSeatOverSecondPump is Sim.ShedSeat raised
                && Upgrades.Fittings.HasS282SecondAirPump(connection.Car))
            {
                (at, down, further) = (raised.At, raised.Down, raised.Out);
                how += ", raised over the second air pump";
            }
            var side = at.x > 0f ? 1f : -1f;
            // Facing out of its side; turned down about the car's length and
            // swung toward the front about its up, the same on either side;
            // spun last about its own axis, which turns the plug about it.
            var facing = Quaternion.LookRotation(Vector3.forward, new Vector3(side, 0f, 0f));
            var turned = Quaternion.AngleAxis(-side * swing, Vector3.up) * Quaternion.AngleAxis(-side * down, Vector3.forward) * facing;
            var go = connection.Socket.transform;
            go.localRotation = turned * Quaternion.AngleAxis(spin, Vector3.up);
            var proud = connection.NativeFitting ? 0f : water ? WaterFittings.Proud : FittingProud;
            go.localPosition = at + go.localRotation * Vector3.up * (proud + further);
            if (connection.NativeFitting && connection.Socket.plugMarker != null)
                go.position += connection.Car.transform.TransformPoint(at + go.localRotation * Vector3.up * further) - connection.Socket.plugMarker.position;
            if (!water)
                BlowerFittings.Orient(connection.Fitting, connection.Car.transform);
            return $"{connection.Kind.Name} connection {(connection.NativeFitting ? "at the native spigot mouth" : "with its flange")} at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m in the car frame on its {(side > 0f ? "right" : "left")}" +
                   (further != 0f ? $" and {further * 100f:F0} cm further out" : "") +
                   $", swung {swing:F0} toward the front, turned {down:F0} down, and spun {spin:F0} degrees, {how}";
        }

        // The car's connection of the kind, or null.
        private static Connection ConnectionOf(TrainCar car, bool water) =>
            car == null ? null
            : water ? WaterSockets.TryGetValue(car, out var found) && found.Socket != null ? found : null
            : BlowerSockets.Values.FirstOrDefault(c => c.Car == car && c.Socket != null);

        /// <summary>
        /// Where <paramref name="car"/>'s connection of the kind is now: the
        /// bench's seat, the table's, or its guess with no turns; false when
        /// it has none.
        /// </summary>
        internal static bool TrySeat(TrainCar car, bool water, out (Vector3 At, float Swing, float Down, float Spin, float Out) seat)
        {
            seat = default;
            var connection = ConnectionOf(car, water);
            if (connection == null)
                return false;
            var livery = car.carLivery != null ? car.carLivery.id : "";
#if PUBLIC_RELEASE
            if (!TrySeated(livery, water, out seat))
#else
            if (!(water ? DevWaterSeated : DevSeated).TryGetValue(livery, out seat) && !TrySeated(livery, water, out seat))
#endif
                seat = (connection.Guessed, 0f, 0f, 0f, 0f);
            return true;
        }

        /// <summary>Puts <paramref name="car"/>'s connection of the kind where its seat now says (the seating bench). Returns a line for the log, or null.</summary>
        internal static string Replace(TrainCar car, bool water)
        {
            var connection = ConnectionOf(car, water);
            return connection != null ? Place(connection) : null;
        }

        /// <summary>Gives a fired engine its blower line and water connections. Returns a line for the log, or null.</summary>
        public static string Attach(TrainCar car, SimulationFlow flow)
        {
            foreach (var stale in WaterSockets.Keys.Where(k => k == null || WaterSockets[k].Socket == null).ToList())
                WaterSockets.Remove(stale);
            var blower = AttachBlower(car, flow, out var stackGuess);
            var water = AttachWater(car, flow, stackGuess);
            return blower != null && water != null ? blower + "; " + water : blower ?? water;
        }

        private static string AttachWater(TrainCar car, SimulationFlow flow, Vector3? stackGuess)
        {
            if (car == null || flow == null || !flow.OrderedSimComps.OfType<Boiler>().Any()
                || car.carLivery != null && !HasWaterConnection(car.carLivery.id))
                return null;
            Vector3 local;
            if (FireholeOpening.Backhead(car, out var plane, out var foot))
            {
                var height = foot - UnderFirehole;
                // The backhead's plane is in the firing frame: on an engine
                // fired from the front its z runs toward the car's back.
                var z = FiringFrame.Reversed(car) ? -(plane + AheadOfBackhead) : plane + AheadOfBackhead;
                local = new Vector3(-Side(car, new Vector3(0f, height, z), false), height, z);
            }
            else
            {
                var z = stackGuess.HasValue ? stackGuess.Value.z - BehindSmokebox : 0f;
                local = new Vector3(-Side(car, new Vector3(0f, FallbackFirebox, z), false), FallbackFirebox, z);
            }
            var nativePath = car.carLivery != null ? Sim.LocomotiveProfiles.For(car.carLivery.id)?.Shed.NativeWaterFittingPath : null;
            var native = nativePath != null ? car.transform.Find(nativePath) : null;
            if (native != null && native.GetComponent<MeshRenderer>() == null) native = null;
            var socket = Fitting(car, HoseKind.Water, native);
            if (socket == null)
                return "no diesel fuel cap to copy for the water connection";
            var fitting = native != null ? native : socket.transform.Find(FillingName);
            // Its cock open with the hose on, shut without.
            socket.PluggedIn += (plug, at) =>
            {
                WaterFittings.Cock(fitting, true);
                HoseGrip.Reach(plug, car);
                Said(car, socket, WaterIn(car, ShedStands.IsHot(plug)));
            };
            socket.Unplugged += (plug, at) =>
            {
                WaterFittings.Cock(fitting, false);
                HoseGrip.Let(plug);
                var billed = Sim.InjectorRig.TryGet(car, out var rig) && (rig.PlantWaterBilled >= 1f || rig.PlantFuelBilled >= 1f);
                Said(car, socket, $"{HoseKind.Water.Name} off" + (billed
                    ? $": {Readout.Mass(rig.PlantWaterBilled, "F0")} of the plant's water and {Readout.Mass(rig.PlantFuelBilled, "F0")} of its {rig.PlantFuelName} are on the loco's fees at the Career Manager"
                    : ""));
            };
            WaterFittings.Cock(fitting, socket.IsPluggedIn);
            var connection = new Connection { Car = car, Kind = HoseKind.Water, Socket = socket, Fitting = fitting, Outline = OutlineOf(socket), Guessed = local, NativeFitting = native != null };
            WaterSockets[car] = connection;
            return Place(connection);
        }

        // What plugging the water hose in says: it fills only a cold boiler;
        // a repair stand's fills it hot and steams it.
        private static string WaterIn(TrainCar car, bool repair)
        {
            var pressure = Sim.InjectorRig.TryGet(car, out var rig) && rig.BoilerPressure > Sim.InjectorRig.HoseMaxPressure;
            if (repair)
                return pressure
                    ? $"{HoseKind.Water.Name} in at the repair stand: open its Direct steam handwheel and the plant's steam ({Readout.Pressure(Sim.InjectorRig.PlantGauge)}) raises the boiler's; the water fills only a cold boiler"
                    : $"{HoseKind.Water.Name} in at the repair stand: open Hot water to wash out and fill the boiler at {Readout.Temperature(Sim.InjectorRig.HotWaterTemperature)}, only to the bottom of the glass (the steam's water fills it, a fifth of the boiler again), then Direct steam to raise it to the plant's {Readout.Pressure(Sim.InjectorRig.PlantGauge)}";
            return pressure
                ? $"{HoseKind.Water.Name} in, but the boiler has pressure: the hose fills only a cold boiler, under about {Readout.Pressure(Sim.InjectorRig.HoseMaxGauge)}"
                : $"{HoseKind.Water.Name} in: open the stand's valve and the shed's water washes the boiler out and fills it; shut it at the top of the glass";
        }

        // The blower line's, on the smokebox, from the stack's place (also
        // given out as the water connection's last resort).
        private static string AttachBlower(TrainCar car, SimulationFlow flow, out Vector3? stackGuess)
        {
            stackGuess = null;
            var exhaust = flow?.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();
            var reader = car != null ? car.GetComponentInChildren<SteamSmokeParticlePortReader>(true) : null;
            if (exhaust == null || reader == null)
                return null;
            foreach (var stale in BlowerSockets.Keys.Where(k => k == null || BlowerSockets[k].Socket == null).ToList())
                BlowerSockets.Remove(stale);

            // The stack where its smoke leaves, as the plume takes it: the
            // largest smoke system's emitter. Some engines keep their smoke
            // systems under an object at the car's origin (the FEF-3's, the
            // S484's: their guesses were at the origin, 2026-10-17).
            var smoke = reader.smokeParticlesParent != null
                ? reader.smokeParticlesParent.GetComponentsInChildren<ParticleSystem>(true).OrderByDescending(s => s.main.maxParticles).FirstOrDefault()
                : null;
            var stackAt = smoke != null ? ChimneyPlume.Emitter(smoke)
                : reader.smokeParticlesParent != null ? reader.smokeParticlesParent.transform.position : reader.transform.position;
            var stack = car.transform.InverseTransformPoint(stackAt);
            stackGuess = stack;
            if (car.carLivery != null && !HasBlowerConnection(car.carLivery.id))
                return null;
            var height = stack.y - UnderStack;
            var onRight = car.carLivery != null && Sim.LocomotiveProfiles.For(car.carLivery.id)?.Shed.BlowerRightSide == true;
            var side = Side(car, new Vector3(0f, height, stack.z), onRight);
            var local = new Vector3(onRight ? side : -side, height, stack.z);

            var socket = Fitting(car, HoseKind.BlowerLine);
            if (socket == null)
                return "no diesel fuel cap to copy for the blower line connection";
            // An oil burner's line feeds its atomizer and heater too, and
            // its own steam takes over sooner (McShane 1921: at 20 lb).
            socket.PluggedIn += (plug, at) =>
            {
                HoseGrip.Reach(plug, car);
                Said(car, socket, Sim.RealisticOilFirebox.TryGet(car, out _)
                    ? $"{HoseKind.BlowerLine.Name} in: open the stand's valve and the shed's steam (about {Readout.Pressure(HousePressure - 1f, "F0")}) works the blower, atomizer, and oil heater; take it off once the engine makes about {Readout.Pressure(1.4f)} of its own"
                    : $"{HoseKind.BlowerLine.Name} in: open the stand's valve and the shed's steam (about {Readout.Pressure(HousePressure - 1f, "F0")}) works the blower; take it off once the engine makes about {Readout.Pressure(3.5f)} of its own");
            };
            socket.Unplugged += (plug, at) =>
            {
                HoseGrip.Let(plug);
                Said(car, socket, $"{HoseKind.BlowerLine.Name} off");
            };
            var connection = new Connection { Car = car, Kind = HoseKind.BlowerLine, Socket = socket, Fitting = socket.transform.Find(FittingName), Outline = OutlineOf(socket), Guessed = local };
            BlowerSockets[exhaust] = connection;
            return Place(connection) + " (prototype)";
        }

        // A copy of a diesel's fuel cap and its socket on the engine, retagged
        // for the hose of kind, drawn as its fitting: the Barco fitting on the
        // smokebox for the blower line, the filling connection for water.
        private static PlugSocket Fitting(TrainCar car, HoseKind kind, Transform native = null)
        {
            Transform cap = null;
            foreach (var id in CapLiveries)
            {
                if (DV.Globals.G.Types.TryGetLivery(id, out var livery) && livery.prefab != null)
                    cap = livery.prefab.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == CapName && t.GetComponent<PlugSocket>() != null);
                if (cap != null)
                    break;
            }
            if (cap == null)
                return null;
            var holder = new GameObject("RealisticFiring fitting (being built)");
            holder.SetActive(false);
            var copy = Object.Instantiate(cap.gameObject, holder.transform, false);
            CopiedMaterials.Own(copy);
            copy.name = $"RealisticFiring {kind.Name} connection";
            var socket = copy.GetComponent<PlugSocket>();
            socket.connectionTag = kind.Tag;
            socket.socketTag = "loco";
            // Sized as its hose's plug is: its cap, not its transform.
            var scale = kind.Fittings;
            foreach (Transform part in copy.transform)
            {
                part.localPosition *= scale;
                part.localScale *= scale;
            }
            foreach (var sphere in copy.GetComponents<SphereCollider>())
            {
                sphere.radius *= scale;
                sphere.center *= scale;
            }
            // Drawn as the Barco fitting, not the diesel's cap.
            var layer = copy.GetComponentsInChildren<Renderer>(true).Select(r => r.gameObject.layer).DefaultIfEmpty(copy.layer).First();
            foreach (var renderer in copy.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            var fitting = native != null ? native : kind == HoseKind.Water ? WaterFittings.Filling(copy.transform, layer, kind.Scale) : BlowerFittings.Barco(copy.transform, layer);
            if (native == null) fitting.name = kind == HoseKind.Water ? FillingName : FittingName;
            BlowerFittings.Outline(copy.transform, fitting);
            copy.transform.SetParent(car.transform, false);
            Object.Destroy(holder);
            return socket;
        }

        // How far out the engine's side is at a point in its frame, its left
        // or its right, found from its own colliders, in m.
        private static float Side(TrainCar car, Vector3 local, bool right)
        {
            var sign = right ? 1f : -1f;
            var from = car.transform.TransformPoint(new Vector3(sign * SideSearch, local.y, local.z));
            var toward = -sign * car.transform.right;
            var best = float.MaxValue;
            foreach (var hit in Physics.RaycastAll(from, toward, SideSearch, ~0, QueryTriggerInteraction.Ignore))
            {
                if (TrainCar.Resolve(hit.collider.gameObject) == car && hit.distance < best)
                    best = hit.distance;
            }
            return best < float.MaxValue ? SideSearch - best : FallbackSide;
        }

        // Said to a player on the engine or near its connection: a hose is
        // put in from the ground.
        private const float SaidWithin = 15f;

        private static void Said(TrainCar car, PlugSocket socket, string text)
        {
            // Not as the game unloads its cars, which unplugs their hoses
            // (and logs an error for an ID read then).
            if (car == null || car.logicCar == null)
                return;
            Main.Mod.Logger.Log($"{car?.ID}: {text}");
            var near = PlayerManager.PlayerTransform != null && socket != null
                       && Vector3.Distance(PlayerManager.PlayerTransform.position, socket.transform.position) < SaidWithin;
            if (PlayerManager.Car == car || near)
                FireController.Announce(char.ToUpper(text[0]) + text.Substring(1));
        }
    }
}
