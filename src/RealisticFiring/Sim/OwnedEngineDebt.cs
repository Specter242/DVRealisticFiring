using System;
using System.Collections.Generic;
using DV;
using DV.Booklets;
using DV.ServicePenalty;
using DV.ThingTypes;
using DV.ThingTypes.TransitionHelpers;
using DV.Utils;

namespace RealisticFiring.Sim
{
 internal sealed class OwnedEngineDebt : DisplayableDebt
    {
        /// <summary>The engine's fire's save key: the units owed, when any are.</summary>
        internal const string SaveKey = "rfOwnedEngineFee";

        /// <summary>For offline adapter checks: stands in for the career manager's list.</summary>
        internal static Action<OwnedEngineDebt> RegisterOverride;

        private static readonly Dictionary<string, OwnedEngineDebt> ByEngine = new Dictionary<string, OwnedEngineDebt>();

        private readonly string engine;
        private readonly TrainCarType carType;
        private CareerManagerDebtController kiosk;
        private bool registered;
        private float units;
        private CarDebtData data;

        private OwnedEngineDebt(string engine, TrainCarType carType)
        {
            this.engine = engine ?? "";
            this.carType = carType;
        }

        /// <summary>Units of the stock coal environmental damage owed.</summary>
        internal float Units => units;

        /// <summary>Whether it is on the career manager's list (or the offline stand-in's).</summary>
        internal bool Registered => registered;

        public override string ID => engine.Length > 0 ? engine + " environmental" : "Environmental";

        public override bool IsTaxable => true;

        public override DebtType GetDebtType() => DebtType.ExistingOther;

        public override float GetTotalPrice() => Data().GetTotalPriceOfDebt(IsTaxable);

        public override CarDebtData[] GetCarDebts() => new[] { Data() };

        public override void UpdateDebtState() => UpdateActivationTime();

        public override void Pay()
        {
            base.Pay();
            Settle();
        }

        /// <summary>Paid: nothing owed. (Offline checks call this; <see cref="Pay"/> also counts it toward the insurance.)</summary>
        internal void Settle()
        {
            Set(0f);
            ClearActivationTime();
        }

        /// <summary>
        /// What the printed fee sheet shows: the sheet of an ordinary
        /// engine's fee for the same damage, the environmental damage on its
        /// own page (<see cref="Patches.OwnedEngineFeeSheetPatch"/>). Printed
        /// as the game prints an "other" fee, the sheet said "Well done!" and
        /// "No environment damage" and named the damage "UNUSED - DON'T
        /// TRANSLATE" (job 3421). Null when the engine's type has no livery
        /// to head the sheet: printed as an "other" fee then.
        /// </summary>
        internal Debt_data SheetData()
        {
            if (carType == TrainCarType.NotSet || carType.ToV2() == null)
                return null;
            var damage = GetTotalPriceOfResources(ResourceTypes.DamageableResources);
            var clock = SingletonBehaviour<DateTimeWrapper>.Instance;
            var counts = clock != null && ActivationTime < clock.GetDateTimeOfMostRecentHour(CareerManagerDebtController.TOLERANCE_EXPIRATION_HOUR);
            // Headed by the engine's ID alone, as an ordinary engine's sheet: the longer name ran into the livery's under it.
            return new Debt_data(engine.Length > 0 ? engine : ID, DebtType.ExistingLoco, damage, damage, GetTotalPriceOfResources(ResourceTypes.ConsumableResources),
                GetTotalPriceOfResources(C.ENVIRONMENT_DAMAGE_TYPES_LOCO), GetTotalPrice(), IsTaxable, IsStaged, GetCarDebts(), counts);
        }

        /// <summary>
        /// The fee of the engine with <paramref name="engine"/>'s ID in this
        /// game, made when it has none. Null or empty: one of its own, kept
        /// by nothing (offline checks).
        /// </summary>
        internal static OwnedEngineDebt For(string engine, TrainCarType carType)
        {
            if (string.IsNullOrEmpty(engine))
                return new OwnedEngineDebt(null, carType);
            // One listed with a career manager since destroyed belongs to an earlier game.
            if (!ByEngine.TryGetValue(engine, out var debt) || (debt.registered && RegisterOverride == null && debt.kiosk == null))
            {
                debt = new OwnedEngineDebt(engine, carType);
                ByEngine[engine] = debt;
            }
            return debt;
        }

        /// <summary>The fee of the engine with <paramref name="engine"/>'s ID in this game, or null.</summary>
        internal static OwnedEngineDebt Find(string engine)
        {
            if (string.IsNullOrEmpty(engine) || !ByEngine.TryGetValue(engine, out var debt))
                return null;
            return debt.registered && RegisterOverride == null && debt.kiosk == null ? null : debt;
        }

        /// <summary>For offline adapter checks: forgets every engine's fee.</summary>
        internal static void ForgetAll() => ByEngine.Clear();

        /// <summary>Adds <paramref name="more"/> units owed. Returns false, adding nothing, for a bad amount.</summary>
        internal bool Add(double more)
        {
            if (!(more > 0.0) || double.IsInfinity(more))
                return false;
            var value = units + (float)more;
            if (float.IsInfinity(value) || !(value > units))
                return false;
            Set(value);
            return true;
        }

        /// <summary>Sets the units owed, from a save or an engine rebuilt with its save.</summary>
        internal void Restore(float saved) =>
            Set(saved > 0f && !float.IsInfinity(saved) ? saved : 0f);

        private void Set(float value)
        {
            units = value;
            data = null;
            if (units > 0f)
                Register();
        }

        private CarDebtData Data() =>
            data ?? (data = new CarDebtData(engine, carType,
                new[] { new DebtComponent(units, ResourceType.EnvironmentDamageCoal, 0f, -1f) }));

        private void Register()
        {
            if (RegisterOverride != null)
            {
                if (!registered)
                {
                    registered = true;
                    RegisterOverride(this);
                }
                return;
            }
            if (registered && kiosk != null)
                return;
            var current = SingletonBehaviour<CareerManagerDebtController>.Instance;
            if (current == null)
                return;
            kiosk = current;
            registered = true;
            current.RegisterDebt(this);
        }
    }
}
