using DV.CabControls;
using DV.Interaction;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal sealed class FiringValveStopClick : MonoBehaviour
    {
        private ControlImplBase control;
        private RealisticOilFirebox firebox;

        /// <summary>Watches <paramref name="lever"/>, the firing valve of <paramref name="oil"/>, for a click.</summary>
        public static void Attach(ControlImplBase lever, RealisticOilFirebox oil)
        {
            if (lever == null || oil == null)
                return;
            var click = lever.GetComponent<FiringValveStopClick>();
            if (click == null)
                click = lever.gameObject.AddComponent<FiringValveStopClick>();
            if (click.firebox != oil)
                click.firebox?.ValveGrab.Cancel();
            click.firebox = oil;
        }

        private void OnEnable()
        {
            control = GetComponent<ControlImplBase>();
            if (control == null)
                return;
            control.Grabbed += OnGrabbed;
            control.ValueChanged += OnMoved;
            control.Ungrabbed += OnUngrabbed;
        }

        private void OnDisable()
        {
            firebox?.ValveGrab.Cancel();
            if (control == null)
                return;
            control.Grabbed -= OnGrabbed;
            control.ValueChanged -= OnMoved;
            control.Ungrabbed -= OnUngrabbed;
        }

        private void OnGrabbed(ControlImplBase lever) => firebox?.ValveGrab.Begin(Time.realtimeSinceStartup, lever.Value);

        private void OnMoved(ValueChangedEventArgs change) => firebox?.ValveGrab.Observe(change.newValue);

        private void OnUngrabbed(ControlImplBase lever)
        {
            var handler = lever.GetComponent<GrabHandlerHingeJoint>();
            var hinge = handler != null ? lever.GetComponent<HingeJoint>() : null;
            var travel = hinge != null ? Patches.LeverFeelPatch.RequestedTravel(handler, hinge) : 0f;
            if (firebox == null || !firebox.ValveGrab.Release(Time.realtimeSinceStartup, Time.unscaledDeltaTime, lever.Value, travel)
                || !lever.InteractionAllowed)
                return;

            var at = firebox.Stop.In ? 0f : lever.Value;
            if (Net.Follows(firebox.Car))
                Net.TrySend(firebox.Car, FireAction.SetValveStop, value: at);
            else
                FireController.Announce(firebox.SetValveStop(at));
        }
    }
}
