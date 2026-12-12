using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Shed
{
    /// <summary>
    /// The engine sheds of the custom Mapify map being played: from the map's
    /// own <c>realistic-firing.json</c> where it has one, else found on the map
    /// (<see cref="FoundMapSheds"/>). Without a compile-time dependency on
    /// Mapify, and inactive on the game's own map.
    /// </summary>
    internal static class CustomMapSheds
    {
        private const float TrackStartToleranceMeters = 2.5f;
        private const float TurntablePivotToleranceMeters = 6.0f;

        private static readonly Type MapsType = AccessTools.TypeByName("Mapify.Map.Maps");
        private static readonly PropertyInfo IsDefaultMap = MapsType != null ? AccessTools.Property(MapsType, "IsDefaultMap") : null;
        private static readonly PropertyInfo LoadedMap = MapsType != null ? AccessTools.Property(MapsType, "LoadedMap") : null;
        // The map's name is asked for again this often: the ash pit's check asks every tick.
        private const float NameEvery = 1f;
        private static float nameAt = float.NegativeInfinity;
        private static string name;
        // A map without a file is looked over this often until a shed turns up, and this many times: its turntables
        // and stations wake with the world.
        private const float FindEvery = 15f;
        private const int FindTries = 4;
        private static float findAt;
        private static int findTries;
        private static bool resolved;
        private static string resolvedMap;
        private static CustomMapShedManifest current;

        /// <summary>The current custom map's sheds, its maker's or those found on it; null on the game's own map and until some are found.</summary>
        internal static CustomMapShedManifest Current
        {
            get
            {
                EnsureLoaded();
                if (current == null && resolvedMap != null)
                    FindOnMap();
                return current;
            }
        }

        /// <summary>Whether a non-default Mapify custom map is currently loaded.</summary>
        internal static bool IsCustomMapLoaded => !string.IsNullOrEmpty(LoadedMapName());

        /// <summary>Clears cached manifest state when the world changes or unloads.</summary>
        internal static void Reset()
        {
            resolved = false;
            resolvedMap = null;
            current = null;
            nameAt = float.NegativeInfinity;
            findAt = 0f;
            findTries = 0;
        }

        private static void FindOnMap()
        {
            if (findTries >= FindTries || Time.unscaledTime < findAt || !WorldStreamingInit.IsLoaded)
                return;
            findAt = Time.unscaledTime + FindEvery;
            findTries++;
            try
            {
                var found = FoundMapSheds.Find(resolvedMap);
                if (found != null && found.Roundhouses.Count + found.Shops.Count > 0)
                {
                    current = found;
                    Main.Mod?.Logger.Log($"Custom map '{resolvedMap}' has no {CustomMapShedManifest.FileName}; sheds found on it: " +
                        $"{string.Join(", ", found.Roundhouses.Select(h => $"{h.Id} ({h.Stalls.Count} stalls)").Concat(found.Shops.Select(s => "shop " + s.Id)))}");
                }
                else if (findTries == FindTries)
                    Main.Mod?.Logger.Log($"Custom map '{resolvedMap}' has no {CustomMapShedManifest.FileName}, and no engine shed found on it");
            }
            catch (Exception e)
            {
                findTries = FindTries;
                Main.Mod?.Logger.LogException($"Custom map '{resolvedMap}': finding its engine sheds failed", e);
            }
        }

        private static void EnsureLoaded()
        {
            var map = LoadedMapName();
            if (resolved && string.Equals(map, resolvedMap, StringComparison.Ordinal))
                return;

            resolved = true;
            resolvedMap = map;
            current = null;
            findAt = 0f;
            findTries = 0;

            if (string.IsNullOrEmpty(map))
                return;

            var checkedPaths = new List<string>();
            foreach (var candidate in CandidatePaths(map))
            {
                if (string.IsNullOrEmpty(candidate))
                    continue;
                checkedPaths.Add(candidate);
                if (!File.Exists(candidate))
                    continue;

                if (TryLoadCandidate(candidate, map, out var manifest))
                {
                    current = manifest;
                    Main.Mod?.Logger.Log(
                        $"Custom map manifest '{map}' loaded from {candidate}: " +
                        $"{manifest.Roundhouses.Count} roundhouse(s), {manifest.Shops.Count} shop(s), " +
                        $"{manifest.StartingSupplies.Count} starting supply site(s)");
                    return;
                }
            }

            // Fallback: scan sibling Mods/<dir>/realistic-firing.json when a map's
            // folder name differs from MapInfo.name and GetMapAsset returned nothing.
            foreach (var sibling in SiblingModManifests(checkedPaths))
            {
                if (TryLoadCandidate(sibling, map, out var manifest))
                {
                    current = manifest;
                    Main.Mod?.Logger.Log(
                        $"Custom map manifest '{map}' discovered at {sibling}: " +
                        $"{manifest.Roundhouses.Count} roundhouse(s), {manifest.Shops.Count} shop(s), " +
                        $"{manifest.StartingSupplies.Count} starting supply site(s)");
                    return;
                }
            }
        }

        private static bool TryLoadCandidate(string path, string expectedMap, out CustomMapShedManifest manifest)
        {
            manifest = null;
            try
            {
                var json = File.ReadAllText(path);
                // A locomotive maker's fit of the same file name is not for here.
                if (!CustomMapShedManifest.IsMaps(json))
                    return false;
                if (!CustomMapShedManifest.TryParse(json, out var parsed, out var error))
                {
                    Main.Mod?.Logger.Warning($"Custom map manifest {path} ignored: {error}");
                    return false;
                }
                if (!parsed.MatchesMap(expectedMap))
                    return false;
                manifest = parsed;
                return true;
            }
            catch (Exception e)
            {
                Main.Mod?.Logger.Warning($"Custom map manifest {path} could not be read: {e.Message}");
                return false;
            }
        }

        private static IEnumerable<string> CandidatePaths(string map)
        {
            var modPath = Main.Mod?.Path;
            if (!string.IsNullOrEmpty(modPath))
                yield return Path.Combine(Path.Combine(Path.Combine(modPath, "maps"), map), CustomMapShedManifest.FileName);

            var mapAsset = MapAsset(CustomMapShedManifest.FileName);
            if (!string.IsNullOrEmpty(mapAsset))
                yield return mapAsset;

            if (!string.IsNullOrEmpty(modPath))
            {
                var modsRoot = Directory.GetParent(modPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
                if (!string.IsNullOrEmpty(modsRoot))
                    yield return Path.Combine(Path.Combine(modsRoot, map), CustomMapShedManifest.FileName);
            }
        }

        private static IEnumerable<string> SiblingModManifests(List<string> alreadyChecked)
        {
            var modPath = Main.Mod?.Path;
            if (string.IsNullOrEmpty(modPath))
                yield break;
            var modsRoot = Directory.GetParent(modPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
            if (string.IsNullOrEmpty(modsRoot) || !Directory.Exists(modsRoot))
                yield break;

            var seen = new HashSet<string>(alreadyChecked, StringComparer.OrdinalIgnoreCase);
            string[] dirs;
            try { dirs = Directory.GetDirectories(modsRoot); }
            catch { yield break; }

            foreach (var dir in dirs)
            {
                var path = Path.Combine(dir, CustomMapShedManifest.FileName);
                if (seen.Add(path) && File.Exists(path))
                    yield return path;
            }
        }

        internal static string LoadedMapName()
        {
            if (IsDefaultMap == null || LoadedMap == null)
                return null;
            if (Time.unscaledTime < nameAt + NameEvery)
                return name;
            nameAt = Time.unscaledTime;
            return name = AskMapName();
        }

        private static string AskMapName()
        {
            try
            {
                if (IsDefaultMap.GetValue(null, null) as bool? != false)
                    return null;
                var info = LoadedMap.GetValue(null, null);
                return info?.GetType().GetField("name", BindingFlags.Public | BindingFlags.Instance)?.GetValue(info) as string;
            }
            catch
            {
                return null;
            }
        }

        private static string MapAsset(string fileName)
        {
            if (MapsType == null)
                return null;
            try
            {
                var method = AccessTools.Method(MapsType, "GetMapAsset", new[] { typeof(string), typeof(string) });
                return method?.Invoke(null, new object[] { fileName, null }) as string;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>Whether <paramref name="trackId"/> is a stall or shop track in the active custom map manifest.</summary>
        internal static bool IsShedTrackId(string trackId)
        {
            var manifest = Current;
            return manifest != null && manifest.IsShedTrackId(trackId);
        }

        /// <summary>Whether <paramref name="track"/> matches a stall or shop track in the active custom map manifest.</summary>
        internal static bool IsShedTrack(RailTrack track)
        {
            var manifest = Current;
            if (manifest == null || track == null)
                return false;
            var logicId = track.LogicTrack()?.ID?.FullID;
            if (!string.IsNullOrEmpty(logicId) && manifest.IsShedTrackId(logicId))
                return true;
            return !string.IsNullOrEmpty(track.name) && manifest.IsShedTrackId(track.name);
        }

        /// <summary>
        /// Resolves a manifest track entry in priority order: exact logic track ID,
        /// exact GameObject/track name (with or without <c>[#] </c>), then closest
        /// <see cref="RailTrack"/> whose unshifted start matches <paramref name="trackStart"/>.
        /// </summary>
        internal static RailTrack ResolveTrack(string logicTrackId, string trackObject, string trackName, ManifestVec3 trackStart)
        {
            var all = RailTrackRegistryBase.RailTracks;
            if (all == null)
                return null;

            if (!string.IsNullOrEmpty(logicTrackId))
            {
                foreach (var t in all)
                {
                    if (t == null) continue;
                    var full = t.LogicTrack()?.ID?.FullID;
                    if (string.Equals(full, logicTrackId, StringComparison.OrdinalIgnoreCase))
                        return t;
                }
            }

            var wantedObject = CustomMapShedManifest.NormalizeTrackName(trackObject);
            var wantedName = CustomMapShedManifest.NormalizeTrackName(trackName);
            if (wantedObject.Length > 0 || wantedName.Length > 0)
            {
                foreach (var t in all)
                {
                    if (t == null || string.IsNullOrEmpty(t.name)) continue;
                    var norm = CustomMapShedManifest.NormalizeTrackName(t.name);
                    if ((wantedObject.Length > 0 && string.Equals(norm, wantedObject, StringComparison.OrdinalIgnoreCase))
                        || (wantedName.Length > 0 && string.Equals(norm, wantedName, StringComparison.OrdinalIgnoreCase)))
                        return t;
                }
            }

            if (trackStart.HasValue)
            {
                var target = new Vector3(trackStart.X, trackStart.Y, trackStart.Z);
                RailTrack best = null;
                var bestSqr = TrackStartToleranceMeters * TrackStartToleranceMeters;
                foreach (var t in all)
                {
                    if (t == null) continue;
                    var pts = t.GetKinkedPointSet()?.points;
                    if (pts == null || pts.Length == 0) continue;
                    var p0 = (Vector3)pts[0].position;
                    var sqr = (p0 - target).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = t;
                    }
                }
                if (best != null)
                    return best;
            }

            return null;
        }

        /// <summary>
        /// Resolves a custom roundhouse's <see cref="TurntableController"/> by ID,
        /// GameObject name, or unshifted deck-center proximity to <paramref name="spec"/>'s pivot.
        /// </summary>
        internal static TurntableController ResolveTurntable(CustomRoundhouseSpec spec, TurntableController[] controllers)
        {
            if (spec == null || controllers == null || controllers.Length == 0)
                return null;

            if (!string.IsNullOrEmpty(spec.TurntableId))
            {
                foreach (var c in controllers)
                {
                    if (c == null) continue;
                    var uid = c.turntable != null ? c.turntable.uniqueID : null;
                    if (string.Equals(uid, spec.TurntableId, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(c.name, spec.TurntableId, StringComparison.OrdinalIgnoreCase))
                        return c;
                }
            }

            if (spec.Pivot.HasValue)
            {
                var target = new Vector3(spec.Pivot.X, spec.Pivot.Y, spec.Pivot.Z);
                TurntableController best = null;
                var bestSqr = TurntablePivotToleranceMeters * TurntablePivotToleranceMeters;
                foreach (var c in controllers)
                {
                    if (c == null) continue;
                    var deck = c.turntable != null ? c.turntable.Track : null;
                    var center = deck != null && deck.curve != null ? deck.curve.GetPointAt(0.5f) : c.transform.position;
                    var unshifted = center - WorldMover.currentMove;
                    var sqr = (unshifted - target).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = c;
                    }
                }
                return best;
            }

            return null;
        }
    }
}
