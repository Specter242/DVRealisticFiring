using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using TMPro;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    /// <summary>
    /// The stoker's gauges beside the jet manifold, as on the Standard HT: the
    /// stoker engine's, a duplex gauge for the two front jets (red hand left,
    /// blue hand right), and the fine-coal jet's; the back jets had none.
    /// Each is the stock S282's boiler pressure gauge at half size with its
    /// printed dial swapped for a blank face and our own bar scale, its needle
    /// driven from the stoker's last tick instead of a sim port. Each hand is
    /// a solid tapered needle with a boss, on its own layer over the face
    /// (#201, <see cref="GaugeHandMesh"/>).
    /// </summary>
    internal static class StokerGauges
    {
        private const string SourceGauge = "Swivelables/Pressuremeter";
        private const string SourceNeedle = "I_BoilerPressure";
        private const string SourceDial = "s282_label_pressuremeter";
        private const string SourceLabelText = "LocoS282A_Interior_Labels/Blower/Label_RM_1/Text";

        private const float NeedleUpdateThresholdBar = 0.005f;

        private const float Scale = 0.5f;
        private const float Column = 0.165f;
        private const float Depth = 0.035f;

        // Where the numbers sit (inside the r=0.705 major tick inner tips), and the title, as shares of the dial's radius.
        private const float NumberRadius = 0.56f;
        private const float TitleDrop = 0.35f;

        private static readonly Color Face = new Color(0.84f, 0.80f, 0.69f);
        private static readonly Color Ink = new Color(0.08f, 0.07f, 0.06f);
        private static readonly Color RedHand = new Color(0.75f, 0.08f, 0.05f);
        private static readonly Color BlueHand = new Color(0.1f, 0.35f, 0.85f);
        private static readonly Color BlackHand = new Color(0.05f, 0.05f, 0.05f);

        /// <summary>The solid hand each of our gauges' needles wears (#201).</summary>
        internal const string HandName = "RealisticFiring hand";

        private static Mesh disc;
        private static Material faceMaterial;
        private static readonly Dictionary<(int, int, int, int, int), Material> dialFaceMaterials = new Dictionary<(int, int, int, int, int), Material>();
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
            public Spec(float y, string title, float fullScale, float step, params (Reading Reading, Color? Tint)[] hands)
            {
                Y = y;
                Title = title;
                FullScale = fullScale;
                Step = step;
                Hands = hands;
            }

            public float Y { get; }
            public string Title { get; }
            public float FullScale { get; }
            public float Step { get; }
            public (Reading Reading, Color? Tint)[] Hands { get; }
        }

        private static readonly Spec[] Gauges =
        {
            new Spec(0.03f, "STOKER\nbar", 7f, 1f, (Reading.Engine, null)),
            new Spec(-0.08f, "FRONT JETS\n<color=#BF140D>L</color>/<color=#1A59D9>R</color> bar", 5f, 1f,
                (Reading.LeftFront, RedHand), (Reading.RightFront, BlueHand)),
            new Spec(-0.19f, "FINES\nbar", 5f, 1f, (Reading.Fines, null)),
        };

        /// <summary>
        /// Gauges built in an inactive manifold, waiting for their scales:
        /// TextMeshPro sets its own text box size when it wakes, so the scales
        /// are written once the manifold is active.
        /// </summary>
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
            if (!Sources(cabPrefab, out var source, out var font))
                return built;

            var driver = frame.gameObject.AddComponent<StokerGaugeDriver>();
            driver.Car = car;
            for (var n = 0; n < Gauges.Length; n++)
            {
                var spec = Gauges[n];
                var needles = Clone(frame, source, font, built, positions != null ? positions[n] : new Vector3(Column, spec.Y, Depth), spec.Title, spec.FullScale, spec.Step,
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
        public static Built BuildOne(Transform frame, Transform cabPrefab, Vector3 at, string title, float fullScaleBar, float stepBar, System.Func<float> readBar)
        {
            var built = new Built();
            if (!Sources(cabPrefab, out var source, out var font))
                return built;
            var needles = Clone(frame, source, font, built, at, title, fullScaleBar, stepBar, new Color?[] { null });
            var driver = needles[0].gameObject.AddComponent<FuncGaugeDriver>();
            driver.Needle = needles[0];
            driver.ReadBar = readBar;
            return built;
        }

        private static bool Sources(Transform cabPrefab, out Transform source, out TextMeshPro font)
        {
            source = cabPrefab.Find(SourceGauge);
            var labelText = cabPrefab.Find(SourceLabelText);
            font = labelText != null ? labelText.GetComponent<TextMeshPro>() : null;
            return source != null && source.Find(SourceNeedle) != null;
        }

        // The S282's pressure gauge at half size at a point in the frame, with
        // a needle per hand (tinted when given), its dial blanked and its scale
        // and title queued for writing.
        private static List<IndicatorGauge> Clone(Transform frame, Transform source, TextMeshPro font, Built built, Vector3 at,
            string title, float fullScale, float step, Color?[] tints)
        {
            var gauge = Object.Instantiate(source.gameObject, frame, false).transform;
            CopiedMaterials.Own(gauge.gameObject);
            gauge.name = "gauge " + title.Split('\n')[0];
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
                needles[i].maxValue = fullScale;
                // The stock needle's tint, for a gauge whose solid hands can't be built.
                if (tints[i] is Color tint)
                    foreach (var renderer in needles[i].GetComponentsInChildren<Renderer>(true))
                        renderer.sharedMaterial = HandMaterial(tint);
            }

            var spec = new Spec(at.y, title, fullScale, step);
            var dial = gauge.Find(SourceDial);
            var dialFilter = dial != null ? dial.GetComponent<MeshFilter>() : null;
            if (dialFilter != null && dialFilter.sharedMesh != null)
            {
                BlankFace(dial, dialFilter.sharedMesh.bounds);
                SolidHands(gauge, dial, dialFilter.sharedMesh.bounds, needles, tints);
                if (font != null)
                {
                    var needle = needles[0];
                    built.Add(() => WriteScale(gauge, dial, dialFilter.sharedMesh.bounds, needle, spec, font));
                }
            }
            built.Count++;
            return needles;
        }

        // Swaps the printed dial for a blank face just in front of it.
        private static void BlankFace(Transform dial, Bounds bounds)
        {
            dial.GetComponent<Renderer>().enabled = false;

            // The face lies just in front of where the printed dial was.
            var radius = Mathf.Max(bounds.extents.x, bounds.extents.y);
            var face = new GameObject("face").transform;
            face.SetParent(dial, false);
            face.localPosition = bounds.center - new Vector3(0f, 0f, 0.0006f);
            face.localScale = new Vector3(radius, radius, 1f);
            face.gameObject.AddComponent<MeshFilter>().sharedMesh = Disc();
            face.gameObject.AddComponent<MeshRenderer>().sharedMaterial = FaceMaterial();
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

        // Writes the scale where the needle actually points at each value, applies
        // a matching weathered dial texture with major/medium/minor hatch marks, and
        // places the title below the pivot.
        private static void WriteScale(Transform gauge, Transform dial, Bounds bounds, IndicatorGauge needle, Spec spec, TextMeshPro font)
        {
            if (gauge == null || needle == null)
                return;
            var radius = Mathf.Max(bounds.extents.x, bounds.extents.y);
            var center = dial.TransformPoint(bounds.center - new Vector3(0f, 0f, 0.0012f));
            var worldRadius = dial.TransformVector(new Vector3(radius, 0f, 0f)).magnitude;
            var pivot = needle.needle != null ? needle.needle : needle.transform;

            // Measure the exact needle start and continuous sweep angles in the dial's local (right, up) plane
            // so the painted graduation hatch marks align exactly with where the needle points.
            var a0 = NeedleAngle(needle, pivot, dial, 0f);
            var aMid = NeedleAngle(needle, pivot, dial, spec.FullScale * 0.5f);
            var a1 = NeedleAngle(needle, pivot, dial, spec.FullScale);
            var sweep = DeltaAngleRad(a0, aMid) + DeltaAngleRad(aMid, a1);
            var faceObj = dial.Find("face");
            var faceRenderer = faceObj != null ? faceObj.GetComponent<MeshRenderer>() : null;
            if (faceRenderer != null && Mathf.Abs(sweep) > 0.1f)
                faceRenderer.sharedMaterial = DialFaceMaterial(spec.FullScale, spec.Step, a0, sweep, StableSeed(spec.Title));

            for (var value = 0f; value <= spec.FullScale + 0.01f; value += spec.Step)
            {
                needle.Value = value;
                var direction = Vector3.ProjectOnPlane(NeedleTip(pivot) - pivot.position, dial.forward).normalized;
                Text(gauge, font, value.ToString("0"), center + direction * worldRadius * NumberRadius, dial, worldRadius * 0.40f, worldRadius * 0.22f, bold: true);
            }
            needle.Value = 0f;
            Text(gauge, font, spec.Title, center - dial.up * worldRadius * TitleDrop, dial, worldRadius * 0.88f, worldRadius * 0.30f, bold: false);
        }

        private static float NeedleAngle(IndicatorGauge needle, Transform pivot, Transform dial, float value)
        {
            needle.Value = value;
            var dir = Vector3.ProjectOnPlane(NeedleTip(pivot) - pivot.position, dial.forward).normalized;
            return Mathf.Atan2(Vector3.Dot(dir, dial.up), Vector3.Dot(dir, dial.right));
        }

        private static float DeltaAngleRad(float from, float to)
        {
            var d = (to - from) % (2f * Mathf.PI);
            if (d > Mathf.PI) d -= 2f * Mathf.PI;
            if (d <= -Mathf.PI) d += 2f * Mathf.PI;
            return d;
        }

        private static int StableSeed(string text)
        {
            unchecked
            {
                var h = 2166136261u;
                if (!string.IsNullOrEmpty(text))
                    foreach (var ch in text)
                        h = (h ^ ch) * 16777619u;
                return (int)h;
            }
        }

        private static Material DialFaceMaterial(float fullScale, float step, float startRad, float sweepRad, int seed)
        {
            var key = (
                Mathf.RoundToInt(fullScale * 100f),
                Mathf.RoundToInt(step * 100f),
                Mathf.RoundToInt(startRad * Mathf.Rad2Deg * 2f),
                Mathf.RoundToInt(sweepRad * Mathf.Rad2Deg * 2f),
                seed
            );
            if (dialFaceMaterials.TryGetValue(key, out var mat) && mat != null && mat.mainTexture != null)
                return mat;

            const int size = GaugeFaceArt.DefaultSize;
            var pixels = GaugeFaceArt.RenderPixels(size, fullScale, step, startRad, sweepRad, seed);
            var colors = new Color32[size * size];
            for (var i = 0; i < colors.Length; i++)
            {
                var p = i * 4;
                colors[i] = new Color32(pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]);
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = $"RealisticFiring gauge dial {fullScale:0}bar",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 4,
            };
            tex.SetPixels32(colors);
            tex.Apply(true, true);

            mat = new Material(Shader.Find("Standard"))
            {
                name = $"RealisticFiring gauge face {fullScale:0}bar",
                color = Color.white,
                mainTexture = tex,
            };
            mat.SetFloat("_Glossiness", 0.16f);
            mat.SetFloat("_Metallic", 0f);
            dialFaceMaterials[key] = mat;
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

        // Text measured once laid out and scaled to fit the given world size,
        // whatever TextMeshPro's own units are. The parent must be active.
        private static void Text(Transform parent, TextMeshPro font, string text, Vector3 position, Transform facing, float width, float height, bool bold)
        {
            var go = new GameObject("text " + text.Replace('\n', ' '));
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.font = font.font;
            tmp.fontSharedMaterial = font.fontSharedMaterial;
            tmp.richText = true;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.text = text;
            tmp.color = Ink;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = false;
            tmp.fontSize = 10f;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.ForceMeshUpdate();
            var size = tmp.textBounds.size;
            if (!(size.x > 0f) || !(size.y > 0f))
            {
                Object.Destroy(go);
                return;
            }
            var parentScale = parent.lossyScale.x;
            go.transform.localScale = Vector3.one * Mathf.Min(width / (size.x * parentScale), height / (size.y * parentScale));
            // TextMeshPro reads from its +z side's back; face the viewer, upright.
            go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(facing.forward, facing.up));
        }

        // A unit disc facing −z (toward the viewer): clockwise as seen from −z,
        // Unity's front face.
        private static Mesh Disc()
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

        private static Material FaceMaterial()
        {
            if (faceMaterial != null)
                return faceMaterial;
            faceMaterial = new Material(Shader.Find("Standard")) { name = "RealisticFiring gauge face", color = Face };
            faceMaterial.SetFloat("_Glossiness", 0.2f);
            return faceMaterial;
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
