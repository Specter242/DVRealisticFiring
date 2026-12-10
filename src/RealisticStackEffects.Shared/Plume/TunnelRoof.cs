using System.Collections.Generic;
using RealisticStackEffects.Core;
using UnityEngine;

namespace RealisticStackEffects
{
 internal sealed class TunnelRoof
    {
        /// <summary>Whether roofs the game keeps no record of are looked for (checks compare the cost).</summary>
        public static bool FindsHalls = true;

        // The hall's grid: cells this wide, this many each side of the stack,
        // mapped again once the stack is this far from its middle; looked up
        // this far over the stack's mouth, at buildings only.
        private const float HallCell = 3f;
        private const int HallHalf = 4;
        private const float HallRemap = 6f;
        private const float HallLook = 30f;
        private const int HallMask = 1 << 0;

        /// <summary>A roof mapped round the stack, in the smoke's space.</summary>
        private sealed class Hall
        {
            public Vector3 Middle;
            public Vector3 Along;
            public Vector3 Across;
            public Vector3 Up;
            public float RailLevel;
            // The roof's point over each cell, in the smoke's space; NaN in the open.
            public readonly Vector3[] Roof = new Vector3[(2 * HallHalf + 1) * (2 * HallHalf + 1)];
            public float Time;
            public int Roofed;
        }

        private Hall hall, lastHall;
        private Vector3 hallWorldMiddle;

        /// <summary>Rays cast looking for roofs since the count was last taken (for checks).</summary>
        public static int RaysCast;
        // A sample every this far the stack travels, m; found from this far
        // along it and this far across.
        private const float Spacing = 2f;
        private const float AlongReach = 0.75f * Spacing;
        private const float AcrossReach = TunnelSmoke.HalfWidth + 3f;
        // The samples are filed by this size of square, m, at least the reach
        // across, each in its own square and the eight round it, so a spot
        // looks in its own only.
        private const float Cell = 6f;
        private const int MostSamples = 4096;
        // A ceiling higher than this over the rail is no tunnel's, m.
        private const float HighestRoof = 30f;

        public struct Sample
        {
            /// <summary>Over the track under the stack, at the roof's height, in the smoke's space.</summary>
            public Vector3 Point;
            /// <summary>Along the track and across it, level, in the smoke's space.</summary>
            public Vector3 Along;
            public Vector3 Across;
            /// <summary>The roof's height above the rail, m.</summary>
            public float Height;
            public float Time;
            /// <summary>A hall's roof, found by looking up: no walls, and the stack's place under it.</summary>
            public bool Hall;
            public Vector3 Middle;
        }

        private readonly Sample[] ring = new Sample[MostSamples];
        private int oldest;
        private int count;
        private readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();
        private Vector3 lastPoint;
        private bool sampled;

        // How far the tunnel's roof over the stack runs on along the track
        // each way, m, looked for this far at most.
        private const float RunLook = 120f;
        private float runAhead, runBehind;
        // The run is sampled again each time the stack has gone this far, m,
        // and standing, as often as this, s, so its samples are not forgotten.
        private const float RunStep = 10f;
        private const float RunEvery = 20f;
        private Vector3 runFrom;
        private float runAt = float.NegativeInfinity;
        private RailTrack runTrack;

        private readonly bool findsHalls;

        /// <param name="halls">Whether to look for halls' roofs too (<see cref="FindsHalls"/>).</param>
        public TunnelRoof(bool halls = true) => findsHalls = halls;

        /// <summary>The roof over the stack now, or null in the open.</summary>
        public Sample? OverStack { get; private set; }

        /// <summary>Whether any tunnel or hall roof sample currently exists.</summary>
        public bool HasAny => count > 0 || hall != null || lastHall != null || OverStack.HasValue;

        /// <summary>
        /// Samples the roof over the stack at <paramref name="stack"/> (world)
        /// when it has moved on, in <paramref name="space"/>'s simulation
        /// space, and forgets samples older than <paramref name="keep"/> s.
        /// </summary>
        public void Follow(TrainCar car, Vector3 stack, ParticleSystem space, float keep)
        {
            var now = Time.time;
            while (count > 0 && now - ring[oldest].Time > keep)
                Drop();
            // A hall is kept while the stack stands under it, and its smoke's life after.
            if (hall != null && OverStack is Sample standing && standing.Hall)
                hall.Time = now;
            if (hall != null && now - hall.Time > keep)
                hall = null;
            var point = ChimneyPlume.SimulationPoint(space, stack);
            var moved = !sampled || Flat(point - lastPoint).sqrMagnitude >= Spacing * Spacing;
            if (!moved && !(OverStack is Sample stood && !stood.Hall && now - runAt > RunEvery))
                return;
            if (moved)
            {
                sampled = true;
                lastPoint = point;
                OverStack = null;
            }
            if (lastHall != null && now - lastHall.Time > keep)
                lastHall = null;

            var bogie = car != null && car.Bogies != null && car.Bogies.Length > 0 ? car.FrontBogie : null;
            if (bogie == null || bogie.track == null || bogie.traveller == null)
                return;
            // The ceiling at the stack's own place on the track, ahead of or
            // behind the bogie, so the roof starts and ends at the portals.
            var rail = bogie.transform.position;
            var forward = bogie.traveller.worldForward;
            var span = (float)bogie.traveller.Span + Vector3.Dot(stack - rail, forward);
            var height = bogie.track.SampleCeilingHeight(span);
            if (!(height > 0f && height < HighestRoof))
            {
                if (moved && FindsHalls && findsHalls)
                    FollowHall(stack, rail, forward, space, now);
                return;
            }

            var along = Flat(Direction(space, forward)).normalized;
            if (along.sqrMagnitude < 0.5f)
                return;
            var roof = ChimneyPlume.SimulationPoint(space, new Vector3(stack.x, rail.y + height, stack.z));
            var sample = new Sample
            {
                Point = roof,
                Along = along,
                Across = Vector3.Cross(Vector3.up, along),
                Height = height,
                Time = now,
            };
            if (moved)
            {
                Add(sample);
                OverStack = sample;
                runAhead = Run(bogie.track, span, 1f);
                runBehind = Run(bogie.track, span, -1f);
            }
            if (bogie.track == runTrack && now - runAt <= RunEvery && Flat(point - runFrom).sqrMagnitude < RunStep * RunStep)
                return;
            runTrack = bogie.track;
            runAt = now;
            runFrom = point;
            SampleRun(bogie.track, span, forward, space, now);
        }

        // The roof along the run, where no sample is yet; those that are, kept.
        private void SampleRun(RailTrack track, float span, Vector3 forward, ParticleSystem space, float now)
        {
            var points = track.GetKinkedPointSet().points;
            if (points == null || points.Length < 2)
                return;
            var from = span - runBehind;
            var to = span + runAhead;
            var i = 0;
            for (var at = from; at <= to; at += Spacing)
            {
                while (i < points.Length - 2 && points[i + 1].span < at)
                    i++;
                var a = (Vector3)points[i].position;
                var b = (Vector3)points[i + 1].position;
                var length = (float)(points[i + 1].span - points[i].span);
                var rail = Vector3.Lerp(a, b, length > 0f ? (at - (float)points[i].span) / length : 0f) + WorldMover.currentMove;
                var height = track.SampleCeilingHeight(at);
                var way = Flat(Direction(space, b - a)).normalized;
                if (!(height > 0f && height < HighestRoof) || way.sqrMagnitude < 0.5f)
                    continue;
                // The same way along as the stack's own samples.
                if (Vector3.Dot(way, Flat(Direction(space, forward))) < 0f)
                    way = -way;
                var roof = ChimneyPlume.SimulationPoint(space, rail + Vector3.up * height);
                var there = Find(roof, 0.5f * Spacing);
                if (there >= 0)
                {
                    // Kept: moved to the newest end, so the ring stays in
                    // time order (refreshed in place, it held back the
                    // forgetting of the stale ones behind it).
                    Renew(there, now);
                    continue;
                }
                Add(new Sample { Point = roof, Along = way, Across = Vector3.Cross(Vector3.up, way), Height = height, Time = now });
            }
        }

        // How far a tunnel's roof runs on from a spot on the track, m: to the
        // portal, the track's end, or as far as is looked.
        private static float Run(RailTrack track, float span, float way)
        {
            var end = (float)track.GetKinkedPointSet().span;
            var run = 0f;
            while (run < RunLook)
            {
                var at = span + way * (run + Spacing);
                if (at < 0f || at > end)
                    break;
                var height = track.SampleCeilingHeight(at);
                if (!(height > 0f && height < HighestRoof))
                    break;
                run += Spacing;
            }
            return run;
        }

        /// <summary>
        /// Whether a spot in the smoke's space is inside a tunnel (not a
        /// hall): under a sample, or where the roof over the stack runs on,
        /// which the stack itself has not been (or was long ago).
        /// </summary>
        public bool InBore(Vector3 position)
        {
            if (TryFind(position, out var roof))
                return !roof.Hall;
            return RunsOver(position);
        }

        /// <summary>Whether the tunnel's roof over the stack runs on over a spot no sample was found for.</summary>
        public bool RunsOver(Vector3 position)
        {
            if (!(OverStack is Sample over) || over.Hall)
                return false;
            var offset = position - over.Point;
            var along = Vector3.Dot(offset, over.Along);
            return along <= runAhead + AlongReach && along >= -runBehind - AlongReach
                   && Mathf.Abs(Vector3.Dot(offset, over.Across)) <= AcrossReach;
        }

        // Under a building the game keeps no ceiling for: the roof over the
        // stack, and the hall's mapped round it when it is new or the stack
        // has gone on from its middle.
        private void FollowHall(Vector3 stack, Vector3 rail, Vector3 forward, ParticleSystem space, float now)
        {
            RaysCast++;
            if (!Physics.Raycast(stack, Vector3.up, out var over, HallLook, HallMask, QueryTriggerInteraction.Ignore)
                || over.point.y - rail.y >= HighestRoof)
                return;
            if (hall == null || Flat(stack - hallWorldMiddle).sqrMagnitude > HallRemap * HallRemap)
            {
                lastHall = hall;
                hall = MapHall(stack, rail, forward, space, now);
                hallWorldMiddle = stack;
            }
            hall.Time = now;
            if (FindHall(hall, ChimneyPlume.SimulationPoint(space, stack), out var sample))
                OverStack = sample;
        }

        private static Hall MapHall(Vector3 stack, Vector3 rail, Vector3 forward, ParticleSystem space, float now)
        {
            var alongWorld = Flat(forward).normalized;
            if (alongWorld.sqrMagnitude < 0.5f)
                alongWorld = Vector3.forward;
            var acrossWorld = Vector3.Cross(Vector3.up, alongWorld);
            var mapped = new Hall
            {
                Middle = ChimneyPlume.SimulationPoint(space, stack),
                Along = Direction(space, alongWorld).normalized,
                Across = Direction(space, acrossWorld).normalized,
                Up = Direction(space, Vector3.up).normalized,
                Time = now,
            };
            mapped.RailLevel = Vector3.Dot(ChimneyPlume.SimulationPoint(space, rail), mapped.Up);
            var side = 2 * HallHalf + 1;
            for (var i = -HallHalf; i <= HallHalf; i++)
            for (var j = -HallHalf; j <= HallHalf; j++)
            {
                RaysCast++;
                var from = stack + alongWorld * (i * HallCell) + acrossWorld * (j * HallCell);
                var index = (i + HallHalf) * side + (j + HallHalf);
                if (Physics.Raycast(from, Vector3.up, out var hit, HallLook, HallMask, QueryTriggerInteraction.Ignore)
                    && hit.point.y - rail.y < HighestRoof)
                {
                    mapped.Roof[index] = ChimneyPlume.SimulationPoint(space, hit.point);
                    mapped.Roofed++;
                }
                else
                    mapped.Roof[index] = new Vector3(float.NaN, float.NaN, float.NaN);
            }
            return mapped;
        }

        // The hall's roof over a spot in the smoke's space, by its cell.
        private static bool FindHall(Hall h, Vector3 position, out Sample roof)
        {
            roof = default;
            if (h == null || h.Roofed == 0)
                return false;
            var offset = position - h.Middle;
            var i = Mathf.RoundToInt(Vector3.Dot(offset, h.Along) / HallCell);
            var j = Mathf.RoundToInt(Vector3.Dot(offset, h.Across) / HallCell);
            if (i < -HallHalf || i > HallHalf || j < -HallHalf || j > HallHalf)
                return false;
            var point = h.Roof[(i + HallHalf) * (2 * HallHalf + 1) + (j + HallHalf)];
            if (float.IsNaN(point.x))
                return false;
            roof = new Sample
            {
                Point = point,
                Along = h.Along,
                Across = h.Across,
                Height = Vector3.Dot(point, h.Up) - h.RailLevel,
                Time = h.Time,
                Hall = true,
                Middle = h.Middle,
            };
            return true;
        }

        /// <summary>The roof over <paramref name="position"/>, in the smoke's space; false in the open.</summary>
        public bool TryFind(Vector3 position, out Sample roof)
        {
            if (FindsHalls && (FindHall(hall, position, out roof) || FindHall(lastHall, position, out roof)))
                return true;
            var found = Find(position, AlongReach);
            roof = found >= 0 ? ring[found] : default;
            return found >= 0;
        }

        // The nearest sample along the track to a spot, within this far along it, or -1.
        private int Find(Vector3 position, float reach)
        {
            if (count == 0)
                return -1;
            if (!cells.TryGetValue(KeyOf(position), out var list))
                return -1;
            var found = -1;
            var best = float.PositiveInfinity;
            for (var i = 0; i < list.Count; i++)
            {
                var index = list[i];
                ref var sample = ref ring[index];
                var x = position.x - sample.Point.x;
                var y = position.y - sample.Point.y;
                var z = position.z - sample.Point.z;
                var along = Mathf.Abs(x * sample.Along.x + y * sample.Along.y + z * sample.Along.z);
                if (along > reach || along >= best
                    || Mathf.Abs(x * sample.Across.x + y * sample.Across.y + z * sample.Across.z) > AcrossReach)
                    continue;
                best = along;
                found = index;
            }
            return found;
        }

        private void Add(Sample sample)
        {
            if (count == MostSamples)
                Drop();
            var index = (oldest + count) % MostSamples;
            ring[index] = sample;
            count++;
            var x = Mathf.FloorToInt(sample.Point.x / Cell);
            var z = Mathf.FloorToInt(sample.Point.z / Cell);
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                var key = Key(x + dx, z + dz);
                if (!cells.TryGetValue(key, out var list))
                    cells[key] = list = new List<int>(12);
                list.Add(index);
            }
        }

        private void Drop()
        {
            Unfile(oldest);
            oldest = (oldest + 1) % MostSamples;
            count--;
        }

        // A sample seen again at now: the newest already, its time set;
        // otherwise its slot left empty (no longer found, forgotten as the
        // oldest) and it is added again as the newest.
        private void Renew(int index, float now)
        {
            if (index == (oldest + count - 1) % MostSamples)
            {
                ring[index].Time = now;
                return;
            }
            var sample = ring[index];
            Unfile(index);
            ring[index].Time = float.NegativeInfinity;
            sample.Time = now;
            Add(sample);
        }

        // A slot no longer found by its place.
        private void Unfile(int index)
        {
            var x = Mathf.FloorToInt(ring[index].Point.x / Cell);
            var z = Mathf.FloorToInt(ring[index].Point.z / Cell);
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                var key = Key(x + dx, z + dz);
                if (!cells.TryGetValue(key, out var list))
                    continue;
                list.Remove(index);
                if (list.Count == 0)
                    cells.Remove(key);
            }
        }

        private static long KeyOf(Vector3 point) => Key(Mathf.FloorToInt(point.x / Cell), Mathf.FloorToInt(point.z / Cell));

        private static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static Vector3 Direction(ParticleSystem system, Vector3 world)
        {
            var main = system.main;
            switch (main.simulationSpace)
            {
                case ParticleSystemSimulationSpace.Local:
                    return system.transform.InverseTransformDirection(world);
                case ParticleSystemSimulationSpace.Custom when main.customSimulationSpace != null:
                    return main.customSimulationSpace.InverseTransformDirection(world);
                default:
                    return world;
            }
        }
    }
}
