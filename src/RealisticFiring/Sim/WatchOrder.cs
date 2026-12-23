using System;
using System.Collections.Generic;
using DV;
using DV.ServicePenalty;
using DV.Utils;
using Newtonsoft.Json.Linq;

namespace RealisticFiring.Sim
{
    internal enum WatchDuty { Keep, Leave, Steam }

    /// <summary>One order, saved with the fire. Only paid orders run between clock skips.</summary>
    internal sealed class WatchOrder
    {
        internal const int Price = 2500;
        internal const int RaiseHours = 2;
        internal const int HoldHours = 4;
        internal const float Raise = RaiseHours * 3600f;
        internal const float Hold = HoldHours * 3600f;
        private const string Key = "rfWatch";

        private readonly TrainCar car;
        private static readonly List<WatchOrder> Working = new List<WatchOrder>();
        private DateTime last;
        private SteamUpDebt debt;
        internal WatchDuty Duty { get; private set; }
        internal float Remaining { get; private set; }
        internal bool Holding { get; private set; }
        internal bool Paid => Duty == WatchDuty.Steam;
        internal bool InCharge => Paid && !Net.InHostsWorld && !Net.Follows(car);

        /// <summary>Whether the crew have the shed's steam in the blower now.</summary>
        internal bool Drawing { get; set; }

        /// <summary>The crew's order on <paramref name="car"/>, while they have her in charge; else null. Asked every tick.</summary>
        internal static WatchOrder AtWork(TrainCar car) => Working.Count > 0 && For(car) is WatchOrder order && order.InCharge ? order : null;

        internal WatchOrder(TrainCar car) => this.car = car;

        /// <summary>
        /// How much of the <paramref name="left"/> seconds the crew work before their duty changes. Over a
        /// clock skip they hold steam to its end, however long: the player paid to find the engine hot.
        /// </summary>
        internal float Stretch(float left, bool skip) => Holding && skip ? left : Math.Min(Remaining, left);

        internal void Set(WatchDuty duty)
        {
            Working.Remove(this);
            // However the crew leave, the fireman takes fresh readings.
            if (Paid && duty != WatchDuty.Steam)
                (FireboxRegistry.TryGet(car, out var coal) ? coal.Fireman : RealisticOilFirebox.TryGet(car, out var oil) ? oil.Fireman : null)?.AfterWatch();
            Duty = duty;
            Holding = Drawing = false;
            Remaining = Paid ? Raise : 0f;
            if (Paid && car != null)
            {
                last = Now;
                Working.Add(this);
                // Her boiler's ticks stop here; their own first step is some seconds off.
                if (InCharge && BoilerWaterRig.TryGet(car, out var water))
                    water.Quiet();
            }
        }

        /// <summary>The game's clock, which a check outside the game replaces.</summary>
        internal static Func<DateTime> Clock = () => SingletonBehaviour<DateTimeWrapper>.Instance?.DateTime ?? default;

        private static DateTime Now => Clock();

        internal float IncludeBeforeSkip(float seconds)
        {
            var now = Now;
            // Take in the fraction of a batch since the last ordinary step.
            var elapsed = (now - last).TotalSeconds;
            last = now;
            return elapsed >= seconds && elapsed < seconds + Batch ? (float)elapsed : seconds;
        }

        private const float Batch = 15f;

        // A skip is accounted for in Advance, never again here. Using the
        // world's clock also respects pauses, frozen time and day length.
        internal static void Tick()
        {
            SteamUpDebt.Load();
            if (Working.Count == 0 || Net.InHostsWorld) return;
            var now = Now;
            for (var i = Working.Count - 1; i >= 0; i--)
            {
                var order = Working[i];
                var car = order.car;
                try
                {
                    if (car == null || !order.Paid || For(car) != order)
                    {
                        Working.RemoveAt(i);
                        continue;
                    }
                    // Another player drives her now: she comes back without the crew.
                    if (Net.Follows(car))
                    {
                        order.Set(WatchDuty.Keep);
                        continue;
                    }
                    if (!WorldStreamingInit.IsLoaded || order.last == default || now < order.last)
                    {
                        order.last = now;
                        continue;
                    }
                    if (Net.Aboard(car) || !StandingEngines.Stands(car))
                    {
                        order.Set(WatchDuty.Keep);
                        continue;
                    }
                    var elapsed = (float)(now - order.last).TotalSeconds;
                    if (elapsed < Math.Min(Batch, order.Remaining)) continue;
                    order.last = now;
                    if (BoilerWaterRig.TryGet(car, out var water))
                        StandingEngines.Work(water, elapsed, false, null);
                    else
                        order.Set(WatchDuty.Keep);
                }
                catch (Exception e)
                {
                    order.Set(WatchDuty.Keep);
                    Faults.Report("raising steam at the shed", car, e);
                }
            }
        }

        internal static WatchOrder For(TrainCar car) =>
            FireboxRegistry.TryGet(car, out var coal) ? coal.Order :
            RealisticOilFirebox.TryGet(car, out var oil) ? oil.Order : null;

        // Each stretch ends at the next change of duty. Holding, including
        // when restored from a save, cannot cross the billing boundary twice.
        internal void Worked(float seconds, bool ready, bool billable)
        {
            if (!Paid) return;
            Remaining -= seconds;
            if (Remaining > 0f) return;
            if (Holding || !ready)
            {
                Set(WatchDuty.Keep);
                return;
            }
            Holding = true;
            Remaining = Hold;
            if (billable)
                Debt.Add(Price);
        }

        internal SteamUpDebt Debt => debt ?? (debt = SteamUpDebt.For(car?.logicCar?.ID));

        internal void Save(JObject data)
        {
            if (Duty != WatchDuty.Keep)
                data[Key] = new JArray((int)Duty, Remaining, Holding);
        }

        private static bool Number(JToken token) => token?.Type == JTokenType.Integer || token?.Type == JTokenType.Float;

        internal void Restore(JObject data)
        {
            Set(WatchDuty.Keep);
            if (!(data?[Key] is JArray list) || list.Count != 3 || !Number(list[0]) || !Number(list[1]) || list[2].Type != JTokenType.Boolean)
                return;
            if ((double)list[0] == (int)WatchDuty.Leave && (double)list[1] == 0 && !(bool)list[2])
                Set(WatchDuty.Leave);
            // Not in another player's world: an engine handed to a guest to drive has left the crew.
            else if ((double)list[0] == (int)WatchDuty.Steam && !Net.InHostsWorld)
            {
                var holding = (bool)list[2];
                var left = (double)list[1];
                if (!(left >= float.Epsilon && left <= (holding ? Hold : Raise))) return;
                Set(WatchDuty.Steam);
                Remaining = (float)left;
                Holding = holding;
            }
        }
    }
}
