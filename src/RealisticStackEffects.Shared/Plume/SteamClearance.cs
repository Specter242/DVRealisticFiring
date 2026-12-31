using UnityEngine;

namespace RealisticStackEffects
{
    // Fixed parts of the engine in metres, x across, y up, z forward.
    // The worker sees only numbers. No physics queries, even on fast jets
    // whose whole path across a cab sheet fits in one frame.
    internal sealed class SteamClearance
    {
        // Fitted to the stock body meshes. The roof has a crown and
        // two sloping eaves. Leave the rear steps and side windows open.
        private static readonly SteamClearance Large = new SteamClearance(
            new Solid(0f, 1.48f, 1.28f, 1.37f, -1.75f, 0.83f), // deck
            new Solid(0f, 0.96f, 1.18f, 3.35f, 0.05f, 2.2f), // firebox and backhead
            new Solid(0f, 0.54f, 3.70f, 3.80f, -1.04f, 0.95f),
            new Solid(-1.05f, 0.54f, 3.49f, 3.57f, -1.04f, 0.95f, slope: 0.35f),
            new Solid(1.05f, 0.54f, 3.49f, 3.57f, -1.04f, 0.95f, slope: -0.35f),
            // The front sheet follows the crown. A flat top at eave
            // height lets the turret's steam blow straight into the cab.
            new Solid(0f, 1.47f, 1.37f, 3.42f, 0.76f, 0.83f),
            new Solid(0f, 0.54f, 3.40f, 3.75f, 0.76f, 0.83f),
            new Solid(-1f, 0.47f, 3.20f, 3.55f, 0.76f, 0.83f, slope: 0.35f),
            new Solid(1f, 0.47f, 3.20f, 3.55f, 0.76f, 0.83f, slope: -0.35f),
            new Solid(-1.47f, 0.03f, 1.37f, 2.37f, -0.58f, 0.81f),
            new Solid(1.47f, 0.03f, 1.37f, 2.37f, -0.58f, 0.81f),
            new Solid(-1.47f, 0.03f, 2.37f, 3.38f, 0.16f, 0.81f),
            new Solid(1.47f, 0.03f, 2.37f, 3.38f, 0.16f, 0.81f),
            new Solid(0f, 0.85f, 1.75f, 3.45f, 0.83f, 10.57f, round: true));

        private static readonly SteamClearance Small = new SteamClearance(
            new Solid(0f, 1.28f, 1.50f, 1.59f, -3.54f, -1.28f),
            new Solid(0f, 0.78f, 1.39f, 3.08f, -2.00f, -0.82f),
            new Solid(0f, 0.45f, 3.78f, 3.87f, -3.55f, -1.25f),
            new Solid(-0.88f, 0.45f, 3.57f, 3.65f, -3.55f, -1.25f, slope: 0.39f),
            new Solid(0.88f, 0.45f, 3.57f, 3.65f, -3.55f, -1.25f, slope: -0.39f),
            new Solid(0f, 1.28f, 1.55f, 3.50f, -1.35f, -1.28f),
            new Solid(0f, 0.45f, 3.48f, 3.83f, -1.35f, -1.28f),
            new Solid(-0.86f, 0.42f, 3.31f, 3.64f, -1.35f, -1.28f, slope: 0.39f),
            new Solid(0.86f, 0.42f, 3.31f, 3.64f, -1.35f, -1.28f, slope: -0.39f),
            new Solid(-1.27f, 0.03f, 1.55f, 2.4f, -2.70f, -1.31f),
            new Solid(1.27f, 0.03f, 1.55f, 2.4f, -2.70f, -1.31f),
            new Solid(0f, 1.28f, 1.38f, 2.80f, -1.33f, 2.78f), // side tanks
            new Solid(0f, 0.72f, 1.68f, 3.12f, -1.32f, 3.92f, round: true));

        internal static SteamClearance For(string livery) =>
            livery == "LocoS282A" ? Large : livery == "LocoS060" ? Small : null;

        private const float MaxPad = 0.16f;
        private readonly Solid[] solids;

        private readonly Solid deck, firebox;

        private SteamClearance(Solid deck, Solid firebox, params Solid[] rest)
        {
            this.deck = deck;
            this.firebox = firebox;
            solids = new Solid[rest.Length + 2];
            solids[0] = deck;
            solids[1] = firebox;
            rest.CopyTo(solids, 2);
        }

        // A billowing puff several metres across can still draw in front
        // of the fire door from below the cab. Keep the visible core within
        // the available space, allowing a small soft edge at the metal.
        // This affects the drawing only, never the mixture or its lifetime.
        internal float DrawWidth(Vector3 at, float width)
        {
            const float edge = 0.35f;
            if (width <= edge)
                return width;
            var distance = Mathf.Min(deck.DistanceSquared(at), firebox.DistanceSquared(at));
            return Mathf.Min(width, edge + 2.2f * Mathf.Sqrt(distance));
        }

        // Only the dense core needs clearance. A diffuse puff can spread
        // along the sheet without its full billboard plugging a window.
        internal bool Slide(Vector3 start, ref Vector3 end, ref Vector3 direction, float width)
        {
            const float skin = 0.002f;
            float pad = Mathf.Min(MaxPad, 0.32f * width);
            bool changed = false;
            // A slide may reach another face, e.g. the deck at the backhead.
            for (int pass = 0; pass < 3; pass++)
            {
                var low = Vector3.Min(start, end) - Vector3.one * pad;
                var high = Vector3.Max(start, end) + Vector3.one * pad;
                var hit = new Contact { Time = 2f };
                for (int i = 0; i < solids.Length; i++)
                {
                    ref readonly var solid = ref solids[i];
                    if (high.z < solid.Low.z || low.z > solid.High.z ||
                        high.y < solid.Low.y || low.y > solid.High.y ||
                        high.x < solid.Low.x || low.x > solid.High.x)
                        continue;
                    solid.Sweep(start, end, pad, ref hit);
                }
                if (hit.Time > 1f)
                    return changed;
                changed = true;
                start += (end - start) * hit.Time + hit.Normal * (hit.Depth + skin);
                end -= hit.Normal * Mathf.Min(0f, Vector3.Dot(end - start, hit.Normal));
                direction -= hit.Normal * Mathf.Min(0f, Vector3.Dot(direction, hit.Normal));
            }
            // Never advance the untested remainder through a fourth face.
            end = start;
            return true;
        }

        private struct Contact
        {
            public float Time, Depth;
            public Vector3 Normal;
        }

        private readonly struct Solid
        {
            public readonly Vector3 Low, High;
            private readonly bool round;
            private readonly Vector3 up;
            private readonly float floor, ceiling;

            public Solid(float x, float radius, float bottom, float top, float rear, float front, bool round = false, float slope = 0f)
            {
                // Bound even the padded ends of a sloping panel.
                var drop = Mathf.Abs(slope) * (radius + 2f * MaxPad);
                Low = new Vector3(x - radius, bottom - drop, rear);
                High = new Vector3(x + radius, top + drop, front);
                up = new Vector3(-slope, 1f, 0f).normalized;
                floor = x * up.x + bottom * up.y;
                ceiling = x * up.x + top * up.y;
                this.round = round;
            }

            // For the axis-aligned deck and firebox.
            public float DistanceSquared(Vector3 p)
            {
                var x = Mathf.Max(0f, Mathf.Max(Low.x - p.x, p.x - High.x));
                var y = Mathf.Max(0f, Mathf.Max(Low.y - p.y, p.y - High.y));
                var z = Mathf.Max(0f, Mathf.Max(Low.z - p.z, p.z - High.z));
                return x * x + y * y + z * z;
            }

            // Intersect the times the moving centre is between each pair
            // of planes. The last plane entered is the one to slide along.
            public void Sweep(Vector3 a, Vector3 b, float pad, ref Contact best)
            {
                var hit = new Contact { Depth = float.PositiveInfinity };
                var exit = 1f;
                if (!Slab(a.x, b.x, Low.x, High.x, pad, Vector3.right, ref hit, ref exit) ||
                    !Slab(Vector3.Dot(a, up), Vector3.Dot(b, up), floor, ceiling, pad, up, ref hit, ref exit) ||
                    !Slab(a.z, b.z, Low.z, High.z, pad, Vector3.forward, ref hit, ref exit))
                    return;
                if (round)
                {
                    // Two more pairs give the boiler its sloping shoulders.
                    const float k = 0.70710678f;
                    var y = (Low.y + High.y) * 0.5f;
                    if (!Slab((a.x + a.y - y) * k, (b.x + b.y - y) * k, Low.x, High.x, pad,
                            new Vector3(k, k, 0f), ref hit, ref exit) ||
                        !Slab((a.x - a.y + y) * k, (b.x - b.y + y) * k, Low.x, High.x, pad,
                            new Vector3(k, -k, 0f), ref hit, ref exit))
                        return;
                }
                if (hit.Time < best.Time)
                    best = hit;
            }

            private static bool Slab(float a, float b, float low, float high, float pad, Vector3 axis,
                ref Contact hit, ref float exit)
            {
                low -= pad;
                high += pad;
                if (a < low || a > high)
                {
                    var below = a < low;
                    if (below ? b < low : b > high)
                        return false;
                    var enter = ((below ? low : high) - a) / (b - a);
                    if (enter > hit.Time)
                        hit = new Contact { Time = enter, Normal = below ? -axis : axis };
                }
                else if (hit.Time == 0f)
                {
                    // Growth can bring the near edge into a surface, and
                    // the game's leak emitters start inside the boiler.
                    var depth = Mathf.Min(a - low, high - a);
                    if (depth < hit.Depth)
                    {
                        hit.Depth = depth;
                        hit.Normal = a - low < high - a ? -axis : axis;
                    }
                }
                if (b < low || b > high)
                    exit = Mathf.Min(exit, ((b < low ? low : high) - a) / (b - a));
                return hit.Time <= exit;
            }
        }
    }
}
