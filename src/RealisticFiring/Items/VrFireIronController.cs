using DV;
using DV.CabControls;
using DV.InventorySystem;
using DV.Utils;
using DV.VRTK_Extensions;
using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;
using VRTK;

namespace RealisticFiring.Items
{
    /// <summary>The iron uses its shaft through the opening, independent of the shovel's coal target.</summary>
    internal sealed class VrFireIronController : MonoBehaviour
    {
        private readonly VrFireIron stroke = new VrFireIron();
        private FireIronUse iron;
        private ItemBase item;
        private VRTK_InteractableObject_DV interactable;

        private void Start()
        {
            iron = GetComponent<FireIronUse>();
            item = GetComponent<ItemBase>();
        }

        private void OnDisable() => stroke.Cancel();

        private void Update()
        {
            if (item == null || !item.IsGrabbed() || iron == null || !Main.ReplacementEnabled)
            {
                stroke.Cancel();
                return;
            }
            if (interactable == null)
                interactable = GetComponent<VRTK_InteractableObject_DV>();
            var app = SingletonBehaviour<AppUtil>.Instance;
            if (interactable == null || InventoryViewVR.IsPointingAtUI
                || (app != null && (app.IsTimePaused || app.IsPauseMenuOpen))
                || !FireboxRegistry.TryGetTended(PlayerManager.Car, out var box)
                || box.DoorOpening < VrShovelRake.DoorOpening)
            {
                stroke.Cancel();
                return;
            }

            var hand = PressedHand();
            var car = box.Car;
            var frame = FiringFrame.Of(car);
            var origin = frame.InverseTransformPoint(transform.position);
            var tip = frame.InverseTransformPoint(transform.TransformPoint(0f, 0f, FireIronMesh.Tip));
            if (car.carLivery == null || !FireholeOpening.TryHole(car.carLivery.id, out var hole)
                || !TryAim(hole, origin, tip, stroke.Selected.HasValue, out var zone))
            {
                stroke.Cancel();
                return;
            }

            if (!stroke.Selected.HasValue && Main.Settings.Aim == ShovelAim.Grate
                && ZonedCoalBed.TryGet(box, out var bed)
                && bed.TryAim(new Ray(transform.position, transform.forward), out var across, out var along))
                zone = DoorAim.ZoneFor(across, along);

            var action = stroke.Step(hand != null ? hand.GetInstanceID() : 0, car.GetInstanceID(), zone, tip.x, tip.y, tip.z);
            if (!HudPolicy.Hidden && Main.Settings.AimShovelThroughDoor && ZonedCoalBed.TryGet(box, out var display))
                display.PreviewTool(action?.Zone ?? stroke.Selected ?? zone);
            if (!action.HasValue)
                return;

            var work = action.Value;
            if (work.Direction.HasValue)
                box.Push(work.Zone, work.Direction.Value);
            else
                box.Slice(work.Zone);
            iron.Heat(box);
            var controller = VRTK_ControllerReference.GetControllerReference(hand);
            if (controller != null && controller.IsValid())
                HapticUtils.DoHapticPulse(controller, HapticIntensityType.Normal);
        }

        // The end can cross back out during a pull. A stroke must start with the blade inside.
        internal static bool TryAim((float Middle, float Foot, float Width, float Height, float Plane) hole,
            Vector3 origin, Vector3 tip, bool working, out GrateZone zone)
        {
            zone = default;
            var shaft = tip - origin;
            if (origin.z >= hole.Plane || shaft.z <= 0f || tip.z < hole.Plane - (working ? .18f : 0f)
                || hole.Width <= 0f || hole.Height <= 0f)
                return false;
            var point = origin + shaft * ((hole.Plane - origin.z) / shaft.z);
            var across = (point.x - hole.Middle) / hole.Width + .5f;
            var up = (point.y - hole.Foot) / hole.Height;
            // Allow a little overshoot at the lip after a valid start.
            var margin = working ? .04f : 0f;
            if (across < -margin / hole.Width || across > 1f + margin / hole.Width
                || up < -margin / hole.Height || up > 1f + margin / hole.Height)
                return false;
            zone = DoorAim.ZoneFor(across, up);
            return true;
        }

        private GameObject PressedHand()
        {
            var primary = interactable.GetGrabbingObject();
            var secondary = interactable.GetSecondaryGrabbingObject();
            if (Pressed(secondary) && (secondary.GetInstanceID() == stroke.Hand || !Pressed(primary)))
                return secondary;
            return Pressed(primary) ? primary : null;
        }

        private static bool Pressed(GameObject hand)
        {
            var use = hand != null ? hand.GetComponent<VRTK_InteractUse_DV>() : null;
            return use != null && use.UsePressed;
        }
    }
}
