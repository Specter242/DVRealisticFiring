using System.Collections.Generic;
using System.Linq;
using LocoSim.Implementations;
using RealisticFiring.Core;
using UnityEngine;

namespace RealisticFiring.Sim
{
 internal static class StandingEngines
    {
        // Faster than this an engine isn't standing, m/s.
        private const float StandingSpeed = 0.5f;

        // A skip shorter than this, s, with the fire still in goes untold.
        private const float LeastTold = 600f;

        private static string pending;

        /// <summary>How fast an engine moves, m/s: Unity's, which a check outside the game replaces.</summary>
        internal static System.Func<TrainCar, float> SpeedOf = car => car.GetForwardSpeed();

        /// <summary>The notice waiting for the player to be up again; null with none.</summary>
        internal static string Pending => pending;

        /// <summary>Leaves every engine standing for <paramref name="seconds"/> of the game's clock.</summary>
        internal static void Advance(float seconds)
        {
            if (!(seconds > 0f) || float.IsInfinity(seconds) || Net.InHostsWorld)
                return;
            var told = new List<StandingReport>();
            foreach (var rig in BoilerWaterRig.All)
            {
                var car = rig.Car;
                try
                {
                    if (!Stands(car))
                        continue;
                    Work(rig, seconds, true, told);
                }
                catch (System.Exception e)
                {
                    Faults.Report("an engine standing over a time skip", car, e);
                }
            }
            if (told.Count > 0)
                pending = StandingReport.Line(told);
        }

        internal static string Refusal(BoilerWaterRig rig)
        {
            if (Net.InHostsWorld) return "The host gives the orders.";
            var car = rig?.Car;
            if (car == null || WatchOrder.For(car) == null || Exhaust(car) == null || !(rig.SafetyValve > 1f))
                return "This engine cannot take a watch.";
            if (Net.Follows(car)) return "Another player has this engine.";
            if (!Stands(car)) return "Stop the engine first.";
            if (Net.Aboard(car)) return PlayerManager.Car == car ? "Step off the engine first." : "Another player is aboard.";
            if (rig.Burst) return "Repair the burst boiler first.";
            if (rig.Plug?.Melted == true) return "Replace the melted plug first.";
            if (!OnTrack(car)) return "Leave the engine on a service track.";
            if (!rig.CanReachLift) return "Repair the boiler before raising steam.";
            RealisticOilFirebox.TryGet(car, out var oil);
            var stores = new WatchStores(rig, oil);
            if (oil != null && oil.Feed == null) return "This burner has no oil feed.";
            var capacity = oil != null ? oil.Model.Parameters.MaxCoalCapacity :
                FireboxRegistry.TryGet(car, out var coal) ? coal.Model.Parameters.MaxCoalCapacity : 0f;
            // Keep a reserve for the hold. A cold boiler needs several
            // more boxes of coal than one already in steam.
            var cold = Mathf.InverseLerp(180f, 25f, rig.WaterTemperature);
            return Shortage(rig.CanStandThroughSkip, capacity, stores.Water - rig.WatchFill, stores.Fuel, oil != null, cold);
        }

        internal static string Shortage(bool filled, float capacity, float water, float fuel, bool oil, float cold = 0f)
        {
            if (!filled) return "Fill the boiler first.";
            if (!(water >= 3f * capacity)) return "Too little water in the tank.";
            if (!(fuel >= (4f + (oil ? 3f : 5f) * cold) * capacity)) return oil ? "Too little oil in the tank." : "Too little coal on hand.";
            return null;
        }

        internal static bool OnTrack(TrainCar car)
        {
            var front = car.logicCar?.FrontBogieTrack?.ID?.FullID;
            var rear = car.logicCar?.RearBogieTrack?.ID?.FullID;
            return front != null && Shed.ShedStands.IsServiceTrack(front) || rear != null && Shed.ShedStands.IsServiceTrack(rear);
        }

        private static SteamExhaust Exhaust(TrainCar car) =>
            car.SimController?.SimulationFlow?.OrderedSimComps.OfType<SteamExhaust>().FirstOrDefault();

        internal static void Work(BoilerWaterRig rig, float seconds, bool skip, List<StandingReport> told)
        {
            var car = rig.Car;
            RealisticOilFirebox oil = null;
            if (!FireboxRegistry.TryGet(car, out var coal) && !RealisticOilFirebox.TryGet(car, out oil))
                return;
            var exhaust = Exhaust(car);
            var order = coal?.Order ?? oil.Order;
            // The time stood ends an engine's run however it was stood: boiler stepped or not, over a skip or in the crew's charge.
            var run = coal?.Run ?? oil.Run;
            var lit = coal?.Model.FireOn ?? (oil.Model.FireOn || oil.BetweenFirings);
            if (exhaust == null || !rig.CanStandThroughSkip)
            {
                if (order.Paid) order.Set(WatchDuty.Keep);
                run.StandThroughSkip(seconds, lit ? 0f : seconds);
                return;
            }
            var paid = order.Paid;
            if (paid && (Net.Aboard(car) || !OnTrack(car)))
                order.Set(WatchDuty.Keep);
            if (order.Paid && skip) seconds = order.IncludeBeforeSkip(seconds);
            var left = seconds;
            var burned = 0f;
            var steps = 0;
            var cold = 0f;
            var banked = false;
            var outOfCoal = false;
            var ready = order.Holding;
            var hot = false;
            var result = default(StandingResult);
            var stores = new WatchStores(rig, oil);
            while (left > 0f)
            {
                var crew = order.Paid;
                var span = crew ? order.Stretch(left, skip) : left;
                var live = coal != null ? coal.Model.FireOn :
                    (oil.Model.FireOn || oil.BetweenFirings) && (span >= LeastTold || rig.BoilerPressure < 5f);
                var watch = crew || order.Duty == WatchDuty.Keep && live
                    ? new EngineWatch
                    {
                        RaiseSteam = crew,
                        TakeCoal = stores.TakeCoal,
                        FeedWater = stores.Feed,
                        ShopPressure = crew ? Shed.ShedConnections.HousePressure : 0f,
                        Open = DraftOf(exhaust, 1f, crew ? 1f : 0.25f, crew),
                        Shut = DraftOf(exhaust, 0f, 0f, false),
                    } : null;
                var stepped = coal != null
                    ? coal.StandThroughSkip(span, rig, DraftOf(exhaust), out var stood, watch)
                    : oil.StandThroughSkip(span, rig, DraftOf(exhaust), out stood, watch);
                if (!stepped)
                {
                    if (crew) order.Set(WatchDuty.Keep);
                    if (!(coal?.Model.FireOn ?? oil.Model.FireOn)) cold += left;
                    break;
                }
                result = stood;
                if (crew)
                {
                    order.Drawing = watch.Drawing;
                    rig.Quiet();
                }
                burned += result.Burned;
                steps += result.Steps;
                cold = result.FireLasted > 0f ? span - result.FireLasted : cold + span;
                if (watch != null && (watch.Banked || crew || oil != null))
                {
                    banked |= watch.Banked;
                    outOfCoal |= watch.OutOfCoal;
                    FiremanRig.Control(exhaust.damperControl)?.ExternalValueUpdate(watch.Drawing ? 1f : 0f);
                    FiremanRig.Control(exhaust.blowerControl)?.ExternalValueUpdate(0f);
                }
                left -= span;
                if (crew)
                {
                    var up = rig.BoilerPressure >= rig.SafetyValve - 1.5f && result.Fire != StandingFire.LowWater
                        && (coal != null ? coal.Model.FireOn : stores.Fuel > 0f);
                    hot = up;
                    order.Worked(span, up, !order.Holding && span >= order.Remaining && Upgrades.Fittings.InCareer && PlantFee.HasBill(car));
                    ready |= order.Holding;
                }
            }
            run.StandThroughSkip(seconds, cold);
            if (!skip || steps == 0) return;
            if (banked || paid || seconds >= LeastTold)
                (coal?.Fireman ?? oil?.Fireman)?.AfterWatch();
            var gauge = Mathf.Max(0f, rig.BoilerPressure - 1f);
            Main.Mod?.Logger.Log($"{car.LogName()}: stood {seconds / 3600f:F1} h over a time skip: fire {result.Fire}, " +
                $"{burned:F1} kg burned, {gauge:F1} bar, water {rig.TrueLevel:F2}, {steps} steps");
            var melted = rig.Plug?.Melted == true;
            if (!(lit || paid || melted || burned > 0f) || seconds < LeastTold && !paid && result.Fire == StandingFire.In) return;
            var action = melted ? "fusible plug melted" : order.Holding || paid && ready && hot ? "steam up" : order.Paid ? "raising steam" : paid && !ready ? "steam not raised" :
                result.Fire == StandingFire.LowWater ? "fire out, water low" :
                oil != null && stores.Fuel <= 0f ? "oil out" :
                oil != null && burned > 0f && order.Duty != WatchDuty.Leave ? "spot-fired" :
                outOfCoal && result.Fire == StandingFire.BurnedOut ? "fire out, coal gone" :
                banked && result.Fire == StandingFire.In ? "fire banked" : null;
            // Oil by the tender's own gauge, as the firing report gives it: the fire's kg are the coal's.
            var fuel = oil == null ? $"{ShownUnits.Readout.Mass(burned, "F0")} of coal" : $"{ShownUnits.Readout.Volume(burned * (oil.Feed?.TenderPerFireboxKg ?? 1f), "F0")} of oil";
            var used = burned >= 0.5f ? $", {fuel} used" : "";
            told.Add(new StandingReport(car.LogName(), result.Fire, ShownUnits.Readout.Pressure(gauge) + used, action, melted));
        }

        /// <summary>Shows the last skip's notice once the player is up again: behind the sleep's black screen it would go unseen.</summary>
        internal static void Tell()
        {
            if (pending == null)
                return;
            // No player: that game has been left, and its notice with it.
            if (PlayerManager.PlayerTransform == null)
            {
                pending = null;
                return;
            }
            if (FastTravelController.IsFastTravelling)
                return;
            var bed = DV.Utils.SingletonBehaviour<DV.BedSleepingController>.Instance;
            if (bed != null && bed.IsSleeping)
                return;
            var text = pending;
            pending = null;
            FireController.Announce(text);
        }

        /// <summary>Whether this game leaves <paramref name="car"/> standing over a skip: simulated here, and not moving.</summary>
        internal static bool Stands(TrainCar car) =>
            car != null && !Net.InHostsWorld && !Net.Follows(car) && Mathf.Abs(SpeedOf(car)) < StandingSpeed;

        /// <summary>
        /// The draft of <paramref name="exhaust"/> at a boiler pressure with its
        /// damper and blower as they stand and nothing exhausting: as
        /// Patches.BlowerPatch works it out, or the game does where no blower is fitted.
        /// </summary>
        internal static System.Func<float, StandingDraft> DraftOf(SteamExhaust exhaust) =>
            DraftOf(exhaust, Mathf.Clamp01(exhaust.damperControl.Value), Mathf.Clamp01(exhaust.blowerControl.Value), false);

        internal static System.Func<float, StandingDraft> DraftOf(SteamExhaust exhaust, float damper, float valve, bool crew)
        {
            if (!BlowerFit.TryGet(exhaust, out var draft))
                return pressure =>
                {
                    var source = crew ? Shed.ShedConnections.HousePressure : pressure;
                    var steam = exhaust.maxBlowerFlow * Mathf.Min(Mathf.InverseLerp(1f, exhaust.pressureForMaxBlowerFlow, source), valve);
                    return new StandingDraft
                    {
                        Air = (exhaust.passiveExhaust + exhaust.entrainmentRatio * steam) * Mathf.Lerp(SteamDraft.ShutDamper, 1f, damper),
                        BoilerSteam = crew ? 0f : steam,
                    };
                };
            var line = crew ? 1f : Shed.ShedConnections.BlowerLine(exhaust);
            var house = line > 0f ? draft.BlowerSteam(Shed.ShedConnections.HousePressure, line) : 0f;
            return pressure =>
            {
                var cab = crew ? 0f : draft.BlowerSteam(pressure, valve);
                return new StandingDraft
                {
                    Air = draft.Air(0f, Mathf.Max(cab, house), damper),
                    BoilerSteam = house > cab ? 0f : cab,
                };
            };
        }
    }
}
