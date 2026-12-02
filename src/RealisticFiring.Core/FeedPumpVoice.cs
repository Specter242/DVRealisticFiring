using System;
using System.IO;

namespace RealisticFiring.Core
{
    /// <summary>
    /// The recordings the feed pump's sound is made of, each cut from one of
    /// the Work With Sounds project's on Wikimedia Commons (CC BY 4.0;
    /// tools/feed-pump-clips.py): strokes of the James Kay steam pumping
    /// engine heard from under it, a running pump, water, and a turbine.
    /// </summary>
    public sealed class FeedPumpClips
    {
        private static FeedPumpClips built;

        private FeedPumpClips(int rate, float[][] strokes, float[] pump, float[] water, float[] turbine)
        {
            Rate = rate;
            Strokes = strokes;
            Pump = pump;
            Water = water;
            Turbine = turbine;
        }

        public int Rate { get; }
        public float[][] Strokes { get; }
        public float[] Pump { get; }
        public float[] Water { get; }
        public float[] Turbine { get; }

        /// <summary>The clips the mod carries, read once.</summary>
        public static FeedPumpClips BuiltIn
        {
            get
            {
                if (built != null)
                    return built;
                using (var stream = typeof(FeedPumpClips).Assembly.GetManifestResourceStream("RealisticFiring.Core.FeedPump.bin"))
                    return built = Read(stream ?? throw new InvalidDataException("the feed pump's recordings are missing"));
            }
        }

        public static FeedPumpClips Read(Stream stream)
        {
            using (var r = new BinaryReader(stream))
            {
                if (r.ReadByte() != 'R' || r.ReadByte() != 'F' || r.ReadByte() != 'P' || r.ReadByte() != '1')
                    throw new InvalidDataException("not the feed pump's recordings");
                var rate = r.ReadInt32();
                var strokes = r.ReadInt32();
                if (rate < 8000 || rate > 96000 || strokes < 1 || strokes > 64)
                    throw new InvalidDataException("the feed pump's recordings are damaged");
                var lengths = new int[strokes + 3];
                for (var i = 0; i < lengths.Length; i++)
                {
                    lengths[i] = r.ReadInt32();
                    if (lengths[i] < 1 || lengths[i] > 20 * rate)
                        throw new InvalidDataException("the feed pump's recordings are damaged");
                }
                var parts = new float[lengths.Length][];
                for (var i = 0; i < parts.Length; i++)
                {
                    parts[i] = new float[lengths[i]];
                    for (var k = 0; k < lengths[i]; k++)
                        parts[i][k] = r.ReadInt16() / 32768f;
                }
                var cut = new float[strokes][];
                Array.Copy(parts, cut, strokes);
                return new FeedPumpClips(rate, cut, parts[strokes], parts[strokes + 1], parts[strokes + 2]);
            }
        }
    }

 public sealed class FeedPumpVoice
    {
 public const float StrokesPerMinute = 44f;

        private const float StrokeLevel = 0.66f;
        private const float WaterLevel = 0.15f;
        private const float PumpLevel = 0.8f;
        private const float TurbineLevel = 0.84f;

        // The strokes heard at once at their fastest.
        private const int MostVoices = 4;

        private readonly FeedPumpClips clips;
        private readonly FeedHeaterType type;
        private readonly float step;
        private readonly float dt;
        private uint seed;

        private readonly float[][] playing = new float[MostVoices][];
        private readonly double[] place = new double[MostVoices];
        private readonly float[] gain = new float[MostVoices];
        private int nextVoice;
        private int lastStroke = -1;
        private double stroke;
        private double pumpAt, waterAt, turbineAt;
        private float heardSpeed;
        private float heardLost;

        private volatile float speed;
        private volatile bool lost;

        public FeedPumpVoice(FeedPumpClips clips, FeedHeaterType type, int sampleRate, uint seed = 1)
        {
            this.clips = clips ?? throw new ArgumentNullException(nameof(clips));
            if (sampleRate < 8000)
                throw new ArgumentOutOfRangeException(nameof(sampleRate));
            this.type = type;
            step = clips.Rate / (float)sampleRate;
            dt = 1f / sampleRate;
            this.seed = seed == 0 ? 1u : seed;
        }

        /// <summary>The pump's speed, as a share of its speed at full capacity (over 1 racing or run away).</summary>
        public float Speed
        {
            get => speed;
            set => speed = Math.Max(0f, Math.Min(3f, Smoothing.Finite(value)));
        }

        /// <summary>The strokes begun so far.</summary>
        public int StrokesBegun { get; private set; }

        /// <summary>The suction lost.</summary>
        public bool SuctionLost
        {
            get => lost;
            set => lost = value;
        }

        /// <summary>The next sample, about -1 to 1.</summary>
        public float Next()
        {
            // Eased, so a change of the figures between frames never clicks.
            heardSpeed += (speed - heardSpeed) * Math.Min(1f, dt / 0.05f);
            heardLost += ((lost ? 1f : 0f) - heardLost) * Math.Min(1f, dt / 0.25f);
            if (heardSpeed < 0.004f && speed <= 0f)
            {
                heardSpeed = 0f;
                return 0f;
            }
            var running = Math.Min(1f, heardSpeed);
            var alive = Math.Min(1f, heardSpeed / 0.4f);
            var sound = type == FeedHeaterType.Open ? Strokes() : 0f;
            if (type == FeedHeaterType.Closed)
                sound = PumpLevel * (0.5f + 0.5f * running) * Math.Min(1f, heardSpeed / 0.35f)
                        * Loop(clips.Pump, ref pumpAt, 0.6f + 0.35f * Math.Min(1.2f, heardSpeed));
            sound = sound * (1f - 0.4f * heardLost) + WaterLevel * alive * Loop(clips.Water, ref waterAt, 0.7f + 0.2f * running);
            if (heardLost > 0.001f)
                sound += TurbineLevel * heardLost * Math.Min(1f, heardSpeed / 2f)
                         * Loop(clips.Turbine, ref turbineAt, 1f + 0.5f * Math.Min(1f, heardSpeed / 2.5f));
            return Math.Max(-1f, Math.Min(1f, sound));
        }

        // The hot pump: a stroke begun each time one is due, never the same one twice running.
        private float Strokes()
        {
            stroke += heardSpeed * StrokesPerMinute / 60f * dt;
            if (stroke >= 1.0)
            {
                stroke -= Math.Floor(stroke);
                var pick = (int)(Random() * clips.Strokes.Length);
                if (pick == lastStroke)
                    pick++;
                pick %= clips.Strokes.Length;
                lastStroke = pick;
                StrokesBegun++;
                playing[nextVoice] = clips.Strokes[pick];
                place[nextVoice] = 0.0;
                gain[nextVoice] = 0.85f + 0.2f * Random();
                nextVoice = (nextVoice + 1) % MostVoices;
            }
            var sum = 0f;
            for (var v = 0; v < MostVoices; v++)
            {
                var clip = playing[v];
                if (clip == null)
                    continue;
                var i = (int)place[v];
                if (i + 1 >= clip.Length)
                {
                    playing[v] = null;
                    continue;
                }
                var f = (float)(place[v] - i);
                sum += gain[v] * (clip[i] * (1f - f) + clip[i + 1] * f);
                place[v] += step;
            }
            return StrokeLevel * sum;
        }

        private float Loop(float[] clip, ref double at, float pace)
        {
            var i = (int)at;
            var f = (float)(at - i);
            var value = clip[i] * (1f - f) + clip[(i + 1) % clip.Length] * f;
            at += step * pace;
            if (at >= clip.Length)
                at -= clip.Length;
            return value;
        }

        private float Random()
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return (seed >> 8) / 16777216f;
        }
    }
}
