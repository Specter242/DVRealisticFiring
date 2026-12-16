using System.Linq;
using DV.CabControls.Spec;
using DV.Simulation.Ports;
using RealisticFiring.Core;
using RealisticFiring.Shed;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
    // Measured against the normal interiors and each exterior template. All
    // dimensions are meters. The cab frame follows the interior across reloads.
    internal static class CompactCabFittings
    {
        internal const string Jk3 = "Jk3A";
        internal static bool EightF(string id) => id == "em_lms_8f_loc_black" || id == "em_lms_8f_loc_grey";
        internal static bool Fowler(string id) => id == "em_fowler_4f_44422" || id == "em_fowler_4f_4027";
        internal static bool Fits(string id) => id == Jk3 || EightF(id) || Fowler(id);
        internal static float Deck(string id) => id == Jk3 ? 1.222f : Fowler(id) ? 1.6611f : 1.6745f;
        internal static float SideFrame(string id) => id == Jk3 ? -.579f : Fowler(id) ? -.6519f : -.620f;

        private static readonly Vector3 X = Vector3.right, Y = Vector3.up, Z = Vector3.forward;
        private static readonly Vector3 Origin = Vector3.zero;
        internal const float GrateTravel = 18f;

        private static Transform Mount(Transform parent, Transform frame, Vector3 at, string name)
        {
            var mount = new GameObject(name).transform;
            mount.gameObject.SetActive(false);
            mount.SetParent(parent, false);
            mount.SetPositionAndRotation(frame.TransformPoint(at), frame.rotation);
            return mount;
        }

        internal static Transform Draw(FittingMesh parts, Transform mount, string name, int layer)
        {
            var model = parts.Build(mount, name, layer);
            var lifetime = model.gameObject.AddComponent<S282InjectorLifetime>();
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>(true))
                lifetime.Meshes.Add(filter.sharedMesh);
            return model;
        }

        // Keep the donor's feeder, joint behavior and sounds. Build the new
        // interaction point and target on the moving grip before the spec wakes.
        private static Lever LeverOn(Transform mount, Transform donor, FittingMesh arm, Vector3 axis,
            float travel, Vector3 at, Vector3 size)
        {
            var control = Object.Instantiate(donor.gameObject, mount, false);
            control.transform.localPosition = Origin;
            control.transform.localRotation = Quaternion.identity;
            control.transform.localScale = Vector3.one;
            var spec = control.GetComponent<Lever>();
            var layer = spec.colliderGameObjects?.FirstOrDefault(g => g != null)?.layer ?? control.layer;
            foreach (var r in control.GetComponentsInChildren<Renderer>(true)) Object.DestroyImmediate(r);
            foreach (var f in control.GetComponentsInChildren<MeshFilter>(true)) Object.DestroyImmediate(f);
            foreach (var c in control.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            S282InjectorCab.StripHandGuides(control);
            var moving = Draw(arm, control.transform, "lever", control.layer);
            var highlight = control.GetComponent<HighlightTag>() ?? control.AddComponent<HighlightTag>();
            highlight.renderers = moving.GetComponentsInChildren<Renderer>(true).ToList();
            var grip = new GameObject("grip") { layer = layer };
            grip.transform.SetParent(control.transform, false);
            grip.transform.localPosition = at;
            grip.AddComponent<BoxCollider>().size = size;
            spec.nonVrStaticInteractionArea = null;
            spec.interactionPoint = grip.transform;
            spec.colliderGameObjects = new[] { grip };
            spec.jointAxis = axis;
            spec.useLimits = true;
            spec.jointLimitMin = -travel;
            spec.jointLimitMax = travel;
            spec.invertDirection = false;
            return spec;
        }

        private static void Plate(Transform prefab, Transform mount, Vector3 at, string text, float scale)
        {
            var blower = prefab.Find(StokerCab.SourceValve + "/" + StokerCab.SourceControl);
            if (blower != null)
                StokerCab.PlaceLabel(blower, prefab.Find(StokerCab.SourceLabel), mount, mount, at, text, scale);
        }

        // A short T lever on a through-deck bearing. Both cheeks carry the
        // shaft. The label sits on the aft face of the plinth, below the pivot.
        internal static bool DropGrate(TrainCar car, Transform root, Transform prefab, Transform dump,
            Vector3 offset, LocoSim.Implementations.Port port, string[] notches, System.Func<string> hover)
        {
            var donor = prefab.Find(StokerCab.SourceLever + "/" + StokerCab.SourceLeverControl);
            if (donor == null || donor.GetComponent<Lever>() == null || donor.GetComponent<InteractablePortFeeder>() == null)
                return false;
            var frame = CabFrame.Of(car);
            var floor = frame.InverseTransformPoint(dump.position) + offset;
            // The native pivots are below the deck. A ray here can find a pipe
            // or a collision floor several centimeters away from the drawn deck.
            floor.y = Deck(car.carLivery.id);
            var stand = Mount(root, frame, floor + Y * .078f, RealisticFirebox.DropGrateControl.Id);
            var iron = new FittingMesh()
                .Box(Metal.Iron, -Y * .069f, new Vector3(.122f, .020f, .134f), Quaternion.identity)
                .Box(Metal.Iron, -Y * .046f, new Vector3(.108f, .027f, .086f), Quaternion.identity)
                .Rod(Metal.Steel, .009f, -.054f, .054f, Origin, X);
            foreach (var side in new[] { -1, 1 })
            {
                var cheek = X * (.034f * side);
                iron.Box(Metal.Iron, cheek - Y * .020f, new Vector3(.016f, .040f, .044f), Quaternion.identity)
                    .Rod(Metal.Iron, .022f, -.009f, .009f, cheek, X)
                    .Hex(Metal.Brass, .024f, .043f, .055f, Origin, X * side);
                foreach (var end in new[] { -1, 1 })
                    iron.Hex(Metal.Steel, .013f, -.060f, -.052f, new Vector3(side * .049f, 0f, end * .054f), Y);
            }
            Draw(iron, stand, "deck bearing", donor.gameObject.layer);
            var at = Y * .414f;
            var arm = new FittingMesh().Rod(Metal.Iron, .020f, -.019f, .019f, Origin, X)
                .Rod(Metal.Iron, .010f, .012f, .414f, Origin, Y)
                .Rod(Metal.Brass, .014f, .377f, .404f, Origin, Y)
                .Rod(Metal.Iron, .016f, -.054f, .054f, at, X);
            var lever = LeverOn(stand, donor, arm, X, GrateTravel, at, new Vector3(.116f, .054f, .050f));
            StokerCab.RewireNotchedLever(lever.transform, RealisticFirebox.DropGrateControl.PortId, port, notches, hover);
            Plate(prefab, stand, new Vector3(0f, -.046f, -.045f), "DROP GRATE", 1.45f);
            stand.gameObject.SetActive(true);
            return true;
        }

        // Keep CAB.113's own wall brackets, spindles and turning parts. Add the
        // packed lower body and an inboard water line through the footplate.
        internal static void Water(Transform parent, Transform control, Transform frame, Rotary spec,
            Vector3 pivot, float side, int layer)
        {
            var deck = frame.InverseTransformPoint(pivot);
            deck.y = 1.6745f;
            var mount = Mount(parent, frame, deck, "water regulator base");
            var inward = -side * X;
            var pipe = inward * .073f;
            var body = new FittingMesh()
                .Rod(Metal.Iron, .038f, -.002f, .013f, Origin, Y)
                .Rod(Metal.Iron, .019f, .012f, .188f, Origin, Y)
                .Rod(Metal.Brass, .029f, .142f, .195f, Origin, Y)
                .Hex(Metal.Steel, .040f, .193f, .210f, Origin, Y)
                .Rod(Metal.Iron, .012f, .018f, .074f, Y * .165f, inward)
                .Hex(Metal.Brass, .032f, .033f, .052f, Y * .165f, inward)
                .Rod(Metal.Brass, .018f, .146f, .179f, pipe, Y)
                .Rod(Metal.Iron, .012f, .004f, .160f, pipe, Y)
                .Rod(Metal.Steel, .025f, -.002f, .013f, pipe, Y);
            foreach (var end in new[] { -1, 1 })
                body.Hex(Metal.Steel, .011f, .012f, .020f, Z * (end * .029f), Y);
            Draw(body, mount, "valve and water pipe", layer);
            mount.gameObject.SetActive(true);

            // A single square enclosing the wheel sweeps its corners through
            // the side sheet. Three narrow targets cover the rim and spokes.
            var wheel = side > 0f;
            var grips = new GameObject[wheel ? 3 : 1];
            for (var i = 0; i < grips.Length; i++)
            {
                var grip = grips[i] = new GameObject("water grip") { layer = layer };
                grip.transform.SetParent(control, false);
                grip.transform.SetPositionAndRotation(pivot, frame.rotation * Quaternion.AngleAxis(i * 60f, Y));
                var box = grip.AddComponent<BoxCollider>();
                var scale = grip.transform.lossyScale;
                var center = wheel ? Y * .037f : new Vector3(.047f, .038f, 0f);
                var size = wheel ? new Vector3(.146f, .036f, .068f) : new Vector3(.135f, .040f, .039f);
                box.center = new Vector3(center.x / scale.x, center.y / scale.y, 0f);
                box.size = new Vector3(size.x / Mathf.Abs(scale.x), size.y / Mathf.Abs(scale.y), size.z / Mathf.Abs(scale.z));
            }
            spec.colliderGameObjects = grips;
        }

        // The tender's long hanger would emerge above the running board.
        // Support the bare pull with a short, bolted guide on the side frame.
        internal static void Ashpan(Transform handle, float distance)
        {
            var p = Z * distance;
            var guide = new FittingMesh()
                .Rod(Metal.Iron, .032f, -.003f, .017f, p, Z)
                .Rod(Metal.Steel, .017f, .012f, .066f, p, Z)
                .Hex(Metal.Brass, .034f, .052f, .071f, p, Z)
                .Box(Metal.Iron, p + new Vector3(0f, .032f, .031f), new Vector3(.012f, .048f, .021f), Quaternion.identity)
                .Box(Metal.Iron, p + new Vector3(0f, .048f, .040f), new Vector3(.060f, .020f, .018f), Quaternion.identity);
            foreach (var side in new[] { -1, 1 })
                guide.Hex(Metal.Steel, .010f, .016f, .024f, p + X * (.024f * side), Z);
            Draw(guide, handle, "ashpan pull guide", handle.gameObject.layer);
        }
    }
}
