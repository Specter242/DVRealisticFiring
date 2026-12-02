namespace RealisticFiring.Core
{
    /// <summary>How the boiler water looks to the crew, in words.</summary>
    public enum WaterLook
    {
        Fresh,
        LittleDirty,
        Dirty,
        NearFoaming,
        Foaming,
    }

 public sealed class WaterCondition
    {
        /// <summary>Where each word begins, ppm: a little dirty, dirty, near foaming.</summary>
        public const float LittleDirtyFrom = 800f;
        public const float DirtyFrom = 1500f;
        public const float NearFoamingFrom = AutoFiremanBase.BlowdownFrom;

        /// <summary>A word gives way only this far under where it began, ppm.</summary>
        public const float Hold = 100f;

        /// <summary>Foam that shows, and what it must settle to before it no longer does.</summary>
        public const float FoamShows = 0.05f;
        public const float FoamGone = 0.02f;

        /// <summary>How the water looked when last read.</summary>
        public WaterLook Look { get; private set; }

        /// <summary>Reads the water now.</summary>
        public WaterLook Read(float foamingPpm, float foam)
        {
            var ppm = Smoothing.Finite(foamingPpm);
            var showing = Smoothing.Finite(foam);
            var look = showing >= (Look == WaterLook.Foaming ? FoamGone : FoamShows) ? WaterLook.Foaming
                : At(ppm, NearFoamingFrom, WaterLook.NearFoaming) ? WaterLook.NearFoaming
                : At(ppm, DirtyFrom, WaterLook.Dirty) ? WaterLook.Dirty
                : At(ppm, LittleDirtyFrom, WaterLook.LittleDirty) ? WaterLook.LittleDirty
                : WaterLook.Fresh;
            return Look = look;
        }

        // At a word, or still at it or past it and within its hold.
        private bool At(float ppm, float from, WaterLook word) => ppm >= (Look >= word ? from - Hold : from);

        /// <summary>The words, and what to do.</summary>
        public static string Words(WaterLook look)
        {
            switch (look)
            {
                case WaterLook.Foaming: return "foaming · ease off, blow down";
                case WaterLook.NearFoaming: return "near foaming · blow down";
                case WaterLook.Dirty: return "dirty · blow down soon";
                case WaterLook.LittleDirty: return "a little dirty";
                default: return "fresh";
            }
        }
    }
}
