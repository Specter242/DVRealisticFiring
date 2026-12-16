using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The stoker's gauges beside the jet manifold, as on the Standard HT: the
    /// stoker engine's, a duplex gauge for the two front jets (red hand left,
    /// blue hand right), and the fine-coal jet's; the back jets had none.
    /// Each is the stock S282's boiler pressure gauge at half size with its
    /// printed dial swapped for a blank face and our own pressure scale, its needle
    /// driven from the stoker's last tick instead of a sim port. Each hand is
    /// a solid tapered needle with a boss, on its own layer over the face
    /// (#201, <see cref="GaugeHandMesh"/>).
    /// </summary>
    internal static class StokerGauges
    {
        private const string SourceGauge = "Swivelables/Pressuremeter";
        private const string SourceNeedle = "I_BoilerPressure";
        private const string SourceDial = "s282_label_pressuremeter";
        private const float NeedleUpdateThresholdBar = 0.005f;

        private const float Scale = 0.5f;
        private const float Column = 0.165f;
        private const float Depth = 0.035f;

        private static readonly Color RedHand = new Color(0.75f, 0.08f, 0.05f);
        private static readonly Color BlueHand = new Color(0.1f, 0.35f, 0.85f);
        private static readonly Color BlackHand = new Color(0.05f, 0.05f, 0.05f);

        /// <summary>The solid hand each of our gauges' needles wears (#201).</summary>
        internal const string HandName = "RealisticFiring hand";

        private static Mesh disc;
        private static readonly Dictionary<Color, Material> handMaterials = new Dictionary<Color, Material>();
        private static readonly Dictionary<(int, int), Mesh> handMeshes = new Dictionary<(int, int), Mesh>();

        internal enum Reading
        {
            Engine,
            LeftFront,
            RightFront,
            Fines,
        }

        private sealed class Spec
        {
            public Spec(float y, PressureDial layout, params (Reading Reading, Color? Tint)[] hands)
            {
                Y = y;
                Layout = layout;
                Hands = hands;
            }

            public float Y { get; }
            public PressureDial Layout { get; }
            public (Reading Reading, Color? Tint)[] Hands { get; }
        }

        private static readonly Spec[] Gauges =
        {
            new Spec(0.03f, PressureDial.Stoker, (Reading.Engine, null)),
            new Spec(-0.08f, PressureDial.FrontJets, (Reading.LeftFront, RedHand), (Reading.RightFront, BlueHand)),
            new Spec(-0.19f, PressureDial.Fines, (Reading.Fines, null)),
        };

        /// <summary>Calibrate the hands once their frame is active in the cab.</summary>
        internal sealed class Built
        {
            private readonly List<System.Action> scales = new List<System.Action>();

            public int Count { get; set; }

            public void Add(System.Action scale) => scales.Add(scale);

            /// <summary>Writes every gauge's scale and title; call once the manifold is active.</summary>
            public void WriteScales()
            {
                foreach (var scale in scales)
                    scale();
                scales.Clear();
            }
        }

        /// <summary>Builds the gauges in the manifold's frame, which must still be inactive.</summary>
        public static Built Build(Transform frame, Transform cabPrefab, TrainCar car, IReadOnlyList<Vector3> positions = null)
        {
            if (positions != null && positions.Count != Gauges.Length)
                throw new System.ArgumentException("Each stoker gauge needs one seat", nameof(positions));
            var built = new Built();
            if (!Sources(cabPrefab, out var source))
                return built;

            var driver = frame.gameObject.AddComponent<StokerGaugeDriver>();
            driver.Car = car;
            for (var n = 0; n < Gauges.Length; n++)
            {
                var spec = Gauges[n];
                var needles = Clone(frame, source, built, positions != null ? positions[n] : new Vector3(Column, spec.Y, Depth), spec.Layout,
                    spec.Hands.Select(h => h.Tint).ToArray());
                for (var i = 0; i < needles.Count; i++)
                    driver.Add(needles[i], spec.Hands[i].Reading);
            }
            return built;
        }

        /// <summary>
        /// One gauge at a point in a frame that must still be inactive, its
        /// hand and scale reading a pressure in bar gauge.
        /// </summary>
        public static Built BuildOne(Transform frame, Transform cabPrefab, Vector3 at, PressureDial layout, System.Func<float> readBar)
        {
            var built = new Built();
            if (!Sources(cabPrefab, out var source))
                return built;
            var needles = Clone(frame, source, built, at, layout, new Color?[] { null });
            var driver = needles[0].gameObject.AddComponent<FuncGaugeDriver>();
            driver.Needle = needles[0];
            driver.ReadBar = readBar;
            return built;
        }

        private static bool Sources(Transform cabPrefab, out Transform source)
        {
            source = cabPrefab.Find(SourceGauge);
            return source != null && source.Find(SourceNeedle) != null;
        }

        // The S282's pressure gauge at half size at a point in the frame, with
        // a needle per hand (tinted when given), its dial blanked and its scale
        // and title queued for writing.
        private static List<IndicatorGauge> Clone(Transform frame, Transform source, Built built, Vector3 at,
            PressureDial layout, Color?[] tints)
        {
            var gauge = Object.Instantiate(source.gameObject, frame, false).transform;
            CopiedMaterials.Own(gauge.gameObject);
            gauge.name = "gauge " + layout.Title;
            gauge.localPosition = at;
            gauge.localRotation = Quaternion.identity;
            gauge.localScale = Vector3.one * Scale;

            var firstNeedle = gauge.Find(SourceNeedle);
            foreach (var reader in firstNeedle.GetComponents<MonoBehaviour>().Where(c => c.GetType().Name == "IndicatorPortReader").ToList())
                Object.DestroyImmediate(reader);
            var needles = new List<IndicatorGauge> { firstNeedle.GetComponent<IndicatorGauge>() };
            for (var i = 1; i < tints.Length; i++)
                needles.Add(Object.Instantiate(firstNeedle.gameObject, gauge, false).GetComponent<IndicatorGauge>());

            for (var i = 0; i < needles.Count; i++)
            {
                needles[i].minValue = 0f;
                needles[i].maxValue = layout.Metric.FullScaleBar;
                // The stock needle's tint, for a gauge whose solid hands can't be built.
                if (tints[i] is Color tint)
                    foreach (var renderer in needles[i].GetComponentsInChildren<Renderer>(true))
                        renderer.sharedMaterial = HandMaterial(tint);
            }

            var dial = gauge.Find(SourceDial);
            var dialFilter = dial != null ? dial.GetComponent<MeshFilter>() : null;
            if (dialFilter != null && dialFilter.sharedMesh != null)
            {
                var face = BlankFace(dial, dialFilter.sharedMesh.bounds);
                SolidHands(gauge, dial, dialFilter.sharedMesh.bounds, needles, tints);
                built.Add(() =>
                {
                    if (face != null)
                        face.gameObject.AddComponent<LiveScale>().Fit(face, layout, needles);
                });
            }
            built.Count++;
            return needles;
        }

        // Swaps the printed dial for a blank face just in front of it.
        private static MeshRenderer BlankFace(Transform dial, Bounds bounds)
        {
            dial.GetComponent<Renderer>().enabled = false;

            // The face lies just in front of where the printed dial was.
            var radius = Mathf.Max(bounds.extents.x, bounds.extents.y);
            var face = new GameObject("face").transform;
            face.SetParent(dial, false);
            face.localPosition = bounds.center - new Vector3(0f, 0f, 0.0006f);
            face.localScale = new Vector3(radius, radius, 1f);
            face.gameObject.AddComponent<MeshFilter>().sharedMesh = Disc();
            face.gameObject.layer = dial.gameObject.layer;
            return face.gameObject.AddComponent<MeshRenderer>();
        }

        // Gives each hand a solid tapered needle with a boss in place of the stock flat one (#201), each on
        // its own layer over the face (GaugeHandMesh), so two hands on a dial never share a plane. Built in
        // the stock gauge's units, under the hand's pivot so the game's gauge still turns it.
        private static void SolidHands(Transform gauge, Transform dial, Bounds bounds, List<IndicatorGauge> needles, Color?[] tints)
        {
            var reader = -dial.forward;
            var face = dial.TransformPoint(bounds.center - new Vector3(0f, 0f, 0.0006f));
            var unit = gauge.lossyScale.x;
            for (var i = 0; i < needles.Count; i++)
            {
                var pivot = needles[i].needle != null ? needles[i].needle : needles[i].transform;
                var along = Vector3.ProjectOnPlane(NeedleTip(pivot) - pivot.position, reader);
                if (along.sqrMagnitude < 1e-10f)
                    continue;
                var hand = new GameObject(HandName).transform;
                hand.SetParent(pivot, false);
                hand.position = pivot.position + reader * Vector3.Dot(face - pivot.position, reader);
                hand.rotation = Quaternion.LookRotation(reader, Vector3.Cross(reader, along.normalized));
                hand.localScale = Vector3.one * (unit / pivot.lossyScale.x);
                foreach (var renderer in pivot.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = false;
                hand.gameObject.AddComponent<MeshFilter>().sharedMesh = HandMesh(i, along.magnitude / unit);
                hand.gameObject.AddComponent<MeshRenderer>().sharedMaterial = HandMaterial(tints[i] ?? BlackHand);
            }
        }

        private static Mesh HandMesh(int layer, float length)
        {
            var key = (layer, Mathf.RoundToInt(length * 10000f));
            if (handMeshes.TryGetValue(key, out var mesh) && mesh != null)
                return mesh;
            var built = GaugeHandMesh.Build(GaugeHandMesh.ForLayer(layer, key.Item2 / 10000f));
            var vertices = new Vector3[built.VertexCount];
            var normals = new Vector3[built.VertexCount];
            for (var v = 0; v < built.VertexCount; v++)
            {
                vertices[v] = new Vector3(built.Positions[3 * v], built.Positions[3 * v + 1], built.Positions[3 * v + 2]);
                normals[v] = new Vector3(built.Normals[3 * v], built.Normals[3 * v + 1], built.Normals[3 * v + 2]);
            }
            mesh = new Mesh { name = $"RealisticFiring gauge hand {layer}" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.triangles = built.Triangles;
            mesh.RecalculateBounds();
            handMeshes[key] = mesh;
            return mesh;
        }

        // Calibrate in the actual dial plane once. Both hands always take gauge bar, so
        // changing a face changes only the bar span covered by a full sweep.
        private sealed class LiveScale : MonoBehaviour
        {
            private MeshRenderer face;
            private PressureDial layout;
            private List<IndicatorGauge> hands;
            private float start, sweep;
#if !PUBLIC_RELEASE
            private bool imperial;
#endif

            internal void Fit(MeshRenderer renderer, PressureDial spec, List<IndicatorGauge> needles)
            {
                face = renderer;
                layout = spec;
                hands = needles;
                var needle = hands[0];
                var pivot = needle.needle;
                var tip = pivot.InverseTransformPoint(NeedleTip(pivot));
                float Direction(float angle)
                {
                    var dir = pivot.parent.TransformVector(Quaternion.AngleAxis(angle, needle.rotationAxis)
                        * Vector3.Scale(pivot.localScale, tip));
                    return Mathf.Atan2(Vector3.Dot(dir, transform.up), Vector3.Dot(dir, transform.right)) * Mathf.Rad2Deg;
                }
                var a = Direction(needle.minAngle);
                var mid = Direction((needle.minAngle + needle.maxAngle) / 2f);
                start = a * Mathf.Deg2Rad;
                sweep = (Mathf.DeltaAngle(a, mid) + Mathf.DeltaAngle(mid, Direction(needle.maxAngle))) * Mathf.Deg2Rad;
#if PUBLIC_RELEASE
                Apply();
            }

            private void Apply()
            {
                var scale = layout.Metric;
                face.sharedMaterial = DialFaceMaterial(layout, start, sweep);
#else
                Apply(ShownUnits.Readout.Imperial);
            }

            private void LateUpdate()
            {
                if (imperial != ShownUnits.Readout.Imperial)
                    Apply(ShownUnits.Readout.Imperial);
            }

            private void Apply(bool usePsi)
            {
                imperial = usePsi;
                var scale = layout.For(imperial);
                face.sharedMaterial = DialFaceMaterial(layout, imperial, start, sweep);
#endif
                foreach (var hand in hands)
                {
                    hand.maxValue = scale.FullScaleBar;
                    // Indicator.Value defers rotation while paused. Align even on the settings screen.
                    hand.needle.localRotation = Quaternion.AngleAxis(scale.Angle(hand.Value, hand.minAngle, hand.maxAngle), hand.rotationAxis);
                }
            }
        }

#if PUBLIC_RELEASE
        private static readonly Dictionary<(string, float, int, int), Material> Faces =
            new Dictionary<(string, float, int, int), Material>();

        internal static Material DialFaceMaterial(PressureDial layout, float startRad, float sweepRad)
        {
            var scale = layout.Metric;
            var key = (layout.Title, scale.Max, Mathf.RoundToInt(startRad * 1000), Mathf.RoundToInt(sweepRad * 1000));
            if (Faces.TryGetValue(key, out var mat) && mat != null && mat.mainTexture != null)
                return mat;

            const int size = GaugeFaceArt.DefaultSize;
            var raw = layout.Render(size, startRad, sweepRad);
#else
        private static readonly Dictionary<(string, float, bool, int, int), Material> Faces =
            new Dictionary<(string, float, bool, int, int), Material>();

        internal static Material DialFaceMaterial(PressureDial layout, bool imperial, float startRad, float sweepRad)
        {
            var scale = layout.For(imperial);
            var key = (layout.Title, scale.Max, imperial, Mathf.RoundToInt(startRad * 1000), Mathf.RoundToInt(sweepRad * 1000));
            if (Faces.TryGetValue(key, out var mat) && mat != null && mat.mainTexture != null)
                return mat;

            const int size = GaugeFaceArt.DefaultSize;
            var raw = layout.Render(size, imperial, startRad, sweepRad);
#endif
            var colors = new Color32[size * size];
            for (var i = 0; i < colors.Length; i++)
            {
                var p = i * 4;
                colors[i] = new Color32(raw[p], raw[p + 1], raw[p + 2], raw[p + 3]);
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = $"RealisticFiring {layout.Title} {scale.Max:0} {scale.Unit}",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            // Upload mip 0 via SetPixels32 so Apply(true, true) generates the mip chain;
            // LoadRawTextureData on a mipmapped Texture2D rejects mip-0-only buffers.
            tex.SetPixels32(colors);
            tex.Apply(true, true);

            mat = new Material(Shader.Find("Standard")) { name = tex.name, mainTexture = tex };
            if (layout == PressureDial.Atomizer)
            {
                // The cab model's BAR_DIAL UV circle, centered at (.856, .364), radius .128.
                mat.mainTextureScale = Vector2.one / .256f;
                mat.mainTextureOffset = Vector2.one * .5f - new Vector2(.856f, .364f) / .256f;
            }
            mat.SetFloat("_Glossiness", 0.16f);
            mat.SetFloat("_Metallic", 0f);
            Faces[key] = mat;
            return mat;
        }

        // The stock needle's tip: the far end of its mesh along its longest axis.
        private static Vector3 NeedleTip(Transform pivot)
        {
            var filter = pivot.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f.name != HandName);
            if (filter == null || filter.sharedMesh == null)
                return pivot.position + pivot.up;
            var b = filter.sharedMesh.bounds;
            var axis = b.extents.x >= b.extents.y && b.extents.x >= b.extents.z ? 0 : b.extents.y >= b.extents.z ? 1 : 2;
            var tip = b.center;
            tip[axis] += (b.center[axis] < 0f ? -1f : 1f) * b.extents[axis];
            return filter.transform.TransformPoint(tip);
        }

        // A unit disc facing −z (toward the viewer): clockwise as seen from −z,
        // Unity's front face.
        internal static Mesh Disc()
        {
            if (disc != null)
                return disc;
            const int sides = 48;
            var vertices = new List<Vector3> { Vector3.zero };
            var uvs = new List<Vector2> { new Vector2(0.5f, 0.5f) };
            var triangles = new List<int>();
            for (var i = 0; i <= sides; i++)
            {
                var angle = 2f * Mathf.PI * i / sides;
                var x = Mathf.Cos(angle);
                var y = Mathf.Sin(angle);
                vertices.Add(new Vector3(x, y, 0f));
                uvs.Add(new Vector2(0.5f + 0.5f * x, 0.5f + 0.5f * y));
            }
            for (var i = 1; i <= sides; i++)
                triangles.AddRange(new[] { 0, i + 1, i });
            disc = new Mesh { name = "RealisticFiring disc" };
            disc.SetVertices(vertices);
            disc.SetNormals(Enumerable.Repeat(Vector3.back, vertices.Count).ToList());
            disc.SetUVs(0, uvs);
            disc.SetTriangles(triangles, 0);
            disc.RecalculateBounds();
            return disc;
        }

        private static Material HandMaterial(Color tint)
        {
            if (handMaterials.TryGetValue(tint, out var material) && material != null)
                return material;
            // The stock needle uses the shared gauge atlas and its occlusion
            // map. Paint the mesh directly so those textures cannot darken
            // its identifying color. Share one material per hand color.
            material = new Material(Shader.Find("Standard")) { name = "RealisticFiring gauge hand", color = tint };
            material.SetFloat("_Glossiness", 0.2f);
            handMaterials[tint] = material;
            return material;
        }

        /// <summary>Moves one gauge's hand to a reading, in bar gauge.</summary>
        internal sealed class FuncGaugeDriver : MonoBehaviour
        {
            public IndicatorGauge Needle { get; set; }

            public System.Func<float> ReadBar { get; set; }

            private void Update()
            {
                if (Needle == null || ReadBar == null)
                    return;
                var bar = ReadBar();
                if (Mathf.Abs(Needle.Value - bar) > NeedleUpdateThresholdBar)
                    Needle.Value = bar;
            }
        }

        /// <summary>Moves the gauges' hands to the stoker's last tick, with stroke pulsation on the engine gauge.</summary>
        internal sealed class StokerGaugeDriver : MonoBehaviour
        {
            private const float DefaultRevsPerSec = 1.5f;
            private const float DefaultWorkingPressure = 2.5f;

            private readonly List<(IndicatorGauge Needle, Reading Reading)> hands = new List<(IndicatorGauge, Reading)>();
            private readonly StokerGaugePulse enginePulse = new StokerGaugePulse();

            public TrainCar Car { get; set; }

            public void Add(IndicatorGauge needle, Reading reading) => hands.Add((needle, reading));

            private void Update()
            {
                if (!FireboxRegistry.TryGet(Car, out var firebox) || !(firebox.LastStoker is StokerFlow flow))
                    return;
                var spec = firebox.StokerModel?.Spec;
                var engineBar = enginePulse.Sample(
                    Time.deltaTime,
                    flow.EnginePressure,
                    firebox.StokerEngineSpeed,
                    spec != null ? spec.RevolutionsPerSecond : DefaultRevsPerSec,
                    spec != null ? spec.EngineWorkingPressure : DefaultWorkingPressure,
                    flow.Jammed);
                foreach (var (needle, reading) in hands)
                {
                    if (needle == null)
                        continue;
                    var bar = reading == Reading.Engine ? engineBar : Read(flow, reading);
                    if (Mathf.Abs(needle.Value - bar) > NeedleUpdateThresholdBar)
                        needle.Value = bar;
                }
            }

            private static float Read(StokerFlow flow, Reading reading)
            {
                switch (reading)
                {
                    case Reading.Engine: return flow.EnginePressure;
                    case Reading.LeftFront: return flow.LeftFrontPressure;
                    case Reading.RightFront: return flow.RightFrontPressure;
                    case Reading.Fines: return flow.FinesPressure;
                    default: return 0f;
                }
            }
        }
    }
}
