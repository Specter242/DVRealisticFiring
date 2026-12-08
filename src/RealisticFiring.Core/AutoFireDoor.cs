using System;

namespace RealisticFiring.Core
{
    /// <summary>Where an automatic fire door is in its cycle.</summary>
    public enum AutoFireDoorPhase
    {
        /// <summary>Not working: the door is the player's.</summary>
        Idle,

        /// <summary>Swinging open.</summary>
        Opening,

        /// <summary>Standing open for the shovel.</summary>
        Open,

        /// <summary>Swinging back to where it rested.</summary>
        Closing,
    }

    /// <summary>What the door's air does as the cycle moves on.</summary>
    public enum AutoFireDoorAir
    {
        /// <summary>Nothing to hear.</summary>
        None,

        /// <summary>The pedal lets air into the door's cylinder.</summary>
        Admitted,

        /// <summary>The cylinder blows its air out, and the door shuts.</summary>
        Exhausted,
    }

 public sealed class AutoFireDoor
    {
        /// <summary>A full swing, in s.</summary>
        public const float Stroke = 0.4f;

        /// <summary>The opening the game wants for a shovel with the mouse.</summary>
        public const float ShovelOpening = 0.6f;

        /// <summary>Main reservoir gauge pressure, bar, below which the cylinder can't lift the door.</summary>
        public const float AirToMove = 1f;

        /// <summary>Main reservoir gauge pressure, bar, from which the door swings at full speed.</summary>
        public const float AirFull = 5f;

        /// <summary>The door's cylinder and its pipe, L, filled to reservoir pressure on a full swing open.</summary>
        public const float CylinderL = 3f;

        private float travel;
        private float lastNow;
        private float airUsed;

        public AutoFireDoorPhase Phase { get; private set; }

        /// <summary>Where the door goes back to.</summary>
        public float Rest { get; private set; }

        public bool Working => Phase != AutoFireDoorPhase.Idle;

        /// <summary>
        /// How fast the cylinder swings the door open on <paramref name="airBar"/>
        /// of main reservoir gauge pressure: 0 (it can't move it) to 1.
        /// </summary>
        public static float Speed(float airBar)
        {
            if (float.IsNaN(airBar) || airBar <= AirToMove)
                return 0f;
            return Math.Min(1f, (airBar - AirToMove) / (AirFull - AirToMove));
        }

        /// <summary>
        /// The reservoir air the door's cylinder took since last asked, as bar
        /// times litres (the reservoir falls by this over its own volume).
        /// </summary>
        public float TakeAirUsed()
        {
            var used = airUsed;
            airUsed = 0f;
            return used;
        }

        /// <summary>
        /// What the air does between two phases of the cycle: in as the door
        /// starts open, out as the pedal comes up (a tap's little swing can be
        /// back at rest within the frame).
        /// </summary>
        public static AutoFireDoorAir AirFor(AutoFireDoorPhase before, AutoFireDoorPhase after)
        {
            var wasOpening = before == AutoFireDoorPhase.Opening || before == AutoFireDoorPhase.Open;
            var isOpening = after == AutoFireDoorPhase.Opening || after == AutoFireDoorPhase.Open;
            if (!wasOpening && isOpening)
                return AutoFireDoorAir.Admitted;
            return wasOpening && !isOpening ? AutoFireDoorAir.Exhausted : AutoFireDoorAir.None;
        }

        /// <summary>
        /// The pedal goes down, with the door at <paramref name="door"/> and
        /// <paramref name="airBar"/> of main reservoir gauge pressure. Returns
        /// whether the door answers: with too little air the pedal does nothing.
        /// </summary>
        public bool Press(float door, float now, float airBar = AirFull)
        {
            if (Speed(airBar) <= 0f)
                return false;
            if (Phase == AutoFireDoorPhase.Idle)
            {
                Rest = door < ShovelOpening ? Math.Max(0f, door) : 0f;
                travel = door;
                lastNow = now;
            }
            if (Phase != AutoFireDoorPhase.Open)
                Phase = AutoFireDoorPhase.Opening;
            return true;
        }

        /// <summary>Ends the cycle, leaving the door as it is.</summary>
        public void Stop() => Phase = AutoFireDoorPhase.Idle;

        /// <summary>
        /// One frame. Returns where to put the door, or null to leave it.
        /// </summary>
        /// <param name="door">The door's opening now.</param>
        /// <param name="held">Whether the pedal is still down.</param>
        /// <param name="now">The time, in s.</param>
        /// <param name="airBar">The main reservoir's gauge pressure, bar.</param>
        public float? Step(float door, bool held, float now, float airBar = AirFull)
        {
            var swing = Math.Max(0f, now - lastNow) / Stroke;
            lastNow = now;
            var speed = Speed(airBar);
            switch (Phase)
            {
                case AutoFireDoorPhase.Opening:
                    // Let go, or the air gone: the cylinder exhausts and the door falls back.
                    if (!held || speed <= 0f)
                    {
                        Phase = AutoFireDoorPhase.Closing;
                        goto case AutoFireDoorPhase.Closing;
                    }
                    var from = travel;
                    travel = Toward(travel, 1f, swing * speed);
                    airUsed += CylinderL * airBar * Math.Max(0f, travel - from);
                    if (travel >= 1f)
                        Phase = AutoFireDoorPhase.Open;
                    return travel;

                case AutoFireDoorPhase.Open:
                    // Left alone while held, so a notched lever may settle;
                    // shut from wherever it stands once let go, or once the air can't hold it.
                    if (held && speed > 0f)
                        return null;
                    Phase = AutoFireDoorPhase.Closing;
                    travel = door;
                    goto case AutoFireDoorPhase.Closing;

                case AutoFireDoorPhase.Closing:
                    travel = Toward(travel, Rest, swing);
                    if (travel == Rest)
                        Phase = AutoFireDoorPhase.Idle;
                    return travel;

                default:
                    return null;
            }
        }

        private static float Toward(float from, float to, float step) =>
            Math.Abs(to - from) <= step ? to : from + Math.Sign(to - from) * step;
    }
}
