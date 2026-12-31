using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DV;
using DV.CabControls;
using DV.Simulation.Ports;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Visuals;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Shed
{
 internal static class ShedStands
    {
        /// <summary>
        /// A roundhouse: its turntable, the stall tracks off it that get a
        /// stand, and where each stall's stand stands: this far out along the
        /// stall from the turntable and this far to its right looking out, m.
        /// </summary>
        private readonly struct Roundhouse
        {
            public Roundhouse(string turntable, string stallPrefix, float along, float aside, float turn = 0f, string repairStall = null)
            {
                Turntable = turntable;
                StallPrefix = stallPrefix;
                Along = along;
                Aside = aside;
                Turn = turn;
                RepairStall = repairStall;
            }

            public string Turntable { get; }
            public string StallPrefix { get; }
            public float Along { get; }
            public float Aside { get; }

            /// <summary>How far the stand is turned from facing out along its stall, degrees.</summary>
            public float Turn { get; }

 public string RepairStall { get; }

        }

 private readonly struct Shop
        {
            public Shop(string track, float along, float aside, float turn = 0f)
            {
                Track = track;
                Along = along;
                Aside = aside;
                Turn = turn;
            }

            public string Track { get; }
            public float Along { get; }
            public float Aside { get; }
            public float Turn { get; }

            /// <summary>Its stands' key among the sites.</summary>
            public string Key => "shop " + Id;

            /// <summary>Its stand's name, and its key in a session: the same on every machine, whatever its language.</summary>
            public string Id => FormattableString.Invariant($"{Track} at {Along:F1}");


        }

        private static readonly Shop[] Shops =
        {
            new Shop("SM-A-02-P", 26.3f, -3.39f),
            new Shop("CW-A-02-D", 94.8f, 3.30f),
            new Shop("OR-A-04-S", 26.8f, -2.82f),
            new Shop("OWN-A-02-D", 130.8f, -3.55f),
            new Shop("GF-A-01-D", 105.0f, -3.30f),
            new Shop("FF-A-04-D", 24.2f, 3.26f),
        };

        // The tracks by their IDs, in the registry's order: a custom map can give one to two.
        private static Dictionary<string, List<RailTrack>> tracks;
        private static readonly List<RailTrack> NoTracks = new List<RailTrack>();

        private static RailTrack TrackNamed(string id) => TracksNamed(id).FirstOrDefault();

        private static List<RailTrack> TracksNamed(string id)
        {
            if (tracks != null && tracks.TryGetValue(id, out var cached) && cached.Any(t => t == null))
                tracks = null;
            if (tracks == null || tracks.Count == 0)
            {
                tracks = new Dictionary<string, List<RailTrack>>();
                foreach (var track in RailTrackRegistryBase.RailTracks)
                {
                    var name = track != null ? track.LogicTrack()?.ID?.FullID : null;
                    if (name == null)
                        continue;
                    if (!tracks.TryGetValue(name, out var same))
                        tracks[name] = same = new List<RailTrack>();
                    same.Add(track);
                }
            }
            return tracks.TryGetValue(id, out var found) ? found : NoTracks;
        }

        // A track's point this far along it from its start, in the world,
        // and its way on.
        private static bool AlongTrack(RailTrack track, float along, out Vector3 rail, out Vector3 forward)
        {
            rail = forward = Vector3.zero;
            var points = track.GetKinkedPointSet()?.points;
            if (points == null || points.Length == 0)
                return false;
            var best = points.OrderBy(p => System.Math.Abs(p.span - along)).First();
            rail = (Vector3)best.position + WorldMover.currentMove;
            forward = best.forward;
            return true;
        }

        private static readonly Roundhouse[] Roundhouses =
        {
            new Roundhouse("T_HB_1", "HB-T1-", 22f, 2.47f, repairStall: "HB-T1-03-P"),
            // Machine Factory's: the same roundhouse, seven 50 m stalls fanned
            // as Harbor's, so Harbor's place (2026-10-17).
            new Roundhouse("T_MF_1", "MF-T1-", 22f, 2.47f, repairStall: "MF-T1-05-P"),
            // City South's big roundhouse: 25 stalls of 44 m off a 40 m deck,
            // fanned about as far apart as Harbor's; Harbor's 22 m out on
            // its 50 m stalls made 20 m (2026-10-17, to be checked in game).
            new Roundhouse("T-CS-1", "CS-M-", 20f, 2.47f, repairStall: "CS-M-24-P"),
            // The small engine houses, each stand 45 % out along its stall as
            // Harbor's and City South's are, near a spawned engine's middle
            // (the game spawns them centred on the track), 2.47 m to the
            // right (2026-10-17, to be checked in game): Oil Well Central's
            // and the Steel Mill's 38 m stalls, Iron Mine West's 28 m, the
            // Sawmill's one of 81 m.
            new Roundhouse("T_OWC_1", "OWC-T1-", 12.9f, 2.47f), 
            new Roundhouse("T_IMW_1", "IMW-T1-", 12.5f, 2.47f),
            new Roundhouse("T_SM_1", "SM-T1-", 17f, 2.47f),
            new Roundhouse("T_SW_1", "SW-T1-", 36f, 2.47f),
        };

        /// <summary>
        /// Ash disposal belongs on locomotive parking/service tracks and
        /// the shed's own stalls and shop tracks, not the lines beside them.
        /// This uses track IDs, so it also works before the stand objects load.
        /// </summary>
        internal static bool IsAshDisposalTrack(DV.Logic.Job.TrackID track)
        {
            if (track == null)
                return false;
            var id = track.FullID;
            if (CustomMapSheds.IsShedTrackId(id))
                return true;
            // A service station's track is often an unnamed one (Iron Mine
            // West's is "#Y-#S-129-#T", job 4087): only that list takes it.
            if (track.IsGeneric())
                return IsServiceTrack(id);
            if (id.EndsWith("-P", StringComparison.Ordinal) || id.EndsWith("-D", StringComparison.Ordinal))
                return true;
            foreach (var shop in Shops)
                if (id == shop.Track)
                    return true;
            foreach (var house in Roundhouses)
                if (id.StartsWith(house.StallPrefix, StringComparison.Ordinal))
                    return true;
            return IsServiceTrack(id);
        }

        // The tracks through the game's service stations: each whose line
        // passes under a pit stop, where the game services a loco. Iron
        // Mine West's service track is an unnamed one and charged the ash
        // fee there (Bellhead1995, tracker #171). The game keeps every pit
        // stop inactive until it is needed (all 47 in job 4081), and its
        // trigger is a thin panel across the track at the stand, so the
        // stand's own place is used: on the line, within StandOnTrack of
        // it (job 4087: Iron Mine West's three stands 0.4 to 1.1 m from its
        // service track; the nearest other track 6 m away).
        //
        // Only the track asked about is measured, once, and its answer kept: a
        // scan of the whole railway took a long frame the first time an ashpan
        // was dumped (tracker #435). So there is no time when some tracks are
        // known and others not: the first answer for a track is the one the
        // whole scan gave. Before the world has loaded none is a service track,
        // as before, and that is not kept.
        /// <summary>Whether a track, by full ID, runs through one of the game's service stations; the adapter check stands in its own, away from the game.</summary>
        internal static Func<string, bool> IsServiceTrack = ThroughPitStop;

        private static readonly Dictionary<string, bool> throughPitStop = new Dictionary<string, bool>();
        private static readonly List<Transform> pitStops = new List<Transform>();
        // Looked for again while none is found, less and less often, and at
        // most every 30 s whether those found are still there.
        private static readonly ScanBackoff PitStopLooks = new ScanBackoff(30f, 480f);
        private static float pitStopsLookAt = float.NegativeInfinity;
        private const float PitStopCheckEvery = 30f;
        private const float TrackSampleStep = 2f;
        private const float StandOnTrack = 2f;
        private const float StandOverTrack = 3f;

        private static bool ThroughPitStop(string id)
        {
            if (!WorldStreamingInit.IsLoaded)
                return false;
            FindPitStops();
            if (pitStops.Count == 0)
                return false;
            if (throughPitStop.TryGetValue(id, out var known))
                return known;
            var stands = pitStops.Where(stop => stop != null).Select(stop => stop.position).ToList();
            var through = TracksNamed(id).Any(track => track.curve != null && Passes(track.curve, stands));
            throughPitStop[id] = through;
            if (through)
                Main.Mod.Logger.Log($"Service track by the game's service stations (no ash fee there): {id}");
            return through;
        }

        private static void FindPitStops()
        {
            if (Time.unscaledTime < pitStopsLookAt)
                return;
            if (pitStops.Count > 0 && pitStops.All(stop => stop != null))
            {
                pitStopsLookAt = Time.unscaledTime + PitStopCheckEvery;
                return;
            }
            throughPitStop.Clear();
            pitStops.Clear();
            pitStops.AddRange(Resources.FindObjectsOfTypeAll<PitStop>()
                .Where(stop => stop != null && stop.gameObject.scene.IsValid())
                .Select(stop => stop.transform));
            pitStopsLookAt = Time.unscaledTime + PitStopLooks.After(pitStops.Count > 0);
        }

        // A service station made after the world loaded (another mod's) comes
        // on as the player nears it: its pit stop is taken in then, with no search.
        internal static void PitStopSeen(PitStop stop)
        {
            if (stop == null || pitStops.Contains(stop.transform))
                return;
            if (pitStops.Count == 0)
            {
                // None found so far: looked for again at the next ask.
                pitStopsLookAt = float.NegativeInfinity;
                return;
            }
            pitStops.Add(stop.transform);
            throughPitStop.Clear();
        }

        private static void ForgetPitStops()
        {
            pitStops.Clear();
            throughPitStop.Clear();
            PitStopLooks.Reset();
            pitStopsLookAt = float.NegativeInfinity;
        }

        // Whether a track's line passes under a stand, measured every
        // TrackSampleStep m. A stand outside the box round the curve's points
        // and handles is off every stretch of it (a Bezier curve and the
        // chords of it stay inside), so most tracks are never measured.
        private static bool Passes(BezierCurve curve, List<Vector3> stands)
        {
            var points = Enumerable.Range(0, curve.pointCount).Select(i => curve[i]).ToArray();
            if (points.Length < 2)
                return false;
            var near = Near(points.SelectMany(p => new[] { p.position, p.globalHandle1, p.globalHandle2 }), stands);
            if (near.Count == 0)
                return false;
            // The curve's own GetPointAt measures every segment again for each
            // point it gives: long on a main line past a station. Its segments
            // are measured once here, the same way, and points taken only in
            // those with a stand by them, and where one segment meets the next.
            var segments = curve.close ? points.Length : points.Length - 1;
            var length = curve.length;
            var share = new float[segments];
            var by = new bool[segments];
            for (var s = 0; s < segments; s++)
            {
                BezierPoint from = points[s], to = points[(s + 1) % points.Length];
                share[s] = BezierCurve.ApproximateLength(from, to, 10) / length;
                by[s] = Near(new[] { from.position, from.globalHandle2, to.globalHandle1, to.position }, near).Count > 0;
            }
            var steps = Mathf.Max(2, Mathf.CeilToInt(length / TrackSampleStep));
            Vector3? last = null;
            var lastSegment = -1;
            for (var i = 0; i <= steps; i++)
            {
                var t = i / (float)steps;
                var segment = SegmentAt(share, t);
                // At the join of two, or where the shares fall short of the end: measured whatever is near.
                var measured = segment < 0 || lastSegment < 0 || segment != lastSegment || by[segment];
                if (i > 0 && measured)
                {
                    var next = curve.GetPointAt(t);
                    var before = last ?? curve.GetPointAt((i - 1) / (float)steps);
                    if (near.Any(stand => UnderStand(before, next, stand)))
                        return true;
                    last = next;
                }
                else
                {
                    last = null;
                }
                lastSegment = segment;
            }
            return false;
        }

        // The segment of a curve its GetPointAt takes a point from, by each
        // segment's share of its length; -1 where that is not found.
        private static int SegmentAt(float[] share, float t)
        {
            if (t <= 0f)
                return 0;
            if (t >= 1f)
                return share.Length - 1;
            var sum = 0f;
            for (var s = 0; s < share.Length; s++)
            {
                if (sum + share[s] > t || Mathf.Abs(t - (sum + share[s])) < 5E-06)
                    return s;
                sum += share[s];
            }
            return -1;
        }

        // The stands within StandOnTrack, across the ground, of the box round these points.
        private static List<Vector3> Near(IEnumerable<Vector3> points, List<Vector3> stands)
        {
            float west = float.MaxValue, east = float.MinValue, south = float.MaxValue, north = float.MinValue;
            foreach (var p in points)
            {
                west = Mathf.Min(west, p.x);
                east = Mathf.Max(east, p.x);
                south = Mathf.Min(south, p.z);
                north = Mathf.Max(north, p.z);
            }
            // A little over, for the rounding of world positions.
            const float reach = StandOnTrack + 0.1f;
            return stands.Where(s => s.x >= west - reach && s.x <= east + reach && s.z >= south - reach && s.z <= north + reach).ToList();
        }

        // Whether a stand is on the stretch of line from a to b: across the
        // ground within StandOnTrack of it, and about level with it.
        internal static bool UnderStand(Vector3 a, Vector3 b, Vector3 stand)
        {
            var run = new Vector2(b.x - a.x, b.z - a.z);
            var off = new Vector2(stand.x - a.x, stand.z - a.z);
            var along = run.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(off, run) / run.sqrMagnitude) : 0f;
            var near = new Vector2(a.x + run.x * along, a.z + run.y * along);
            var height = a.y + (b.y - a.y) * along;
            return (new Vector2(stand.x, stand.z) - near).sqrMagnitude <= StandOnTrack * StandOnTrack
                && Mathf.Abs(stand.y - height) <= StandOverTrack;
        }

        // The ashpan is at the firebox end, by the rear bogie. Checking that
        // occupied track avoids exempting a main line near a service station,
        // or an engine whose front has entered the shed but its pan has not.
        internal static bool CanDisposeAsh(TrainCar car) => car != null
            && (CanDisposeAsh(car.logicCar) || (car.RearBogie != null && CustomMapSheds.IsShedTrack(car.RearBogie.track)));

        internal static bool CanDisposeAsh(DV.Logic.Job.Car car) => IsAshDisposalTrack(car?.RearBogieTrack?.ID);

        // The station's diesel stand, in its own frame, m: its riser's foot
        // (the standpipe mesh sits 0.905 m behind the frame's origin), and
        // the stem on its low branch's valve, 0.29 m out along it and topping
        // out about 1.0 m up, where the handwheel goes (read offline from
        // the game's DieselFuelStation mesh, 2026-10-16). The base sits
        // this far under the rail, the roundhouse's floor about at it.
        private static readonly Vector3 RiserFoot = new Vector3(0f, 0f, -0.905f);
        private static readonly Vector3 ValveStem = new Vector3(0f, 1.0f, -0.615f);

        private const float OverFloor = 0.09f;
        private const float FloorSearchFrom = 1.5f;
        private const float FloorSearch = 4f;
        private const float FloorUnderRail = 0.17f;

        private const float WheelScale = 1.8f;

        // The handwheel: the S282's blower valve's.
        private const string WheelLivery = "LocoS282A";
        private const string WheelValve = "Left/Valves/Blower";
        private const string WheelControl = "C_Blower";

        private static readonly List<GameObject> Built = new List<GameObject>();

        // Each stand's kind of hose.
        private static readonly Dictionary<GameObject, HoseKind> KindOf = new Dictionary<GameObject, HoseKind>();


        /// <summary>
        /// A water stand's place beside its steam stand, in the steam stand's
        /// frame: this far along the way its branch points and this far aside,
        /// away from the track, m, and turned, degrees.
        /// </summary>
        private readonly struct WaterPlace
        {
            public WaterPlace(float along, float aside, float turn)
            {
                Along = along;
                Aside = aside;
                Turn = turn;
            }

            public float Along { get; }
            public float Aside { get; }
            public float Turn { get; }

            public override string ToString() => FormattableString.Invariant($"{Along:F1} m along, {Aside:F2} m aside, turned {Turn:F0} degrees");
        }

        private static readonly WaterPlace WaterUsual = new WaterPlace(7.6f, 1.09f, 0f);

        private static readonly Dictionary<string, WaterPlace> WaterBySite = new Dictionary<string, WaterPlace>
        {
            ["T_IMW_1"] = new WaterPlace(3.2f, 0.15f, 0f),
            ["shop OR-A-04-S at 26.8"] = new WaterPlace(3.2f, -0.11f, 0f),
            ["shop OWN-A-02-D at 130.8"] = new WaterPlace(3.2f, -0.03f, 0f),
            ["shop GF-A-01-D at 105.0"] = new WaterPlace(-1.6f, 0.05f, 0f),
            ["shop FF-A-04-D at 24.2"] = new WaterPlace(-1.6f, 0.01f, 0f),
        };
        private static readonly Dictionary<string, WaterPlace> WaterByStand = new Dictionary<string, WaterPlace>
        {
            ["HB-T1-07-P"] = new WaterPlace(7.6f, 0.72f, 0f),
            ["CS-M-21-P"] = new WaterPlace(1.9f, 0.72f, 0f),
            ["CS-M-22-P"] = new WaterPlace(-1.6f, 0.72f, 0f),
            ["SW-T1-01-P"] = new WaterPlace(-5.0f, 0.27f, 0f),
            ["CW-A-02-D at 94.8"] = new WaterPlace(-5.0f, 0.01f, 0f),
            ["SM-A-02-P at 26.3"] = new WaterPlace(-5.0f, 0.05f, 0f),
            ["SM-T1-01-P"] = new WaterPlace(-5.1f, 0.05f, 0f),
            ["MF-T1-04-P"] = new WaterPlace(12.0f, 1.09f, 0f),
            ["MF-T1-07-P"] = new WaterPlace(8.1f, 0.71f, 0f),
        };

        private static WaterPlace WaterFor(string site, string id) =>
            WaterByStand.TryGetValue(id, out var place) ? place : WaterBySite.TryGetValue(site, out place) ? place : WaterUsual;

        // Each roundhouse's stands, by its turntable, built once its turntable
        // and a hose to copy are found; in here only once all of them are up.
        private static readonly Dictionary<string, List<GameObject>> ByRoundhouse = new Dictionary<string, List<GameObject>>();
        private const string StandName = "RealisticFiring shed stand ";

        // Each stand's hose plug and its valve's handwheel (its control made by
        // the game as the copy wakes, looked up as it is read).
        private static readonly Dictionary<PluggableObject, Transform> Valves = new Dictionary<PluggableObject, Transform>();
        // Each handwheel's control, once the game has made it: looked up
        // every frame by every hose's water and steam, it was a component
        // search each time.
        private static readonly Dictionary<Transform, ControlImplBase> Controls = new Dictionary<Transform, ControlImplBase>();
        private static float lookAt;
        private static Transform worldRoot;

        /// <summary>
        /// A site found and its stands still to build, one a frame: the map's
        /// 108 in one frame took 230 to 740 ms (tracker #435). A stand's place
        /// is worked out as it is built, not kept: the world's origin can
        /// shift between two frames.
        /// </summary>
        private sealed class Site
        {
            public Site(string key, string title, Vector3 at)
            {
                Key = key;
                Title = title;
                At = at - WorldMover.currentMove;
            }

            public readonly string Key;
            public readonly string Title;

            /// <summary>Where it is, less the world's origin shift.</summary>
            public readonly Vector3 At;

            /// <summary>Each builds one stand, keeps it, and gives its line for the log.</summary>
            public readonly Queue<Func<string>> ToBuild = new Queue<Func<string>>();
            public readonly List<GameObject> Stands = new List<GameObject>();
            public readonly List<string> Lines = new List<string>();
        }

        // The sites being built, in the order found.
        private static readonly List<Site> Building = new List<Site>();

        // Builds one stand of the nearest site. In any order each stand is the
        // same: its name and its key in a session are its track's and kind's,
        // and what a session said of it before it was up waits for it (ShedNet).
        private static void BuildNext()
        {
            // The station whose hose is copied gone since: its stands wait for the next look.
            if (ShedHoses.Template() == null)
            {
                lookAt = Time.unscaledTime + 2f;
                return;
            }
            var player = PlayerManager.PlayerTransform;
            var from = player != null ? player.position - WorldMover.currentMove : (Vector3?)null;
            var site = Building[0];
            if (from.HasValue)
                foreach (var other in Building)
                    if ((other.At - from.Value).sqrMagnitude < (site.At - from.Value).sqrMagnitude)
                        site = other;
            var build = site.ToBuild.Dequeue();
            try
            {
                site.Lines.Add(build());
            }
            finally
            {
                // One that failed is not tried again every frame.
                if (site.ToBuild.Count == 0)
                {
                    Building.Remove(site);
                    ByRoundhouse[site.Key] = site.Stands;
                    Main.Mod?.Logger.Log($"{site.Title}: {string.Join("; ", site.Lines)}");
                }
            }
        }

        private static bool Known(string key) => ByRoundhouse.ContainsKey(key) || Building.Any(site => site.Key == key);

        private static void Begin(Site site)
        {
            if (site.ToBuild.Count > 0)
                Building.Add(site);
        }

        // The sites this map can have (#239): the stock map's whose tracks are
        // here, worked out again when the tracks change; null before the
        // tracks have loaded. Another map (Murphy Branch) has none of them.
        private static List<string> expectedSites;
        private static int expectedFromTracks = -1;
        // Looked for at first every 2 s, then less often while nothing new is
        // found, at most every 30 s (#239: a scene-wide search on a large map
        // costs about 50 ms).
        private static readonly ScanBackoff Looking = new ScanBackoff(2f, 30f);

        private static List<string> ExpectedSites()
        {
            // Never while the world streams in: the registry's first read keeps
            // its tracks for good, and one before the railway has loaded keeps
            // none, so the game never wires its tracks and turntables.
            if (!WorldStreamingInit.IsLoaded)
                return null;
            // The game's own map of tracks to their logic tracks: its count is
            // free to read, so the IDs are gathered only when it changes.
            var logicTracks = RailTrackRegistry.RailTrackToLogicTrack;
            var count = logicTracks?.Count ?? 0;
            if (count == 0)
                return null;
            if (count == expectedFromTracks && expectedSites != null)
                return expectedSites;
            var ids = logicTracks.Values.Select(track => track?.ID?.FullID).Where(id => !string.IsNullOrEmpty(id)).ToList();
            if (ids.Count == 0)
                return null;
            expectedFromTracks = count;
            expectedSites = ShedSites.Expected(ids,
                Roundhouses.Select(r => (r.Turntable, r.StallPrefix)),
                Shops.Select(s => (s.Key, s.Track)));
            Main.Mod.Logger.Log(expectedSites.Count == 0
                ? $"Shed stands: none of their sites' tracks are on this map ({ids.Count} tracks); not looking for them"
                : $"Shed stands: {expectedSites.Count} of {Roundhouses.Length + Shops.Length} sites' tracks on this map ({ids.Count} tracks)");
            return expectedSites;
        }

        private static void NewWorld(Transform root)
        {
            foreach (var stand in Built)
                if (stand != null)
                    Object.Destroy(stand);
            Built.Clear();
            KindOf.Clear();
            ByRoundhouse.Clear();
            Valves.Clear();
            SteamValves.Clear();
            Controls.Clear();
            Hidden.Clear();
            HungStill.Clear();
            Building.Clear();
            ForgetPitStops();
            tracks = null;
            expectedSites = null;
            expectedFromTracks = -1;
            Looking.Reset();
            lookAt = refloorAt = sleepAt = lastSleepCheck = 0f;
            ShedHoses.ForgetTemplate();
            CustomMapSheds.Reset();
            worldRoot = root;
        }

        // World objects can also be destroyed without changing the origin
        // parent. Remove their site keys before testing whether setup is done.
        internal static bool ForgetDestroyedSites()
        {
            var forgot = false;
            foreach (var site in ByRoundhouse.Keys.ToList())
            {
                var stands = ByRoundhouse[site];
                stands.RemoveAll(stand => stand == null);
                if (stands.Count == 0)
                {
                    ByRoundhouse.Remove(site);
                    forgot = true;
                }
            }
            return forgot;
        }

        /// <summary>Whether a stand's hose of <paramref name="kind"/> reaches <paramref name="point"/>: its gooseneck within <paramref name="reach"/> m.</summary>
        public static bool Reaches(Vector3 point, float reach, HoseKind kind)
        {
            foreach (var stand in Built)
            {
                if (stand == null || !KindOf.TryGetValue(stand, out var its) || its != kind)
                    continue;
                var hose = stand.GetComponentInChildren<PropHose>(true);
                var from = hose != null ? hose.transform.position : stand.transform.position;
                if ((from - point).sqrMagnitude <= reach * reach)
                    return true;
            }
            return false;
        }

        /// <summary>How far the valve on <paramref name="plug"/>'s stand is open, 0 shut to 1; 0 for a plug not of a stand.</summary>
        public static float Opening(PluggableObject plug)
        {
            if (plug == null || !Valves.TryGetValue(plug, out var wheel) || wheel == null)
                return 0f;
            return Turned(wheel);
        }

        // How far a handwheel is turned open, 0 to 1; 0 until the game has made its control.
        private static float Turned(Transform wheel)
        {
            if (!Controls.TryGetValue(wheel, out var control) || control == null)
            {
                control = wheel.GetComponent<ControlImplBase>();
                if (control == null)
                    return 0f;
                Controls[wheel] = control;
            }
            return Mathf.Clamp01(control.Value);
        }

        // The floor under a point, world height, or null where nothing of the
        // shed is loaded under it.
        private static float? Floor(Vector3 at, Transform ignore = null)
        {
            var from = at + Vector3.up * FloorSearchFrom;
            float? best = null;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, FloorSearch, HoseGround.GroundLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<RailTrack>() != null || !HoseGround.IsGround(hit.collider, ignore))
                    continue;
                if (hit.point.y < at.y + 1f && (!best.HasValue || hit.point.y > best.Value))
                    best = hit.point.y;
            }
            return best;
        }

        private static float RopeFloor(Transform stand, float footFloor)
        {
            var coil = Floor(stand.TransformPoint(ShedHoses.CoilAt), stand);
            return coil.HasValue ? Mathf.Max(footFloor, coil.Value) : footFloor;
        }

        private const float RefloorEvery = 2f;
        private const float RefloorStep = 0.005f;
        private static float refloorAt;

        private static void FloorStands()
        {
            if (Time.unscaledTime < refloorAt)
                return;
            refloorAt = Time.unscaledTime + RefloorEvery;
            foreach (var go in Built)
            {
                if (go == null)
                    continue;
                var stand = go.transform;
                var floor = Floor(stand.TransformPoint(RiserFoot), stand);
                if (!floor.HasValue)
                    continue;
                var rise = floor.Value + OverFloor - stand.position.y;
                if (Mathf.Abs(rise) < RefloorStep)
                    continue;
                stand.position += Vector3.up * rise;
                var hose = stand.GetComponentInChildren<PropHose>(true);
                if (hose != null)
                {
                    ShedHoses.SetFloor(hose, RopeFloor(stand, floor.Value));
                    // Its rope settles again on the new floor before it sleeps.
                    HungStill.Remove(hose);
                }
            }
        }

        private static List<(Roundhouse Roundhouse, TurntableController Controller)> Found(TurntableController[] controllers) =>
            Roundhouses
                .Select(r => (Roundhouse: r, Controller: controllers.FirstOrDefault(c => c != null && c.turntable != null && c.turntable.uniqueID == r.Turntable)))
                .Where(f => f.Controller != null)
                .ToList();

        // A stand's hose is simulated only with the player near it: the map's
        // 54 hoses each run a rope of 81 points, 100 passes a frame, laid on
        // the ground (HoseGround) after each. One in use (off its stand: in a
        // hand, in an engine, or dropped) runs within 150 m, as all did. One
        // hanging on its stand, once it has hung still long enough to settle,
        // runs only within 8 m (ThinBlueWarrior, Nexus, 2026-10-18: the frame
        // rate fell with the shed stands; a big roundhouse has 20 or more
        // within 150 m). Within 15 m until 2026-11-12, to wake a second
        // before it could be reached: two awake hoses beside a stand cost
        // 0.75 ms a frame, and a hose now wakes as its coupling is taken in
        // hand (WakeHose). A sleeping one keeps the shape it had.
        private const float SimulateWithin = 150f;
        private const float HangingWithin = 8f;
        private const float SettleTime = 10f;
        private const float SleepEvery = 1f;
        private static float sleepAt;
        private static float lastSleepCheck;

        // How long each hose has hung on its stand with its rope running, s.
        private static readonly Dictionary<PropHose, float> HungStill = new Dictionary<PropHose, float>();

        // A stand far from the player, its hose hanging on it, is not drawn
        // and its own scripts rest (performance audit, 2026-11-11: the map's
        // 108 stands cost 1.45 ms every frame with the nearest 2 km off, 0.65
        // of it their thousand renderers and 0.55 their idle steam and water
        // jets, which now wake only while they run; HoseWater, HoseSteam).
        // Their valves' controls and joints are left as they are. Shown again
        // well before it can be made out, a few pixels high.
        private const float HiddenBeyond = 450f;
        private const float ShownWithin = 400f;

        // The renderers switched off on each hidden stand, to switch on again.
        private static readonly Dictionary<GameObject, Renderer[]> Hidden = new Dictionary<GameObject, Renderer[]>();

        // A hidden stand is looked over again in turn, a few a second: parts
        // that come after it was hidden (the game finishing a copied hose or
        // handwheel) were left drawn, 70 hoses' meshes over the map's stands
        // in the first in-game check.
        private const int LookedOverEachCheck = 4;
        private static int lookOver;
        private static readonly List<Renderer> LookedOver = new List<Renderer>();

        private static void KeepHidden()
        {
            for (var n = 0; n < LookedOverEachCheck && Built.Count > 0 && Hidden.Count > 0; n++)
            {
                lookOver = (lookOver + 1) % Built.Count;
                var stand = Built[lookOver];
                if (stand == null || !stand.activeSelf || !Hidden.TryGetValue(stand, out var off))
                    continue;
                stand.GetComponentsInChildren(true, LookedOver);
                LookedOver.RemoveAll(r => !r.enabled);
                if (LookedOver.Count == 0)
                    continue;
                foreach (var renderer in LookedOver)
                    renderer.enabled = false;
                Hidden[stand] = off.Concat(LookedOver).ToArray();
            }
            LookedOver.Clear();
        }

        // Playing alone, a hidden stand's whole object rests: hidden but
        // active, the map's stands still cost 0.3 ms a frame, spread over
        // their valves, hoses, and plugs (in game, 2026-11-12), and a stand
        // switched off and on keeps its valve's setting and its hose on its
        // socket. Not in a session, where the host works a stand a guest far
        // from him uses. Woken a few a check as the player comes near, not a
        // roundhouse's dozen in one frame.
        private const int WokenEachCheck = 2;
        private static int wokenThisCheck;

        private static void HideFar(GameObject stand, Vector3 player, bool hanging)
        {
            var hidden = Hidden.ContainsKey(stand);
            var away = Vector3.Distance(stand.transform.position, player);
            var session = Net.InSession;
            var hide = hanging && away > (hidden ? ShownWithin : HiddenBeyond);
            if (hide == hidden)
            {
                // A session begun since it went to rest: awake again, though hidden.
                if (hidden && session && !stand.activeSelf)
                    Wake(stand);
                return;
            }
            if (hide)
            {
                var shown = stand.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
                foreach (var renderer in shown)
                    renderer.enabled = false;
                Hidden[stand] = shown;
            }
            else
            {
                if (!stand.activeSelf)
                {
                    if (wokenThisCheck >= WokenEachCheck && !session)
                        return;
                    wokenThisCheck++;
                    Wake(stand);
                }
                foreach (var renderer in Hidden[stand])
                    if (renderer != null)
                        renderer.enabled = true;
                Hidden.Remove(stand);
            }
            foreach (var script in stand.GetComponentsInChildren<MonoBehaviour>(true))
                if (script is WorldLayer || script is HoseWater || script is HoseSteam || script is StandPlugWatch)
                    script.enabled = !hide;
            if (hide && !session)
                stand.SetActive(false);
        }

        // A resting stand's object on again; its hoses' ropes run until they have settled anew.
        private static void Wake(GameObject stand)
        {
            stand.SetActive(true);
            foreach (var hose in stand.GetComponentsInChildren<PropHose>(true))
                HungStill.Remove(hose);
        }

        /// <summary>
        /// Runs <paramref name="hose"/>'s rope from now, as its coupling is
        /// taken in hand: a settled hose sleeps until the player is within
        /// <see cref="HangingWithin"/> m, looked at only once a second.
        /// </summary>
        internal static void WakeHose(PropHose hose)
        {
            if (hose == null)
                return;
            HungStill.Remove(hose);
            var solver = hose.GetComponent<VerletRope.VerletSolver>();
            if (solver != null && !solver.enabled)
                solver.enabled = true;
        }

        private static void SleepFar()
        {
            if (Time.unscaledTime < sleepAt || PlayerManager.PlayerTransform == null)
                return;
            // At most two checks' time: the first check, or one after a
            // load's long frame, counts no time a hose was not seen hanging.
            var elapsed = Mathf.Min(Time.unscaledTime - lastSleepCheck, 2f * SleepEvery);
            lastSleepCheck = Time.unscaledTime;
            sleepAt = Time.unscaledTime + SleepEvery;
            var player = PlayerManager.PlayerTransform.position;
            foreach (var gone in HungStill.Keys.Where(h => h == null).ToList())
                HungStill.Remove(gone);
            wokenThisCheck = 0;
            foreach (var stand in Built)
            {
                if (stand == null)
                    continue;
                // At rest (HideFar): its hose hung on it as it went, and the
                // game takes a coupling off its socket while its object is
                // off, to hang it again when it wakes. Read as not hanging,
                // every resting stand was woken in turn, to rest again once
                // its hose had hung: the stands near the player never had
                // their turn (in game, 2026-11-12).
                if (!stand.activeSelf)
                {
                    HideFar(stand, player, true);
                    continue;
                }
                var allHanging = true;
                foreach (var hose in stand.GetComponentsInChildren<PropHose>(true))
                {
                    allHanging &= Hanging(hose);
                    var solver = hose.GetComponent<VerletRope.VerletSolver>();
                    if (solver == null)
                        continue;
                    HungStill.TryGetValue(hose, out var hung);
                    hung = Hanging(hose) ? hung + (solver.enabled ? elapsed : 0f) : 0f;
                    HungStill[hose] = hung;
                    var within = hung >= SettleTime ? HangingWithin : SimulateWithin;
                    var awake = Vector3.Distance(hose.transform.position, player) < within;
                    if (solver.enabled == awake)
                        continue;
                    if (!awake)
                        solver.Complete();
                    solver.enabled = awake;
                }
                HideFar(stand, player, allHanging);
            }
            KeepHidden();
        }

        // Whether a hose's plug hangs on its own stand, nobody's hand on it
        // here or on another machine in a session.
        private static bool Hanging(PropHose hose)
        {
            var plug = hose.plug;
            return plug != null && plug.State == PluggableObject.PluggableState.PluggedIn && plug.Socket == hose.stationSocket
                   && !plug.IsHeldInHand && !ShedNet.IsFollowing(plug);
        }

        /// <summary>Builds the stands once their places and a hose to copy are loaded; call every frame.</summary>
        public static void Update()
        {
            var root = WorldMover.OriginShiftParent;
            if (!ReferenceEquals(root, worldRoot))
                NewWorld(root);
            SleepFar();
            FloorStands();
            ShedNet.Update();
            if (WorldMover.OriginShiftParent == null)
                return;
            // The service stations' search, on a frame of its own as the world
            // comes in, not on the first tick an ashpan is dumped.
            if (float.IsNegativeInfinity(pitStopsLookAt) && WorldStreamingInit.IsLoaded)
            {
                FindPitStops();
                return;
            }
            if (Time.unscaledTime < lookAt)
                return;
            if (Building.Count > 0)
            {
                BuildNext();
                return;
            }
            lookAt = Time.unscaledTime + 2f;
            Built.RemoveAll(go => go == null);
            foreach (var gone in KindOf.Keys.Where(k => k == null).ToList())
                KindOf.Remove(gone);
            if (ForgetDestroyedSites())
                Looking.Reset();
            foreach (var gone in Valves.Keys.Where(k => k == null).ToList())
                Valves.Remove(gone);
            foreach (var gone in SteamValves.Keys.Where(k => k == null).ToList())
                SteamValves.Remove(gone);
            foreach (var gone in Controls.Keys.Where(k => k == null).ToList())
                Controls.Remove(gone);
            foreach (var gone in Hidden.Keys.Where(k => k == null).ToList())
                Hidden.Remove(gone);
            // A custom map's sheds, its maker's or those found on it: built as
            // their tracks load, and looked for less and less often, as below.
            if (CustomMapSheds.IsCustomMapLoaded)
            {
                var custom = WorldStreamingInit.IsLoaded ? CustomMapSheds.Current : null;
                if (custom == null || ByRoundhouse.Count >= custom.Roundhouses.Count + custom.Shops.Count)
                    return;
                if (HoseJustFound())
                    return;
                if (ShedHoses.HasTemplate)
                    FindCustomMapSites(custom);
                LookAgain();
                return;
            }
            // Only the sites this map has, and none of them once all are
            // built: no scene-wide search for what isn't there (#239).
            var expected = ExpectedSites();
            if (expected == null)
                return;
            var missing = expected.Where(key => !ByRoundhouse.ContainsKey(key)).ToList();
            if (missing.Count == 0)
            {
                Looking.Reset();
                return;
            }
            if (HoseJustFound())
                return;
            if (ShedHoses.HasTemplate)
                FindMissing(missing);
            LookAgain();
        }

        // The search for the hose to copy, and that for the turntables, are
        // through the whole scene: one a frame.
        private static bool HoseJustFound()
        {
            if (ShedHoses.HasTemplate || ShedHoses.Template() == null)
                return false;
            lookAt = 0f;
            return true;
        }

        // The next look, once what this one found is built, from the next frame.
        private static void LookAgain()
        {
            var wait = Looking.After(Building.Count > 0);
            lookAt = Building.Count > 0 ? 0f : Time.unscaledTime + wait;
        }

        private static void FindMissing(List<string> missing)
        {
            var roundhousesMissing = Roundhouses.Any(r => missing.Contains(r.Turntable));
            var found = roundhousesMissing
                ? Found(Object.FindObjectsOfType<TurntableController>())
                : new List<(Roundhouse Roundhouse, TurntableController Controller)>();
            foreach (var (roundhouse, controller) in found)
            {
                if (Known(roundhouse.Turntable))
                    continue;
                var stalls = controller.turntable.trackEnds
                    .Where(e => e != null && e.track != null)
                    .Select(e => e.track)
                    .Distinct()
                    .Where(t => (t.LogicTrack()?.ID?.FullID ?? "").StartsWith(roundhouse.StallPrefix))
                    .ToList();
                if (stalls.Count == 0)
                    continue;
                var deck = controller;
                var site = new Site(roundhouse.Turntable, $"Shed stands at turntable '{roundhouse.Turntable}'", DeckCentre(controller));
                var hotWater = Main.Session.HotWaterStands;
                foreach (var stall in stalls)
                {
                    foreach (var kind in HoseKind.All)
                    {
                        site.ToBuild.Enqueue(() =>
                        {
                            if (stall == null || deck == null)
                                return "a stall gone before its stand was built";
                            var stand = BuildStand(kind, roundhouse.Turntable, stall, DeckCentre(deck), roundhouse, out var line);
                            Keep(stand, kind, site.Stands);
                            if (stand != null && kind == HoseKind.Water
                                && (hotWater || (stall.LogicTrack()?.ID?.FullID ?? stall.name) == roundhouse.RepairStall))
                                line += MakeRepairStand(stand, stall.LogicTrack()?.ID?.FullID ?? stall.name);
                            return line;
                        });
                    }
                }
                Begin(site);
            }
            foreach (var shop in Shops)
            {
                if (Known(shop.Key) || !missing.Contains(shop.Key))
                    continue;
                var track = TrackNamed(shop.Track);
                if (track == null || !AlongTrack(track, shop.Along, out var at, out _))
                    continue;
                var site = new Site(shop.Key, $"Shed stands at a shop on '{shop.Track}'", at);
                var hotWater = Main.Session.HotWaterStands;
                foreach (var kind in HoseKind.All)
                {
                    site.ToBuild.Enqueue(() =>
                    {
                        if (track == null || !AlongTrack(track, shop.Along, out var rail, out var forward))
                            return "its track gone before its stand was built";
                        var stand = BuildStandAt(kind, track, shop.Key, shop.Id, rail, forward, shop.Aside, shop.Turn, $"{shop.Along:F1} m along", out var line);
                        Keep(stand, kind, site.Stands);
                        // A shop has no repair stall: its water stand gives hot water only with every stand's on (#182).
                        if (stand != null && kind == HoseKind.Water && hotWater)
                            line += MakeRepairStand(stand, shop.Id);
                        return line;
                    });
                }
                Begin(site);
            }
        }

 internal static IEnumerable<(string Key, RailTrack Track, float Along, int Side)> SupplyAnchors()
        {
            var custom = CustomMapSheds.Current;
            if (custom != null)
            {
                // When a custom manifest specifies authored startingSupplies,
                // SupplyPlaces consumes them directly so sites are not duplicated.
                if (custom.StartingSupplies.Count > 0)
                    yield break;
                foreach (var anchor in CustomSupplyAnchors(custom))
                    yield return anchor;
                yield break;
            }
            if (CustomMapSheds.IsCustomMapLoaded)
                yield break;

            foreach (var (roundhouse, controller) in Found(Object.FindObjectsOfType<TurntableController>()))
            {
                var stalls = controller.turntable.trackEnds
                    .Where(e => e != null && e.track != null)
                    .Select(e => e.track)
                    .Distinct()
                    .Where(t => (t.LogicTrack()?.ID?.FullID ?? "").StartsWith(roundhouse.StallPrefix))
                    .OrderBy(t => t.LogicTrack()?.ID?.FullID ?? t.name, StringComparer.Ordinal)
                    .ToList();
                if (stalls.Count == 0)
                    continue;
                var stall = stalls.FirstOrDefault(t => t.LogicTrack()?.ID?.FullID == roundhouse.RepairStall) ?? stalls[0];
                var points = stall.GetKinkedPointSet()?.points;
                if (points == null || points.Length < 2)
                    continue;
                var deck = DeckCentre(controller);
                var start = (Vector3)points[0].position + WorldMover.currentMove;
                var end = (Vector3)points[points.Length - 1].position + WorldMover.currentMove;
                var fromStart = Vector3.Distance(start, deck) < Vector3.Distance(end, deck);
                var span = (float)points[points.Length - 1].span;
                var along = fromStart ? roundhouse.Along : span - roundhouse.Along;
                var side = (roundhouse.Aside >= 0f ? 1 : -1) * (fromStart ? 1 : -1);
                yield return (roundhouse.Turntable, stall, along, side);
            }
            foreach (var shop in Shops)
            {
                var track = TrackNamed(shop.Track);
                if (track != null)
                    yield return (shop.Key, track, shop.Along, shop.Aside >= 0f ? 1 : -1);
            }
        }

        /// <summary>Whether the shed with this key (<see cref="SupplyAnchors"/>) has its stands built.</summary>
        internal static bool HasStands(string key) => key != null && ByRoundhouse.ContainsKey(key);

        /// <summary>Where each built stand's riser, frame, and spare hose's coil are, in the world: ground for supplies to keep off.</summary>
        internal static IEnumerable<Vector3> Footprints()
        {
            foreach (var stand in Built)
            {
                if (stand == null)
                    continue;
                var frame = stand.transform;
                yield return frame.TransformPoint(RiserFoot);
                yield return frame.position;
                yield return frame.TransformPoint(ShedHoses.CoilAt);
            }
        }

        private static void Keep(GameObject stand, HoseKind kind, List<GameObject> built)
        {
            if (stand == null)
                return;
            Built.Add(stand);
            KindOf[stand] = kind;
            built.Add(stand);
        }

        // ---- Repair stands (direct steaming) ----

        // Each repair stand's water plug and its direct steam handwheel.
        private static readonly Dictionary<PluggableObject, Transform> SteamValves = new Dictionary<PluggableObject, Transform>();

        private static readonly Vector3 SteamWheelAt = new Vector3(0.08f, 1.35f, -0.905f);

        /// <summary>Whether <paramref name="plug"/> is a repair stand's water hose: its water is the plant's hot water.</summary>
        public static bool IsHot(PluggableObject plug) => plug != null && SteamValves.ContainsKey(plug);

        /// <summary>How far a repair stand's direct steam valve on <paramref name="plug"/>'s hose is open, 0 to 1; 0 for any other.</summary>
        public static float DirectSteam(PluggableObject plug)
        {
            if (plug == null || !SteamValves.TryGetValue(plug, out var wheel) || wheel == null)
                return 0f;
            return Turned(wheel);
        }

        /// <summary>The steam let into <paramref name="plug"/>'s hose, 0 to 1: a blower line's valve, a repair stand's direct steam.</summary>
        public static float SteamOpening(PluggableObject plug) =>
            plug != null && plug.connectionTag == HoseKind.BlowerLine.Tag ? Opening(plug) : DirectSteam(plug);

        // Makes a stall's water stand its roundhouse's repair stand: the
        // direct steam handwheel on its riser, and steam from its hose's open
        // end. Returns more for the log.
        private static string MakeRepairStand(GameObject stand, string id)
        {
            var hose = stand.GetComponentInChildren<PropHose>(true);
            if (hose == null || hose.plug == null)
                return ", no repair stand (no hose)";
            var at = SteamWheelAt;
            var wheel = PlaceWheel(stand.transform, at, "Direct steam", Vector3.left, Vector3.up);
            if (wheel == null)
                return ", no direct steam handwheel (no S282 cab to copy it from)";
            var standMesh = stand.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "DieselFuelStation");
            var stem = stand.AddComponent<SteamValveStem>();
            stem.Wheel = wheel;
            stem.Layer = standMesh != null ? standMesh.gameObject.layer : 0;
            SteamValves[hose.plug] = wheel;
            var name = Valves.TryGetValue(hose.plug, out var water) && water != null ? water.GetComponent<HoverName>() : null;
            if (name != null)
                name.Text = "Hot water";
            HoseSteam.Fit(hose);
            ShedNet.RegisterValve(id + HoseKind.Water.Key + " steam", wheel);
            return FormattableString.Invariant($", the repair stand: hot water and direct steam, its handwheel at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m in the stand's frame");
        }

        // The turntable's deck's middle: its controller's object can stand
        // well off it (City South's 27 m).
        private static Vector3 DeckCentre(TurntableController controller)
        {
            var deck = controller.turntable != null ? controller.turntable.Track : null;
            return deck != null && deck.curve != null ? deck.curve.GetPointAt(0.5f) : controller.transform.position;
        }

        private static GameObject BuildStand(HoseKind kind, string site, RailTrack stall, Vector3 turntable, Roundhouse roundhouse, out string line)
        {
            var id = stall.LogicTrack()?.ID?.FullID ?? stall.name;
            var curve = stall.curve;
            // Out along the stall from its end at the turntable.
            var fromStart = Vector3.Distance(curve.GetPointAt(0f), turntable) < Vector3.Distance(curve.GetPointAt(1f), turntable);
            var share = Mathf.Clamp01(roundhouse.Along / Mathf.Max(1f, curve.length));
            var t = fromStart ? share : 1f - share;
            var rail = curve.GetPointAt(t);
            var outward = curve.GetPointAt(Mathf.Clamp01(fromStart ? t + 0.02f : t - 0.02f)) - rail;
            return BuildStandAt(kind, stall, site, id, rail, outward, roundhouse.Aside, roundhouse.Turn, $"{roundhouse.Along:F1} m out", out line);
        }

        private static void FindCustomMapSites(CustomMapShedManifest custom)
        {
            var controllers = Object.FindObjectsOfType<TurntableController>();
            foreach (var rh in custom.Roundhouses)
            {
                var siteKey = rh.Id;
                if (Known(siteKey))
                    continue;
                var resolved = new List<(CustomStallSpec Spec, RailTrack Track)>();
                foreach (var stall in rh.Stalls)
                {
                    var track = CustomMapSheds.ResolveTrack(stall.LogicTrackId, stall.TrackObject, stall.Track, stall.TrackStart);
                    if (track != null && track.curve != null)
                        resolved.Add((stall, track));
                }
                if (resolved.Count < rh.Stalls.Count || resolved.Count == 0)
                    continue;
                var controller = CustomMapSheds.ResolveTurntable(rh, controllers);
                var site = new Site(siteKey, $"Custom map shed stands at roundhouse '{rh.Id}'",
                    controller != null ? DeckCentre(controller) : resolved[0].Track.curve.GetPointAt(0f));
                var hotWater = Main.Session.HotWaterStands;
                foreach (var (stall, track) in resolved)
                {
                    var standId = track.LogicTrack()?.ID?.FullID ?? stall.LogicTrackId ?? stall.Track;
                    var fromStart = controller != null
                        ? Vector3.Distance(track.curve.GetPointAt(0f), DeckCentre(controller)) < Vector3.Distance(track.curve.GetPointAt(1f), DeckCentre(controller))
                        : !string.Equals(stall.DeckEnd, "end", StringComparison.OrdinalIgnoreCase);
                    var waterPlace = stall.Water != null
                        ? (WaterPlace?)new WaterPlace(stall.Water.Along, stall.Water.Aside, stall.Water.Turn)
                        : null;
                    var isRepair = !string.IsNullOrEmpty(rh.RepairStall) && (
                        string.Equals(stall.Track, rh.RepairStall, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(stall.LogicTrackId, rh.RepairStall, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(standId, rh.RepairStall, StringComparison.OrdinalIgnoreCase));
                    foreach (var kind in HoseKind.All)
                    {
                        site.ToBuild.Enqueue(() =>
                        {
                            if (track == null || track.curve == null)
                                return "a stall gone before its stand was built";
                            var curve = track.curve;
                            var share = Mathf.Clamp01(stall.Steam.Along / Mathf.Max(1f, curve.length));
                            var t = fromStart ? share : 1f - share;
                            var rail = curve.GetPointAt(t);
                            var outward = curve.GetPointAt(Mathf.Clamp01(fromStart ? t + 0.02f : t - 0.02f)) - rail;
                            var stand = BuildStandAt(kind, track, siteKey, standId, rail, outward, stall.Steam.Aside, stall.Steam.Turn,
                                $"{stall.Steam.Along:F1} m out", out var line, waterPlace);
                            Keep(stand, kind, site.Stands);
                            if (stand != null && kind == HoseKind.Water && (isRepair || hotWater))
                                line += MakeRepairStand(stand, standId);
                            return line;
                        });
                    }
                }
                Begin(site);
            }

            foreach (var shop in custom.Shops)
            {
                var siteKey = "shop " + shop.Id;
                if (Known(siteKey))
                    continue;
                var track = CustomMapSheds.ResolveTrack(shop.LogicTrackId, shop.TrackObject, shop.Track, shop.TrackStart);
                if (track == null || !AlongTrack(track, shop.Steam.Along, out var at, out _))
                    continue;
                var standId = FormattableString.Invariant($"{shop.Id} at {shop.Steam.Along:F1}");
                var waterPlace = shop.Water != null
                    ? (WaterPlace?)new WaterPlace(shop.Water.Along, shop.Water.Aside, shop.Water.Turn)
                    : null;
                var isRepair = shop.Repair ?? !custom.HasRoundhouseInArea(shop.Area);
                var site = new Site(siteKey, $"Custom map shed stands at shop '{shop.Id}'", at);
                var hotWater = Main.Session.HotWaterStands;
                foreach (var kind in HoseKind.All)
                {
                    site.ToBuild.Enqueue(() =>
                    {
                        if (track == null || !AlongTrack(track, shop.Steam.Along, out var rail, out var forward))
                            return "its track gone before its stand was built";
                        var stand = BuildStandAt(kind, track, siteKey, standId, rail, forward, shop.Steam.Aside, shop.Steam.Turn,
                            $"{shop.Steam.Along:F1} m along", out var line, waterPlace);
                        Keep(stand, kind, site.Stands);
                        if (stand != null && kind == HoseKind.Water && (isRepair || hotWater))
                            line += MakeRepairStand(stand, standId);
                        return line;
                    });
                }
                Begin(site);
            }
        }

        private static IEnumerable<(string Key, RailTrack Track, float Along, int Side)> CustomSupplyAnchors(CustomMapShedManifest custom)
        {
            foreach (var rh in custom.Roundhouses)
            {
                var stall = rh.Stalls.FirstOrDefault(s =>
                    !string.IsNullOrEmpty(rh.RepairStall) && (
                        string.Equals(s.Track, rh.RepairStall, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(s.LogicTrackId, rh.RepairStall, StringComparison.OrdinalIgnoreCase)))
                    ?? rh.Stalls.FirstOrDefault();
                if (stall == null)
                    continue;
                var track = CustomMapSheds.ResolveTrack(stall.LogicTrackId, stall.TrackObject, stall.Track, stall.TrackStart);
                var pts = track?.GetKinkedPointSet()?.points;
                if (pts == null || pts.Length < 2)
                    continue;
                var fromStart = !string.Equals(stall.DeckEnd, "end", StringComparison.OrdinalIgnoreCase);
                var span = (float)pts[pts.Length - 1].span;
                var along = fromStart ? stall.Steam.Along : span - stall.Steam.Along;
                var side = (stall.Steam.Aside >= 0f ? 1 : -1) * (fromStart ? 1 : -1);
                yield return (rh.Id, track, along, side);
            }
            foreach (var shop in custom.Shops)
            {
                var track = CustomMapSheds.ResolveTrack(shop.LogicTrackId, shop.TrackObject, shop.Track, shop.TrackStart);
                if (track != null)
                    yield return ("shop " + shop.Id, track, shop.Steam.Along, shop.Steam.Aside >= 0f ? 1 : -1);
            }
        }

        // A stand for a hose of kind beside a track at the rail point rail,
        // facing along it (toward outward), aside m to its right (to its left
        // when negative, the stand turned about so its spare hose lies away
        // from the track), turned turn degrees more; a water stand beside
        // where the steam stand is.
        private static GameObject BuildStandAt(HoseKind kind, RailTrack track, string site, string id, Vector3 rail, Vector3 outward, float aside, float turn, string along, out string line, WaterPlace? waterOverride = null)
        {
            outward = Vector3.ProjectOnPlane(outward, Vector3.up).normalized;
            if (outward.sqrMagnitude < 1e-6f)
            {
                line = $"'{id}': no direction along it";
                return null;
            }
            var right = Vector3.Cross(Vector3.up, outward).normalized;
            var footAt = rail + right * aside;
            // The stand's branch runs out along the track, its plug side to
            // it, its coil away from it.
            var facing = Quaternion.AngleAxis(turn, Vector3.up) * Quaternion.LookRotation(aside >= 0f ? outward : -outward, Vector3.up);
            if (kind == HoseKind.Water)
            {
                var place = waterOverride ?? WaterFor(site, id);
                footAt += facing * new Vector3(place.Aside, 0f, place.Along);
                facing = Quaternion.AngleAxis(place.Turn, Vector3.up) * facing;
            }
            var floor = Floor(footAt);
            var basePoint = new Vector3(footAt.x, (floor ?? rail.y - FloorUnderRail) + OverFloor, footAt.z);

            var stand = new GameObject(StandName + id + kind.Key);
            stand.transform.SetParent(WorldMover.OriginShiftParent, false);
            // The stand's frame: its riser's foot at the base point.
            stand.transform.SetPositionAndRotation(basePoint - facing * RiserFoot, facing);
            var frame = stand.transform;

            var length = kind.Length;
            var ropeFloor = RopeFloor(frame, basePoint.y - OverFloor);
            var hose = ShedHoses.Build(kind, track, frame, new Pose(frame.position, frame.rotation), ropeFloor, length);
            var valveAt = ValveStem;
            var wheel = hose != null ? PlaceWheel(frame, valveAt, kind.Valve) : null;
            var blows = false;
            if (hose != null && wheel != null)
            {
                Valves[hose.plug] = wheel;
                // Steam from a blower line's open end, water from a water hose's.
                blows = kind == HoseKind.BlowerLine ? HoseSteam.Fit(hose) : HoseWater.Fit(hose);
            }
            if (hose != null)
                ShedNet.Register(id + kind.Key, hose, wheel);
            var world = basePoint - WorldMover.currentMove;
            line = $"'{id}' at ({world.x:F1}, {world.y:F1}, {world.z:F1}), {along}, {aside:F2} m aside" +
                   (hose != null ? $", its {kind.Name} {length:F0} m" : ", no hose (none to copy)") +
                   (wheel != null ? ", its valve" : ", no valve wheel (no S282 cab to copy it from)") +
                   (wheel != null && !blows ? $", nothing from its open end (no effects bundle)" : "");
            return stand;
        }

        // The valve's handwheel on top of it, facing up: a copy of the S282's
        // blower valve, its keys and its cab port left behind, read for the
        // shed steam it lets through. Null without the S282's cab.
        private static Transform PlaceWheel(Transform frame, Vector3 at, string name) =>
            PlaceWheel(frame, at, name, Vector3.down, Vector3.forward);

        // A handwheel at at, facing out against into (both in the stand's
        // frame), its spokes' up toward up.
        private static Transform PlaceWheel(Transform frame, Vector3 at, string name, Vector3 into, Vector3 up)
        {
            if (!Globals.G.Types.TryGetLivery(WheelLivery, out var livery) || livery.interiorPrefab == null)
                return null;
            var source = livery.interiorPrefab.transform.Find(WheelValve);
            var sourceControl = source != null ? source.Find(WheelControl) : null;
            if (sourceControl == null)
                return null;
            var holder = new GameObject("RealisticFiring valve (being built)");
            holder.SetActive(false);
            var valve = Object.Instantiate(source.gameObject, holder.transform, false).transform;
            CopiedMaterials.Own(valve.gameObject);
            valve.name = "shed steam valve";
            var control = valve.Find(WheelControl);
            var body = valve.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            foreach (var input in control.GetComponents<MonoBehaviour>()
                         .Where(c => c != null && (StokerCab.InputComponents.Contains(c.GetType().Name) || c is InteractablePortFeeder)).ToList())
                Object.DestroyImmediate(input);
            // The wheel faces up, turning about the stem: its z down into the valve.
            var turned = Quaternion.LookRotation(frame.TransformDirection(into), frame.TransformDirection(up));
            valve.rotation = turned * Quaternion.Inverse(control.localRotation);
            valve.position += frame.TransformPoint(at) - control.position;
            valve.SetParent(frame, true);
            valve.localScale *= WheelScale;
            // The control the game builds as it wakes may set its layers:
            // they are set after, and kept so (WorldLayer).
            valve.gameObject.AddComponent<WorldLayer>();
            valve.position += frame.TransformPoint(at) - control.position;
            Object.Destroy(holder);
            control.gameObject.AddComponent<HoverName>().Text = name;
            return control;
        }
    }

    /// <summary>A service station's pit stop coming on: <see cref="ShedStands.PitStopSeen"/>.</summary>
    [HarmonyPatch(typeof(PitStop), "OnEnable")]
    internal static class PitStopSeenPatch
    {
        private static void Postfix(PitStop __instance) => ShedStands.PitStopSeen(__instance);
    }
}
