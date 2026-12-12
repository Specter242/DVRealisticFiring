using System;
using System.Collections.Generic;
using System.Linq;
using DV.ThingTypes;
using RealisticFiring.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Shed
{
    /// <summary>
    /// The engine sheds of a custom map that brings no placements of its own
    /// (<see cref="CustomMapSheds"/>; tracker #292), found from the map: each
    /// turntable's dead-end tracks are its roundhouse's stalls, and each other
    /// track whose service station mends engines is a shop. A water column or
    /// coal stage alone is no shed; they stand out on the main line.
    /// </summary>
    internal static class FoundMapSheds
    {
        // Stalls shorter or longer than an engine house's are no stalls, m.
        private const float ShortestStall = 18f, LongestStall = 120f;
        // Out along a stall as the stock roundhouses' stands: 22 m, or 45 % of a shorter stall.
        private const float StallAlong = 22f, StallShare = 0.45f;
        // A station's marker is on its own track: the nearest within this, m.
        private const float StationOnTrack = 3f, StationOverTrack = 4f;
        // Along a shop's track from its station's marker, clear of its cabinets, m.
        private const float PastStation = 12f;
        // Tracks this near a shed's are kept clear of, m.
        private const float Near = 60f;

        private sealed class Line
        {
            public RailTrack Track;
            public string Id;
            public List<float> Heights;
            public List<(float X, float Z)> Points;
            public float MinX, MaxX, MinZ, MaxZ;

            public bool Reaches(float x, float z, float within) =>
                x > MinX - within && x < MaxX + within && z > MinZ - within && z < MaxZ + within;
        }

        /// <summary>The sheds found, in the same terms as a map's own file. Only once the world has loaded.</summary>
        internal static CustomMapShedManifest Find(string map)
        {
            if (!WorldStreamingInit.IsLoaded)
                return null;
            var lines = RailTrackRegistryBase.RailTracks.Select(Read).Where(l => l != null).ToList();
            var found = new CustomMapShedManifest { Format = CustomMapShedManifest.SupportedFormat, Map = map };
            var stalls = new HashSet<RailTrack>();
            var taken = new List<(float X, float Z, float Radius)>();
            var stations = RepairStations();

            foreach (var controller in Object.FindObjectsOfType<TurntableController>().Where(c => c != null && c.turntable != null)
                         .OrderBy(c => c.turntable.uniqueID, StringComparer.Ordinal))
            {
                var house = new CustomRoundhouseSpec { Id = "turntable " + controller.turntable.uniqueID, TurntableId = controller.turntable.uniqueID };
                foreach (var end in controller.turntable.trackEnds.Where(e => e != null && e.track != null).GroupBy(e => e.track).Select(g => g.First()))
                {
                    var line = lines.FirstOrDefault(l => l.Track == end.track);
                    if (line == null || !DeadEnd(end.track, end.isFirst))
                        continue;
                    var length = MapShedPlan.Length(line.Points);
                    if (length < ShortestStall || length > LongestStall)
                        continue;
                    stalls.Add(end.track);
                    var places = MapShedPlan.Stands(line.Points, !end.isFirst, Math.Min(StallAlong, StallShare * length), 1, Beside(lines, line), taken);
                    if (places == null)
                        continue;
                    house.Stalls.Add(new CustomStallSpec
                    {
                        Track = line.Id, LogicTrackId = line.Id, DeckEnd = end.isFirst ? "start" : "end",
                        Steam = new CustomStandOffset { Along = places.Value.Along, Aside = places.Value.Aside },
                        Water = new CustomStandOffset { Along = places.Value.Water },
                    });
                    if (house.RepairStall == null && stations.Any(s => On(line, s, out _)))
                        house.RepairStall = line.Id;
                }
                if (house.Stalls.Count == 0)
                    continue;
                house.RepairStall = house.RepairStall ?? house.Stalls[0].LogicTrackId;
                found.Roundhouses.Add(house);
            }

            foreach (var station in stations)
            {
                // Its own track: the nearest its marker stands on.
                Line line = null;
                var along = 0f;
                var best = float.PositiveInfinity;
                foreach (var l in lines)
                    if (On(l, station, out var at) && at.Off < best)
                        (line, along, best) = (l, at.Along, at.Off);
                if (line == null || stalls.Contains(line.Track) || found.Shops.Any(s => s.LogicTrackId == line.Id))
                    continue;
                var beside = Beside(lines, line);
                var places = MapShedPlan.Stands(line.Points, false, along + PastStation, 1, beside, taken)
                             ?? MapShedPlan.Stands(line.Points, false, along - PastStation, 1, beside, taken);
                if (places == null)
                    continue;
                found.Shops.Add(new CustomShopSpec
                {
                    Id = line.Id, Track = line.Id, LogicTrackId = line.Id, Repair = true,
                    Steam = new CustomStandOffset { Along = places.Value.Along, Aside = places.Value.Aside },
                    Water = new CustomStandOffset { Along = places.Value.Water },
                });
            }
            return found;
        }

        private static Line Read(RailTrack track)
        {
            var id = track != null ? track.LogicTrack()?.ID?.FullID : null;
            var points = id != null ? track.GetKinkedPointSet()?.points : null;
            if (points == null || points.Length < 2)
                return null;
            var line = new Line { Track = track, Id = id, Heights = points.Select(p => (float)p.position.y).ToList(),
                Points = points.Select(p => ((float)p.position.x, (float)p.position.z)).ToList() };
            line.MinX = line.Points.Min(p => p.X);
            line.MaxX = line.Points.Max(p => p.X);
            line.MinZ = line.Points.Min(p => p.Z);
            line.MaxZ = line.Points.Max(p => p.Z);
            return line;
        }

        // The other tracks near a shed's, every one that comes within Near of its ends' box.
        private static List<IReadOnlyList<(float X, float Z)>> Beside(List<Line> lines, Line own) => lines
            .Where(l => l != own && l.MinX < own.MaxX + Near && l.MaxX > own.MinX - Near && l.MinZ < own.MaxZ + Near && l.MaxZ > own.MinZ - Near)
            .Select(l => (IReadOnlyList<(float X, float Z)>)l.Points).ToList();

        // Whether a stall goes nowhere past its far end from the deck.
        private static bool DeadEnd(RailTrack track, bool deckAtStart)
        {
            var branch = deckAtStart ? track.GetOutBranch() : track.GetInBranch();
            return branch == null || branch.track == null;
        }

        private static bool On(Line line, List<Vector3> station, out (float Along, float Off) at)
        {
            at = (0f, float.PositiveInfinity);
            foreach (var point in station)
            {
                if (!line.Reaches(point.x, point.z, StationOnTrack))
                    continue;
                var near = MapShedPlan.Nearest(line.Points, point.x, point.z);
                // About level with the line there: not one on a bridge over it.
                var beside = 0;
                for (var i = 1; i < line.Points.Count; i++)
                    if (Flat(line.Points[i], point) < Flat(line.Points[beside], point))
                        beside = i;
                if (near.Off < at.Off && Mathf.Abs(point.y - line.Heights[beside]) <= StationOverTrack)
                    at = near;
            }
            return at.Off <= StationOnTrack;
        }

        private static float Flat((float X, float Z) a, Vector3 b) => (a.X - b.x) * (a.X - b.x) + (a.Z - b.z) * (a.Z - b.z);

        // The service stations that mend an engine's body, each as the places its marker may be, unshifted: its own
        // object's and its trigger's, which Mapify gives it apart. Asleep too, as the game keeps them until needed.
        private static List<List<Vector3>> RepairStations() =>
            Resources.FindObjectsOfTypeAll<PitStopStation>()
                .Where(s => s != null && s.gameObject.scene.IsValid() && s.pitstop != null && s.locoResourceModules != null
                            && (s.locoResourceModules.resourceModules ?? new LocoResourceModule[0])
                                .Any(m => m != null && m.resourceType == ResourceType.Car_DMG))
                .Select(s =>
                {
                    var pit = s.pitstop.transform;
                    return new[] { pit.position }
                        .Concat(s.pitstop.GetComponents<BoxCollider>().Select(b => pit.TransformPoint(b.center)))
                        .Select(p => p - WorldMover.currentMove).ToList();
                })
                .OrderBy(s => s[0].x).ThenBy(s => s[0].z).ToList();
    }
}
