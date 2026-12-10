using UnityEngine;

namespace RealisticFiring.Sim
{
 internal static class FollowerTick
    {
        // The longest step, as the game's sim splits a long frame (SimController.maxTickTime's order).
        private const float MostDelta = 0.05f;

        /// <summary>Steps <paramref name="car"/>'s followed parts by <paramref name="delta"/> s; nothing on a car this game simulates.</summary>
        internal static void Step(TrainCar car, float delta)
        {
            if (car == null || !Net.Follows(car) || !(delta > 0f))
                return;
            var steps = Mathf.Max(1, Mathf.CeilToInt(delta / MostDelta));
            var each = delta / steps;
            FireboxRegistry.TryGet(car, out var firebox);
            RealisticOilFirebox.TryGet(car, out var oil);
            var engine = EngineDrift.EngineOf(car);
            for (var i = 0; i < steps; i++)
            {
                // Its tick takes the follower's way on a followed car.
                firebox?.Tick(each);
                oil?.Tick(each);
                if (engine != null)
                    Patches.SuperheaterTickPatch.Run(engine, each);
            }
        }
    }
}
