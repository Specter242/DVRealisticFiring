#if !PUBLIC_RELEASE
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The drifting needle shares the engine's chest instrument. Leave the game and an
    /// active MurphyImperial face in charge whenever they already show the requested units.
    /// Otherwise cover only the paint and turn the hand after the port reader has run.
    /// Never feed psi back into Indicator.Value, the drift filter or the simulation.
    /// </summary>
    internal sealed class ChestDial : MonoBehaviour
    {
        private IndicatorGauge gauge;
        private Transform pivot, parent, cab;
        private PressureDial layout;
        private GameObject face;
        private MeshRenderer companion;
        private int children = -1;
        private bool covering, hidden;
        private Vector3 original, lift;

        internal static void Attach(IndicatorGauge gauge, Transform cab)
        {
            if (gauge == null || gauge.needle == null || gauge.GetComponent<ChestDial>() != null)
                return;
            // The stock and supported maker pressure readers use absolute bar, zero at 1.
            if (!Mathf.Approximately(gauge.minValue, 1f) || gauge.maxValue <= 1f || gauge.maxValue > 50f)
                return;
            var dial = gauge.gameObject.AddComponent<ChestDial>();
            dial.gauge = gauge;
            dial.cab = cab;
            dial.pivot = gauge.needle;
            dial.parent = dial.pivot.parent;
            dial.original = dial.pivot.localPosition;
            dial.layout = PressureDial.Chest(gauge.maxValue - 1f);
        }

        private void LateUpdate()
        {
            if (pivot == null || parent == null || gauge == null)
                return;
            // The companion adds its disc after IndicatorPortReader.Init, and can add
            // a CCL disc later when its cab scope changes. The disc is a pivot sibling.
            if (children != parent.childCount)
            {
                children = parent.childCount;
                companion = parent.Find("MurphyImperialDial_SteamChest")?.GetComponent<MeshRenderer>();
            }
            bool hasPsi = companion != null && companion.gameObject.activeSelf;
            bool wantPsi = ShownUnits.Readout.Imperial;
            bool cover = wantPsi && !hasPsi;
            bool hide = !wantPsi && hasPsi;
            if (cover != covering)
            {
                if (cover && face == null)
                    MakeFace();
                face.SetActive(cover);
                // An active companion has already positioned its own blade.
                if (!hasPsi)
                    pivot.localPosition = cover ? original + lift : original;
                covering = cover;
                if (!cover && !hasPsi)
                    Turn(false);
            }
            if (hide != hidden)
            {
                if (companion != null)
                    companion.forceRenderingOff = hide;
                hidden = hide;
                if (!hide && hasPsi)
                    RefreshNeedle(gauge, gauge.Value);
            }
            if (cover || hide)
                Turn(cover);
        }

        private static readonly System.Action<IndicatorGauge, float> RefreshNeedle =
            (System.Action<IndicatorGauge, float>)System.Delegate.CreateDelegate(typeof(System.Action<IndicatorGauge, float>),
                HarmonyLib.AccessTools.Method(typeof(IndicatorGauge), "SetNeedleRotation"));

        private void Turn(bool imperial)
        {
            var angle = layout.For(imperial).Angle(gauge.Value - 1f, gauge.minAngle, gauge.maxAngle);
            pivot.localRotation = Quaternion.AngleAxis(angle, gauge.rotationAxis);
        }

        private void MakeFace()
        {
            var axis = gauge.rotationAxis.normalized;
            var normal = parent.TransformDirection(axis) * Mathf.Sign(gauge.maxAngle - gauge.minAngle);
            var up = Vector3.ProjectOnPlane(cab.up, normal).normalized;
            var blade = pivot.GetComponentInChildren<MeshFilter>(true);
            var mesh = blade != null ? blade.sharedMesh : null;
            // Measured steam bezels, in meters relative to the unlifted pivot.
            float radius = .04135f, depth = -.00141f, raise = 0f;
            switch (mesh != null ? mesh.name.Replace(" (Instance)", "") : "")
            {
                case "s282_needle_chest_pressure": depth = -.00041f; raise = .001f; break;
                case "s060_needle_chest_pressure": break;
                case "needle type 1.002":
                case "needle type 1.003":
                case "needle type 1.004":
                case "needle type 2.004":
                    radius = .06441f; depth = .00055f; raise = .00115f; break;
                default:
                    if (mesh != null)
                        radius = Mathf.Clamp(blade.transform.TransformVector(Vector3.up * mesh.bounds.max.y).magnitude * 1.18f, .018f, .11f);
                    break;
            }
            lift = parent.InverseTransformVector(normal * raise);
            face = new GameObject("RealisticFiring steam chest") { layer = pivot.gameObject.layer };
            var t = face.transform;
            t.SetParent(parent, false);
            t.localPosition = original + parent.InverseTransformVector(normal * depth);
            t.rotation = Quaternion.LookRotation(-normal, up);
            t.localScale = new Vector3(radius / t.lossyScale.x, radius / t.lossyScale.y, 1f);
            // Some maker cabs put the zero angle in the parent transform.
            var zero = parent.TransformDirection(Quaternion.AngleAxis(gauge.minAngle, axis) * Vector3.up);
            float start = Mathf.Atan2(Vector3.Dot(zero, t.up), Vector3.Dot(zero, t.right));
            float sweep = -Mathf.Abs(gauge.maxAngle - gauge.minAngle) * Mathf.Deg2Rad;
            face.AddComponent<MeshFilter>().sharedMesh = StokerGauges.Disc();
            face.AddComponent<MeshRenderer>().sharedMaterial = StokerGauges.DialFaceMaterial(layout, true, start, sweep);
        }

        private void OnDestroy()
        {
            if (hidden && companion != null)
                companion.forceRenderingOff = false;
            if (covering && pivot != null)
                pivot.localPosition = original;
            if (face != null)
                Destroy(face);
        }
    }
}
#endif
