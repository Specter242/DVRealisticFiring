using System.Runtime.CompilerServices;
using LocoSim.Implementations;

namespace RealisticFiring.Sim
{
    /// <summary>
    /// The car each sim component belongs to, for the patches on stock ticks
    /// that ask whether this game simulates the car (<see cref="Net.Follows"/>).
    /// Filled as a car's sim is set up.
    /// </summary>
    internal static class SimCars
    {
        private static readonly ConditionalWeakTable<SimComponent, TrainCar> Cars = new ConditionalWeakTable<SimComponent, TrainCar>();

        internal static void Register(TrainCar car, SimulationFlow flow)
        {
            if (car == null || flow == null || flow.OrderedSimComps == null)
                return;
            foreach (var component in flow.OrderedSimComps)
            {
                if (component == null)
                    continue;
                Cars.Remove(component);
                Cars.Add(component, car);
            }
        }

        /// <summary>The car of <paramref name="component"/>; null when not registered.</summary>
        internal static TrainCar Of(SimComponent component) =>
            component != null && Cars.TryGetValue(component, out var car) ? car : null;
    }
}
