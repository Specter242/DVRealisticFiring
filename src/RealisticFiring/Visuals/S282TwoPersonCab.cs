using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RealisticFiring.Visuals
{
 internal static class S282TwoPersonCab
    {
        internal const string Livery = "LocoS282A";
        internal const string RootName = "[RealisticFiring two-person cab]";

        /// <summary>
        /// A group of stock parts moved together: the first part's origin goes to <see cref="At"/> in the car's
        /// frame, m, and the group turns <see cref="Turn"/> degrees about the cab's up (positive toward the
        /// fireman's side, as the layout check's).
        /// </summary>
        private readonly struct Move
        {
            public Move(string[] paths, Vector3 at, float turn)
            {
                Paths = paths;
                At = at;
                Turn = turn;
            }

            public string[] Paths { get; }
            public Vector3 At { get; }
            public float Turn { get; }
        }

        private static readonly Move[] Moves =
        {
            new Move(new[] { PressureGauge }, new Vector3(-0.02f, 3.0f, 0.05f), 45f),
            new Move(new[] { TemperatureGauge }, new Vector3(-0.06f, 2.8f, 0.1f), 90f),
        };

        private const string PressureGauge = "Swivelables/Pressuremeter";
        private const string TemperatureGauge = "Swivelables/Temperature";

 private static readonly (string Path, Vector3 By)[] Plates =
        {
            ("LocoS282A_Interior_Labels/BoilerPressure", new Vector3(-0.10f, 0f, 0f)),
            ("LocoS282A_Interior_Labels/FireTemperature", new Vector3(-0.285f, 0f, 0f)),
        };

        private const float StemRadius = 0.008f;
        private const float StemFlangeRadius = 0.014f;

        private static float nextCheck;
        private static int checkedVersion = -1;

        /// <summary>Whether <paramref name="car"/> is an S282 whose cab is laid out for two now.</summary>
        internal static bool Applies(TrainCar car) =>
            car != null && car.carLivery != null && car.carLivery.id == Livery && Upgrades.Fittings.HasTwoPersonCab(car);

        /// <summary>
        /// Lays out every loaded S282 cab as its upgrade says, checking once a second, at once when the cab is new
        /// or the upgrades changed; call every frame.
        /// </summary>
        internal static void EnsureFitted()
        {
            var changed = checkedVersion != Upgrades.Fittings.Version;
            if (!changed && !CabPreload.FreshCab && Time.unscaledTime < nextCheck)
                return;
            nextCheck = Time.unscaledTime + 1f;
            checkedVersion = Upgrades.Fittings.Version;
            var spawner = CarSpawner.Instance;
            if (spawner == null || spawner.AllCars == null)
                return;
            foreach (var car in spawner.AllCars)
            {
                if (car == null || car.carLivery == null || car.carLivery.id != Livery || car.loadedInterior == null)
                    continue;
                var interior = car.loadedInterior.transform;
                var root = interior.Find(RootName);
                var wanted = Applies(car);
                if (wanted && root == null)
                {
                    var moved = Fit(car, interior);
                    Main.Mod.Logger.Log($"{car.ID}: the cab laid out for two: {moved} (upgrades version {checkedVersion})");
                    DropGrateCab.Rebuild(car, interior);
                }
                else if (wanted)
                {
                    root.GetComponent<S282GaugePlumbing>()?.Keep();
                    // The fireman's glass, once the cab's try cocks are in (#159).
                    var glass = FiremanGlassCab.Build(car, interior, root);
                    if (glass != null)
                        Main.Mod.Logger.Log($"{car.ID}: {glass}");
                }
                else if (!wanted && root != null)
                {
                    root.GetComponent<S282GaugePlumbing>()?.PutBack();
                    root.GetComponent<MovedParts>()?.PutBack();
                    Object.DestroyImmediate(root.gameObject);
                    Main.Mod.Logger.Log($"{car.ID}: the cab back as it came: its gauges are turned to the engineer again (upgrades version {checkedVersion})");
                    DropGrateCab.Rebuild(car, interior);
                }
            }
        }

        private static string Fit(TrainCar car, Transform interior)
        {
            // The places are in the car's frame and the gauges in the cab's, a frame's travel behind it on a moving
            // engine (CabFrame): unsettled, that travel stayed in the gauges until the cab next loaded (#379).
            CabRay.Settle(car);
            var root = new GameObject(RootName);
            root.transform.SetParent(interior, false);
            var record = root.AddComponent<MovedParts>();
            var notes = new List<string>();
            foreach (var move in Moves)
            {
                var parts = new List<Transform>();
                foreach (var path in move.Paths)
                {
                    var t = interior.Find(path);
                    if (t != null)
                        parts.Add(t);
                    else
                        notes.Add($"no '{path}'");
                }
                if (parts.Count == 0 || parts[0] != interior.Find(move.Paths[0]))
                    continue;
                var pivot = parts[0].position;
                var stockPivot = interior.InverseTransformPoint(pivot);
                var to = car.transform.TransformPoint(move.At);
                var turn = Quaternion.AngleAxis(move.Turn, interior.up);
                foreach (var t in parts)
                {
                    record.Remember(t);
                    t.position = to + turn * (t.position - pivot);
                    t.rotation = turn * t.rotation;
                }
                notes.Add($"{move.Paths[0]} to ({move.At.x:F2}, {move.At.y:F2}, {move.At.z:F2}) m, turned {move.Turn:F0}°");
                if (move.Paths[0] == PressureGauge)
                    notes.Add(S282GaugePlumbing.Fit(car, interior, root, stockPivot, interior.InverseTransformPoint(to), move.Turn));
                else if (move.Paths[0] == TemperatureGauge)
                {
                    notes.Add(Stem(car, root.transform, parts[0]));
                    if (S282CabFittingsModel.TryGet("tempGaugeCap", out var capModel))
                    {
                        var capFrame = new GameObject("temperature gauge capillary").transform;
                        capFrame.SetParent(root.transform, false);
                        capFrame.localPosition = new Vector3(capModel.Seat[0], capModel.Seat[1], capModel.Seat[2]);
                        capFrame.localRotation = Quaternion.Euler(0f, capModel.Seat[3], 0f);
                        capModel.AttachMeshes(capFrame.gameObject, capFrame, interior, "tempGaugeCap");
                    }
                }
            }
            foreach (var (path, by) in Plates)
            {
                var plate = interior.Find(path);
                if (plate == null)
                {
                    notes.Add($"no '{path}'");
                    continue;
                }
                record.Remember(plate);
                plate.position += car.transform.TransformVector(by);
            }
            return string.Join("; ", notes);
        }

        // A stem from the middle of the gauge's drawn body straight back into the backhead.
        private static string Stem(TrainCar car, Transform frame, Transform gauge)
        {
            CabRay.Settle(car);
            var renderers = gauge.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
                return "no stem: the temperature gauge draws nothing";
            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
                bounds.Encapsulate(r.bounds);
            var middle = frame.InverseTransformPoint(bounds.center);
            return StokerCab.PipeToBackhead(frame, car, new Vector2(middle.x, middle.y), middle.z, StemRadius, StemFlangeRadius,
                "temperature gauge stem", null);
        }

        /// <summary>The stock parts this layout moved, and where they were, to put them back.</summary>
        private sealed class MovedParts : MonoBehaviour
        {
            private readonly List<(Transform Part, Vector3 LocalPosition, Quaternion LocalRotation)> parts =
                new List<(Transform, Vector3, Quaternion)>();

            public void Remember(Transform part) => parts.Add((part, part.localPosition, part.localRotation));

            public void PutBack()
            {
                for (var i = parts.Count - 1; i >= 0; i--)
                {
                    var (part, position, rotation) = parts[i];
                    if (part == null)
                        continue;
                    part.localPosition = position;
                    part.localRotation = rotation;
                }
                parts.Clear();
            }
        }
    }
}
