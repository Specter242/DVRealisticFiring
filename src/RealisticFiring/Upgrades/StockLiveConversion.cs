using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DV.CabControls;
using DV.Customization;
using DV.Customization.Gadgets;
using DV.JObjectExtstensions;
using DV.LocoRestoration;
using DV.Logic.Job;
using DV.ServicePenalty;
using DV.ThingTypes;
using DV.Utils;
using HarmonyLib;
using LocoSim.Definitions;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Items;
using RealisticFiring.Sim;
using UnityEngine;

namespace RealisticFiring.Upgrades
{
 internal static class StockLiveConversion
    {
        private const float LookInterval = 1f;

        /// <summary>Stress is ignored this long while the rebuilt engine's couplings settle, s.</summary>
        private const float StressSettle = 3f;

        /// <summary>Engines farther than this from the player convert without a notice (one the player owns or drove last is always told), m.</summary>
        private const float NoticeRange = 250f;

        private static float nextLook;
        private static bool broken;
        private static readonly Dictionary<TrainCar, (LiveConversionVerdict Verdict, string Why, float At)> Told = new Dictionary<TrainCar, (LiveConversionVerdict, string, float)>();
        private static readonly Dictionary<TrainCar, (LiveConversionVerdict Verdict, string Why)> Last = new Dictionary<TrainCar, (LiveConversionVerdict, string)>();
        private static readonly HashSet<string> Failed = new HashSet<string>();

        // Engines already rebuilt for parts they were built without, by GUID: not again this session, whatever
        // they came out as, so a part that can't be built on one never has it rebuilt over and over.
        private static readonly HashSet<string> Refitted = new HashSet<string>();

        // The game's private members it is rebuilt with; bound once, checked at load (GameMembers).
        private static class Game
        {
            internal static readonly AccessTools.FieldRef<CarSpawner, bool> Pooling =
                AccessTools.FieldRefAccess<CarSpawner, bool>("useCarPooling");

            internal static readonly AccessTools.FieldRef<CarSpawner, Dictionary<TrainCarLivery, JObject>> DeletedUnique =
                AccessTools.FieldRefAccess<CarSpawner, Dictionary<TrainCarLivery, JObject>>("deletedUniqueCarLiveryToLastCarState");

            internal static readonly Func<JObject, RailTrack[], TrainCar> Instantiate =
                (Func<JObject, RailTrack[], TrainCar>)Delegate.CreateDelegate(typeof(Func<JObject, RailTrack[], TrainCar>), Require(AccessTools.Method(typeof(CarsSaveManager), "InstantiateCarFromSavegame")));

            internal static readonly Action<JObject> RestoreConnections =
                (Action<JObject>)Delegate.CreateDelegate(typeof(Action<JObject>), Require(AccessTools.Method(typeof(CarsSaveManager), "RestoreCarConnections")));

            // TrainCar.OnDestroyCar's backing field: raised by Unity's OnDestroy, at the frame's end, for a car destroyed
            // outright (a pooled car raises it as it is pooled).
            internal static readonly AccessTools.FieldRef<TrainCar, Action<TrainCar>> DestroyedEvent =
                AccessTools.FieldRefAccess<TrainCar, Action<TrainCar>>(nameof(TrainCar.OnDestroyCar));

            internal static readonly MethodInfo SetLastLoco = Require(AccessTools.PropertySetter(typeof(PlayerManager), nameof(PlayerManager.LastLoco)));

            private static MethodInfo Require(MethodInfo method) =>
                method ?? throw new MissingMethodException("a CarsSaveManager or PlayerManager member the live conversion needs");
        }

        // AI Engineer (optional): its engineers' locos, read by name.
        private static readonly PropertyInfo AiSessions = Type.GetType("AIEngineer.Host, AIEngineer", false)?.GetProperty("Sessions", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);

        /// <summary>
        /// Whether the live conversion works in this game (its bindings found, and an engine it lost could be kept);
        /// otherwise the conversion comes at the next load.
        /// </summary>
        internal static bool Works => !broken && HeldEngines.CanKeep;

        /// <summary>Looks at the loaded stock steam engines once a second and rebuilds one that is due and safe.</summary>
        internal static void Tick()
        {
            if (broken || Main.Session == null || Time.unscaledTime < nextLook || !AStartGameData.carsAndJobsLoadingFinished || PlayerManager.PlayerTransform == null)
                return;
            nextLook = Time.unscaledTime + LookInterval;
            HeldEngines.Forget();
            // In another game's world its engines are the host's: none is due here, nor told of (#204).
            if (Net.InHostsWorld)
                return;
            var spawner = CarSpawner.Instance;
            if (spawner == null || spawner.AllLocos == null || spawner.PoolSetupInProgress)
                return;
            foreach (var gone in Told.Keys.Concat(Last.Keys).Where(c => c == null).ToList())
            {
                Told.Remove(gone);
                Last.Remove(gone);
            }
            foreach (var car in spawner.AllLocos.ToList())
            {
                if (car == null || car.carLivery == null || StockOilConversion.Flag(car.carLivery.id) == UpgradeMask.None)
                    continue;
                // Converted to oil or back since it was built, or now fitted with a part it was built without.
                var converting = StockOilConversion.Pending(car);
                var refit = converting ? null : MissingParts(car);
                var id = car.ID;
                var key = Fittings.CarGuidOf(car) ?? id;
                if (!converting && (refit == null || Refitted.Contains(key)))
                    continue;
                var toOil = converting ? StockOilConversion.ConvertedNow(car) : StockOilConversion.IsOil(car);
                var comesOut = converting ? (toOil ? "burning oil" : "burning coal again") : $"with its {refit} fitted";
                var verdict = Judge(car, out var why);
                var changed = !Last.TryGetValue(car, out var last) || last.Verdict != verdict || last.Why != why;
                Last[car] = (verdict, why);
                if (changed)
                    Main.Mod.Logger.Log($"{car.ID}: due {(converting ? (toOil ? "to burn oil" : "back to coal") : $"its {refit}")}: {(verdict == LiveConversionVerdict.Now ? "rebuilding it where it stands" : $"{verdict} ({why})")}");
                if (verdict != LiveConversionVerdict.Now)
                {
                    Tell(car, comesOut, verdict, why);
                    continue;
                }
                var noticed = Noticed(car);
                TrainCar rebuilt = null;
                var inGarage = false;
                try
                {
                    rebuilt = Rebuild(car, toOil, out inGarage);
                }
                catch (TypeInitializationException e)
                {
                    broken = true;
                    Main.Mod.Logger.LogException("The live conversion can't find the game's members it needs; conversions come at the next load", e);
                    return;
                }
                catch (Exception e)
                {
                    Main.Mod.Logger.LogException($"{id}: rebuilding it in place failed; it comes out of the shops when the game next loads", e);
                }
                if (rebuilt == null)
                {
                    Failed.Add(key);
                    if (noticed)
                        FireController.Announce(inGarage
                            ? $"{id} couldn't come out of the shops here: it goes back to its garage."
                            : $"{id} couldn't come out of the shops here: save the game, and it comes out {comesOut} when you load it.");
                    return;
                }
                if (!converting)
                {
                    Refitted.Add(key);
                    var still = MissingParts(rebuilt);
                    if (still != null)
                        Main.Mod.Logger.Warning($"{id}: rebuilt, but still built without its {still}; it isn't rebuilt for it again this session");
                }
                Told[rebuilt] = (LiveConversionVerdict.Now, null, Time.unscaledTime);
                Last[rebuilt] = (LiveConversionVerdict.Now, null);
                if (noticed)
                    FireController.Announce(LiveConversion.Notice(id, comesOut, LiveConversionVerdict.Now, null));
                // One engine a look: the next waits a second.
                return;
            }
        }

        /// <summary>
        /// The S282 retrofits <paramref name="car"/> is fitted with now but was built without, as "stoker and
        /// booster"; null when none. Each is built in only while the session builds it (<see cref="Main.FollowS282Retrofits"/>).
        /// </summary>
        internal static string MissingParts(TrainCar car)
        {
            var session = Main.Session;
            var order = car != null ? car.SimController?.connectionsDefinition?.executionOrder : null;
            if (session == null || order == null || car.carLivery == null || car.carLivery.id != StockOilConversion.Livery)
                return null;
            bool Built(string id) => order.Any(d => d != null && d.ID == id);
            var missing = new List<string>();
            // A coal engine's: an oil burner has no stoker.
            if (session.RetrofitS282Stoker && Main.ReplacementEnabled && !StockOilConversion.IsOil(car) && Fittings.HasStoker(car)
                && !Built(StokerJetControls.StokerId))
                missing.Add("stoker");
            if (session.S282FeedPump && Main.RealisticInjectorsEnabled && Fittings.HasFeedPump(car) && !Built(FeedwaterFit.Valve.Id))
                missing.Add("feed pump");
            if (session.S282Booster && Fittings.HasBooster(car) && !Built(BoosterFit.BoosterId))
                missing.Add("booster");
            return missing.Count > 0 ? string.Join(" and ", missing) : null;
        }

        /// <summary>The kiosk's standing for <paramref name="car"/> while it is due: when it comes out, and why it waits.</summary>
        internal static string KioskLine(TrainCar car, bool toOil)
        {
            var fuel = toOil ? "oil" : "coal again";
            string why = null;
            var verdict = broken ? LiveConversionVerdict.NextLoad : Judge(car, out why);
            switch (verdict)
            {
                case LiveConversionVerdict.Now:
                    return $"{car.ID} is going into the shops now, and comes out burning {fuel}.";
                case LiveConversionVerdict.WhenSafe:
                    return $"{car.ID} is in the shops as soon as it stands with nobody aboard ({why}), and comes out burning {fuel}.";
                default:
                    return $"{car.ID} is in the shops, and comes out burning {fuel} when the game next loads{(why != null ? $" ({why})" : "")}: save, then load it.";
            }
        }

        /// <summary>Whether <paramref name="car"/> can be rebuilt now, and why not.</summary>
        internal static LiveConversionVerdict Judge(TrainCar car, out string why)
        {
            if (Failed.Contains(Fittings.CarGuidOf(car) ?? car.ID ?? ""))
            {
                why = "it couldn't be rebuilt where it stands";
                return LiveConversionVerdict.NextLoad;
            }
            // Never deleted without somewhere to keep it (#434).
            if (!HeldEngines.CanKeep)
            {
                why = "it couldn't be put into the save if rebuilding it failed";
                return LiveConversionVerdict.NextLoad;
            }
            var facts = new LiveConversionFacts
            {
                MultiplayerSession = Net.InSession || Net.IsGuest,
                HostsWorld = Net.InHostsWorld,
                NoIdentity = string.IsNullOrEmpty(Fittings.CarGuidOf(car)) || string.IsNullOrEmpty(car.ID),
                GadgetsFitted = HasGadgets(car),
                InRestoration = LocoRestorationController.GetForTrainCar(car) != null,
                Speed = car.GetForwardSpeed(),
                Derailed = car.derailed || car.FrontBogie == null || car.RearBogie == null || car.FrontBogie.HasDerailed || car.RearBogie.HasDerailed,
                PlayerAboard = PlayerManager.Car == car,
                AiEngineer = DrivenByAi(car),
                HeldFromDeletion = car.preventDelete,
                TrackUnknown = !OnKnownTrack(car),
            };
            return LiveConversion.Decide(facts, out why);
        }

        private static bool HasGadgets(TrainCar car)
        {
            var customization = car.GetComponent<TrainCarCustomization>();
            return customization != null && customization.Customizers != null && customization.Customizers.OfType<GadgetBase>().Any();
        }

        private static bool OnKnownTrack(TrainCar car)
        {
            var tracks = SingletonBehaviour<RailTrackRegistryBase>.Instance?.OrderedRailtracks;
            return tracks != null && car.FrontBogie != null && car.RearBogie != null
                   && Array.IndexOf(tracks, car.FrontBogie.track) >= 0 && Array.IndexOf(tracks, car.RearBogie.track) >= 0;
        }

        // An AI engineer's loco is this engine, or in its train.
        private static bool DrivenByAi(TrainCar car)
        {
            if (AiSessions == null)
                return false;
            try
            {
                if (!(AiSessions.GetValue(null) is System.Collections.IEnumerable sessions))
                    return false;
                foreach (var session in sessions)
                {
                    var loco = session?.GetType().GetProperty("Loco")?.GetValue(session) as TrainCar;
                    if (loco != null && (loco == car || (car.trainset != null && loco.trainset == car.trainset)))
                        return true;
                }
            }
            catch (Exception e)
            {
                Main.Mod.Logger.Warning($"AI Engineer's engineers couldn't be read ({e.GetBaseException().Message}); taken as driving the S282");
                return true;
            }
            return false;
        }

        // Told for a new verdict, or a new reason a minute on (LiveConversion.Retell); engines far off and not the player's go untold.
        private static void Tell(TrainCar car, string comesOut, LiveConversionVerdict verdict, string why)
        {
            var now = Time.unscaledTime;
            var told = Told.TryGetValue(car, out var last);
            if (!LiveConversion.Retell(told, last.Verdict, last.Why, last.At, verdict, why, now))
                return;
            Told[car] = (verdict, why, now);
            if (Noticed(car))
                FireController.Announce(LiveConversion.Notice(car.ID, comesOut, verdict, why));
        }

        private static bool Noticed(TrainCar car)
        {
            if (car.uniqueCar || car == PlayerManager.LastLoco)
                return true;
            var player = PlayerManager.PlayerTransform;
            return player != null && (player.position - car.transform.position).sqrMagnitude < NoticeRange * NoticeRange;
        }

        // The coupler on the other side of one of the engine's, as it stood.
        private struct Link
        {
            public Coupler Other;
            public ChainCouplerInteraction.State State;
            public bool Hose;
            public bool Cock;
        }

        private static Link Snapshot(Coupler mine)
        {
            var other = mine != null ? mine.coupledTo : null;
            return other == null
                ? default
                : new Link { Other = other, State = other.state, Hose = other.hoseAndCock.IsHoseConnected, Cock = other.IsCockOpen };
        }

        // A loose item in the engine's cab, where it lay in the cab.
        private struct Loose
        {
            public ItemReparentingBase Item;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        /// <summary>
        /// Rebuilds <paramref name="car"/> as it now must be built, from its own
        /// save data, where it stands. Returns the rebuilt engine, or null if it
        /// could not be spawned again (logged): a car the player owns is then left
        /// for its garage to bring back, as the game does a deleted one
        /// (<paramref name="inGarage"/>), and any other goes into the next save
        /// (<see cref="HeldEngines"/>).
        /// </summary>
        private static TrainCar Rebuild(TrainCar car, bool toOil, out bool inGarage)
        {
            inGarage = false;
            // Never another game's engine, whatever asks (#204): it is deleted and spawned again only where its
            // world is this game's own.
            if (Net.InSession || Net.InHostsWorld)
                throw new InvalidOperationException("it is in a multiplayer session's world: only its own game rebuilds it");
            var spawner = CarSpawner.Instance;
            var tracks = SingletonBehaviour<RailTrackRegistryBase>.Instance.OrderedRailtracks;
            // Bound before anything changes, so a missing member stops it here.
            var deleted = Game.DeletedUnique(spawner);
            var instantiate = Game.Instantiate;

            var id = car.ID;
            var guid = car.CarGUID;
            var livery = car.carLivery;
            var unique = car.uniqueCar;
            var data = CarsSaveManager.GetCarSaveData(car, tracks);
            if (data.GetInt("bog1TrackChildInd") is int b1 && b1 < 0 || data.GetInt("bog2TrackChildInd") is int b2 && b2 < 0)
                throw new InvalidOperationException("its bogies' tracks aren't known to the game's save");
            // Back to coal from oil: the oil fire goes out with it. A coal engine rebuilt for a part keeps its fire.
            if (!toOil && StockOilConversion.IsOil(car))
                PutFireOut(car, data);

            var front = Snapshot(car.frontCoupler);
            var rear = Snapshot(car.rearCoupler);
            var items = TakeItems(car);
            var garage = GarageCarSpawner.Spawners.TryGetValue(livery, out var g) && g != null && g.GetCar(livery) == car ? g : null;
            var wasLastLoco = PlayerManager.LastLoco == car;
            var locoDebts = SingletonBehaviour<LocoDebtController>.Instance;
            var oldDebt = locoDebts != null ? locoDebts.trackedLocosDebts.FirstOrDefault(d => d.car == car) : null;
            DateTime? activation = oldDebt != null && oldDebt.IsActivationTimeSet ? oldDebt.ActivationTime : (DateTime?)null;
            var stagedBefore = locoDebts != null ? locoDebts.destroyedLocosDebts.Count : 0;
            var hadDeleted = deleted.TryGetValue(livery, out var deletedBefore);
            if (!HeldEngines.CanKeep)
                throw new InvalidOperationException("it couldn't be put into the save if it didn't spawn again");
            var asItStood = HeldEngines.Describe(car, data, activation);

            // Deleted for good, never into the pool: a pooled S282 keeps the sim it was built with.
            var pooling = Game.Pooling(spawner);
            Game.Pooling(spawner) = false;
            try
            {
                spawner.DeleteCar(car);
            }
            catch (Exception e) when (!spawner.AllCars.Contains(car))
            {
                // Another mod's handler threw with the engine already off the game's lists, and so out of the save:
                // the deletion is finished here and the engine still spawned again.
                Main.Mod.Logger.LogException($"{id}: a handler failed as the old engine was deleted", e);
                Destroy(car, id);
            }
            finally
            {
                Game.Pooling(spawner) = pooling;
            }
            // Destroyed at the frame's end: out of the physics now, so the new engine couples to its neighbours, not to it.
            if (car.interior != null)
                car.interior.gameObject.SetActive(false);
            car.gameObject.SetActive(false);
            // Now, not at the frame's end after the new engine is up: its debt staged, its garage and restoration let
            // go of it, so each can be given the new engine below.
            LetGo(car, id);
            // From here to the new engine nothing may stop short: the old one is gone.
            Guarded(id, "clearing the deleter's list", () => SingletonBehaviour<UnusedTrainCarDeleter>.Instance?.ClearInvalidCarReferencesAfterManualDelete());

            // A company engine's debt was staged as a deleted engine's: it lives on in the new one.
            void CarryFees()
            {
                for (var i = locoDebts.destroyedLocosDebts.Count - 1; i >= stagedBefore; i--)
                    if (locoDebts.destroyedLocosDebts[i].ID == id)
                        locoDebts.PayStagedLocoDebt(locoDebts.destroyedLocosDebts[i]);
            }
            if (locoDebts != null)
                Guarded(id, "carrying its fees over", CarryFees);
            // An owned engine was kept as the garage's deleted car, its ID reserved: it is spawned again as itself.
            if (unique)
            {
                if (hadDeleted)
                    deleted[livery] = deletedBefore;
                else
                    deleted.Remove(livery);
                Guarded(id, "freeing its number", () => SingletonBehaviour<IdGenerator>.Instance.UnReserveCarId(id));
            }

            TrainCar fresh = null;
            Exception failure = null;
            try
            {
                Physics.SyncTransforms();
                fresh = instantiate(data, tracks);
            }
            catch (Exception e)
            {
                failure = e;
            }
            if (fresh == null)
            {
                // The game restores an engine's state after it has spawned it: one whose spawning threw (another
                // mod's handler) may stand there blank. It goes, and the engine is kept as it was saved.
                Guarded(id, "clearing away the half-built engine", () => ClearHalfBuilt(spawner, car, guid));
                // The half-built one staged the same damage again; it is in the kept engine's data.
                if (locoDebts != null)
                    Guarded(id, "carrying its fees over", CarryFees);
                if (unique && hadDeleted)
                    deleted[livery] = deletedBefore;
                if (unique && !hadDeleted)
                {
                    deleted[livery] = data;
                    Guarded(id, "keeping its number", () => SingletonBehaviour<IdGenerator>.Instance.ReserveCarId(id));
                    inGarage = true;
                }
                else
                {
                    Guarded(id, "keeping it for the save", () => HeldEngines.Keep(asItStood));
                }
                Main.Mod.Logger.Error($"{id} ({guid}): deleted but not spawned again; {(inGarage ? "its garage brings it back as a deleted car" : "it is kept for the next save, and comes back when that is loaded")}"
                                      + (failure != null ? $": {failure}" : ""));
                return null;
            }

            // The engine is back: whatever fails now, it must not be taken for lost.
            Guarded(id, "restoring its couplings", () => Game.RestoreConnections(data));
            Guarded(id, "coupling its front", () => Restore(front, fresh.frontCoupler));
            Guarded(id, "coupling its rear", () => Restore(rear, fresh.rearCoupler));
            SingletonBehaviour<CoroutineManager>.Instance?.Run(IgnoreStress());

            if (activation.HasValue && locoDebts != null)
                Guarded(id, "dating its fees", () => locoDebts.trackedLocosDebts.FirstOrDefault(d => d.car == fresh)?.LoadActivationTime(activation.Value));
            if (garage != null)
                Guarded(id, "giving it to its garage", () => garage.OverrideSpawnedCarReference(fresh));
            if (wasLastLoco)
                Guarded(id, "noting it as the last engine driven", () => Game.SetLastLoco.Invoke(null, new object[] { fresh }));
            Guarded(id, "putting back its loose items", () => PutItems(items, fresh));

            var built = StockOilConversion.IsOil(fresh);
            Main.Mod.Logger.Log($"{id} ({guid}): rebuilt where it stood, {(built ? "an oil burner" : "a coal engine")}" +
                                $"; coupled front {Describe(fresh.frontCoupler)}, rear {Describe(fresh.rearCoupler)}; {items.Count} loose item(s) moved" +
                                $"{(garage != null ? "; its garage keeps it" : "")}{(unique ? "; owned" : "")}");
            if (built != toOil)
            {
                // Never round again: it waits for the next load.
                Failed.Add(guid ?? id);
                Main.Mod.Logger.Warning($"{id}: rebuilt, but built as {(built ? "oil" : "coal")} against the conversion's {(toOil ? "oil" : "coal")}; it waits for the next load");
            }
            return fresh;
        }

        private static void Guarded(string id, string what, Action step)
        {
            try
            {
                step();
            }
            catch (Exception e)
            {
                Main.Mod.Logger.LogException($"{id}: {what} failed as it was rebuilt; the rest goes on", e);
            }
        }

        // What the game's own deletion does last (CarSpawner.ActuallyDeletingTrainCar), without its pool.
        private static void Destroy(TrainCar car, string id)
        {
            Guarded(id, "letting go of the old engine", car.PrepareForDestroy);
            if (car.interior != null)
                UnityEngine.Object.Destroy(car.interior.gameObject);
            UnityEngine.Object.Destroy(car.gameObject);
        }

        // What the game and other mods do as a car is destroyed (OnDestroyCar), done at once, as for a pooled car.
        private static void LetGo(TrainCar car, string id)
        {
            var destroyed = Game.DestroyedEvent(car);
            Game.DestroyedEvent(car) = null;
            foreach (var handler in destroyed?.GetInvocationList() ?? new Delegate[0])
            {
                try
                {
                    ((Action<TrainCar>)handler).Invoke(car);
                }
                catch (Exception e)
                {
                    Main.Mod.Logger.LogException($"{id}: {handler.Method.DeclaringType?.Name}.{handler.Method.Name} failed as the old engine went", e);
                }
            }
        }

        // Every engine under the lost one's GUID but the lost one itself, which goes at the frame's end: the game's
        // own list too, which has one a handler switched off, as the search of the scene does not.
        private static void ClearHalfBuilt(CarSpawner spawner, TrainCar old, string guid)
        {
            foreach (var half in spawner.AllCars.Concat(UnityEngine.Object.FindObjectsOfType<TrainCar>()).Distinct().ToList())
            {
                if (half == null || half == old || half.logicCar == null || half.CarGUID != guid)
                    continue;
                var id = half.ID;
                if (spawner.AllCars.Contains(half))
                {
                    var pooling = Game.Pooling(spawner);
                    Game.Pooling(spawner) = false;
                    // The game reserves an owned car's number as it deletes it, before any handler: whoever keeps the engine does that.
                    var reserved = half.uniqueCar;
                    try
                    {
                        spawner.DeleteCar(half);
                        LetGo(half, id);
                        continue;
                    }
                    catch (Exception e)
                    {
                        Main.Mod.Logger.LogException($"{id}: a handler failed as the half-built engine was deleted", e);
                    }
                    finally
                    {
                        Game.Pooling(spawner) = pooling;
                        if (reserved)
                            Guarded(id, "freeing its number", () => SingletonBehaviour<IdGenerator>.Instance.UnReserveCarId(id));
                    }
                    // Whatever stopped the game's own deletion: left on its lists, the blank engine would be saved in the kept one's place.
                    spawner.AllCars.Remove(half);
                    spawner.AllLocos.Remove(half);
                }
                Destroy(half, id);
                LetGo(half, id);
            }
        }

        private static string Describe(Coupler coupler) =>
            coupler == null || !coupler.IsCoupled() ? "none"
            : $"{coupler.coupledTo.train.ID} (hose {(coupler.hoseAndCock.IsHoseConnected ? "on" : "off")}, cocks {(coupler.IsCockOpen ? "open" : "shut")}/{(coupler.coupledTo.IsCockOpen ? "open" : "shut")})";

        // The neighbour's side of a coupling as it was: its chain, hose and cock.
        private static void Restore(Link link, Coupler mine)
        {
            var other = link.Other;
            if (other == null || mine == null)
                return;
            if (!mine.IsCoupled() || mine.coupledTo != other)
                other.InitFromSave(link.State);
            if (mine.coupledTo != other)
            {
                Main.Mod.Logger.Warning($"{mine.train.ID}: couldn't couple back to {other.train.ID}");
                return;
            }
            if (link.Hose && !other.hoseAndCock.IsHoseConnected)
                other.ConnectAirHose(mine, playAudio: false);
            other.IsCockOpen = link.Cock;
        }

        private static System.Collections.IEnumerator IgnoreStress()
        {
            if (TrainStress.globalIgnoreStressCalculation)
                yield break;
            TrainStress.globalIgnoreStressCalculation = true;
            try
            {
                yield return new WaitForSecondsRealtime(StressSettle);
            }
            finally
            {
                TrainStress.globalIgnoreStressCalculation = false;
            }
        }

        // An oil fire's save makes no coal fire: the engine comes back to coal with its fire out.
        private static void PutFireOut(TrainCar car, JObject data)
        {
            var firebox = car.SimController?.connectionsDefinition?.executionOrder?.OfType<FireboxDefinition>().FirstOrDefault()?.ID ?? "firebox";
            PutFireOut(firebox, data);
        }

        internal static void PutFireOut(string firebox, JObject data)
        {
            // DV's GetJObject deserializes a copy. Edit the tree the spawner will actually read.
            var sim = (data["simCarState"] as JObject)?["sim"] as JObject;
            if (sim?[firebox] is JObject oil)
                sim.SetJObject(firebox, RealisticOilFirebox.ReturnToCoal(oil));
        }

        // The cab's loose items, out into the world while the engine is rebuilt (the sand scoop, made for each cab, stays).
        private static List<Loose> TakeItems(TrainCar car)
        {
            var taken = new List<Loose>();
            var interior = car.interior;
            if (interior == null)
                return taken;
            foreach (var item in interior.GetComponentsInChildren<ItemReparentingBase>(true))
            {
                if (item == null || item.CurrentParent != interior || item.GetComponent<SandScoopUse>() != null)
                    continue;
                var itemBase = item.GetComponent<ItemBase>();
                if (itemBase != null && itemBase.IsGrabbed())
                    continue;
                taken.Add(new Loose
                {
                    Item = item,
                    Position = interior.InverseTransformPoint(item.transform.position),
                    Rotation = Quaternion.Inverse(interior.rotation) * item.transform.rotation,
                });
                item.ParentItemExternal(WorldMover.OriginShiftParent, null);
            }
            return taken;
        }

        private static void PutItems(List<Loose> items, TrainCar car)
        {
            foreach (var loose in items)
            {
                if (loose.Item == null)
                    continue;
                loose.Item.transform.SetPositionAndRotation(car.interior.TransformPoint(loose.Position), car.interior.rotation * loose.Rotation);
                loose.Item.ParentItemExternal(car.interior, car.rb);
            }
        }
    }
}
