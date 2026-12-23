using System;

namespace RealisticFiring.Core
{
    /// <summary>One deliberate stroke from a selected zone. A lift slices instead of pushing.</summary>
    public readonly struct IronStroke
    {
        public GrateZone Zone { get; }
        public GrateDirection? Direction { get; }

        internal IronStroke(GrateZone zone, GrateDirection? direction)
        {
            Zone = zone;
            Direction = direction;
        }
    }

    /// <summary>Locks the aim and hand at trigger press. All positions are in the firing frame, in meters.</summary>
    public sealed class VrFireIron
    {
        public const float Travel = .10f;
        // A top-row stroke has less clearance under the firehole lip.
        public const float Lift = .05f;
        private const float Dominance = 1.2f;
        private int car;
        private float startX, startY, startZ;
        private bool released;
        public int Hand { get; private set; }
        public GrateZone? Selected { get; private set; }

        public void Cancel()
        {
            released = false;
            Hand = 0;
            Selected = null;
        }

        // Zero denotes a released trigger. Require a neutral frame after any interruption.
        public IronStroke? Step(int trigger, int engine, GrateZone? aim, float x, float y, float z)
        {
            if (trigger == 0)
            {
                Cancel();
                released = true;
                return null;
            }
            if (!aim.HasValue || engine == 0)
            {
                Cancel();
                return null;
            }
            if (released)
            {
                released = false;
                Hand = trigger;
                car = engine;
                Selected = aim;
                startX = x;
                startY = y;
                startZ = z;
                return null;
            }
            if (trigger != Hand || engine != car || !Selected.HasValue)
            {
                Cancel();
                return null;
            }

            var dx = x - startX;
            var dy = y - startY;
            var dz = z - startZ;
            var ax = Math.Abs(dx);
            var ay = Math.Abs(dy);
            var az = Math.Abs(dz);
            GrateDirection? direction;
            if (dy >= Lift && dy >= Dominance * Math.Max(ax, az))
                direction = null;
            else if (ax >= Travel && ax >= Dominance * Math.Max(ay, az))
                direction = dx > 0 ? GrateDirection.Right : GrateDirection.Left;
            else if (az >= Travel && az >= Dominance * Math.Max(ax, ay))
                direction = dz > 0 ? GrateDirection.Front : GrateDirection.Back;
            else
                return null;

            var stroke = new IronStroke(Selected.Value, direction);
            Cancel();
            return stroke;
        }
    }
}
