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
        // The samples are filed by this size of square, m, at least the reach across.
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

        /// <summary>The roof over the stack now, or null in the open.</summary>
        public Sample? OverStack { get; private set; }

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
            if (sampled && Flat(point - lastPoint).sqrMagnitude < Spacing * Spacing)
                return;
            sampled = true;
            lastPoint = point;
            OverStack = null;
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
                if (FindsHalls)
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
            Add(sample);
            OverStack = sample;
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
            roof = default;
            if (count == 0)
                return false;
            var x = Mathf.FloorToInt(position.x / Cell);
            var z = Mathf.FloorToInt(position.z / Cell);
            var best = float.PositiveInfinity;
            for (var dx = -1; dx <= 1; dx++)
            for (var dz = -1; dz <= 1; dz++)
            {
                if (!cells.TryGetValue(Key(x + dx, z + dz), out var list))
                    continue;
                foreach (var index in list)
                {
                    var sample = ring[index];
                    var offset = position - sample.Point;
                    var along = Mathf.Abs(Vector3.Dot(offset, sample.Along));
                    if (along > AlongReach || along >= best || Mathf.Abs(Vector3.Dot(offset, sample.Across)) > AcrossReach)
                        continue;
                    best = along;
                    roof = sample;
                }
            }
            return best < float.PositiveInfinity;
        }

        private void Add(Sample sample)
        {
            if (count == MostSamples)
                Drop();
            var index = (oldest + count) % MostSamples;
            ring[index] = sample;
            count++;
            var key = KeyOf(sample.Point);
            if (!cells.TryGetValue(key, out var list))
                cells[key] = list = new List<int>(4);
            list.Add(index);
        }

        private void Drop()
        {
            var key = KeyOf(ring[oldest].Point);
            if (cells.TryGetValue(key, out var list))
            {
                list.Remove(oldest);
                if (list.Count == 0)
                    cells.Remove(key);
            }
            oldest = (oldest + 1) % MostSamples;
            count--;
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
