using System.Collections.Generic;
using UnityEngine;

namespace RealisticFiring.Visuals
{
 internal static class CabRay
    {
        /// <summary>A hit, where it is drawn in the car's frame.</summary>
        internal readonly struct Hit
        {
            public Hit(Vector3 point, Vector3 normal, float distance, Collider collider)
            {
                Point = point;
                Normal = normal;
                Distance = distance;
                Collider = collider;
            }

            public Vector3 Point { get; }
            public Vector3 Normal { get; }
            public float Distance { get; }
            public Collider Collider { get; }
        }

        /// <summary>
        /// Puts <paramref name="car"/>'s cab interior where the car is drawn,
        /// as the game does at the end of each frame, and its colliders with
        /// it. Call before a build reads positions from the interior and the
        /// car together; standing, it changes nothing.
        /// </summary>
        public static void Settle(TrainCar car)
        {
            if (car == null)
                return;
            var interior = car.interior;
            if (interior != null)
            {
                interior.SetPositionAndRotation(car.transform.position, car.transform.rotation);
                var physics = car.GetComponent<TrainCarInteriorPhysics>();
                if (physics != null && physics.syncColliders && physics.interiorRb != null)
                {
                    physics.interiorRb.position = interior.position;
                    physics.interiorRb.rotation = interior.rotation;
                }
            }
            Physics.SyncTransforms();
        }

        /// <summary>
        /// Every surface of <paramref name="car"/> along a ray, nearest first,
        /// skipping triggers, layers outside <paramref name="layers"/>, and
        /// the fire door's invisible plate for thrown pieces. The
        /// ray and the hits are in the car's drawn pose; each collider is
        /// cast in the pose its body has in the physics.
        /// </summary>
        public static List<Hit> CastAll(TrainCar car, Vector3 from, Vector3 direction, float reach, int layers = ~0)
        {
            var hits = new List<Hit>();
            if (car == null || direction == Vector3.zero)
                return hits;
            Physics.SyncTransforms();
            var frame = car.transform;
            var localFrom = frame.InverseTransformPoint(from);
            var localWay = frame.InverseTransformDirection(direction.normalized);
            foreach (var collider in Colliders(car))
            {
                if (!collider.enabled || collider.isTrigger || !collider.gameObject.activeInHierarchy
                    || (layers & (1 << collider.gameObject.layer)) == 0 || TrainCar.Resolve(collider.gameObject) != car
                    // The invisible plate round the fire door that keeps thrown pieces in the cab: it reaches past
                    // the backhead, and a steam lever stood on it, off the S060's boiler by the window (#195).
                    || collider.gameObject.name == Items.FuelFireboxIntake.FrameName)
                    continue;
                var pose = PhysicsPose(car, collider);
                if (!collider.Raycast(new Ray(pose.At + pose.Turn * localFrom, pose.Turn * localWay), out var hit, reach))
                    continue;
                var back = Conjugate(pose.Turn);
                hits.Add(new Hit(frame.TransformPoint(back * (hit.point - pose.At)), frame.TransformDirection(back * hit.normal), hit.distance, collider));
            }
            hits.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            return hits;
        }

        /// <summary>
        /// The distance to the first surface of <paramref name="car"/> along a
        /// ray, skipping triggers and interactable controls.
        /// </summary>
        public static bool TryHit(TrainCar car, Vector3 from, Vector3 direction, float reach, out float distance, out Collider collider)
        {
            distance = 0f;
            collider = null;
            var interactable = LayerMask.NameToLayer("Interactable");
            foreach (var hit in CastAll(car, from, direction, reach))
            {
                if (hit.Collider.gameObject.layer == interactable)
                    continue;
                distance = hit.Distance;
                collider = hit.Collider;
                return true;
            }
            return false;
        }

        // The car's own colliders and its cab's: the interior and the
        // external interactables sit in the car's [interior] container, apart
        // from the car.
        private static IEnumerable<Collider> Colliders(TrainCar car)
        {
            foreach (var collider in car.GetComponentsInChildren<Collider>())
                yield return collider;
            if (car.interior == null)
                yield break;
            foreach (var collider in car.interior.GetComponentsInChildren<Collider>())
                yield return collider;
        }

        // Where the car's frame is, in the physics, for this collider: its
        // container's pose (the car, or the [interior] the game keeps on the
        // car), moved as far as its body's physics pose is from where the
        // body is drawn (the car's own body runs ahead of its interpolated
        // transform).
        private static (Vector3 At, Quaternion Turn) PhysicsPose(TrainCar car, Collider collider)
        {
            var home = car.interior != null && collider.transform.IsChildOf(car.interior) ? car.interior : car.transform;
            var body = collider.attachedRigidbody;
            return body == null
                ? (home.position, home.rotation)
                : ToPhysics(home.position, home.rotation, body.position, body.rotation, body.transform.position, body.transform.rotation);
        }

        /// <summary>
        /// A frame drawn at (<paramref name="homeAt"/>, <paramref name="homeTurn"/>)
        /// on a body drawn at (<paramref name="drawnAt"/>, <paramref name="drawnTurn"/>)
        /// whose physics has it at (<paramref name="bodyAt"/>, <paramref name="bodyTurn"/>):
        /// where the frame is in the physics.
        /// </summary>
        internal static (Vector3 At, Quaternion Turn) ToPhysics(Vector3 homeAt, Quaternion homeTurn,
            Vector3 bodyAt, Quaternion bodyTurn, Vector3 drawnAt, Quaternion drawnTurn)
        {
            var fix = bodyTurn * Conjugate(drawnTurn);
            return (bodyAt + fix * (homeAt - drawnAt), fix * homeTurn);
        }

        // A unit rotation's inverse, in managed code.
        internal static Quaternion Conjugate(Quaternion turn) => new Quaternion(-turn.x, -turn.y, -turn.z, turn.w);
    }
}
