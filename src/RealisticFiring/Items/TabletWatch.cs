using System;
using System.Collections.Generic;
using System.Linq;
using RealisticFiring.Sim;
using RealisticFiring.Visuals;
using UnityEngine;
using static RealisticFiring.ShownUnits;

namespace RealisticFiring.Items
{
    // Both tablet hosts already put six buttons over the shared panel.
    // Keep the engine's identity, never its place in a changing list.
    internal sealed partial class FiringTabletPanel
    {
        private bool showFittings;
        private TrainCar selected;
        private List<TrainCar> engines;
        private string refusal;
        private bool WatchPage => onUpgradesPage && !showFittings;
        private static readonly string[] WatchNames = { "◀ PREV", "NEXT ▶", "UPGRADES", "KEEP THE FIRE IN", "LEAVE AS IS", "HAVE STEAM UP" };

        internal static Rect WatchArea(int action)
        {
            switch (action)
            {
                case 0: return new Rect(16, 46, 80, 36);
                case 1: return new Rect(326, 46, 80, 36);
                case 2: return new Rect(412, 46, 112, 36);
                case 3: return new Rect(16, 336, 176, 42);
                case 4: return new Rect(200, 336, 140, 42);
                default: return new Rect(348, 336, 176, 42);
            }
        }

        private void WatchAction(int action)
        {
            refusal = null;
            if (action == 2)
            {
                showFittings = true;
                return;
            }
            if (engines == null || selected == null || Net.InHostsWorld) return;
            if (action == 0 || action == 1)
            {
                selected = engines[(engines.IndexOf(selected) + engines.Count + (action == 0 ? -1 : 1)) % engines.Count];
                return;
            }
            if (action < 3 || action > 5 || Net.Follows(selected) || !BoilerWaterRig.TryGet(selected, out var rig)) return;
            var order = WatchOrder.For(selected);
            if (order == null || order.Duty == (WatchDuty)(action - 3)) return;
            if (action == 5 && (refusal = StandingEngines.Refusal(rig)) != null) return;
            order.Set((WatchDuty)(action - 3));
        }

        private static bool Listed(BoilerWaterRig water)
        {
            var car = water.Car;
            if (car == null || car.logicCar == null || Net.Follows(car)) return false;
            var order = WatchOrder.For(car);
            if (order == null) return false;
            return car.uniqueCar || car == PlayerManager.LastLoco || order.Duty != WatchDuty.Keep ||
                (FireboxRegistry.TryGet(car, out var coal) ? coal.Model.FireOn :
                    RealisticOilFirebox.TryGet(car, out var oil) && (oil.Model.FireOn || oil.BetweenFirings));
        }

        private void ShowWatch(TrainCar aboard)
        {
            engines = Net.InHostsWorld ? null : BoilerWaterRig.All.Where(Listed).Select(w => w.Car)
                .OrderBy(c => c.ID, StringComparer.Ordinal).ToList();
            if (engines == null || !engines.Contains(selected))
            {
                selected = engines != null && engines.Contains(aboard) ? aboard : engines?.FirstOrDefault();
                refusal = null;
            }
            var order = WatchOrder.For(selected);
            for (var i = 0; i < Orders; i++)
            {
                var show = i == 2 || (i < 2 ? engines?.Count > 1 : order != null);
                buttonOn[Pages + i] = show;
                orderPlates[i].gameObject.SetActive(show);
                orderNames[i].gameObject.SetActive(show);
                if (!show) continue;
                Place(orderPlates[i].rectTransform, WatchArea(i));
                Place(orderNames[i].rectTransform, WatchArea(i));
                var active = i >= 3 && (int)order.Duty == i - 3;
                orderPlates[i].sprite = PanelSprite(active ? OverlayArt.PlateOn : OverlayArt.PlateOff);
                orderNames[i].color = active ? OverlayArt.Cream : OverlayArt.Dim;
                orderNames[i].text = WatchNames[i];
            }
            waiting.gameObject.SetActive(order == null);
            waiting.text = Net.InHostsWorld ? "The host gives the watchman his orders." : "No engines to look after";
            advice.text = "Turn to Upgrades to see the fittings.";
            if (order == null || !BoilerWaterRig.TryGet(selected, out var water)) return;
            checklistHeading.gameObject.SetActive(true);
            Place(checklistHeading.rectTransform, new Rect(98, 46, 226, 36));
            checklistHeading.text = $"Watchman · {engines.IndexOf(selected) + 1} of {engines.Count}";
            loco.text = selected.ID;
            RealisticOilFirebox.TryGet(selected, out var oil);
            var stores = new WatchStores(water, oil);
            var track = selected.logicCar.RearBogieTrack?.ID;
            var fire = oil != null ? oil.Model.FireOn ? "Burner lit" : "Burner shut" :
                FireboxRegistry.TryGet(selected, out var coal) && coal.Model.FireOn ? Readout.Mass(coal.Model.CoalMass, "F1") + " burning" : "Out";
            WatchRow(0, "Engine", selected.ID + (track != null && !track.IsGeneric() ? " · " + track.FullID : ""));
            WatchRow(1, "Fire", fire);
            WatchRow(2, "Pressure", Readout.Pressure(Mathf.Max(0f, water.BoilerPressure - 1f)));
            WatchRow(3, "Boiler water", $"{water.TrueLevel:P0}");
            WatchRow(4, "Tank water", Readout.Mass(stores.Water, "N0"));
            WatchRow(5, oil == null ? "Coal left" : "Oil left", Readout.Mass(stores.Fuel, "N0"));
            var time = TimeSpan.FromSeconds(Math.Ceiling(order.Remaining / 60f) * 60f);
            WatchRow(6, "Order", order.Paid ? $"{(order.Holding ? "Holding for" : "Steam up in")} {time.Hours} h {time.Minutes:00} min" :
                order.Duty == WatchDuty.Leave ? "Leave as is" : "Keep the fire in");
            // Only while it still holds: stepping off, or filling the tank, is the answer to it.
            if (refusal != null) refusal = order.Paid ? null : StandingEngines.Refusal(water);
            var price = Upgrades.Fittings.InCareer && PlantFee.HasBill(selected) ? $"${WatchOrder.Price:N0} at the career manager" : "no labor fee";
            advice.text = refusal ?? (order.Paid
                ? order.Holding ? "Board or move the engine to release the crew." :
                    "Change the order to cancel. You pay only for fuel and water already used."
                : $"On a service track, steam up in {WatchOrder.RaiseHours} h, held for {WatchOrder.HoldHours} h.\n{price}, plus fuel and water.");
        }

        private void WatchRow(int i, string name, string value)
        {
            labels[i].gameObject.SetActive(true);
            values[i].gameObject.SetActive(true);
            Place(labels[i].rectTransform, new Rect(16, 94 + i * 33, 160, 32));
            Place(values[i].rectTransform, new Rect(180, 94 + i * 33, 344, 32));
            labels[i].text = name;
            values[i].text = value;
            values[i].color = OverlayArt.Cream;
        }
    }
}
