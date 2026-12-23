using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Shed;
using RealisticFiring.Sim;
using UnityEngine;

#if !PUBLIC_RELEASE
namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The seating bench, a development tool, not for players: a window to
    /// seat a new engine's added cab parts and shed connections in game, as
    /// the placement sliders did until they left the menu (1.8.0, the
    /// firehole's in 1.11, the shed connections' in 1.13). Shown and hidden by
    /// <see cref="Settings.DevSeatingKey"/>, unbound unless set in Settings.xml
    /// and never in the menu; Alt frees the mouse. It seats the parts on the
    /// steam engine the player is on, or the nearest: each starts from the
    /// part's seat for that livery (its table's, or its default), moves live
    /// as its sliders do, and "Write to the log" puts each seat in the mod's
    /// log in its table's form, to be pasted into the table. Nothing it sets
    /// is saved; closed and never used, every part is placed as it always is.
    /// </summary>
    internal static class SeatingBench
    {
        private const int WindowId = 0x5246_5342; // "RFSB"
        private const float Width = 600f;
        private const float LabelWidth = 230f;
        private const float ValueWidth = 70f;

        // A part moved is rebuilt at most this often while its slider moves, s.
        private const float RebuildEvery = 0.15f;

        // With the player on no steam engine, the nearest within this, m.
        private const float NearestWithin = 40f;

        public static bool Open { get; private set; }

        public static void Toggle()
        {
            Open = !Open;
            if (Open)
                Retarget();
        }

        private static TrainCar target;
        private static string livery;
        private static Vector2? position;
        private static Vector2 scroll;
        private static float height = 640f;
        private static float rebuiltAt;
        private static bool previewFirehole;
        private static string exportStatus;

        /// <summary>A part the bench seats: its sliders and how its seat is read, set, and written.</summary>
        private sealed class Part
        {
            public string Title;
            public string Table;
            public string Unknown = "not built yet";
            public string[] Labels;
            public float[] Spans;
            public float[] Least;
            public float[] Values;
            public float[] Starts;
            public bool Loaded;
            public bool Dirty;
            public Func<TrainCar, bool> Present;
            public Func<Part, TrainCar, string, bool> Read;
            public Action<string, float[]> Apply;
            public Action<string> Clear;
            public Action<TrainCar> Rebuild;
            public Func<string, float[], string> Line;
        }

        private static Transform Interior(TrainCar car) => car != null && car.loadedInterior != null ? car.loadedInterior.transform : null;

        private static bool InCab(TrainCar car, string root) => Interior(car) is Transform interior && interior.Find(root) != null;

        // The manifold carries the stoker's lever and the feed pump's valve
        // and gauge: one rebuild for all three.
        private static readonly Action<TrainCar> RebuildManifold = car => StokerCab.RebuildLoaded();

        // A hand-fired cab's feed pump valve and gauge stand on the backhead alone.
        private static bool OnBackhead(TrainCar car) => InCab(car, FeedPumpCab.BackheadRoot);

        private const string FireholeTable = "LocomotiveProfiles (Firehole)";

        private static readonly Part[] Parts =
        {
            new Part
            {
                Title = "QJ overhead auxiliary valves",
                Table = "QjStokerCab.Seats",
                Labels = new[] { "Across, m (interior frame, + right)", "Up, m", "Along, m (+ forward)", "Tilt, °", "Turn, °", "Twist, °" },
                Spans = new[] { 1f, 1f, 1f, 90f, 90f, 90f },
                Present = car => LocomotiveProfiles.For(car)?.Cab.StokerModel?.UsesQjBank == true && InCab(car, StokerCab.RootName),
                Read = (part, car, id) =>
                {
                    var seat = QjStokerCab.SeatFor(id);
                    part.Values = new[] { seat.At.x, seat.At.y, seat.At.z, seat.Turns.x, seat.Turns.y, seat.Turns.z };
                    return true;
                },
                Apply = (id, v) => QjStokerCab.DevSeats[id] = new QjStokerCab.Seat(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5])),
                Clear = id => QjStokerCab.DevSeats.Remove(id),
                Rebuild = RebuildManifold,
                Line = (id, v) => $"[\"{id}\"] = new Seat(new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}), new Vector3({Deg(v[3])}, {Deg(v[4])}, {Deg(v[5])})),",
            },
            new Part
            {
                Title = "QJ stoker engine steam valve (beside the jet bank)",
                Table = "LocomotiveProfiles (Cab.QjStokerSeat)",
                Labels = new[] { "Across, m (from instruments)", "Up, m", "Out, m (+ into the backhead)" },
                Spans = new[] { 0.5f, 0.5f, 0.2f },
                Present = car => LocomotiveProfiles.For(car)?.Cab.StokerModel?.UsesQjBank == true && InCab(car, StokerCab.RootName),
                Read = (part, car, id) =>
                {
                    var at = QjStokerCab.StokerSeatFor(id);
                    part.Values = new[] { at.x, at.y, at.z };
                    return true;
                },
                Apply = (id, v) => QjStokerCab.DevStokerSeats[id] = new Vector3(v[0], v[1], v[2]),
                Clear = id => QjStokerCab.DevStokerSeats.Remove(id),
                Rebuild = RebuildManifold,
                Line = (id, v) => $"QjStokerSeat = new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}),",
            },
            new Part
            {
                Title = "Stoker manifold (from the fireman's stoker valve's mount)",
                Table = "LocomotiveProfiles (Cab.StokerManifold)",
                Labels = new[] { "Across, cm (+ toward the cab's middle)", "Up, cm", "Out, cm (+ into the panel)", "Turn, °", "Tilt, °" },
                Spans = new[] { 100f, 100f, 40f, 90f, 90f },
                Present = car => InCab(car, StokerCab.RootName),
                Read = (part, car, id) =>
                {
                    var p = StokerCab.PlacementFor(id);
                    part.Values = new[] { p.OffsetCm.x, p.OffsetCm.y, p.OffsetCm.z, p.Turn, p.Tilt };
                    return true;
                },
                Apply = (id, v) => StokerCab.DevPlacements[id] = new StokerCab.Placement(new Vector3(v[0], v[1], v[2]), v[3], v[4]),
                Clear = id => StokerCab.DevPlacements.Remove(id),
                Rebuild = RebuildManifold,
                Line = (id, v) => $"StokerManifold = new StokerCab.Placement(new Vector3({Cm(v[0])}, {Cm(v[1])}, {Cm(v[2])}), {Deg(v[3])}, {Deg(v[4])}),",
            },
            new Part
            {
                Title = "Stoker operating lever (Hudson wall pivot or floor lever offset)",
                Table = "LocomotiveProfiles (Cab.StokerLeverMove)",
                Labels = new[] { "Across, m (+ right)", "Up, m (pivot height or floor search)", "Along, m (+ forward)" },
                Spans = new[] { 1f, 0.5f, 1f },
                Present = car => InCab(car, StokerCab.RootName),
                Read = (part, car, id) =>
                {
                    var m = StokerCab.LeverMoveFor(id);
                    part.Values = new[] { m.x, m.y, m.z };
                    return true;
                },
                Apply = (id, v) => StokerCab.DevLeverMoves[id] = new Vector3(v[0], v[1], v[2]),
                Clear = id => StokerCab.DevLeverMoves.Remove(id),
                Rebuild = RebuildManifold,
                Line = (id, v) => $"StokerLeverMove = new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}),",
            },
            new Part
            {
                Title = "Feed pump valve and gauge beside the manifold (or on a hand-fired cab's backhead)",
                Table = "LocomotiveProfiles (Cab.FeedPumpSpot)",
                Present = car => InjectorRig.TryGet(car, out var rig) && rig.Pump != null && (InCab(car, StokerCab.RootName) || OnBackhead(car)),
                Read = (part, car, id) =>
                {
                    var spot = OnBackhead(car) ? FeedPumpCab.BackheadSpotFor(id) : FeedPumpCab.SpotFor(id);
                    if (spot.ValveInCar is Vector3 inCar)
                    {
                        part.Labels = new[] { "Valve across, m (car frame, + right)", "Valve up, m (car frame)", "Valve along, m (car frame, + forward)",
                            "Gauge from the valve across, m (its frame)", "Gauge from the valve up, m" };
                        part.Spans = new[] { 0.5f, 0.5f, 0.5f, 0.3f, 0.3f };
                        part.Values = new[] { inCar.x, inCar.y, inCar.z, spot.Gauge.x, spot.Gauge.y };
                    }
                    else
                    {
                        part.Labels = new[] { "Valve across, m (manifold frame, + toward the cab's middle)", "Valve up, m",
                            "Gauge across, m", "Gauge up, m" };
                        part.Spans = new[] { 0.5f, 0.5f, 0.5f, 0.5f };
                        part.Values = new[] { spot.Valve.x, spot.Valve.y, spot.Gauge.x, spot.Gauge.y };
                    }
                    return true;
                },
                Apply = (id, v) => FeedPumpCab.DevSpots[id] = v.Length == 5
                    ? new FeedPumpCab.Spot(Vector2.zero, new Vector2(v[3], v[4]), new Vector3(v[0], v[1], v[2]))
                    : new FeedPumpCab.Spot(new Vector2(v[0], v[1]), new Vector2(v[2], v[3])),
                Clear = id => FeedPumpCab.DevSpots.Remove(id),
                Rebuild = car =>
                {
                    StokerCab.RebuildLoaded();
                    FeedPumpCab.RebuildOnBackhead();
                },
                Line = (id, v) => v.Length == 5
                    ? $"FeedPumpSpot = new FeedPumpCab.Spot(Vector2.zero, new Vector2({M(v[3])}, {M(v[4])}), new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])})),"
                    : $"FeedPumpSpot = new FeedPumpCab.Spot(new Vector2({M(v[0])}, {M(v[1])}), new Vector2({M(v[2])}, {M(v[3])})),",
            },
            new Part
            {
                Title = "Feed pump gauge on the cab wall (an oil burner's, from its handwheel)",
                Table = "LocomotiveProfiles (Cab.FeedPumpLeverGaugeSeat)",
                Labels = new[] { "Along the wall, m (+ toward the front)", "Up, m", "Out from the wall, m (+ into the cab)" },
                Spans = new[] { 0.6f, 0.6f, 0.2f },
                Present = car => InCab(car, FeedPumpCab.LeverGaugeRoot),
                Read = (part, car, id) =>
                {
                    var seat = FeedPumpCab.LeverGaugeSeatFor(id);
                    part.Values = new[] { seat.x, seat.y, seat.z };
                    return true;
                },
                Apply = (id, v) => FeedPumpCab.DevLeverGaugeSeats[id] = new Vector3(v[0], v[1], v[2]),
                Clear = id => FeedPumpCab.DevLeverGaugeSeats.Remove(id),
                Rebuild = car => FeedPumpCab.RebuildLeverGauges(),
                Line = (id, v) => $"FeedPumpLeverGaugeSeat = new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}),",
            },
            new Part
            {
                Title = "Injector steam lever on the backhead (from the stock handle; on a manifold's side, the first slider runs along it)",
                Table = "LocomotiveProfiles (Cab.InjectorSteamSeat)",
                Labels = new[] { "Toward the cab's middle, m", "Up, m", "Out from the backhead, m", "Turn, ° (about the backhead's up)",
                    "Tilt, ° (about across)", "Twist, ° (about its face)" },
                Spans = new[] { 0.5f, 0.5f, 0.2f, 180f, 90f, 90f },
                Present = car => InCab(car, InjectorSteamCab.RootName)
                                 && LocomotiveProfiles.For(car.carLivery.id)?.Cab.InjectorSteamMount == null
                                 && InjectorRig.TryGet(car, out var rig) && rig.Circuits.Any(c => c.Added != null && !c.OwnLeverIsSteam),
                Read = (part, car, id) =>
                {
                    var seat = InjectorSteamCab.SeatFor(id);
                    part.Values = new[] { seat.Move.x, seat.Move.y, seat.Move.z, seat.Turns.x, seat.Turns.y, seat.Turns.z };
                    return true;
                },
                Apply = (id, v) => InjectorSteamCab.DevSeats[id] = (new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5])),
                Clear = id => InjectorSteamCab.DevSeats.Remove(id),
                Rebuild = car => InjectorSteamCab.RebuildLoaded(),
                Line = (id, v) => $"InjectorSteamSeat = (new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}), new Vector3({Deg(v[3])}, {Deg(v[4])}, {Deg(v[5])})),",
            },
            new Part
            {
                Title = "Ashpan lever's pull (car frame)",
                Table = "LocomotiveProfiles (Cab.AshpanPull)",
                Unknown = "not built yet: load the engine's outside (walk near it) once",
                Labels = new[] { "Across, m (+ right)", "Up, m", "Along, m (+ forward)" },
                Spans = new[] { 0.6f, 0.6f, 1.5f },
                Present = car => car != null && car.GetComponent<AshpanLever>() != null,
                Read = (part, car, id) =>
                {
                    if (!AshpanLever.TrySeat(id, out var pull))
                        return false;
                    part.Values = new[] { pull.x, pull.y, pull.z };
                    return true;
                },
                Apply = (id, v) => AshpanLever.DevPlacements[id] = new Vector3(v[0], v[1], v[2]),
                Clear = id => AshpanLever.DevPlacements.Remove(id),
                Rebuild = car => AshpanLever.RebuildLoaded(),
                Line = (id, v) => $"AshpanPull = new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}),",
            },
            new Part
            {
                Title = "Booster's latch, idling valve, and gauge (car frame; facing the wall on its side)",
                Table = "LocomotiveProfiles (Cab.BoosterCarSeat)",
                Labels = new[] { "Across, m (+ right; + toward the right wall)", "Up, m", "Along, m (+ forward)" },
                Spans = new[] { 0.3f, 0.6f, 0.6f },
                Present = car => InCab(car, BoosterCab.Root),
                Read = (part, car, id) =>
                {
                    // Pinned, or as built by the reverser, so the bench starts where it stands.
                    var at = BoosterCab.CarSeatFor(id)
                        ?? car.transform.InverseTransformPoint(Interior(car).Find(BoosterCab.Root).position);
                    part.Values = new[] { at.x, at.y, at.z };
                    return true;
                },
                Apply = (id, v) => BoosterCab.DevCarSeats[id] = new Vector3(v[0], v[1], v[2]),
                Clear = id => BoosterCab.DevCarSeats.Remove(id),
                Rebuild = car => BoosterCab.RebuildLoaded(),
                Line = (id, v) => $"BoosterCarSeat = new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}),",
            },
            new Part
            {
                Title = "Over-fire jets' valve (its wheel's place in the car's frame)",
                Table = "LocomotiveProfiles (Cab.JetsValveSeat)",
                Labels = new[] { "Across, m (+ right)", "Up, m", "Along, m (+ forward, into the backhead)", "Tilt, ° (about across)", "Turn, ° (about up)", "Twist, ° (about along)",
                                 "JETS plate across, m (the wheel's x)", "Plate up, m (its y)", "Plate out, m (its z)", "Plate spin, ° (in its face)", "Plate turn, ° (about up)" },
                Spans = new[] { 0.6f, 0.6f, 0.6f, 90f, 90f, 90f, 0.4f, 0.4f, 0.1f, 180f, 180f },
                Present = car => InCab(car, JetsCab.RootName),
                Read = (part, car, id) =>
                {
                    var seat = JetsCab.SeatInCar(car, id);
                    part.Values = new[] { seat.Move.x, seat.Move.y, seat.Move.z, seat.Turns.x, seat.Turns.y, seat.Turns.z,
                                          seat.PlateMove.x, seat.PlateMove.y, seat.PlateMove.z, seat.PlateSpin, seat.PlateTurn };
                    return true;
                },
                Apply = (id, v) => JetsCab.DevSeats[id] = new CabValve.Seat(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]), new Vector3(v[6], v[7], v[8]), v[9], v[10], JetsCab.SeatFor(id).PlateSquare, inCar: true),
                Clear = id => JetsCab.DevSeats.Remove(id),
                Rebuild = car => JetsCab.RebuildLoaded(),
                Line = (id, v) => $"JetsValveSeat = new CabValve.Seat(new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}), new Vector3({Deg(v[3])}, {Deg(v[4])}, {Deg(v[5])}), new Vector3({M(v[6])}, {M(v[7])}, {M(v[8])}), {Deg(v[9])}, {Deg(v[10])}, plateSquare: {(JetsCab.SeatFor(id).PlateSquare ? "true" : "false")}, inCar: true),",
            },
            new Part
            {
                Title = "Drifting valve (its wheel's place in the car's frame)",
                Table = "LocomotiveProfiles (Cab.DriftingValveSeat)",
                Labels = new[] { "Across, m (+ right)", "Up, m", "Along, m (+ forward, into the backhead)", "Tilt, ° (about across)", "Turn, ° (about up)", "Twist, ° (about along)",
                                 "DRIFTING plate across, m (the wheel's x)", "Plate up, m (its y)", "Plate out, m (its z)", "Plate spin, ° (in its face)", "Plate turn, ° (about up)" },
                Spans = new[] { 1.5f, 1f, 1.5f, 180f, 180f, 180f, 0.4f, 0.4f, 0.1f, 180f, 180f },
                Present = car => InCab(car, DriftingValveCab.RootName),
                Read = (part, car, id) =>
                {
                    var seat = DriftingValveCab.Valve.SeatInCar(car, id);
                    part.Values = new[] { seat.Move.x, seat.Move.y, seat.Move.z, seat.Turns.x, seat.Turns.y, seat.Turns.z,
                                          seat.PlateMove.x, seat.PlateMove.y, seat.PlateMove.z, seat.PlateSpin, seat.PlateTurn };
                    return true;
                },
                Apply = (id, v) => DriftingValveCab.Valve.DevSeats[id] = new CabValve.Seat(new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]), new Vector3(v[6], v[7], v[8]), v[9], v[10], DriftingValveCab.Valve.SeatFor(id).PlateSquare, inCar: true),
                Clear = id => DriftingValveCab.Valve.DevSeats.Remove(id),
                Rebuild = car => DriftingValveCab.Valve.RebuildLoaded(),
                Line = (id, v) => $"DriftingValveSeat = new CabValve.Seat(new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}), new Vector3({Deg(v[3])}, {Deg(v[4])}, {Deg(v[5])}), new Vector3({M(v[6])}, {M(v[7])}, {M(v[8])}), {Deg(v[9])}, {Deg(v[10])}, plateSquare: {(DriftingValveCab.Valve.SeatFor(id).PlateSquare ? "true" : "false")}, inCar: true),",
            },
            new Part
            {
                Title = "Drop grate lever (from the fire-dump lever, car frame)",
                Table = "LocomotiveProfiles (Cab.DropGrateOffset)",
                Labels = new[] { "Across, m (+ right)", "Up, m (where the floor is looked for)", "Along, m (+ forward)" },
                Spans = new[] { 1f, 0.5f, 1f },
                Present = car => InCab(car, DropGrateCab.RootName),
                Read = (part, car, id) =>
                {
                    var seat = DropGrateCab.SeatFor(id);
                    part.Values = new[] { seat.x, seat.y, seat.z };
                    return true;
                },
                Apply = (id, v) => DropGrateCab.DevPlacements[id] = new Vector3(v[0], v[1], v[2]),
                Clear = id => DropGrateCab.DevPlacements.Remove(id),
                Rebuild = car => DropGrateCab.RebuildLoaded(),
                Line = (id, v) => $"DropGrateOffset = new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}),",
            },
            new Part
            {
                Title = "Firehole opening (keypad, stoker chunks and jets)",
                Table = FireholeTable,
                Unknown = "not known yet: aim the shovel at the open door once (keypad on)",
                Labels = new[] { "Middle across, m (+ right)", "Foot, m", "Width, m", "Height, m", "Its plane along, m (+ forward, deeper)" },
                Spans = new[] { 0.5f, 0.5f, 0.4f, 0.4f, 0.8f },
                Least = new[] { float.MinValue, float.MinValue, 0.05f, 0.05f, float.MinValue },
                Present = car => FireboxRegistry.TryGet(car, out _),
                Read = (part, car, id) =>
                {
                    if (!FireholeOpening.SeedForBench(car) || !FireholeOpening.TryHole(id, out var hole))
                        return false;
                    part.Values = new[] { hole.Middle, hole.Foot, hole.Width, hole.Height, hole.Plane };
                    return true;
                },
                Apply = (id, v) => FireholeOpening.DevHoles[id] = (v[0], v[1], v[2], v[3], v[4]),
                Clear = id => FireholeOpening.DevHoles.Remove(id),
                Rebuild = car => StokerSpray.Recalibrate(car),
                Line = (id, v) => $"Firehole = new FireholeSeat({Firehole(v[0])}, {Firehole(v[1])}, {Firehole(v[2])}, {Firehole(v[3])}, {Firehole(v[4])}),",
            },
            ShedPart(false),
            ShedPart(true),
        };

        private static Part ShedPart(bool water) => new Part
        {
            Title = water ? "Shed water hose connection (car frame)" : "Shed blower line connection (its flange, car frame)",
            Table = water ? "LocomotiveProfiles (Shed.WaterSeat)" : "LocomotiveProfiles (Shed.BlowerSeat)",
            Labels = new[] { "Across, m (− left, + right: its side)", "Up, m", "Along, m (+ forward)", "Swung toward the front, °",
                "Turned down, °", "Spun about its axis, °", "Further out along its axis, m" },
            Spans = new[] { 1.5f, 1f, 2f, 90f, 90f, 180f, 0.2f },
            Present = car => ShedConnections.TrySeat(car, water, out _),
            Read = (part, car, id) =>
            {
                if (!ShedConnections.TrySeat(car, water, out var seat))
                    return false;
                part.Values = new[] { seat.At.x, seat.At.y, seat.At.z, seat.Swing, seat.Down, seat.Spin, seat.Out };
                return true;
            },
            Apply = (id, v) => (water ? ShedConnections.DevWaterSeated : ShedConnections.DevSeated)[id] = (new Vector3(v[0], v[1], v[2]), v[3], v[4], v[5], v[6]),
            Clear = id => (water ? ShedConnections.DevWaterSeated : ShedConnections.DevSeated).Remove(id),
            Rebuild = car =>
            {
                var line = ShedConnections.Replace(car, water);
                if (line != null)
                    Main.Mod.Logger.Log($"{car.LogName()}: {line}");
            },
            Line = (id, v) => water
                ? $"WaterSeat = new ShedSeat(new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}), {Deg(v[3])}, {Deg(v[4])}, {Deg(v[5])}, {M(v[6])}),"
                : $"BlowerSeat = new ShedSeat(new Vector3({M(v[0])}, {M(v[1])}, {M(v[2])}), {Deg(v[3])}, {Deg(v[4])}, {Deg(v[5])}, {M(v[6])}),",
        };

        /// <summary>Seats the engine the player is on, or else the nearest steam engine.</summary>
        private static void Retarget()
        {
            var on = PlayerManager.Car;
            if (on != null && InjectorRig.TryGet(on, out _))
            {
                Target(on);
                return;
            }
            var player = PlayerManager.PlayerTransform != null ? PlayerManager.PlayerTransform.position : (Vector3?)null;
            TrainCar nearest = null;
            var best = NearestWithin;
            if (player.HasValue)
            {
                foreach (var rig in InjectorRig.All)
                {
                    if (rig.Car == null)
                        continue;
                    var distance = Vector3.Distance(rig.Car.transform.position, player.Value);
                    if (distance < best)
                    {
                        best = distance;
                        nearest = rig.Car;
                    }
                }
            }
            Target(nearest);
        }

        private static void Target(TrainCar car)
        {
            target = car;
            var id = car != null && car.carLivery != null ? car.carLivery.id : null;
            if (id == livery)
                return;
            livery = id;
            exportStatus = null;
            foreach (var part in Parts)
            {
                part.Loaded = false;
                part.Dirty = false;
            }
        }

        /// <summary>Draws the window when open; Alt frees the mouse to use it.</summary>
        public static void Draw()
        {
            if (!Open)
                return;
            // Boarding another steam engine seats that one.
            var on = PlayerManager.Car;
            if (on != null && on != target && InjectorRig.TryGet(on, out _))
                Target(on);
            if (target == null && livery != null)
                Target(null);
            RebuildMoved();
            if (previewFirehole && target != null && FireholeOpening.SeedForBench(target) && FireholeOpening.TryHole(livery, out var hole))
            {
                var bounds = new Bounds(new Vector3(hole.Middle, hole.Foot + hole.Height / 2f, hole.Plane), new Vector3(hole.Width, hole.Height, 0f));
                var keypad = new KeypadLayout(LocomotiveProfiles.For(target), Main.Settings.Aim);
                AimKeypad.Draw(keypad.Sample(0.5f, 0.5f, DoorAimKind.Shovel, Time.time, FiringFrame.Of(target), bounds));
            }

            var k = OverlayStyle.Scale;
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1f));
            var screen = new Vector2(Screen.width / k, Screen.height / k);
            height = Mathf.Min(900f, screen.y - 40f);
            var at = position ?? new Vector2(24f, 60f);
            var rect = GUI.Window(WindowId, new Rect(at, new Vector2(Width, height)), DrawWindow, "Seating bench (development; Alt frees the mouse)");
            position = new Vector2(Mathf.Clamp(rect.x, 0f, Mathf.Max(0f, screen.x - Width)), Mathf.Clamp(rect.y, 0f, Mathf.Max(0f, screen.y - height)));
            GUI.matrix = matrix;
        }

        // Rebuilds the parts whose sliders moved, at most every RebuildEvery.
        private static void RebuildMoved()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint || Time.unscaledTime < rebuiltAt + RebuildEvery)
                return;
            var rebuilt = new HashSet<Action<TrainCar>>();
            foreach (var part in Parts.Where(p => p.Dirty))
            {
                part.Dirty = false;
                if (target != null && rebuilt.Add(part.Rebuild))
                    part.Rebuild(target);
                rebuiltAt = Time.unscaledTime;
            }
        }

        private static void DrawWindow(int id)
        {
            scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(height - 30f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(target != null ? $"Seating {target.LogName()} ('{livery}')" : "No steam engine here: board one or stand by it", GUILayout.Width(Width - 360f));
            if (GUILayout.Button("Nearest"))
                Retarget();
            if (GUILayout.Button("Write to the log"))
                WriteToLog();
            if (GUILayout.Button("Export maker-fit JSON"))
                ExportMakerFitJson();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(exportStatus))
                GUILayout.Label(exportStatus);
            GUILayout.Label("Each part starts from its seat for this livery (its table's, or its default) and moves live; nothing here is saved.");
            if (target != null && livery != null)
            {
                foreach (var part in Parts)
                {
                    GUILayout.Space(8f);
                    DrawPart(part);
                }
            }
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0f, 0f, Width, 20f));
        }

        private static void DrawPart(Part part)
        {
            Header(part.Title);
            if (part.Table == FireholeTable)
                previewFirehole = GUILayout.Toggle(previewFirehole, "Show placement keypad (no shovel needed)");
            if (!part.Present(target))
            {
                GUILayout.Label("Not on this engine, or its cab or outside not loaded.");
                return;
            }
            if (!part.Loaded)
            {
                if (!part.Read(part, target, livery))
                {
                    GUILayout.Label(part.Unknown);
                    return;
                }
                part.Starts = (float[])part.Values.Clone();
                part.Loaded = true;
            }
            for (var i = 0; i < part.Values.Length; i++)
            {
                var least = part.Least != null ? part.Least[i] : float.MinValue;
                var before = part.Values[i];
                var value = Slider(part.Labels[i], before, Mathf.Max(least, part.Starts[i] - part.Spans[i]), part.Starts[i] + part.Spans[i]);
                if (!Mathf.Approximately(value, before))
                {
                    part.Values[i] = value;
                    part.Apply(livery, part.Values);
                    part.Dirty = true;
                }
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{part.Table}: {part.Line(livery, part.Values)}");
            if (GUILayout.Button("Start over", GUILayout.Width(90f)))
            {
                part.Clear(livery);
                part.Rebuild(target);
                part.Loaded = false;
            }
            GUILayout.EndHorizontal();
        }

        /// <summary>Puts each part's seat on this engine in the log, in its table's form, to paste in.</summary>
        private static void WriteToLog()
        {
            if (target == null || livery == null)
            {
                Main.Mod.Logger.Log("Seating bench: no steam engine to seat");
                return;
            }
            Main.Mod.Logger.Log($"Seating bench on {target.LogName()} ('{livery}'), each line its table's entry:");
            foreach (var part in Parts)
            {
                if (!part.Present(target))
                    continue;
                if (!part.Loaded && !part.Read(part, target, livery))
                    continue;
                Main.Mod.Logger.Log($"Seating bench, {part.Table}: {part.Line(livery, part.Values)}");
            }
        }

        /// <summary>
        /// Builds and logs a ready-to-paste realistic-firing.json snippet
        /// containing every seated cab part, firehole, and shed connection for
        /// the active locomotive, and writes a copy under SeatingExports/.
        /// </summary>
        private static void ExportMakerFitJson()
        {
            if (target == null || livery == null)
            {
                exportStatus = "No steam engine selected to export.";
                Main.Mod.Logger.Log("Seating bench: no steam engine to export maker-fit JSON");
                return;
            }
            var seated = new Dictionary<string, float[]>(StringComparer.Ordinal);
            foreach (var part in Parts)
            {
                if (!part.Present(target))
                    continue;
                if (!part.Loaded && !part.Read(part, target, livery))
                    continue;
                seated[part.Table] = part.Values;
            }

            var json = BuildExportJson(
                livery,
                OilBurnerFit.IsOilBurner(target),
                seated,
                JetsCab.SeatFor(livery).PlateSquare,
                DriftingValveCab.Valve.SeatFor(livery).PlateSquare);

            Main.Mod.Logger.Log($"Seating bench maker-fit JSON for {target.LogName()} ('{livery}'):\n{json}");
            try
            {
                GUIUtility.systemCopyBuffer = json;
            }
            catch
            {
                // Clipboard may be unavailable in headless sessions.
            }

            var written = TryWriteExportFile(livery, json);
            exportStatus = written != null
                ? $"Exported maker-fit JSON to log, clipboard, and {written}"
                : "Exported maker-fit JSON to log and clipboard.";
        }

        /// <summary>
        /// Formats seated part values (keyed by <see cref="Part.Table"/>) into a
        /// valid schemaVersion 1 realistic-firing.json snippet.
        /// </summary>
        internal static string BuildExportJson(
            string liveryId,
            bool oil,
            IDictionary<string, float[]> seatedParts,
            bool jetsPlateSquare = false,
            bool driftingPlateSquare = false)
        {
            var cab = new MakerFitCab();
            if (seatedParts != null)
            {
                if (seatedParts.TryGetValue("FireholeOpening.Holes", out var hole) && hole != null && hole.Length >= 5)
                {
                    cab.Firehole = new MakerFitFirehole
                    {
                        MiddleM = hole[0],
                        FootM = hole[1],
                        WidthM = hole[2],
                        HeightM = hole[3],
                        PlaneM = hole[4],
                    };
                }
                if (seatedParts.TryGetValue("InjectorSteamCab.Seats", out var inj) && inj != null && inj.Length >= 6)
                {
                    cab.InjectorSteam = new MakerFitInjectorSteamSeat
                    {
                        Position = new MakerFitVec3(inj[0], inj[1], inj[2]),
                        Rotation = new MakerFitVec3(inj[3], inj[4], inj[5]),
                    };
                }
                if (seatedParts.TryGetValue("DropGrateCab.Placements", out var drop) && drop != null && drop.Length >= 3)
                {
                    cab.DropGrate = new MakerFitTransformSeat
                    {
                        Position = new MakerFitVec3(drop[0], drop[1], drop[2]),
                    };
                }
                if (seatedParts.TryGetValue("AshpanLever.Placements", out var ash) && ash != null && ash.Length >= 3)
                {
                    cab.Ashpan = new MakerFitAshpanSeat
                    {
                        Position = new MakerFitVec3(ash[0], ash[1], ash[2]),
                    };
                }
                if (seatedParts.TryGetValue("StokerCab.Placements", out var man) && man != null && man.Length >= 5)
                {
                    cab.StokerManifold = new MakerFitStokerManifoldSeat
                    {
                        OffsetCm = new MakerFitVec3(man[0], man[1], man[2]),
                        TurnDeg = man[3],
                        TiltDeg = man[4],
                    };
                }
                if (seatedParts.TryGetValue("StokerCab.LeverMoves", out var stokerLever) && stokerLever != null && stokerLever.Length >= 3)
                {
                    cab.StokerLever = new MakerFitTransformSeat
                    {
                        Position = new MakerFitVec3(stokerLever[0], stokerLever[1], stokerLever[2]),
                    };
                }
                if (seatedParts.TryGetValue("FeedPumpCab.Spots", out var pump) && pump != null && (pump.Length == 4 || pump.Length == 5))
                {
                    cab.FeedPump = pump.Length == 5
                        ? new MakerFitFeedPumpSeat
                        {
                            ValveInCar = new MakerFitVec3(pump[0], pump[1], pump[2]),
                            GaugeOffset = new MakerFitVec2(pump[3], pump[4]),
                        }
                        : new MakerFitFeedPumpSeat
                        {
                            ValveOffset = new MakerFitVec2(pump[0], pump[1]),
                            GaugeOffset = new MakerFitVec2(pump[2], pump[3]),
                        };
                }
                if (seatedParts.TryGetValue("FeedPumpCab.LeverGaugeSeats", out var wallGauge) && wallGauge != null && wallGauge.Length >= 3)
                {
                    cab.FeedPump = cab.FeedPump ?? new MakerFitFeedPumpSeat();
                    cab.FeedPump.WallGauge = new MakerFitVec3(wallGauge[0], wallGauge[1], wallGauge[2]);
                }
                if (seatedParts.TryGetValue("BoosterCab.CarSeats", out var booster) && booster != null && booster.Length >= 3)
                {
                    cab.Booster = new MakerFitBoosterSeat
                    {
                        Position = new MakerFitVec3(booster[0], booster[1], booster[2]),
                    };
                }
                if (seatedParts.TryGetValue("JetsCab.Seats", out var jets) && jets != null && jets.Length >= 11)
                    cab.Jets = ToCabValveSeat(jets, jetsPlateSquare);
                if (seatedParts.TryGetValue("DriftingValveCab.Seats", out var drift) && drift != null && drift.Length >= 11)
                    cab.DriftingValve = ToCabValveSeat(drift, driftingPlateSquare);
                if (seatedParts.TryGetValue("ShedConnections.Seated", out var blower) && blower != null && blower.Length >= 7)
                    cab.ShedBlower = ToShedSeat(blower);
                if (seatedParts.TryGetValue("ShedConnections.WaterSeated", out var water) && water != null && water.Length >= 7)
                    cab.ShedWater = ToShedSeat(water);
            }

            var profile = new MakerFitProfile
            {
                SchemaVersion = MakerFitProfile.CurrentSchemaVersion,
                Liveries = new[] { liveryId },
                Fuel = oil ? MakerFitFuel.Oil : MakerFitFuel.Coal,
                Cab = cab.HasAny ? cab : null,
            };
            return MakerFitFormatter.Format(profile);
        }

        private static MakerFitCabValveSeat ToCabValveSeat(float[] v, bool plateSquare) => new MakerFitCabValveSeat
        {
            Position = new MakerFitVec3(v[0], v[1], v[2]),
            Rotation = new MakerFitVec3(v[3], v[4], v[5]),
            InCar = true,
            PlateOffset = new MakerFitVec3(v[6], v[7], v[8]),
            PlateSpinDeg = v[9],
            PlateTurnDeg = v[10],
            PlateSquare = plateSquare,
        };

        private static MakerFitShedSeat ToShedSeat(float[] v) => new MakerFitShedSeat
        {
            Enabled = true,
            Position = new MakerFitVec3(v[0], v[1], v[2]),
            SwingDeg = v[3],
            DownDeg = v[4],
            SpinDeg = v[5],
            OutM = v[6],
        };

        private static string TryWriteExportFile(string liveryId, string json)
        {
            if (Main.Mod == null || string.IsNullOrWhiteSpace(Main.Mod.Path))
                return null;
            try
            {
                var dir = Path.Combine(Main.Mod.Path, "SeatingExports");
                Directory.CreateDirectory(dir);
                var safe = string.Concat(liveryId.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                var file = Path.Combine(dir, $"{safe}.realistic-firing.json");
                File.WriteAllText(file, json + Environment.NewLine);
                return $"SeatingExports/{safe}.realistic-firing.json";
            }
            catch (Exception e)
            {
                Main.Mod.Logger.Warning($"Seating bench could not write maker-fit export file: {e.Message}");
                return null;
            }
        }

        // Numbers as the tables write them: invariant, no "-0", with the float suffix.
        private static string Number(float value, string format)
        {
            var text = value.ToString(format, CultureInfo.InvariantCulture);
            if (text.StartsWith("-") && float.Parse(text, CultureInfo.InvariantCulture) == 0f)
                text = text.Substring(1);
            return text + "f";
        }

        private static string M(float value) => Number(value, "0.##");
        private static string Cm(float value) => Number(value, "0.#");
        private static string Deg(float value) => Number(value, "0");
        private static string Firehole(float value) => Number(value, "0.000");

        private static GUIStyle header;

        private static void Header(string text)
        {
            header = header ?? new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            GUILayout.Label(text, header);
        }

        private static float Slider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(LabelWidth));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.Label(value.ToString("0.###", CultureInfo.InvariantCulture), GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();
            return value;
        }
    }
}
#endif
