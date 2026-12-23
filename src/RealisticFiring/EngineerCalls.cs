using RealisticFiring.Core;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring
{
 internal static class EngineerCalls
    {
        private const float LookEvery = 0.2f;

        private static readonly CallWatch Watch = new CallWatch();
        private static float lookAt;

        /// <summary>The player here made a call, or took one back: it is not told to them.</summary>
        internal static void Made(FiremanRig rig, FiremanCall before, FiremanCall after)
        {
            if (Net.InSession)
                Watch.MadeHere(rig, before, after, Time.unscaledTime);
        }

        /// <summary>Each frame, from <see cref="FireController"/>.</summary>
        internal static void Update()
        {
            if (!Net.InSession)
            {
                Watch.Clear();
                return;
            }
            var now = Time.unscaledTime;
            if (now < lookAt)
                return;
            lookAt = now + LookEvery;
            // Not aboard until the engine's call is known here: one standing as a player joins came as a new one with
            // the first word from its simulator.
            var aboard = FiremanRig.TryGetTended(PlayerManager.Car, out var rig) && rig.OrdersKnown;
            var call = Watch.Look(aboard ? rig : null, aboard ? rig.Fireman.Call : FiremanCall.None, aboard ? rig.Fireman.CallLeft : 0f, now);
            if (call == FiremanCall.None)
                return;
            FireController.Announce(Notice(rig.Car.ID, call));
            CallSound.Play();
        }

        internal static string Notice(string engine, FiremanCall call) => $"{engine}: {FiremanOrders.Said(call)}";
    }
}
