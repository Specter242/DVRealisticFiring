using System;
using System.Collections.Generic;
using System.Linq;
using DV.JObjectExtstensions;
using DV.Logic.Job;
using DV.ServicePenalty;
using DV.Utils;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace RealisticFiring.Upgrades
{
    /// <summary>
    /// The engines a rebuild (<see cref="StockLiveConversion"/>) deleted and could not spawn again (#434): each is
    /// kept as it was saved, for the save it stood in, and put into that save with the cars that stand there, its
    /// number and its fees' date kept for it too. So it comes back when the save is loaded. The game loads a car
    /// where its data says, whatever stands there, so one whose place has been taken since is saved on the nearest
    /// clear track, and a coupling to a car that has gone is let go.
    /// </summary>
    internal static class HeldEngines
    {
        private const string CarsKey = "carsData", GuidKey = "carGuid", IdKey = "id", FeesDateKey = "t";

        /// <summary>How far the place it stood in may be fouled at each end, m: the car it stands coupled to is that near.</summary>
        private const float EndSlack = 1f;

        /// <summary>A coupler moved farther than this, m, is no longer the one it was coupled to.</summary>
        private const float CouplerMoved = 0.5f;

        // Clear track is looked for this far out from where it stood, in steps of this, m.
        private const float SearchRange = 3000f, SearchStep = 50f;

        /// <summary>A bogie farther than this, m, from the place on its track it was saved at: the track has moved, as a turntable's does.</summary>
        private const float TrackMoved = 1f;

        /// <summary>A neighbor's coupler, where it was, in the world's own coordinates, and how its end of the coupling was made.</summary>
        internal struct End
        {
            public Coupler Other;
            public Vector3 Place;
            public int State;
            public bool Hose, Cock;
        }

        /// <summary>An engine as it stood just before it was deleted.</summary>
        internal sealed class Engine
        {
            // Weak: a save's whole data is not kept alive once its game is left.
            internal WeakReference<SaveGameData> Save;
            internal JObject Data;
            internal string Guid;
            internal string Id;
            internal DateTime? FeesSince;
            internal Bounds Bounds;
            internal Vector3 RearBogie, FrontBogie;
            internal End Front, Rear;

            /// <summary>
            /// A copy for one save to place and uncouple: the next save starts again from the engine as it stood, whose
            /// neighbors may be back or its place clear.
            /// </summary>
            internal Engine ForOneSave()
            {
                var copy = (Engine)MemberwiseClone();
                copy.Data = (JObject)Data.DeepClone();
                return copy;
            }

            internal bool BelongsTo(SaveGameData save) => save != null && Save.TryGetTarget(out var own) && ReferenceEquals(own, save);
        }

        private static readonly Dictionary<string, Engine> Held = new Dictionary<string, Engine>();

        private static SaveGameData CurrentSave => SingletonBehaviour<SaveGameManager>.Instance?.data;

        /// <summary>
        /// Whether an engine could be kept: its patches are in, and there is a save for it to go into. With either
        /// missing, one that failed to spawn would be lost, so none is rebuilt in place.
        /// </summary>
        internal static bool CanKeep => PatchesIn(Main.FailedPatches) && CurrentSave != null;

        /// <summary>Whether none of the patches that save a kept engine is among <paramref name="failed"/>, by full name.</summary>
        internal static bool PatchesIn(IEnumerable<string> failed) =>
            !failed.Any(f => f == typeof(SavingCars).FullName || f == typeof(SavingFees).FullName);

        /// <summary><paramref name="car"/> as it stands now, with its save data, before it is deleted.</summary>
        internal static Engine Describe(TrainCar car, JObject data, DateTime? feesSince) => new Engine
        {
            Save = new WeakReference<SaveGameData>(CurrentSave),
            Data = data,
            Guid = car.CarGUID,
            Id = car.ID,
            FeesSince = feesSince,
            Bounds = car.Bounds,
            RearBogie = car.transform.InverseTransformPoint(car.RearBogie.transform.position),
            FrontBogie = car.transform.InverseTransformPoint(car.FrontBogie.transform.position),
            Front = At(car.frontCoupler),
            Rear = At(car.rearCoupler),
        };

        private static End At(Coupler mine)
        {
            var other = mine != null ? mine.coupledTo : null;
            return other == null ? default : new End
            {
                Other = other,
                Place = other.transform.position - WorldMover.currentMove,
                State = (int)other.state,
                Hose = other.hoseAndCock.IsHoseConnected,
                Cock = other.hoseAndCock.cockOpen,
            };
        }

        /// <summary>Keeps <paramref name="engine"/>, deleted and not spawned again, for its save; its number goes to no other car.</summary>
        internal static void Keep(Engine engine)
        {
            Held[engine.Guid] = engine;
            SingletonBehaviour<IdGenerator>.Instance?.ReserveCarId(engine.Id);
        }

        /// <summary>Lets go of the engines of a game that has been left: they are in its save, or it was never saved.</summary>
        internal static void Forget()
        {
            if (Held.Count == 0)
                return;
            var save = CurrentSave;
            foreach (var gone in Held.Values.Where(h => !h.BelongsTo(save)).ToList())
                Held.Remove(gone.Guid);
        }

        /// <summary>
        /// The cars' save data <paramref name="saved"/> with <paramref name="held"/> engines added, each unless a car of
        /// its GUID is there.
        /// </summary>
        internal static void WithHeld(JObject saved, IEnumerable<JObject> held)
        {
            var cars = saved?.GetJObjectArray(CarsKey)?.ToList();
            if (cars == null)
                return;
            var there = new HashSet<string>(cars.Select(c => c.GetString(GuidKey)));
            var missing = held.Where(h => there.Add(h.GetString(GuidKey))).ToList();
            if (missing.Count > 0)
                saved.SetJObjectArray(CarsKey, cars.Concat(missing).ToArray());
        }

        /// <summary>The engines' fee dates <paramref name="saved"/> with those of <paramref name="held"/> engines added, each unless its number is there.</summary>
        internal static JObject[] WithFees(JObject[] saved, IEnumerable<(string Id, DateTime Since)> held)
        {
            var all = (saved ?? new JObject[0]).ToList();
            var there = new HashSet<string>(all.Select(d => d.GetString(IdKey)));
            foreach (var (id, since) in held)
            {
                if (!there.Add(id))
                    continue;
                var dated = new JObject();
                dated.SetString(IdKey, id);
                dated.SetDouble(FeesDateKey, since.ToOADate());
                all.Add(dated);
            }
            return all.ToArray();
        }

        /// <summary>Lets go of a coupling in a car's save data: <paramref name="end"/> "F" or "R".</summary>
        internal static void Uncouple(JObject data, string end)
        {
            data.SetInt("couplerState" + end, (int)ChainCouplerInteraction.State.Parked);
            data.SetBool("airHose" + end, false);
            data.SetBool("airCock" + end, false);
        }

        /// <summary>
        /// Makes a neighbor's end of a coupling in the cars' save data again as it was: the game let it go with the
        /// lost engine, and couples two cars on loading only from the end that has the chain. <paramref name="end"/>
        /// "F" or "R", the neighbor's.
        /// </summary>
        internal static void Recouple(JObject saved, string guid, string end, int state, bool hose, bool cock)
        {
            // The array itself: the game's own reader gives copies.
            var car = (saved?[CarsKey] as JArray)?.OfType<JObject>().FirstOrDefault(c => c.GetString(GuidKey) == guid);
            if (car == null)
                return;
            car.SetInt("couplerState" + end, state);
            car.SetBool("airHose" + end, hose);
            car.SetBool("airCock" + end, cock);
        }

        private static void Recouple(JObject saved, End end) =>
            Recouple(saved, end.Other.train.CarGUID, end.Other.isFrontCoupler ? "F" : "R", end.State, end.Hose, end.Cock);

        // Whether both bogies' places on their tracks are still where they were in the world.
        private static bool OnItsTrack(Engine engine, Vector3 stood, Quaternion turned) =>
            Near(engine.Data, "bog1", stood + turned * engine.RearBogie) && Near(engine.Data, "bog2", stood + turned * engine.FrontBogie);

        private static bool Near(JObject data, string bogie, Vector3 at)
        {
            var tracks = SingletonBehaviour<RailTrackRegistryBase>.Instance.OrderedRailtracks;
            if (data.GetBool(bogie + "Derailed") == true || !(data.GetInt(bogie + "TrackChildInd") is int index) || index < 0 || index >= tracks.Length)
                return true;
            var nearest = RailTrack.GetClosestPoint(tracks[index], at).Item1;
            // Along the track too: a turntable turned half round has the same line of track, the other way about.
            return nearest.HasValue && ((Vector3)nearest.Value.position + WorldMover.currentMove - at).sqrMagnitude < TrackMoved * TrackMoved
                   && Math.Abs(nearest.Value.span - (data.GetDouble(bogie + "PosOnTrack") ?? nearest.Value.span)) < TrackMoved;
        }

        // Puts an engine's data right for the world as it is being saved: on clear track, coupled only to what is still
        // there, whose own end is put right in the saved cars too.
        private static void Place(Engine engine, List<Engine> others, JObject saved)
        {
            var front = StillThere(engine.Front);
            var rear = StillThere(engine.Rear);
            var turned = Quaternion.Euler(engine.Data.GetVector3("rotation") ?? Vector3.zero);
            var stood = (engine.Data.GetVector3("position") ?? Vector3.zero) + WorldMover.currentMove;
            var middle = stood + turned * new Vector3(0f, 0f, engine.Bounds.center.z);
            var half = engine.Bounds.extents;
            var within = new Vector3(half.x, half.y, Mathf.Max(1f, half.z - EndSlack));
            var neighbor = rear ? engine.Rear.Other.train : front ? engine.Front.Other.train : null;
            if (!OnItsTrack(engine, stood, turned) || CarSpawner.IsBoxOverlapping(middle, within, turned, neighbor) || others.Any(o => TooNear(engine, middle, o)))
            {
                front = rear = false;
                if (Move(engine, middle, turned * Vector3.forward, others, out var how))
                    Main.Mod?.Logger.Log($"{engine.Id}: something stands where it stood, or the track has moved; saved on clear track {how}");
                else
                    Main.Mod?.Logger.Error($"{engine.Id}: something stands where it stood, or the track has moved, and no clear track was found for it; saved where it stood");
            }
            if (front)
                Recouple(saved, engine.Front);
            else
                Uncouple(engine.Data, "F");
            if (rear)
                Recouple(saved, engine.Rear);
            else
                Uncouple(engine.Data, "R");
        }

        // A car the game has cleared away may be kept, switched off, for its next spawn: it has no logic car then.
        internal static bool StillThere(End end) =>
            end.Other != null && end.Other.train != null && end.Other.train.logicCar != null && !end.Other.IsCoupled()
            && (end.Other.transform.position - WorldMover.currentMove - end.Place).sqrMagnitude < CouplerMoved * CouplerMoved;

        private static bool TooNear(Engine engine, Vector3 middle, Engine other)
        {
            var turned = Quaternion.Euler(other.Data.GetVector3("rotation") ?? Vector3.zero);
            var its = (other.Data.GetVector3("position") ?? Vector3.zero) + WorldMover.currentMove + turned * new Vector3(0f, 0f, other.Bounds.center.z);
            var apart = Mathf.Max(1f, engine.Bounds.extents.z + other.Bounds.extents.z - EndSlack);
            return (its - middle).sqrMagnitude < apart * apart;
        }

        // Onto the nearest track with room, by the game's own search, and set on it as TrainCar.SetTrack sets a car.
        private static bool Move(Engine engine, Vector3 from, Vector3 facing, List<Engine> others, out string how)
        {
            how = null;
            var registry = SingletonBehaviour<RailTrackRegistryBase>.Instance;
            // A second kept engine can want the same clear spot, which the search can't see: it then looks from farther round.
            for (var i = 0; i <= 8; i++)
            {
                var target = i == 0 ? from : from + Quaternion.Euler(0f, 45f * i, 0f) * Vector3.forward * 200f;
                var found = CarSpawner.GetPointOnClosestAvailableTrackForCar(target, engine.Bounds.extents, registry.OrderedRailtracks, 1f, SearchStep, SearchRange);
                if (!found.HasValue)
                    continue;
                var (track, point) = found.Value;
                var index = Array.IndexOf(registry.OrderedRailtracks, track);
                var middle = (Vector3)point.position + WorldMover.currentMove;
                if (index < 0 || others.Any(o => TooNear(engine, middle, o)))
                    continue;
                var forward = Vector3.Dot(point.forward, facing) < 0f ? -point.forward : point.forward;
                var turned = Quaternion.LookRotation(forward);
                var stands = middle - forward * engine.Bounds.center.z;
                var rear = RailTrack.GetClosestPoint(track, stands + turned * engine.RearBogie).Item1;
                var front = RailTrack.GetClosestPoint(track, stands + turned * engine.FrontBogie).Item1;
                if (!rear.HasValue || !front.HasValue)
                    continue;
                var rearAt = (Vector3)rear.Value.position + WorldMover.currentMove;
                var frontAt = (Vector3)front.Value.position + WorldMover.currentMove;
                if ((frontAt - rearAt).sqrMagnitude < 0.01f)
                    continue;
                stands += Vector3.Lerp(rearAt, frontAt, 0.5f) - (stands + turned * Vector3.Lerp(engine.RearBogie, engine.FrontBogie, 0.5f));
                var data = engine.Data;
                data.SetVector3("position", stands - WorldMover.currentMove);
                data.SetVector3("rotation", Quaternion.LookRotation(frontAt - rearAt).eulerAngles);
                data.SetInt("bog1TrackChildInd", index);
                data.SetDouble("bog1PosOnTrack", rear.Value.span);
                data.SetInt("bog2TrackChildInd", index);
                data.SetDouble("bog2PosOnTrack", front.Value.span);
                how = $"{(middle - from).magnitude:F0} m off";
                return true;
            }
            return false;
        }

        private static List<Engine> ForThisSave()
        {
            Forget();
            return Held.Values.ToList();
        }

        /// <summary>Puts the engines lost in a rebuild into the save they stood in, with the cars that stand there.</summary>
        [HarmonyPatch(typeof(CarsSaveManager), nameof(CarsSaveManager.GetCarsSaveData))]
        private static class SavingCars
        {
            private static void Postfix(JObject __result)
            {
                if (Held.Count == 0)
                    return;
                try
                {
                    var placed = new List<Engine>();
                    foreach (var kept in ForThisSave())
                    {
                        var engine = kept.ForOneSave();
                        // Where it can't be placed anew it is still saved, where it stood.
                        try
                        {
                            Place(engine, placed, __result);
                        }
                        catch (Exception e)
                        {
                            Main.Mod?.Logger.Error($"{engine.Id}: finding its place in the save failed; saved where it stood: {e}");
                        }
                        placed.Add(engine);
                    }
                    WithHeld(__result, placed.Select(h => h.Data));
                }
                catch (Exception e)
                {
                    Main.Mod?.Logger.Error($"Saving an engine lost in the shops failed: {e}");
                }
            }
        }

        /// <summary>And the date its fees run from, which the game keeps apart from the engine.</summary>
        [HarmonyPatch(typeof(LocoDebtController), nameof(LocoDebtController.GetExistingLocosDebtsSaveData))]
        private static class SavingFees
        {
            private static void Postfix(ref JObject[] __result)
            {
                if (Held.Count == 0)
                    return;
                try
                {
                    __result = WithFees(__result, ForThisSave().Where(h => h.FeesSince.HasValue).Select(h => (h.Id, h.FeesSince.Value)));
                }
                catch (Exception e)
                {
                    Main.Mod?.Logger.Error($"Saving the fees of an engine lost in the shops failed: {e}");
                }
            }
        }
    }
}
