using System;
using DV.CabControls;
using DV.Simulation.Cars;
using DV.VRTK_Extensions;
using HarmonyLib;
using RealisticFiring.Core;
using RealisticFiring.Patches;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;
using VRTK;

namespace RealisticFiring.Items
{
    /// <summary>
    /// Empty-shovel raking in VR: reaching or sweeping an empty shovel blade
    /// into an open firebox levels the targeted grate zone, highlighting the
    /// zone on the coal bed and giving audio and haptic feedback.
    ///
    /// Uses the same <see cref="TrainCar"/> / <see cref="NonPhysicsCoalTarget"/> /
    /// <see cref="Fire"/> target colliders and <see cref="VrShovelRake.DoorOpening"/>
    /// threshold as stock VR coal shoveling, with a post-unload lockout
    /// (<see cref="VrShovelRake"/>) so throwing coal never accidentally rakes.
    /// It also follows the blade's swing, whose speed carries a shovelful into
    /// the box (<see cref="TryAimThrow"/>).
    /// </summary>
    internal sealed class VrShovelRakeController : MonoBehaviour
    {
        // Slightly wider than stock VR shovel's 2.5 cm cast so raking feels reliable at the firehole.
        private const float TipRadius = 0.04f;
        // Same search radius as the final aim at unload. Never use it for rake contact.
        private const float PreviewRadius = 0.25f;
        private const float RakeSoundVolume = 0.35f;

        private readonly VrShovelRake state = new VrShovelRake();
        private readonly ShovelSwing swing = new ShovelSwing();
        private readonly Collider[] overlaps = new Collider[8];

        private ShovelNonPhysicalCoal shovel;
        private ItemBase item;
        private Collider shovelTip;
        private ShovelAudio shovelAudio;
        private VRTK_InteractableObject_DV interactable;
        private TrainCar lastCar;
        private int interiorMask;

        private void Start()
        {
            shovel = GetComponent<ShovelNonPhysicalCoal>();
            item = GetComponent<ItemBase>();
            var stockShovel = GetComponent<Shovel>();
            shovelTip = stockShovel != null ? stockShovel.shovelTip : null;
            shovelAudio = GetComponent<ShovelAudio>();
            interactable = GetComponent<VRTK_InteractableObject_DV>();
            interiorMask = LayerMask.GetMask("Train_Interior");
        }

        private void OnDisable()
        {
            lastCar = null;
            state.Reset();
            swing.Reset();
        }

        private Transform TipTransform => shovelTip != null ? shovelTip.transform : shovel.InteractionPoint != null ? shovel.InteractionPoint : transform;

        private void Update()
        {
            if (shovel == null || item == null)
                return;
            if (interactable == null)
                interactable = GetComponent<VRTK_InteractableObject_DV>();

            var grabbed = item.IsGrabbed();
            var loaded = shovel.IsLoaded;
            var tipPos = TipTransform.position;
            if (grabbed)
                TrackSwing(tipPos);
            else
                swing.Reset();

            TrainCar car = null;
            RealisticFirebox firebox = null;
            Collider hitCollider = null;
            var preview = grabbed && loaded && Main.Settings != null && Main.Settings.AimShovelThroughDoor
                && Main.Settings.ShowZonedCoalBed && !HudPolicy.Hidden;
            var nearby = grabbed && TryFindOpenFirebox(tipPos, preview ? PreviewRadius : TipRadius,
                out car, out firebox, out hitCollider);
            // Only run a second query near a target. A preview alone is never contact.
            var inOpenFirebox = nearby && (!preview || TryFindOpenFirebox(tipPos, TipRadius, out _, out _, out _));
            var zone = GrateZone.Center;
            var across = 0.5f;
            var along = 0.5f;
            var localTip = Vector3.zero;

            if (nearby)
            {
                lastCar = car;
                var bladeDir = tipPos - transform.position;
                bladeDir = bladeDir.sqrMagnitude > 1e-4f ? bladeDir.normalized : transform.forward;
                if (!loaded)
                    zone = AimZone(car, firebox, hitCollider, tipPos, bladeDir, out across, out along);
                else if (preview && ZonedCoalBed.TryGet(firebox, out var bed)
                    && FiringFrame.Of(car).InverseTransformDirection(bladeDir).z > 0f
                    && TryThrow(car, firebox, hitCollider, tipPos, out var landing, out _, out _))
                    bed.PreviewTool(landing.Zone);
                localTip = FiringFrame.Of(car).InverseTransformPoint(tipPos);
            }
            else if (grabbed && lastCar != null)
            {
                var frame = FiringFrame.Of(lastCar);
                if (frame != null)
                    localTip = frame.InverseTransformPoint(tipPos);
            }

            var now = Time.time;
            var shouldRake = state.Step(grabbed, loaded, inOpenFirebox, zone, localTip.x, localTip.y, localTip.z, now);

            if (inOpenFirebox && Main.Settings != null && Main.Settings.AimShovelThroughDoor && !HudPolicy.Hidden
                && state.CanHighlight(grabbed, loaded, inOpenFirebox, now))
                firebox.NoteAim(new DoorAimSample(zone, across, along, DoorAimKind.Rake, now));

            if (!shouldRake || !inOpenFirebox)
                return;

            firebox.Rake(zone);
            if (shovelAudio != null && shovelAudio.coalDrop != null)
                shovelAudio.PlayDebounced(shovelAudio.coalDrop, tipPos, RakeSoundVolume);
            PulseHands();
        }

        private bool TryFindOpenFirebox(Vector3 tipPos, float radius, out TrainCar car, out RealisticFirebox firebox, out Collider hitCollider)
        {
            car = null;
            firebox = null;
            hitCollider = null;
            var count = Physics.OverlapSphereNonAlloc(tipPos, radius, overlaps, interiorMask, QueryTriggerInteraction.Collide);
            for (var i = 0; i < count; i++)
            {
                var col = overlaps[i];
                if (col == null)
                    continue;
                if (col.GetComponent<NonPhysicsCoalTarget>() == null && col.GetComponent<Fire>() == null)
                    continue;
                var candidateCar = TrainCar.Resolve(col.gameObject);
                if (!FireboxRegistry.TryGet(candidateCar, out var candidateFirebox))
                    continue;
                if (candidateFirebox.DoorOpening < VrShovelRake.DoorOpening)
                    continue;
                car = candidateCar;
                firebox = candidateFirebox;
                hitCollider = col;
                return true;
            }
            return false;
        }

        // Where the blade is in the player's play area: the hands' own motion, without the train's, a step or a teleport.
        private void TrackSwing(Vector3 tipPos)
        {
            var area = VRTK_DeviceFinder.PlayAreaTransform();
            if (area != null)
                swing.Track(Time.time, Point(area.InverseTransformPoint(tipPos)));
            else
                swing.Reset();
        }

        /// <summary>
        /// Where a VR shovelful lands, at the moment the game puts its coal in
        /// (its blade at the door's coal target): the coal leaves the blade with
        /// the swing's own speed and falls onto the coal as drawn. A light push
        /// drops it by the door, a hard one reaches the front, and a swing to
        /// one side lands that side (<see cref="ShovelThrow"/>). The game's own
        /// VR shovel throws no lumps: it unloads on contact, whatever its
        /// speed. False with the aim off, or no grate known (the coal then
        /// follows the fire, as before).
        /// </summary>
        internal bool TryAimThrow(TrainCar car, RealisticFirebox firebox, out DoorAimSample aim)
        {
            aim = default;
            if (car == null || firebox == null || Main.Settings == null || !Main.Settings.AimShovelThroughDoor)
                return false;
            var tipPos = TipTransform.position;
            TrackSwing(tipPos);
            if (!TryThrow(car, firebox, TargetAt(tipPos, car), tipPos, out aim, out var ahead, out var aside))
                return false;
            // For setting the swings by a headset: how each shovelful was swung and where it was taken to land.
            Main.Mod?.Logger.Log($"{car.ID}: VR shovelful swung {ahead:F1} m/s in and {aside:F1} m/s to the right lands on the {GrateLayout.Describe(aim.Zone)} (across {aim.Across:F2}, along {aim.Depth:F2})");
            return true;
        }

        // Where the blade's present swing would throw the coal: the bed's preview and the delivery share it.
        private bool TryThrow(TrainCar car, RealisticFirebox firebox, Collider target, Vector3 tipPos, out DoorAimSample aim, out float ahead, out float aside)
        {
            aim = default;
            ahead = aside = 0f;
            var area = VRTK_DeviceFinder.PlayAreaTransform();
            if (area == null)
                return false;
            var firing = FiringFrame.Of(car);
            var forward = firing.TransformDirection(Vector3.forward);
            var right = firing.TransformDirection(Vector3.right);
            var velocity = area.TransformVector(Vector(swing.Release(Point(area.InverseTransformDirection(forward)))));
            ahead = Vector3.Dot(velocity, forward);
            aside = Vector3.Dot(velocity, right);
            return TryLand(car, firebox, target, tipPos, ahead, aside, out aim);
        }

        /// <summary>
        /// Where a shovelful leaving <paramref name="tipPos"/> at the door lands, swung at
        /// <paramref name="ahead"/> into the box and <paramref name="aside"/> to the right, m/s.
        /// </summary>
        internal static bool TryLand(TrainCar car, RealisticFirebox firebox, Collider target, Vector3 tipPos, float ahead, float aside, out DoorAimSample aim)
        {
            aim = default;
            var firing = FiringFrame.Of(car);
            Func<Vector3, Vector3> toBox;
            Func<float, float, float> surface;
            if (ZonedCoalBed.TryGet(firebox, out var bed))
            {
                toBox = bed.BoxPoint;
                surface = bed.SurfaceHeight;
            }
            else if (firebox.GrateBox is Bounds carGrate)
            {
                // No drawn bed (the 8F's turned pile): a level fire half the pile deep on its grate.
                var grate = FiringFrame.FromCar(car, carGrate);
                toBox = p =>
                {
                    var at = firing.InverseTransformPoint(p) - grate.min;
                    return new Vector3(at.x / grate.size.x, at.z / grate.size.z, at.y / grate.size.y);
                };
                surface = (across, along) => 0.5f;
            }
            else
                return false;

            // The coal goes in through the hole, though the game's target around it is wider.
            var tip = firing.InverseTransformPoint(tipPos);
            var middle = tip;
            if (target != null)
            {
                var hole = FireholeOpening.For(car, CarSpace.LocalBounds(firing, target)).Bounds;
                middle = hole.center;
                tip = new Vector3(Mathf.Clamp(tip.x, hole.min.x, hole.max.x), Mathf.Clamp(tip.y, hole.min.y, hole.max.y), Mathf.Max(tip.z, hole.min.z));
            }
            var from = firing.TransformPoint(tip);
            var start = toBox(from);
            CarPoint Share(Vector3 change) => BoxPoint(toBox(from + change) - start);
            var gravity = Share(Physics.gravity);
            var launch = ShovelThrow.Launch(ahead, aside, BoxPoint(toBox(firing.TransformPoint(middle))),
                Share(firing.TransformDirection(Vector3.forward)), Share(firing.TransformDirection(Vector3.right)), gravity,
                surface(0.5f, ShovelThrow.FrontRow));
            var (landAcross, landAlong) = ShovelThrow.Landing(BoxPoint(start), launch, gravity, surface);
            var zone = DoorAim.ZoneFor(landAcross, landAlong);
            aim = new DoorAimSample(zone, landAcross, landAlong, DoorAimKind.Shovel, Time.time);
            return true;
        }

        private static CarPoint Point(Vector3 v) => new CarPoint(v.x, v.y, v.z);
        private static Vector3 Vector(CarPoint p) => new Vector3(p.X, p.Y, p.Z);
        // ZonedCoalBed.BoxPoint gives across, along, up.
        private static CarPoint BoxPoint(Vector3 v) => new CarPoint(v.x, v.z, v.y);

        // The door's coal target of car's firebox nearest the blade, or null.
        private static Collider TargetAt(Vector3 tipPos, TrainCar car)
        {
            var found = new Collider[8];
            var count = Physics.OverlapSphereNonAlloc(tipPos, PreviewRadius, found, LayerMask.GetMask("Train_Interior"), QueryTriggerInteraction.Collide);
            for (var i = 0; i < count; i++)
            {
                var col = found[i];
                if (col != null && (col.GetComponent<NonPhysicsCoalTarget>() != null || col.GetComponent<Fire>() != null)
                    && TrainCar.Resolve(col.gameObject) == car)
                    return col;
            }
            return null;
        }

        // Picks the grate zone an empty blade rakes: where it lies over the
        // bed, else where the shaft points onto the bed, else where it
        // crosses the firehole opening.
        private static GrateZone AimZone(TrainCar car, RealisticFirebox firebox, Collider hitCollider, Vector3 tipPos, Vector3 bladeDir, out float across, out float along)
        {
            var ray = new Ray(tipPos - bladeDir * 0.25f, bladeDir);
            if (ZonedCoalBed.TryGet(firebox, out var bed) && bed.Ready)
            {
                var boxPoint = bed.BoxPoint(tipPos);
                if (boxPoint.x >= 0f && boxPoint.x <= 1f && boxPoint.y >= 0f && boxPoint.y <= 1f)
                {
                    across = boxPoint.x;
                    along = boxPoint.y;
                    return DoorAim.ZoneFor(across, along);
                }
                if (bed.TryAim(ray, out across, out along))
                    return DoorAim.ZoneFor(across, along);
            }

            across = 0.5f;
            along = 0.5f;
            if (hitCollider == null)
                return GrateZone.Center;
            var firing = FiringFrame.Of(car);
            var opening = FireholeOpening.For(car, CarSpace.LocalBounds(firing, hitCollider));
            if (!opening.TryPlace(ray, firing, out across, out along))
            {
                var local = firing.InverseTransformPoint(tipPos);
                var hole = opening.Bounds;
                across = hole.size.x > 1e-4f ? Mathf.Clamp01((local.x - hole.min.x) / hole.size.x) : 0.5f;
                along = hole.size.y > 1e-4f ? Mathf.Clamp01((local.y - hole.min.y) / hole.size.y) : 0.5f;
            }
            return DoorAim.ZoneFor(across, along);
        }

        private void PulseHands()
        {
            if (interactable == null)
                return;
            PulseHand(interactable.GetGrabbingObject());
            var secondary = interactable.GetSecondaryGrabbingObject();
            if (secondary != null && secondary != interactable.GetGrabbingObject())
                PulseHand(secondary);
        }

        private static void PulseHand(GameObject hand)
        {
            if (hand == null)
                return;
            var ctrlRef = VRTK_ControllerReference.GetControllerReference(hand);
            if (ctrlRef != null && ctrlRef.IsValid())
                HapticUtils.DoHapticPulse(ctrlRef, HapticIntensityType.Normal);
        }
    }

    /// <summary>Gives each VR shovel physical empty-shovel raking when realistic fireboxes are enabled.</summary>
    [HarmonyPatch(typeof(ShovelNonPhysicalCoal), "Start")]
    internal static class VrShovelRakePatch
    {
        private static void Postfix(ShovelNonPhysicalCoal __instance)
        {
            if (!Main.ReplacementEnabled || !VRManager.IsVREnabled() || __instance == null
                || __instance.GetComponent<ItemBase>() == null || __instance.GetComponent<VrShovelRakeController>() != null)
                return;
            __instance.gameObject.AddComponent<VrShovelRakeController>();
        }
    }

    /// <summary>
    /// In VR the game puts a shovelful in as the loaded blade touches the open
    /// door's coal target (<c>ShovelNonPhysicalCoal.OnShovelUsed</c>, every
    /// frame, with no click): the throw is aimed by the shovel then
    /// (<see cref="VrShovelRakeController.TryAimThrow"/>), just before the
    /// firebox takes the coal, and a multiplayer guest's goes to the host with
    /// it. The desktop throw is aimed at its click (<see cref="Patches.ShovelUseAim"/>).
    /// </summary>
    [HarmonyPatch(typeof(ShovelNonPhysicalCoal), "UnloadCoal", typeof(FireboxSimController))]
    internal static class VrThrowAimPatch
    {
        private static void Prefix(ShovelNonPhysicalCoal __instance, FireboxSimController fireboxController)
        {
            if (!VRManager.IsVREnabled() || fireboxController == null || !__instance.IsLoaded)
                return;
            var car = TrainCar.Resolve(fireboxController.gameObject);
            if (FireboxRegistry.TryGet(car, out var firebox) && __instance.TryGetComponent<VrShovelRakeController>(out var controller)
                && controller.TryAimThrow(car, firebox, out var aim))
                firebox.NoteAim(aim);
        }
    }
}
