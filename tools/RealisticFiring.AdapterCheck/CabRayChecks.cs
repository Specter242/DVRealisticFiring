using System;
using RealisticFiring.Visuals;
using UnityEngine;

namespace RealisticFiring.AdapterCheck
{
 internal static class CabRayChecks
    {
        internal static void Run(Action<bool, string> check)
        {
            var yaw = new Quaternion(0f, 0.2588190f, 0f, 0.9659258f); // 30° about up
            var car = new Vector3(1200f, 140f, -830f);
            var lever = new Vector3(1.014f, 3.097f, 0.194f);
            foreach (var lead in new[] { 0f, 0.32f, -0.32f })
            {
                // The car's body in the physics, lead m ahead along the car of where it is drawn.
                var body = car + yaw * new Vector3(0f, 0f, lead);
                var onBody = CabRay.ToPhysics(car, yaw, body, yaw, car, yaw);
                var physical = onBody.At + onBody.Turn * lever;
                check(Near(physical, body + yaw * lever), $"a point on the car's body is cast where its physics has it ({lead:F2} m lead)");
                var back = CabRay.Conjugate(onBody.Turn) * (physical - onBody.At);
                check(Near(back, lever), $"its hit comes back to the car's frame unmoved ({lead:F2} m lead)");
                // The [interior], drawn at the car and static in the physics: no lead.
                var inCab = CabRay.ToPhysics(car, yaw, car, yaw, car, yaw);
                check(Near(inCab.At + inCab.Turn * lever, car + yaw * lever), $"a point in the cab is cast where the cab is drawn ({lead:F2} m lead)");
            }
            var turned = new Quaternion(0f, 0.0087265f, 0f, 0.9999619f); // the body 1° further round
            var swung = CabRay.ToPhysics(car, yaw, car, turned * yaw, car, yaw);
            check(Near(swung.At + swung.Turn * lever, car + turned * yaw * lever), "a body turned in the physics carries the frame round with it");
        }

        private static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 1e-6f;
    }
}
