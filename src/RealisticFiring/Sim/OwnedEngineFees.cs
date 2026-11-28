using System;
using DV;
using DV.InventorySystem;
using DV.ThingTypes;
using DV.ThingTypes.TransitionHelpers;
using DV.Utils;
using LocoSim.Implementations;
using RealisticFiring.Core;
using RealisticFiring.Upgrades;

namespace RealisticFiring.Sim
{
 internal sealed class OwnedEngineFees
    {
        /// <summary>For offline adapter checks: the route for a car in place of the live one.</summary>
        internal static Func<TrainCar, PenaltyRoute> RouteOverride;

        /// <summary>For offline adapter checks: pays a fee in place of the wallet, returning what was paid.</summary>
        internal static Func<double, double> PayOverride;

        /// <summary>For offline adapter checks: the full price of a unit of the stock coal environmental damage.</summary>
        internal static float? UnitPriceOverride;

        private readonly TrainCar car;
        private readonly PenaltyBill bill = new PenaltyBill();
        private double clock;

        public OwnedEngineFees(TrainCar car) => this.car = car;

        /// <summary>Gathering, unpaid: for checks and the log.</summary>
        internal PenaltyBill Bill => bill;

        /// <summary>Where this engine's penalty fees go now.</summary>
        public PenaltyRoute Route
        {
            get
            {
                if (RouteOverride != null)
                    return RouteOverride(car);
                if (Net.IsClient)
                    return PenaltyRoute.None;
                // Only an owned engine asks whether this is a career.
                var owned = car != null && car.uniqueCar;
                return PenaltyRouting.For(client: false, career: owned && Fittings.InCareer, environmentIgnored: owned);
            }
        }

        /// <summary>
        /// Adds <paramref name="units"/> of the stock coal environmental
        /// damage for <paramref name="fee"/>: on <paramref name="meter"/>, or
        /// gathered for the wallet. Returns false, adding nothing, when it
        /// cannot be billed (a guest, a bad amount, or no price).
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
                case PenaltyRoute.Wallet:
                    // The game's prices are whole cents: taken as such, not as the float's nearest.
                    var price = Math.Round((double)UnitPrice(), 2);
                    return price > 0.0 && !double.IsInfinity(price) && bill.Accrue(fee, units * price, clock);
                default:
                    return false;
            }
        }

        /// <summary>Advances the clock and pays what is due. Nothing to do, nothing done.</summary>
        public void Tick(float delta)
        {
            if (delta > 0f && !float.IsInfinity(delta))
                clock += delta;
            if (!bill.HasPending)
                return;
            while (bill.TryTakeDue(clock, out var fee, out var due))
                Pay(fee, due);
        }

        private void Pay(PenaltyFee fee, double due)
        {
            double paid;
            if (PayOverride != null)
            {
                paid = PayOverride(due);
            }
            else
            {
                var wallet = SingletonBehaviour<Inventory>.Instance;
                paid = wallet != null ? PenaltyBill.Payable(due, wallet.PlayerMoney) : 0.0;
                if (paid > 0.0 && !wallet.RemoveMoney(paid))
                    paid = 0.0;
            }
            var notice = PenaltyBill.Notice(fee, paid, due, car != null ? car.ID : null);
            FireController.Announce(notice);
        }

        // An ordinary engine's price for a unit of coal environmental damage: the game's own, its difficulty's
        // modifier in, doubled where the resource is taxed, as the career manager bills a loco's existing debt.
        private static float UnitPrice()
        {
            if (UnitPriceOverride.HasValue)
                return UnitPriceOverride.Value;
            var type = ResourceType.EnvironmentDamageCoal.ToV2();
            if (type == null)
                return 0f;
            var price = ResourceTypes.GetFullUnitPriceOfResource(ResourceType.EnvironmentDamageCoal, null, null, Globals.G?.GameParams?.ResourcesParams);
            return type.isTaxable ? price * 2f : price;
        }
    }
}
