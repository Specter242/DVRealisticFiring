using System.Collections.Generic;
using DV.ThingTypes;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
 internal static class RunPar
    {
        private enum CarKind { Car, Loco, Tender }

        private static readonly Dictionary<TrainCarLivery, CarKind> Kinds = new Dictionary<TrainCarLivery, CarKind>();

        // The game tells a kind by its name's letters, in new strings each time: once a livery is enough.
        private static CarKind KindOf(TrainCar car)
        {
            var livery = car != null ? car.carLivery : null;
            if (livery == null)
                return CarKind.Car;
            if (!Kinds.TryGetValue(livery, out var kind))
                Kinds[livery] = kind = CarTypes.IsTender(livery) ? CarKind.Tender : CarTypes.IsAnyLocomotiveOrTender(livery) ? CarKind.Loco : CarKind.Car;
            return kind;
        }

        /// <summary>Par for one sim tick of <paramref name="car"/>, firebox kg; 0 with its fire out or over a time skip.</summary>
        internal static float Tick(TrainCar car, float dt, bool fireOn, float speed, float maxCombustionRate)
        {
            if (car == null || !fireOn || !(dt > 0f) || dt > 1f)
                return 0f;
            var absSpeed = Mathf.Abs(speed);
            if (float.IsNaN(absSpeed) || absSpeed > 100f)
                return 0f;
            var profile = ProfileFor(car, maxCombustionRate);
            if (absSpeed <= FiringRun.Moving)
                return (float)FuelPar.Par(profile, dt, 0.0, 0.0);
            var trailingTonnes = 0.0;
            var cars = car.trainset != null ? car.trainset.cars : null;
            if (cars != null)
            {
                for (var i = 0; i < cars.Count; i++)
                {
                    var other = cars[i];
                    if (other == null || other.carLivery == null || other.massController == null)
                        continue;
                    if (KindOf(other) != CarKind.Car)
                        continue;
                    var m = other.massController.TotalMass;
                    if (m > 0f && !float.IsInfinity(m))
                        trailingTonnes += m * 0.001;
                }
            }
            var distance = absSpeed * dt;
            return (float)FuelPar.Par(profile, 0.0, distance, trailingTonnes * distance * 0.001);
        }

        private static FuelParProfile ProfileFor(TrainCar car, float maxCombustionRate)
        {
            var livery = car.carLivery?.id;
            var locoMass = 0f;
            if (car.massController != null)
            {
                locoMass = car.massController.TotalMass * 0.001f;
                var tender = car.rearCoupler?.coupledTo?.train;
                if (KindOf(tender) == CarKind.Tender && tender.massController != null)
                    locoMass += tender.massController.TotalMass * 0.001f;
            }
            return FuelPar.ForLivery(livery, locoMass, maxCombustionRate);
        }
    }
}
