using System.Collections.Generic;
using System.Linq;
using DV;
using DV.Simulation.Controllers;
using DV.Simulation.Ports;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal static class FiremanGlassCab
    {
        internal const string RootName = "[RealisticFiring fireman's glass]";
        private const string SourceGlass = "Swivelables/WaterMeter";

        /// <summary>Marks the copy, so the stock glass's lookups pass it by.</summary>
        internal sealed class Mark : MonoBehaviour
        {
        }

        /// <summary>
        /// Where the fireman's glass stands from the stock glass, in the car frame, m: to the fireman's side past
        /// the try cocks, at the same height, so it shows the same water across the same span. Its foot stands just
        /// clear of the injector steam housing (x -0.50 m): 2.5 cm farther out, its foot cock was inside it (job 4463).
        /// </summary>
        internal static readonly Vector3 Offset = new Vector3(-0.24f, 0f, 0f);

 internal const float Turn = -12f;

        private const float DrainRadius = 0.0055f;
        private const float CockStemRadius = 0.0085f;
        private const float CockFlangeRadius = 0.014f;

        // Behind a cock, m, if no surface is found (the backhead is 5 to 13 cm behind them, job 4545).
        private const float CockBackFallback = 0.12f;

        // Where the glass copy's meshes reach, in the world.
        private static Bounds? GlassBounds(GameObject glass)
        {
            Bounds? all = null;
            foreach (var r in glass.GetComponentsInChildren<Renderer>(true))
            {
                if (all == null)
                    all = r.bounds;
                else
                {
                    var b = all.Value;
                    b.Encapsulate(r.bounds);
                    all = b;
                }
            }
            return all;
        }

        /// <summary>
        /// Builds the fireman's glass under the two-person cab's <paramref name="layoutRoot"/> once the cab's try cocks
        /// are in. Returns a line for the log; null while it waits for them.
        /// </summary>
        internal static string Build(TrainCar car, Transform interior, Transform layoutRoot)
        {
            if (layoutRoot.Find(RootName) != null)
                return null;
            if (interior.Find(TryCockCab.RootName) == null || !TryCockRig.TryGet(car, out var rig))
                return null;
            var root = new GameObject(RootName);
            root.SetActive(false);
            root.transform.SetParent(layoutRoot, false);
            root.AddComponent<Mark>();
            var why = Fit(car, interior, rig, root.transform);
            root.SetActive(true);
            var binding = root.GetComponent<Binding>();
            binding?.Bind(car);
            return why + (binding != null ? $"; {binding.Bound}" : "");
        }

        private static string Fit(TrainCar car, Transform interior, TryCockRig rig, Transform root)
        {
            if (!rig.HasFiremanGlass)
                return "no fireman's glass: the sim has no cocks for it";
            var stock = interior.Find(SourceGlass);
            if (stock == null)
                return $"no fireman's glass: no '{SourceGlass}' in the cab";
            if (!Globals.G.Types.TryGetLivery(StokerCab.SourceLivery, out var livery) || livery.interiorPrefab == null)
                return "no fireman's glass: no S282 cab to take its cocks from";
            var sourceValve = livery.interiorPrefab.transform.Find(StokerCab.SourceValve);
            if (sourceValve == null || sourceValve.Find(StokerCab.SourceControl) == null)
                return "no fireman's glass: no valve to make its cocks of";

            // The stock glass's middle, about which the copy and its cocks are moved and turned. The cab first where
            // the car is, or a moving engine's travel in a frame stays in the pipes (#379).
            CabRay.Settle(car);
            var frame = car.transform;
            var renderers = stock.GetComponentsInChildren<Renderer>(true);
            var bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(stock.position, Vector3.zero);
            foreach (var r in renderers)
                bounds.Encapsulate(r.bounds);
            var middle = bounds.center;
            var shift = frame.TransformVector(Offset);
            var turn = Quaternion.AngleAxis(Turn, frame.up);
            // Across the cab's middle: the car frame's x reversed.
            Vector3 Mirror(Vector3 v)
            {
                var local = frame.InverseTransformVector(v);
                local.x = -local.x;
                return frame.TransformVector(local);
            }
            Vector3 Moved(Vector3 world) => middle + shift + turn * Mirror(world - middle);

            // The copy under a mirroring holder (x scaled -1 in the car's frame), posed as the stock glass is in the car.
            var holder = new GameObject("fireman's water glass, mirrored").transform;
            holder.SetParent(root, false);
            holder.SetPositionAndRotation(middle + shift, turn * frame.rotation);
            var held = root.lossyScale;
            holder.localScale = new Vector3(-1f / held.x, 1f / held.y, 1f / held.z);
            var glass = Object.Instantiate(stock.gameObject, holder, false);
            glass.name = "fireman's water glass";
            glass.transform.localPosition = frame.InverseTransformPoint(stock.position) - frame.InverseTransformPoint(middle);
            glass.transform.localRotation = Quaternion.Inverse(frame.rotation) * stock.rotation;
            glass.transform.localScale = stock.lossyScale;
            CopiedMaterials.Own(glass);
            Strip(glass);
            var indicator = glass.GetComponentsInChildren<IndicatorPortReader>(true)
                .Where(r => r.portId == rig.WaterLevelPortId)
                .Select(r => r.GetComponent<IndicatorShaderValue>())
                .FirstOrDefault(g => g != null && g.renderer != null && g.renderer.transform.IsChildOf(glass.transform));
            if (indicator == null)
            {
                Object.DestroyImmediate(glass);
                return "no fireman's glass: the stock glass has no shader water to copy";
            }
            root.gameObject.AddComponent<Binding>().Readers = glass.GetComponentsInChildren<IndicatorPortReader>(true);
            var notes = new List<string>();

            // Modeled top/bottom bronze cocks, backhead flanges, and curved brass drain line (aligned to the
            // mirrored glass fittings, textured on the stock S282 interior brass/bronze atlas). Falls back to
            // procedural pipes only if S282CabFittings.json is unavailable.
            var modeled = false;
            if (S282CabFittingsModel.TryGet("firemanGlass", out var plumbing))
            {
                var plumbingFrame = new GameObject("fireman's glass plumbing").transform;
                plumbingFrame.SetParent(root, false);
                plumbingFrame.SetPositionAndRotation(
                    frame.TransformPoint(new Vector3(plumbing.Seat[0], plumbing.Seat[1], plumbing.Seat[2])),
                    frame.rotation * Quaternion.Euler(0f, plumbing.Seat[3], 0f));
                plumbing.AttachMeshes(plumbingFrame.gameObject, plumbingFrame, interior, "firemanGlass");
                modeled = true;
                notes.Add("modeled brass cocks, flanges and blowdown drain");
            }

            // Its cocks, top and foot, made as the stock glass's are, where the stock glass's stand from it.
            var cocks = new Transform[2];
            for (var i = 0; i < 2; i++)
            {
                var name = rig.Meshes[i == 0 ? TryCockRig.GlassTop : TryCockRig.GlassBottom];
                var loose = interior.GetComponentsInChildren<MeshRenderer>(true).Select(r => r.transform)
                    .FirstOrDefault(t => t.name == name && t.GetComponentInParent<Mark>() == null);
                var look = loose != null ? HandwheelLook.OfLoose(loose, frame) : null;
                if (look == null)
                {
                    notes.Add($"no '{name}' for its {(i == 0 ? "top" : "foot")} cock");
                    continue;
                }
                var valve = TryCockRig.FiremanGlassValves[i];
                var spot = new GameObject(valve.Id + " frame").transform;
                spot.SetParent(root, false);
                spot.SetPositionAndRotation(Moved(loose.position), turn * Quaternion.LookRotation(frame.forward, frame.up));
                var control = StokerCab.PlaceWheel(sourceValve, spot, Vector3.zero, valve, rig.FiremanPortOf(i));
                look.Dress(control, frame, lookSize: true);
                foreach (var sphere in control.parent.GetComponentsInChildren<SphereCollider>(true))
                {
                    var scale = sphere.transform.lossyScale;
                    var world = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                    if (world > 0f)
                        sphere.radius = look.Diameter * 0.55f / world;
                }
                var index = i;
                control.GetComponent<HoverName>().Source = () => Hover(rig, index);
                cocks[i] = spot;
                if (!modeled)
                {
                    CabRay.Settle(car);
                    var straight = new GameObject(valve.Id + " to the backhead").transform;
                    straight.SetParent(spot, false);
                    straight.rotation = frame.rotation;
                    notes.Add(StokerCab.PipeToBackhead(straight, car, Vector2.zero, 0f, CockStemRadius, CockFlangeRadius,
                        $"{(i == 0 ? "top" : "foot")} cock body", CockBackFallback));
                    var glassBounds = GlassBounds(glass);
                    if (glassBounds.HasValue)
                    {
                        var end = spot.InverseTransformPoint(i == 0 ? glassBounds.Value.max : glassBounds.Value.min).y;
                        var reach = i == 0 ? Mathf.Min(end, 0f) - 0.004f : Mathf.Max(end, 0f) + 0.004f;
                        if (Mathf.Abs(reach) < 0.08f)
                            StokerCab.Pipe(spot, $"{(i == 0 ? "top" : "foot")} cock to the glass", Vector3.zero, new Vector3(0f, reach, 0f), CockStemRadius);
                    }
                }
            }

            if (!modeled && cocks[1] != null)
            {
                var foot = cocks[1];
                var from = new Vector3(0f, -0.012f, -0.006f);
                var elbow = new Vector3(0.03f, -0.018f, -0.012f);
                var mouth = elbow + new Vector3(0f, -0.028f, -0.006f);
                StokerCab.Pipe(foot, "fireman's glass drain", from, elbow, DrainRadius);
                StokerCab.Pipe(foot, "fireman's glass drain spout", elbow, mouth, DrainRadius);
                StokerCab.Pipe(foot, "fireman's glass drain mouth", mouth - new Vector3(0f, -0.006f, 0f), mouth, DrainRadius * 1.4f);
            }

            var blow = GlassBlow.Attach(car, rig, indicator, root, cocks,
                bottom => rig.FiremanOpening(bottom ? 1 : 0), i => rig.FiremanFlow(i));
            // The tube's reading face: the stock tube's side face toward the engineer's side of the cab, mirrored.
            var stockTube = stock.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name == indicator.renderer.name)?.transform;
            var engineerward = (frame.right - frame.forward).normalized;
            var reading = turn * Mirror(stockTube == null ? -frame.forward
                : new[] { stockTube.right, -stockTube.right, stockTube.forward, -stockTube.forward }
                    .Select(d => Vector3.ProjectOnPlane(d, frame.up).normalized).OrderByDescending(d => Vector3.Dot(d, engineerward)).First());
            var at = frame.InverseTransformPoint(middle + shift);
            notes.Insert(0, $"the fireman's water glass, the stock one mirrored, at ({at.x:F2}, {at.y:F2}, {at.z:F2}) m, its tube facing the fireman {Vector3.SignedAngle(-frame.forward, reading, frame.up):F0}°, " +
                            $"{blow.Height * 100f:F0} cm of glass, blown through by its own cocks");
            return string.Join("; ", notes);
        }

        // The copy is for looking at: none of the stock glass's handling, colliders or controllers, only its
        // meshes and the indicator that draws its water (bound by hand, Binding).
        private static void Strip(GameObject glass)
        {
            foreach (var controller in glass.GetComponentsInChildren<IndicatorPortReadersController>(true))
                Object.DestroyImmediate(controller);
            foreach (var joint in glass.GetComponentsInChildren<Joint>(true))
                Object.DestroyImmediate(joint);
            foreach (var behaviour in glass.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null || behaviour is Indicator || behaviour is IndicatorPortReader)
                    continue;
                Object.DestroyImmediate(behaviour);
            }
            foreach (var body in glass.GetComponentsInChildren<Rigidbody>(true))
                Object.DestroyImmediate(body);
            foreach (var collider in glass.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(collider);
        }

        private static string Hover(TryCockRig rig, int index)
        {
            var label = TryCockRig.FiremanGlassValves[index].Label;
            var opening = rig.FiremanOpening(index);
            if (!(opening > 0f))
                return $"{label}: shut";
            var sluggish = rig.Water != null && rig.Water.GlassChoke.IsSluggish ? " (sluggish)" : "";
            return $"{label}: open {opening * 100f:F0} %, blowing the glass through to its drain{sluggish}";
        }

        /// <summary>The copy's indicators bound to the engine's sim as the cab's own are bound, and let go with it.</summary>
        private sealed class Binding : MonoBehaviour
        {
            internal IndicatorPortReader[] Readers;
            private readonly List<IndicatorPortReader> bound = new List<IndicatorPortReader>();

            internal string Bound { get; private set; } = "its water not bound";

            internal void Bind(TrainCar car)
            {
                var flow = car != null ? car.SimController?.simFlow : null;
                if (flow == null || Readers == null)
                    return;
                foreach (var reader in Readers)
                {
                    if (reader == null || !flow.TryGetPort(reader.portId, out var port))
                        continue;
                    flow.TryGetFuse(reader.fuseId, out var fuse, canBeNull: true);
                    flow.TryGetPort(reader.indicatorRangeScalerPortId, out var scaler, canBeNullOrEmpty: true);
                    reader.Init(port, fuse, scaler);
                    bound.Add(reader);
                }
                Bound = bound.Count > 0 ? $"its water reads '{string.Join("', '", bound.Select(r => r.portId))}'" : "its water not bound";
            }

            private void OnDestroy()
            {
                // Let go even of a reader Unity is destroying with this one: Deinit only drops its sim events.
                foreach (var reader in bound)
                    if ((object)reader != null)
                        reader.Deinit();
                bound.Clear();
            }
        }
    }
}
