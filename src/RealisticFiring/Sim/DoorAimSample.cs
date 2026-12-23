using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// The firehole's aiming grid. The narrow box offers the two sides of
    /// each row. The bed, saved fire and multiplayer still use all nine zones.
    /// </summary>
    internal readonly struct KeypadLayout
    {
        public bool HalfRow { get; }

        public KeypadLayout(LocomotiveProfile profile, ShovelAim method)
        {
            HalfRow = method == ShovelAim.Keypad && profile?.NarrowFirebox == true;
        }

        public int Columns => HalfRow ? 2 : GrateLayout.Columns;

        public GrateZone ZoneAt(int row, int column) =>
            GrateLayout.At(row, HalfRow ? column * 2 : column);

        // Keep the point within the chosen zone for the heap on the drawn bed.
        // The center line belongs to the right half.
        private float GrateAcross(float across)
        {
            if (!HalfRow) return across;
            if (float.IsNaN(across)) across = 0.5f;
            return across < 0.5f ? across * 2f / 3f : (across * 2f + 1f) / 3f;
        }

        public DoorAimSample Sample(float across, float depth, DoorAimKind kind, float time, Transform frame, Bounds box)
        {
            across = GrateAcross(across);
            return new DoorAimSample(DoorAim.ZoneFor(across, depth), across, depth, kind, time, frame, box, this);
        }
    }

    /// <summary>
    /// Where the player pointed into a firebox: the zone, the landing point
    /// across (0 left, 1 right) and along the grate (0 back, 1 front,
    /// a higher throw going deeper), what was aimed (a shovelful, a
    /// rake, wood or a rag laid; <see cref="DoorAimRules"/> says what each
    /// steers), when, in Unity time, and the target's box in the car's
    /// frame, for drawing its keypad.
    /// </summary>
    internal readonly struct DoorAimSample
    {
        /// <summary>Seconds a sample counts as the hand still pointing into the door; hovering samples every frame.</summary>
        public const float LiveAge = 0.25f;

        public DoorAimSample(GrateZone zone, float across, float depth, DoorAimKind kind, float time, Transform car = null, Bounds box = default, KeypadLayout keypad = default)
        {
            Zone = zone;
            Across = across;
            Depth = depth;
            Kind = kind;
            Time = time;
            Car = car;
            Box = box;
            Keypad = keypad;
        }

        /// <summary>The car whose frame <see cref="Box"/> is in, or null.</summary>
        public Transform Car { get; }

        /// <summary>The door's coal target, in the car's frame.</summary>
        public Bounds Box { get; }

        public KeypadLayout Keypad { get; }

        public GrateZone Zone { get; }

        public float Across { get; }

        public float Depth { get; }

        /// <summary>What was aimed: a shovelful, a rake (an empty shovel or the fire iron), or wood or a rag laid by hand.</summary>
        public DoorAimKind Kind { get; }

        public float Time { get; }

        public bool IsLiveAt(float now) => now - Time <= LiveAge;

        /// <summary>How long ago it was taken, s, at <paramref name="now"/>.</summary>
        public float AgeAt(float now) => now - Time;

        public override string ToString() => $"{Zone} (across {Across:F2}, deep {Depth:F2})";
    }
}
