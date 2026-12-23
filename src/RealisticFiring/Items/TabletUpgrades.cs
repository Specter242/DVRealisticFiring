using System;
using System.Collections.Generic;
using System.Linq;
using DV.InventorySystem;
using DV.Utils;
using RealisticFiring.Core;
using RealisticFiring.Upgrades;

namespace RealisticFiring.Items
{
 internal sealed class TabletUpgrades
    {
        internal readonly struct Row
        {
            internal readonly string Name, Value;
            internal readonly bool Fitted, Priced;

            internal Row(string name, string value, bool fitted, bool priced)
            {
                Name = name;
                Value = value;
                Fitted = fitted;
                Priced = priced;
            }
        }

        /// <summary>The engine shown, or the engines the one list is for.</summary>
        internal string Heading { get; private set; }

        /// <summary>The shown engine's GUID, or null for the one list.</summary>
        internal string Guid { get; private set; }

        /// <summary>Why there is nothing to list, or null.</summary>
        internal string Empty { get; private set; }

        /// <summary>Where upgrades are bought, and with what.</summary>
        internal string Note { get; private set; }

        /// <summary>The player's engines that can be turned to.</summary>
        internal IReadOnlyList<string> Guids { get; private set; } = new string[0];

        internal List<Row> Rows { get; } = new List<Row>();

        /// <summary>Reads the list for the engine last turned to (<paramref name="chosen"/>), else the one aboard, else the first by car ID.</summary>
        internal static TabletUpgrades Read(TrainCar aboard, string chosen)
        {
            var page = new TabletUpgrades { Note = Where() };
            if (!UpgradesScreen.PerLocoNow)
            {
                page.Heading = Net.IsGuest ? "The host's engines" : "Every S282 and S060";
                page.Fill(UpgradesScreen.All.Where(u => u.ShownFor(null)), null);
                return page;
            }
            var engines = OwnedEngines.Cars().Where(c => Fittings.CarGuidOf(c) != null)
                .OrderBy(c => c.logicCar.ID, StringComparer.Ordinal).ToList();
            page.Guids = engines.Select(Fittings.CarGuidOf).ToList();
            page.Guid = Shown(page.Guids, chosen, aboard != null ? Fittings.CarGuidOf(aboard) : null);
            if (page.Guid == null)
            {
                page.Empty = Net.IsGuest ? "The host owns no S282 or S060" : "You own no S282 or S060";
                return page;
            }
            var place = page.Guids.ToList().IndexOf(page.Guid);
            var car = engines[place];
            page.Fill(UpgradesScreen.RowsFor(car.carLivery.id, car), car);
            page.Heading = $"{(Sim.LocomotiveProfiles.For(car)?.ShortName ?? "S282")} {car.logicCar.ID} · {UpgradesScreen.Has(new OwnedLocomotive(page.Guid, car.logicCar.ID, car.carLivery.id), car)}"
                + (engines.Count > 1 ? $" · {place + 1} of {engines.Count}" : "");
            return page;
        }

        /// <summary>The engine to show of <paramref name="guids"/>: the one chosen while it is owned, else the one aboard, else the first; null for none.</summary>
        internal static string Shown(IReadOnlyList<string> guids, string chosen, string aboard) =>
            guids.Count == 0 ? null
            : chosen != null && guids.Contains(chosen) ? chosen
            : aboard != null && guids.Contains(aboard) ? aboard : guids[0];

        /// <summary>The engine <paramref name="step"/> from <paramref name="shown"/>, around the ends.</summary>
        internal static string Turned(IReadOnlyList<string> guids, string shown, int step)
        {
            if (guids.Count == 0)
                return null;
            var at = guids.ToList().IndexOf(shown);
            return at < 0 ? guids[0] : guids[((at + step) % guids.Count + guids.Count) % guids.Count];
        }

        private void Fill(IEnumerable<UpgradesScreen.Upgrade> upgrades, TrainCar car)
        {
            foreach (var u in upgrades)
            {
                var value = u.ValueFor(car);
                // Not to be bought yet (the jets before the arch): the price with it, to save up for.
                if (value == "later" && !u.IsBoughtFor(car))
                    value = u.PriceText + ", later";
                Rows.Add(new Row(u.Name, value, value == "fitted", u.CanBuyFor(car)));
            }
        }

        private static string Where()
        {
            if (Net.IsGuest)
                return "The host buys upgrades, at a career manager.";
            if (!Fittings.InCareer)
                return "Sandbox: nothing to buy. The mod's settings say what is fitted.";
            var inventory = SingletonBehaviour<Inventory>.Instance;
            return "Buy upgrades at a career manager." + (inventory != null ? $" You have ${inventory.PlayerMoney:N0}." : "");
        }
    }
}
