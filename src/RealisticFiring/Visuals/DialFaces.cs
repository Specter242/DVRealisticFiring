using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The pixels of our gauges' faces (<see cref="GaugeFaceArt"/>), some 700 ms
    /// each on one core: the most of the frame a stoker, feed pump, or booster
    /// S282's cab was fitted in (tracker #436). The S282's are drawn early, off
    /// the main thread; any other, or one wanted sooner, on every core at once.
    /// The picture is the same either way. A face is in metric units or the
    /// <c>alternate</c> ones; the public build has only the first, and no name
    /// for the other (scripts/check-public-dll.py).
    /// </summary>
    internal static class DialFaces
    {
        // The S282's boiler pressure gauge's sweep, which all of these are copies
        // of, radians: from half past seven round to half past four, as
        // StokerGauges.LiveScale measures it in the game (job 7347: within 0.4
        // mrad, by the rounding of places far from the origin). A gauge at any
        // other is drawn as it is asked for.
        private const float S282Start = -0.75f * Mathf.PI;
        private const float S282Sweep = -1.5f * Mathf.PI;

        private static readonly PressureDial[] OnS282 =
        {
            PressureDial.FeedPump, PressureDial.Stoker, PressureDial.FrontJets, PressureDial.Fines, PressureDial.Booster, PressureDial.Feedwater,
        };

        private sealed class Face
        {
            public PressureDial Layout;
            public bool Alternate;
            public Color32[] Pixels;
        }

        // Drawn and not yet asked for.
        private static readonly List<Face> Early = new List<Face>();
        private static readonly HashSet<bool> begun = new HashSet<bool>();

        /// <summary>
        /// Whether two gauges' sweeps are the same to the eye, 1 mrad (a quarter
        /// of a pixel at the rim): the same gauge measures a little differently
        /// in each cab, and was drawn again for one that rounded the other way.
        /// </summary>
        internal static bool Same(float start, float sweep, float otherStart, float otherSweep) =>
            Mathf.Abs(start - otherStart) <= 0.001f && Mathf.Abs(sweep - otherSweep) <= 0.001f;

        /// <summary>Draws the S282's faces in these units; from a background thread.</summary>
        internal static void DrawEarly(bool alternate)
        {
            lock (Early)
                if (!begun.Add(alternate))
                    return;
            foreach (var layout in OnS282)
            {
                var pixels = Draw(layout, alternate, S282Start, S282Sweep, false);
                lock (Early)
                    Early.Add(new Face { Layout = layout, Alternate = alternate, Pixels = pixels });
            }
        }

        /// <summary>A face's pixels, for its caller to keep as a texture.</summary>
        internal static Color32[] Pixels(PressureDial layout, bool alternate, float start, float sweep)
        {
            if (OnS282.Contains(layout) && Same(start, sweep, S282Start, S282Sweep))
            {
                lock (Early)
                {
                    var face = Early.FirstOrDefault(f => f.Layout == layout && f.Alternate == alternate);
                    if (face != null)
                    {
                        Early.Remove(face);
                        return face.Pixels;
                    }
                }
                // The units changed since the mod loaded: the rest in these, behind this one.
                ModelFiles.InBackground(() => DrawEarly(alternate));
            }
            return Draw(layout, alternate, start, sweep, true);
        }

        private static Color32[] Draw(PressureDial layout, bool alternate, float start, float sweep, bool everyCore)
        {
            const int size = GaugeFaceArt.DefaultSize;
#if PUBLIC_RELEASE
            var raw = layout.Render(size, start, sweep, everyCore);
#else
            var raw = layout.Render(size, alternate, start, sweep, everyCore);
#endif
            var colors = new Color32[size * size];
            for (var i = 0; i < colors.Length; i++)
            {
                var p = i * 4;
                colors[i] = new Color32(raw[p], raw[p + 1], raw[p + 2], raw[p + 3]);
            }
            return colors;
        }
    }
}
