namespace RealisticFiring.Core
{
 public static class FireholeView
    {
        /// <summary>
        /// How far the backhead's cab-side face, or a door leaf, may stand in
        /// front of the fitted hole's plane, m: the Hudson's backhead 0.11 m
        /// (its leaves 0.06 to 0.08 m), the S282's door 0.05 m.
        /// </summary>
        public const float DoorFace = 0.12f;

        /// <summary>How far past the hole's plane a head still counts as at the door, m: the door's mouth.</summary>
        public const float MouthDepth = 0.5f;

        /// <summary>How far beyond the hole's edges, in the hole's own width and height, the door's surround reaches.</summary>
        public const float Surround = 1f;

        /// <summary>
        /// Whether a camera stands at the door: within its near plane, plus
        /// <see cref="DoorFace"/>, in front of the hole's plane (or in the
        /// door's mouth behind it), and over the hole or its surround.
        /// <paramref name="across"/> and <paramref name="up"/> place the camera
        /// on the hole (0 to 1 over it, left to right and foot to top);
        /// <paramref name="past"/> is how far it is past the hole's plane, m,
        /// negative on the cab's side.
        /// </summary>
        public static bool AtDoor(float across, float up, float past, float nearClip)
        {
            if (float.IsNaN(across) || float.IsNaN(up) || float.IsNaN(past) || float.IsNaN(nearClip))
                return false;
            var reach = (nearClip > 0f ? nearClip : 0f) + DoorFace;
            return past >= -reach && past <= MouthDepth
                   && across >= -Surround && across <= 1f + Surround
                   && up >= -Surround && up <= 1f + Surround;
        }
    }
}
