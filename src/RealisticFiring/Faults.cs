using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace RealisticFiring
{
    /// <summary>
    /// Where the mod's contained failures are counted (audit 2026-11-09). A
    /// step that throws inside the game's sim loop stops every component
    /// after it on that car and writes a stack trace each frame; contained,
    /// it is skipped and tried again, the first failure of each kind at each
    /// place is logged whole, the place announced once, and later ones are
    /// counted and summed up once a minute.
    /// </summary>
    internal static class Faults
    {
        private sealed class Seen
        {
            public string Place;
            public string Where;
            public string Kind;
            public int Count;
            public long NextLog;
        }

        // How often a place that keeps failing is summed up in the log, ms.
        private const long Every = 60_000;
        // No more notices than this in a session: the log has the rest.
        private const int MostNotices = 3;

        // By place and the exception's type: a second, different failure at a place was only counted, its trace never
        // logged (#446).
        private static readonly Dictionary<(string Place, Type Kind), Seen> ByPlace = new Dictionary<(string, Type), Seen>();
        private static readonly Stopwatch Clock = Stopwatch.StartNew();

        /// <summary>How many distinct places have failed this session.</summary>
        internal static int Places => ByPlace.Values.Select(s => s.Place).Distinct().Count();

        /// <summary>How often <paramref name="place"/> has failed this session.</summary>
        internal static int CountAt(string place) => ByPlace.Values.Where(s => s.Place == place).Sum(s => s.Count);

        /// <summary>A line for each failure, for a bug report: where, what, and how often.</summary>
        internal static string Summary() => string.Join("\n", ByPlace.Values.Select(s => $"  {s.Where}: {s.Kind}, {s.Count} times"));

        /// <summary>Notes a contained failure at <paramref name="place"/>, on <paramref name="car"/> where known.</summary>
        public static void Report(string place, TrainCar car, Exception e) => ReportFor(place, () => car, e);

        /// <summary>As <see cref="Report"/>, <paramref name="find"/> asked for the car only for what is logged: a step can fail every tick.</summary>
        public static void ReportFor(string place, Func<TrainCar> find, Exception e)
        {
            var now = Clock.ElapsedMilliseconds;
            var key = (place, e.GetType());
            if (!ByPlace.TryGetValue(key, out var seen))
            {
                var known = ByPlace.Values.Any(s => s.Place == place);
                var where = Where(place, find);
                ByPlace[key] = new Seen { Place = place, Where = where, Kind = KindOf(e), Count = 1, NextLog = now + Every };
                Main.Mod?.Logger.LogException($"{where} failed and was skipped; it is tried again, and further failures there are counted, not logged each time", e);
                if (!known && Places <= MostNotices)
                    FireController.Announce($"Realistic Firing: an error in {where}; it may misbehave. " +
                                            "For a bug report, press Copy bug report in this mod's settings, on the General page");
                return;
            }
            seen.Count++;
            if (now < seen.NextLog)
                return;
            seen.NextLog = now + Every;
            Main.Mod?.Logger.Error($"{Where(place, find)} has failed {seen.Count} times this session; the last: {e.GetType().Name}: {e.Message}");
        }

        // What it was, never its message: one from a file or another mod can name the player's folders, and the
        // report is pasted in public (#446). The log has the whole of it.
        private static string KindOf(Exception e)
        {
            var cause = e.GetBaseException();
            return cause == e ? e.GetType().Name : $"{e.GetType().Name} ({cause.GetType().Name})";
        }

        private static string Where(string place, Func<TrainCar> find)
        {
            string id = null;
            // A car being destroyed can throw on its own ID.
            try
            {
                var car = find?.Invoke();
                id = car != null ? car.ID : null;
            }
            catch (Exception) { }
            // Nor has one half built or half gone any: the game gives an empty one.
            return !string.IsNullOrEmpty(id) ? $"{id}: {place}" : place;
        }

        /// <summary>Forgets what failed: for the checks.</summary>
        internal static void Reset() => ByPlace.Clear();
    }
}
