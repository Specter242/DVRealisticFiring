using System;
using System.Threading.Tasks;

namespace RealisticFiring.Core
{
    /// <summary>
    /// Procedural weathered dial-face renderer for cab pressure gauges (stoker, feed pump,
    /// booster). Produces an RGBA32 pixel buffer matching the vintage, soot-stained enamel and
    /// graduated hatch marks of Derail Valley's stock steam gauges. Pure C# with no Unity
    /// dependency so it stays unit testable.
    /// </summary>
    public static class GaugeFaceArt
    {
        public const int DefaultSize = 512;

        /// <summary>
        /// Renders a square <paramref name="size"/> x <paramref name="size"/> RGBA32 texture
        /// (bottom-up rows matching Unity Texture2D.SetPixels32) with aged enamel,
        /// soot/rust weathering, rim vignette, and major/medium/minor graduation hatch marks
        /// spanning [<paramref name="startAngleRad"/>, <paramref name="startAngleRad"/> + <paramref name="sweepAngleRad"/>]
        /// in standard math polar coordinates (0 = +X right, +pi/2 = +Y up).
        /// <paramref name="everyCore"/> shares the rows out over the processor's
        /// cores, for a face wanted at once; each pixel is its own, so the
        /// picture is the same to the byte.
        /// </summary>
        public static byte[] RenderPixels(int size, float fullScale, float step, float startAngleRad, float sweepAngleRad, int seed, bool everyCore = false)
        {
            if (size < 32)
                throw new ArgumentOutOfRangeException(nameof(size), "Gauge dial texture must be at least 32 px.");
            if (!(fullScale > 0f))
                throw new ArgumentOutOfRangeException(nameof(fullScale));
            if (!(step > 0f))
                throw new ArgumentOutOfRangeException(nameof(step));

            var pixels = new byte[size * size * 4];
            var majorCount = Math.Max(1, (int)Math.Round(fullScale / step));
            var subPerStep = SubdivisionsPerStep(majorCount);
            var totalMinor = majorCount * subPerStep;
            var absSweep = Math.Abs(sweepAngleRad);
            var sweepSign = sweepAngleRad < 0f ? -1f : 1f;
            var pxWidth = 2f / size;

            // Deterministic per-gauge weathering offsets so adjacent gauges never share identical stains.
            var ox1 = Hash01(seed, 11) * 19.3f;
            var oy1 = Hash01(seed, 23) * 19.3f;
            var ox2 = Hash01(seed, 37) * 27.1f;
            var oy2 = Hash01(seed, 53) * 27.1f;
            var ox3 = Hash01(seed, 61) * 31.7f;
            var oy3 = Hash01(seed, 67) * 31.7f;

            // Two localized rust/oil gasket-creep stains around the bezel edge (matching stock S282 Pressuremeter).
            var rustAng1 = -2.45f + (Hash01(seed, 71) - 0.5f) * 1.4f;
            var rustX1 = (float)Math.Cos(rustAng1) * 0.86f;
            var rustY1 = (float)Math.Sin(rustAng1) * 0.86f;

            var rustAng2 = rustAng1 + 1.85f + Hash01(seed, 83) * 2.1f;
            var rustX2 = (float)Math.Cos(rustAng2) * 0.88f;
            var rustY2 = (float)Math.Sin(rustAng2) * 0.88f;

            // Slight directional grime bias (soot settles unevenly across the glass/enamel).
            var biasAng = Hash01(seed, 97) * 6.283185f;
            var biasX = (float)Math.Cos(biasAng);
            var biasY = (float)Math.Sin(biasAng);

            void Row(int py)
            {
                var ny = (py + 0.5f) / size * 2f - 1f;
                var rowBase = py * size * 4;
                for (var px = 0; px < size; px++)
                {
                    var nx = (px + 0.5f) / size * 2f - 1f;
                    var r = (float)Math.Sqrt(nx * nx + ny * ny);

                    // 1. Warm aged vintage parchment-ivory enamel base (matched to stock S282 Pressuremeter).
                    var cr = 0.825f;
                    var cg = 0.778f;
                    var cb = 0.652f;

                    // Subtle aged yellowing gradient across the dial.
                    var ageGrad = Clamp01(0.5f + 0.35f * (nx * biasX + ny * biasY) - 0.25f * ny);
                    cr -= ageGrad * 0.045f;
                    cg -= ageGrad * 0.068f;
                    cb -= ageGrad * 0.108f;

                    // 2. Clean, bold radial hatch marks (stock S282 Pressuremeter style: no heavy continuous rings).
                    var ink = 0f;
                    if (r > 0.65f && r < 0.94f && absSweep > 0.05f)
                    {
                        var theta = (float)Math.Atan2(ny, nx);
                        var rel = WrapPositive((theta - startAngleRad) * sweepSign);
                        var pad = 0.035f;
                        var along = rel > 2f * (float)Math.PI - pad ? rel - 2f * (float)Math.PI : rel;

                        if (along >= -pad && along <= absSweep + pad)
                        {
                            var frac = along / absSweep * totalMinor;
                            var idx = (int)Math.Round(frac);
                            if (idx >= 0 && idx <= totalMinor)
                            {
                                var tickAngle = idx * (absSweep / totalMinor);
                                var dTheta = Math.Abs(along - tickAngle);
                                var perpDist = dTheta * r;

                                var isMajor = idx % subPerStep == 0;
                                var isHalf = !isMajor && subPerStep % 2 == 0 && idx % (subPerStep / 2) == 0;

                                float innerR, halfThick;
                                if (isMajor)
                                {
                                    innerR = 0.705f;
                                    halfThick = 0.0125f;
                                }
                                else if (isHalf)
                                {
                                    innerR = 0.760f;
                                    halfThick = 0.0080f;
                                }
                                else
                                {
                                    innerR = 0.805f;
                                    halfThick = 0.0052f;
                                }

                                var radialCov = BandCoverage(r, innerR, 0.895f, pxWidth);
                                var angularCov = SmoothStep(halfThick + pxWidth * 0.85f, halfThick - pxWidth * 0.85f, perpDist);
                                ink = Math.Max(ink, radialCov * angularCov);
                            }
                        }
                    }

                    // Apply dark charcoal printed ink (with tiny natural enamel age variation).
                    if (ink > 0f)
                    {
                        var inkAlpha = ink * 0.91f;
                        cr = Lerp(cr, 0.095f, inkAlpha);
                        cg = Lerp(cg, 0.088f, inkAlpha);
                        cb = Lerp(cb, 0.075f, inkAlpha);
                    }

                    // 3. Smooth domain-warped organic soot, oil patina, rust creep & fine micro-grain.
                    //    Every FBM octave is rotated so zero axis-aligned grid squares ever appear.
                    var wx = FbmRot(nx * 2.1f + ox1, ny * 2.1f + oy1, seed + 13) - 0.5f;
                    var wy = FbmRot(nx * 2.1f + ox2, ny * 2.1f + oy2, seed + 29) - 0.5f;

                    var nCloud = FbmRot((nx + wx * 0.35f) * 2.4f + ox1, (ny + wy * 0.35f) * 2.4f + oy1, seed + 41);
                    var nStain = FbmRot((nx + wx * 0.25f) * 5.2f + ox2, (ny + wy * 0.25f) * 5.2f + oy2, seed + 101);
                    var nDetail = FbmRot(nx * 13.5f + ox3, ny * 13.5f + oy3, seed + 193);

                    // Broad warm tobacco / coal-smoke patina clouds across the enamel.
                    var cloudMask = SmoothStep(0.32f, 0.76f, nCloud) * (0.19f + 0.22f * SmoothStep(0.25f, 0.95f, r));
                    cr = Lerp(cr, 0.42f, cloudMask);
                    cg = Lerp(cg, 0.33f, cloudMask);
                    cb = Lerp(cb, 0.20f, cloudMask);

                    // Secondary blotchy water/condensation mottling.
                    var mottle = SmoothStep(0.46f, 0.80f, nStain) * (0.14f + 0.16f * SmoothStep(0.30f, 0.95f, r));
                    cr = Lerp(cr, 0.31f, mottle);
                    cg = Lerp(cg, 0.24f, mottle);
                    cb = Lerp(cb, 0.15f, mottle);

                    // Gasket-edge rust & oil creep stains (warm burnt sienna / rust brown).
                    var d1 = (float)Math.Sqrt((nx - rustX1) * (nx - rustX1) + (ny - rustY1) * (ny - rustY1));
                    var rust1 = SmoothStep(0.50f, 0.04f, d1 + (nStain - 0.5f) * 0.24f)
                        * SmoothStep(0.30f, 0.72f, nStain) * 0.68f;
                    cr = Lerp(cr, 0.29f, rust1);
                    cg = Lerp(cg, 0.155f, rust1);
                    cb = Lerp(cb, 0.075f, rust1);

                    var d2 = (float)Math.Sqrt((nx - rustX2) * (nx - rustX2) + (ny - rustY2) * (ny - rustY2));
                    var rust2 = SmoothStep(0.38f, 0.04f, d2 + (nCloud - 0.5f) * 0.20f)
                        * SmoothStep(0.34f, 0.74f, nDetail) * 0.52f;
                    cr = Lerp(cr, 0.26f, rust2);
                    cg = Lerp(cg, 0.145f, rust2);
                    cb = Lerp(cb, 0.08f, rust2);

                    // Fine soot/rust micro-flecks and crisp enamel grain (pixel-scale, no blocky squares).
                    var micro = Hash2D(px, py, seed + 307);
                    var fleckNoise = FbmRot(nx * 28f + ox2, ny * 28f + oy2, seed + 353);
                    var fleck = SmoothStep(0.71f, 0.84f, fleckNoise) * (0.18f + 0.25f * SmoothStep(0.35f, 0.96f, r));
                    cr = Lerp(cr, 0.16f, fleck);
                    cg = Lerp(cg, 0.115f, fleck);
                    cb = Lerp(cb, 0.075f, fleck);

                    // Subtle high-frequency pixel dust grain (like aged matte enamel).
                    var grain = (micro - 0.5f) * 0.048f;
                    cr += grain;
                    cg += grain * 0.95f;
                    cb += grain * 0.88f;

                    // Ragged recessed bezel-rim soot shadow (dark greasy ring tucked under the brass bezel).
                    var rimR = r + (nStain - 0.5f) * 0.075f + (nDetail - 0.5f) * 0.030f;
                    var rim = SmoothStep(0.74f, 1.00f, rimR);
                    var rimSoot = rim * rim * (0.58f + 0.24f * nCloud);
                    cr = Lerp(cr, 0.12f, rimSoot);
                    cg = Lerp(cg, 0.095f, rimSoot);
                    cb = Lerp(cb, 0.070f, rimSoot);

                    // Overall warm cab exposure match so our face blends seamlessly beside stock gauges.
                    var shade = 0.89f - 0.06f * nCloud;
                    var idxPx = rowBase + px * 4;
                    pixels[idxPx] = ToByte(cr * shade);
                    pixels[idxPx + 1] = ToByte(cg * shade);
                    pixels[idxPx + 2] = ToByte(cb * shade);
                    pixels[idxPx + 3] = 255;
                }
            }

            if (everyCore)
                Parallel.For(0, size, Row);
            else
                for (var py = 0; py < size; py++)
                    Row(py);

            return pixels;
        }

        public static int SubdivisionsPerStep(int majorCount)
        {
            if (majorCount <= 8)
                return 10;
            if (majorCount <= 15)
                return 5;
            return 2;
        }

        private static float WrapPositive(float angle)
        {
            const float twoPi = 2f * (float)Math.PI;
            var wrapped = angle % twoPi;
            return wrapped < 0f ? wrapped + twoPi : wrapped;
        }

        private static float BandCoverage(float r, float rMin, float rMax, float pxWidth)
        {
            var lo = SmoothStep(rMin - pxWidth * 0.85f, rMin + pxWidth * 0.85f, r);
            var hi = SmoothStep(rMax + pxWidth * 0.85f, rMax - pxWidth * 0.85f, r);
            return lo * hi;
        }

        // Rotated 5-octave smooth gradient/value FBM; rotating each octave by an orthonormal
        // 3-4-5 matrix (0.8, -0.6; 0.6, 0.8) prevents axis-aligned grid artifacts.
        private static float FbmRot(float x, float y, int seed)
        {
            var sum = 0f;
            var amp = 0.50f;
            var norm = 0f;
            var px = x;
            var py = y;
            for (var o = 0; o < 5; o++)
            {
                sum += amp * SmoothNoise(px, py, seed + o * 131);
                norm += amp;
                var rx = (0.8f * px - 0.6f * py) * 2.04f + 3.17f;
                var ry = (0.6f * px + 0.8f * py) * 2.04f + 5.41f;
                px = rx;
                py = ry;
                amp *= 0.50f;
            }
            return sum / norm;
        }

        // Quintic-interpolated value noise (C2 continuous, no ridge creases).
        private static float SmoothNoise(float x, float y, int seed)
        {
            var ix = (int)Math.Floor(x);
            var iy = (int)Math.Floor(y);
            var fx = x - ix;
            var fy = y - iy;
            var ux = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f);
            var uy = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            var a = Hash2D(ix, iy, seed);
            var b = Hash2D(ix + 1, iy, seed);
            var c = Hash2D(ix, iy + 1, seed);
            var d = Hash2D(ix + 1, iy + 1, seed);
            return Lerp(Lerp(a, b, ux), Lerp(c, d, ux), uy);
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static float Hash01(int seed, int salt) => Hash2D(seed, salt, 7919);

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            if (Math.Abs(edge1 - edge0) < 1e-6f)
                return x < edge0 ? 0f : 1f;
            var t = Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static byte ToByte(float v)
        {
            var n = (int)Math.Round(Clamp01(v) * 255f);
            return (byte)(n < 0 ? 0 : n > 255 ? 255 : n);
        }
    }
}
