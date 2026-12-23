using System;

namespace RealisticFiring.Core
{
    /// <summary>
    /// A VR shovel blade's motion over the last moments of its swing. The game
    /// takes the whole shovelful as the blade touches the door, by when an arm
    /// is already slowing, so the coal leaves with the swing's fastest forward
    /// motion of the last <see cref="Window"/>. Positions are in m, in a frame
    /// that moves with the player.
    /// </summary>
    public sealed class ShovelSwing
    {
        /// <summary>How far back the coal's speed is taken from, s.</summary>
        public const float Window = 0.15f;

        // Tracking noise is smoothed over about this long, s.
        private const float Smoothing = 0.03f;
        // A longer gap between frames, s, or a faster blade, m/s, is a hitch or lost tracking, not a swing.
        private const float LongestGap = 0.12f;
        private const float FastestBlade = 12f;

        private readonly (float Time, CarPoint Velocity)[] samples = new (float, CarPoint)[32];
        private int next, count;
        private bool tracked;
        private float lastTime;
        private CarPoint last, velocity;

        /// <summary>Forgets the swing: the shovel was let go, or stepped away with its player.</summary>
        public void Reset()
        {
            tracked = false;
            count = 0;
            velocity = default;
        }

        /// <summary>Takes the blade's place this frame; a second call in one frame changes nothing.</summary>
        public void Track(float now, CarPoint blade)
        {
            var dt = now - lastTime;
            if (tracked && dt == 0f)
                return;
            var step = blade - last;
            var fair = tracked && dt > 0f && dt <= LongestGap && LengthSquared(step) <= FastestBlade * FastestBlade * dt * dt;
            if (!fair)
                Reset();
            else
            {
                var blend = 1f - (float)Math.Exp(-dt / Smoothing);
                velocity = new CarPoint(velocity.X + blend * (step.X / dt - velocity.X),
                    velocity.Y + blend * (step.Y / dt - velocity.Y), velocity.Z + blend * (step.Z / dt - velocity.Z));
                samples[next] = (now, velocity);
                next = (next + 1) % samples.Length;
                count = Math.Min(count + 1, samples.Length);
            }
            tracked = true;
            last = blade;
            lastTime = now;
        }

        /// <summary>The blade's velocity, m/s, when it last moved fastest along <paramref name="forward"/>; zero without a swing.</summary>
        public CarPoint Release(CarPoint forward)
        {
            var best = default(CarPoint);
            var fastest = 0f;
            for (var i = 0; i < count; i++)
            {
                var (time, v) = samples[i];
                var along = v.X * forward.X + v.Y * forward.Y + v.Z * forward.Z;
                if (lastTime - time > Window || along <= fastest)
                    continue;
                fastest = along;
                best = v;
            }
            return best;
        }

        private static float LengthSquared(CarPoint v) => v.X * v.X + v.Y * v.Y + v.Z * v.Z;
    }

    /// <summary>
    /// Where thrown coal comes down, in a coal bed's own box: X across it (0
    /// left, 1 right), Y up (0 the grate, 1 the stock pile's top), Z along it
    /// (0 the door, 1 the front). Velocities and gravity are in the same units
    /// a second.
    /// </summary>
    public static class ShovelThrow
    {
        /// <summary>
        /// The forward swing, m/s, that lands a shovelful in the middle of the
        /// front row. A light push drops it by the door and one between lands
        /// it halfway. The blade in AdensWorld's video (Quest 2, #550) nears the
        /// door at about 1.5 to 3 m/s. Coal needs some 6 m/s to cross the S282's
        /// grate from a hole 0.3 m over it, which no arm gives a tracked
        /// shovel, so <see cref="Launch"/> makes up the difference.
        /// </summary>
        public const float FrontSwing = 2.5f;

        /// <summary>The sideways swing, m/s, that carries it from the middle to the middle of a side column.</summary>
        public const float SideSwing = 1.2f;

        /// <summary>The middle of the front row along the bed.</summary>
        public const float FrontRow = 5f / 6f;

        // The least a throw is given to fall, s: a fire heaped to the hole asks no endless speed.
        private const float ShortestFall = 0.12f;
        private const float Step = 0.01f;
        private const float LongestFlight = 1.5f;

        /// <summary>
        /// The velocity a shovelful leaves with, from a swing of
        /// <paramref name="ahead"/> and <paramref name="aside"/> (m/s, right
        /// positive). It leaves level: a blade held down at the door, or raised
        /// from the tender, sets no depth of its own. The two swings are
        /// scaled so that <see cref="FrontSwing"/> and <see cref="SideSwing"/>
        /// reach their places on this grate from <paramref name="hole"/> (the
        /// hole's middle), whatever its length and width; never slowed.
        /// <paramref name="forward"/> and <paramref name="right"/> are 1 m/s
        /// that way, and <paramref name="surface"/> is the coal's height in the
        /// front row.
        /// </summary>
        public static CarPoint Launch(float ahead, float aside, CarPoint hole, CarPoint forward, CarPoint right, CarPoint gravity, float surface)
        {
            ahead = Math.Max(0f, Finite(ahead));
            aside = Finite(aside);
            if (!(forward.Z > 0f) || !(gravity.Y < 0f))
                return default;
            var reach = Math.Max(0f, FrontRow - hole.Z) / forward.Z;
            // A sloping grate falls away from (or rises to) a level throw.
            var drop = hole.Y + forward.Y * reach - surface;
            var fall = Math.Max(ShortestFall, (float)Math.Sqrt(Math.Max(0f, 2f * drop / -gravity.Y)));
            ahead *= Math.Max(1f, reach / fall / FrontSwing);
            if (right.X > 0f)
                aside *= Math.Max(1f, 1f / 3f / right.X / fall / SideSwing);
            return new CarPoint(forward.X * ahead + right.X * aside, forward.Y * ahead + right.Y * aside, forward.Z * ahead + right.Z * aside);
        }

        /// <summary>
        /// Follows coal from <paramref name="at"/> to where it comes down on the
        /// bed past the door, or reaches the front; a wall takes its edge.
        /// <paramref name="surface"/> gives the coal's height at a place across
        /// and along.
        /// </summary>
        public static (float Across, float Along) Landing(CarPoint at, CarPoint velocity, CarPoint gravity, Func<float, float, float> surface)
        {
            float across = 0f, along = 0f;
            for (var t = 0f; t <= LongestFlight; t += Step)
            {
                var half = 0.5f * t * t;
                var z = at.Z + velocity.Z * t + gravity.Z * half;
                across = Share(at.X + velocity.X * t + gravity.X * half);
                along = Share(z);
                if (z >= 1f || z > 0f && at.Y + velocity.Y * t + gravity.Y * half <= surface(across, along))
                    break;
            }
            return (across, along);
        }

        private static float Finite(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0f : v;

        private static float Share(float v) => Math.Max(0f, Math.Min(1f, v));
    }
}
