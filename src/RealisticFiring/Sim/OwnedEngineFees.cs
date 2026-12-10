using System;
using DV;
using DV.JObjectExtstensions;
using DV.ThingTypes;
using DV.ThingTypes.TransitionHelpers;
using DV.Utils;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Upgrades;

namespace RealisticFiring.Sim
{
 internal sealed class OwnedEngineFees
    {
        /// <summary>For offline adapter checks: the route for a car in place of the live one.</summary>
        internal static Func<TrainCar, PenaltyRoute> RouteOverride;

        /// <summary>For offline adapter checks: the full price of a unit of the stock coal environmental damage.</summary>
        internal static float? UnitPriceOverride;

        /// <summary>For offline adapter checks: each notice in place of the screen.</summary>
        internal static Action<string> NoticeOverride;

        private readonly TrainCar car;

        /// <summary>The engine whose fees these are; null in the offline checks.</summary>
        internal TrainCar Car => car;
        private readonly PenaltyBill bill = new PenaltyBill();
        private OwnedEngineDebt debt;
        private double clock;

        public OwnedEngineFees(TrainCar car) => this.car = car;

        /// <summary>Gathering for a notice: for checks and the log.</summary>
        internal PenaltyBill Bill => bill;

        /// <summary>The engine's fee at the career manager.</summary>
        internal OwnedEngineDebt Debt
        {
            get
            {
                if (debt != null)
                    return debt;
                var engine = Engine;
                var found = OwnedEngineDebt.For(engine, car != null ? car.carType : TrainCarType.NotSet);
                // Kept only once the engine has its ID, so a rebuilt engine finds the same fee.
                if (engine != null || car == null)
                    debt = found;
                return found;
            }
        }

        private string Engine => car != null && car.logicCar != null ? car.ID : null;

        /// <summary>Where this engine's penalty fees go now.</summary>
        public PenaltyRoute Route
        {
            get
            {
                if (RouteOverride != null)
                    return RouteOverride(car);
                if (Net.Follows(car) || Net.IsGuest && Net.FeeSender == null)
                    return PenaltyRoute.None;
                return CareerRoute();
            }
        }

        // Only an owned engine asks whether this is a career.
        private PenaltyRoute CareerRoute()
        {
            var owned = car != null && car.uniqueCar;
            return PenaltyRouting.For(client: false, career: owned && Fittings.InCareer, environmentIgnored: owned);
        }

        /// <summary>
        /// On the host: <paramref name="units"/> owed at its career manager,
        /// added by the guest that simulates the engine (DvMp,
        /// <see cref="Net.FeeSender"/>). Added only where this game routes
        /// the engine's fees there too. Returns whether it was added.
        /// </summary>
        internal bool AddFromOwner(double units)
        {
            if (Net.IsGuest || !(units > 0.0) || double.IsInfinity(units))
                return false;
            var route = RouteOverride != null ? RouteOverride(car) : CareerRoute();
            return route == PenaltyRoute.Kiosk && Debt.Add(units);
        }

        /// <summary>
        /// Adds <paramref name="units"/> of the stock coal environmental
        /// damage for <paramref name="fee"/>: on <paramref name="meter"/>, or
        /// to the engine's fee at the career manager. Returns false, adding
        /// nothing, when it cannot be billed (a guest, a bad amount, or no
        /// price).
        /// </summary>
        public bool AddUnits(PenaltyFee fee, double units, Port meter)
        {
            if (!(units > 0.0) || double.IsInfinity(units))
                return false;
            switch (Route)
            {
                case PenaltyRoute.StockMeter:
                    if (meter == null || float.IsNaN(meter.Value) || float.IsInfinity(meter.Value))
                        return false;
                    var value = meter.Value + (float)units;
                    if (float.IsInfinity(value) || !(value > meter.Value))
                        return false;
                    meter.Value = value;
                    return true;
                case PenaltyRoute.Kiosk:
                    // The game's prices are whole cents: taken as such, not as the float's nearest.
                    var price = Math.Round((double)UnitPrice(), 2);
                    if (!(price > 0.0) || double.IsInfinity(price))
                        return false;
                    if (Net.IsGuest ? !(Net.FeeSender != null && Net.FeeSender(car, units)) : !Debt.Add(units))
                        return false;
                    // The notice's amount only; the fee itself is the units.
                    bill.Accrue(fee, units * price, clock);
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>Advances the clock and tells the player of each fee added. Nothing to do, nothing done.</summary>
        public void Tick(float delta)
        {
            if (delta > 0f && !float.IsInfinity(delta))
                clock += delta;
            if (!bill.HasPending)
                return;
            while (bill.TryTakeDue(clock, out var fee, out var due))
            {
                var notice = PenaltyBill.Notice(fee, due, car != null && car.logicCar != null ? car.ID : null);
                if (NoticeOverride != null)
                    NoticeOverride(notice);
                else
                    FireController.Announce(notice);
            }
        }

        /// <summary>Saves the units owed at the career manager, when any are.</summary>
        internal void Save(JObject data)
        {
            var owed = debt ?? OwnedEngineDebt.Find(Engine);
            if (owed != null && owed.Units > 0f)
                data.SetFloat(OwnedEngineDebt.SaveKey, owed.Units);
        }

        /// <summary>
        /// Restores the units owed at the career manager: from the save, or
        /// none when it has none. A fee still gathering for a notice is let go.
        /// </summary>
        internal void Restore(JObject data)
        {
            bill.Clear();
            // Under DvMp the host keeps the fees through a session: a save a handoff carries
            // from a guest's game holds that game's copy, which the host's fees have passed.
            if (Net.HostKeepsFees)
                return;
            var saved = data?.GetFloat(OwnedEngineDebt.SaveKey);
            if (saved.HasValue && saved.Value > 0f)
                Debt.Restore(saved.Value);
            else
                (debt ?? OwnedEngineDebt.Find(Engine))?.Restore(0f);
        }

        // An ordinary engine's price for a unit of coal environmental damage: the game's own, its difficulty's
        // modifier in, doubled where the resource is taxed, as the career manager bills a loco's existing debt.
        private float UnitPrice()
        {
            if (UnitPriceOverride.HasValue)
                return UnitPriceOverride.Value;
            var type = ResourceType.EnvironmentDamageCoal.ToV2();
            if (type == null)
                return 0f;
            var livery = car != null && car.carType != TrainCarType.NotSet ? car.carType.ToV2() : null;
            var price = ResourceTypes.GetFullUnitPriceOfResource(ResourceType.EnvironmentDamageCoal, livery, null, Globals.G?.GameParams?.ResourcesParams);
            return type.isTaxable ? price * 2f : price;
        }
    }
}
