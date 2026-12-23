using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using DV.Simulation.Cars;
using HarmonyLib;
using LocoSim.Definitions;
using LocoSim.Implementations;
using Newtonsoft.Json.Linq;
using RealisticFiring.Core;
using RealisticFiring.Patches;
using RealisticFiring.Sim;

namespace RealisticFiring.AdapterCheck
{
 internal static class StandingEngineChecks
    {
        private const float Hour = 3600f;

        private sealed class Loco
        {
            public string Name, Livery;
            public float Diameter, Length, Water, Lift, Vent, Crown, Box, Dump, BurnTime;
        }

        private static readonly Loco S282 = new Loco
        {
            Name = "S282", Livery = "LocoS282A", Diameter = 1.7f, Length = 8.8f, Water = 13000f, Lift = 15f, Vent = 6f, Crown = 0.6f,
            Box = 150f, Dump = 10f, BurnTime = 120f,
        };

        private static readonly Loco S060 = new Loco
        {
            Name = "S060", Livery = "LocoS060", Diameter = 1.25f, Length = 4.6f, Water = 3600f, Lift = 15.5f, Vent = 3.5f, Crown = 0.65f,
            Box = 60f, Dump = 4f, BurnTime = 180f,
        };

        private sealed class Engine
        {
            public Loco Loco;
            public Boiler Boiler;
            public BoilerWaterRig Water;
            public RealisticFirebox Fire;
            public SteamExhaust Exhaust;
            public Port Damper, Blower, Air, Steam;
            public TrainCar Car;
            public float Gauge => Water.BoilerPressure - 1f;

            public StandingResult Skip(float seconds)
            {
                if (!Fire.StandThroughSkip(seconds, Water, StandingEngines.DraftOf(Exhaust), out var result))
                    throw new InvalidOperationException($"{Loco.Name} did not stand");
                return result;
            }
        }

        private static Port Out(PortValueType type, float value = 0f) =>
            new Port("source", new PortDefinition(PortType.READONLY_OUT, type, "OUT"), value);

        private static Port In(PortValueType type, float value = 0f) =>
            new Port("source", new PortDefinition(PortType.EXTERNAL_IN, type, "IN"), value);

        // Raising steam at the pace of the clock, as a skip does: the game's startup speedup divided out.
        private static readonly SimGameParams NoSpeedup = new SimGameParams(false, false, false, 1f, 25f);

        // Coal in the back rows' or all zones, hot at the given gauge pressure and share of the water it is spawned with.
        private static Engine Build(Loco loco, int zones, float coal, float damper, float blower = 0f, float gauge = 12f, float water = 1f, TrainCar car = null)
        {
            var engine = new Engine { Loco = loco, Damper = In(PortValueType.CONTROL, damper), Blower = In(PortValueType.CONTROL, blower), Car = car };
            engine.Boiler = (Boiler)new BoilerDefinition
            {
                ID = "boiler", diameter = loco.Diameter, length = loco.Length, capacityMultiplier = 0.85f,
                safetyValveOpeningPressure = loco.Lift, safetyValveClosingPressure = loco.Lift - 0.2f, maxSafetyValveVentRate = loco.Vent,
                spawnPressure = 1f, spawnWaterLevel = loco.Water, crownSheetNormalizedWaterLevel = loco.Crown,
                crownSheetTempSmoothTime = 60f, crownSheetOverheatTemp = 600f, minimumExplosionPressure = 5f, steamOutletNormalizedWaterLevel = 0.98f,
            }.InstantiateImplementation();
            engine.Boiler.SetGameParams(NoSpeedup);
            engine.Fire = new RealisticFirebox(new FireboxDefinition
            {
                ID = "firebox", maxCoalCapacity = loco.Box, burnTime = loco.BurnTime, efficiencyAtMaxCombustion = 0.5f, coalDumpRate = loco.Dump,
                combustionRateSmoothTime = 5f, temperatureSmoothTime = 15f, startupMaxPressure = 13f,
            }, car);
            engine.Fire.SetGameParams(NoSpeedup);
            engine.Exhaust = (SteamExhaust)new SteamExhaustDefinition { ID = "exhaust" }.InstantiateImplementation();
            void Connect(SimComponent to, string name, Port port) => to.GetAllPortReferences().Single(r => r.id == $"{to.id}.{name}").SetPortReference(port);
            Port From(SimComponent of, string name) => of.GetAllPorts().Single(p => p.id == $"{of.id}.{name}");
            Connect(engine.Exhaust, "DAMPER_CONTROL", engine.Damper);
            Connect(engine.Exhaust, "BLOWER_CONTROL", engine.Blower);
            Connect(engine.Exhaust, "BOILER_PRESSURE", engine.Boiler.pressureReadOut);
            if (!BlowerFit.TryGetDraft(loco.Livery, out var fit))
                throw new InvalidOperationException($"no blower fit for {loco.Livery}");
            BlowerFit.Fit(engine.Exhaust, new SteamDraft(fit.MaxBlower, fit.Natural, engine.Exhaust.entrainmentRatio, loco.Lift));
            engine.Air = Out(PortValueType.MASS_RATE);
            foreach (var reference in engine.Fire.GetAllPortReferences())
            {
                if (reference.id.EndsWith("AIR_FLOW")) reference.SetPortReference(engine.Air);
                else if (reference.id.EndsWith("BOILER_PRESSURE")) reference.SetPortReference(engine.Boiler.pressureReadOut);
                else if (reference.id.EndsWith("BOILER_TEMPERATURE")) reference.SetPortReference(engine.Boiler.temperatureReadOut);
            }
            Connect(engine.Boiler, "HEAT", From(engine.Fire, "HEAT"));
            Connect(engine.Boiler, "FIREBOX_TEMPERATURE", From(engine.Fire, "TEMPERATURE"));
            engine.Steam = Out(PortValueType.MASS_RATE);
            Connect(engine.Boiler, "STEAM_CONSUMPTION", engine.Steam);

            // Raised to pressure on the water it was filled with cold.
            var vesselField = AccessTools.Field(typeof(Boiler), "vessel");
            var cold = (WaterPressureVessel)vesselField.GetValue(engine.Boiler);
            var hot = new WaterPressureVessel((float)AccessTools.Field(typeof(Boiler), "totalVolume").GetValue(engine.Boiler), gauge + 1f, water * cold.mass);
            vesselField.SetValue(engine.Boiler, hot);
            engine.Boiler.pressureReadOut.Value = hot.pressure;
            engine.Boiler.temperatureReadOut.Value = hot.waterTemp;
            engine.Water = BoilerWaterRig.Create(engine.Boiler, null, BoilerWaterRig.Guard.FusiblePlug, car);

            var bed = new float[GrateLayout.ZoneCount * 4];
            for (var i = 0; i < zones; i++)
            {
                bed[i * 4] = 0.3f * coal / zones;
                bed[i * 4 + 1] = 0.7f * coal / zones;
            }
            if (!engine.Fire.Model.RestoreZones(coal > 0f, bed))
                throw new InvalidOperationException("the bed was not laid");
            return engine;
        }

        private static readonly Dictionary<string, Action<Boiler, float>> Steps = new Dictionary<string, Action<Boiler, float>>();

        private static void Step(Boiler boiler, string name, float dt)
        {
            if (!Steps.TryGetValue(name, out var step))
                Steps[name] = step = (Action<Boiler, float>)Delegate.CreateDelegate(typeof(Action<Boiler, float>),
                    typeof(Boiler).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic));
            step(boiler, dt);
        }

        // The engine ticked as in play, its draft as the blower patch works it out.
        private static void Tick(Engine engine, float seconds, float dt)
        {
            var draft = StandingEngines.DraftOf(engine.Exhaust);
            for (var i = 0; i < (int)(seconds / dt); i++)
            {
                var now = draft(engine.Boiler.pressureReadOut.Value);
                engine.Air.Value = now.Air;
                engine.Steam.Value = now.BoilerSteam;
                engine.Fire.Tick(dt);
                engine.Water.BeginTick(dt);
                Step(engine.Boiler, "SimulateSteamConsumption", dt);
                Step(engine.Boiler, "SimulateSafetyValve", dt);
                Step(engine.Boiler, "SimulateEvaporation", dt);
                Step(engine.Boiler, "SimulateWaterLevel", dt);
                engine.Water.AfterWaterLevel(dt);
                engine.Water.SimulateCrownSheet(dt);
            }
        }

        private static TrainCar NewCar(params SimComponent[] parts)
        {
            var alive = AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr");
            var car = (TrainCar)FormatterServices.GetUninitializedObject(typeof(TrainCar));
            alive.SetValue(car, new IntPtr(1));
            var controller = (SimController)FormatterServices.GetUninitializedObject(typeof(SimController));
            alive.SetValue(controller, new IntPtr(1));
            var flow = (SimulationFlow)FormatterServices.GetUninitializedObject(typeof(SimulationFlow));
            AccessTools.Field(typeof(SimulationFlow), "OrderedSimComps").SetValue(flow, (IReadOnlyList<SimComponent>)parts);
            AccessTools.Field(typeof(SimController), "simFlow").SetValue(controller, flow);
            AccessTools.Field(typeof(TrainCar), "_simController").SetValue(car, (controller, true));
            var logic = AccessTools.Field(typeof(TrainCar), "logicCar");
            var numbered = FormatterServices.GetUninitializedObject(logic.FieldType);
            AccessTools.Field(logic.FieldType, "ID").SetValue(numbered, "S282-012");
            logic.SetValue(car, numbered);
            return car;
        }

        internal static void Run(Action<bool, string> check)
        {
            var settings = Main.Settings;
            var speed = StandingEngines.SpeedOf;
            try
            {
                Main.Settings = new Settings { BoilerWaterImpurities = false, BoilerThermalShock = false };
                AgainstTicks(check);
                EightHours(check);
                Watched(check);
                Orders(check);
                Plug(check);
                Cost(check);
                LeftAlone(check);
            }
            finally
            {
                Main.Settings = settings;
                StandingEngines.SpeedOf = speed;
            }
        }

        private static void AgainstTicks(Action<bool, string> check)
        {
            foreach (var (loco, zones, damper) in new[] { (S282, 6, 0f), (S060, 9, 1f) })
            {
                var skipped = Build(loco, zones, 0.7f * loco.Box, damper);
                var ticked = Build(loco, zones, 0.7f * loco.Box, damper);
                const float hours = 2f;
                skipped.Skip(hours * Hour);
                Tick(ticked, hours * Hour, 0.1f);
                check(Math.Abs(skipped.Gauge - ticked.Gauge) < 0.25f && Math.Abs(skipped.Water.MassNow - ticked.Water.MassNow) < 0.01f * ticked.Water.MassNow
                      && Math.Abs(skipped.Fire.Model.CoalMass - ticked.Fire.Model.CoalMass) < 0.02f * loco.Box,
                    $"the {loco.Name} skipped {hours:F0} h with {(damper > 0f ? "a spread fire, damper open," : "a bank, damper shut,")} stands where ticking every tenth of a second " +
                    $"leaves her: {skipped.Gauge:F2} / {ticked.Gauge:F2} bar, {skipped.Water.MassNow:F0} / {ticked.Water.MassNow:F0} kg of water, " +
                    $"{skipped.Fire.Model.CoalMass:F1} / {ticked.Fire.Model.CoalMass:F1} kg of coal");
                // What the ticks go on from: no jolt in the first minute after the skip.
                var before = skipped.Gauge;
                var level = skipped.Water.TrueLevel;
                Tick(skipped, 60f, 0.02f);
                check(Math.Abs(skipped.Gauge - before) < 0.2f && Math.Abs(skipped.Water.TrueLevel - level) < 0.005f && !skipped.Water.CrownSheetWouldFail
                      && !skipped.Water.Plug.Melted,
                    $"the {loco.Name}'s first minute after the skip goes on from there ({before:F2} to {skipped.Gauge:F2} bar, water {level:F3} to {skipped.Water.TrueLevel:F3})");
            }
        }

        private static void EightHours(Action<bool, string> check)
        {
            foreach (var loco in new[] { S282, S060 })
            {
                var coal = 0.7f * loco.Box;
                string After(string how, Engine engine, out StandingResult result)
                {
                    result = engine.Skip(8f * Hour);
                    return $"{how}: {result.Fire} ({result.FireLasted / Hour:F1} h), {engine.Gauge:F1} bar, {engine.Water.WaterTemperature:F0} C, " +
                           $"water {engine.Water.TrueLevel:F2} ({engine.Water.MassNow:F0} kg), {engine.Fire.Model.CoalMass:F0} kg of coal, " +
                           $"{engine.Fire.Model.AshMass:F1} of ash, {engine.Fire.Model.ClinkerMass:F1} of clinker, {result.BlownOff:F0} kg blown off";
                }
                var back = Build(loco, 3, coal, 0f);
                var banked = Build(loco, 6, coal, 0f);
                var spread = Build(loco, 9, coal, 0f);
                var open = Build(loco, 9, coal, 1f);
                // Fired up full, damper and blower open, the water a little over the plug: as badly as an engine can be left.
                var neglected = Build(loco, 9, loco.Box, 1f, 1f, loco.Lift - 1.1f, 0.88f);
                var lines = new[]
                {
                    After("heaped along the back, damper shut", back, out var backResult), After("heaped over back and middle, damper shut", banked, out var bankResult),
                    After("spread, damper shut", spread, out var spreadResult), After("spread, damper open", open, out var openResult),
                    After("neglected (full, damper and blower open, water low)", neglected, out var neglectedResult),
                };
                Console.WriteLine($"     {loco.Name}, {coal:F0} kg at 12 bar, after 8 h:\n       " + string.Join("\n       ", lines));
                check(backResult.Fire == StandingFire.In && spreadResult.Fire == StandingFire.BurnedOut && openResult.Fire == StandingFire.BurnedOut
                      && bankResult.FireLasted > spreadResult.FireLasted && spreadResult.FireLasted > 3f * openResult.FireLasted,
                    $"the {loco.Name}'s fire heaped at the back with the damper shut is in after 8 h; spread, it is out");
                check(neglectedResult.Fire == StandingFire.LowWater && !neglected.Fire.Model.FireOn && neglected.Fire.Model.CoalMass > 0f
                      && !neglected.Water.Plug.Melted && !neglected.Water.CrownSheetWouldFail && neglected.Gauge < loco.Lift - 1f + 0.01f,
                    $"a neglected {loco.Name}'s fire dies down with the plug whole and the crown sheet cool ({neglected.Water.CrownSheetTemperatureNow:F0} C)");
                Tick(neglected, 120f, 0.02f);
                check(!neglected.Fire.Model.FireOn && !neglected.Water.Plug.Melted && !neglected.Water.CrownSheetWouldFail,
                    $"and two minutes on she is no worse (water {neglected.Water.TrueLevel:F2} over a crown sheet at {loco.Crown:F2})");
            }
        }

        private static void Watched(Action<bool, string> check)
        {
            foreach (var loco in new[] { S282, S060 })
            {
                EngineWatch Hands(Engine e, bool crew, float water, float coal)
                {
                    return new EngineWatch
                    {
                        RaiseSteam = crew,
                        ShopPressure = Shed.ShedConnections.HousePressure,
                        Shut = StandingEngines.DraftOf(e.Exhaust, 0f, 0f, false),
                        Open = StandingEngines.DraftOf(e.Exhaust, 1f, crew ? 1f : 0.25f, crew),
                        FeedWater = kg =>
                        {
                            var feed = Math.Min(water, kg);
                            if (feed > 0f) e.Water.AddWatchWater(feed);
                            water -= feed;
                            return feed;
                        },
                        TakeCoal = kg =>
                        {
                            var take = Math.Min(kg, coal);
                            coal -= take;
                            return take;
                        },
                    };
                }

                foreach (var hours in new[] { 0.1f, 8f, 24f })
                foreach (var how in new[] { "spread", "bank", "low", "dry", "last coal" })
                {
                    var bank = how == "bank";
                    var low = how == "low" || how == "dry";
                    var coal = how == "last coal" ? 1f : loco.Box * 0.7f;
                    var e = Build(loco, bank ? 3 : 9, coal, bank ? 0f : 1f, water: low ? 0.72f : 1f);
                    var watch = Hands(e, false, how == "dry" ? 0f : 5000f, how == "last coal" ? 0f : 2000f);
                    var stood = e.Fire.StandThroughSkip(hours * Hour, e.Water, StandingEngines.DraftOf(e.Exhaust), out var result, watch);
                    var expected = how == "dry" ? StandingFire.LowWater :
                        how == "last coal" && hours >= 8f ? StandingFire.BurnedOut : StandingFire.In;
                    check(stood && (how == "last coal" && hours < 1f || result.Fire == expected)
                        && (how != "spread" || watch.Banked == (hours >= 8)) && !e.Water.Plug.Melted && !e.Water.CrownSheetWouldFail
                        && Math.Abs(e.Fire.Model.CoalMass + result.Burned - coal - watch.Added) < 0.12f && result.Steps <= StandingEngine.MostSteps,
                        $"watch {loco.Name} {hours} h {how}: {result.Fire}, {e.Gauge:F1} bar, water {e.Water.TrueLevel:F2}, " +
                        $"{e.Fire.Model.CoalMass:F1} left, {result.Burned:F1} burned, {watch.Added:F1} coal and {watch.Fed:F1} water drawn");
                }

                foreach (var oil in new[] { false, true })
                {
                    var e = Build(loco, 9, 0f, 0f, gauge: 0f);
                    var watch = Hands(e, true, 4000f, 2000f);
                    var oilFire = new OilFire(e.Fire.Model.Parameters);
                    var fuel = 2000f;
                    e.Water.StandThroughSkip(new StandingConditions { Watch = watch }, (vessel, steel, left) =>
                    {
                        vessel.AddHeat(-75f * vessel.Mass * BoilerMetal.WaterHeat);
                        vessel.Settle();
                        return oil ? StandingEngine.Stand(WatchOrder.Raise, oilFire,
                            () => new OilFireInputs { TenderFuel = fuel, AirTemperature = 15f }, kg => fuel -= kg, steel, vessel, left)
                            : StandingEngine.Stand(WatchOrder.Raise, e.Fire.Model, steel, vessel, left);
                    }, out var raised);
                    check(e.Gauge >= loco.Lift - 2.5f && e.Gauge <= loco.Lift - 0.98f && !e.Water.Plug.Melted,
                        $"shed {loco.Name}, oil {oil}, from cold: {e.Gauge:F1} bar in 2 h, {raised.Burned:F1} kg burned, {watch.Fed:F1} kg fed");
                    if (!oil) continue;
                    foreach (var hours in new[] { 8f, 24f })
                    {
                        watch = Hands(e, false, 4000f, 0f);
                        e.Water.StandThroughSkip(new StandingConditions { Watch = watch }, (vessel, steel, left) =>
                            StandingEngine.Stand(hours * Hour, oilFire, () => new OilFireInputs { TenderFuel = fuel, AirTemperature = 15f },
                                kg => fuel -= kg, steel, vessel, left), out var spot);
                        check(e.Gauge > 2f && spot.Burned > 0f && fuel > 0f && spot.Steps <= StandingEngine.MostSteps,
                            $"spot-fired {loco.Name} for {hours} h: {e.Gauge:F1} bar, {spot.Burned:F1} kg oil, {fuel:F1} left");
                    }
                }
            }
        }

        private static void Orders(Action<bool, string> check)
        {
            var active = new AutoFireman { Mode = FiremanMode.Road, Call = FiremanCall.HeavyAhead };
            active.AfterWatch();
            check(active.Mode == FiremanMode.Road && active.Call == FiremanCall.None && active.RoundLeft == 0,
                "the fireman keeps his mode and leaves yesterday's call and round behind");
            var order = new WatchOrder(null);
            order.Set(WatchDuty.Steam);
            order.Worked(Hour, false, true);
            var data = new JObject();
            order.Save(data);
            var saved = new WatchOrder(null);
            var hosts = Net.HostsWorldCheck;
            Net.HostsWorldCheck = () => true;
            saved.Restore(data);
            check(saved.Duty == WatchDuty.Keep, "an engine a guest takes over to drive leaves the shed crew behind, and comes back without them");
            Net.HostsWorldCheck = hosts;
            saved.Restore(data);
            check(saved.Paid && !saved.Holding && saved.Remaining == Hour, "an order keeps the hour left to raise steam through a save");
            saved.Worked(Hour, true, true);
            saved.Worked(Hour, true, true);
            data = new JObject();
            saved.Save(data);
            var bill = saved.Debt;
            check(bill.GetTotalPrice() == WatchOrder.Price && !data.Properties().Any(p => p.Name.Contains("Fee")), "the bill is not saved with the engine");
            saved.Restore(data);
            saved.Worked(3f * Hour, true, true);
            check(saved.Duty == WatchDuty.Keep && saved.Debt.GetTotalPrice() == WatchOrder.Price
                && saved.Debt.GetDebtType() == DV.ServicePenalty.DebtType.ExistingOther && saved.Debt.IsPayable,
                "steam up goes on one career manager fee, once, through a save and the end of the hold");
            // The bills of the save: by engine, whatever becomes of her.
            try
            {
                SteamUpDebt.Read(null);
                SteamUpDebt.For("S282-012").Add(WatchOrder.Price);
                SteamUpDebt.For("S060-004").Add(WatchOrder.Price);
                var kept = SteamUpDebt.Write();
                SteamUpDebt.For("S060-004").Settle();
                var paid = SteamUpDebt.Write();
                SteamUpDebt.Read(kept);
                var again = SteamUpDebt.Write();
                SteamUpDebt.Read(paid);
                check(kept.Count == 2 && JToken.DeepEquals(kept, again) && paid.Count == 1 && SteamUpDebt.For("S282-012").GetTotalPrice() == WatchOrder.Price
                      && SteamUpDebt.For("S060-004").GetTotalPrice() == 0f && SteamUpDebt.For("S282-012").ID == "S282-012 steam up",
                    "steam-up bills outlast their engines in the save, and a paid one does not come back");
                SteamUpDebt.Read(new JObject { ["a"] = -1, ["b"] = float.NaN, ["c"] = 1.5, ["d"] = "2500", ["e"] = new JArray(), ["f"] = 2500 });
                check(SteamUpDebt.Write().Properties().Select(p => p.Name).SequenceEqual(new[] { "f" }), "a damaged steam-up fee is ignored");
            }
            finally
            {
                SteamUpDebt.Read(null);
            }
            order.Set(WatchDuty.Leave);
            data = new JObject();
            order.Save(data);
            order.Restore(data);
            check(order.Duty == WatchDuty.Leave, "leave as is is saved with the engine");
            order.Worked(Hour, true, true);
            check(order.Debt.GetTotalPrice() == 0f, "canceling before steam is up owes no labor");
            order.Set(WatchDuty.Steam);
            order.Worked(WatchOrder.Raise, true, false);
            check(order.Holding && order.Debt.GetTotalPrice() == 0f, "no labor on a free engine or in sandbox");
            var night = 6f * Hour;
            check(order.Stretch(night, skip: false) == WatchOrder.Hold && order.Stretch(night, skip: true) == night,
                "the crew hold steam to the end of a night's skip, and for their hours in play");
            order.Worked(order.Stretch(night, skip: true), true, true);
            check(order.Duty == WatchDuty.Keep && order.Debt.GetTotalPrice() == 0f, "a hold that ran past its hours goes back to the watchman, with nothing more to pay");
            foreach (var broken in new[] { new JObject(), new JObject { ["rfWatch"] = new JArray(2, float.NaN, true) },
                new JObject { ["rfWatch"] = new JArray(2, -1, false) }, new JObject { ["rfWatch"] = "steam" } })
            {
                order.Restore(broken);
                check(order.Duty == WatchDuty.Keep, "a missing or damaged watch order defaults to keeping the fire in");
            }
            check(StandingEngines.Refusal(null).Contains("cannot") &&
                  StandingEngines.Shortage(false, 60, 500, 500, false).Contains("boiler") &&
                  StandingEngines.Shortage(true, 60, 0, 500, false).Contains("water") &&
                  StandingEngines.Shortage(true, 60, 500, 0, false).Contains("coal") &&
                  StandingEngines.Shortage(true, 60, 500, 0, true).Contains("oil"),
                  "a missing engine, empty boiler, short water, coal or oil each gives its own reason");
        }

        // The plug that reaches its melting point as the bared sheet cools has melted, though the water would cool it again.
        private static void Plug(Action<bool, string> check)
        {
            foreach (var (seconds, failures) in new[] { (5f, true), (60f, true), (8f * Hour, true), (60f, false) })
            {
                var engine = Build(S282, 9, 100f, 0f, water: 0.6f);
                engine.Boiler.SetGameParams(new SimGameParams(failures, failures, failures, 1f, 25f));
                AccessTools.Field(typeof(Boiler), "crownSheetTemperature").SetValue(engine.Boiler, 250f);
                engine.Water.Plug.Restore(false, 210f);
                engine.Skip(seconds);
                var melted = engine.Water.Plug.Melted;
                engine.Water.SimulateCrownSheet(0.02f);
                var data = new JObject();
                engine.Water.Save(data);
                check(melted == (failures && seconds > 30f) && engine.Water.Plug.Melted == melted && (data["rfPlugMelted"] != null) == melted && engine.Water.PlugVent > 0f == melted,
                    $"a plug at 210 C under a bared sheet at 250 C {(melted ? "melts" : "is whole")} over a {seconds:F0} s skip{(failures ? "" : " with the game's failures off")}, in the next tick and in a save");
            }

            // Covered as she was left, by the least water that covers it, a sheet and plug still hot are the water's to cool,
            // though a night's shrinking bares them; and an alarm sounds for the water she is found with.
            Engine Covered(float water)
            {
                var engine = Build(S282, 9, 0f, 0f, water: water);
                engine.Boiler.SetGameParams(new SimGameParams(true, true, true, 1f, 25f));
                engine.Skip(0.1f);
                return engine;
            }
            var least = Enumerable.Range(0, 100).Select(i => 0.5f + 0.005f * i).First(w => Covered(w) is Engine e && e.Water.TrueLevel > e.Water.CrownSheetLevelNormalized);
            var left = Covered(least);
            AccessTools.Field(typeof(Boiler), "crownSheetTemperature").SetValue(left.Boiler, 250f);
            left.Water.Plug.Restore(false, 210f);
            left.Skip(8f * Hour);
            check(!left.Water.Plug.Melted && left.Water.TrueLevel < left.Water.CrownSheetLevelNormalized,
                $"a plug at 210 C covered as she was left is whole in the morning, though the water has shrunk below it ({left.Water.TrueLevel:F2} / {left.Water.CrownSheetLevelNormalized:F2})");
            var alarmed = Covered(least);
            alarmed.Water = BoilerWaterRig.Create(alarmed.Boiler, null, BoilerWaterRig.Guard.LowWaterAlarm);
            alarmed.Skip(1f);
            var sounded = alarmed.Water.Alarm.Sounding;
            alarmed = Build(S282, 9, 0f, 0f);
            alarmed.Water = BoilerWaterRig.Create(alarmed.Boiler, null, BoilerWaterRig.Guard.LowWaterAlarm);
            alarmed.Water.Alarm.Mirror(true);
            alarmed.Skip(1f);
            check(sounded && !alarmed.Water.Alarm.Sounding, "a low-water alarm sounds, and stops, by the water a skip or a crew leave");
        }

        private static void Cost(Action<bool, string> check)
        {
            Build(S282, 6, 105f, 0f).Skip(12f * Hour);
            var most = 0.0;
            var costs = new List<string>();
            foreach (var loco in new[] { S282, S060 })
            foreach (var zones in new[] { 3, 6, 9 })
            foreach (var grade in new[] { 0f, 1.5f })
            {
                var engine = Build(loco, zones, 0.7f * loco.Box, zones == 9 ? 1f : 0f);
                engine.Boiler.angleExtIn.Value = grade;
                var clock = Stopwatch.StartNew();
                var steps = engine.Skip(12f * Hour).Steps;
                var ms = clock.Elapsed.TotalMilliseconds;
                most = Math.Max(most, ms);
                costs.Add($"{loco.Name} {zones} zones {ms:F1} ms ({steps} steps)");
            }
            Console.WriteLine("     a 12 h skip costs: " + string.Join(", ", costs));
            check(most < 50.0, $"a 12 h skip costs at most {most:F1} ms an engine");
        }

        private static void LeftAlone(Action<bool, string> check)
        {
            var car = NewCar();
            var engine = Build(S282, 9, 105f, 1f, car: car);
            AccessTools.Field(typeof(SimulationFlow), "OrderedSimComps")
                .SetValue(car.SimController.SimulationFlow, (IReadOnlyList<SimComponent>)new SimComponent[] { engine.Fire, engine.Boiler, engine.Exhaust });
            FireboxRegistry.Register(engine.Fire);
            var here = Net.SimulatedHereCheck;
            var hosts = Net.HostsWorldCheck;
            var clock = new Harmony("RealisticFiring.AdapterCheck.StandingEngines");
            try
            {
                StandingEngines.SpeedOf = _ => 0f;
                var bed = engine.Fire.Model.SaveZones();
                var mass = engine.Water.MassNow;
                var gauge = engine.Gauge;
                bool Same() => engine.Fire.Model.FireOn && engine.Fire.Model.SaveZones().SequenceEqual(bed)
                               && engine.Water.MassNow == mass && engine.Gauge == gauge && StandingEngines.Pending == null;
                clock.CreateClassProcessor(typeof(EmptyBoilerTimeAdvancePatch)).Patch();
                void Skip(float hours) => typeof(EmptyBoilerTimeAdvancePatch).GetMethod("Postfix", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { hours * Hour, true, true });

                for (var i = 0; i < 1200; i++)
                    engine.Fire.Run.Tick(car, 0.05f, true, 2f, 0f, 0f);
                var ran = engine.Fire.Run.Report;

                Net.SimulatedHereCheck = _ => false;
                check(StandingEngines.Refusal(engine.Water).Contains("Another player"), "no order for an engine simulated elsewhere");
                Skip(8f);
                check(Same(), "a skip leaves alone an engine another player's game simulates");
                Net.SimulatedHereCheck = null;
                Net.HostsWorldCheck = () => true;
                check(StandingEngines.Refusal(engine.Water).Contains("host"), "guests are told the host gives orders");
                Skip(8f);
                check(Same(), "a skip leaves every engine alone in a host's world");
                Net.HostsWorldCheck = null;
                StandingEngines.SpeedOf = _ => 3f;
                check(StandingEngines.Refusal(engine.Water).Contains("Stop"), "the shed refuses a moving engine");
                Skip(8f);
                check(Same(), "a skip leaves a moving engine alone");
                var goesOn = engine.Fire.Run.Report.Running;
                StandingEngines.SpeedOf = _ => 0f;
                engine.Boiler.isBrokenReadOut.Value = 1f;
                check(StandingEngines.Refusal(engine.Water).Contains("burst"), "the shed refuses a burst boiler");
                engine.Boiler.isBrokenReadOut.Value = 0f;
                engine.Water.Plug.Restore(true, 300f);
                check(StandingEngines.Refusal(engine.Water).Contains("plug"), "the shed refuses a melted plug");
                Skip(0.2f);
                check(Same() && !engine.Fire.Run.Report.Running, "an engine whose plug has melted is left as it is by a skip, which ends its run all the same");
                engine.Water.Plug.Renew(100f);
                engine.Fire.Run.Mirror(ran);
                check(StandingEngines.Refusal(engine.Water).Contains("service track"), "the shed refuses an engine off its tracks");
                engine.Fire.Model.Extinguish();
                Skip(8f);
                check(engine.Fire.Model.SaveZones().SequenceEqual(bed) && engine.Water.MassNow == mass && engine.Gauge < gauge && StandingEngines.Pending == null,
                    "a boiler with water in it cools with the fire out");
                var over = engine.Fire.Run.Report;
                check(goesOn && !over.Running && over.Any && over.Distance == ran.Distance && over.Seconds == ran.Seconds,
                    $"a night standing ends an engine's run at its {over.Distance:F0} m, and a skip it did not stand through here does not");

                // Sleep: the power off's request pends as the clock skips.
                engine.Fire.Model.RestoreZones(true, bed);
                car.uniqueCar = true;
                var putOut = engine.Fire.GetAllPorts().Single(p => p.id == "firebox.EXTINGUISH_EXT_IN");
                putOut.ExternalValueUpdate(1f);
                var meter = engine.Fire.GetAllPorts().Single(p => p.id == "firebox.COAL_ENV_DAMAGE_METER");
                Skip(0.2f);
                var kept = engine.Fire.Model.FireOn && putOut.Value == 0f;
                var burned = 105f - engine.Fire.Model.CoalMass;
                check(kept && burned > 5f && Math.Abs(meter.Value - burned) < 0.2f * burned && StandingEngines.Pending != null && StandingEngines.Pending.Contains("fire still in"),
                    $"slept beside, a coal fire stays in and burns by its coal ({burned:F0} kg in 12 minutes, {meter.Value:F0} on its meter): '{StandingEngines.Pending}'");
                StandingEngines.Tell();
                check(StandingEngines.Pending == null, "a time skip's notice not yet shown goes with the game it was in");

                // A shed crew's batches in play, with no skip: the firebox's own ticks, which time the run, wait meanwhile.
                engine.Fire.Run.Mirror(ran);
                StandingEngines.Work(engine.Water, 200f, false, null);
                var goingOn = engine.Fire.Run.Report.Running;
                StandingEngines.Work(engine.Water, 200f, false, null);
                check(goingOn && !engine.Fire.Run.Report.Running && engine.Fire.Run.Report.Distance == ran.Distance,
                    "the time a crew has an engine in play stands its run out too, and adds nothing to it");
                InCharge(engine, check);
            }
            finally
            {
                clock.UnpatchAll(clock.Id);
                Net.SimulatedHereCheck = here;
                Net.HostsWorldCheck = hosts;
                AccessTools.Field(typeof(StandingEngines), "pending").SetValue(null, null);
                AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(car, IntPtr.Zero);
            }
            Oil(check);
        }

        // What a crew in charge of her in play leave to be seen: the boiler's and the stack's, but nothing of the cab's left open.
        private static void InCharge(Engine engine, Action<bool, string> check)
        {
            var order = engine.Fire.Order;
            var boiler = engine.Boiler;
            var clock = WatchOrder.Clock;
            try
            {
                WatchOrder.Clock = () => new DateTime(2000, 1, 1);
                SimCars.Register(engine.Car, engine.Car.SimController.SimulationFlow);
                order.Restore(new JObject { ["rfWatch"] = new JArray(2, 3600f, false) });
                var working = (List<WatchOrder>)AccessTools.Field(typeof(WatchOrder), "Working").GetValue(null);
                boiler.waterLevelReadOut.Value = 0.1f;
                boiler.safetyValveReadOut.Value = boiler.injectorFlowNormalizedReadOut.Value = boiler.blowdownFlowNormalizedReadOut.Value = 1f;
                engine.Fire.StandThroughSkip(15f, engine.Water, StandingEngines.DraftOf(engine.Exhaust), out _);
                engine.Water.Quiet();
                order.Drawing = false;
                var shut = BlowerFit.NozzleSteam(engine.Exhaust, Draft(engine.Exhaust), out var own);
                order.Drawing = true;
                var open = BlowerFit.NozzleSteam(engine.Exhaust, Draft(engine.Exhaust), out var boilers);
                check(working.Contains(order) && WatchOrder.AtWork(engine.Car) == order && shut == own && open > shut && boilers == 0f,
                    $"a crew's blower blows on the shed's steam, not the boiler's ({open:F2} kg/s)");
                check(Math.Abs(boiler.waterLevelReadOut.Value - engine.Water.TrueLevel) < 0.02f && boiler.safetyValveReadOut.Value == 0f
                      && boiler.injectorFlowNormalizedReadOut.Value == 0f && boiler.blowdownFlowNormalizedReadOut.Value == 0f,
                    $"the glass follows the boiler a crew steam ({boiler.waterLevelReadOut.Value:F2} / {engine.Water.TrueLevel:F2}), with nothing still flowing");
                order.Set(WatchDuty.Keep);
                check(!order.Drawing && WatchOrder.AtWork(engine.Car) == null && BlowerFit.NozzleSteam(engine.Exhaust, Draft(engine.Exhaust), out _) == shut,
                    "and once they leave, the blower is the cab's again");
            }
            finally
            {
                order.Set(WatchDuty.Keep);
                WatchOrder.Clock = clock;
            }
        }

        private static SteamDraft Draft(SteamExhaust exhaust) => BlowerFit.TryGet(exhaust, out var draft) ? draft : throw new InvalidOperationException("no draft");

        // An oil burner slept beside is shut off as the game's power off does, its valve with it.
        private static void Oil(Action<bool, string> check)
        {
            foreach (var slept in new[] { true, false })
            {
                var engine = Build(S282, 9, 0f, 0.5f);
                var oil = new RealisticOilFirebox(new FireboxDefinition { ID = "oilbox", maxCoalCapacity = 150f, burnTime = 120f }, null);
                oil.SetGameParams(NoSpeedup);
                oil.Model.Restore(true, OilFire.HotBrick, OilFire.HotOil, 0f);
                if (slept)
                    oil.GetAllPorts().Single(p => p.id == "oilbox.EXTINGUISH_EXT_IN").ExternalValueUpdate(1f);
                var stood = oil.StandThroughSkip(8f * Hour, engine.Water, StandingEngines.DraftOf(engine.Exhaust), out var result);
                check(stood && !oil.Model.FireOn && oil.Model.PooledOil < 0.01f && oil.Model.Vapor < 0.01f && result.Burned < 0.1f
                      && result.Fire == (slept ? StandingFire.ShutOff : StandingFire.BurnedOut) && engine.Gauge < 5f,
                    $"an oil burner {(slept ? "slept beside is shut off" : "with no feed burns out")}, gathers no oil, and cools to {engine.Gauge:F1} bar in 8 h ({result.Fire})");
            }
        }
    }
}
