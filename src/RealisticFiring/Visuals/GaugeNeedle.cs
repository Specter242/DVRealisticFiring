using System;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// A drawn gauge's needle (the S282 converted to oil: the atomizer's
    /// steam, the tender's oil), turned to what it reads: its piece modeled
    /// about its pivot, pointing up the dial, facing whoever reads it.
    /// </summary>
    internal sealed class GaugeNeedle : MonoBehaviour
    {
        // The needle follows its reading over this time, s, as a damped gauge does.
        private const float Lag = 0.4f;

        private Func<float> read;
        private Quaternion face;
        private float from, to, low, high, angle;
        private bool set;
#if !PUBLIC_RELEASE
        private MeshRenderer[] dials;
        private Material metric;
        private bool imperial;
#endif

        // Both cab conversions use the 0–18 bar face on the stock gauge atlas.
        // Keep the original mesh, UVs and metric material intact for switching back.
        internal static GaugeNeedle FitAtomizer(Transform hand, S282OilTenderData.Gauge gauge,
            Material gaugeAtlas, RealisticOilFirebox oil)
        {
            var needle = Fit(hand, gauge, () => oil != null ? AtomizerGaugeBar(oil) : 0f);
#if !PUBLIC_RELEASE
            // All the cab's gauge-atlas pieces are the atomizer face. Match the
            // installed donor material so alternate names and both LODs stay in sync.
            if (gaugeAtlas != null)
            {
                needle.dials = hand.parent.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r.sharedMaterial == gaugeAtlas).ToArray();
                needle.metric = gaugeAtlas;
                needle.LateUpdate();
            }
#endif
            return needle;
        }

        /// <summary>
        /// The atomizer's gauge, bar: the steam behind the atomizer valve, the
        /// boiler's (or the shed line's, stronger), let through as far as the
        /// valve is open against the burner's nozzle, about a third the nozzle's
        /// bore at full open (inferred).
        /// </summary>
        internal static float AtomizerGaugeBar(RealisticOilFirebox oil)
        {
            var supply = Mathf.Max(0f, oil.BoilerPressure - 1f);
            if (oil.Model.OnSteamLine)
                supply = Mathf.Max(supply, RealisticOilFirebox.SteamLinePressure - 1f);
            var open = 3f * oil.AtomizerValve;
            return supply * open * open / (open * open + 1f);
        }

        /// <summary>Places <paramref name="hand"/> at <paramref name="gauge"/>'s pivot and turns it to <paramref name="reading"/> each frame.</summary>
        internal static GaugeNeedle Fit(Transform hand, S282OilTenderData.Gauge gauge, Func<float> reading)
        {
            hand.localPosition = new Vector3(gauge.Pivot[0], gauge.Pivot[1], gauge.Pivot[2]);
            var needle = hand.gameObject.AddComponent<GaugeNeedle>();
            needle.face = Quaternion.LookRotation(new Vector3(gauge.Normal[0], gauge.Normal[1], gauge.Normal[2]),
                new Vector3(gauge.Up[0], gauge.Up[1], gauge.Up[2]));
            needle.from = gauge.From;
            needle.to = gauge.To;
            needle.low = gauge.Reads[0];
            needle.high = gauge.Reads[1];
            needle.read = reading;
            needle.LateUpdate();
            return needle;
        }

        /// <summary>Its angle now, degrees clockwise from up as read.</summary>
        internal float Angle => angle;

        private void LateUpdate()
        {
#if !PUBLIC_RELEASE
            if (dials != null && dials.Length != 0 && imperial != ShownUnits.Readout.Imperial)
            {
                imperial = ShownUnits.Readout.Imperial;
                var material = imperial
                    ? StokerGauges.DialFaceMaterial(PressureDial.Atomizer, true, (90f - from) * Mathf.Deg2Rad, (from - to) * Mathf.Deg2Rad)
                    : metric;
                foreach (var dial in dials)
                    if (dial != null)
                        dial.sharedMaterial = material;
                high = PressureDial.Atomizer.For(imperial).FullScaleBar;
                set = false; // Never damp across two different scales, even with time paused.
            }
#endif
            float value;
            try
            {
                value = read != null ? read() : low;
            }
            catch (Exception)
            {
                value = low;
            }
            var target = Mathf.Lerp(from, to, Mathf.InverseLerp(low, high, value));
            angle = set ? angle + (target - angle) * (1f - Mathf.Exp(-Time.deltaTime / Lag)) : target;
            set = true;
            // Clockwise as read, about the face's normal toward the reader.
            transform.localRotation = face * Quaternion.AngleAxis(angle, Vector3.forward);
        }
    }
}
